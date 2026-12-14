using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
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
    /// Geant4, run from Unity.
    ///
    /// Like ROOT it stays out of the editor's process: a small program built against whichever
    /// Geant4 is discovered (<c>g4-bridge</c>) is handed
    ///   - the geometry as it stands here — the GDML file ROOT writes for it at that moment, with
    ///     the changes made to it and, if asked, without the parts that are hidden;
    ///   - the field in use — the same map file, or the uniform field;
    ///   - the primaries — the generator's particles of the events to simulate;
    /// and hands back, for each event, the simulation stage of the event contract: the particles
    /// Geant4 made, their steps, and the energy deposited in each part of the detector. That is put
    /// beside the generator's own particles and ideal paths in one event, so the theory and the
    /// simulation are played, filtered and plotted together.
    ///
    /// It needs a Geant4 built with GDML (it reads the geometry from a file). Which Geant4 is used
    /// is the toolchain's choice: an override in the user's settings, else what is found on PATH.
    /// </summary>
    [InitializeOnLoad]
    public static class Geant4Tools
    {
        static Geant4Tools()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            // A session's process outlives nothing of the editor's: ended before a script reload
            // (the object holding it does not survive one) and when the editor quits.
            AssemblyReloadEvents.beforeAssemblyReload -= GiveUpRun;
            AssemblyReloadEvents.beforeAssemblyReload += GiveUpRun;
            EditorApplication.quitting -= EndSession;
            EditorApplication.quitting += EndSession;
        }

        // ---- the session: Geant4 kept running between runs -----------------------------------------

        // One g4-bridge serve process for the geometry, field and physics last used: those are read,
        // initialised and warmed once (on a large collider detector about 30 s), after which an event costs only its own
        // physics (1.5 s for six primaries instead of 27 s).
        private static BridgeSession session;

        /// <summary>True while a Geant4 session is running and ready for the geometry, field and physics last used.</summary>
        public static bool SessionReady => session != null && session.Alive && session.Ready != null;

        /// <summary>Ends the Geant4 session, if one is running (the next run starts another).</summary>
        public static void EndSession()
        {
            BridgeSession ending = session;
            session = null;
            ending?.Dispose();
        }

        private static bool BridgeServes => Capabilities?["features"]?.Value<bool?>("serve") == true;

        // ---- which Geant4, and its bridge ---------------------------------------------------------

        private static string askedOf;
        private static bool hasGdml;
        private static JObject capabilities;
        // the bridge asked (null: none, or to ask again), and when its file had been written then
        private static string capabilitiesFor;
        private static long capabilitiesWritten;

        public static Tool Geant4 => Toolchain.Get("geant4");

        /// <summary>True if the Geant4 found can read a geometry file.</summary>
        public static bool HasGdml
        {
            get
            {
                Tool tool = Geant4;
                if (tool == null || !tool.Found) return false;
                if (askedOf == tool.Path) return hasGdml;
                askedOf = tool.Path;
                hasGdml = (Toolchain.Ask(tool.Path, new[] { "--has-feature", "gdml" }, 10_000) ?? string.Empty).Trim() == "yes";
                return hasGdml;
            }
        }

        /// <summary>Where the bridge for the discovered Geant4 lives: one for each Geant4 version, side by side.</summary>
        public static string BridgePath
        {
            get
            {
                Tool tool = Geant4;
                if (tool == null || !tool.Found || string.IsNullOrEmpty(tool.Version)) return null;
                // made once for the Geant4 found and its version: asked at each pass of a window
                Tuple<Tool, string, string> kept = bridgePathKept;
                if (kept != null && ReferenceEquals(tool, kept.Item1) && tool.Version == kept.Item2) return kept.Item3;
                string path = Path.Combine(Toolchain.VarDirectory, "install", "geant4-" + tool.Version, "bin", "g4-bridge");
                bridgePathKept = Tuple.Create(tool, tool.Version, path);
                return path;
            }
        }

        // the Geant4 the path was made for, its version, and the path: given as one, whichever thread asks
        private static Tuple<Tool, string, string> bridgePathKept;

        /// <summary>
        /// Whether the bridge for the discovered Geant4 is built: its file looked at again every two seconds at most
        /// (<see cref="Toolchain.BridgeLookSeconds"/>; the windows ask at each of their passes), and at once after a build.
        /// </summary>
        public static bool BridgeIsBuilt => BridgePath is string path && FileLooks.Of(path, Toolchain.BridgeLookSeconds).IsFile;

        /// <summary>What the built bridge says of itself (its Geant4, the physics lists it offers), or null.</summary>
        public static JObject Capabilities
        {
            get
            {
                string path = BridgePath;
                if (path == null) return null;
                // the file as last seen (two seconds at most): asked several times at each pass of a window
                FileLooks.Look file = FileLooks.Of(path, Toolchain.BridgeLookSeconds);
                if (!file.IsFile) return null;
                // Asked once of each build of the bridge, and the answer kept — also when it is none: a bridge
                // that does not run was started again at every drawing of the window, each a wait.
                long written = file.WrittenUtc.Ticks;
                if (capabilitiesFor == path && capabilitiesWritten == written) return capabilities;
                BridgeResult result = BridgeClient.Run(path, new[] { "capabilities" }, 20_000);
                capabilitiesFor = path;
                capabilitiesWritten = written;
                capabilities = result.Ok ? result.Json : null;
                return capabilities;
            }
        }

        /// <summary>The physics lists the built bridge's Geant4 offers; the default one if none is built.</summary>
        public static List<string> PhysicsLists
        {
            get
            {
                var lists = new List<string>();
                if (Capabilities != null && Capabilities["physicsLists"] is JArray offered)
                    foreach (JToken name in offered) lists.Add(name.ToString());
                if (lists.Count == 0) lists.Add(Settings.PhysicsList);
                return lists;
            }
        }

        /// <summary>Why a simulation cannot be run now, or null if it can.</summary>
        public static string Unavailable
        {
            get
            {
                Tool tool = Geant4;
                if (tool == null || !tool.Found) return "Geant4 was not found (no geant4-config). Give its geant4-config below; a Geant4 from conda-forge will do.";
                if (!HasGdml) return $"The Geant4 found ({tool.Version}, {tool.Path}) was built without GDML and cannot read a geometry file. Give the geant4-config of one that was; conda-forge's is.";
                if (!BridgeIsBuilt) return $"The bridge to Geant4 {tool.Version} has not been built yet: Build below.";
                if (Capabilities == null) return $"The bridge to Geant4 {tool.Version} is there but does not run (built for another computer, or its Geant4 has moved): build it again below.";
                return null;
            }
        }

        /// <summary>Uses a particular Geant4 from now on: kept in the user's settings, never in the package.</summary>
        public static void UseGeant4(string geant4Config)
        {
            ToolchainSettings settings = ToolchainSettings.Load();
            if (string.IsNullOrWhiteSpace(geant4Config)) settings.Overrides.Remove("geant4");
            else settings.Overrides["geant4"] = geant4Config.Trim();
            settings.Save();
            Toolchain.Refresh();
            askedOf = null;
            capabilitiesFor = null;
            EndSession(); // a session of the Geant4 used before is not this one's
        }

        /// <summary>
        /// The threads Geant4 runs events on: the setting, or one for each core. Measured on a large collider detector
        /// (32 events of 18 primaries, a 16-core Mac): 18.3 s on 1 thread, 6.2 on 4, 3.4 on 8,
        /// 2.1 on 16, the events the same whatever the number. One event is never split.
        /// </summary>
        public static int Threads => Settings.Threads > 0 ? Settings.Threads : Math.Max(1, UnityEngine.SystemInfo.processorCount);

        /// <summary>Builds the bridge against the discovered Geant4, waiting for it. Returns the build's output.</summary>
        public static string BuildBridge(out bool succeeded)
        {
            succeeded = false;
            ProcessStartInfo start = PrepareBuild(out string problem);
            if (start == null) return problem;
            EndSession();
            (bool ok, string log) = BridgeBuild.Run(start);
            succeeded = ok;
            capabilitiesFor = null;
            FileLooks.Forget(BridgePath); // the bridge's file as the build left it
            return log;
        }

        /// <summary>True while the bridge to Geant4 is being built in the background.</summary>
        public static bool Building { get; private set; }

        /// <summary>What the last background build wrote when it failed; null after one that worked, or before any.</summary>
        public static string BuildFailure { get; private set; }

        /// <summary>The same build without waiting for it: the editor stays usable, the build is in its background tasks.</summary>
        public static void BuildBridgeInBackground()
        {
            ProcessStartInfo start = PrepareBuild(out string problem);
            if (start == null) { BuildFailure = problem; Debug.LogError("RootView: the bridge to Geant4 was not built. " + problem); return; }
            EndSession();
            BuildFailure = null;
            Building = BridgeBuild.Start("the bridge to Geant4", start, (ok, log) =>
            {
                Building = false;
                capabilitiesFor = null;
                BuildFailure = ok ? null : log;
                if (ok) Debug.Log("RootView: the bridge to Geant4 was built.\n" + log);
                else Debug.LogError("RootView: the bridge to Geant4 was not built.\n" + log);
            });
            if (!Building) BuildFailure = "Another bridge is being built: wait for it, then build again.";
        }

        // What the build runs, made on the editor's thread (it asks Unity where the package is).
        private static ProcessStartInfo PrepareBuild(out string problem)
        {
            problem = null;
            Tool tool = Geant4;
            if (tool == null || !tool.Found) { problem = "Geant4 was not found (no geant4-config)."; return null; }
            string script = Path.Combine(Toolchain.NativeSourceDirectory, "g4", "build.sh");
            if (!File.Exists(script)) { problem = "The Geant4 bridge's sources were not found at " + script; return null; }
            var start = new ProcessStartInfo { FileName = "/bin/bash", UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add(script);
            start.ArgumentList.Add("--geant4-config");
            start.ArgumentList.Add(tool.Path);
            start.ArgumentList.Add("--var");
            start.ArgumentList.Add(Toolchain.VarDirectory);
            var path = new List<string>();
            foreach (string key in new[] { "cmake", "ninja" })
            {
                Tool helper = Toolchain.Get(key);
                if (helper != null && helper.Found) path.Add(Path.GetDirectoryName(helper.Path));
            }
            path.Add(Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin");
            start.Environment["PATH"] = string.Join(":", path);
            return start;
        }

        /// <summary>
        /// True when the bridge built is older than its sources in the package: the package was updated
        /// since, and what it now asks of the bridge may not be there. Build again.
        /// </summary>
        public static bool BridgeIsStale => Toolchain.IsOlderThanSources(BridgePath, Path.Combine(Toolchain.NativeSourceDirectory, "g4", "src"));

        [MenuItem("ROOT/Toolchain/Build Geant4 Bridge", true)]
        private static bool BuildFromMenuValidate() => !BridgeBuild.Running && Geant4 != null && Geant4.Found;

        [MenuItem("ROOT/Toolchain/Build Geant4 Bridge", priority = 22)]
        private static void BuildFromMenu() => BuildBridgeInBackground();

        // ---- the settings of a run ---------------------------------------------------------------

        /// <summary>
        /// How Geant4 runs here, kept in the user's settings. An experiment's own simulator is a step of its pipeline,
        /// not a choice made here: one chosen here before is no longer read.
        /// </summary>
        public static ToolchainSettings.SavedGeant4 Settings => settings ?? (settings = ToolchainSettings.Load().Geant4 ?? new ToolchainSettings.SavedGeant4());
        private static ToolchainSettings.SavedGeant4 settings;

        public static void KeepSettings()
        {
            ToolchainSettings all = ToolchainSettings.Load();
            all.Geant4 = Settings;
            all.Save();
        }

        // ---- running ---------------------------------------------------------------------------

        public static bool Running => task != null;
        /// <summary>What the last run wrote besides its result (Geant4's own output), whether it finished or not.</summary>
        public static string LastLog { get; private set; } = string.Empty;
        /// <summary>What is happening, or what the last run did.</summary>
        public static string Status { get; private set; } = string.Empty;
        public static bool LastFailed { get; private set; }
        /// <summary>How many simulations were asked for (this session of scripts), those that could not start included.</summary>
        internal static int Runs { get; private set; }
        /// <summary>Seconds the run in progress has taken so far.</summary>
        public static double RunningFor => Running ? EditorApplication.timeSinceStartup - startedAt : 0;

        private static Task<BridgeResult> task;
        private static double startedAt;
        private static bool stopped;

        /// <summary>True while the run going on can be stopped: one in a session (a bridge built since sessions were).</summary>
        public static bool CanStop => Running && session != null;

        /// <summary>Stops the run going on: its Geant4 is ended (the next run starts another), and nothing of it is kept.</summary>
        public static void Stop()
        {
            if (!CanStop) return;
            stopped = true;
            EndSession();
        }

        // Before the scripts are reloaded, a run going on is given up: its Geant4 is ended with the session,
        // and the files it was given and was to write are not left behind.
        private static void GiveUpRun()
        {
            EndSession();
            foreach (string file in new[] { outputFile, primariesFile })
            {
                try { if (!string.IsNullOrEmpty(file) && File.Exists(file)) File.Delete(file); }
                catch (IOException) { }
            }
            task = null;
        }
        private static string outputFile, primariesFile;
        private static List<Physics.Event> generated;
        private static List<Physics.Event> sources; // the kept events simulated: each is replaced by its simulation
        private static string geometrySaid;

        // True if an event holds anything of a stage.
        private static bool HasStage(Physics.Event e, Stage stage) =>
            e.Count(ItemKind.Particle, stage) + e.Count(ItemKind.Hit, stage) + e.Count(ItemKind.Track, stage) + e.Count(ItemKind.Cluster, stage) > 0;

        /// <summary>The generator's own particles of an event: what Geant4 is given to start from (not the background merged into it).</summary>
        public static List<int> Primaries(Physics.Event source)
        {
            var primaries = new List<int>();
            for (int i = 0; i < source.Particles.Count; i++)
                if (IsPrimary(source, i)) primaries.Add(i);
            return primaries;
        }

        /// <summary>Whether an event has any of the generator's own particles (see <see cref="Primaries"/>): asked as rows are drawn, it stops at the first.</summary>
        public static bool HasPrimary(Physics.Event source)
        {
            for (int i = 0; i < source.Particles.Count; i++)
                if (IsPrimary(source, i)) return true;
            return false;
        }

        private static bool IsPrimary(Physics.Event source, int i) =>
            source.Particles.Stage[i] == Stage.Generator && source.Particles.Status[i] == ParticleStatus.Primary && !source.Particles.IsBackground(i);

        /// <summary>
        /// Simulates some events: their generator primaries, through the detector that is shown, in
        /// the field in use. Returns at once; the events appear in the player when Geant4 is done.
        /// </summary>
        public static bool Simulate(IReadOnlyList<Physics.Event> events)
        {
            if (Running) return false;
            Runs++;
            LastFailed = true;
            Status = "Geant4 could not start."; // until said better (or the run starts)
            string why = Unavailable;
            if (why != null)
            {
                Status = why;
                return false;
            }
            DetectorRenderer shown = null;
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
                if (renderer != null && renderer.Bundle != null && renderer.LastReport != null && renderer.LastReport.Loaded) shown = renderer;
            if (shown == null)
            {
                Status = "No detector is shown: there is nothing to simulate in.";
                return false;
            }
            string source = shown.Bundle.Source;
            if (!File.Exists(source))
            {
                Status = "The geometry's own file is no longer where it was: " + source;
                return false;
            }

            // ---- the primaries ----
            var number = CultureInfo.InvariantCulture;
            var text = new StringBuilder();
            var kept = new List<Physics.Event>();
            var from = new List<Physics.Event>();
            int count = 0;
            foreach (Physics.Event one in events)
            {
                List<int> primaries = Primaries(one);
                if (primaries.Count == 0) continue;
                // The generator's stage alone is what the simulation is put beside: an event simulated
                // before is simulated afresh, not piled onto (an event simulated twice had held both).
                kept.Add(EventMerge.StageOnly(one, Stage.Generator));
                from.Add(one);
                text.Append("event\n");
                foreach (int i in primaries)
                {
                    Vec3 v = one.Particles.Vertex[i], p = one.Particles.Momentum[i];
                    text.Append(string.Format(number, "{0} {1:R} {2:R} {3:R} {4:R} {5:R} {6:R} {7:R}\n", one.Particles.Pdg[i], v.X, v.Y, v.Z, p.X, p.Y, p.Z, one.Particles.Time[i]));
                    count++;
                }
            }
            if (kept.Count == 0)
            {
                Status = "There are no generator particles to simulate: fire the particle gun first.";
                return false;
            }

            // ---- the geometry, as it stands ----
            GeometryEdits edits = GeometryEdits.For(source);
            List<string> hidden = Settings.WithoutHidden ? GeometryEdits.HiddenParts(shown) : new List<string>();
            string directory = Path.Combine(Toolchain.VarDirectory, "cache", "geant4");
            Directory.CreateDirectory(directory);
            var info = new FileInfo(source);
            string stamp = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Newtonsoft.Json.JsonConvert.SerializeObject(edits)}|{string.Join(",", hidden)}";
            string gdml = Path.Combine(directory, Path.GetFileNameWithoutExtension(source) + "-" + Hash(stamp) + ".gdml");
            if (!File.Exists(gdml) || !File.Exists(gdml + ".parts"))
            {
                GeometryEdits.ExportResult exported = edits.Export(source, gdml, hidden);
                if (!exported.Ok)
                {
                    Status = "The geometry could not be written for Geant4: " + exported.Problem;
                    return false;
                }
            }
            geometrySaid = Path.GetFileName(source) + (edits.IsEmpty ? "" : ", changed: " + edits.Summary()) +
                           (hidden.Count > 0 ? $", without {hidden.Count} hidden part" + (hidden.Count == 1 ? "" : "s") : "");

            primariesFile = Path.Combine(Path.GetTempPath(), "rootview-primaries-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(primariesFile, text.ToString());
            outputFile = Path.Combine(Path.GetTempPath(), "rootview-geant4-" + Guid.NewGuid().ToString("N") + ".rve");

            // What a session is set up with (and kept for), and what each run asks of it.
            var arguments = new List<string> { "--geometry", gdml, "--parts", gdml + ".parts", "--physics", Settings.PhysicsList, "--threads", Threads.ToString(number) };
            // A seed of 0 asks for one drawn afresh for this run (Geant4's engine itself refuses 0).
            long seedNow = Settings.Seed > 0 ? Settings.Seed : new System.Random().Next(1, int.MaxValue);
            var perRun = new List<string>
            {
                "--primaries", primariesFile, "--out", outputFile, "--seed", seedNow.ToString(number),
                "--min-kinetic", Settings.MinKineticMeV.ToString("R", number), "--max-time", Settings.MaxTimeNs.ToString("R", number),
            };
            // ---- the field ----
            ToolchainSettings.SavedField field = FieldTools.Settings;
            string fieldSaid = "no field";
            if (field.Source == FieldSource.Map && File.Exists(field.MapPath ?? string.Empty))
            {
                arguments.Add("--map");
                arguments.Add(field.MapPath);
                arguments.Add("--scale");
                arguments.Add(field.Scale.ToString("R", number));
                fieldSaid = Path.GetFileName(field.MapPath);
            }
            else if (field.Source == FieldSource.Uniform)
            {
                arguments.Add("--field");
                arguments.Add("0,0," + field.Tesla.ToString("R", number));
                fieldSaid = $"uniform {field.Tesla:G4} T" + (field.Limited ? " (everywhere: Geant4 is not told of the cylinder)" : "");
            }

            generated = kept;
            sources = from;
            string bridge = BridgePath;
            startedAt = EditorApplication.timeSinceStartup;
            LastFailed = false;
            string what = $"{kept.Count} event" + (kept.Count == 1 ? "" : "s") + $" ({count} primaries) in {geometrySaid}; field: {fieldSaid}";
            if (!BridgeServes)
            {
                // A bridge built before sessions: one process per run, as before.
                var once = new List<string> { "run" };
                once.AddRange(arguments);
                once.AddRange(perRun);
                Status = "Geant4 is simulating " + what;
                task = Task.Run(() => BridgeClient.Run(bridge, once, 60 * 60 * 1000));
                return true;
            }
            var serve = new List<string> { "serve" };
            serve.AddRange(arguments);
            if (session == null || !session.Alive || session.Key != string.Join("\t", serve))
            {
                EndSession(); // another geometry, field or physics list: another session
                session = new BridgeSession(bridge, serve);
            }
            BridgeSession using_ = session;
            bool starting = using_.Ready == null;
            Status = (starting ? "Starting Geant4 (geometry, physics and data, once for this geometry and field), then simulating " : "Geant4 is simulating ") + what;
            var request = new List<string> { "run" };
            request.AddRange(perRun);
            task = Task.Run(() => using_.Request(request, 60 * 60 * 1000));
            return true;
        }

        private static int IndexOf(Physics.Event one)
        {
            for (int i = 0; i < EventPlayer.Events.Count; i++)
                if (ReferenceEquals(EventPlayer.Events[i], one)) return i;
            return -1;
        }

        private static string Hash(string text)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                return BitConverter.ToString(bytes, 0, 5).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        // The run is waited for off the main thread; its result is taken up here, on it.
        private static void Poll()
        {
            if (task == null || !task.IsCompleted) return;
            BridgeResult result = task.Status == TaskStatus.RanToCompletion ? task.Result : new BridgeResult { Error = task.Exception != null ? task.Exception.GetBaseException().Message : "the run was stopped" };
            task = null;
            LastLog = (result.Stderr ?? string.Empty).Trim();
            // a session keeps only the tail of what Geant4 wrote: begin it at a whole line
            int cut = LastLog.IndexOf('\n');
            if (session != null && cut > 0 && cut < 200 && LastLog.Length >= 3900) LastLog = "…" + LastLog.Substring(cut);
            double took = EditorApplication.timeSinceStartup - startedAt;
            try
            {
                if (!result.Ok)
                {
                    LastFailed = true;
                    // A session that has died is started afresh next time; so is one that did not answer in
                    // time — its late answer would be read as the answer to the next run.
                    if (session != null && (!session.Alive || result.TimedOut)) EndSession();
                    if (stopped) { stopped = false; LastFailed = false; Status = "The run was stopped."; return; }
                    Status = "Geant4 did not finish: " + result.Error;
                    Debug.LogWarning("RootView: " + Status + "\n" + result.Stderr);
                    return;
                }
                // The next run takes the next seed: the same particles sent again give another event, not the
                // same one. Only after a run that worked: one that failed is run again as it was.
                if (Settings.Seed > 0)
                {
                    Settings.Seed++;
                    KeepSettings();
                }
                List<Physics.Event> simulated = EventIO.Load(outputFile);
                string source = result.Json.Value<string>("source");
                int replaced = 0, beside = 0;
                Physics.Event firstMade = null;
                for (int i = 0; i < simulated.Count && i < generated.Count; i++)
                {
                    // The theory and the simulation of the same particles, as one event — in the place
                    // of the event simulated (it was added beside it, and looked like a copy).
                    // named for both: where the generation came from, and the simulation ("Particle gun + Geant4 …")
                    string from = generated[i].Header.Source ?? string.Empty;
                    int plus = from.IndexOf(" + ", StringComparison.Ordinal);
                    if (plus >= 0) from = from.Substring(0, plus); // simulated again: the earlier simulation's name goes
                    var header = new EventHeader { Run = generated[i].Header.Run, Number = generated[i].Header.Number, Entry = generated[i].Header.Entry, Source = from.Length > 0 ? from + " + " + source : source, TimeOrigin = 0, Process = generated[i].Header.Process, Timestamp = generated[i].Header.Timestamp };
                    // The generator's particles from a file come without paths: traced through the field, as on reading.
                    Paths.BeamLeadCm = EventTools.Gun.Beams.LeadCm;
                    Physics.Event made = Paths.Fill(EventMerge.Combine(generated[i], simulated[i], header), FieldTools.Current, out _);
                    Physics.Event original = i < sources.Count ? sources[i] : null;
                    // The event simulated is refreshed in its own row: simulated again, its earlier
                    // simulation (and a reconstruction made from it, which no longer matches these hits)
                    // gives way to the new one, instead of a second row that looks like a copy.
                    if (original != null && EventPlayer.Replace(original, made)) { if (HasStage(original, Stage.Simulation)) beside++; else replaced++; }
                    else EventPlayer.Add(made); // no longer kept (forgotten meanwhile): added
                    if (firstMade == null) firstMade = made;
                }
                EventTools.LayerOnDetector();
                EventTools.HitsOnDetector();
                // generation and simulation drawn together: the beams and what was not simulated from
                // the generator, the rest as Geant4 transported it ("simulation takes over")
                if (simulated.Count > 0 && (!EventFilter.Current.Generator || !EventFilter.Current.Simulation))
                {
                    EventFilter.Current.Generator = true;
                    EventFilter.Current.Simulation = true;
                    EventFilter.NotifyChanged();
                }
                int shownAt = firstMade != null ? IndexOf(firstMade) : -1;
                if (shownAt >= 0 && shownAt != EventPlayer.Index) EventPlayer.Show(shownAt, EventPlayer.KeepTime); // brought by the run, not gone to by hand
                JToken seconds = result.Json["seconds"];
                bool reused = result.Json.Value<bool?>("reused") == true;
                string timing = reused
                    ? $"{took:F1} s (Geant4 already running: run {seconds.Value<double>("run"):F1})"
                    : session != null && session.Ready != null
                        ? $"{took:F0} s (Geant4 started: geometry {session.Ready["seconds"]?.Value<double>("geometry"):F1}, first reading of its data {session.Ready["seconds"]?.Value<double>("warm"):F1}; run {seconds.Value<double>("run"):F1})"
                        : $"{took:F0} s (geometry {seconds.Value<double>("geometry"):F1}, run {seconds.Value<double>("run"):F1})";
                Status = $"{source}: {simulated.Count} event" + (simulated.Count == 1 ? "" : "s") + $", {result.Json.Value<long>("particles"):N0} particles, {result.Json.Value<long>("hits"):N0} hits in " +
                         $"{result.Json.Value<int>("collections")} parts, {result.Json.Value<double>("depositedGeV"):F3} GeV deposited; {timing}; {geometrySaid}" +
                         (replaced > 0 ? $"; {replaced} event" + (replaced == 1 ? "" : "s") + " simulated in place" : "") +
                         (beside > 0 ? $"; {beside} event" + (beside == 1 ? "" : "s") + " simulated again, in place" : "") +
                         (result.Json.Value<long>("stoppedPastTime") > 0 ? $"; {result.Json.Value<long>("stoppedPastTime"):N0} tracks stopped at {Settings.MaxTimeNs:G4} ns" : "");
                if (result.Json["warnings"] is JArray warnings && warnings.Count > 0) Debug.LogWarning("RootView: Geant4 warned:\n" + string.Join("\n", warnings));
                SceneView.RepaintAll();
            }
            catch (Exception failure)
            {
                LastFailed = true;
                Status = "What Geant4 wrote could not be read: " + failure.Message;
            }
            finally
            {
                stopped = false;
                foreach (string file in new[] { outputFile, primariesFile })
                    if (!string.IsNullOrEmpty(file) && File.Exists(file)) File.Delete(file);
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
        }
    }
}
