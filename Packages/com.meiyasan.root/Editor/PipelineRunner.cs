using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RootView.Rendering;

namespace RootView.EditorTools
{
    /// <summary>
    /// Runs an experiment's steps here, one after another, each a process of its own: the step's line as the runner runs it
    /// (<see cref="PlannedStep.AsItRuns"/>: Set up, then a cd into the run's working folder and the line, all within Run in)
    /// handed to the user's login shell (<see cref="ShellStart"/>), with the PATH a terminal of theirs has. Each step's record
    /// and log are kept in the run's records folder (&lt;id&gt;.state, &lt;id&gt;.log, both streams), as the script for the
    /// cluster keeps them. A step ends well when its program exits with 0 and every file it writes is there, not empty, and
    /// written since it started; the first that does not ends the chain, and the steps after it are not run. A display that
    /// declares no steps runs its whole command the same way, as one process without a record. What each step writes is
    /// also kept, its last lines said what they are, to be shown as they come (<see cref="RunLog"/>, <see cref="RunningLog"/>,
    /// <see cref="Chain.LogAt"/>). The editor polls it (<see cref="EventDisplayRun"/>), and is asked to draw RootView's
    /// windows again as lines come, at most four times a second; a test waits for it (<see cref="Wait"/>).
    /// </summary>
    public static class PipelineRunner
    {
        /// <summary>The name of the environment variable a line is handed to the shell in (<see cref="ShellStart"/>).</summary>
        public const string LineVariable = "ROOTVIEW_COMMAND_LINE";

        /// <summary>The exit code of a shell that did not find a program.</summary>
        public const int NotFound = 127;

        /// <summary>Where Run in and Set up are set, for what is said.</summary>
        public const string PipelineWhere = Where.ViewerExperiment + " > Expand > Pipeline";

        /// <summary>
        /// What brings back what the lines of the event file's steps make when they were run elsewhere, as said after "run them
        /// where it is, " (<see cref="Chain.Then"/>).
        /// </summary>
        public const string ThenReadResult = "then press Read result";

        /// <summary>
        /// Why a step was stopped when the scripts were reloaded, as its record keeps it (<see cref="StepRecord.Why"/>:
        /// why=reload). A Stop of the user's keeps no why.
        /// </summary>
        public const string StoppedByReload = StepRecord.WhyReload;

        /// <summary>Why a step was stopped when the editor closed, as its record keeps it (<see cref="StepRecord.Why"/>: why=quit).</summary>
        public const string StoppedByQuit = StepRecord.WhyQuit;

        // What a step's wait gives back when its time ran out.
        private const int TimedOut = -1000;

        // How much of what a step writes is kept to be shown (all of it goes to its log).
        private const int LogKept = 6000;

        /// <summary>The line a step's log is given when the user stops it (<see cref="Stop"/>), or the editor does (<see cref="StopNow"/>).</summary>
        public const string StoppedMark = "■ Stopped";

        // ---- the shell ---------------------------------------------------------------------------------

        /// <summary>
        /// How a shell is started on a line, its output read: the line handed over in the environment (<see cref="LineVariable"/>)
        /// and run by the shell's own eval, exactly as written. (The runtime's process start reads an argument's backslashes as
        /// escapes of its own: \$ \\ \` would not reach the shell.)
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

        // Shells that read a POSIX line: a line quoted for one is read alike by the others.
        private static readonly string[] PosixShells = { "bash", "zsh", "sh", "ksh", "dash" };

        /// <summary>The shell lines run in: the user's own (SHELL) when it reads POSIX lines, else bash, else sh; null when there is none.</summary>
        public static string Shell()
        {
            string own = Environment.GetEnvironmentVariable("SHELL");
            if (!string.IsNullOrEmpty(own) && File.Exists(own) && Array.IndexOf(PosixShells, Path.GetFileName(own)) >= 0) return own;
            foreach (string known in new[] { "/bin/bash", "/bin/zsh", "/bin/sh" })
                if (File.Exists(known)) return known;
            return null;
        }

        /// <summary>The shell's name, as said ("zsh"); "your shell" when there is none.</summary>
        public static string ShellName
        {
            get
            {
                string shell = Shell();
                return shell != null ? Path.GetFileName(shell) : "your shell";
            }
        }

        // ---- where an experiment's steps run: Run in and Set up ----------------------------------------

        /// <summary>
        /// Run in and Set up of an experiment on this computer, as plans take them (<see cref="Pipeline.RunnerOf"/>): the user's
        /// own, kept in their settings (<see cref="UsersRunner"/>), once the editor has loaded. A test stands its own in
        /// ("sh -c {line}") and puts back what it found.
        /// </summary>
        public static Func<string, (string RunIn, string SetUp)> RunnerOf
        {
            get => Pipeline.RunnerOf;
            set => Pipeline.RunnerOf = value;
        }

        private static readonly Dictionary<string, (string RunIn, string SetUp, string Tools, long At)> runners = new Dictionary<string, (string, string, string, long)>();

        /// <summary>Run in and Set up as the user keeps them for an experiment on this computer (<see cref="Toolchain.Runner"/>), read again at most once a second.</summary>
        public static (string RunIn, string SetUp) UsersRunner(string experiment)
        {
            (string RunIn, string SetUp, string Tools) kept = Kept(experiment);
            return (kept.RunIn, kept.SetUp);
        }

        /// <summary>
        /// Run in and Set up as an experiment's steps run with them (<see cref="Pipeline.RunnerOf"/>): the user's
        /// (<see cref="UsersRunner"/>), an empty Set up standing for the lines RootView finds its tools after ("toolsSetUp" in
        /// the user's settings: an environment's setup.sh), written once for both.
        /// </summary>
        public static (string RunIn, string SetUp) StepsRunner(string experiment)
        {
            (string RunIn, string SetUp, string Tools) kept = Kept(experiment);
            return (kept.RunIn, StepsSetUp(kept.SetUp, kept.Tools));
        }

        /// <summary>The Set up a step runs after: the experiment's own, or, when it has none, <paramref name="tools"/> (the tools' set-up).</summary>
        public static string StepsSetUp(string own, string tools) =>
            !string.IsNullOrWhiteSpace(own) ? own : tools?.Trim() ?? string.Empty;

        /// <summary>The lines RootView finds its tools after ("toolsSetUp"), which an experiment's steps run after when its Set up is empty.</summary>
        public static string ToolsSetUp(string experiment) => Kept(experiment).Tools;

        private static (string RunIn, string SetUp, string Tools) Kept(string experiment)
        {
            string key = experiment ?? string.Empty;
            long now = Stopwatch.GetTimestamp();
            lock (runners)
                if (runners.TryGetValue(key, out (string RunIn, string SetUp, string Tools, long At) kept) && now - kept.At < Stopwatch.Frequency)
                    return (kept.RunIn, kept.SetUp, kept.Tools);
            ToolchainSettings settings = ToolchainSettings.Load();
            ToolchainSettings.SavedRunner saved = settings.RunnerOf(key);
            (string RunIn, string SetUp, string Tools) found = (saved.RunIn ?? string.Empty, saved.SetUp ?? string.Empty, settings.ToolsSetUp?.Trim() ?? string.Empty);
            lock (runners) runners[key] = (found.RunIn, found.SetUp, found.Tools, now);
            return found;
        }

        /// <summary>Keeps Run in and Set up for an experiment, for the user on this computer (<see cref="Toolchain.SetRunner"/>): plans take them at once.</summary>
        public static void SetRunner(string experiment, string runIn, string setUp)
        {
            Toolchain.SetRunner(experiment, runIn, setUp);
            lock (runners) runners.Remove(experiment ?? string.Empty);
        }

        // ---- a chain of steps ------------------------------------------------------------------------

