using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using RootView.Rendering;
using UnityEditor;

namespace RootView.EditorTools
{
    /// <summary>
    /// Runs what an experiment's <see cref="EventDisplay"/> asks for: its event file shown as it is, or
    /// its reconstruction — a program of the experiment's own (in a container, say), waited for off the
    /// main thread, whose file of events is then read with every stage it holds.
    /// </summary>
    [InitializeOnLoad]
    public static class EventDisplayRun
    {
        public static bool Running => task != null;
        public static bool LastFailed { get; private set; }
        /// <summary>What is going on, or how the last run ended, in a line.</summary>
        public static string Status { get; private set; } = string.Empty;
        /// <summary>The end of what the last program wrote.</summary>
        public static string LastLog { get; private set; } = string.Empty;
        public static double RunningFor => Running ? EditorApplication.timeSinceStartup - startedAt : 0;

        private static Task<int> task;
        private static Process process;
        private static EventDisplayCommand command;
        private static int events;
        private static double startedAt;
        private static int progress = -1;
        private static bool stopped;
        private static readonly StringBuilder log = new StringBuilder();
        private const int LogKept = 6000;

        static EventDisplayRun()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update += Poll;
            // A reload forgets the run: the program is not left going on with nobody waiting for it.
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
        }

        /// <summary>The display's event file read as it is, in place of the events kept. False (and <see cref="Status"/> says why) if it cannot.</summary>
        public static bool Show(EventDisplay display) => Read(display, display.EventFile);

        /// <summary>The reconstruction made before, read again.</summary>
        public static bool ShowReconstruction(EventDisplay display) => Read(display, display.ReconstructionOutput);

        private static bool Read(EventDisplay display, string file)
        {
            string full = ExperimentScene.Absolute(file);
            if (string.IsNullOrEmpty(full) || !File.Exists(full)) return Fail("No such file of events: " + full);
            PodioTools.Choose(full);
            if (PodioTools.LastFailed) return Fail(PodioTools.Status);
            int some = Math.Max(1, display.Events);
            // read as it is, and Read goes on from there (the gun's own choice of simulation is left alone)
            EventTools.FireSettings.GenerateFrom = 1;
            EventTools.FireSettings.GenerationEntry = some;
            if (!FireRun.StartFromFile(0, some, true)) return Fail(PodioTools.Status);
            LastFailed = false;
            Status = PodioTools.Status;
            return true;
        }

        /// <summary>Starts the display's reconstruction; its file is read when the program ends well.</summary>
        public static bool Reconstruct(EventDisplay display)
        {
            if (Running) return false;
            string missing = display.Missing();
            if (missing != null) return Fail(missing);
            string output = display.ReconstructionOutput;
            EventDisplayCommand asked = display.Reconstruction(output);
            if (asked == null) return Fail(display.NoReconstruction);
            string program = Toolchain.Find(asked.Program);
            if (program == null) return Fail($"\"{asked.Program}\" was not found on this computer.");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            if (File.Exists(output)) File.Delete(output);

            var start = new ProcessStartInfo
            {
                FileName = program,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
            };
            if (!string.IsNullOrEmpty(asked.WorkingDirectory)) start.WorkingDirectory = asked.WorkingDirectory;
            foreach (string argument in asked.Arguments) start.ArgumentList.Add(argument);
            // the program's own helpers (a credential helper, a compose plug-in) are found as a terminal finds them
            string path = Toolchain.TerminalPath;
            if (!string.IsNullOrEmpty(path)) start.EnvironmentVariables["PATH"] = path;

            lock (log) log.Clear();
            command = asked;
            events = Math.Max(1, display.Events);
            stopped = false;
            startedAt = EditorApplication.timeSinceStartup;
            LastFailed = false;
            Status = string.IsNullOrEmpty(asked.Says) ? "Reconstructing…" : asked.Says;
            var run = new Process { StartInfo = start };
            DataReceivedEventHandler keep = (_, e) =>
            {
                if (e.Data == null) return;
                lock (log)
                {
                    log.AppendLine(e.Data);
                    if (log.Length > 2 * LogKept) log.Remove(0, log.Length - LogKept);
                }
            };
            run.OutputDataReceived += keep;
            run.ErrorDataReceived += keep;
            try
            {
                run.Start();
            }
            catch (Exception e)
            {
                run.Dispose();
                command = null;
                return Fail($"\"{asked.Program}\" could not be started: {e.Message}");
            }
            run.BeginOutputReadLine();
            run.BeginErrorReadLine();
            run.StandardInput.Close();
            process = run;
            int timeout = Math.Max(10, asked.TimeoutSeconds) * 1000;
            task = Task.Run(() =>
            {
                if (!run.WaitForExit(timeout))
                {
                    try { run.Kill(); } catch (InvalidOperationException) { }
                    return -1000;
                }
                run.WaitForExit();
                return run.ExitCode;
            });
            progress = Progress.Start(display.Title, Status, Progress.Options.Indefinite);
            Progress.RegisterCancelCallback(progress, () => { Stop(); return true; });
            return true;
        }

        /// <summary>Stops the program that is running.</summary>
        public static void Stop()
        {
            if (process == null) return;
            stopped = true;
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }

        private static bool Fail(string why)
        {
            LastFailed = true;
            Status = why;
            return false;
        }

        private static void Poll()
        {
            if (task == null || !task.IsCompleted) return;
            int code = task.Status == TaskStatus.RanToCompletion ? task.Result : -1;
            task = null;
            process?.Dispose();
            process = null;
            EventDisplayCommand ended = command;
            command = null;
            double took = EditorApplication.timeSinceStartup - startedAt;
            lock (log) LastLog = log.Length > LogKept ? "…" + log.ToString(log.Length - LogKept, LogKept) : log.ToString();
            bool written = ended != null && File.Exists(ended.Output) && new FileInfo(ended.Output).Length > 0;
            if (stopped) Fail("Stopped.");
            else if (code == -1000) Fail($"Stopped after {took:F0} s: it took too long.");
            else if (code != 0 || !written) Fail((code != 0 ? $"The program ended with an error (code {code})" : "The program wrote no file of events") + $" after {took:F0} s. " + LastLine());
            if (progress >= 0)
            {
                Progress.Finish(progress, LastFailed ? Progress.Status.Failed : Progress.Status.Succeeded);
                progress = -1;
            }
            EventDisplay display = EventDisplay.OfActiveScene();
            if (!LastFailed && display != null)
            {
                if (Read(display, ended.Output)) Status = $"Reconstructed in {took:F0} s: {Path.GetFileName(ended.Output)}.";
            }
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        // The last thing the program said that says something.
        private static string LastLine()
        {
            string[] lines = LastLog.Split('\n');
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i].Trim();
                if (line.Length > 0) return line.Length > 300 ? line.Substring(0, 300) + "…" : line;
            }
            return string.Empty;
        }
    }
}
