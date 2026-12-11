using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RootView.Bridge;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using Debug = UnityEngine.Debug;

namespace RootView.EditorTools
{
    /// <summary>
    /// Events written as an EDM4hep file (podio's TTree layout, as ddsim writes it) by the ROOT bridge
    /// (<c>root-bridge write-podio</c>): what the particle gun fired and Geant4 simulated here, for an
    /// experiment's own programs (its reconstruction) and for any EDM4hep reader. Each event's primaries
    /// are written once (<see cref="EventMerge.FoldPrimaries"/>); the background merged into an event is not
    /// the event's own and is left out; the gun's beams are written as beams. Asked for in Writer > Events
    /// and by the Viewer's Write… (<see cref="WriterWindow.WriteEvents"/>); what the last write did is said there.
    /// </summary>
    [InitializeOnLoad]
    public static class PodioWriter
    {
        static PodioWriter()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            // A write still going on when scripts reloaded is not heard of again: said so, not left at "Writing…".
            string cut = SessionState.GetString(WritingKey, string.Empty);
            if (cut.Length == 0) return;
            SessionState.EraseString(WritingKey);
            LastFailed = true;
            Status = "Scripts reloaded while " + Path.GetFileName(cut) + " was being written: it may not be whole. Write it again.";
        }

        /// <summary>What the file is not, said wherever it is written: its collections are named for RootView's parts, not the experiment's.</summary>
        public const string NamesNote = "The file keeps RootView's own part names, and writes hits with an energy as calorimeter hits: an experiment's reconstruction may find none of its collections in it.";

        // What the last write did is kept for the session, as the Writer's other results are: a script reload keeps it.
        private const string StatusKey = "RootView.PodioWriter.Status", FailedKey = "RootView.PodioWriter.Failed", FileKey = "RootView.PodioWriter.File", WritingKey = "RootView.PodioWriter.Writing";

        public static bool Writing => task != null;

        /// <summary>What is going on, or what the last write did, in a line.</summary>
        public static string Status
        {
            get => SessionState.GetString(StatusKey, string.Empty);
            private set => SessionState.SetString(StatusKey, value ?? string.Empty);
        }

        /// <summary>How many writes were started (this session of scripts), those that could not start included.</summary>
        internal static int Writes { get; private set; }

        /// <summary>Whether the last write failed, or could not start (<see cref="Status"/> says why).</summary>
        public static bool LastFailed
        {
            get => SessionState.GetBool(FailedKey, false);
            private set => SessionState.SetBool(FailedKey, value);
        }

        /// <summary>The file last written, or null.</summary>
        public static string LastFile
        {
            get
            {
                string kept = SessionState.GetString(FileKey, string.Empty);
                return kept.Length > 0 ? kept : null;
            }
            private set => SessionState.SetString(FileKey, value ?? string.Empty);
        }

        private static Task<BridgeResult> task;
        private static string writing, input;
        private static int count;

        // Kept for this project alone, as the event file chosen is.
        private static string FolderKey => "RootView.PodioWriter.Folder:" + UnityEngine.Application.dataPath;

        /// <summary>The folder files were last written to (the project's var/data at first).</summary>
        public static string LastFolder
        {
            get
            {
                string kept = EditorPrefs.GetString(FolderKey, string.Empty);
                return Directory.Exists(kept) ? kept : Path.Combine(Toolchain.VarDirectory, "data");
            }
            private set => EditorPrefs.SetString(FolderKey, value ?? string.Empty);
        }

        /// <summary>Why nothing can be written now, in a line; null if it can.</summary>
        public static string Unavailable()
        {
            if (!Toolchain.BridgeIsBuilt) return "Build the bridge first: " + Where.BuildBridge + ".";
            if (!Toolchain.BridgeSupports("write-podio")) return "Build the bridge again (" + Where.BuildBridge + ") to write files.";
            return null;
        }

        /// <summary>The gun's events, folded and in RootView's own file, ready for the bridge; null and why if there are none.</summary>
        private static string Prepare(IReadOnlyList<Event> events, string rve, out int written)
        {
            written = 0;
            if (events == null || events.Count == 0) return "There are no events to write.";
            var folded = new List<Event>(events.Count);
            foreach (Event one in events)
                if (one != null && !one.IsEmpty) folded.Add(EventMerge.FoldPrimaries(one));
            if (folded.Count == 0) return "There are no events to write.";
            EventIO.Save(rve, folded);
            written = folded.Count;
            return null;
        }

        private static string[] Arguments(string rve, string path) =>
            new[] { "write-podio", rve, "--out", path, "--beams", ParticleGun.BeamCollection };

