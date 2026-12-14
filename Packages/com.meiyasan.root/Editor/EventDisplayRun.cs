using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using RootView.Rendering;
using UnityEditor;

namespace RootView.EditorTools
{
    /// <summary>
    /// Runs what an experiment's <see cref="EventDisplay"/> asks for: its event file shown as it is, or its reconstruction —
    /// the experiment's steps one after another, each a process of its own (<see cref="PipelineRunner"/>), or for a display
    /// that declares none its command line — run by the user's own shell as a terminal of theirs runs it (their PATH: an
    /// experiment's software environment, conda's…), or within the Run in they chose, waited for off the main thread; the
    /// file of events made is then read with every stage it holds. An event of the particle gun goes through the same
    /// steps, and what they make comes back into its row. Nothing is installed, started or fetched for it.
    /// </summary>
    [InitializeOnLoad]
    public static class EventDisplayRun
    {
        /// <summary>Whether something runs: a reconstruction, a step or steps of the experiment's.</summary>
        public static bool Running => PipelineRunner.Running;
        /// <summary>Whether the last run failed, or could not start.</summary>
        public static bool LastFailed { get; private set; }
        /// <summary>How many reconstructions were asked for (this session of scripts), those that could not start included.</summary>
        internal static int Runs { get; private set; }
        /// <summary>What is going on, or how the last run ended, in a line.</summary>
        public static string Status { get; private set; } = string.Empty;
        /// <summary>More about <see cref="Status"/>, for its tooltip.</summary>
        public static string StatusMore { get; private set; } = string.Empty;
        /// <summary>The end of what the last command wrote.</summary>
        public static string LastLog { get; private set; } = string.Empty;
        /// <summary>How long what runs has run, seconds; 0 when nothing runs.</summary>
        public static double RunningFor => PipelineRunner.RunningFor;

        /// <summary>The exit code of a shell that did not find a program.</summary>
        public const int NotFound = PipelineRunner.NotFound;

        /// <summary>The experiment's step running now; null when none runs, or a display's whole command runs.</summary>
        public static PlannedStep RunningStep => PipelineRunner.Step;

        /// <summary>What runs now, in a few words: "Reconstruct (2 of 2) · reco · 0:41"; empty when nothing runs.</summary>
        public static string RunningSaid => PipelineRunner.NowSaid;

        private static int progress = -1;
        private static string progressSaid;
        // A read of the display's started and not yet ended: its outcome becomes the status when it ends,
        // after what is said before it (the reconstruction that made the file).
        private static bool reading;
        private static string saidBeforeRead = string.Empty;

        static EventDisplayRun()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            // the plans take Run in and Set up as the user keeps them on this computer (an empty Set up, the tools' set-up),
            // and ask the runner what runs
            Pipeline.RunnerOf = PipelineRunner.StepsRunner;
            Pipeline.RunningNow = PipelineRunner.IsRunning;
            EditorApplication.update += Poll;
            // A reload forgets the run: the program is not left going on with nobody waiting for it, and its record says so, and why.
            AssemblyReloadEvents.beforeAssemblyReload += StopForReload;
            EditorApplication.quitting += StopForQuit;
        }

