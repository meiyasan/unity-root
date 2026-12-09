using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using RootView.Rendering;
using UnityEditor;

namespace RootView.EditorTools
{
    /// <summary>
    /// Runs what an experiment's <see cref="EventDisplay"/> asks for: its event file shown as it is, or
    /// its reconstruction — the display's command line, run by the user's own shell as a terminal of
    /// theirs runs it (their PATH: an experiment's software environment, conda's…), waited for off the main thread, whose file of
    /// events is then read with every stage it holds. Nothing is installed, started or fetched for it.
    /// </summary>
    [InitializeOnLoad]
    public static class EventDisplayRun
    {
        public static bool Running => task != null;
        public static bool LastFailed { get; private set; }
        /// <summary>How many reconstructions were asked for (this session of scripts), those that could not start included.</summary>
        internal static int Runs { get; private set; }
        /// <summary>What is going on, or how the last run ended, in a line.</summary>
        public static string Status { get; private set; } = string.Empty;
        /// <summary>More about <see cref="Status"/>, for its tooltip.</summary>
        public static string StatusMore { get; private set; } = string.Empty;
        /// <summary>The end of what the last command wrote.</summary>
        public static string LastLog { get; private set; } = string.Empty;
        public static double RunningFor => Running ? EditorApplication.timeSinceStartup - startedAt : 0;

        /// <summary>The exit code of a shell that did not find a program.</summary>
        public const int NotFound = 127;

        private static Task<int> task;
        private static Process process;
        private static EventDisplayCommand command;
        private static string commandNote;
        private static double startedAt;
        // when the line started, by the files' clock: its output is the one written since
        private static DateTime startedUtc;
        private static int progress = -1;
        private static bool stopped;
        // A read of the display's started and not yet ended: its outcome becomes the status when it ends,
        // after what is said before it (the reconstruction that made the file).
        private static bool reading;
        private static string saidBeforeRead = string.Empty;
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
            StatusMore = string.Empty;
            reading = true;
            saidBeforeRead = string.Empty;
            return true;
        }

        // The read's own outcome in place of "Reading …", once it has ended.
        private static void ReadEnded()
        {
            reading = false;
            LastFailed = PodioTools.LastFailed;
            Status = saidBeforeRead + PodioTools.Status;
            saidBeforeRead = string.Empty;
            RootViewWindow.RepaintAll();
        }

        /// <summary>
        /// Starts the display's reconstruction: its command line, run by the user's login shell in the
        /// project's folder. Its file is read when the line ends well. False (and <see cref="Status"/> says
        /// why) if it cannot start: a file missing, a placeholder without a value, no shell.
        /// </summary>
        public static bool Reconstruct(EventDisplay display)
        {
            if (Running) return false;
            Runs++;
            FailingSoFar("The reconstruction could not start."); // until said better (or it starts)
            // of the setup, not of an event: so is what it says, failing before it starts included
            replacing = null;
            OfAnEvent = false;
            string missing = display.Missing();
            if (missing != null) return Fail(missing);
            string output = display.ReconstructionOutput;
            EventDisplayCommand asked = display.Reconstruction(output);
            if (asked == null) return Fail(display.NoReconstruction);
            if (asked.Line == null) return Fail(asked.Problem);
            return Start(display, asked);
        }

        /// <summary>Whether the reconstruction running, or the last one, is of one event of the gun (<see cref="Reconstruct(EventDisplay, Physics.Event)"/>).</summary>
        public static bool OfAnEvent { get; private set; }

        /// <summary>How the last run ended, as it is said: to be put back (<see cref="PutBack"/>) after a run of a line of one's own.</summary>
        public readonly struct Said
        {
            public readonly bool Failed, OfAnEvent;
            public readonly string Status, More, Log;

            public Said(bool failed, bool ofAnEvent, string status, string more, string log)
            {
                Failed = failed;
                OfAnEvent = ofAnEvent;
                Status = status;
                More = more;
                Log = log;
            }
        }

        public static Said Now => new Said(LastFailed, OfAnEvent, Status, StatusMore, LastLog);

        /// <summary>What was said of the last run, said again: nothing must be running.</summary>
        public static void PutBack(Said said)
        {
            if (Running) return;
            LastFailed = said.Failed;
            OfAnEvent = said.OfAnEvent;
            Status = said.Status ?? string.Empty;
            StatusMore = said.More ?? string.Empty;
            LastLog = said.Log ?? string.Empty;
        }

        /// <summary>
        /// What the source of an event reconstructed here ends with: its reconstruction is the one of the
        /// simulation it holds (not one a file brought, beside a simulation made again).
        /// </summary>
        public const string ReconstructedHere = " + reconstruction";

