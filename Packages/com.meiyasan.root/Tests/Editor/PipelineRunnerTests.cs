using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// The runner of an experiment's steps (<see cref="PipelineRunner"/>), on stand-in programs each test writes into a folder
    /// of its own: each step a process of its own through the login shell, in order, the first that fails ending the run;
    /// judged by the files it writes; its record and log kept beside them; Run in and Set up as the user sets them
    /// (<see cref="PipelineRunner.RunnerOf"/>). The plans are made from declarations written here (<see cref="Pipeline.Plan"/>).
    /// </summary>
    public sealed class PipelineRunnerTests
    {
        // A program of an experiment's, standing in: it notes how it was called (ARGV_LOG), fails when its name is in
        // STUB_FAIL, writes "made by <name>" to the file after -o and to -Ppodio:output_file=, and says where it ran.
        private const string StandIn = @"#!/bin/bash
name=$(basename ""$0"")
{ printf '%s' ""$name""; for a in ""$@""; do printf '|%s' ""$a""; done; printf '\n'; } >> ""${ARGV_LOG:-/dev/null}""
case "" $STUB_FAIL "" in *"" $name ""*) echo ""$name: failing on purpose"" >&2; exit 3;; esac
prev=""""
for a in ""$@""; do
  case ""$prev"" in -o|--outputFile) echo ""made by $name"" > ""$a"";; esac
  case ""$a"" in -Ppodio:output_file=*) echo ""made by $name"" > ""${a#-Ppodio:output_file=}"";; esac
  prev=$a
done
echo ""$name ran in $PWD""
";

        private const string Experiment = "TEST";

        private string project, bin, log;
        private bool ours;
        private Func<string, (string RunIn, string SetUp)> runnerWas;
        private Func<string, bool> runningNowWas;

        [SetUp]
        public void SetUp()
        {
            runnerWas = PipelineRunner.RunnerOf;
            runningNowWas = Pipeline.RunningNow;
            ours = false;
            if (PipelineRunner.Running) Assert.Inconclusive("A run of the user's is going on: the runner runs one at a time.");
            Assume.That(PipelineRunner.Shell(), Is.Not.Null, "a shell to run the lines in");
            project = Path.Combine(Path.GetTempPath(), "rootview-runner-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            bin = Path.Combine(project, "bin");
            Directory.CreateDirectory(bin);
            Directory.CreateDirectory(Path.GetDirectoryName(Input));
            File.WriteAllText(Input, "the events\n");
            foreach (string program in new[] { "merge", "reconstruct" })
            {
                string file = Path.Combine(bin, program);
                File.WriteAllText(file, StandIn);
                using (Process chmod = Process.Start(new ProcessStartInfo("/bin/chmod", "+x \"" + file + "\"") { UseShellExecute = false }))
                    chmod?.WaitForExit(5000);
            }
            log = Path.Combine(project, "argv.log");
            Pipeline.RunningNow = PipelineRunner.IsRunning;
        }

        [TearDown]
        public void TearDown()
        {
            // the test's own run, if one goes on: stopped and waited for (never the user's)
            if (ours && PipelineRunner.Running)
            {
                PipelineRunner.Stop();
                PipelineRunner.Wait(15);
            }
            PipelineRunner.RunnerOf = runnerWas;
            Pipeline.RunningNow = runningNowWas;
            if (project == null || !Directory.Exists(project)) return;
            try
            {
                Directory.Delete(project, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        private string Input => Path.Combine(project, "data", "events.edm4hep.root");

        // A program of the test's, as a line names it: its full path, quoted.
        private string Program(string name) => CommandTemplate.Quote(Path.Combine(bin, name));

        // Run in and Set up for the test's experiment, as the user keeps them: the stand-ins note their calls in the test's log.
        private void Runner(string runIn, string setUp = "")
        {
            string noted = "export ARGV_LOG=" + CommandTemplate.Quote(log) + (string.IsNullOrEmpty(setUp) ? string.Empty : "\n" + setUp);
            PipelineRunner.RunnerOf = experiment => (runIn, noted);
        }

        private static PipelineStep Step(string id, string title, string line, string read, string written, string ending)
        {
            var step = new PipelineStep(id, title, id) { Line = line, Does = "A step of the test's." };
            step.Reads.Add(read);
            step.Writes.Add(written, ending);
            return step;
        }

        private PipelineStep Merge(string line = null) =>
            Step("merge", "Merge", line ?? Program("merge") + " -n {events} -o {merged} {input}", "input", "merged", ".merged.edm4hep.root");

        private PipelineStep Reconstruct(string line = null) =>
            Step("reconstruct", "Reconstruct", line ?? Program("reconstruct") + " -Ppodio:output_file={output} {merged}", "merged", "output", ".reconstructed.root");

        // What an experiment's display declares, its Run in and Set up taken as a display takes them (RunnerOf).
        private PipelineDeclaration Declared(params PipelineStep[] steps)
        {
            (string RunIn, string SetUp) runner = PipelineRunner.RunnerOf != null ? PipelineRunner.RunnerOf(Experiment) : default;
            return new PipelineDeclaration
            {
                Experiment = Experiment,
                Project = project,
                Steps = steps,
                Variables = new List<CommandVariable>
                {
                    CommandVariable.Computed("input", Input, "The event file."),
                    CommandVariable.Computed("output", Path.Combine(project, "var", "data", "reconstruction", "events.reconstructed.root"), "Where the reconstruction is written."),
                    CommandVariable.Computed("events", "2", "How many events are read.", VariableType.Count),
                    CommandVariable.Computed("project", project, "The project's folder.", VariableType.Folder),
                    new CommandVariable { Name = "options", Value = "-Pname=\"a b\" 'c d'", Kind = CommandVariableKind.Setting, Type = VariableType.ShellText, AsWritten = true, From = "Options of the test's." },
                },
                Kept = new List<StepKept>(),
                Chosen = new List<string> { "input" },
                Endings = new[] { ".edm4hep.root", ".root" },
                Events = 2,
                RunIn = runner.RunIn ?? string.Empty,
                SetUp = runner.SetUp ?? string.Empty,
            };
        }

        // Steps of a plan run to their end (a minute at most), polled as the editor polls them.
        private PipelineRunner.Chain Ran(Pipeline plan, IReadOnlyList<PlannedStep> steps, string note = null)
        {
            var chain = new PipelineRunner.Chain(plan, steps) { Note = note, SaidOfFailure = (step, exit, end) => "The test's word on it." };
            Assert.That(PipelineRunner.Start(chain, out string problem), Is.True, problem);
            ours = true;
            Assert.That(PipelineRunner.Wait(60), Is.True, "the stand-in steps took more than a minute");
            ours = false;
            return chain;
        }

        // How the stand-ins were called, in order: "merge|-n|2|-o|…".
        private string[] Calls() => File.Exists(log) ? File.ReadAllLines(log) : new string[0];

        private static string[] Ids(IEnumerable<PlannedStep> steps)
        {
            var ids = new List<string>();
            foreach (PlannedStep step in steps) ids.Add(step.Step.Id);
            return ids.ToArray();
        }

        // Started, and waited for until its step has run a while (its shell has started what it runs).
        private PipelineRunner.Chain Started(Pipeline plan, double seconds)
        {
            var chain = new PipelineRunner.Chain(plan, plan.Running);
            Assert.That(PipelineRunner.Start(chain, out string problem), Is.True, problem);
            ours = true;
            var clock = Stopwatch.StartNew();
            while (PipelineRunner.Running && PipelineRunner.StepRunningFor < seconds && clock.Elapsed.TotalSeconds < seconds + 10)
            {
                PipelineRunner.Poll();
                System.Threading.Thread.Sleep(20);
            }
            Assert.That(PipelineRunner.Running, Is.True, chain.Said + "\n" + chain.Log);
            return chain;
        }

        [Test]
        public void TheStepsRunInOrderAndStopAtAFailure()
        {
            Runner(string.Empty);
            Pipeline plan = Pipeline.Plan(Declared(Merge(), Reconstruct()));
            Assert.That(plan.Cannot, Is.Null);
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "merge", "reconstruct" }));
            PipelineRunner.Chain chain = Ran(plan, plan.Running);
            Assert.That(chain.Failed, Is.False, chain.Said + "\n" + chain.Log);
            Assert.That(chain.Said, Is.Empty);
            Assert.That(new[] { chain.StateAt(0), chain.StateAt(1) }, Is.EqualTo(new[] { StepRecord.Done, StepRecord.Done }));
            string merged = plan.Value("merged"), output = plan.Value("output");
            Assert.That(File.ReadAllText(merged).Trim(), Is.EqualTo("made by merge"));
            Assert.That(File.ReadAllText(output).Trim(), Is.EqualTo("made by reconstruct"));
            Assert.That(chain.FileOf("output"), Is.EqualTo(output));
            Assert.That(Calls(), Is.EqualTo(new[] { "merge|-n|2|-o|" + merged + "|" + Input, "reconstruct|-Ppodio:output_file=" + output + "|" + merged }), "in order, each with its words");
            Assert.That(chain.Took, Does.Contain(": Merge ").And.Contain(", Reconstruct "));
            Assert.That(PipelineRunner.Last, Is.SameAs(chain));

            // the first that fails ends the run: the steps after it are not run, and say why
            File.Delete(log);
            Runner(string.Empty, "export STUB_FAIL=merge");
            plan = Pipeline.Plan(Declared(Merge(), Reconstruct()));
            chain = Ran(plan, plan.Running);
            Assert.That(chain.Failed, Is.True);
            Assert.That(chain.Stopped, Is.False);
            Assert.That(chain.At, Is.EqualTo(0));
            Assert.That(chain.StateAt(0), Is.EqualTo(StepRecord.Failed));
            Assert.That(chain.StateAt(1), Is.Null, "not run");
            Assert.That(chain.ExitAt(0), Is.EqualTo(3));
            Assert.That(chain.Said, Does.StartWith("Merge failed (exit 3) after ").And.Contain(": merge: failing on purpose.").And.EndWith(" The test's word on it."));
            Assert.That(Calls(), Is.EqualTo(new[] { "merge|-n|2|-o|" + merged + "|" + Input }), "Reconstruct was not run");
            Assert.That(PipelineRunner.NotRunSaid(plan["reconstruct"]), Is.EqualTo("Not run: Merge failed."));
            Assert.That(PipelineRunner.NotRunSaid(plan["merge"]), Is.Null);
            Assert.That(File.ReadAllText(plan["merge"].LogFile), Does.Contain("merge: failing on purpose"), "what it said on its error stream is in its log");
        }

        [Test]
        public void AStepThatWritesNothingFails()
        {
            Runner(string.Empty);
            // its program ends well, but writes nothing
            Pipeline plan = Pipeline.Plan(Declared(Merge(Program("merge") + " -n {events} {input}"), Reconstruct()));
            PipelineRunner.Chain chain = Ran(plan, plan.Running);
            Assert.That(chain.Failed, Is.True);
            Assert.That(chain.ExitAt(0), Is.EqualTo(0));
            Assert.That(chain.StateAt(0), Is.EqualTo(StepRecord.Failed));
            Assert.That(chain.StateAt(1), Is.Null);
            Assert.That(chain.Said, Does.StartWith("Merge ended after ").And.Contain(" without writing events.merged.edm4hep.root."));

            // a file left from before is not one it wrote
            string merged = plan.Value("merged");
            File.WriteAllText(merged, "from before\n");
            File.SetLastWriteTimeUtc(merged, DateTime.UtcNow.AddHours(-1));
            plan = Pipeline.Plan(Declared(Merge(Program("merge") + " -n {events} {input}"), Reconstruct()));
            chain = Ran(plan, plan.Running);
            Assert.That(chain.Failed, Is.True, "a file older than the step is not its own");
            Assert.That(chain.Said, Does.Contain(" without writing events.merged.edm4hep.root."));

            // nor is an empty one
            plan = Pipeline.Plan(Declared(Merge(Program("merge") + " -n {events} {input} && : > {merged}"), Reconstruct()));
            chain = Ran(plan, plan.Running);
            Assert.That(File.Exists(merged) && new FileInfo(merged).Length == 0, Is.True);
            Assert.That(chain.Failed, Is.True, "an empty file is not one written");
            Assert.That(chain.Said, Does.Contain(" without writing events.merged.edm4hep.root."));
        }

        [Test]
        public void AProgramNotFoundSaysToSetRunInOrRunItElsewhere()
        {
            const string Note = "The test's programs are in its own folder.";
            Runner(string.Empty);
            PipelineStep missing = Merge("rootview_no_such_program -n {events} -o {merged} {input}");
            Pipeline plan = Pipeline.Plan(Declared(missing, Reconstruct()));
            PipelineRunner.Chain chain = Ran(plan, plan.Running, Note);
            Assert.That(chain.Failed, Is.True);
            Assert.That(chain.ExitAt(0), Is.EqualTo(PipelineRunner.NotFound));
            Assert.That(chain.StateAt(1), Is.Null);
            Assert.That(chain.Said, Does.StartWith("rootview_no_such_program was not found by your login shell (exit code 127). Set Run in (" + Where.ViewerExperiment));
            Assert.That(chain.Said, Does.Contain("copy the lines (Copy all), run them where rootview_no_such_program is, then press Read result.").And.EndWith(Note));

            // through Run in: it was looked for where Run in runs the line
            Runner("sh -c {line}");
            plan = Pipeline.Plan(Declared(missing, Reconstruct()));
            chain = Ran(plan, plan.Running, Note);
            Assert.That(chain.ExitAt(0), Is.EqualTo(PipelineRunner.NotFound));
            Assert.That(chain.Said, Does.StartWith("rootview_no_such_program was not found where Run in runs the line (exit code 127). Change Run in ("));

            // Run in's own program not found
            Runner("rootview_no_such_runner {line}");
            plan = Pipeline.Plan(Declared(Merge(), Reconstruct()));
            chain = Ran(plan, plan.Running, Note);
            Assert.That(chain.ExitAt(0), Is.EqualTo(PipelineRunner.NotFound));
            Assert.That(chain.Said, Does.StartWith("rootview_no_such_runner, which Run in starts, was not found by your login shell (exit code 127)."));

            // what a display's whole command says, as before steps
            Assert.That(PipelineRunner.NotFoundSaid("zsh:1: command not found: reconstruct\n"), Does.StartWith("reconstruct was not found (exit code 127): it is not on this shell's PATH."));
            Assert.That(PipelineRunner.NotFoundSaid("bash: line 1: merge: command not found\n", "merge", Note), Does.StartWith("merge was not found by your login shell").And.EndWith(Note));
            Assert.That(PipelineRunner.NotFoundSaid(string.Empty, "npsim", null), Does.StartWith("npsim was not found by your login shell (exit code 127)."), "the step's own program, when the shell names none");
        }

        [Test]
        public void StopStopsTheStepAndSaysSo()
        {
            Runner(string.Empty);
            Pipeline plan = Pipeline.Plan(Declared(Merge("sleep 30 && " + Program("merge") + " -n {events} -o {merged} {input}"), Reconstruct()));
            PipelineRunner.Chain chain = Started(plan, 1.0);
            // one run at a time
            Assert.That(PipelineRunner.Start(new PipelineRunner.Chain(plan, plan.Running), out string busy), Is.False);
            Assert.That(busy, Is.EqualTo("Busy: Reconstructing (Merge, 1 of 2)."));
            Assert.That(PipelineRunner.IsRunning(plan["merge"]), Is.True);
            Assert.That(PipelineRunner.StepSaid, Is.EqualTo("Merge (1 of 2)"));
            Assert.That(PipelineRunner.NowSaid, Does.StartWith("Merge (1 of 2) · 0:0"), "its program named only when it is not the step's own name");
            var clock = Stopwatch.StartNew();
            PipelineRunner.Stop();
            Assert.That(PipelineRunner.Wait(20), Is.True);
            ours = false;
            Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(10), "stopped, not waited for");
            Assert.That(chain.Stopped, Is.True);
            Assert.That(chain.Failed, Is.True);
            Assert.That(chain.Said, Does.StartWith("Stopped at Merge after ").And.EndWith(": the events shown stay as they are."));
            Assert.That(chain.StateAt(1), Is.Null);
            Assert.That(StepRecord.Read(plan["merge"].RecordFile).State, Is.EqualTo(StepRecord.Stopped));
            Assert.That(PipelineRunner.NotRunSaid(plan["reconstruct"]), Is.EqualTo("Not run: Merge was stopped."));

            // through Run in: what it started is stopped too, and what may be left is said
            Runner("sh -c {line}");
            plan = Pipeline.Plan(Declared(Merge("sleep 30 && " + Program("merge") + " -n {events} -o {merged} {input}"), Reconstruct()));
            chain = Started(plan, 1.0);
            clock.Restart();
            PipelineRunner.Stop();
            Assert.That(PipelineRunner.Wait(20), Is.True);
            ours = false;
            Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(10), "what Run in started holds nothing open");
            Assert.That(chain.Said, Does.StartWith("Stopped at Merge after ").And.EndWith("What Run in started may still be going (a container: docker ps)."));
        }

        [Test]
        public void TheRunnersLineIsWhatRuns()
        {
            // the program's words, through the login shell alone
            string line = Program("merge") + " -n {events} {options} -o {merged} {input}";
            Runner(string.Empty);
            Pipeline plan = Pipeline.Plan(Declared(Merge(line)));
            PipelineRunner.Chain chain = Ran(plan, plan.Running);
            Assert.That(chain.Failed, Is.False, chain.Said + "\n" + chain.Log);
            string merged = plan.Value("merged");
            string[] plain = Calls();
            Assert.That(plain, Is.EqualTo(new[] { "merge|-n|2|-Pname=a b|c d|-o|" + merged + "|" + Input }));
            Assert.That(chain.Log, Does.Contain("merge ran in " + plan.WorkingFolder), "in the run's working folder, not the project's");

            // through Run in: the same words, the step's line as it runs
            File.Delete(log);
            Runner("sh -c {line}");
            plan = Pipeline.Plan(Declared(Merge(line)));
            Assert.That(plan.RunIn, Is.EqualTo("sh -c {line}"));
            Assert.That(plan["merge"].AsItRuns, Does.StartWith("sh -c '"));
            chain = Ran(plan, plan.Running);
            Assert.That(chain.Failed, Is.False, chain.Said + "\n" + chain.Log);
            Assert.That(chain.RunsAt(0), Is.EqualTo(plan["merge"].AsItRuns));
            Assert.That(Calls(), Is.EqualTo(plain), "the program gets the same words through Run in");
            Assert.That(chain.Log, Does.Contain("merge ran in " + plan.WorkingFolder), "the cd is within the line Run in runs");

            // a Run in without {line} runs nothing
            Runner("sh -c");
            plan = Pipeline.Plan(Declared(Merge(line)));
            var refused = new PipelineRunner.Chain(plan, plan.Steps);
            Assert.That(PipelineRunner.Start(refused, out string problem), Is.False);
            Assert.That(problem, Does.Contain("Run in needs {line}"));
            Assert.That(PipelineRunner.Running, Is.False);
        }

        [Test]
        public void RecordsAndLogsAreWrittenBesideTheFiles()
        {
            Runner(string.Empty);
            Pipeline plan = Pipeline.Plan(Declared(Merge("sleep 1 && " + Program("merge") + " -n {events} -o {merged} {input}"), Reconstruct()));
            string records = Path.Combine(project, "var", "data", "reconstruction", "events.pipeline");
            Assert.That(plan.Records, Is.EqualTo(records));
            PlannedStep merge = plan["merge"];
            Assert.That(merge.RecordFile, Is.EqualTo(Path.Combine(records, "merge.state")));
            Assert.That(merge.LogFile, Is.EqualTo(Path.Combine(records, "merge.log")));

            var chain = new PipelineRunner.Chain(plan, plan.Running);
            Assert.That(PipelineRunner.Start(chain, out string problem), Is.True, problem);
            ours = true;
            // while it runs, its record says so, and the plans ask the runner whether it does
            StepRecord running = StepRecord.Read(merge.RecordFile);
            Assert.That(running.State, Is.EqualTo(StepRecord.Running));
            Assert.That(running.Exit, Is.Null);
            Assert.That(Pipeline.RunningNow(merge.RecordFile), Is.True);
            Assert.That(PipelineRunner.Wait(60), Is.True);
            ours = false;
            Assert.That(chain.Failed, Is.False, chain.Said + "\n" + chain.Log);
            Assert.That(Pipeline.RunningNow(merge.RecordFile), Is.False);

            StepRecord done = StepRecord.Read(merge.RecordFile);
            Assert.That(done.Step, Is.EqualTo("merge"));
            Assert.That(done.State, Is.EqualTo(StepRecord.Done));
            Assert.That(done.Exit, Is.EqualTo(0));
            Assert.That(done.By, Is.EqualTo("RootView"));
            Assert.That(done.Host, Is.EqualTo(StepRecord.ThisHost));
            Assert.That(done.Line, Is.EqualTo(merge.Fingerprint));
            Assert.That(done.Seconds, Is.GreaterThan(0.9));
            Assert.That(done.Files["merged"], Is.EqualTo("var/data/reconstruction/events.merged.edm4hep.root"), "from the project's folder");
            Assert.That(done.Files["input"], Is.EqualTo("data/events.edm4hep.root"));
            Assert.That(done.Values["events"], Is.EqualTo("2"));
            Assert.That(DateTime.Parse(done.Started, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal), Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(2)));
            Assert.That(File.ReadAllText(merge.LogFile), Does.Contain("merge ran in " + plan.WorkingFolder));
            Assert.That(StepRecord.Read(plan["reconstruct"].RecordFile).State, Is.EqualTo(StepRecord.Done));
            Assert.That(File.ReadAllText(plan["reconstruct"].LogFile), Does.Contain("reconstruct ran in " + plan.WorkingFolder));
            Assert.That(Directory.GetFiles(project, "*", SearchOption.TopDirectoryOnly), Is.EquivalentTo(new[] { log }), "nothing left in the project's folder itself");
        }

        [Test]
        public void AStaleRunningRecordIsStopped()
        {
            Runner(string.Empty);
            Pipeline plan = Pipeline.Plan(Declared(Merge(), Reconstruct()));
            PlannedStep merge = plan["merge"];
            // left saying running by a run the editor no longer knows (its scripts were reloaded while it ran)
            StepRecord.Of(merge, StepRecord.Running, DateTime.UtcNow.AddMinutes(-3), 0, null, project).Write(merge.RecordFile);
            Assert.That(Pipeline.RunningNow(merge.RecordFile), Is.False, "nothing runs");
            PlannedStep again = Pipeline.Plan(Declared(Merge(), Reconstruct()))["merge"];
            Assert.That(again.State, Is.EqualTo(StepState.Stopped));
            Assert.That(again.StateSaid, Does.StartWith("Stopped"));

            // a run stopped at once (as before a reload) says so in its record
            plan = Pipeline.Plan(Declared(Merge("sleep 30 && " + Program("merge") + " -n {events} -o {merged} {input}"), Reconstruct()));
            PipelineRunner.Chain chain = Started(plan, 0.5);
            PipelineRunner.StopNow();
            ours = false;
            Assert.That(PipelineRunner.Running, Is.False);
            Assert.That(PipelineRunner.Last, Is.SameAs(chain));
            Assert.That(chain.Stopped, Is.True);
            Assert.That(StepRecord.Read(plan["merge"].RecordFile).State, Is.EqualTo(StepRecord.Stopped));
            Assert.That(Pipeline.Plan(Declared(Merge(), Reconstruct()))["merge"].State, Is.EqualTo(StepState.Stopped));
        }

        [Test]
        public void AStepRunAloneNeedsWhatItReads()
        {
            Runner(string.Empty);
            Pipeline plan = Pipeline.Plan(Declared(Merge(), Reconstruct()));
            Assert.That(Ids(PipelineRunner.StepsFrom(plan, "reconstruct", true)), Is.EqualTo(new[] { "reconstruct" }));
            Assert.That(Ids(PipelineRunner.StepsFrom(plan, "merge", false)), Is.EqualTo(new[] { "merge", "reconstruct" }));
            Assert.That(PipelineRunner.CannotRun(plan, PipelineRunner.StepsFrom(plan, "reconstruct", true)), Is.EqualTo("{merged} is not there yet: run Merge first."));
            Assert.That(PipelineRunner.CannotRun(plan, PipelineRunner.StepsFrom(plan, "merge", false)), Is.Null, "from Merge on: Merge makes it first");

            PipelineRunner.Chain chain = Ran(plan, PipelineRunner.StepsFrom(plan, "merge", true));
            Assert.That(chain.Failed, Is.False, chain.Said + "\n" + chain.Log);
            Assert.That(chain.Count, Is.EqualTo(1));
            Assert.That(chain.Writes("output"), Is.False);
            Assert.That(File.Exists(plan.Value("output")), Is.False, "Reconstruct was not run");

            plan = Pipeline.Plan(Declared(Merge(), Reconstruct()));
            Assert.That(PipelineRunner.CannotRun(plan, PipelineRunner.StepsFrom(plan, "reconstruct", true)), Is.Null, "its file is there now");
            chain = Ran(plan, PipelineRunner.StepsFrom(plan, "reconstruct", true));
            Assert.That(chain.Failed, Is.False, chain.Said + "\n" + chain.Log);
            Assert.That(Calls(), Has.Length.EqualTo(2));
            Assert.That(File.ReadAllText(plan.Value("output")).Trim(), Is.EqualTo("made by reconstruct"));
        }
    }
}
