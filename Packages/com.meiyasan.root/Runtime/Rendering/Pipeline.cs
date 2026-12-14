using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RootView.Rendering
{
    /// <summary>What a variable of a pipeline holds: how it is shown, checked, and written into a line and a script.</summary>
    public enum VariableType
    {
        /// <summary>A file, by its full path.</summary>
        File,
        /// <summary>A folder, by its full path.</summary>
        Folder,
        /// <summary>A whole number: how many events, a seed. Set when above 0.</summary>
        Count,
        /// <summary>A number written with a point, its unit in its label ("Frame (ns)"). Set when above 0.</summary>
        Number,
        /// <summary>One word of text.</summary>
        Word,
        /// <summary>Shell text, put into a line as written: several words allowed.</summary>
        ShellText,
    }

    /// <summary>Where a step's line runs: here, by RootView through the runner; or elsewhere, only in the script.</summary>
    public enum StepPlace
    {
        /// <summary>RootView runs it, through the runner (the login shell, or Run in).</summary>
        Here,
        /// <summary>It runs elsewhere (on a cluster, say): RootView never runs it, the script does, and what it writes is read once brought back.</summary>
        Elsewhere,
    }

    /// <summary>How a step stands: from its switch, its line, the runner and its last run's record.</summary>
    public enum StepState
    {
        /// <summary>On and run here, with no record of a run.</summary>
        Idle,
        /// <summary>Running now.</summary>
        Running,
        /// <summary>Its last run ended well.</summary>
        Done,
        /// <summary>Its last run failed.</summary>
        Failed,
        /// <summary>Its last run was stopped: by the user, by its timeout, or by the editor closing.</summary>
        Stopped,
        /// <summary>Off: switched off, or what it needs is not set.</summary>
        Off,
        /// <summary>It has no line yet.</summary>
        NoLine,
        /// <summary>It runs elsewhere, and no record of a run of it is here yet.</summary>
        Elsewhere,
    }

    /// <summary>The files a step writes: each variable with the ending its file takes after the run's name.</summary>
    public sealed class StepFiles : IEnumerable<KeyValuePair<string, string>>
    {
        private readonly List<KeyValuePair<string, string>> files = new List<KeyValuePair<string, string>>();
        private readonly Dictionary<string, string> whats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// A file the step writes: its variable ("merged") and the ending its name takes after the run's
        /// (".reconstructed.merged.edm4hep.root"). Added again, a variable keeps its place and takes the new ending.
        /// </summary>
        public void Add(string variable, string ending) => Add(variable, ending, null);

        /// <summary>
        /// The same, with what the file is, as its row of the table says it after the step that makes it ("the simulation with
        /// the noise laid over it": "Made by Merge (mixer): the simulation with the noise laid over it. Its full path.").
        /// </summary>
        public void Add(string variable, string ending, string what)
        {
            if (!CommandTemplate.IsName(variable)) throw new ArgumentException($"\"{variable}\" cannot be a variable's name: letters, digits and _ only, not starting with a digit.", nameof(variable));
            var file = new KeyValuePair<string, string>(variable, ending ?? string.Empty);
            int at = IndexOf(variable);
            if (at >= 0) files[at] = file;
            else files.Add(file);
            whats[variable] = string.IsNullOrWhiteSpace(what) ? null : what.Trim();
        }

        /// <summary>What a written file is, as the experiment says it (<see cref="Add(string, string, string)"/>); null: not said, or not written.</summary>
        public string WhatOf(string variable) => variable != null && whats.TryGetValue(variable, out string what) ? what : null;

        /// <summary>Whether the step writes this variable's file (names compared case aside).</summary>
        public bool Contains(string variable) => IndexOf(variable) >= 0;

        /// <summary>The ending a written variable's file takes after the run's name; null when the step does not write it.</summary>
        public string EndingOf(string variable)
        {
            int at = IndexOf(variable);
            return at >= 0 ? files[at].Value : null;
        }

        /// <summary>The first file written, the one the step is judged by (<see cref="EventDisplayCommand.Output"/>); null when it writes none.</summary>
        public string First => files.Count > 0 ? files[0].Key : null;

        /// <summary>How many files the step writes.</summary>
        public int Count => files.Count;

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => files.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private int IndexOf(string variable) =>
            files.FindIndex(one => string.Equals(one.Key, variable, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A step of an experiment's pipeline, as the experiment declares it (made anew from its settings).</summary>
    public sealed class PipelineStep
    {
        /// <summary>A step: its id (a name: letters, digits and _), its title, and its program (a registered tool's key; null: none known).</summary>
        public PipelineStep(string id, string title, string program)
        {
            if (!CommandTemplate.IsName(id)) throw new ArgumentException($"\"{id}\" cannot be a step's id: letters, digits and _ only, not starting with a digit.", nameof(id));
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? id : title.Trim();
            Program = string.IsNullOrWhiteSpace(program) ? null : program.Trim();
        }

        /// <summary>"merge": the name of its records and its log, of its function in the script, of what is kept of it.</summary>
        public string Id { get; }

        /// <summary>"Merge": how it is shown.</summary>
        public string Title { get; }

        /// <summary>The program it runs, a registered tool's key (Toolchain), for notes only; null: none known.</summary>
        public string Program { get; }

        /// <summary>What it does, in one sentence.</summary>
        public string Does;

        /// <summary>
        /// Its line, a template as a command is written (placeholders {name}; ${NAME} left to the shell), one option a line
        /// (<see cref="CommandTemplate.Continued"/>). Null: none yet (<see cref="LineHint"/> says what it must do).
        /// </summary>
        public string Line;

        /// <summary>What a line must do, while there is none.</summary>
        public string LineHint;

        /// <summary>The file variables it reads, in order: the first is what it passes on while it is off (<see cref="OffGives"/>).</summary>
        public List<string> Reads { get; } = new List<string>();

        /// <summary>The files it writes, each with the ending its name takes after the run's.</summary>
        public StepFiles Writes { get; } = new StepFiles();

        /// <summary>What its first read holds.</summary>
        public RootView.Physics.Stage Takes = RootView.Physics.Stage.Simulation;

        /// <summary>What its first written file adds.</summary>
        public RootView.Physics.Stage Makes = RootView.Physics.Stage.Reconstruction;

        /// <summary>The variables that must be set for it to be on: a file chosen or given, a number above 0.</summary>
        public List<string> OnlyWith { get; } = new List<string>();

        /// <summary>Why it is off while one of <see cref="OnlyWith"/> is not set.</summary>
        public string OffWhy;

        /// <summary>
        /// What a variable it writes is while it is off: written ← read ({ ["merged"] = "input" }). The later steps' lines
        /// then read the variable it reads, by its name ({merged} becomes {input}).
        /// </summary>
        public Dictionary<string, string> OffGives { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether the user may switch it off.</summary>
        public bool CanSwitch = true;

        /// <summary>Where its line runs.</summary>
        public StepPlace Place = StepPlace.Here;

        /// <summary>Where it runs when that is elsewhere ("on the cluster").</summary>
        public string Elsewhere;

        /// <summary>Whether it was part of the experiment's one command of before: those steps joined are <see cref="EventDisplay.DefaultCommand"/>.</summary>
        public bool InCommand;

        /// <summary>Its own lines of before: a line kept that is one of them, but for its layout, was never the user's.</summary>
        public List<string> FormerLines { get; } = new List<string>();

        /// <summary>After this long its line is stopped.</summary>
        public int TimeoutSeconds = 3600;

        /// <summary>
        /// Why it cannot run with the values its line is given, asked before anything of the run starts (a trained model's
        /// own settings against the line's: what would fail only once the steps before it had run); null: it can. Given the
        /// variables its line uses, each as it goes in (<see cref="PlannedStep.Uses"/>). Null: nothing asked.
        /// </summary>
        public Func<IReadOnlyDictionary<string, string>, string> Check;

        /// <summary>Whether it is the experiment's simulation: it takes the generation and makes the simulation.</summary>
        public bool Simulates => Takes == RootView.Physics.Stage.Generator && Makes == RootView.Physics.Stage.Simulation;

        /// <summary>Whether a line is this step's own, of now (<see cref="Line"/>) or of before (<see cref="FormerLines"/>), but for its layout.</summary>
        public bool IsOwn(string written)
        {
            if (string.IsNullOrWhiteSpace(written)) return false;
            if (!string.IsNullOrWhiteSpace(Line) && CommandTemplate.SameWords(written, Line)) return true;
            foreach (string one in FormerLines)
                if (!string.IsNullOrWhiteSpace(one) && CommandTemplate.SameWords(written, one)) return true;
            return false;
        }

        public override string ToString() => Id;
    }

    /// <summary>What the user changed of a step, kept with the scene and the setup.</summary>
    [Serializable]
    public sealed class StepKept
    {
        /// <summary>The step's id.</summary>
        public string Id = string.Empty;

        /// <summary>Switched off by the user (only a step that can be switched).</summary>
        public bool Off;

        /// <summary>A line of the user's; empty: the experiment's own.</summary>
        public string Line = string.Empty;

        /// <summary>
        /// Whether this keeps nothing of the step: not switched off (or the step cannot be), and no line, or the step's own
        /// but for its layout. Of a step no longer declared (null), what it says is kept.
        /// </summary>
        public bool KeepsNothing(PipelineStep step)
        {
            bool off = Off && (step == null || step.CanSwitch);
            bool line = !string.IsNullOrWhiteSpace(Line) && (step == null || !step.IsOwn(Line));
            return !off && !line;
        }
    }

    /// <summary>A line to run the steps in, suggested by an experiment: put in only when the user picks it.</summary>
    public sealed class RunnerSuggestion
    {
        /// <summary>What Run in's menu calls it.</summary>
        public string Name;

        /// <summary>The line each step's line runs in: it holds {line}, and may hold any variable of the table ({project}).</summary>
        public string RunIn;

        /// <summary>Lines run before each step's line, in the same shell.</summary>
        public string SetUp;

        /// <summary>What to know before picking it.</summary>
        public string Note;
    }

    /// <summary>What Plan takes: a display's declaration, with no engine in it.</summary>
    public sealed class PipelineDeclaration
    {
        /// <summary>The experiment's name, as its scene says it: what this computer keeps its Run in and Set up under.</summary>
        public string Experiment;

        /// <summary>The project's folder: where made files go by default (var/data/reconstruction), and from which records keep paths.</summary>
        public string Project;

        /// <summary>The steps in order; null: one step, Reconstruct, made of <see cref="YourCommand"/> (a display of before).</summary>
        public IReadOnlyList<PipelineStep> Steps;

        /// <summary>The table's rows before the steps' own: computed, files, settings, the user's (as <see cref="EventDisplay.Variables"/> made them before steps).</summary>
        public IReadOnlyList<CommandVariable> Variables;

        /// <summary>What the user changed of the steps.</summary>
        public IReadOnlyList<StepKept> Kept;

        /// <summary>A whole command of the user's (the display's command field): it takes the place of the steps of the command. Null: none.</summary>
        public string YourCommand;

        /// <summary>The variables holding a file the user chose: never written here.</summary>
        public IReadOnlyCollection<string> Chosen;

        /// <summary>What a file's name loses to name a run (the display's <see cref="EventDisplay.FileEndings"/>).</summary>
        public IReadOnlyList<string> Endings;

        /// <summary>How many events each step takes, unless the run says otherwise.</summary>
        public int Events;

        /// <summary>The line each step's line runs in, as the user keeps it for this computer (holding {line}); empty: the login shell, nothing around the lines.</summary>
        public string RunIn;

        /// <summary>Lines run before each step's line, as the user keeps them for this computer; empty: none.</summary>
        public string SetUp;
    }

    /// <summary>A run on other files than the display's own (a fired event), or with another name or folder.</summary>
    public sealed class PipelineRun
    {
        /// <summary>Where the files made go, and the records; null: &lt;project&gt;/var/data/reconstruction.</summary>
        public string Folder;

        /// <summary>The run's name, which the files made are named after; null: from the run's source file.</summary>
        public string Name;

        /// <summary>Values given for this run, by variable (names case aside): a file given counts as there.</summary>
        public readonly Dictionary<string, string> Given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>How many events each step takes; 0: the declaration's.</summary>
        public int Events;

        /// <summary>The steps that run elsewhere left out (an event's steps run here only).</summary>
        public bool HereOnly;
    }

    /// <summary>
    /// What a line a step wrote is, as its log shows it: RootView reads the usual marks of errors and warnings, and an
    /// experiment knows its own programs' lines better (<see cref="EventDisplay.KindOfLogLine"/>).
    /// </summary>
    public enum LogLineKind
    {
        /// <summary>What the step says: shown as it is.</summary>
        Plain,
        /// <summary>Known to be harmless (an error every run that ends well writes, say): shown grey, not counted as an error or a warning.</summary>
        Quiet,
        /// <summary>Something to look at: shown amber, counted as a warning.</summary>
        Warning,
        /// <summary>Something that went wrong: shown red, counted as an error.</summary>
        Error,
    }

    /// <summary>A step as it stands in a plan.</summary>
    public sealed class PlannedStep
    {
        private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

        private string fingerprint;
        private StepRecord record;
        private bool recordRead;
        private string changed;
        private bool changedRead;

        internal PlannedStep(PipelineStep step, int number)
        {
            Step = step ?? throw new ArgumentNullException(nameof(step));
            Number = number;
        }

        // the plan it is a step of: its project, its variables
        internal Pipeline Plan;
        // how it stands while it is off: Off, or NoLine
        internal StepState OffState = StepState.Off;
        // the names the steps off before it pass on, written ← read, in their order: what its template reads them as
        internal List<KeyValuePair<string, string>> Passed = new List<KeyValuePair<string, string>>();
        // the variables of Uses that hold a file or a folder: a record keeps them from the project's folder
        internal readonly HashSet<string> Paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // why the plan cannot run, as the plan says it ("Merge: …"); and what Run in said
        internal string CannotSaid;
        internal string RunInProblem;
        // the files of the steps the user's whole command takes the place of, beyond its own: its line may write them
        internal readonly List<KeyValuePair<string, string>> AlsoWrites = new List<KeyValuePair<string, string>>();
        // what it needs set (OnlyWith) and is not, in their order: why it waits
        internal readonly List<string> Unmet = new List<string>();
        // while it is off: where its own line writes its files, where it would make them (never over the file it passes on,
        // nor one chosen or given)
        internal readonly Dictionary<string, string> OwnWrites = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The step as the experiment declares it (or the step made of the user's command).</summary>
        public PipelineStep Step { get; }

        /// <summary>Its number in the plan: 1, 2, …</summary>
        public int Number { get; }

        /// <summary>
        /// The line in use as it is written: the user's or the experiment's, before a name passed on by a step that is off is
        /// renamed (<see cref="Template"/>). What its records' fingerprint and the script's function are made of. Null: none.
        /// </summary>
        public string Line { get; internal set; }

        /// <summary>The line in use: the user's or the experiment's, a name passed on by a step that is off renamed ({merged} → {input}). Null: none.</summary>
        public string Template { get; internal set; }

        /// <summary>Whether the line in use is the user's.</summary>
        public bool Yours { get; internal set; }

        /// <summary>Whether the user switched it off (it is then off, whatever else it has).</summary>
        public bool SwitchedOff { get; internal set; }

        /// <summary>
        /// The files of the steps the user's whole command takes the place of, beyond its own (Merge's {merged}), each with
        /// the ending its file takes after the run's name: its line may write them, where they wrote them. Empty for any other step.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, string>> MayWrite => AlsoWrites;

        /// <summary>Whether it is on: not switched off, with a line, what it needs set (and not left out of the run).</summary>
        public bool On { get; internal set; }

        /// <summary>
        /// Whether it is off only for want of what it needs set (<see cref="PipelineStep.OnlyWith"/>): not switched off, with a
        /// line, it is on once that is set. What it needs is then still used: it is what turns it on.
        /// </summary>
        public bool Waits { get; internal set; }

        /// <summary>Whether this run runs it here: on, and here.</summary>
        public bool Here { get; internal set; }

        /// <summary>Why it does not run here; null when it does.</summary>
        public string Off { get; internal set; }

        /// <summary>
        /// Its line filled in (<see cref="EventDisplayCommand.Problem"/> when it cannot be: a value missing, or no line), never
        /// null; its Output is its first written file's path, its WorkingDirectory the plan's working folder.
        /// </summary>
        public EventDisplayCommand Command { get; internal set; }

        /// <summary>
        /// The files its line reads (all it declares, when it has no line): variable, as the step declares it → full path, ""
        /// when it has none (its line then cannot be filled: <see cref="Cannot"/> says so).
        /// </summary>
        public IReadOnlyDictionary<string, string> Reads { get; internal set; } = None;

        /// <summary>
        /// The files it writes: variable → full path. A step that is off writes its own where it would make them (its line, run
        /// all the same, never writes over the file it passes on, nor over one chosen or given), whatever the later steps read
        /// in their place.
        /// </summary>
        public IReadOnlyDictionary<string, string> Writes { get; internal set; } = None;

        /// <summary>
        /// The variables its line uses (<see cref="Line"/>, the names in the shell texts it uses among them), each with its
        /// value as it goes in (a shell text as written): what its record keeps.
        /// </summary>
        public IReadOnlyDictionary<string, string> Uses { get; internal set; } = None;

        /// <summary>Why it cannot run here now (a value missing in its line, a file it reads not there, Run in); null when it can, or when it does not run here.</summary>
        public string Cannot { get; internal set; }

        /// <summary>What is said of it, never blocking: a file outside the project while Run in mounts the project, a file nothing reads.</summary>
        public string Warning { get; internal set; }

        /// <summary>
        /// Its line as the runner runs it (<see cref="Pipeline.Wrap(string, string, string, string, IReadOnlyDictionary{string, string}, out string)"/>):
        /// Set up, then the line in the plan's working folder, within Run in. Null when it cannot be made (<see cref="Cannot"/> says why).
        /// </summary>
        public string AsItRuns { get; internal set; }

        /// <summary>Where the record of its last run is kept: &lt;records&gt;/&lt;id&gt;.state.</summary>
        public string RecordFile { get; internal set; }

        /// <summary>Where the log of its last run is kept, both streams: &lt;records&gt;/&lt;id&gt;.log.</summary>
        public string LogFile { get; internal set; }

        /// <summary>
        /// The fingerprint of the line in use as it is written (<see cref="Line"/>, <see cref="StepRecord.Fingerprint"/>): another
        /// line, another fingerprint; a name passed on by a step that is off is not another line. The script writes the same.
        /// </summary>
        public string Fingerprint
        {
            get
            {
                if (fingerprint == null) fingerprint = StepRecord.Fingerprint(Line);
                return fingerprint;
            }
        }

        /// <summary>The record of its last run, read on first use (drawing stays cheap); null: none.</summary>
        public StepRecord Record
        {
            get
            {
                if (!recordRead)
                {
                    record = StepRecord.Read(RecordFile);
                    recordRead = true;
                }
                return record;
            }
        }

        /// <summary>Forgets the record read: it is read again at its next use (after a run of the step).</summary>
        public void ForgetRecord()
        {
            record = null;
            recordRead = false;
            changed = null;
            changedRead = false;
        }

        /// <summary>
        /// How it stands: off, or without a line; running (the runner says so, <see cref="Pipeline.RunningNow"/>); else as its
        /// last run's record says. A record that says running, left by RootView on this computer while nothing runs, is
        /// stopped (the editor closed, or its scripts reloaded). A step elsewhere with no record is <see cref="StepState.Elsewhere"/>.
        /// </summary>
        public StepState State
        {
            get
            {
                if (!On) return OffState;
                StepRecord kept = Record;
                if (!Here) return kept == null ? StepState.Elsewhere : StateOf(kept);
                if (RunsNow) return StepState.Running;
                return kept == null ? StepState.Idle : StateOf(kept);
            }
        }

        /// <summary>
        /// How it stands, in words: "Done in 12 s at 14:02 (here)", "Done on node12 in 41 min at 09:15 (script)", "Not run yet.";
        /// a run the editor stopped says why ("Stopped by a script reload after 2 s at 23:25 (here).", <see cref="StepRecord.Why"/>).
        /// </summary>
        public string StateSaid
        {
            get
            {
                StepRecord kept = Record;
                switch (State)
                {
                    case StepState.NoLine:
                        return "No line yet.";
                    case StepState.Off:
                    case StepState.Elsewhere:
                        return Off ?? "Off.";
                    case StepState.Idle:
                        return MadeBefore ? "Made before its record was kept." : "Not run yet.";
                    case StepState.Running:
                        if (kept == null || kept.State != StepRecord.Running) return "Running.";
                        return RunsNow ? $"Running{kept.Since}." : $"Running{kept.OnHost}{kept.Since} ({kept.Who}).";
                    case StepState.Done:
                        return $"Done{kept.OnHost} in {StepRecord.Duration(kept.Seconds)}{kept.At} ({kept.Who}).";
                    case StepState.Failed:
                        return $"Failed{(kept.Exit.HasValue ? $" (exit {kept.Exit.Value.ToString(CultureInfo.InvariantCulture)})" : string.Empty)}{kept.OnHost} after {StepRecord.Duration(kept.Seconds)}{kept.At} ({kept.Who}).";
                    case StepState.Stopped:
                        if (Left(kept)) return "Stopped: the editor closed or scripts reloaded while it ran.";
                        return $"Stopped{kept.WhySaid}{kept.OnHost} after {StepRecord.Duration(kept.Seconds)}{kept.At} ({kept.Who}).";
                    default:
                        return string.Empty;
                }
            }
        }

        /// <summary>
        /// What changed since its last run, from its record (<see cref="StepRecord.ChangedSince"/>): "Its line changed since.",
        /// "events was 3, now 10."; null: nothing, or no record. Only said: it never decides what runs.
        /// </summary>
        public string ChangedSince
        {
            get
            {
                if (!changedRead)
                {
                    changed = Record?.ChangedSince(this, Plan?.Project);
                    changedRead = true;
                }
                return changed;
            }
        }

        // Whether the editor's runner runs it now.
        private bool RunsNow
        {
            get
            {
                Func<string, bool> asked = Pipeline.RunningNow;
                return asked != null && !string.IsNullOrEmpty(RecordFile) && asked(RecordFile);
            }
        }

        private StepState StateOf(StepRecord kept)
        {
            switch (kept.State)
            {
                case StepRecord.Done: return StepState.Done;
                case StepRecord.Failed: return StepState.Failed;
                case StepRecord.Stopped: return StepState.Stopped;
                case StepRecord.Running: return Left(kept) ? StepState.Stopped : StepState.Running;
                default: return StepState.Idle;
            }
        }

        // A record that says running, left by RootView on this computer while its runner runs nothing (the script's own
        // runs, and those of another computer, cannot be told from here).
        private bool Left(StepRecord kept) =>
            kept != null && kept.State == StepRecord.Running && kept.FromRootView && kept.OnThisHost && !RunsNow;

        // Whether every file it writes is there, with no record of a run: made before records were kept.
        private bool MadeBefore
        {
            get
            {
                if (Writes.Count == 0) return false;
                foreach (string path in Writes.Values)
                    if (string.IsNullOrEmpty(path) || !(File.Exists(path) || Directory.Exists(path))) return false;
                return true;
            }
        }

        public override string ToString() => Number + " " + Step.Id;
    }

    /// <summary>An experiment's pipeline worked out for a run: its variables, its steps, their lines and states.</summary>
    public sealed class Pipeline
    {
        /// <summary>The name that stands, in Run in, for each step's line: a reserved name.</summary>
        public const string LineName = "line";

        /// <summary>The id of the step made of a whole command: the user's (Your command), or the one step of a display that declares none.</summary>
        public const string CommandId = "command";

        /// <summary>What a shell text's text is kept under in the script: &lt;name&gt;_text, made into the array &lt;name&gt; (<see cref="InScript"/>).</summary>
        public const string TextEnding = "_text";

        // How lines are joined into one command: as the experiment's one command joined its programs.
        private const string JoinWith = " && \\\n";

        // What a file's name loses to name a run, when a declaration says nothing (EventDisplay.DefaultEndings).
        internal static readonly IReadOnlyList<string> DefaultEndings = Array.AsReadOnly(new[] { ".edm4hep.root", ".root" });

        /// <summary>
        /// Where the user runs an experiment's steps on this computer, by experiment: Run in (holding {line}) and Set up, as the
        /// editor keeps them (never in a setup). Null, or empty texts: the login shell, nothing around the lines.
        /// </summary>
        public static Func<string, (string RunIn, string SetUp)> RunnerOf;

        /// <summary>
        /// Whether the editor's runner is running a step now, by the step's record file (<see cref="PlannedStep.RecordFile"/>): a
        /// record that says running while nothing runs was left by a run the editor stopped (closed, or its scripts reloaded).
        /// Null: nothing runs.
        /// </summary>
        public static Func<string, bool> RunningNow;

        private readonly List<CommandVariable> variables = new List<CommandVariable>();
        private readonly List<PlannedStep> steps = new List<PlannedStep>();
        private readonly List<PlannedStep> running = new List<PlannedStep>();
        // the variables this run gives: never made here, and counted as there
        private readonly HashSet<string> given = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // each row's value as declared, the run's over it, before the steps' files are made
        private readonly Dictionary<string, string> declaredValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string cannot;

        private Pipeline(PipelineDeclaration declared, PipelineRun run)
        {
            Project = (declared.Project ?? string.Empty).TrimEnd('/', '\\');
            RunIn = declared.RunIn ?? string.Empty;
            SetUp = declared.SetUp ?? string.Empty;
            Folder = !string.IsNullOrEmpty(run?.Folder) ? run.Folder : Path.Combine(Project, "var", "data", "reconstruction");
            Rows(declared, run);

            // 1. the steps in use, each with its line; the files they write are rows of the table
            List<InUse> inUse = StepsInUse(declared);
            MadeRows(inUse);
            // 2. on or off, and why
            int number = 0;
            foreach (InUse one in inUse) steps.Add(Placed(one, ++number, run != null && run.HereOnly));
            PassedOn();
            // 3. the run's name, where its records are kept and where its steps run
            string name = run?.Name?.Trim();
            if (string.IsNullOrEmpty(name)) name = NameOf(Value(Source()), declared.Endings ?? DefaultEndings);
            Name = string.IsNullOrWhiteSpace(name) ? "events" : name;
            Records = Path.Combine(Folder, Name + ".pipeline");
            WorkingFolder = WorkingFolderOf(Project, Records, Name);
            RunsWhereSaid();
            // 4. the files made; 5. the lines filled in; 6. what uses and makes each variable; 7. what stops a step
            Made(declared.Chosen);
            Filled();
            Used();
            Checked();
        }

        /// <summary>
        /// The pipeline of a declaration for a run (null: the declaration's own files): its steps in use, which are on and run
        /// here, the run's name, every variable's value (the files made among them), each step's line filled in, what uses and
        /// makes each variable, and why a step cannot run. Reads no record: they are read when asked for.
        /// </summary>
        public static Pipeline Plan(PipelineDeclaration declared, PipelineRun run = null)
        {
            if (declared == null) throw new ArgumentNullException(nameof(declared));
            return new Pipeline(declared, run);
        }

        /// <summary>The project's folder.</summary>
        public string Project { get; }

        /// <summary>Where the files made go.</summary>
        public string Folder { get; }

        /// <summary>The run's name: the files made are named after it ("pions": pions.reconstructed.root).</summary>
        public string Name { get; private set; }

        /// <summary>Where each step's record and log are kept: &lt;Folder&gt;/&lt;Name&gt;.pipeline.</summary>
        public string Records { get; private set; }

        /// <summary>
        /// Where each step runs: the records' folder, so that what a program leaves where it runs stays with the step's records;
        /// when that is inside Assets or Packages (Unity would import it), &lt;project&gt;/Library/RootView/Pipeline/&lt;Name&gt;. Each
        /// line goes there itself (a cd within <see cref="PlannedStep.AsItRuns"/>): the runner creates it first.
        /// </summary>
        public string WorkingFolder { get; private set; }

        /// <summary>What a step's preview says of where it runs.</summary>
        public string WorkingFolderSaid => $"Runs in {Shown(WorkingFolder)}, so the files a program leaves where it runs stay with the step's records.";

        /// <summary>The line each step's line runs in, as planned with (holding {line}); empty: the login shell.</summary>
        public string RunIn { get; }

        /// <summary>The lines run before each step's line, as planned with; empty: none.</summary>
        public string SetUp { get; }

        /// <summary>The whole table: the declaration's rows and the steps' files among them, each with what uses and makes it.</summary>
        public IReadOnlyList<CommandVariable> Variables => variables;

        /// <summary>The steps in use, in order.</summary>
        public IReadOnlyList<PlannedStep> Steps => steps;

        /// <summary>A step by its id; null: none.</summary>
        public PlannedStep this[string id] => steps.Find(one => string.Equals(one.Step.Id, id, StringComparison.Ordinal));

        /// <summary>A variable's value as this run has it (a file's full path, a shell text as written); "" when it has none.</summary>
        public string Value(string variable) => Row(variable)?.Value ?? string.Empty;

        /// <summary>
        /// A variable's value as the declaration has it, the run's value over it, before the steps' files are made: what the file
        /// of a step that is off keeps when it passes nothing on (the script's fallback). "" when it has none.
        /// </summary>
        public string Declared(string variable) => variable != null && declaredValues.TryGetValue(variable, out string value) ? value : string.Empty;

        /// <summary>The first step on that simulates (takes the generation, makes the simulation); null: none.</summary>
        public PlannedStep Simulator => steps.Find(one => one.On && one.Step.Simulates);

        /// <summary>The steps this run runs here, in order.</summary>
        public IReadOnlyList<PlannedStep> Running => running;

        /// <summary>Why this run cannot run here: the first step that cannot ("Merge: …"), or "Nothing runs here: …"; null when it can.</summary>
        public string Cannot => cannot;

        /// <summary>
        /// The steps run here joined into one command, as the experiment's one command was (what Copy all copies): their
        /// templates and lines joined, the filled spans moved to where they stand in it, the first line's problem (said with
        /// its step's title when several run). It runs in <see cref="WorkingFolder"/>; its Output is the last step's file.
        /// </summary>
        public EventDisplayCommand Command()
        {
            var made = new EventDisplayCommand { WorkingDirectory = WorkingFolder, Template = string.Empty };
            if (running.Count == 0)
            {
                made.Output = Value("output");
                made.Problem = cannot ?? "Nothing runs here.";
                return made;
            }
            var templates = new List<string>();
            int timeout = 0;
            foreach (PlannedStep step in running)
            {
                templates.Add(step.Template);
                timeout += Math.Max(0, step.Step.TimeoutSeconds);
                if (made.Problem == null && step.Command?.Line == null)
                {
                    string problem = step.Command?.Problem ?? "its line cannot be made.";
                    made.Problem = running.Count > 1 ? step.Step.Title + ": " + problem : problem;
                }
            }
            made.Template = Joined(templates);
            made.TimeoutSeconds = Math.Max(made.TimeoutSeconds, timeout);
            PlannedStep last = running[running.Count - 1];
            string judged = last.Step.Writes.First;
            made.Output = judged != null && last.Writes.TryGetValue(judged, out string path) ? path : Value("output");
            if (made.Problem != null) return made;
            // the lines joined as the templates are: each one's spans moved by what comes before it
            var text = new StringBuilder();
            foreach (PlannedStep step in running)
            {
                if (string.IsNullOrWhiteSpace(step.Command.Line)) continue;
                if (text.Length > 0) text.Append(JoinWith);
                int at = text.Length;
                foreach (CommandSpan span in step.Command.Filled) made.Filled.Add(new CommandSpan(span.Start + at, span.Length, span.Name));
                text.Append(step.Command.Line);
            }
            made.Line = text.ToString();
            return made;
        }

        /// <summary>
        /// What a row's tooltip says of its use: "Used by Merge and Reconstruct." (the steps on that use it); "Used by Merge,
        /// which is off until it is above 0." for what turns a step on (<see cref="PlannedStep.Waits"/>); "Not used: Merge is
        /// off." while every step that uses it is off otherwise; and, for a file a step writes, "Made by Merge (its program).".
        /// Empty: no step uses or makes it.
        /// </summary>
        public string UsedSaid(CommandVariable variable)
        {
            if (variable == null) return string.Empty;
            var said = new List<string>();
            var users = new List<PipelineStep>();
            var on = new List<PipelineStep>();
            var waiting = new List<PlannedStep>();
            if (variable.UsedBy != null)
                foreach (string id in variable.UsedBy)
                    if (this[id] is PlannedStep user)
                    {
                        users.Add(user.Step);
                        if (user.On) on.Add(user.Step);
                        else if (TurnsOn(user, variable.Name)) waiting.Add(user);
                    }
            if (on.Count > 0) said.Add($"Used by {Titles(on)}.");
            else if (waiting.Count > 0)
                said.Add($"Used by {Titles(waiting.ConvertAll(one => one.Step))}, which {(waiting.Count == 1 ? "is" : "are")} off until {Until(waiting[0], variable.Name)}.");
            else if (users.Count > 0) said.Add($"Not used: {Titles(users)} {(users.Count == 1 ? "is" : "are")} off.");
            if (variable.MadeBy != null && this[variable.MadeBy] is PlannedStep maker) said.Add($"Made by {Who(maker.Step)}.");
            return string.Join(" ", said);
        }

        // Whether a variable is one of what a step that waits needs set (OnlyWith): what turns it on.
        private static bool TurnsOn(PlannedStep step, string variable) =>
            step.Waits && step.Step.OnlyWith.Exists(one => string.Equals(one, variable, StringComparison.OrdinalIgnoreCase));

        // What a step that waits waits for, as said of one of what it needs: "it is above 0", "{noise} is set".
        private string Until(PlannedStep step, string variable)
        {
            string name = step.Unmet.Exists(one => string.Equals(one, variable, StringComparison.OrdinalIgnoreCase)) || step.Unmet.Count == 0 ? null : step.Unmet[0];
            CommandVariable row = Row(name ?? variable);
            string state = row != null && (row.Type == VariableType.Count || row.Type == VariableType.Number) ? "above 0" : "set";
            return (name == null ? "it" : "{" + name + "}") + " is " + state;
        }

        // ---- planning --------------------------------------------------------------------------------

        // A step in use while it is planned: the step, its line (the user's or its own), and the user's switch.
        private sealed class InUse
        {
            public PipelineStep Step;
            public string Line;
            public bool Yours;
            public bool SwitchedOff;
            // the steps the user's whole command takes the place of
            public List<PipelineStep> Replaced;
        }

        // The files a step in use writes, and those of the steps it takes the place of after them.
        private static IEnumerable<KeyValuePair<string, string>> WritesOf(InUse one)
        {
            foreach (KeyValuePair<string, string> written in one.Step.Writes) yield return written;
            if (one.Replaced == null) yield break;
            foreach (PipelineStep replaced in one.Replaced)
                foreach (KeyValuePair<string, string> written in replaced.Writes)
                    if (!one.Step.Writes.Contains(written.Key)) yield return written;
        }

        // The declaration's rows, the run's values over them (a value given that has no row gets one), the run's events.
        private void Rows(PipelineDeclaration declared, PipelineRun run)
        {
            if (declared.Variables != null)
                foreach (CommandVariable one in declared.Variables)
                    if (one != null) variables.Add(Copy(one));
            int events = run != null && run.Events > 0 ? run.Events : declared.Events;
            if (events > 0)
            {
                string said = events.ToString(CultureInfo.InvariantCulture);
                if (Row("events") is CommandVariable row) row.Value = said;
                else variables.Insert(ComputedEnd(), CommandVariable.Computed("events", said, "How many events each step takes.", VariableType.Count));
            }
            if (Row("project") == null && Project.Length > 0)
                variables.Insert(ComputedEnd(), CommandVariable.Computed("project", Project, "The project's folder.", VariableType.Folder));
            if (run != null)
                foreach (KeyValuePair<string, string> one in run.Given)
                {
                    if (!CommandTemplate.IsName(one.Key)) continue;
                    given.Add(one.Key);
                    if (Row(one.Key) is CommandVariable row) row.Value = one.Value ?? string.Empty;
                    else variables.Insert(ComputedEnd(), CommandVariable.Computed(one.Key, one.Value, "Given by this run."));
                }
            foreach (CommandVariable one in variables)
                if (one.Named && !string.IsNullOrEmpty(one.Name) && !declaredValues.ContainsKey(one.Name)) declaredValues[one.Name] = one.Value ?? string.Empty;
        }

        // The steps in use: each declared step with its line (the user's kept one, unless it is the step's own but for its
        // layout), the user's whole command in place of the steps of the command. None declared: one step, of the command.
        private static List<InUse> StepsInUse(PipelineDeclaration declared)
        {
            var inUse = new List<InUse>();
            IReadOnlyList<PipelineStep> declaredSteps = declared.Steps ?? new[] { OneStep(null, null, "There is no command: write one.") };
            foreach (PipelineStep step in declaredSteps)
            {
                if (step == null || inUse.Exists(one => one.Step.Id == step.Id)) continue;
                StepKept kept = null;
                if (declared.Kept != null)
                    foreach (StepKept one in declared.Kept)
                        if (one != null && one.Id == step.Id)
                        {
                            kept = one;
                            break;
                        }
                bool yours = kept != null && !string.IsNullOrWhiteSpace(kept.Line) && !step.IsOwn(kept.Line);
                string line = yours ? kept.Line : step.Line;
                inUse.Add(new InUse
                {
                    Step = step,
                    Line = string.IsNullOrWhiteSpace(line) ? null : line,
                    Yours = yours,
                    SwitchedOff = kept != null && kept.Off && step.CanSwitch,
                });
            }
            if (string.IsNullOrWhiteSpace(declared.YourCommand)) return inUse;
            var replaced = new List<PipelineStep>();
            int at = -1;
            for (int i = inUse.Count - 1; i >= 0; i--)
            {
                if (!inUse[i].Step.InCommand) continue;
                replaced.Insert(0, inUse[i].Step);
                inUse.RemoveAt(i);
                at = i;
            }
            inUse.Insert(at >= 0 ? at : inUse.Count, new InUse { Step = YourStep(declared.YourCommand, replaced), Line = declared.YourCommand, Yours = true, Replaced = replaced });
            return inUse;
        }

        // The step made of the user's whole command, in place of the steps of the command (in their order): it reads what they
        // read and none of them writes, writes what the last writes, takes what the first takes and makes what the last makes.
        private static PipelineStep YourStep(string command, List<PipelineStep> replaced)
        {
            bool alone = replaced.Count == 1 && replaced[0].Id == CommandId; // the one step of a display that declares none
            var step = new PipelineStep(CommandId, alone ? replaced[0].Title : "Your command", ProgramOf(command))
            {
                Does = alone ? replaced[0].Does : replaced.Count > 0 ? $"Your own command, in place of {Titles(replaced)}." : "Your own command.",
                Line = command,
                LineHint = alone ? replaced[0].LineHint : null,
                CanSwitch = false,
                InCommand = true,
                Place = StepPlace.Here,
            };
            if (replaced.Count == 0)
            {
                step.Reads.Add("input");
                step.Writes.Add("output", ".reconstructed.root");
                return step;
            }
            PipelineStep last = replaced[replaced.Count - 1];
            step.Takes = replaced[0].Takes;
            step.Makes = last.Makes;
            step.TimeoutSeconds = 0;
            foreach (PipelineStep one in replaced)
            {
                step.TimeoutSeconds = Math.Max(step.TimeoutSeconds, one.TimeoutSeconds);
                foreach (string read in one.Reads)
                    if (!replaced.Exists(other => other.Writes.Contains(read)) && !step.Reads.Exists(known => string.Equals(known, read, StringComparison.OrdinalIgnoreCase)))
                        step.Reads.Add(read);
            }
            foreach (KeyValuePair<string, string> written in last.Writes) step.Writes.Add(written.Key, written.Value, last.Writes.WhatOf(written.Key));
            return step;
        }

        // The files the steps write are the command's own: each gets a row, after the files' rows, in the steps' order. A
        // variable of the user's under such a name is said on its row and not used.
        private void MadeRows(List<InUse> inUse)
        {
            int at = ComputedEnd();
            foreach (InUse one in inUse)
                foreach (KeyValuePair<string, string> written in WritesOf(one))
                {
                    CommandVariable row = Row(written.Key);
                    if (row != null && row.Kind == CommandVariableKind.Yours)
                    {
                        row.Problem = $"{{{row.Name}}} is one of the command's own: choose another name.";
                        row.Named = false;
                        row = null;
                    }
                    if (row == null) variables.Insert(at++, CommandVariable.Computed(written.Key, string.Empty, MadeFrom(one.Step, written.Key)));
                }
        }

        // A step in the plan, on or off and why: left out of a run here only, switched off, no line, a variable it needs not set.
        private PlannedStep Placed(InUse one, int number, bool hereOnly)
        {
            PipelineStep step = one.Step;
            var planned = new PlannedStep(step, number) { Plan = this, Line = one.Line, Yours = one.Yours, SwitchedOff = one.SwitchedOff };
            foreach (KeyValuePair<string, string> written in WritesOf(one))
                if (!step.Writes.Contains(written.Key) && !planned.AlsoWrites.Exists(known => string.Equals(known.Key, written.Key, StringComparison.OrdinalIgnoreCase)))
                    planned.AlsoWrites.Add(written);
            string why = null;
            if (hereOnly && step.Place == StepPlace.Elsewhere) why = "Left out: an event's steps run here only.";
            else if (one.SwitchedOff) why = "Switched off.";
            else if (one.Line == null)
            {
                why = string.IsNullOrWhiteSpace(step.LineHint) ? "No line yet." : step.LineHint.Trim();
                planned.OffState = StepState.NoLine;
            }
            else
            {
                foreach (string needed in step.OnlyWith)
                    if (!IsSet(Row(needed)) && !planned.Unmet.Exists(known => string.Equals(known, needed, StringComparison.OrdinalIgnoreCase)))
                        planned.Unmet.Add(needed);
                if (planned.Unmet.Count > 0)
                {
                    why = string.IsNullOrWhiteSpace(step.OffWhy) ? $"Off while {{{planned.Unmet[0]}}} is not set." : step.OffWhy.Trim();
                    planned.Waits = true;
                }
            }
            planned.On = why == null;
            if (planned.On && step.Place == StepPlace.Elsewhere) why = $"Runs {Where(step)}, not here.";
            planned.Here = planned.On && step.Place == StepPlace.Here;
            planned.Off = why;
            return planned;
        }

        // What each step's template reads the names passed on as: a step that is off passes its file on under the name it reads
        // (OffGives), until a step that is on writes that file again.
        private void PassedOn()
        {
            var passed = new List<KeyValuePair<string, string>>();
            foreach (PlannedStep step in steps)
            {
                step.Passed = new List<KeyValuePair<string, string>>(passed);
                step.Template = step.Line == null ? null : Renamed(step.Line, step.Passed);
                if (step.On)
                {
                    foreach (KeyValuePair<string, string> written in step.Step.Writes)
                        passed.RemoveAll(one => string.Equals(one.Key, written.Key, StringComparison.OrdinalIgnoreCase));
                }
                else
                    foreach (KeyValuePair<string, string> gives in step.Step.OffGives)
                        if (CommandTemplate.IsName(gives.Key) && CommandTemplate.IsName(gives.Value)) passed.Add(gives);
            }
        }

        // The file a run is named after: the first file read by a step that is on and written by none that is on, a name passed
        // on followed back to the file it stands for. None: input.
        private string Source()
        {
            foreach (PlannedStep step in steps)
            {
                if (!step.On) continue;
                foreach (string read in step.Step.Reads)
                {
                    string file = Follow(read, step.Passed);
                    if (!steps.Exists(other => other.On && other.Step.Writes.Contains(file))) return file;
                }
            }
            return "input";
        }

        // The files the steps write, in their order: made here, &lt;folder&gt;/&lt;name&gt;&lt;ending&gt; (a file the user chose is never
        // written: this run makes its own); made elsewhere, the file chosen if any; off, the file it passes on, else the value
        // declared, else the path it would have, so that the lines still fill. A file the run gives stays the run's. A step
        // that is off writes its own where it would make them, in its own line only: the later steps read what it passes on.
        private void Made(IReadOnlyCollection<string> chosenFiles)
        {
            var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (chosenFiles != null)
                foreach (string one in chosenFiles)
                    if (!string.IsNullOrEmpty(one)) chosen.Add(one);
            foreach (PlannedStep step in steps)
                foreach (KeyValuePair<string, string> written in step.Step.Writes)
                {
                    string variable = written.Key;
                    string made = Path.Combine(Folder, Name + written.Value);
                    if (!step.On) step.OwnWrites[variable] = made;
                    if (given.Contains(variable)) continue;
                    if (step.Here) Put(variable, made);
                    else if (step.On) Put(variable, chosen.Contains(variable) && Value(variable).Length > 0 ? Value(variable) : made);
                    else if (step.Step.OffGives.TryGetValue(variable, out string source) && CommandTemplate.IsName(source)) Put(variable, Value(source));
                    else if (Value(variable).Length == 0) Put(variable, made);
                }
            // what the steps the user's command takes the place of wrote, where they wrote it: its line may write them
            foreach (PlannedStep step in steps)
                foreach (KeyValuePair<string, string> written in step.AlsoWrites)
                    if (!given.Contains(written.Key)) Put(written.Key, Path.Combine(Folder, Name + written.Value));
        }

        // Each step's line filled in, as the command was: its records' files, and the line as the runner runs it. A step that
        // is off writes its own files where it would make them (copied and run all the same, it writes over nothing).
        private void Filled()
        {
            Split(out Dictionary<string, string> plain, out Dictionary<string, string> texts);
            foreach (PlannedStep step in steps)
            {
                step.RecordFile = Path.Combine(Records, step.Step.Id + ".state");
                step.LogFile = Path.Combine(Records, step.Step.Id + ".log");
                Dictionary<string, string> values = plain;
                if (step.OwnWrites.Count > 0)
                {
                    values = new Dictionary<string, string>(plain, StringComparer.OrdinalIgnoreCase);
                    foreach (KeyValuePair<string, string> own in step.OwnWrites) values[own.Key] = own.Value;
                }
                string judged = step.Step.Writes.First;
                var made = new EventDisplayCommand
                {
                    Template = step.Template ?? string.Empty,
                    WorkingDirectory = WorkingFolder,
                    Output = judged != null ? ValueIn(step, judged) : null,
                    Says = step.Step.Program != null ? $"{step.Step.Title} ({step.Step.Program})…" : step.Step.Title + "…",
                };
                if (step.Step.TimeoutSeconds > 0) made.TimeoutSeconds = step.Step.TimeoutSeconds;
                if (step.Template == null) made.Problem = step.Off ?? "There is no line.";
                else made.Line = CommandTemplate.Expand(step.Template, values, texts, made.Filled, out made.Problem);
                step.Command = made;
                if (made.Line == null) continue;
                step.AsItRuns = Wrap(made.Line, WorkingFolder, SetUp, RunIn, values, out string problem);
                step.RunInProblem = problem;
            }
        }

        // A variable's value as a step's own line has it: a file a step that is off writes, where it would make it.
        private string ValueIn(PlannedStep step, string variable) =>
            step.OwnWrites.TryGetValue(variable, out string own) ? own : Value(variable);

        // What uses and makes each variable, and what each step reads, writes and uses. A variable that only steps off use is
        // not used, but for what turns one of them on (one of what it waits for: a count at 0 must stay one to set).
        private void Used()
        {
            Split(out _, out Dictionary<string, string> texts);
            foreach (PlannedStep step in steps)
            {
                foreach (string name in Through(step.Template, texts))
                    if (Row(name) is CommandVariable row && !row.UsedBy.Contains(step.Step.Id)) row.UsedBy.Add(step.Step.Id);
                foreach (KeyValuePair<string, string> written in step.Step.Writes)
                    if (Row(written.Key) is CommandVariable row && (row.MadeBy == null || step.On)) row.MadeBy = step.Step.Id;
                foreach (KeyValuePair<string, string> written in step.AlsoWrites)
                    if (Row(written.Key) is CommandVariable row && row.MadeBy == null) row.MadeBy = step.Step.Id;

                List<string> lineUses = Through(step.Line, texts);
                var uses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string name in lineUses)
                {
                    if (!(Row(name) is CommandVariable row) || uses.ContainsKey(row.Name)) continue;
                    uses[row.Name] = ValueIn(step, row.Name);
                    if (row.Type == VariableType.File || row.Type == VariableType.Folder) step.Paths.Add(row.Name);
                }
                step.Uses = uses;
                var reads = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string read in step.Step.Reads)
                    if (!reads.ContainsKey(read) && (step.Line == null || lineUses.Exists(one => string.Equals(one, read, StringComparison.OrdinalIgnoreCase))))
                        reads[read] = Value(read);
                step.Reads = reads;
                var writes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> written in step.Step.Writes) writes[written.Key] = ValueIn(step, written.Key);
                step.Writes = writes;
            }
            foreach (CommandVariable row in variables)
                if (row.UsedBy.Count > 0 && !row.UsedBy.Exists(id => this[id] is PlannedStep user && (user.On || TurnsOn(user, row.Name)))) row.Used = false;
        }

        // Why each step that runs here cannot (a value missing in its line, a file it reads not there that no step before it
        // makes and the run does not give, Run in), and what is said of it (a file outside what Run in mounts, a file nothing
        // after it reads, a relative path read where it runs); then why the run cannot.
        private void Checked()
        {
            Split(out _, out Dictionary<string, string> texts);
            var madeHere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool mounts = RunIn.Length > 0 && CommandTemplate.Used(RunIn).Exists(one => string.Equals(one, "project", StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < steps.Count; i++)
            {
                PlannedStep step = steps[i];
                if (!step.Here) continue;
                running.Add(step);
                string title = step.Step.Title;
                if (step.Command.Line == null)
                {
                    step.Cannot = step.Command.Problem;
                    step.CannotSaid = title + ": " + step.Command.Problem;
                }
                else
                {
                    foreach (KeyValuePair<string, string> read in step.Reads)
                    {
                        if (string.IsNullOrEmpty(read.Value)) continue;
                        string file = Follow(read.Key, step.Passed);
                        if (madeHere.Contains(read.Key) || madeHere.Contains(file) || given.Contains(read.Key) || given.Contains(file) || Exists(read.Value)) continue;
                        // by the name its line reads it under: {input}, when a step off before it passes the simulation on
                        step.Cannot = step.CannotSaid = $"{title} needs {{{file}}}: {Shown(read.Value)} is not there.";
                        break;
                    }
                    if (step.Cannot == null && step.Step.Check?.Invoke(step.Uses) is string refused && refused.Length > 0)
                    {
                        step.Cannot = refused;
                        step.CannotSaid = title + ": " + refused;
                    }
                    if (step.Cannot == null && step.AsItRuns == null) step.Cannot = step.CannotSaid = step.RunInProblem ?? "Its line cannot be run.";
                }
                var said = new List<string>();
                if (mounts)
                    foreach (string path in AllOf(step.Reads, step.Writes))
                        if (path.Length > 0 && Project.Length > 0 && !Within(path, Project))
                        {
                            said.Add($"{Path.GetFileName(path)} is outside the project: Run in mounts the project only, it may not see it.");
                            break;
                        }
                foreach (KeyValuePair<string, string> written in step.Step.Writes)
                    if (!string.Equals(written.Key, "output", StringComparison.OrdinalIgnoreCase) && !ReadAfter(i, written.Key, texts))
                        said.Add($"{title} writes {{{written.Key}}}, which nothing after it reads.");
                string relative = RelativeOfProject(step.Command.Line);
                if (relative != null)
                    said.Add($"{relative} is read from {Shown(WorkingFolder)}, where the step runs, not from the project's folder: write {{project}}/{relative}.");
                step.Warning = said.Count == 0 ? null : string.Join(" ", said);
                foreach (KeyValuePair<string, string> written in step.Step.Writes) madeHere.Add(written.Key);
            }
            PlannedStep stopped = running.Find(one => one.Cannot != null);
            if (stopped != null) cannot = stopped.CannotSaid;
            else if (running.Count == 0)
            {
                PlannedStep elsewhere = steps.Find(one => one.On);
                cannot = elsewhere != null ? $"Nothing runs here: {elsewhere.Step.Title} runs {Where(elsewhere.Step)}."
                    : steps.Count == 1 ? steps[0].Off ?? "Nothing runs here."
                    : "Nothing runs here: every step is off.";
            }
        }

        // Whether a step on after the i-th reads a variable: its line uses it (in a shell text it uses among them, a name passed
        // on by a step that is off renamed), or a file its line reads stands for it. What a step declares it reads and its line
        // does not use is not read.
        private bool ReadAfter(int i, string variable, IReadOnlyDictionary<string, string> texts)
        {
            for (int j = i + 1; j < steps.Count; j++)
            {
                PlannedStep later = steps[j];
                if (!later.On) continue;
                if (Through(later.Template, texts).Exists(one => string.Equals(one, variable, StringComparison.OrdinalIgnoreCase))) return true;
                foreach (string read in later.Reads.Keys)
                    if (string.Equals(Follow(read, later.Passed), variable, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // The first relative path a filled line names that is in the project's folder but not where the steps run (a file of the
        // project, written as from its folder, which is not found from there); null: none. A word, or what follows the "=" of
        // one (-Pname=a.xml), each of its parts between commas; only what looks like a path (a dot or a slash in it), so that
        // planning stays cheap.
        private string RelativeOfProject(string line)
        {
            if (string.IsNullOrEmpty(line) || Project.Length == 0 || string.IsNullOrEmpty(WorkingFolder)) return null;
            if (Within(Project, WorkingFolder) && Within(WorkingFolder, Project)) return null;
            foreach (string word in CommandTemplate.Words(line))
            {
                string bare = Unquoted(word);
                if (string.IsNullOrEmpty(bare)) continue;
                int equals = bare.IndexOf('=');
                foreach (string part in (equals >= 0 ? bare.Substring(equals + 1) : bare).Split(','))
                {
                    string path = part.StartsWith("./", StringComparison.Ordinal) ? part.Substring(2) : part;
                    if (!LooksRelative(path)) continue;
                    if (Exists(Path.Combine(Project, path)) && !Exists(Path.Combine(WorkingFolder, path))) return path;
                }
            }
            return null;
        }

        // A word of a line as the program gets it, its quotes and backslashes taken away; null when the shell would put
        // something into it ($, `): what it comes to is not known here.
        private static string Unquoted(string word)
        {
            if (string.IsNullOrEmpty(word) || word.IndexOf('$') >= 0 || word.IndexOf('`') >= 0) return null;
            var bare = new StringBuilder(word.Length);
            char quote = '\0';
            for (int i = 0; i < word.Length; i++)
            {
                char c = word[i];
                if (quote == '\'')
                {
                    if (c == '\'') quote = '\0';
                    else bare.Append(c);
                }
                else if (c == '\\' && i + 1 < word.Length) bare.Append(word[++i]);
                else if (quote == '"')
                {
                    if (c == '"') quote = '\0';
                    else bare.Append(c);
                }
                else if (c == '"' || c == '\'') quote = c;
                else bare.Append(c);
            }
            return bare.ToString();
        }

        // Whether a part of a word may be a relative path: a dot or a slash in it, not an option, nothing the shell expands, no address.
        private static bool LooksRelative(string path)
        {
            if (string.IsNullOrEmpty(path) || path == "." || path == ".." || path.IndexOf("://", StringComparison.Ordinal) >= 0) return false;
            char first = path[0];
            if (first == '/' || first == '~' || first == '-' || first == '\\') return false;
            if (path.IndexOfAny(new[] { '*', '?', '[', '{', '}', '\n' }) >= 0) return false;
            return path.IndexOf('.') >= 0 || path.IndexOf('/') >= 0;
        }

        // ---- the experiment's own command -------------------------------------------------------------

        /// <summary>
        /// The experiment's own command: its InCommand steps that the settings switch on, their declared lines joined, a
        /// name passed on renamed. No kept line, no switch of the user's: what Reset brings back (DefaultCommand). Null when
        /// no step of the command is on. <paramref name="isSet"/> says whether a variable is set (a file chosen, a number
        /// above 0); null: none is.
        /// </summary>
        public static string CommandOf(IReadOnlyList<PipelineStep> steps, Func<string, bool> isSet)
        {
            if (steps == null) return null;
            var lines = new List<string>();
            // what the steps off pass on, in their order: a later line reads the variable read by the step that is off
            var passed = new List<KeyValuePair<string, string>>();
            foreach (PipelineStep step in steps)
            {
                if (step == null) continue;
                bool on = !string.IsNullOrWhiteSpace(step.Line);
                foreach (string needed in step.OnlyWith)
                    if (isSet == null || !isSet(needed)) on = false;
                if (!on)
                {
                    foreach (KeyValuePair<string, string> gives in step.OffGives) passed.Add(gives);
                    continue;
                }
                if (step.InCommand) lines.Add(Renamed(step.Line, passed));
                // a file this step writes is its own from here on, whatever a step before passed on under its name
                foreach (KeyValuePair<string, string> written in step.Writes)
                    passed.RemoveAll(one => string.Equals(one.Key, written.Key, StringComparison.OrdinalIgnoreCase));
            }
            return lines.Count == 0 ? null : Joined(lines);
        }

        // A line with the names passed on by the steps off renamed, the latest first (a name passed on twice ends at the first).
        internal static string Renamed(string line, List<KeyValuePair<string, string>> passed)
        {
            for (int i = passed.Count - 1; i >= 0; i--) line = CommandTemplate.Rename(line, passed[i].Key, passed[i].Value);
            return line;
        }

        // The variable a name passed on stands for, as Renamed renames it.
        private static string Follow(string name, List<KeyValuePair<string, string>> passed)
        {
            for (int i = passed.Count - 1; i >= 0; i--)
                if (string.Equals(passed[i].Key, name, StringComparison.OrdinalIgnoreCase)) name = passed[i].Value;
            return name;
        }

        /// <summary>Lines joined into one command, each to run when the one before ended well: "a &amp;&amp; \\\nb". Empty lines are left out.</summary>
        public static string Joined(IEnumerable<string> lines)
        {
            var kept = new List<string>();
            if (lines != null)
                foreach (string one in lines)
                    if (!string.IsNullOrWhiteSpace(one)) kept.Add(one);
            return string.Join(JoinWith, kept);
        }

        /// <summary>A file's name without the longest of <paramref name="endings"/> it ends with (case aside): the name of a run on it. "" for none.</summary>
        public static string NameOf(string file, IReadOnlyList<string> endings)
        {
            string name = Path.GetFileName(file ?? string.Empty);
            string longest = null;
            if (endings != null)
                foreach (string ending in endings)
                    if (!string.IsNullOrEmpty(ending) && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase) && (longest == null || ending.Length > longest.Length))
                        longest = ending;
            return longest != null ? name.Substring(0, name.Length - longest.Length) : name;
        }

        private static readonly Regex Assignment = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*=", RegexOptions.CultureInvariant);

        /// <summary>The program a line runs: its first word after any NAME=value, without its folder ("A=1 /opt/bin/reco -x" runs "reco"); null: none.</summary>
        public static string ProgramOf(string line)
        {
            foreach (string word in CommandTemplate.Words(line))
            {
                if (word == "\n") break;
                if (Assignment.IsMatch(word)) continue;
                string bare = word.Trim('"', '\'');
                if (bare.IndexOf('{') < 0 && bare.IndexOf('/') >= 0) bare = Path.GetFileName(bare);
                return bare.Length > 0 ? bare : null;
            }
            return null;
        }

        /// <summary>Whether a variable counts as set: a file, folder, word or shell text that is not empty; a count or number above 0.</summary>
        public static bool IsSet(CommandVariable variable)
        {
            if (variable == null) return false;
            string value = (variable.Value ?? string.Empty).Trim();
            if (variable.Type == VariableType.Count || variable.Type == VariableType.Number)
                return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && number > 0;
            return value.Length > 0;
        }

        /// <summary>
        /// The one step of a display that declares none: Reconstruct, whose own line is the experiment's command
        /// (<paramref name="line"/>; null: none, <paramref name="lineHint"/> says so), which reads {input} and writes {output}.
        /// The user's own command takes its place in a plan, as it took the command's.
        /// </summary>
        public static PipelineStep OneStep(string line, IEnumerable<string> formerLines, string lineHint)
        {
            var step = new PipelineStep(CommandId, "Reconstruct", ProgramOf(line))
            {
                Does = "The experiment's command, run on the event file: it reads {input} and writes {output}.",
                Line = string.IsNullOrWhiteSpace(line) ? null : line,
                LineHint = lineHint,
                Takes = RootView.Physics.Stage.Simulation,
                Makes = RootView.Physics.Stage.Reconstruction,
                CanSwitch = false,
                InCommand = true,
                Reads = { "input" },
                Writes = { { "output", ".reconstructed.root" } },
            };
            if (formerLines != null)
                foreach (string one in formerLines)
                    if (!string.IsNullOrWhiteSpace(one)) step.FormerLines.Add(one);
            return step;
        }

        // ---- running a line ----------------------------------------------------------------------------

        /// <summary>
        /// A step's line as the runner runs it: Set up (under set -e), then the line (set +e), in place of {line} in Run in,
        /// as one word (<see cref="CommandTemplate.Quote"/>); Run in's other {names} filled from <paramref name="values"/>.
        /// Empty Run in: that text itself. Null, with a problem, when Run in has no {line} or names a variable without a value.
        /// </summary>
        public static string Wrap(string line, string setUp, string runIn, IReadOnlyDictionary<string, string> values, out string problem) =>
            Wrap(line, null, setUp, runIn, values, out problem);

        /// <summary>
        /// The same, the line run in <paramref name="folder"/> (null: where the runner starts it): "cd '&lt;folder&gt;' &amp;&amp; &lt;line&gt;"
        /// after Set up, so that it holds in the login shell, through any Run in, and in the script alike.
        /// </summary>
        public static string Wrap(string line, string folder, string setUp, string runIn, IReadOnlyDictionary<string, string> values, out string problem)
        {
            problem = null;
            if (string.IsNullOrWhiteSpace(line))
            {
                problem = "There is no line.";
                return null;
            }
            var text = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(setUp)) text.Append("set -e\n").Append(setUp.Trim()).Append("\nset +e\n");
            if (!string.IsNullOrEmpty(folder)) text.Append("cd ").Append(CommandTemplate.Quote(folder)).Append(" && ");
            text.Append(line);
            string wrapped = text.ToString();
            if (string.IsNullOrWhiteSpace(runIn)) return wrapped;
            if (!CommandTemplate.Used(runIn).Exists(one => string.Equals(one, LineName, StringComparison.OrdinalIgnoreCase)))
            {
                problem = "Run in needs {line}: where each step's line goes.";
                return null;
            }
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (values != null)
                foreach (KeyValuePair<string, string> one in values) all[one.Key] = one.Value;
            all[LineName] = wrapped;
            string made = CommandTemplate.Expand(runIn.Trim(), all, out string why);
            if (made == null) problem = "Run in: " + why;
            return made;
        }

        // ---- the script --------------------------------------------------------------------------------

        /// <summary>
        /// A template as the script writes it (bash): each {name} as the script's variable of that name (the table's, case
        /// aside), so that the program gets the words RootView's line gives it. A value: "${name}" (within "…" ${name}, within
        /// '…' '"${name}"', in quotes of its own "${name}"). A shell text, made into the array of its words: alone "${name[@]}";
        /// within quotes, or in quotes of its own, its words joined by spaces ("${name[*]}"). A name the table does not have
        /// stays as written.
        /// </summary>
        public static string InScript(string template, IReadOnlyList<CommandVariable> variables)
        {
            if (string.IsNullOrEmpty(template)) return template ?? string.Empty;
            var text = new StringBuilder(template.Length + 32);
            int at = 0;
            foreach ((CommandSpan span, char within, bool own) in CommandTemplate.Placed(template))
            {
                text.Append(template, at, span.Start - at);
                at = span.Start + span.Length;
                CommandVariable row = Find(variables, span.Name);
                if (row == null)
                {
                    text.Append(template, span.Start, span.Length);
                    continue;
                }
                bool shellText = row.AsWritten || row.Type == VariableType.ShellText;
                string whole = shellText ? row.Name + "[*]" : row.Name;
                if (own) text.Append("\"${").Append(whole).Append("}\"");
                else if (within == '"') text.Append("${").Append(whole).Append('}');
                else if (within == '\'') text.Append("'\"${").Append(whole).Append("}\"'");
                else if (shellText) text.Append("\"${").Append(row.Name).Append("[@]}\"");
                else text.Append("\"${").Append(row.Name).Append("}\"");
            }
            text.Append(template, at, template.Length - at);
            return text.ToString();
        }

        // A variable of a table by its name, case aside (only one whose name can be used).
        private static CommandVariable Find(IReadOnlyList<CommandVariable> variables, string name)
        {
            if (variables == null || string.IsNullOrEmpty(name)) return null;
            foreach (CommandVariable one in variables)
                if (one != null && one.Named && string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase)) return one;
            return null;
        }

        // ---- the table ---------------------------------------------------------------------------------

        // A row by its name, case aside (only one whose name can be used).
        private CommandVariable Row(string name) => Find(variables, name);

        // A row's value set (the row of a file a step writes is always there).
        private void Put(string name, string value)
        {
            if (Row(name) is CommandVariable row) row.Value = value ?? string.Empty;
        }

        // Where the rows the display works out end: the files made go there.
        private int ComputedEnd() => variables.FindLastIndex(one => one.Kind == CommandVariableKind.Computed) + 1;

        // What the rows say of where the steps run: not in the project's folder, so that a relative path written in a line, or
        // in a shell text put into one, is read from where the step runs.
        private void RunsWhereSaid()
        {
            if (Project.Length == 0 || !(Row("project") is CommandVariable project)) return;
            string where = Shown(WorkingFolder);
            if (project.Kind == CommandVariableKind.Computed)
                project.From = $"The project's folder. Each step runs in {where}: a relative path in a line is read from there, so write {{project}}/… for a file of the project.";
            foreach (CommandVariable row in variables)
                if (row.Named && (row.AsWritten || row.Type == VariableType.ShellText))
                    row.From = ((row.From ?? string.Empty).TrimEnd() + $" A relative path in it is read from {where}, where the steps run: write {{project}}/… for a file of the project.").TrimStart();
        }

        // The values to fill the lines with: shell texts as written, the others as one word each.
        private void Split(out Dictionary<string, string> plain, out Dictionary<string, string> texts)
        {
            plain = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (CommandVariable one in variables)
                if (one.Named && !plain.ContainsKey(one.Name) && !texts.ContainsKey(one.Name))
                    (one.AsWritten ? texts : plain)[one.Name] = one.Value ?? string.Empty;
        }

        // The names a line uses, those in the shell texts it uses among them, each once, in their order.
        private static List<string> Through(string template, IReadOnlyDictionary<string, string> texts)
        {
            var names = new List<string>();
            void Walk(string text)
            {
                foreach (string name in CommandTemplate.Used(text))
                {
                    if (names.Exists(one => string.Equals(one, name, StringComparison.OrdinalIgnoreCase))) continue;
                    names.Add(name);
                    if (texts.TryGetValue(name, out string written)) Walk(written);
                }
            }
            if (!string.IsNullOrEmpty(template)) Walk(template);
            return names;
        }

        // What a row of a file a step makes says of itself.
        private static string MadeFrom(PipelineStep step, string variable)
        {
            string what = step.Writes.WhatOf(variable);
            if (string.IsNullOrWhiteSpace(what)) return $"Made by {Who(step)}. Its full path.";
            what = what.Trim();
            return $"Made by {Who(step)}: {what}{(what.EndsWith(".", StringComparison.Ordinal) ? string.Empty : ".")} Its full path.";
        }

        // A step as a sentence names it: "Merge (mixer)", by its title and its program.
        private static string Who(PipelineStep step) => step.Program != null ? $"{step.Title} ({step.Program})" : step.Title;

        // Steps by their titles: "Merge", "Merge and Reconstruct", "Simulate, Merge and Reconstruct".
        private static string Titles(List<PipelineStep> steps)
        {
            var titles = steps.ConvertAll(one => one.Title);
            if (titles.Count <= 1) return titles.Count == 1 ? titles[0] : string.Empty;
            return string.Join(", ", titles.GetRange(0, titles.Count - 1)) + " and " + titles[titles.Count - 1];
        }

        // Where a step runs when that is elsewhere: "on the cluster".
        private static string Where(PipelineStep step) => string.IsNullOrWhiteSpace(step.Elsewhere) ? "elsewhere" : step.Elsewhere.Trim();

        private static IEnumerable<string> AllOf(IReadOnlyDictionary<string, string> reads, IReadOnlyDictionary<string, string> writes)
        {
            foreach (string one in reads.Values) yield return one ?? string.Empty;
            foreach (string one in writes.Values) yield return one ?? string.Empty;
        }

        private static bool Exists(string path) => !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path));

        // ---- places ------------------------------------------------------------------------------------

        // Where a run's steps run: its records' folder, unless that is where Unity imports what is left there.
        private static string WorkingFolderOf(string project, string records, string name)
        {
            if (string.IsNullOrEmpty(project)) return records;
            foreach (string imported in new[] { "Assets", "Packages" })
                if (Within(records, Path.Combine(project, imported)))
                    return Path.Combine(project, "Library", "RootView", "Pipeline", name);
            return records;
        }

        // Whether a path is a folder or within it (macOS's folders are named case aside).
        private static bool Within(string path, string folder)
        {
            try
            {
                string full = Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/') + "/";
                string root = Path.GetFullPath(folder).Replace('\\', '/').TrimEnd('/') + "/";
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return false;
            }
        }

        // A path as it is shown: from the project's folder when inside it.
        private string Shown(string path)
        {
            string kept = StepRecord.Kept(path, Project);
            return string.IsNullOrEmpty(kept) ? path : kept;
        }

        // A row of the declaration, copied: what uses and makes it is the plan's to say.
        private static CommandVariable Copy(CommandVariable one) => new CommandVariable
        {
            Name = one.Name,
            Label = one.Label,
            Value = one.Value ?? string.Empty,
            Kind = one.Kind,
            AsWritten = one.AsWritten,
            From = one.From ?? string.Empty,
            Field = one.Field,
            Used = one.Used,
            Problem = one.Problem,
            Named = one.Named,
            Type = one.Type,
        };
    }

    /// <summary>The record of a step's last run, kept beside its log by RootView and by the script alike (key=value lines).</summary>
    public sealed class StepRecord
    {
        /// <summary>What <see cref="State"/> says while the step runs.</summary>
        public const string Running = "running";
        /// <summary>What <see cref="State"/> says of a run that ended well.</summary>
        public const string Done = "done";
        /// <summary>What <see cref="State"/> says of a run that failed.</summary>
        public const string Failed = "failed";
        /// <summary>What <see cref="State"/> says of a run that was stopped.</summary>
        public const string Stopped = "stopped";

        /// <summary>The fingerprint of no line at all (a step without one).</summary>
        public const string NoLine = "none";

        /// <summary>What <see cref="By"/> says of a run of RootView's.</summary>
        public const string ByRootView = "RootView";
        /// <summary>What <see cref="By"/> says of a run of the script's.</summary>
        public const string ByScript = "script";

        /// <summary>What <see cref="Why"/> says of a run the editor stopped as its scripts were reloaded.</summary>
        public const string WhyReload = "reload";
        /// <summary>What <see cref="Why"/> says of a run the editor stopped as it closed.</summary>
        public const string WhyQuit = "quit";

        /// <summary>The step's id.</summary>
        public string Step;
        /// <summary>running, done, failed or stopped.</summary>
        public string State;
        /// <summary>
        /// Why a run the editor stopped was stopped (kept as why=, only then): <see cref="WhyReload"/>, <see cref="WhyQuit"/>.
        /// Null: not said (a Stop of the user's, a timeout, the script's own stops, any other state).
        /// </summary>
        public string Why;
        /// <summary>When it started, in UTC: 2026-12-12T16:55:41Z.</summary>
        public string Started;
        /// <summary>The computer it ran on, as `hostname` says.</summary>
        public string Host;
        /// <summary>Who ran it: RootView or script.</summary>
        public string By;
        /// <summary>The fingerprint of the line it ran (<see cref="Fingerprint"/>).</summary>
        public string Line;
        /// <summary>How long it took.</summary>
        public double Seconds;
        /// <summary>Its exit code; null while it runs, or when it never ended.</summary>
        public int? Exit;

        /// <summary>The files it read and wrote: variable → path, from the project's folder when inside it.</summary>
        public Dictionary<string, string> Files { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The other variables its line used: variable → value (a shell text as written; a file or folder as Files keeps it).</summary>
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A record as it was written; null if there is none, or it cannot be read.</summary>
        public static StepRecord Read(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
            var record = new StepRecord();
            bool said = false;
            foreach (string line in lines)
            {
                int equals = line.IndexOf('=');
                if (equals <= 0) continue;
                string key = line.Substring(0, equals).Trim();
                string value = line.Substring(equals + 1).TrimEnd('\r');
                switch (key)
                {
                    case "step": record.Step = value; said = true; break;
                    case "state": record.State = value; said = true; break;
                    case "why": record.Why = value.Trim().Length > 0 ? value.Trim() : null; break;
                    case "started": record.Started = value; break;
                    case "seconds": double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out record.Seconds); break;
                    case "exit": record.Exit = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int code) ? code : (int?)null; break;
                    case "host": record.Host = value; break;
                    case "by": record.By = value; break;
                    case "line": record.Line = value; break;
                    default:
                        if (key.StartsWith("file.", StringComparison.Ordinal) && key.Length > 5) record.Files[key.Substring(5)] = value;
                        else if (key.StartsWith("value.", StringComparison.Ordinal) && key.Length > 6) record.Values[key.Substring(6)] = value;
                        break;
                }
            }
            return said ? record : null;
        }

        /// <summary>Writes the record: to path + ".new" first, then moved over path, so that a reader never finds half of it.</summary>
        public void Write(string path)
        {
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            var text = new StringBuilder();
            void Put(string key, string value) => text.Append(key).Append('=').Append(OneLine(value)).Append('\n');
            Put("step", Step);
            Put("state", State);
            if (!string.IsNullOrWhiteSpace(Why)) Put("why", Why.Trim());
            Put("started", Started);
            Put("seconds", Seconds.ToString("0.###", CultureInfo.InvariantCulture));
            Put("exit", Exit.HasValue ? Exit.Value.ToString(CultureInfo.InvariantCulture) : string.Empty);
            Put("host", Host);
            Put("by", By);
            Put("line", Line);
            foreach (KeyValuePair<string, string> file in Files) Put("file." + file.Key, file.Value);
            foreach (KeyValuePair<string, string> value in Values) Put("value." + value.Key, value.Value);
            string fresh = path + ".new";
            File.WriteAllText(fresh, text.ToString());
            if (File.Exists(path)) File.Replace(fresh, path, null);
            else File.Move(fresh, path);
        }

        /// <summary>
        /// A line's fingerprint, the same whatever its layout: SHA-256 of its words (<see cref="CommandTemplate.Words"/>)
        /// joined by "\n", its first 10 hex digits. No line: "none".
        /// </summary>
        public static string Fingerprint(string template)
        {
            if (string.IsNullOrWhiteSpace(template)) return NoLine;
            byte[] words = Encoding.UTF8.GetBytes(string.Join("\n", CommandTemplate.Words(template)));
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(words);
                var hex = new StringBuilder(10);
                for (int i = 0; i < 5; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        /// <summary>
        /// The record of a run of a step: its state, when it started (UTC) and for how long, its exit code, this computer, who
        /// ran it, its line's fingerprint, the files it read and wrote (from <paramref name="project"/> when inside it) and the
        /// other values its line used (a file or folder among them kept as the files are).
        /// </summary>
        public static StepRecord Of(PlannedStep step, string state, DateTime startedUtc, double seconds, int? exit, string project, string by = "RootView")
        {
            if (step == null) throw new ArgumentNullException(nameof(step));
            DateTime utc = startedUtc.Kind == DateTimeKind.Local ? startedUtc.ToUniversalTime() : startedUtc;
            var record = new StepRecord
            {
                Step = step.Step.Id,
                State = state,
                Started = utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                Seconds = Math.Max(0, seconds),
                Exit = exit,
                Host = ThisHost,
                By = by,
                Line = step.Fingerprint,
            };
            foreach (KeyValuePair<string, string> file in step.Reads)
                if (!string.IsNullOrEmpty(file.Value)) record.Files[file.Key] = Kept(file.Value, project);
            foreach (KeyValuePair<string, string> file in step.Writes)
                if (!string.IsNullOrEmpty(file.Value)) record.Files[file.Key] = Kept(file.Value, project);
            foreach (KeyValuePair<string, string> value in step.Uses)
                if (!record.Files.ContainsKey(value.Key) && !step.Reads.ContainsKey(value.Key) && !step.Writes.ContainsKey(value.Key))
                    record.Values[value.Key] = step.Paths.Contains(value.Key) ? Kept(value.Value, project) : value.Value ?? string.Empty;
            return record;
        }

        /// <summary>
        /// What changed since this record was written, against the step as it is planned now: its line ("Its line changed
        /// since."), a file read or written elsewhere ("{noise} was var/a.root, now var/b.root."), a value ("events was 3, now
        /// 10."), a file read newer than one written ("pions.edm4hep.root changed after it ran."). Null: nothing. Only said: it
        /// never decides what runs.
        /// </summary>
        public string ChangedSince(PlannedStep now, string project)
        {
            if (now == null) return null;
            var said = new List<string>();
            if (!string.IsNullOrEmpty(Line) && !string.Equals(Line, now.Fingerprint, StringComparison.Ordinal)) said.Add("Its line changed since.");
            foreach (IReadOnlyDictionary<string, string> files in new[] { now.Reads, now.Writes })
                foreach (KeyValuePair<string, string> file in files)
                {
                    if (string.IsNullOrEmpty(file.Value) || !Files.TryGetValue(file.Key, out string was)) continue;
                    string isNow = Kept(file.Value, project);
                    if (!string.Equals(was, isNow, StringComparison.Ordinal)) said.Add($"{{{file.Key}}} was {Said(was)}, now {Said(isNow)}.");
                }
            foreach (KeyValuePair<string, string> value in now.Uses)
            {
                if (now.Reads.ContainsKey(value.Key) || now.Writes.ContainsKey(value.Key) || !Values.TryGetValue(value.Key, out string was)) continue;
                string isNow = now.Paths.Contains(value.Key) ? Kept(value.Value, project) : OneLine(value.Value);
                if (string.Equals(was, isNow, StringComparison.Ordinal)) continue;
                // the script keeps a shell text as it writes it ({x} as "${x}")
                if (FromScript && now.Plan != null && string.Equals(was, OneLine(Pipeline.InScript(value.Value, now.Plan.Variables)), StringComparison.Ordinal)) continue;
                said.Add($"{value.Key} was {Said(was)}, now {Said(isNow)}.");
            }
            string newer = NewerRead(now);
            if (newer != null) said.Add(newer);
            return said.Count == 0 ? null : string.Join(" ", said);
        }

        // A file read since a file written was: what it wrote is older than what it read.
        private static string NewerRead(PlannedStep now)
        {
            DateTime? written = null;
            foreach (string path in now.Writes.Values)
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                DateTime at = File.GetLastWriteTimeUtc(path);
                if (written == null || at < written.Value) written = at;
            }
            if (written == null) return null;
            foreach (string path in now.Reads.Values)
                if (!string.IsNullOrEmpty(path) && File.Exists(path) && File.GetLastWriteTimeUtc(path) > written.Value.AddSeconds(1))
                    return $"{Path.GetFileName(path)} changed after it ran.";
            return null;
        }

        private static string Said(string value) => string.IsNullOrEmpty(value) ? "empty" : value;

        private static string host;

        /// <summary>This computer's name, as a record keeps it (the script keeps what `hostname` says).</summary>
        public static string ThisHost
        {
            get
            {
                if (host != null) return host;
                try
                {
                    host = System.Net.Dns.GetHostName();
                }
                catch (Exception)
                {
                    host = null;
                }
                if (string.IsNullOrEmpty(host)) host = Environment.MachineName;
                return host;
            }
        }

        /// <summary>A path as a record keeps it: from the project's folder when inside it ("var/data/…"; the folder itself "."), else as it is.</summary>
        public static string Kept(string path, string project)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(project)) return path ?? string.Empty;
            string root = project.Replace('\\', '/').TrimEnd('/');
            string full = path.Replace('\\', '/');
            if (root.Length == 0) return path;
            if (string.Equals(full.TrimEnd('/'), root, StringComparison.Ordinal)) return ".";
            return full.StartsWith(root + "/", StringComparison.Ordinal) ? full.Substring(root.Length + 1) : path;
        }

        /// <summary>How long a run took, as it is said: "12 s", "2 min 10 s", "41 min", "1 h 5 min".</summary>
        public static string Duration(double seconds)
        {
            long all = (long)Math.Round(Math.Max(0, seconds));
            if (all < 60) return all.ToString(CultureInfo.InvariantCulture) + " s";
            long minutes = all / 60, rest = all % 60;
            if (all < 600) return minutes.ToString(CultureInfo.InvariantCulture) + " min" + (rest > 0 ? " " + rest.ToString(CultureInfo.InvariantCulture) + " s" : string.Empty);
            if (all < 3600) return minutes.ToString(CultureInfo.InvariantCulture) + " min";
            long hours = all / 3600, more = (all % 3600) / 60;
            return hours.ToString(CultureInfo.InvariantCulture) + " h" + (more > 0 ? " " + more.ToString(CultureInfo.InvariantCulture) + " min" : string.Empty);
        }

        // Who wrote it, as a step's state says it: RootView's (or written with no name), the script's; on this computer.
        internal bool FromRootView => string.IsNullOrEmpty(By) || string.Equals(By, ByRootView, StringComparison.OrdinalIgnoreCase);
        internal bool FromScript => string.Equals(By, ByScript, StringComparison.OrdinalIgnoreCase);
        internal bool OnThisHost => string.IsNullOrEmpty(Host) || string.Equals(Host, ThisHost, StringComparison.OrdinalIgnoreCase);
        // " on node12" for another computer's run; "here", "script" or who else ran it
        internal string OnHost => OnThisHost ? string.Empty : " on " + Host;
        // " by a script reload", " as the editor closed": why the editor stopped it; "" when not said
        internal string WhySaid =>
            string.Equals(Why, WhyReload, StringComparison.OrdinalIgnoreCase) ? " by a script reload"
            : string.Equals(Why, WhyQuit, StringComparison.OrdinalIgnoreCase) ? " as the editor closed"
            : string.Empty;
        internal string Who => FromScript ? ByScript : OnThisHost ? "here" : By;

        // " at 14:02" (today), " at 14:02 on 11 Dec" (another day), in this computer's time; "" when it is not known.
        internal string At => When(" at ");
        // " since 14:02", as At
        internal string Since => When(" since ");

        private string When(string word)
        {
            if (!DateTime.TryParseExact(Started ?? string.Empty, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime utc))
                return string.Empty;
            DateTime local = utc.ToLocalTime();
            string time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
            return local.Date == DateTime.Now.Date ? word + time : word + time + " on " + local.ToString("d MMM", CultureInfo.InvariantCulture);
        }

        // A value on one line of the record.
        private static string OneLine(string value) =>
            (value ?? string.Empty).Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
    }
}