        /// <summary>Whether an event's reconstruction was made here, from the simulation it holds.</summary>
        public static bool IsReconstructedHere(Physics.Event e) =>
            e != null && (e.Header.Source ?? string.Empty).EndsWith(ReconstructedHere, StringComparison.Ordinal);

        /// <summary>Why an event cannot be reconstructed here with a display's command, in a line; null if it can.</summary>
        public static string CannotReconstruct(Physics.Event e, EventDisplay display)
        {
            if (e == null || e.IsEmpty) return "No event.";
            if (!FireRun.OfTheGun(e)) return "An event of a file is shown as the file has it: a reconstruction is run here only on what the particle gun fired and Geant4 simulated.";
            if (!PodioTools.HasStage(e, Physics.Stage.Simulation)) return "Simulate it first (the S): a reconstruction starts from the simulated hits.";
            if (display == null) return "This scene has no experiment's event display, so there is no reconstruction to run (" + Where.ViewerExperiment + ").";
            if (string.IsNullOrWhiteSpace(display.Command)) return display.NoReconstruction;
            return PodioWriter.Unavailable();
        }

        /// <summary>
        /// Reconstructs one event of the particle gun simulated here: the event written as an EDM4hep file
        /// (<see cref="PodioWriter"/>), the display's command run on it ("{input}" that file, "{events}" 1), and
        /// what it writes read back as the event's reconstruction, in its own row (its generation and
        /// simulation kept as they are). False (and <see cref="Status"/> says why) if it cannot start.
        /// </summary>
        public static bool Reconstruct(EventDisplay display, Physics.Event one)
        {
            if (Running || PodioWriter.Writing) return false;
            Runs++;
            FailingSoFar("The reconstruction could not start."); // until said better (or it starts)
            OfAnEvent = true;
            string cannot = CannotReconstruct(one, display);
            if (cannot != null) return Fail(cannot);
            string input = EventInput, output = EventOutput;
            // the generation and simulation alone: a reconstruction made before is not written
            Physics.Event simulated = Physics.EventMerge.Stages(one, stage => stage != Physics.Stage.Reconstruction);
            if (PodioWriter.WriteNow(new[] { simulated }, input, out string problem) == null || problem != null) return Fail(problem);
            EventDisplayCommand asked = display.Reconstruction(output, input, 1);
            if (asked == null) return Fail(display.NoReconstruction);
            if (asked.Line == null) return Fail(asked.Problem);
            asked.Says = $"Reconstructing the gun's event #{one.Header.Entry}…";
            replacing = one;
            OfAnEvent = true;
            if (Start(display, asked)) return true;
            replacing = null;
            return false;
        }

        /// <summary>Where one event of the gun is written to be reconstructed, and where its reconstruction is written: kept, for the line to be run again in a terminal.</summary>
        public static string EventInput => Path.Combine(Toolchain.VarDirectory, "cache", "reconstruction", "gun-event.edm4hep.root");
        public static string EventOutput => Path.Combine(Toolchain.VarDirectory, "cache", "reconstruction", "gun-event.reconstructed.root");

        // The event of the gun whose reconstruction is running: its row takes the result.
        private static Physics.Event replacing;

        /// <summary>The name of the environment variable a command line is handed to the shell in (<see cref="ShellStart"/>).</summary>
        public const string LineVariable = "ROOTVIEW_COMMAND_LINE";