        private static string TemporaryFile() => Path.Combine(Path.GetTempPath(), "rootview-write-" + Guid.NewGuid().ToString("N") + ".rve");

        /// <summary>Writes some events into <paramref name="path"/>, off the main thread. False (and <see cref="Status"/> says why) if it cannot start.</summary>
        public static bool Write(IReadOnlyList<Event> events, string path)
        {
            if (Writing) return false;
            Writes++;
            LastFailed = true;
            Status = "The write could not start."; // until said better (or the write starts)
            string why = Unavailable();
            if (why != null) { Status = why; return false; }
            if (string.IsNullOrEmpty(path)) { Status = "No file to write to."; return false; }
            string rve = TemporaryFile();
            int written = 0;
            try
            {
                why = Prepare(events, rve, out written);
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                why = "The events could not be put down for the bridge: " + failure.Message;
            }
            if (why != null) { Status = why; return false; }
            string bridge = Toolchain.BridgePath;
            string[] words = Arguments(rve, path);
            writing = path;
            input = rve;
            count = written;
            LastFailed = false;
            Status = $"Writing {count} event" + (count == 1 ? "" : "s") + $" to {Path.GetFileName(path)}…";
            SessionState.SetString(WritingKey, path);
            task = Task.Run(() => BridgeClient.Run(bridge, words, 10 * 60 * 1000));
            return true;
        }

        /// <summary>
        /// The same, waited for: the bridge's answer, or null and why it could not be asked. What a
        /// reconstruction of one event runs first, and what the tests use.
        /// </summary>
        public static BridgeResult WriteNow(IReadOnlyList<Event> events, string path, out string problem)
        {
            problem = Unavailable();
            if (problem != null) return null;
            string rve = TemporaryFile();
            try
            {
                problem = Prepare(events, rve, out _);
                if (problem != null) return null;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                BridgeResult result = Toolchain.RunBridge(Arguments(rve, path));
                if (!result.Ok) problem = "The events could not be written: " + result.Error;
                return result;
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                problem = "The events could not be written: " + failure.Message;
                return null;
            }
            finally
            {
                if (File.Exists(rve)) File.Delete(rve);
            }
        }

        /// <summary>Asks where, then writes those events there.</summary>
        public static void WriteAsked(IReadOnlyList<Event> events)
        {
            string path = EditorUtility.SaveFilePanel("Write events as EDM4hep", LastFolder, "fired.edm4hep.root", "root");
            if (string.IsNullOrEmpty(path)) return;
            LastFolder = Path.GetDirectoryName(path);
            Write(events, path);
            RootViewWindow.RepaintAll();
        }

        /// <summary>The events the particle gun fired that are kept: what Writer > Events writes as All fired.</summary>
        public static List<Event> GunEvents()
        {
            var those = new List<Event>();
            foreach (Event one in EventPlayer.Events)
                if (FireRun.OfTheGun(one)) those.Add(one);
            return those;
        }

        /// <summary>What the bridge said of a write, in a line.</summary>
        public static string Said(JObject reply, string path)
        {
            long events = reply.Value<long>("events"), particles = reply.Value<long>("particles"), hits = reply.Value<long>("hits");
            int collections = (reply["collections"] as JArray)?.Count ?? 0;
            JToken left = reply["notWritten"];
            long background = left?.Value<long>("backgroundParticles") ?? 0, reconstructed = left?.Value<long>("reconstructed") ?? 0;
            return $"Written: {Path.GetFileName(path)}, {events} event" + (events == 1 ? "" : "s") + $" ({particles:N0} particles, {hits:N0} hits, {collections} collections)" +
                   (background > 0 ? $"; {background:N0} background particles left out" : "") +
                   (reconstructed > 0 ? $"; {reconstructed:N0} reconstructed items left out" : "") + ".";
        }

        private static void Poll()
        {
            if (task == null || !task.IsCompleted) return;
            BridgeResult result = task.Status == TaskStatus.RanToCompletion ? task.Result : new BridgeResult { Error = task.Exception?.GetBaseException().Message ?? "stopped" };
            task = null;
            SessionState.EraseString(WritingKey);
            try
            {
                if (!result.Ok)
                {
                    LastFailed = true;
                    Status = "The events could not be written to " + Path.GetFileName(writing) + ": " + result.Error;
                    Debug.LogWarning("RootView: " + Status + "\n" + result.Stderr);
                    return;
                }
                LastFailed = false;
                LastFile = writing;
                Status = Said(result.Json, writing);
                WriterWindow.LastWritten = writing;
            }
            finally
            {
                if (!string.IsNullOrEmpty(input) && File.Exists(input)) File.Delete(input);
                input = null;
                RootViewWindow.RepaintAll();
            }
        }
    }
}