        // One process of a chain: a planned step, or a display's whole command.
        internal sealed class Turn
        {
            public PlannedStep Step;      // null: a display's whole command (no record)
            public string Title;          // "Merge"; "the command"
            public string Program;        // what the line runs first ("mixer"); null: not known
            public string Line;           // the line as filled in, as a terminal runs it
            public string Runs;           // what the shell is given: Set up, the cd, the line, within Run in
            public string Folder;         // where it runs: made before it starts
            public string RecordFile, LogFile;
            public int Timeout = 3600;
            public readonly List<KeyValuePair<string, string>> Writes = new List<KeyValuePair<string, string>>();
            // its last lines, as they come: filled from its output threads, read by what shows them
            public readonly RunLog Lines = new RunLog();
            // how it went
            public string State;          // a StepRecord state once it ended; null: not run
            public double Seconds;
            public int? Exit;
        }

        /// <summary>
        /// Steps run one after another, and how they went: made of a plan's steps (each with its record and log) or of a
        /// display's whole command, started by <see cref="Start"/>; <see cref="Ended"/> is told on the main thread once it is over.
        /// </summary>
        public sealed class Chain
        {
            internal readonly List<Turn> Turns = new List<Turn>();

            /// <summary>
            /// The steps of a plan, in the order given (the plan's own order is theirs): each runs its line as it runs
            /// (<see cref="AsItRuns"/>) in the plan's working folder, judged by the files it writes, its record and log in
            /// the plan's records folder. <see cref="Problem"/> says why it cannot start (a step whose line cannot be made).
            /// </summary>
            public Chain(Pipeline plan, IEnumerable<PlannedStep> steps)
            {
                Plan = plan ?? throw new ArgumentNullException(nameof(plan));
                RunIn = plan.RunIn ?? string.Empty;
                Project = plan.Project ?? string.Empty;
                if (steps == null) return;
                foreach (PlannedStep step in steps)
                {
                    if (step == null) continue;
                    string runs = AsItRuns(plan, step, out string problem);
                    string line = step.Command?.Line;
                    if (Problem == null && (line == null || runs == null))
                        Problem = step.Step.Title + ": " + (step.Command?.Problem ?? problem ?? step.Cannot ?? "its line cannot be made.");
                    var turn = new Turn
                    {
                        Step = step,
                        Title = step.Step.Title,
                        Program = step.Step.Program ?? Pipeline.ProgramOf(line),
                        Line = line ?? string.Empty,
                        Runs = runs ?? string.Empty,
                        Folder = plan.WorkingFolder,
                        RecordFile = step.RecordFile ?? Path.Combine(plan.Records, step.Step.Id + ".state"),
                        LogFile = step.LogFile ?? Path.Combine(plan.Records, step.Step.Id + ".log"),
                        Timeout = step.Step.TimeoutSeconds,
                    };
                    foreach (KeyValuePair<string, string> written in step.Writes) turn.Writes.Add(written);
                    Turns.Add(turn);
                }
            }

            /// <summary>
            /// A display's whole command (a display that declares no steps): one process, its line run as it is in the
            /// command's folder, judged by its output; no record is kept. The texts said of it are those of before steps.
            /// </summary>
            public Chain(EventDisplayCommand command)
            {
                if (command == null) throw new ArgumentNullException(nameof(command));
                if (command.Line == null) Problem = command.Problem ?? "There is no command.";
                var turn = new Turn
                {
                    Title = "the command",
                    Program = Pipeline.ProgramOf(command.Line),
                    Line = command.Line ?? string.Empty,
                    Runs = command.Line ?? string.Empty,
                    Folder = command.WorkingDirectory,
                    Timeout = command.TimeoutSeconds,
                };
                if (!string.IsNullOrEmpty(command.Output)) turn.Writes.Add(new KeyValuePair<string, string>("output", command.Output));
                Turns.Add(turn);
            }

            /// <summary>The plan the steps are of; null for a display's whole command.</summary>
            public Pipeline Plan { get; }

            /// <summary>Why it cannot start, before anything runs; null when it can.</summary>
            public string Problem { get; }

            /// <summary>What is going on, said while it runs ("Reconstructing 3 events of pions…").</summary>
            public string Says = string.Empty;

            /// <summary>What it does, in a word or two, for the lines that say what runs ("Reconstructing · Merge (1 of 2) · 3 s").</summary>
            public string Doing = "Reconstructing";

            /// <summary>What the experiment says of the programs its lines need (<see cref="EventDisplay.CommandNote"/>): said with a program not found.</summary>
            public string Note;

            /// <summary>What the experiment knows of a step's failure (<see cref="EventDisplay.SaidOfFailure"/>); null: nothing.</summary>
            public Func<PlannedStep, int, string, string> SaidOfFailure;

            /// <summary>
            /// What the experiment knows a line of a step's log to be (<see cref="EventDisplay.KindOfLogLine"/>); null, or null
            /// from it: as RootView reads it (<see cref="LogKinds"/>). Called off the main thread, once for each line a step
            /// writes (the step null for a display's whole command).
            /// </summary>
            public Func<PlannedStep, string, LogLineKind?> KindOfLine;

            /// <summary>Told on the main thread once the chain is over, whichever way it ended (not when the scripts are reloaded).</summary>
            public Action<Chain> Ended;

            /// <summary>
            /// What brings back what its lines make once they were run elsewhere (copied into a terminal where the programs
            /// are), as said when they cannot run here: <see cref="ThenReadResult"/> for the event file's steps, "then press Read
            /// back into Collision 13 (…)" for a fired event's; null: nothing brings it back, and copying them is not offered.
            /// </summary>
            public string Then = ThenReadResult;

            /// <summary>Whether its steps are those of a plan of the same run as <paramref name="plan"/>: the same records folder.</summary>
            public bool IsOf(Pipeline plan) =>
                Plan != null && plan != null && !string.IsNullOrEmpty(Plan.Records) && !string.IsNullOrEmpty(plan.Records) && SamePath(Plan.Records, plan.Records);

            /// <summary>Run in, as the steps run within it; empty: the login shell alone.</summary>
            public string RunIn { get; } = string.Empty;

            /// <summary>The project's folder: records keep paths from it.</summary>
            public string Project { get; } = string.Empty;

            /// <summary>How many steps it runs.</summary>
            public int Count => Turns.Count;

            /// <summary>The step running (counted from 0); once over, the last that ran.</summary>
            public int At { get; internal set; }

            /// <summary>Whether it failed or was stopped: the steps after <see cref="At"/> were not run.</summary>
            public bool Failed { get; internal set; }

            /// <summary>Whether it was stopped: by Stop, by its time running out, or by the scripts reloading.</summary>
            public bool Stopped { get; internal set; }

            /// <summary>How it failed, in a line for the user; empty when it ended well (the caller says what came of it).</summary>
            public string Said { get; internal set; } = string.Empty;

            /// <summary>The line of the step it failed at, as it ran; once it ended well, the lines of every step that ran, joined.</summary>
            public string Line { get; internal set; } = string.Empty;

            /// <summary>The end of what the last step that ran wrote.</summary>
            public string Log { get; internal set; } = string.Empty;

            /// <summary>How long it took, all of it.</summary>
            public double Seconds { get; internal set; }

            /// <summary>Whether it was made of a display's whole command (no steps, no records).</summary>
            public bool OfACommand => Plan == null;

            /// <summary>A step of the chain, by its place; null for a display's whole command.</summary>
            public PlannedStep StepAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Step : null;

            /// <summary>A step's title, by its place.</summary>
            public string TitleAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Title : string.Empty;

            /// <summary>A step's program, by its place; null: not known.</summary>
            public string ProgramAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Program : null;

            /// <summary>How a step ended (a <see cref="StepRecord"/> state), by its place; null: not run.</summary>
            public string StateAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].State : null;

            /// <summary>How long a step took, by its place.</summary>
            public double SecondsAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Seconds : 0;