        /// <summary>
        /// The display's event file read as it is, in place of the events kept (for a display with steps, the file its steps
        /// read: <see cref="EventDisplay.FileToShow"/>). False (and <see cref="Status"/> says why) if it cannot.
        /// </summary>
        public static bool Show(EventDisplay display) => Read(display, display.FileToShow);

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
        /// Starts the display's reconstruction: each of its steps that runs here, in order, the next once the one before
        /// ended well (for a display that declares none, its command line, run by the user's login shell in the project's
        /// folder). What the last writes ({output}) is read when they end well. False (and <see cref="Status"/> says why) if it
        /// cannot start: a file missing, a placeholder without a value, a step that cannot run, no shell.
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
            if (display.Steps == null)
            {
                string output = display.ReconstructionOutput;
                EventDisplayCommand asked = display.Reconstruction(output);
                if (asked == null) return Fail(display.NoReconstruction);
                if (asked.Line == null) return Fail(asked.Problem);
                var command = new PipelineRunner.Chain(asked) { Says = string.IsNullOrEmpty(asked.Says) ? "Reconstructing…" : asked.Says };
                return Run(display, command, ReadWhatWasMade);
            }
            display.ForgetPlan();
            Pipeline plan = display.PlanFor();
            if (plan.Cannot != null) return Fail(plan.Cannot);
            var steps = new PipelineRunner.Chain(plan, plan.Running) { Says = $"Reconstructing {Events(display.Events)} of {plan.Name} ({StepsSaid(plan.Running)})…" };
            return Run(display, steps, ReadWhatWasMade);
        }

        // What a run's steps made, read: {output} when one of them writes it, with the display of the scene shown then.
        private static void ReadWhatWasMade(PipelineRunner.Chain chain)
        {
            string took = (chain.OfACommand ? $"{chain.Seconds:F0} s" : chain.Took) + Through(chain);
            string file = chain.FileOf("output");
            if (file == null)
            {
                LastFailed = false;
                Status = $"{chain.Titles} done in {took}.";
                StatusMore = chain.Line;
                return;
            }
            EventDisplay display = EventDisplay.OfActiveScene();
            if (display == null)
            {
                LastFailed = false;
                Status = $"Reconstructed in {took}. Read result reads {Path.GetFileName(file)} in the experiment's scene.";
                StatusMore = chain.Line;
                return;
            }
            if (Read(display, file))
            {
                saidBeforeRead = $"Reconstructed in {took}. ";
                Status = saidBeforeRead + Status;
                StatusMore = chain.Line;
            }
        }

        // What a run's status says of Run in, when its steps ran through it: ", through Run in (docker)"; empty: the login shell alone.
        private static string Through(PipelineRunner.Chain chain)
        {
            if (chain == null || chain.OfACommand || string.IsNullOrWhiteSpace(chain.RunIn)) return string.Empty;
            string program = Pipeline.ProgramOf(chain.RunIn);
            return string.IsNullOrEmpty(program) ? ", through Run in" : $", through Run in ({program})";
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

        /// <summary>How the last run ended, as it is said now.</summary>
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
        public const string ReconstructedHere = PipelineRunner.ReconstructedHere;

        /// <summary>Whether an event's reconstruction was made here, from the simulation it holds.</summary>
        public static bool IsReconstructedHere(Physics.Event e) =>
            e != null && (e.Header.Source ?? string.Empty).EndsWith(ReconstructedHere, StringComparison.Ordinal);

        /// <summary>
        /// Why an event cannot be reconstructed here with a display's steps or command, in a line; null if it can. With a step
        /// that simulates, an event of the gun goes through it from its generation alone: no simulation made here is asked for.
        /// </summary>
        public static string CannotReconstruct(Physics.Event e, EventDisplay display)
        {
            if (e == null || e.IsEmpty) return "No event.";
            if (!FireRun.OfTheGun(e)) return "An event of a file is shown as the file has it: a reconstruction is run here only on what the particle gun fired and Geant4 simulated.";
            PipelineStep simulator = display != null ? display.Simulator : null;
            if (simulator == null)
            {
                if (!PodioTools.HasStage(e, Physics.Stage.Simulation)) return "Simulate it first (the S): a reconstruction starts from the simulated hits.";
                if (display == null) return "This scene has no experiment's event display, so there is no reconstruction to run (" + Where.ViewerExperiment + ").";
                if (string.IsNullOrWhiteSpace(display.Command)) return display.NoReconstruction;
                string unavailable = PodioWriter.Unavailable();
                if (unavailable != null || display.Steps == null) return unavailable;
                return PlanOf(display, e, false).Cannot;
            }
            if (e.Count(Physics.ItemKind.Particle, Physics.Stage.Generator) == 0) return "Nothing to simulate: the event holds no generated particles.";
            return PodioWriter.Unavailable() ?? PlanOf(display, e, true).Cannot;
        }

        /// <summary>
        /// Reconstructs one event of the particle gun here, in its own row. With a step that simulates (<see cref="EventDisplay.Simulator"/>):
        /// its generation alone written as an EDM4hep file (<see cref="PodioWriter"/>), then the experiment's steps of a fired
        /// event (<see cref="FiredRun"/>: the simulation first, from that generation), and what the last writes read back whole
        /// into the event's row, with the row's statuses and header (<see cref="WithExperimentsChain"/>). Without one: the
        /// event's generation and simulation written, the steps or the command run on them ("{input}" that file, "{events}" 1),
        /// and what is read back taken as the event's reconstruction (its generation and simulation kept as they are). False
        /// (and <see cref="Status"/> says why) if it cannot start.
        /// </summary>
        public static bool Reconstruct(EventDisplay display, Physics.Event one)
        {
            if (Running || PodioWriter.Writing) return false;
            Runs++;
            FailingSoFar("The reconstruction could not start."); // until said better (or it starts)
            OfAnEvent = true;
            string cannot = CannotReconstruct(one, display);
            if (cannot != null) return Fail(cannot);
            PipelineStep simulator = display.Simulator;
            if (simulator != null) return ThroughTheSteps(display, one, simulator);

            string input = EventInput, output = EventOutput;
            // the generation and simulation alone: a reconstruction made before is not written
            Physics.Event simulated = Physics.EventMerge.Stages(one, stage => stage != Physics.Stage.Reconstruction);
            if (PodioWriter.WriteNow(new[] { simulated }, input, out string problem) == null || problem != null) return Fail(problem);
            PipelineRunner.Chain chain;
            if (display.Steps == null)
            {
                EventDisplayCommand asked = display.Reconstruction(output, input, 1);
                if (asked == null) return Fail(display.NoReconstruction);
                if (asked.Line == null) return Fail(asked.Problem);
                chain = new PipelineRunner.Chain(asked);
            }
            else
            {
                Pipeline plan = PlanOf(display, one, false, true);
                if (plan.Cannot != null) return Fail(plan.Cannot);
                // its output comes back only through this run: run elsewhere, nothing reads it into the row
                chain = new PipelineRunner.Chain(plan, plan.Running) { Then = null };
            }
            chain.Says = $"Reconstructing the gun's event #{one.Header.Entry}…";
            replacing = one;
            if (Run(display, chain, ended => TakeReconstruction(one, ended))) return true;
            replacing = null;
            return false;
        }

        // The steps of a fired event: its generation written, then the plan of its run, simulation first.
        private static bool ThroughTheSteps(EventDisplay display, Physics.Event one, PipelineStep simulator)
        {
            if (WriteGeneration(one, out string problem) == null) return Fail(problem);
            Pipeline plan = PlanOf(display, one, true, true);
            if (plan.Cannot != null) return Fail(plan.Cannot);
            var chain = new PipelineRunner.Chain(plan, plan.Running)
            {
                Says = $"Reconstructing {Named(one)} through the pipeline…",
                // run elsewhere, its lines' output comes back through Read back, not Read result (the event file's)
                Then = $"then press Read back into {Named(one)} ({PipelineRunner.PipelineWhere}, For: Fired event, with it shown)",
            };
            replacing = one;
            if (Run(display, chain, ended => TakeChain(one, plan, simulator, ended))) return true;
            replacing = null;
            return false;
        }

        /// <summary>Where one event of the gun is written to be reconstructed, and where its reconstruction is written: kept, for the line to be run again in a terminal.</summary>
        public static string EventInput => Path.Combine(FiredFolder, "gun-event.edm4hep.root");
        /// <summary>Where the reconstruction of one event of the gun is written, by a display without a step that simulates.</summary>
        public static string EventOutput => Path.Combine(FiredFolder, "gun-event.reconstructed.root");

        private static string firedFolder;

        /// <summary>
        /// Where the files and records of the events reconstructed one by one are kept: var/cache/reconstruction. A test
        /// stands a folder of its own in, and puts back null (that folder again).
        /// </summary>
        public static string FiredFolder
        {
            get => firedFolder ?? Path.Combine(Toolchain.VarDirectory, "cache", "reconstruction");
            set => firedFolder = string.IsNullOrWhiteSpace(value) ? null : value;
        }

        /// <summary>The name of a fired event's run, which its files and records are named after: "fired-13".</summary>
        public static string FiredName(Physics.Event one) => "fired-" + Math.Max(0, one?.Header.Entry ?? 0);

        /// <summary>Where a fired event's generation is written, for the step that simulates: var/cache/reconstruction/fired-13.generation.edm4hep.root.</summary>
        public static string GenerationOf(string name) => Path.Combine(FiredFolder, name + ".generation.edm4hep.root");

        /// <summary>
        /// Writes a fired event's generation alone, as an EDM4hep file, where the step that simulates reads it
        /// (<see cref="GenerationOf"/>): beams as beams, merged background left out, as <see cref="PodioWriter"/> writes. Its
        /// path; null, and why, when it could not be written.
        /// </summary>
        internal static string WriteGeneration(Physics.Event one, out string problem)
        {
            problem = null;
            if (one == null || one.IsEmpty)
            {
                problem = "No event.";
                return null;
            }
            string generation = GenerationOf(FiredName(one));
            Physics.Event generated = Physics.EventMerge.StageOnly(one, Physics.Stage.Generator);
            if (PodioWriter.WriteNow(new[] { generated }, generation, out problem) != null && problem == null) return generation;
            problem = problem ?? $"The generation of {Named(one)} could not be written to {generation}.";
            return null;
        }

        /// <summary>
        /// The run of a fired event: named after it ("fired-13") in var/cache/reconstruction, one event, here only (a step run
        /// elsewhere is left out), its generation given to the step that simulates as the file it reads. The plan of it
        /// (<see cref="EventDisplay.PlanFor"/>) runs that step, then those after it.
        /// </summary>
        public static PipelineRun FiredRun(EventDisplay display, Physics.Event one) => FiredRun(display, FiredName(one));

        /// <summary>The run of a fired event by its name ("fired-13"), as <see cref="FiredRun(EventDisplay, Physics.Event)"/> makes it.</summary>
        public static PipelineRun FiredRun(EventDisplay display, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = ExampleName;
            var run = new PipelineRun { Folder = FiredFolder, Name = name, Events = 1, HereOnly = true };
            PipelineStep simulator = display != null ? display.Simulator : null;
            if (simulator != null && simulator.Reads.Count > 0) run.Given[simulator.Reads[0]] = GenerationOf(name);
            return run;
        }

        // The run of an event of the gun simulated here, by a display without a step that simulates: its file, its output.
        private static PipelineRun GunRun()
        {
            var run = new PipelineRun { Folder = FiredFolder, Name = "gun-event", Events = 1, HereOnly = true };
            run.Given["input"] = EventInput;
            run.Given["output"] = EventOutput;
            return run;
        }

        private static Pipeline kept;
        private static EventDisplay keptOf;
        private static string keptKey;
        private static long keptAt;

        // The plan of an event's run (fired: through the step that simulates; else the gun's event as simulated here), kept a
        // second for what is drawn (the Player asks at each repaint); worked out anew when it is to run.
        private static Pipeline PlanOf(EventDisplay display, Physics.Event one, bool fired, bool fresh = false) =>
            PlanNamed(display, fired ? FiredName(one) : null, fresh);

        // The plan of a fired event's run by its name; null: of the gun's event as simulated here.
        private static Pipeline PlanNamed(EventDisplay display, string fired, bool fresh)
        {
            string key = (fired ?? "gun-event") + "\n" + EditorJsonUtility.ToJson(display);
            long now = Stopwatch.GetTimestamp();
            if (!fresh && kept != null && keptOf == display && key == keptKey && now - keptAt < Stopwatch.Frequency) return kept;
            Pipeline plan = display.PlanFor(fired != null ? FiredRun(display, fired) : GunRun());
            kept = plan;
            keptOf = display;
            keptKey = key;
            keptAt = now;
            return plan;
        }

        /// <summary>The name of the example the Pipeline block shows For a fired event while the event shown was not fired: "fired-1".</summary>
        internal const string ExampleName = "fired-1";

        /// <summary>
        /// The plan of a fired event's run (<see cref="FiredRun(EventDisplay, Physics.Event)"/>; null: of an example named
        /// <see cref="ExampleName"/>), kept a second for what is drawn: what the Pipeline block shows For a fired event.
        /// </summary>
        internal static Pipeline FiredPlan(EventDisplay display, Physics.Event one) => PlanNamed(display, one != null ? FiredName(one) : ExampleName, false);

        // An event as the Player names it: "Collision 13", "the gun's event #13".
        internal static string Named(Physics.Event one)
        {
            string source = one.Header.Source ?? string.Empty;
            return source.StartsWith(Collisions.SourcePrefix, StringComparison.Ordinal) ? $"Collision {one.Header.Entry}" : $"the gun's event #{one.Header.Entry}";
        }

        // The event of the gun whose reconstruction is running: its row takes the result.
        private static Physics.Event replacing;

        /// <summary>The name of the environment variable a command line is handed to the shell in (<see cref="ShellStart"/>).</summary>
        public const string LineVariable = PipelineRunner.LineVariable;

        /// <summary>
        /// How a shell is started on a command line, its output read: the line handed over in the environment
        /// (<see cref="LineVariable"/>) and run by the shell's own eval, exactly as written (<see cref="PipelineRunner.ShellStart"/>).
        /// </summary>
        public static ProcessStartInfo ShellStart(string shell, string line, bool login) => PipelineRunner.ShellStart(shell, line, login);

        // A run started here: told how it goes in the status and in the editor's Progress, and what is done once it ends well.
        private static bool Run(EventDisplay display, PipelineRunner.Chain chain, Action<PipelineRunner.Chain> then)
        {
            chain.Note = display.CommandNote;
            if (!chain.OfACommand) chain.SaidOfFailure = display.SaidOfFailure;
            // the experiment's own reading of its programs' lines (what is a warning, an error), for the live log too
            chain.KindOfLine = display.KindOfLogLine;
            chain.Ended = ended => Ended(display, ended, then);
            if (!PipelineRunner.Start(chain, out string problem)) return Fail(problem ?? "It could not start.", chain.OfACommand ? null : chain.Line);
            LastFailed = false;
            Status = string.IsNullOrEmpty(chain.Says) ? "Reconstructing…" : chain.Says;
            StatusMore = chain.Lines;
            progressSaid = Status;
            progress = Progress.Start(display.Title, Status, Progress.Options.Indefinite);
            Progress.RegisterCancelCallback(progress, () =>
            {
                Stop();
                return true;
            });
            return true;
        }

        // A run over: said, its Progress finished, the plans of the display forgotten (records changed), and on to what follows.
        private static void Ended(EventDisplay display, PipelineRunner.Chain chain, Action<PipelineRunner.Chain> then)
        {
            LastLog = chain.Log;
            if (progress >= 0)
            {
                Progress.Finish(progress, chain.Stopped ? Progress.Status.Canceled : chain.Failed ? Progress.Status.Failed : Progress.Status.Succeeded);
                progress = -1;
            }
            if (display != null) display.ForgetPlan();
            kept = null;
            if (chain.Failed)
            {
                replacing = null;
                // a display's whole command says what it said before steps: the note of its programs with a program not found
                string more = !chain.OfACommand ? chain.Line
                    : chain.ExitAt(chain.At) == NotFound ? chain.Note
                    : chain.Stopped ? null
                    : chain.Line;
                Fail(chain.Said, more);
            }
            else
            {
                try
                {
                    then?.Invoke(chain);
                }
                finally
                {
                    replacing = null;
                }
            }
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        /// <summary>Stops what runs: the step running (what its shell started, then the shell); the steps after it are not run.</summary>
        public static void Stop() => PipelineRunner.Stop();

        // Before the scripts reload or the editor quits: what runs is stopped at once, its record said stopped, and why.
        private static void StopForReload() => StopForGood(PipelineRunner.StoppedByReload);

        private static void StopForQuit() => StopForGood(PipelineRunner.StoppedByQuit);

        private static void StopForGood(string why)
        {
            PipelineRunner.StopNow(why);
            if (progress < 0) return;
            Progress.Finish(progress, Progress.Status.Canceled);
            progress = -1;
        }

        /// <summary>The shell lines run in: the user's own (SHELL) when it reads POSIX lines, else bash, else sh; null when there is none.</summary>
        public static string Shell() => PipelineRunner.Shell();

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
            Status = why ?? string.Empty;
            StatusMore = more ?? string.Empty;
            reading = false;
            return false;
        }

        private static void Poll()
        {
            if (reading && !PodioTools.Reading) ReadEnded();
            PipelineRunner.Poll();
            if (progress < 0 || !PipelineRunner.Running) return;
            string now = PipelineRunner.NowSaid;
            if (now == progressSaid) return;
            progressSaid = now;
            Progress.SetDescription(progress, now);
        }

        // The reconstruction of one event of the gun, read back: its reconstructed items put beside the
        // event's own generation and simulation, in the event's row.
        private static void TakeReconstruction(Physics.Event original, PipelineRunner.Chain ended)
        {
            string output = ended.FileOf("output") ?? EventOutput;
            string took = ended.OfACommand ? $"{ended.Seconds:F0} s" : ended.Took;
            List<Physics.Event> read = PodioTools.ReadEntries(output, 0, 1, out string problem);
            if (read == null || read.Count == 0)
            {
                Fail(problem ?? $"{Path.GetFileName(output)} holds no event.", ended.Line);
                return;
            }
            Physics.Event made = WithReconstruction(original, read[0]);
            if (Reconstructed(made) == 0)
            {
                Fail(ended.OfACommand ? $"The command ended after {took}; what it wrote holds nothing reconstructed." : $"The steps ended after {took}; what they wrote holds nothing reconstructed.", ended.Line);
                return;
            }
            Place(original, made);
            LastFailed = false;
            Status = $"Reconstructed in {took}{Through(ended)}" + (ended.OfACommand ? ":" : ";") + $" the gun's event #{original.Header.Entry}, {made.Count(Physics.ItemKind.Hit, Physics.Stage.Reconstruction):N0} reconstructed hits, " +
                     $"{made.Count(Physics.ItemKind.Track, Physics.Stage.Reconstruction):N0} tracks, in its row.";
            StatusMore = ended.Line;
        }

        // What a fired event's steps made, read back into its row whole (TakeReconstruction's twin for a run that simulates).
        private static void TakeChain(Physics.Event original, Pipeline plan, PipelineStep simulator, PipelineRunner.Chain ended)
        {
            string output = ended.FileOf("output") ?? plan.Value("output");
            string program = LastProgram(plan, ended);
            if (!TakeBack(original, output, simulator, program, out Physics.Event made, out string said))
            {
                Fail(said, ended.Line);
                return;
            }
            FireRun.Reconstruction.State = FireRun.State.Done;
            FireRun.Reconstruction.Seconds = ended.Seconds;
            FireRun.Reconstruction.Summary = Capital(said);
            FireRun.Reconstruction.Log = ended.Log ?? string.Empty;
            LastFailed = false;
            Status = $"Reconstructed in {ended.Took}{Through(ended)}; {said}";
            StatusMore = ended.Line;
            KeepCandidatesLater(made, plan, GenerationOf(FiredName(original)));
        }

        // A fired event's result read and put in its row: false, and why, when it cannot be.
        private static bool TakeBack(Physics.Event original, string output, PipelineStep simulator, string program, out Physics.Event made, out string said)
        {
            made = null;
            List<Physics.Event> read = PodioTools.ReadEntries(output, 0, 1, out string problem);
            if (read == null || read.Count == 0)
            {
                said = problem ?? $"{Path.GetFileName(output)} holds no event.";
                return false;
            }
            if (!HoldsFired(original, read[0]))
            {
                said = $"What {program} wrote holds no event with the particles fired in {Named(original)}.";
                return false;
            }
            string simulatedBy = simulator.Program ?? simulator.Title;
            made = WithExperimentsChain(original, read[0], simulatedBy);
            if (Reconstructed(made) == 0)
            {
                said = $"What {program} wrote holds nothing reconstructed.";
                return false;
            }
            made = Place(original, made);
            bool generation = read[0].Count(Physics.ItemKind.Particle, Physics.Stage.Generator) > 0;
            bool hadSimulation = original.Count(Physics.ItemKind.Hit, Physics.Stage.Simulation) + original.Count(Physics.ItemKind.TrackPoint, Physics.Stage.Simulation) > 0;
            said = $"{Named(original)}, simulated by {simulatedBy}" + (hadSimulation ? " in place of the simulation made here" : string.Empty)
                   + (generation ? string.Empty : ", its own generation kept (what came back holds none)")
                   + $", {made.Count(Physics.ItemKind.Hit, Physics.Stage.Reconstruction):N0} reconstructed hits, {made.Count(Physics.ItemKind.Track, Physics.Stage.Reconstruction):N0} tracks, in its row.";
            return true;
        }

        // The program of the last step of a run (null: of the plan), as said: what wrote the file read back.
        private static string LastProgram(Pipeline plan, PipelineRunner.Chain ended)
        {
            for (int i = (ended?.Count ?? 0) - 1; i >= 0; i--)
            {
                string program = ended.ProgramAt(i);
                if (!string.IsNullOrEmpty(program)) return program;
            }
            IReadOnlyList<PlannedStep> running = plan.Running;
            return running.Count > 0 ? running[running.Count - 1].Step.Program ?? running[running.Count - 1].Step.Title : "the last step";
        }

        // How many reconstructed items an event holds.
        private static int Reconstructed(Physics.Event made) =>
            made.Count(Physics.ItemKind.Hit, Physics.Stage.Reconstruction) + made.Count(Physics.ItemKind.Track, Physics.Stage.Reconstruction) +
            made.Count(Physics.ItemKind.Cluster, Physics.Stage.Reconstruction) + made.Count(Physics.ItemKind.Particle, Physics.Stage.Reconstruction);

        // An event made here put in the row of the one it was made of (or added, when that one went meanwhile), and shown:
        // the event the row holds now (its paths traced through the field).
        private static Physics.Event Place(Physics.Event original, Physics.Event made)
        {
            Physics.Paths.BeamLeadCm = EventTools.Gun.Beams.LeadCm;
            made = Physics.Paths.Fill(made, FieldTools.Current, out _, out _);
            if (!Physics.EventPlayer.Replace(original, made)) Physics.EventPlayer.Add(made); // forgotten meanwhile: added
            for (int i = 0; i < Physics.EventPlayer.Events.Count; i++)
                if (ReferenceEquals(Physics.EventPlayer.Events[i], made))
                {
                    Physics.EventPlayer.Show(i, Physics.EventPlayer.KeepTime); // brought by the run, not gone to by hand
                    break;
                }
            if (!Physics.EventFilter.Current.Reconstruction)
            {
                Physics.EventFilter.Current.Reconstruction = true;
                Physics.EventFilter.NotifyChanged();
            }
            SceneView.RepaintAll();
            return made;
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

        // ---- a fired event through the experiment's own chain ----------------------------------------

        /// <summary>
        /// What a fired event's steps made, as its row (<see cref="PipelineRunner.WithExperimentsChain"/>): every stage of
        /// <paramref name="read"/>, so that the links between them hold; the header of <paramref name="fired"/> with its
        /// generator statuses put back on the particles paired with its own; its source naming the simulator ("Collision from
        /// gun.edm4hep.root + sim + reconstruction").
        /// </summary>
        public static Physics.Event WithExperimentsChain(Physics.Event fired, Physics.Event read, string simulator) =>
            PipelineRunner.WithExperimentsChain(fired, read, simulator);

        /// <summary>
        /// Whether what a fired event's steps made holds that event: every particle of its final state has its pair among
        /// those <paramref name="read"/> holds of its generation (<see cref="PipelineRunner.HoldsFired"/>).
        /// </summary>
        public static bool HoldsFired(Physics.Event fired, Physics.Event read) => PipelineRunner.HoldsFired(fired, read);

        /// <summary>
        /// Takes back into a fired event's row what its steps made when they were run elsewhere (the lines copied into a
        /// terminal where the programs are): its run's {output}, as <see cref="Reconstruct(EventDisplay, Physics.Event)"/>
        /// would have. False (and <see cref="Status"/> says why) when it cannot (<see cref="CannotReadBack"/>).
        /// </summary>
        public static bool ReadBack(EventDisplay display, Physics.Event one)
        {
            if (Running) return false;
            Runs++;
            FailingSoFar("Nothing was read back."); // until said better
            OfAnEvent = true;
            string cannot = CannotReadBack(display, one); // the files as they are now
            if (cannot != null) return Fail(cannot);
            Pipeline plan = PlanOf(display, one, true, true);
            string output = plan.Value("output");
            PipelineStep simulator = display.Simulator;
            if (!TakeBack(one, output, simulator, LastProgram(plan, null), out Physics.Event made, out string said)) return Fail(said, output);
            LastFailed = false;
            Status = $"Read back {Path.GetFileName(output)}: {said}";
            StatusMore = output;
            KeepCandidatesLater(made, plan, GenerationOf(FiredName(one)));
            return true;
        }

        /// <summary>
        /// Why what a fired event's steps made cannot be read back into its row, in a line; null when it can: the event still
        /// listed, its run's {output} there and newer than the generation written for it. The files as they are now; asked
        /// by what is drawn at every repaint (<paramref name="drawn"/>: the row that offers it), as they were looked at less
        /// than a second ago.
        /// </summary>
        public static string CannotReadBack(EventDisplay display, Physics.Event one, bool drawn = false)
        {
            bool fresh = !drawn;
            if (one == null || one.IsEmpty) return "No event.";
            if (display == null) return "This scene has no experiment's event display (" + Where.ViewerExperiment + ").";
            if (display.Simulator == null) return "This experiment has no step that simulates: an event is reconstructed here from the simulation made here.";
            bool listed = false;
            foreach (Physics.Event listedOne in Physics.EventPlayer.Events)
                if (ReferenceEquals(listedOne, one)) listed = true;
            if (!listed) return $"{Capital(Named(one))} is no longer listed.";
            string output = PlanOf(display, one, true).Value("output");
            string generation = GenerationOf(FiredName(one));
            if (string.IsNullOrEmpty(output) || !LookedAt(output, fresh, out DateTime outputWritten)) return $"Nothing to read back: {Path.GetFileName(output)} is not there yet. Run the lines (Copy all) where the programs are, then read it back.";
            if (!LookedAt(generation, fresh, out DateTime generationWritten)) return $"The generation of {Named(one)} was not written here ({Path.GetFileName(generation)}): Reconstruct writes it.";
            if (outputWritten <= generationWritten) return $"{Path.GetFileName(output)} is older than the generation written for {Named(one)}: run the lines again first.";
            return null;
        }

        // Files as they were looked at less than a second ago (whether there, when written), up to a few dozen: what is drawn
        // at every repaint asks of them, and a file looked for on disk each time cost the row its time.
        private static readonly Dictionary<string, (bool There, DateTime Written, double At)> looked = new Dictionary<string, (bool, DateTime, double)>();

        private static bool LookedAt(string path, bool fresh, out DateTime written)
        {
            double now = EditorApplication.timeSinceStartup;
            if (!fresh && looked.TryGetValue(path, out var seen) && now >= seen.At && now - seen.At < 1.0)
            {
                written = seen.Written;
                return seen.There;
            }
            bool there = File.Exists(path);
            written = there ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (looked.Count >= 64) looked.Clear();
            looked[path] = (there, written, now);
            return there;
        }

        /// <summary>
        /// Where a fired event is reconstructed (<see cref="Reconstruct(EventDisplay, Physics.Event)"/>), as the Viewer shows
        /// it: the Reconstruct of its Events, under the fired events' list, for the one picked or shown.
        /// </summary>
        internal const string EventReconstructWhere = "Reconstruct in " + Where.ViewerEvents + " (under FIRED, one event picked or shown)";

        /// <summary>
        /// What the Reconstruct of a fired event (<see cref="EventReconstructWhere"/>) does with it, in a sentence: through the
        /// experiment's pipeline ("Simulate (sim) from its generation, Merge, Reconstruct; the result takes its place in its
        /// row."), or, without a step that simulates, what the writer says of the file it writes (<see cref="PodioWriter.NamesNote"/>).
        /// <paramref name="one"/>: the event picked, whose plan is the one kept a second for what is drawn (the Player asks
        /// whether it can be reconstructed at each repaint).
        /// </summary>
        public static string ReconstructSays(EventDisplay display, Physics.Event one = null)
        {
            PipelineStep simulator = display != null ? display.Simulator : null;
            if (simulator == null) return PodioWriter.NamesNote;
            var said = new List<string>();
            // the steps a fired event's plan runs: the one that simulates first
            foreach (PlannedStep step in PlanOf(display, one, true).Running)
                said.Add(step.Step.Id == simulator.Id ? SimulatesSaid(step.Step) : step.Step.Title);
            if (said.Count == 0)
                // not planned: the steps declared that run here and are not switched off, from the one that simulates
                foreach (PipelineStep step in display.Steps)
                {
                    if (step == null || step.Place == StepPlace.Elsewhere || display.IsOff(step.Id)) continue;
                    if (step.Id == simulator.Id) said.Add(SimulatesSaid(step));
                    else if (said.Count > 0) said.Add(step.Title);
                }
            return "Through the experiment's pipeline: " + string.Join(", ", said) + "; the result takes its place in its row.";
        }

        // "Simulate (sim) from its generation"
        private static string SimulatesSaid(PipelineStep step) => $"{step.Title} ({step.Program ?? "its program"}) from its generation";

        // ---- what a classifier found of a fired event's frame -------------------------------------------

        /// <summary>The most entries read of a classifier's file for a fired event's frame, when the layout says no number of candidates per frame.</summary>
        internal const int MostCandidates = 256;

        // Once the row is shown (the read below goes through the bridge, a second or two): what the classifier's step of the
        // run found of the event's frame, kept on the row, and said after what the run said.
        private static void KeepCandidatesLater(Physics.Event row, Pipeline plan, string generation)
        {
            // what an earlier run found, come along with the numbers of the event this run was made of (a reconstruction
            // read back with none of its own keeps them): never this run's, which is read below or not at all
            if (row != null && Physics.CandidateSummary.Holds(row))
            {
                row.PutValues(Physics.CandidateSummary.Collection, null);
                EventsWindow.ForgetNames();
            }
            if (row == null || plan == null || Physics.Verdict.Layout == null) return;
            // a quarter of a second on: the row is drawn with what the run made before the read holds the editor
            double at = EditorApplication.timeSinceStartup + 0.25, until = at + 30;
            string ran = Status; // what the run said: what the classifier found is said after it, unless another was said since
            EditorApplication.CallbackFunction once = null;
            once = () =>
            {
                double now = EditorApplication.timeSinceStartup;
                if (now < at) return;
                // a file being read or written meanwhile: a little later, for half a minute at most
                if ((PodioTools.Reading || PodioWriter.Writing) && now < until)
                {
                    at = now + 0.5;
                    return;
                }
                EditorApplication.update -= once;
                if (Running || PodioTools.Reading || PodioWriter.Writing) return; // another run took over meanwhile: its files are not this row's
                Physics.CandidateSummary summary = KeepCandidates(row, plan, generation, out string problem);
                if (Status == ran && !LastFailed)
                {
                    if (summary != null)
                    {
                        Physics.VerdictLayout layout = Physics.Verdict.Layout;
                        int agrees = Physics.EventNames.Agreement(summary.Own?.Class, Physics.EventNames.TrueClassesOf(row, Physics.Truth.Code, layout));
                        Status = ran + " " + summary.Line(agrees) + ".";
                    }
                    else if (problem != null) StatusMore = (!string.IsNullOrEmpty(StatusMore) ? StatusMore + "\n\n" : string.Empty) + problem;
                }
                RootViewWindow.RepaintAll(); // the row's verdict, whatever the status says
            };
            EditorApplication.update += once;
        }

        /// <summary>
        /// What each step of a fired event's run that makes a reading of its own (<see cref="MakesItsOwnReading"/>: a classifier's
        /// segmentation beside the reconstruction a run reads) wrote of the event's frame, kept on the event's row: a summary of the
        /// frame's candidates (<see cref="Physics.CandidateSummary"/>), the row's own among them, under a collection of its own
        /// (<see cref="Physics.CandidateSummary.Collection"/>), so that it is saved with the row. Only a file written after the
        /// event's generation (<paramref name="generation"/>), by this run: never a file an earlier run left. The frame's
        /// candidates are read at most (a fired event's run makes one frame), through the bridge, at once. The summary kept;
        /// null, and why in <paramref name="problem"/> when a file could not be read, when none was.
        /// </summary>
        internal static Physics.CandidateSummary KeepCandidates(Physics.Event row, Pipeline plan, string generation, out string problem)
        {
            problem = null;
            Physics.VerdictLayout layout = Physics.Verdict.Layout;
            if (row == null || plan == null || layout == null || string.IsNullOrEmpty(layout.ClassCollection) || !Listed(row)) return null;
            foreach (PlannedStep step in plan.Running)
            {
                if (!MakesItsOwnReading(step)) continue;
                string file = step.Writes.TryGetValue(step.Step.Writes.First, out string path) && !string.IsNullOrEmpty(path) ? path : plan.Value(step.Step.Writes.First);
                file = ExperimentScene.Absolute(file);
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) continue;
                if (!string.IsNullOrEmpty(generation) && File.Exists(generation) && File.GetLastWriteTimeUtc(file) <= File.GetLastWriteTimeUtc(generation)) continue;
                int most = layout.CandidatesPerFrame > 0 ? layout.CandidatesPerFrame : MostCandidates;
                List<Physics.Event> read = PodioTools.ReadEntries(file, 0, most, out string unread);
                Physics.CandidateSummary summary = Physics.CandidateSummary.Of(read, layout);
                if (summary == null)
                {
                    problem = read == null ? unread : $"{Path.GetFileName(file)} holds no candidate {step.Step.Title} classified.";
                    continue;
                }
                row.PutValues(Physics.CandidateSummary.Collection, summary.Columns());
                EventsWindow.ForgetNames();
                return summary;
            }
            return null;
        }

        // Whether an event is still one of those kept.
        private static bool Listed(Physics.Event one)
        {
            foreach (Physics.Event listed in Physics.EventPlayer.Events)
                if (ReferenceEquals(listed, one)) return true;
            return false;
        }

        // The step of a fired event's run that makes a reading of its own, whose file holds the event's frame; null when none does.
        private static PlannedStep CandidatesStep(EventDisplay display, Physics.Event row)
        {
            if (display == null || display.Steps == null || row == null) return null;
            foreach (PlannedStep step in FiredPlan(display, row).Steps)
                if (MakesItsOwnReading(step)) return step;
            return null;
        }

        /// <summary>Why the frame a fired event's classifier wrote cannot be read (<see cref="ReadCandidates"/>), in a line; null when it can.</summary>
        public static string CannotReadCandidates(EventDisplay display, Physics.Event row)
        {
            PlannedStep step = CandidatesStep(display, row);
            return step == null ? "No step of this experiment's makes a reading of its own of a fired event." : CannotReadStepFile(display, step);
        }

        /// <summary>
        /// Reads the file a fired event's classifier wrote of its frame (that step's Read, <see cref="ReadStepFile"/>): the frame's
        /// candidates, in the list of events read, where the classifier's own colours show which collision it put each hit in.
        /// False (and <see cref="Status"/> says why) if it cannot.
        /// </summary>
        public static bool ReadCandidates(EventDisplay display, Physics.Event row)
        {
            PlannedStep step = CandidatesStep(display, row);
            return step != null ? ReadStepFile(display, step) : Fail(CannotReadCandidates(display, row));
        }

        /// <summary>The program of a display's step that writes the reconstruction a run reads ({output}), else its title; null when no step writes it.</summary>
        internal static string ReconstructedBy(EventDisplay display)
        {
            if (display == null || display.Steps == null) return null;
            foreach (PipelineStep step in display.Steps)
                if (step != null && step.Makes == Physics.Stage.Reconstruction && string.Equals(step.Writes.First, "output", StringComparison.OrdinalIgnoreCase))
                    return step.Program ?? step.Title;
            return null;
        }

        // ---- one step, or the steps from one on ---------------------------------------------------------

        /// <summary>What keeps a run from starting now, in a line: the pipeline, a Fire, a read or Geant4 going on; null when nothing does.</summary>
        public static string BusyWith()
        {
            if (PipelineRunner.Running) return PipelineRunner.Busy;
            if (FireRun.Running) return "Busy: Fire is going on.";
            if (PodioTools.Reading) return "Busy: a file is being read.";
            if (Geant4Tools.Running) return "Busy: Geant4 is simulating.";
            return null;
        }

        /// <summary>
        /// Why a step of the event file's plan cannot run now, alone (<paramref name="alone"/>, its ▸) or with the steps after
        /// it (Run from here); null when it can: something going on, the step off, without a line, run elsewhere, what it needs
        /// not set, or a file it reads not there and not made by a step run before it.
        /// </summary>
        public static string CannotRunStep(EventDisplay display, PlannedStep step, bool alone)
        {
            if (display == null || step == null) return "No step.";
            string busy = BusyWith();
            if (busy != null) return busy;
            if (!step.Here) return step.Off ?? $"{step.Step.Title} does not run here.";
            if (step.Cannot != null) return step.Cannot;
            Pipeline plan = display.PlanFor();
            return PipelineRunner.CannotRun(plan, PipelineRunner.StepsFrom(plan, step.Step.Id, alone));
        }

        /// <summary>Runs one step of the event file's plan alone (its ▸). What it writes is read when it is {output}. False (and <see cref="Status"/> says why) if it cannot start.</summary>
        public static bool RunStep(EventDisplay display, string id) => RunSteps(display, id, true);

        /// <summary>Runs a step of the event file's plan and those run here after it (Run from here), as Reconstruct runs them all. False (and <see cref="Status"/> says why) if it cannot start.</summary>
        public static bool RunFrom(EventDisplay display, string id) => RunSteps(display, id, false);

        private static bool RunSteps(EventDisplay display, string id, bool alone)
        {
            if (Running) return false;
            Runs++;
            FailingSoFar("The step could not start."); // until said better (or it starts)
            replacing = null;
            OfAnEvent = false;
            if (display == null || display.Steps == null) return Fail("This experiment declares no steps.");
            display.ForgetPlan();
            Pipeline plan = display.PlanFor();
            PlannedStep step = plan[id];
            if (step == null) return Fail($"No step {id}.");
            string cannot = CannotRunStep(display, step, alone);
            if (cannot != null) return Fail(cannot);
            List<PlannedStep> steps = PipelineRunner.StepsFrom(plan, id, alone);
            var chain = new PipelineRunner.Chain(plan, steps) { Doing = "Running" };
            chain.Says = $"Running {chain.Titles}…";
            return Run(display, chain, ReadWhatWasMade);
        }

        /// <summary>
        /// Whether a step run here has a Read of its own: it makes a reconstruction into a file of its own, which a run does
        /// not read (a run reads {output}): a classifier's segmentation beside the reconstruction, say.
        /// </summary>
        public static bool MakesItsOwnReading(PlannedStep step) =>
            step != null && step.Step.Place == StepPlace.Here && step.Step.Makes == Physics.Stage.Reconstruction
            && step.Step.Writes.First is string first && !string.Equals(first, "output", StringComparison.OrdinalIgnoreCase);

        /// <summary>Why the file a step writes cannot be read (its Read: a step run elsewhere, or <see cref="MakesItsOwnReading"/>), in a line; null when it can.</summary>
        public static string CannotReadStepFile(EventDisplay display, PlannedStep step)
        {
            if (display == null || step == null) return "No step.";
            string busy = BusyWith();
            if (busy != null) return busy;
            string file = StepFile(display, step);
            if (file == null) return $"{step.Step.Title} writes no file.";
            if (File.Exists(file)) return null;
            return step.Step.Place == StepPlace.Elsewhere
                ? $"Choose the {Label(display, step)} file when it is back from {BackFrom(step)}."
                : $"No {Label(display, step)} file yet: run {step.Step.Title} (▸), or choose one.";
        }

        // Where a step run elsewhere runs, as what its file comes back from: "on the cluster" gives "the cluster".
        private static string BackFrom(PlannedStep step)
        {
            string where = (step.Step.Elsewhere ?? string.Empty).Trim();
            foreach (string at in new[] { "on ", "at ", "in " })
                if (where.Length > at.Length && where.StartsWith(at, StringComparison.OrdinalIgnoreCase)) return where.Substring(at.Length);
            return $"where {step.Step.Title} runs";
        }

        /// <summary>Reads the file a step writes (its Read): the one chosen for it among the display's files, else the one made. False (and <see cref="Status"/> says why) if it cannot.</summary>
        public static bool ReadStepFile(EventDisplay display, PlannedStep step)
        {
            if (Running) return false;
            string cannot = CannotReadStepFile(display, step);
            if (cannot != null) return Fail(cannot);
            OfAnEvent = false;
            return Read(display, StepFile(display, step));
        }

        // The file a step writes first. Run elsewhere: a file of the display's chosen for it, else as the step makes it. Run
        // here, it never writes a file chosen (Pipeline.Made): the one it made, once there, else the one chosen.
        private static string StepFile(EventDisplay display, PlannedStep step)
        {
            string variable = step.Step.Writes.First;
            if (variable == null) return null;
            string made = step.Writes.TryGetValue(variable, out string path) && !string.IsNullOrEmpty(path) ? path : null;
            if (step.Step.Place == StepPlace.Here && made != null && File.Exists(made)) return made;
            foreach (EventDisplay.InputFile input in display.Inputs())
                if (input.Set && string.Equals(input.Is.Placeholder, variable, StringComparison.OrdinalIgnoreCase) && input.There)
                    return input.Full;
            return made;
        }

        // What the display calls the file a step writes ("Segmented"); else the variable's name.
        private static string Label(EventDisplay display, PlannedStep step)
        {
            string variable = step.Step.Writes.First ?? string.Empty;
            foreach (EventDisplay.InputFile input in display.Inputs())
                if (string.Equals(input.Is.Placeholder, variable, StringComparison.OrdinalIgnoreCase)) return input.Is.Label;
            return "{" + variable + "}";
        }

        // ---- the script ---------------------------------------------------------------------------------

        /// <summary>Where the script of a setup is written: beside the experiment's setups, named after the setup (<see cref="PipelineScript.FileName"/>).</summary>
        public static string ScriptFile(string setup)
        {
            string folder = EventDisplaySetup.Folder;
            return folder == null ? null : Path.Combine(folder, PipelineScript.FileName(setup));
        }

        /// <summary>
        /// Writes the event file's plan as a bash script (<see cref="PipelineScript"/>) to <paramref name="file"/>, made
        /// executable: the same steps, lines, variables and records, to run where the programs are. Never written on its own.
        /// False (and <see cref="Status"/> says why) if it cannot be.
        /// </summary>
        public static bool WriteScript(EventDisplay display, string file, string title)
        {
            if (display == null || display.Steps == null) return Fail("This experiment declares no steps.");
            if (string.IsNullOrEmpty(file)) return Fail("The script needs a name.");
            string text = ScriptText(display, file, title, DateTime.Now, out string problem);
            if (text == null) return Fail(problem);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, text, new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return Fail("The script could not be written: " + e.Message);
            }
            MakeExecutable(file);
            string asset = AssetPath(file);
            if (asset != null) AssetDatabase.ImportAsset(asset);
            stale.Clear();
            LastFailed = false;
            Status = $"Wrote {Path.GetFileName(file)}: run it with bash where the programs are (--list shows its steps).";
            StatusMore = file;
            return true;
        }

        // The script of the event file's plan as it would be written, or null and why.
        private static string ScriptText(EventDisplay display, string file, string title, DateTime written, out string problem)
        {
            problem = null;
            Pipeline plan = display.PlanFor();
            string refused = PipelineScript.Refused(plan.Variables);
            if (refused != null)
            {
                problem = refused;
                return null;
            }
            var options = new PipelineScript.Options
            {
                Title = title,
                ProjectFromScript = FromScriptToProject(file, plan.Project),
                RunIn = plan.RunIn,
                SetUp = plan.SetUp,
                Written = written,
                File = Path.GetFileName(file),
            };
            try
            {
                return PipelineScript.Write(plan, options);
            }
            catch (NotImplementedException e)
            {
                problem = "The script cannot be written yet: " + e.Message;
                return null;
            }
            catch (InvalidOperationException e)
            {
                // what the script cannot take, and what to do
                problem = e.Message;
                return null;
            }
        }

        // The project's folder as a path from the script's folder ("../../..").
        private static string FromScriptToProject(string file, string project)
        {
            try
            {
                string folder = Path.GetFullPath(Path.GetDirectoryName(file) ?? string.Empty).TrimEnd('/');
                string root = Path.GetFullPath(project ?? string.Empty).TrimEnd('/');
                if (folder == root) return ".";
                if (!folder.StartsWith(root + "/", StringComparison.Ordinal)) return root;
                int depth = folder.Substring(root.Length + 1).Split('/').Length;
                var up = new List<string>();
                for (int i = 0; i < depth; i++) up.Add("..");
                return string.Join("/", up);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return project;
            }
        }

        // chmod +x: the script runs as it is (git keeps the bit).
        private static void MakeExecutable(string file)
        {
            try
            {
                var start = new ProcessStartInfo("/bin/chmod") { UseShellExecute = false, CreateNoWindow = true };
                start.ArgumentList.Add("+x");
                start.ArgumentList.Add(file);
                using (Process chmod = Process.Start(start)) chmod?.WaitForExit(3000);
            }
            catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception)
            {
            }
        }

        // A file's path as an asset's ("Assets/…"), when it is in the project's Assets; null when not.
        private static string AssetPath(string file)
        {
            string assets = Path.GetFullPath(UnityEngine.Application.dataPath).TrimEnd('/') + "/";
            string full = Path.GetFullPath(file);
            return full.StartsWith(assets, StringComparison.Ordinal) ? "Assets/" + full.Substring(assets.Length) : null;
        }

        private static readonly Dictionary<string, (bool Stale, long At)> stale = new Dictionary<string, (bool, long)>();

        /// <summary>
        /// Whether the script beside a setup is no longer what would be written now ("● Write script"): compared without the
        /// line that says when it was written; looked at again at most every two seconds. False when there is none.
        /// </summary>
        public static bool ScriptStale(EventDisplay display, string file, string title)
        {
            if (display == null || display.Steps == null || string.IsNullOrEmpty(file)) return false;
            long now = Stopwatch.GetTimestamp();
            if (stale.TryGetValue(file, out (bool Stale, long At) known) && now - known.At < 2 * Stopwatch.Frequency) return known.Stale;
            bool differs = false;
            try
            {
                if (File.Exists(file))
                {
                    // the lines that say when: those two scripts written at two times do not share
                    string one = ScriptText(display, file, title, new DateTime(2001, 1, 1, 1, 1, 1), out _);
                    string two = one != null ? ScriptText(display, file, title, new DateTime(2002, 2, 2, 2, 2, 2), out _) : null;
                    if (one != null && two != null) differs = !SameBut(File.ReadAllText(file), one, two);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            {
                differs = false;
            }
            stale[file] = (differs, now);
            return differs;
        }

        // Whether a file says what one says, but for the lines where one and two differ (when they were written).
        private static bool SameBut(string file, string one, string two)
        {
            string[] a = file.Replace("\r\n", "\n").Split('\n'), b = one.Split('\n'), c = two.Split('\n');
            if (a.Length != b.Length || b.Length != c.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (b[i] == c[i] && a[i] != b[i]) return false;
            return true;
        }

        // ---- what is said ----------------------------------------------------------------------------

        /// <summary>What to say when the shell did not find a program of a display's command (code 127), from what it wrote.</summary>
        public static string NotFoundSaid(string written) => PipelineRunner.NotFoundSaid(written);

        /// <summary>
        /// What to say when a step's program was not found (code 127): the program the shell named, else the step's own; where it
        /// was looked for; what to do (set Run in, or run the lines where it is), and what the experiment says of its programs (<paramref name="note"/>).
        /// </summary>
        public static string NotFoundSaid(string written, string program, string note) => PipelineRunner.NotFoundSaid(written, program, note);

        // "3 events", "1 event"
        private static string Events(int count) => count == 1 ? "1 event" : $"{count} events";

        // The steps run, by title: "Merge, Reconstruct".
        private static string StepsSaid(IReadOnlyList<PlannedStep> steps)
        {
            var titles = new List<string>();
            foreach (PlannedStep step in steps) titles.Add(step.Step.Title);
            return string.Join(", ", titles);
        }

        private static string Capital(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