        /// <summary>
        /// How a shell is started on a command line, its output read: the line handed over in the environment
        /// (<see cref="LineVariable"/>) and run by the shell's own eval, exactly as written. (The runtime's
        /// process start reads an argument's backslashes as escapes of its own: \$ \\ \` would not reach the shell.)
        /// </summary>
        public static ProcessStartInfo ShellStart(string shell, string line, bool login)
        {
            var start = new ProcessStartInfo
            {
                FileName = shell,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            if (login) start.ArgumentList.Add("-l");
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add("eval \"$" + LineVariable + "\"");
            start.EnvironmentVariables[LineVariable] = line ?? string.Empty;
            return start;
        }

        private static bool Start(EventDisplay display, EventDisplayCommand asked)
        {
            string shell = Shell();
            if (shell == null) return Fail("No shell to run the line in (bash, zsh). Copy the line above, run it in a terminal, then press Read result.");
            // the reconstruction made before stays until the line writes a new one: a line that fails
            // (its program not found here) leaves it to Read result
            Directory.CreateDirectory(Path.GetDirectoryName(asked.Output));

            // a login shell: the user's profile is read, as a terminal reads it
            ProcessStartInfo start = ShellStart(shell, asked.Line, true);
            start.RedirectStandardError = true;
            start.RedirectStandardInput = true;
            if (!string.IsNullOrEmpty(asked.WorkingDirectory)) start.WorkingDirectory = asked.WorkingDirectory;
            // and the PATH a terminal of theirs has (what their rc files add, too)
            string path = Toolchain.TerminalPath;
            if (!string.IsNullOrEmpty(path)) start.EnvironmentVariables["PATH"] = path;

            lock (log) log.Clear();
            command = asked;
            commandNote = display.CommandNote;
            stopped = false;
            startedAt = EditorApplication.timeSinceStartup;
            startedUtc = DateTime.UtcNow;
            LastFailed = false;
            StatusMore = asked.Line;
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
                return Fail($"The shell ({shell}) could not be started: {e.Message}");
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
                    Kill(run);
                    return -1000;
                }
                run.WaitForExit();
                return run.ExitCode;
            });
            progress = Progress.Start(display.Title, Status, Progress.Options.Indefinite);
            Progress.RegisterCancelCallback(progress, () => { Stop(); return true; });
            return true;
        }

        /// <summary>Stops the line that is running: what the shell started, and the shell.</summary>
        public static void Stop()
        {
            if (process == null) return;
            stopped = true;
            Kill(process);
        }

        // A program the shell started goes on without it: the shell's own are stopped first (pkill -P:
        // its children), then the shell, which may have become the one program itself.
        private static void Kill(Process shell)
        {
            try
            {
                if (shell.HasExited) return;
                const string Pkill = "/usr/bin/pkill";
                if (File.Exists(Pkill))
                {
                    var asking = new ProcessStartInfo(Pkill) { UseShellExecute = false, CreateNoWindow = true };
                    asking.ArgumentList.Add("-TERM");
                    asking.ArgumentList.Add("-P");
                    asking.ArgumentList.Add(shell.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    using (Process stopping = Process.Start(asking)) stopping?.WaitForExit(3000);
                }
                if (!shell.HasExited) shell.Kill();
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        // Shells that read a POSIX line: a line quoted for one is read alike by the others.
        private static readonly string[] PosixShells = { "bash", "zsh", "sh", "ksh", "dash" };

        /// <summary>
        /// The shell the reconstruction's line runs in: the user's own (SHELL) when it reads POSIX lines,
        /// else bash, else sh; null when there is none.
        /// </summary>
        public static string Shell()
        {
            string own = Environment.GetEnvironmentVariable("SHELL");
            if (!string.IsNullOrEmpty(own) && File.Exists(own) && Array.IndexOf(PosixShells, Path.GetFileName(own)) >= 0) return own;
            foreach (string known in new[] { "/bin/bash", "/bin/zsh", "/bin/sh" })
                if (File.Exists(known)) return known;
            return null;
        }

        // A failure said, the run not yet given up (what Fail says, without its answer).
        private static void FailingSoFar(string why)
        {
            LastFailed = true;
            Status = why;
            StatusMore = string.Empty;
        }

        private static bool Fail(string why, string more = null)
        {
            LastFailed = true;
            Status = why;
            StatusMore = more ?? string.Empty;
            reading = false;
            return false;
        }

        private static void Poll()
        {
            if (reading && !PodioTools.Reading) ReadEnded();
            if (task == null || !task.IsCompleted) return;
            int code = task.Status == TaskStatus.RanToCompletion ? task.Result : -1;
            task = null;
            process?.Dispose();
            process = null;
            EventDisplayCommand ended = command;
            command = null;
            double took = EditorApplication.timeSinceStartup - startedAt;
            lock (log) LastLog = log.Length > LogKept ? "…" + log.ToString(log.Length - LogKept, LogKept) : log.ToString();
            var file = ended != null ? new FileInfo(ended.Output) : null;
            bool written = file != null && file.Exists && file.Length > 0 && file.LastWriteTimeUtc >= startedUtc.AddSeconds(-2);
            if (stopped) Fail("Stopped.");
            else if (code == -1000) Fail($"Stopped after {took:F0} s: it took too long.");
            else if (code == NotFound) Fail(NotFoundSaid(LastLog), commandNote);
            else if (code != 0) Fail($"The command ended with an error (code {code}) after {took:F0} s. " + LastLine(), ended?.Line);
            else if (!written) Fail($"The command ended after {took:F0} s without writing {Path.GetFileName(ended?.Output ?? string.Empty)}. " + LastLine(), ended?.Line);
            if (progress >= 0)
            {
                Progress.Finish(progress, LastFailed ? Progress.Status.Failed : Progress.Status.Succeeded);
                progress = -1;
            }
            Physics.Event original = replacing;
            replacing = null;
            EventDisplay display = EventDisplay.OfActiveScene();
            if (!LastFailed && original != null) TakeReconstruction(original, ended, took);
            else if (!LastFailed && display != null)
            {
                if (Read(display, ended.Output))
                {
                    saidBeforeRead = $"Reconstructed in {took:F0} s. ";
                    Status = saidBeforeRead + Status;
                    StatusMore = ended.Line;
                }
            }
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        // The reconstruction of one event of the gun, read back: its reconstructed items put beside the
        // event's own generation and simulation, in the event's row.
        private static void TakeReconstruction(Physics.Event original, EventDisplayCommand ended, double took)
        {
            List<Physics.Event> read = PodioTools.ReadEntries(ended.Output, 0, 1, out string problem);
            if (read == null || read.Count == 0) { Fail(problem ?? $"{Path.GetFileName(ended.Output)} holds no event.", ended.Line); return; }
            Physics.Event made = WithReconstruction(original, read[0]);
            if (made.Count(Physics.ItemKind.Hit, Physics.Stage.Reconstruction) + made.Count(Physics.ItemKind.Track, Physics.Stage.Reconstruction) +
                made.Count(Physics.ItemKind.Cluster, Physics.Stage.Reconstruction) + made.Count(Physics.ItemKind.Particle, Physics.Stage.Reconstruction) == 0)
            {
                Fail($"The command ended after {took:F0} s; what it wrote holds nothing reconstructed.", ended.Line);
                return;
            }
            Physics.Paths.BeamLeadCm = EventTools.Gun.Beams.LeadCm;
            made = Physics.Paths.Fill(made, FieldTools.Current, out _, out _);
            if (!Physics.EventPlayer.Replace(original, made)) Physics.EventPlayer.Add(made); // forgotten meanwhile: added
            for (int i = 0; i < Physics.EventPlayer.Events.Count; i++)
                if (ReferenceEquals(Physics.EventPlayer.Events[i], made)) { Physics.EventPlayer.Show(i, Physics.EventPlayer.KeepTime); break; } // brought by the run, not gone to by hand
            if (!Physics.EventFilter.Current.Reconstruction)
            {
                Physics.EventFilter.Current.Reconstruction = true;
                Physics.EventFilter.NotifyChanged();
            }
            LastFailed = false;
            Status = $"Reconstructed in {took:F0} s: the gun's event #{original.Header.Entry}, {made.Count(Physics.ItemKind.Hit, Physics.Stage.Reconstruction):N0} reconstructed hits, " +
                     $"{made.Count(Physics.ItemKind.Track, Physics.Stage.Reconstruction):N0} tracks, in its row.";
            StatusMore = ended.Line;
            SceneView.RepaintAll();
        }

        /// <summary>
        /// An event with the reconstruction of another in place of its own: the first's generation and simulation
        /// as they are, then the reconstructed items of the second (and the numbers its file keeps beside them). A
        /// link from a reconstructed item to the second's simulation is not kept: that simulation is the first's
        /// as a file holds it, item for item another list. The event's source says it was reconstructed here.
        /// </summary>
        public static Physics.Event WithReconstruction(Physics.Event simulated, Physics.Event reconstructed)
        {
            Physics.EventHeader header = simulated.Header;
            string source = header.Source ?? string.Empty;
            if (source.EndsWith(ReconstructedHere, StringComparison.Ordinal)) source = source.Substring(0, source.Length - ReconstructedHere.Length);
            header.Source = source + ReconstructedHere;
            if (reconstructed.Header.Values != null) header.Values = reconstructed.Header.Values;
            return Physics.EventMerge.Combine(Physics.EventMerge.Stages(simulated, stage => stage != Physics.Stage.Reconstruction),
                Physics.EventMerge.StageOnly(reconstructed, Physics.Stage.Reconstruction), header);
        }

        // What shells say of a program they did not find: zsh "command not found: name"; bash
        // "name: command not found"; sh "name: not found".
        private static readonly Regex NotFoundZsh = new Regex(@"command not found: (\S+)", RegexOptions.CultureInvariant);
        private static readonly Regex NotFoundOthers = new Regex(@"([^\s:]+): (?:command )?not found", RegexOptions.CultureInvariant);

        /// <summary>What to say when the shell did not find a program of the line (code 127), from what it wrote.</summary>
        public static string NotFoundSaid(string written)
        {
            string program = null;
            string[] lines = (written ?? string.Empty).Split('\n');
            for (int i = lines.Length - 1; i >= 0 && program == null; i--)
            {
                Match match = NotFoundZsh.Match(lines[i]);
                if (!match.Success) match = NotFoundOthers.Match(lines[i]);
                if (match.Success) program = match.Groups[1].Value;
            }
            return (program != null ? $"{program} was not found (exit code {NotFound}): it is not on this shell's PATH." : $"A program of the command was not found (exit code {NotFound}).")
                + " Copy the line above, run it in a terminal where it is found, then press Read result.";
        }

        // The last thing the command said that says something.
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