            /// <summary>The exit code a step ended with, by its place; null: not run, stopped, or out of time.</summary>
            public int? ExitAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Exit : null;

            /// <summary>A step's line as filled in (what a terminal runs), by its place.</summary>
            public string LineAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Line : string.Empty;

            /// <summary>A step's line as the runner runs it (Set up, the cd, within Run in), by its place.</summary>
            public string RunsAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Runs : string.Empty;

            /// <summary>
            /// The last lines a step wrote, both streams, by its place (<see cref="RunLog"/>): filled as it runs, kept once it
            /// ended, emptied when the chain starts again; null: no such step.
            /// </summary>
            public RunLog LogAt(int i) => i >= 0 && i < Turns.Count ? Turns[i].Lines : null;

            /// <summary>A step's log file, every line it wrote whole, by its place; null for a display's whole command, which keeps none.</summary>
            public string LogFileAt(int i) => i >= 0 && i < Turns.Count && Turns[i].Step != null ? Turns[i].LogFile : null;

            /// <summary>The place of a step of a plan in the chain (the same record); -1: not one of its steps.</summary>
            public int PlaceOf(PlannedStep step)
            {
                if (step == null || string.IsNullOrEmpty(step.RecordFile)) return -1;
                for (int i = 0; i < Turns.Count; i++)
                    if (Turns[i].Step != null && !string.IsNullOrEmpty(Turns[i].RecordFile) && SamePath(Turns[i].RecordFile, step.RecordFile)) return i;
                return -1;
            }

            /// <summary>The lines of all its steps, joined as one command (what a terminal runs).</summary>
            public string Lines
            {
                get
                {
                    var lines = new List<string>();
                    foreach (Turn turn in Turns) lines.Add(turn.Line);
                    return Pipeline.Joined(lines);
                }
            }

            /// <summary>Whether a step of the chain writes a variable's file ("output").</summary>
            public bool Writes(string variable)
            {
                foreach (Turn turn in Turns)
                    foreach (KeyValuePair<string, string> written in turn.Writes)
                        if (string.Equals(written.Key, variable, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            /// <summary>The file a variable's step wrote, by its variable; null when no step of the chain writes it.</summary>
            public string FileOf(string variable)
            {
                for (int i = Turns.Count - 1; i >= 0; i--)
                    foreach (KeyValuePair<string, string> written in Turns[i].Writes)
                        if (string.Equals(written.Key, variable, StringComparison.OrdinalIgnoreCase)) return written.Value;
                return null;
            }

            /// <summary>What it took, all of it and each step that ran: "53 s: Merge 12 s, Reconstruct 41 s" (one step: "12 s").</summary>
            public string Took
            {
                get
                {
                    var each = new List<string>();
                    for (int i = 0; i < Turns.Count; i++)
                        if (Turns[i].State != null) each.Add(Turns[i].Title + " " + PipelineRunner.Took(Turns[i].Seconds));
                    return PipelineRunner.Took(Seconds) + (each.Count > 1 ? ": " + string.Join(", ", each) : string.Empty);
                }
            }

            /// <summary>The titles of the steps, joined as said: "Merge then Reconstruct".</summary>
            public string Titles
            {
                get
                {
                    var titles = new List<string>();
                    foreach (Turn turn in Turns) titles.Add(turn.Title);
                    return string.Join(" then ", titles);
                }
            }

            // The lines of the steps that ran, as one command.
            internal string LinesRun
            {
                get
                {
                    var lines = new List<string>();
                    foreach (Turn turn in Turns)
                        if (turn.State != null) lines.Add(turn.Line);
                    return Pipeline.Joined(lines);
                }
            }
        }

        /// <summary>
        /// A step's line as the runner runs it: <see cref="PlannedStep.AsItRuns"/>, else its filled line wrapped as the plan says
        /// (<see cref="Pipeline.Wrap(string, string, string, string, IReadOnlyDictionary{string, string}, out string)"/>: Set up,
        /// then the cd into the plan's working folder, within Run in). Null, and why, when it cannot be made.
        /// </summary>
        public static string AsItRuns(Pipeline plan, PlannedStep step, out string problem)
        {
            problem = null;
            if (step == null) return null;
            if (!string.IsNullOrEmpty(step.AsItRuns)) return step.AsItRuns;
            if (step.Command?.Line == null)
            {
                problem = step.Command?.Problem ?? step.Cannot ?? "Its line cannot be made.";
                return null;
            }
            return Pipeline.Wrap(step.Command.Line, plan?.WorkingFolder, plan?.SetUp, plan?.RunIn, ValuesOf(plan), out problem);
        }

        /// <summary>Every variable of a plan with its value as the run has it, by name (what Run in's {names} are filled from).</summary>
        public static Dictionary<string, string> ValuesOf(Pipeline plan)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (plan == null) return values;
            foreach (CommandVariable one in plan.Variables)
                if (one != null && one.Named && !string.IsNullOrEmpty(one.Name)) values[one.Name] = plan.Value(one.Name);
            return values;
        }

        // ---- running -----------------------------------------------------------------------------------

        private static Chain running;
        private static Turn turn;
        private static Process process;
        private static Task<int> waiting;
        private static StreamWriter logWriter;
        private static readonly StringBuilder tail = new StringBuilder();
        private static readonly Stopwatch chainClock = new Stopwatch(), stepClock = new Stopwatch();
        private static DateTime startedUtc;
        // read by the step's waiting thread: once stopped, what its shell left behind is not waited for
        private static volatile bool stopping;
        // set by it: the shell had ended, but a program its line left in the background still held the output open
        private static volatile bool leftGoing;
        private static long flushedAt;
        // what Stop asked of the step's processes, off the main thread: the process is not let go before it is done
        private static Task killing;
        // every line kept since the scripts were loaded; when they last made RootView's windows draw again, and how many by then
        private static long linesAdded, repaintedAt, linesRepainted;

        /// <summary>Whether a chain runs.</summary>
        public static bool Running => running != null;

        /// <summary>The chain running; null: none.</summary>
        public static Chain Current => running;

        /// <summary>The chain that ran last, once over; null: none yet (this session of scripts).</summary>
        public static Chain Last { get; private set; }

        /// <summary>
        /// Puts back the chain that ran last as a test found it, once its own runs are over (not while one runs): a test's run
        /// is not the user's last, whose failed step the Pipeline block opens on its log.
        /// </summary>
        internal static void PutBackLast(Chain last)
        {
            if (running == null) Last = last;
        }

        /// <summary>The step running now; null when none runs, or a display's whole command runs.</summary>
        public static PlannedStep Step => running != null ? turn?.Step : null;

        /// <summary>The last lines of the step running, as they come (<see cref="RunLog"/>); null when nothing runs.</summary>
        public static RunLog RunningLog => running != null ? turn?.Lines : null;

        /// <summary>How many lines every step has written since the scripts were loaded: it changes as lines come, for what shows them to be drawn again.</summary>
        public static long LinesAdded => Interlocked.Read(ref linesAdded);

        /// <summary>How long the chain running has run, seconds; 0 when none runs.</summary>
        public static double RunningFor => running != null ? chainClock.Elapsed.TotalSeconds : 0;

        /// <summary>How long the step running has run, seconds; 0 when none runs.</summary>
        public static double StepRunningFor => running != null ? stepClock.Elapsed.TotalSeconds : 0;

        /// <summary>The step running and its place: "Reconstruct (2 of 2)", "Merge" alone; empty when nothing runs, or a display's whole command runs.</summary>
        public static string StepSaid
        {
            get
            {
                if (running == null || turn == null || running.OfACommand) return string.Empty;
                return turn.Title + (running.Count > 1 ? $" ({running.At + 1} of {running.Count})" : string.Empty);
            }
        }

        /// <summary>What runs now, in a few words: "Reconstruct (2 of 2) · reco · 0:41"; empty when nothing runs.</summary>
        public static string NowSaid
        {
            get
            {
                if (running == null || turn == null) return string.Empty;
                string program = !string.IsNullOrEmpty(turn.Program) && !string.Equals(turn.Program, turn.Title, StringComparison.OrdinalIgnoreCase) ? " · " + turn.Program : string.Empty;
                return (running.OfACommand ? "The command" : StepSaid) + program + " · " + Clock(StepRunningFor);
            }
        }

        /// <summary>Why nothing more can be started now: "Busy: Reconstructing (Merge, 1 of 2)."; null when nothing runs.</summary>
        public static string Busy
        {
            get
            {
                if (running == null) return null;
                string doing = string.IsNullOrWhiteSpace(running.Doing) ? "Running" : running.Doing.Trim();
                if (running.OfACommand) return $"Busy: {doing}.";
                return running.Count > 1 ? $"Busy: {doing} ({turn?.Title}, {running.At + 1} of {running.Count})." : $"Busy: {doing} ({turn?.Title}).";
            }
        }

        /// <summary>Whether a step's record is the one of the step running now (<see cref="Pipeline.RunningNow"/>).</summary>
        public static bool IsRunning(string recordFile) =>
            running != null && turn?.RecordFile != null && !string.IsNullOrEmpty(recordFile) && SamePath(turn.RecordFile, recordFile);

        /// <summary>Whether a step of a plan is the one running now (the same records, the same step).</summary>
        public static bool IsRunning(PlannedStep step) => step != null && IsRunning(step.RecordFile ?? string.Empty);

        /// <summary>
        /// What is said of a step the last chain did not run because a step before it failed: "Not run: Merge failed."; null
        /// when it ran, or the last chain ended well, or the step was not in it. Said until the next chain starts.
        /// </summary>
        public static string NotRunSaid(PlannedStep step)
        {
            Chain last = Last;
            if (step == null || running != null || last == null || !last.Failed || last.OfACommand) return null;
            for (int i = last.At + 1; i < last.Turns.Count; i++)
                if (last.Turns[i].RecordFile != null && step.RecordFile != null && SamePath(last.Turns[i].RecordFile, step.RecordFile))
                    return "Not run: " + last.TitleAt(last.At) + (last.Stopped ? " was stopped." : " failed.");
            return null;
        }

        /// <summary>A step of a plan alone (<paramref name="alone"/>: its ▸), or it and every step the plan runs here after it (Run from here), in order.</summary>
        public static List<PlannedStep> StepsFrom(Pipeline plan, string id, bool alone)
        {
            var steps = new List<PlannedStep>();
            if (plan == null) return steps;
            bool from = false;
            foreach (PlannedStep one in plan.Running)
            {
                if (one.Step.Id == id) from = true;
                if (!from) continue;
                steps.Add(one);
                if (alone) break;
            }
            return steps;
        }

        /// <summary>
        /// Why steps of a plan cannot run as they are given, in a line; null when they can: one that does not run here, one
        /// that cannot (its line, what it needs), or a file one reads that is not there and that no step before it among them
        /// writes ("{merged} is not there yet: run Merge first."). Nothing is skipped on a record's word: a file there is read.
        /// </summary>
        public static string CannotRun(Pipeline plan, IReadOnlyList<PlannedStep> steps)
        {
            if (plan == null || steps == null || steps.Count == 0) return "Nothing runs here.";
            var made = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PlannedStep one in steps)
            {
                if (!one.Here) return one.Off ?? $"{one.Step.Title} does not run here.";
                if (one.Cannot != null) return one.Cannot;
                foreach (KeyValuePair<string, string> read in one.Reads)
                {
                    if (made.Contains(read.Key) || string.IsNullOrEmpty(read.Value) || File.Exists(read.Value) || Directory.Exists(read.Value)) continue;
                    PlannedStep maker = null;
                    foreach (PlannedStep step in plan.Steps)
                        if (maker == null && step.Writes.ContainsKey(read.Key)) maker = step;
                    return maker != null ? $"{{{read.Key}}} is not there yet: run {maker.Step.Title} first." : $"{{{read.Key}}}: {read.Value} is not there.";
                }
                foreach (KeyValuePair<string, string> written in one.Writes) made.Add(written.Key);
            }
            return null;
        }

        /// <summary>
        /// Starts a chain: its first step now, each next once the one before ended well (<see cref="Poll"/>). False, and why,
        /// when it cannot start: something runs already, a step's line cannot be made, no shell, a folder that cannot be made.
        /// </summary>
        public static bool Start(Chain chain, out string problem)
        {
            if (chain == null) throw new ArgumentNullException(nameof(chain));
            problem = null;
            if (running != null) problem = Busy;
            else if (chain.Problem != null) problem = chain.Problem;
            else if (chain.Count == 0) problem = "Nothing runs here.";
            if (problem != null) return false;
            // the plans read a running record as the editor's while this one runs: one left by a run the editor stopped is not
            if (Pipeline.RunningNow == null) Pipeline.RunningNow = IsRunning;
            foreach (Turn one in chain.Turns)
            {
                one.State = null;
                one.Seconds = 0;
                one.Exit = null;
                one.Lines.Clear();
            }
            chain.At = 0;
            chain.Failed = chain.Stopped = false;
            chain.Said = chain.Line = chain.Log = string.Empty;
            running = chain;
            chainClock.Restart();
            if (StartTurn(out problem)) return true;
            chain.Failed = true;
            chain.Said = problem;
            chainClock.Stop();
            running = null;
            turn = null;
            Last = chain;
            return false;
        }

        // The step at the chain's place, started: its folders made, its record said running, its log begun, its process started.
        private static bool StartTurn(out string problem)
        {
            problem = null;
            turn = running.Turns[running.At];
            stopping = false;
            leftGoing = false;
            killing = null;
            lock (tail) tail.Clear();
            string shell = Shell();
            if (shell == null)
            {
                problem = running.OfACommand
                    ? "No shell to run the line in (bash, zsh). Copy the line above, run it in a terminal, then press Read result."
                    : "No shell to run the lines in (bash, zsh)." + (running.Then != null ? $" Copy the lines (Copy all), run them in a terminal, {running.Then}." : string.Empty);
                return false;
            }
            startedUtc = DateTime.UtcNow;
            stepClock.Restart();
            try
            {
                if (!string.IsNullOrEmpty(turn.Folder)) Directory.CreateDirectory(turn.Folder);
                foreach (KeyValuePair<string, string> written in turn.Writes)
                {
                    string folder = Path.GetDirectoryName(written.Value);
                    if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                }
                if (turn.Step != null && !string.IsNullOrEmpty(turn.LogFile))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(turn.LogFile));
                    var writer = new StreamWriter(turn.LogFile, false, new UTF8Encoding(false));
                    lock (tail) logWriter = writer;
                    flushedAt = Stopwatch.GetTimestamp();
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                CloseLog();
                problem = $"{Named(turn)} could not start: {e.Message}";
                return false;
            }
            WriteRecord(StepRecord.Running, null);

            // a login shell: the user's profile is read, as a terminal reads it
            ProcessStartInfo start = ShellStart(shell, turn.Runs, true);
            start.RedirectStandardError = true;
            start.RedirectStandardInput = true;
            if (!string.IsNullOrEmpty(turn.Folder) && Directory.Exists(turn.Folder)) start.WorkingDirectory = turn.Folder;
            // and the PATH a terminal of theirs has (what their rc files add, too)
            string path = Toolchain.TerminalPath;
            if (!string.IsNullOrEmpty(path)) start.EnvironmentVariables["PATH"] = path;
            // Python writes its lines as they come, not in blocks once a pipe's buffer is full (an experiment's programs are
            // often Python's): what the step says is seen while it runs. Not where the user set it otherwise.
            if (!start.EnvironmentVariables.ContainsKey(PythonUnbuffered)) start.EnvironmentVariables[PythonUnbuffered] = "1";
            var run = new Process { StartInfo = start };
            // each stream says when it has ended (no more to read): what the step wrote has then all been kept
            var outEnded = new ManualResetEventSlim(false);
            var errorEnded = new ManualResetEventSlim(false);
            // this step's own lines and the experiment's word on them, taken now: a line its program writes late is never the
            // next step's (the step running has moved on by then)
            RunLog lines = turn.Lines;
            PlannedStep step = turn.Step;
            Func<PlannedStep, string, LogLineKind?> experiments = running.KindOfLine;
            Func<string, LogLineKind?> kindOf = experiments != null ? line => experiments(step, line) : (Func<string, LogLineKind?>)null;
            run.OutputDataReceived += (_, e) =>
            {
                if (e.Data != null) Keep(e.Data, lines, false, kindOf);
                else outEnded.Set();
            };
            run.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null) Keep(e.Data, lines, true, kindOf);
                else errorEnded.Set();
            };
            try
            {
                run.Start();
            }
            catch (Exception e)
            {
                run.Dispose();
                CloseLog();
                turn.State = StepRecord.Failed;
                WriteRecord(StepRecord.Failed, null);
                problem = $"The shell ({shell}) could not be started: {e.Message}";
                return false;
            }
            run.BeginOutputReadLine();
            run.BeginErrorReadLine();
            run.StandardInput.Close();
            process = run;
            int timeout = Math.Max(10, turn.Timeout) * 1000;
            waiting = Task.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                if (!run.WaitForExit(timeout))
                {
                    Kill(run);
                    return TimedOut;
                }
                // What it wrote, read to its end. A program its line left in the background holds the streams open after the
                // shell has ended, for as long as it lives: once the step is stopped or out of time, what is left is waited
                // for a moment more, then no longer (the program is said to be still running).
                long givingUpFrom = -1;
                while (!outEnded.IsSet || !errorEnded.IsSet)
                {
                    (outEnded.IsSet ? errorEnded : outEnded).Wait(100);
                    if (outEnded.IsSet && errorEnded.IsSet) break;
                    if (!stopping && clock.ElapsedMilliseconds < timeout) continue;
                    if (givingUpFrom < 0) givingUpFrom = clock.ElapsedMilliseconds;
                    if (clock.ElapsedMilliseconds - givingUpFrom < StreamsGrace) continue;
                    leftGoing = true;
                    // no longer heard: what the program left going writes later is not this step's, nor the next one's
                    try { run.CancelOutputRead(); } catch (InvalidOperationException) { }
                    try { run.CancelErrorRead(); } catch (InvalidOperationException) { }
                    return stopping ? run.ExitCode : TimedOut;
                }
                return run.ExitCode;
            });
            return true;
        }

        // How long what is left of a step's output is waited for once it is stopped or out of time, its shell ended (ms).
        private const int StreamsGrace = 2000;

        // The environment variable that has Python write each line as it comes.
        private const string PythonUnbuffered = "PYTHONUNBUFFERED";

        // A line the step wrote: kept to be shown (the end of what it wrote; its last lines, cleaned and said what they are),
        // and in its log, whole.
        private static void Keep(string line, RunLog lines, bool stderr, Func<string, LogLineKind?> kindOf)
        {
            lock (tail)
            {
                tail.AppendLine(line);
                if (tail.Length > 2 * LogKept) tail.Remove(0, tail.Length - LogKept);
                try
                {
                    logWriter?.WriteLine(line);
                }
                catch (Exception e) when (e is IOException || e is ObjectDisposedException)
                {
                    logWriter = null;
                }
            }
            lines?.Add(line, stderr, kindOf);
            Interlocked.Increment(ref linesAdded);
        }

        // A line of RootView's own in the step's lines (not in its log file): "■ Stopped".
        private static void Mark(string said)
        {
            turn?.Lines.Note(said);
            Interlocked.Increment(ref linesAdded);
        }

        private static void CloseLog()
        {
            lock (tail)
            {
                try
                {
                    logWriter?.Dispose();
                }
                catch (IOException)
                {
                }
                logWriter = null;
            }
        }

        // The record of the step at the chain's place, as it stands now; why the editor stopped it, when it did (why=reload).
        private static void WriteRecord(string state, int? exit, string why = null)
        {
            if (turn?.Step == null || string.IsNullOrEmpty(turn.RecordFile)) return;
            try
            {
                StepRecord record = StepRecord.Of(turn.Step, state, startedUtc, state == StepRecord.Running ? 0 : turn.Seconds, exit, running?.Project ?? string.Empty);
                record.Why = string.IsNullOrEmpty(why) ? null : why;
                record.Write(turn.RecordFile);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                Keep($"(RootView could not keep the record {turn.RecordFile}: {e.Message})", turn.Lines, false, null);
            }
        }

        /// <summary>
        /// Looks at the step running: once it has ended, it is judged and recorded, and the next is started, or the chain ends
        /// (and is told). Called on the main thread: by the editor at each of its updates, by a test while it waits.
        /// </summary>
        public static void Poll()
        {
            if (running == null) return;
            RepaintForLines();
            if (waiting != null && !waiting.IsCompleted)
            {
                // what it wrote so far, in its log on disk now and then (twice a second: what Open log opens is about as fresh)
                long now = Stopwatch.GetTimestamp();
                if (now - flushedAt > Stopwatch.Frequency / 2)
                {
                    flushedAt = now;
                    lock (tail)
                    {
                        try
                        {
                            logWriter?.Flush();
                        }
                        catch (Exception e) when (e is IOException || e is ObjectDisposedException)
                        {
                            logWriter = null;
                        }
                    }
                }
                return;
            }
            // what Stop asked of the step's processes, still at it: the step is judged once it is done, its process not let go under it
            if (killing != null && !killing.IsCompleted) return;
            killing = null;
            int code = waiting != null && waiting.Status == TaskStatus.RanToCompletion ? waiting.Result : -1;
            waiting = null;
            process?.Dispose();
            process = null;
            stepClock.Stop();
            turn.Seconds = stepClock.Elapsed.TotalSeconds;
            CloseLog();
            string log;
            lock (tail) log = tail.Length > LogKept ? "…" + tail.ToString(tail.Length - LogKept, LogKept) : tail.ToString();
            Judge(code, log);
            WriteRecord(turn.State, turn.State == StepRecord.Stopped ? (int?)null : code);
            if (turn.State == StepRecord.Done && running.At + 1 < running.Count)
            {
                running.At++;
                if (StartTurn(out string problem)) return;
                running.Failed = true;
                running.Said = problem;
                running.Line = turn.Line;
                running.Log = string.Empty;
            }
            End();
        }

        // How the step that ended went: its state, and what the chain says of it.
        private static void Judge(int code, string log)
        {
            Chain chain = running;
            chain.Log = log;
            chain.Line = turn.Line;
            string took = Took(turn.Seconds);
            string last = LastLine(log);
            bool viaRunIn = !string.IsNullOrWhiteSpace(chain.RunIn);
            // a program the line left in the background, still holding the output open when the wait for it was given up
            string left = leftGoing ? " A program the line left in the background is still running." : string.Empty;
            if (stopping)
            {
                turn.State = StepRecord.Stopped;
                chain.Stopped = chain.Failed = true;
                chain.Said = (chain.OfACommand ? "Stopped."
                    : $"Stopped at {turn.Title} after {took}: the events shown stay as they are." + (viaRunIn ? " What Run in started may still be going (a container: docker ps)." : string.Empty)) + left;
                return;
            }
            if (code == TimedOut)
            {
                turn.State = StepRecord.Stopped;
                chain.Stopped = chain.Failed = true;
                chain.Said = (chain.OfACommand ? $"Stopped after {turn.Seconds:F0} s: it took too long." : $"Stopped at {turn.Title} after {took}: it took too long.") + left;
                return;
            }
            turn.Exit = code;
            if (code == NotFound)
            {
                turn.State = StepRecord.Failed;
                chain.Failed = true;
                if (chain.OfACommand)
                {
                    chain.Said = NotFoundSaid(log);
                    return;
                }
                // what the experiment knows of it, when it says something, in place of its note on its programs in general
                string known = chain.SaidOfFailure?.Invoke(turn.Step, code, log);
                chain.Said = string.IsNullOrWhiteSpace(known)
                    ? NotFoundSaid(log, turn.Program, chain.Note, chain.RunIn, chain.Then)
                    : NotFoundSaid(log, turn.Program, null, chain.RunIn, chain.Then) + " " + known.Trim();
                return;
            }
            if (code != 0)
            {
                turn.State = StepRecord.Failed;
                chain.Failed = true;
                if (chain.OfACommand)
                {
                    chain.Said = $"The command ended with an error (code {code}) after {turn.Seconds:F0} s. " + last;
                    return;
                }
                // Run in's own failure (a container that could not start: code 125) is said as Run in's, not the program's
                string said = viaRunIn && code == 125
                    ? $"{turn.Title} ended with an error (code {code}) after {took}" + (last.Length > 0 ? ": " + last : ".")
                    : $"{turn.Title} failed (exit {code}) after {took}" + (last.Length > 0 ? ": " + last : ".");
                if (!said.EndsWith(".", StringComparison.Ordinal) && !said.EndsWith("…", StringComparison.Ordinal)) said += ".";
                string more = chain.SaidOfFailure?.Invoke(turn.Step, code, log);
                chain.Said = said + (string.IsNullOrWhiteSpace(more) ? string.Empty : " " + more.Trim());
                return;
            }
            string missing = NotWritten(turn);
            if (missing != null)
            {
                turn.State = StepRecord.Failed;
                chain.Failed = true;
                chain.Said = chain.OfACommand
                    ? $"The command ended after {turn.Seconds:F0} s without writing {Path.GetFileName(missing)}. " + last
                    : $"{turn.Title} ended after {took} without writing {Path.GetFileName(missing)}." + (last.Length > 0 ? " " + last : string.Empty);
                return;
            }
            turn.State = StepRecord.Done;
        }

        // The first file a step writes that it did not: missing, empty, or older than its start (less 2 s); null when all are written.
        private static string NotWritten(Turn ended)
        {
            foreach (KeyValuePair<string, string> written in ended.Writes)
            {
                if (string.IsNullOrEmpty(written.Value)) continue;
                var file = new FileInfo(written.Value);
                if (!file.Exists || file.Length == 0 || file.LastWriteTimeUtc < startedUtc.AddSeconds(-2)) return written.Value;
            }
            return null;
        }

        // The chain over: said, kept as the last, and told.
        private static void End()
        {
            Chain chain = running;
            chainClock.Stop();
            chain.Seconds = chainClock.Elapsed.TotalSeconds;
            if (!chain.Failed)
            {
                chain.Said = string.Empty;
                chain.Line = chain.LinesRun;
            }
            running = null;
            turn = null;
            Last = chain;
            chain.Ended?.Invoke(chain);
        }

        /// <summary>
        /// Stops the step that runs: what its shell started first, then the shell, off the main thread (finding them and
        /// waiting for them to end can take seconds). Its lines end with <see cref="StoppedMark"/>. The chain then ends, said
        /// stopped (<see cref="Poll"/>).
        /// </summary>
        public static void Stop()
        {
            if (running == null || process == null) return;
            if (killing != null && !killing.IsCompleted) return; // asked already: what the step started is being stopped
            if (!stopping) Mark(StoppedMark);
            stopping = true;
            Process shell = process;
            killing = Task.Run(() => Kill(shell));
        }

        // RootView's windows, and an Inspector of a display, drawn again as lines come: at most four times a second, and once
        // a second all the same for an Inspector's clock, which nothing else moves (RootView's windows draw themselves ten
        // times a second at most, their clock with them).
        private static void RepaintForLines()
        {
            long now = Stopwatch.GetTimestamp(), added = LinesAdded, since = now - repaintedAt;
            if (since < Stopwatch.Frequency / 4 || (added == linesRepainted && since < Stopwatch.Frequency)) return;
            repaintedAt = now;
            linesRepainted = added;
            RootViewWindow.RepaintAll();
            EventDisplayEditor.RepaintShown();
        }

        /// <summary>
        /// Stops the chain at once and forgets it, its step's record said stopped with why (<see cref="StepRecord.Why"/>:
        /// <see cref="StoppedByReload"/>, <see cref="StoppedByQuit"/>): before the scripts are reloaded or the editor quits,
        /// when nobody would hear how it ends. Nothing is told.
        /// </summary>
        public static void StopNow(string why = StoppedByReload)
        {
            if (running == null) return;
            if (process != null)
            {
                if (!stopping) Mark(StoppedMark);
                stopping = true;
                // what a Stop asked, if it is still at it, waited for a moment; then the processes are asked here, at once:
                // nothing waits for them after this
                try
                {
                    killing?.Wait(3000);
                }
                catch (AggregateException)
                {
                }
                Kill(process);
                try
                {
                    waiting?.Wait(3000);
                }
                catch (AggregateException)
                {
                }
            }
            stepClock.Stop();
            chainClock.Stop();
            if (turn != null)
            {
                turn.Seconds = stepClock.Elapsed.TotalSeconds;
                turn.State = StepRecord.Stopped;
                CloseLog();
                WriteRecord(StepRecord.Stopped, null, why);
            }
            running.Failed = running.Stopped = true;
            string because = why == StoppedByQuit ? "the editor closed." : "the scripts were reloaded.";
            running.Said = turn != null ? $"Stopped at {Named(turn)}: {because}" : "Stopped: " + because;
            Last = running;
            running = null;
            turn = null;
            process?.Dispose();
            process = null;
            waiting = null;
            killing = null;
        }

        /// <summary>
        /// Waits for the chain running to end, polling it meanwhile (<see cref="Poll"/>), at most <paramref name="seconds"/>: what a
        /// test does in place of the editor's updates. True when it ended; false when it still runs (it is not stopped).
        /// </summary>
        public static bool Wait(double seconds)
        {
            var clock = Stopwatch.StartNew();
            while (running != null)
            {
                Poll();
                if (running == null) break;
                if (clock.Elapsed.TotalSeconds > seconds) return false;
                System.Threading.Thread.Sleep(20);
            }
            return true;
        }

        // A program the shell started goes on without it, and one that program started too (Run in's sh -c, a container's
        // client): the shell and all it started are asked to stop at once (TERM), then the shell is ended if it is still there,
        // which may have become the one program itself.
        internal static void Kill(Process shell)
        {
            try
            {
                if (shell.HasExited) return;
                const string KillProgram = "/bin/kill";
                List<int> all = Descendants(shell.Id);
                if (File.Exists(KillProgram))
                {
                    var asking = new ProcessStartInfo(KillProgram) { UseShellExecute = false, CreateNoWindow = true };
                    asking.ArgumentList.Add("-TERM");
                    asking.ArgumentList.Add(shell.Id.ToString(CultureInfo.InvariantCulture));
                    foreach (int one in all) asking.ArgumentList.Add(one.ToString(CultureInfo.InvariantCulture));
                    using (Process asked = Process.Start(asking)) asked?.WaitForExit(3000);
                    shell.WaitForExit(3000);
                }
                if (!shell.HasExited) shell.Kill();
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }

        // Every process a process started, and those they started, as pgrep finds them (the youngest last).
        private static List<int> Descendants(int parent)
        {
            var found = new List<int>();
            const string Pgrep = "/usr/bin/pgrep";
            if (!File.Exists(Pgrep)) return found;
            var asked = new Queue<int>();
            asked.Enqueue(parent);
            while (asked.Count > 0 && found.Count < 256)
            {
                int one = asked.Dequeue();
                var start = new ProcessStartInfo(Pgrep) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                start.ArgumentList.Add("-P");
                start.ArgumentList.Add(one.ToString(CultureInfo.InvariantCulture));
                try
                {
                    using (Process listing = Process.Start(start))
                    {
                        if (listing == null) continue;
                        string said = listing.StandardOutput.ReadToEnd();
                        listing.WaitForExit(3000);
                        foreach (string line in said.Split('\n'))
                            if (int.TryParse(line.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int child) && child != parent && !found.Contains(child))
                            {
                                found.Add(child);
                                asked.Enqueue(child);
                            }
                    }
                }
                catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is IOException)
                {
                }
            }
            return found;
        }

        // ---- what is said ------------------------------------------------------------------------------

        // What shells say of a program they did not find: zsh "command not found: name"; bash "name: command not found";
        // sh "name: not found". Of one given by a path that is not there: bash and sh "bash: /path: No such file or
        // directory" (at times "bash: line 1: …"), zsh "no such file or directory: /path".
        private static readonly Regex NotFoundZsh = new Regex(@"command not found: (\S+)", RegexOptions.CultureInvariant);
        private static readonly Regex NotFoundOthers = new Regex(@"([^\s:]+): (?:command )?not found", RegexOptions.CultureInvariant);
        private static readonly Regex NoSuchZsh = new Regex(@"no such file or directory: (.+)$", RegexOptions.CultureInvariant);
        private static readonly Regex NoSuchOthers = new Regex(@"^(?:\S*/)?(?:ba|da|k)?sh(?:: line \d+)?: (.+?): No such file or directory$", RegexOptions.CultureInvariant);

        /// <summary>
        /// The program a shell said it did not find, from what it wrote (its last such line): its name, or its path when it
        /// was given by one that is not there; null: none said.
        /// </summary>
        public static string ProgramNotFound(string written)
        {
            string[] lines = (written ?? string.Empty).Split('\n');
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i].TrimEnd('\r', ' ');
                Match match = NotFoundZsh.Match(line);
                if (!match.Success) match = NotFoundOthers.Match(line);
                if (!match.Success) match = NoSuchZsh.Match(line);
                if (!match.Success) match = NoSuchOthers.Match(line);
                if (match.Success) return match.Groups[1].Value.Trim();
            }
            return null;
        }

        /// <summary>What to say when the shell did not find a program of a display's whole command (code 127), from what it wrote.</summary>
        public static string NotFoundSaid(string written)
        {
            string program = ProgramNotFound(written);
            return (program != null ? $"{program} was not found (exit code {NotFound}): it is not on this shell's PATH." : $"A program of the command was not found (exit code {NotFound}).")
                + " Copy the line above, run it in a terminal where it is found, then press Read result.";
        }

        /// <summary>
        /// What to say when a step's program was not found (code 127): the program the shell named in what it wrote, else the
        /// step's own; where it was looked for (the login shell, or where Run in runs the line; Run in's own program, named
        /// by its name or its path); what to do (set Run in, or run the lines where it is and then <paramref name="then"/>,
        /// what brings back what they make: <see cref="ThenReadResult"/>; null: that is not offered); then what the
        /// experiment says of its programs (<paramref name="note"/>).
        /// </summary>
        public static string NotFoundSaid(string written, string program, string note, string runIn = null, string then = ThenReadResult)
        {
            string named = ProgramNotFound(written) ?? (string.IsNullOrWhiteSpace(program) ? null : program.Trim());
            bool through = !string.IsNullOrWhiteSpace(runIn);
            string Elsewhere(string where) => then != null ? $"; or copy the lines (Copy all), run them where {where}, {then}." : ".";
            string said;
            if (through && named != null && IsRunInsOwn(named, runIn))
                said = $"{named}, which Run in starts, was not found by your login shell (exit code {NotFound}). Install it, or change Run in ({PipelineWhere})" + Elsewhere("the programs are");
            else if (through)
                said = (named != null ? $"{named} was not found where Run in runs the line (exit code {NotFound})." : $"A program of the line was not found where Run in runs it (exit code {NotFound}).")
                    + $" Change Run in ({PipelineWhere}) so that it reaches {named ?? "it"}" + Elsewhere($"{named ?? "it"} is");
            else
                said = (named != null ? $"{named} was not found by your login shell (exit code {NotFound})." : $"A program of the line was not found by your login shell (exit code {NotFound}).")
                    + $" Set Run in ({PipelineWhere}) to reach it, such as a container you have" + Elsewhere($"{named ?? "it"} is");
            if (!string.IsNullOrWhiteSpace(note)) said += " " + note.Trim();
            return said;
        }

        private static readonly Regex Assignment = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*=", RegexOptions.CultureInvariant);

        // Whether a program a shell did not find is the one Run in starts: its first word (after any NAME=value), as it is
        // written there (a path), or by its name (the shell named it by its name, or Run in's path holds a variable, such as
        // {project}, that the shell named filled in).
        private static bool IsRunInsOwn(string named, string runIn)
        {
            foreach (string word in CommandTemplate.Words(runIn))
            {
                if (word == "\n") break;
                if (Assignment.IsMatch(word)) continue;
                string first = word.Trim('"', '\'');
                if (first.Length == 0) return false;
                return string.Equals(named, first, StringComparison.Ordinal)
                       || ((named.IndexOf('/') < 0 || first.IndexOf('{') >= 0) && string.Equals(Path.GetFileName(named), Path.GetFileName(first), StringComparison.Ordinal));
            }
            return false;
        }

        /// <summary>The last thing a log says that says something, cut at 300 characters.</summary>
        public static string LastLine(string log)
        {
            string[] lines = (log ?? string.Empty).Split('\n');
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i].Trim();
                if (line.Length > 0) return line.Length > 300 ? line.Substring(0, 300) + "…" : line;
            }
            return string.Empty;
        }

        /// <summary>A length of time as it is said: "12 s", "2 min 10 s", "1 h", "1 h 5 min".</summary>
        public static string Took(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            if (seconds < 120) return $"{seconds:0} s";
            long whole = (long)Math.Round(seconds);
            if (whole < 3600) return whole % 60 == 0 ? $"{whole / 60} min" : $"{whole / 60} min {whole % 60} s";
            long minutes = whole / 60 % 60;
            return minutes == 0 ? $"{whole / 3600} h" : $"{whole / 3600} h {minutes} min";
        }

        /// <summary>A length of time as a clock shows it: "0:41", "12:05", "1:02:03".</summary>
        public static string Clock(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            var time = TimeSpan.FromSeconds(Math.Floor(seconds));
            return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
        }

        // ---- a fired event's row: what its steps made ---------------------------------------------------

        /// <summary>
        /// What the source of an event reconstructed here ends with: its reconstruction is the one of the simulation it holds
        /// (not one a file brought, beside a simulation made again).
        /// </summary>
        public const string ReconstructedHere = " + reconstruction";

        /// <summary>
        /// What a fired event's steps made, as its row: every stage of <paramref name="read"/> (its generation as the simulator
        /// took it, its simulation, the noise merged in, its reconstruction), so that the links between them hold; the header
        /// <paramref name="fired"/>'s (run, number, entry, process, time), with the numbers <paramref name="read"/>'s file keeps
        /// and in them the generator statuses of <paramref name="fired"/> put back on the particles paired with its own (the
        /// writer wrote 1, 2 or 4); its source <paramref name="fired"/>'s up to its first " + ", then the simulator and
        /// <see cref="ReconstructedHere"/> ("Collision from gun.edm4hep.root + sim + reconstruction"). When
        /// <paramref name="read"/> holds no generation, the row keeps <paramref name="fired"/>'s and takes the rest of
        /// <paramref name="read"/>'s, as <see cref="EventDisplayRun.WithReconstruction"/> does.
        /// </summary>
        public static Physics.Event WithExperimentsChain(Physics.Event fired, Physics.Event read, string simulator)
        {
            if (fired == null) throw new ArgumentNullException(nameof(fired));
            if (read == null) throw new ArgumentNullException(nameof(read));
            Physics.EventHeader header = fired.Header;
            string source = fired.Header.Source ?? string.Empty;
            int plus = source.IndexOf(" + ", StringComparison.Ordinal);
            if (plus >= 0) source = source.Substring(0, plus);
            else if (source.EndsWith(ReconstructedHere, StringComparison.Ordinal)) source = source.Substring(0, source.Length - ReconstructedHere.Length);
            header.Source = source + " + " + (string.IsNullOrWhiteSpace(simulator) ? "simulation" : simulator.Trim()) + ReconstructedHere;
            if (read.Count(Physics.ItemKind.Particle, Physics.Stage.Generator) > 0)
            {
                header.Values = StatusesPutBack(fired, read);
                return Physics.EventMerge.Combine(read, Physics.EventMerge.Stages(read, stage => false), header);
            }
            if (read.Header.Values != null) header.Values = read.Header.Values;
            return Physics.EventMerge.Combine(Physics.EventMerge.StageOnly(fired, Physics.Stage.Generator),
                Physics.EventMerge.Stages(read, stage => stage != Physics.Stage.Generator), header);
        }

        /// <summary>
        /// Whether what a fired event's steps made holds that event: every particle of its final state (generator, source 0)
        /// has its pair among those <paramref name="read"/> holds of its generation (the same PDG code, the same momentum
        /// within a ten-thousandth).
        /// </summary>
        public static bool HoldsFired(Physics.Event fired, Physics.Event read)
        {
            if (fired == null || read == null) return false;
            Physics.ParticleTable p = fired.Particles;
            Pairs(fired, read, out bool[] paired);
            bool any = false, anyPaired = false;
            for (int i = 0; i < p.Count; i++)
            {
                anyPaired |= paired[i];
                if (p.Stage[i] != Physics.Stage.Generator || p.Source[i] != 0 || p.Status[i] != Physics.ParticleStatus.Primary) continue;
                any = true;
                if (!paired[i]) return false;
            }
            // an event without a final state holds itself when some of its generation is there
            return any || anyPaired;
        }

        // The generator particles of read (source 0) paired with fired's: for each of read's particles, fired's index, else -1;
        // and which of fired's are paired. In order when they agree one by one, else each with the nearest of the same code not
        // yet taken, as FoldPrimaries pairs; never two whose momenta differ by more than a ten-thousandth.
        private static int[] Pairs(Physics.Event fired, Physics.Event read, out bool[] paired)
        {
            Physics.ParticleTable f = fired.Particles, r = read.Particles;
            var pairOf = new int[r.Count];
            for (int i = 0; i < pairOf.Length; i++) pairOf[i] = -1;
            paired = new bool[f.Count];
            var made = new List<int>();
            var given = new List<int>();
            for (int i = 0; i < f.Count; i++)
                if (f.Stage[i] == Physics.Stage.Generator && f.Source[i] == 0) given.Add(i);
            for (int i = 0; i < r.Count; i++)
                if (r.Stage[i] == Physics.Stage.Generator && r.Source[i] == 0) made.Add(i);
            if (given.Count == 0 || made.Count == 0) return pairOf;

            bool inOrder = given.Count == made.Count;
            for (int k = 0; inOrder && k < made.Count; k++)
                inOrder = f.Pdg[given[k]] == r.Pdg[made[k]] && Close(f.Momentum[given[k]], r.Momentum[made[k]]);
            if (inOrder)
            {
                for (int k = 0; k < made.Count; k++)
                {
                    pairOf[made[k]] = given[k];
                    paired[given[k]] = true;
                }
                return pairOf;
            }
            foreach (int m in made)
            {
                int best = -1;
                double nearest = double.MaxValue;
                foreach (int g in given)
                {
                    if (paired[g] || f.Pdg[g] != r.Pdg[m] || !Close(f.Momentum[g], r.Momentum[m])) continue;
                    double d = (f.Momentum[g] - r.Momentum[m]).Magnitude;
                    if (d < nearest)
                    {
                        nearest = d;
                        best = g;
                    }
                }
                if (best < 0) continue;
                pairOf[m] = best;
                paired[best] = true;
            }
            return pairOf;
        }

        // Two momenta alike within a ten-thousandth of the larger (a file keeps them as floats).
        private static bool Close(Physics.Vec3 a, Physics.Vec3 b)
        {
            double scale = Math.Max(1e-9, Math.Max(a.Magnitude, b.Magnitude));
            return (a - b).Magnitude <= 1e-4 * scale;
        }

        // The numbers read's file keeps, its generator statuses those of fired's particles where they are paired (when fired
        // has statuses): new columns, so that a collision's stream and class decode again.
        private static Physics.EventValues StatusesPutBack(Physics.Event fired, Physics.Event read)
        {
            Physics.EventValues values = read.Header.Values;
            if (values == null || values.Columns.Count == 0) return values;
            Dictionary<(string, long), double> statuses = StatusesOf(fired);
            if (statuses.Count == 0) return values;
            int[] pairOf = Pairs(fired, read, out _);
            Physics.ParticleTable f = fired.Particles;
            var given = new Dictionary<(string, long), double>();
            for (int i = 0; i < pairOf.Length; i++)
            {
                int g = pairOf[i];
                if (g < 0 || !statuses.TryGetValue((fired.CollectionName(Physics.ItemKind.Particle, g), f.Id[g]), out double status)) continue;
                given[(read.CollectionName(Physics.ItemKind.Particle, i), read.Particles.Id[i])] = status;
            }
            if (given.Count == 0) return values;
            var columns = new List<Physics.ValueColumn>(values.Columns.Count);
            foreach (Physics.ValueColumn column in values.Columns)
            {
                if (!string.Equals(column.Field, Physics.Truth.StatusField, StringComparison.Ordinal) || column.Of.Length != column.Values.Length)
                {
                    columns.Add(column);
                    continue;
                }
                var made = new double[column.Values.Length];
                for (int k = 0; k < made.Length; k++)
                {
                    Physics.ItemKey key = column.Of[k];
                    made[k] = key.Kind == Physics.ItemKind.Particle && given.TryGetValue((key.Collection, key.Id), out double status) ? status : column.Values[k];
                }
                columns.Add(new Physics.ValueColumn { Collection = column.Collection, Field = column.Field, Values = made, Of = column.Of });
            }
            return new Physics.EventValues(columns);
        }

        // An event's generator statuses, by particle (its collection and number there).
        private static Dictionary<(string, long), double> StatusesOf(Physics.Event e)
        {
            var found = new Dictionary<(string, long), double>();
            Physics.EventValues values = e.Header.Values;
            if (values == null) return found;
            foreach (Physics.ValueColumn column in values.Columns)
            {
                if (!string.Equals(column.Field, Physics.Truth.StatusField, StringComparison.Ordinal) || column.Of.Length != column.Values.Length) continue;
                for (int k = 0; k < column.Values.Length; k++)
                {
                    Physics.ItemKey key = column.Of[k];
                    if (key.Kind == Physics.ItemKind.Particle) found[(key.Collection, key.Id)] = column.Values[k];
                }
            }
            return found;
        }

        // A step as it is named in what is said.
        private static string Named(Turn one) => one.Step != null ? one.Title : "The command";

        // Two paths naming one file (macOS's folders are named case aside).
        private static bool SamePath(string a, string b)
        {
            try
            {
                return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
