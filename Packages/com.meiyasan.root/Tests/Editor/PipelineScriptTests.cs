using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// A pipeline written as a bash script (<see cref="PipelineScript"/>), run by /bin/bash on stand-in programs
    /// (<see cref="PipelineStandIn"/>): the same steps, lines, variables and records as RootView's, each step in its working
    /// folder after Set up. Needs /bin/bash.
    /// </summary>
    public sealed class PipelineScriptTests
    {
        private string project, bin, log;
        private Func<string, (string RunIn, string SetUp)> runnerWas;
        private Func<string, bool> runningNowWas;

        [SetUp]
        public void SetUp()
        {
            if (!File.Exists("/bin/bash")) Assert.Ignore("The script runs under bash: /bin/bash is not there.");
            runnerWas = Pipeline.RunnerOf;
            runningNowWas = Pipeline.RunningNow;
            Pipeline.RunnerOf = null;
            Pipeline.RunningNow = null;
            project = PipelineStandIn.NewProject();
            bin = PipelineStandIn.Programs(project, PipelineStandIn.Program, "alpha", "beta", "gamma", "delta");
            log = Path.Combine(project, "argv.log");
        }

        [TearDown]
        public void TearDown()
        {
            Pipeline.RunnerOf = runnerWas;
            Pipeline.RunningNow = runningNowWas;
            PipelineStandIn.Forget(project);
        }

        // The plan's script, where a setup's is written (Assets/<experiment>/Setups), as the editor writes it.
        private string WriteScript(Pipeline plan)
        {
            string file = Path.Combine(project, "Assets", "Test", "Setups", "stand-in.pipeline.sh");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, PipelineScript.Write(plan, new PipelineScript.Options
            {
                Title = "the setup \"stand-in\"",
                ProjectFromScript = "../../..",
                File = PipelineScript.FileName("stand-in"),
                Written = new DateTime(2026, 12, 12),
            }));
            return file;
        }

        // The script run by bash, the stand-in programs found first, their calls noted in the log (or another).
        private (int Exit, string Out, string Error) Run(string script, IDictionary<string, string> environment, params string[] arguments)
        {
            var all = new Dictionary<string, string> { ["ARGV_LOG"] = log };
            if (environment != null)
                foreach (KeyValuePair<string, string> one in environment) all[one.Key] = one.Value;
            return PipelineStandIn.Run("/bin/bash", project, bin, all, new[] { script }.Concat(arguments).ToArray());
        }

        // The programs called, in their order, each with its arguments.
        private static List<string[]> Calls(string file) =>
            File.Exists(file) ? File.ReadAllLines(file).Select(line => line.Split('|')).ToList() : new List<string[]>();

        private List<string> Programs() => Calls(log).Select(call => call[0]).ToList();

        [Test]
        public void TheScriptRunsTheStepsInOrderAndStopsAtAFailure()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "generation", PipelineStandIn.Generation(project));
            Pipeline plan = Pipeline.Plan(declared);
            string script = WriteScript(plan);

            var ran = Run(script, null);
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(Programs(), Is.EqualTo(new[] { "alpha", "beta", "gamma" }), "the steps on, in order: Segment has no line");
            Assert.That(ran.Out, Does.Contain("Done: simulate mix reconstruct."));
            Assert.That(File.ReadAllText(plan["mix"].LogFile), Does.Contain("beta ran"), "what a step says is in its log");
            Assert.That(File.Exists(plan.Value("output")), Is.True);

            // a failure: the steps after it do not run, and its exit code is the script's
            File.Delete(log);
            Directory.Delete(plan.Records, true);
            ran = Run(script, new Dictionary<string, string> { ["STUB_FAIL"] = "beta" });
            Assert.That(ran.Exit, Is.EqualTo(3));
            Assert.That(Programs(), Is.EqualTo(new[] { "alpha", "beta" }));
            Assert.That(ran.Error, Does.Contain("Stopped at mix (exit 3)"));
            StepRecord failed = StepRecord.Read(plan["mix"].RecordFile);
            Assert.That(failed.State, Is.EqualTo(StepRecord.Failed));
            Assert.That(failed.Exit, Is.EqualTo(3));
            Assert.That(File.Exists(plan["reconstruct"].RecordFile), Is.False);

            // a step that ends well but writes nothing fails (65); what a step reads must be there (66)
            ran = Run(script, new Dictionary<string, string> { ["STUB_SILENT"] = "gamma" }, "--only", "reconstruct");
            Assert.That(ran.Exit, Is.EqualTo(65), ran.Error);
            Assert.That(ran.Error, Does.Contain("reconstruct ended well but did not write {output}"));
            Assert.That(StepRecord.Read(plan["reconstruct"].RecordFile).State, Is.EqualTo(StepRecord.Failed));
            File.Delete(plan.Value("generation"));
            ran = Run(script, null);
            Assert.That(ran.Exit, Is.EqualTo(66));
            Assert.That(ran.Error, Does.Contain("simulate needs {generation}: var/data/gen/collisions.root is not there."));

            // from a step on
            File.Delete(log);
            ran = Run(script, null, "--from", "mix");
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(Programs(), Is.EqualTo(new[] { "beta", "gamma" }));
            Assert.That(Run(script, null, "--only", "nothing").Exit, Is.EqualTo(2));
            Assert.That(Run(script, null, "--what").Exit, Is.EqualTo(2));
        }

        [Test]
        public void TheScriptsLinesAreRootViewsWordForWord()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "generation", PipelineStandIn.Generation(project));
            declared.SetUp = "export STANDIN_SETUP=yes";
            declared.RunIn = "/bin/bash -c {line}";
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan.Cannot, Is.Null);

            // RootView's lines as its runner runs them, through a shell, each in the working folder it makes first
            string rootView = Path.Combine(project, "rootview.log");
            Directory.CreateDirectory(plan.WorkingFolder);
            foreach (PlannedStep step in plan.Running)
            {
                var ran = PipelineStandIn.Run("/bin/sh", project, bin, new Dictionary<string, string> { ["ARGV_LOG"] = rootView }, "-c", step.AsItRuns);
                Assert.That(ran.Exit, Is.EqualTo(0), step.Step.Id + ": " + ran.Error);
            }
            Directory.Delete(plan.Folder, true);

            // the script's
            var script = Run(WriteScript(plan), null);
            Assert.That(script.Exit, Is.EqualTo(0), script.Error);
            Assert.That(File.ReadAllLines(log), Is.EqualTo(File.ReadAllLines(rootView)), "the same words, program by program");
            Assert.That(File.ReadAllLines(log + ".where"), Is.EqualTo(File.ReadAllLines(rootView + ".where")), "in the same folder, after the same Set up");
            Assert.That(File.ReadAllLines(log + ".where")[0], Is.EqualTo("alpha|" + plan.WorkingFolder + "|yes"));
            Assert.That(Calls(log)[2], Does.Contain("run 3 of " + project), "a value within the quotes of a longer word");
            Assert.That(Calls(log)[2], Does.Contain("it's v1"), "a quote in a value, through a shell text");

            // a step's line in the script: the variables as the script's own
            string mix = PipelineScript.FunctionOf(plan["mix"], plan.Variables);
            Assert.That(mix, Does.StartWith("step_mix() {\n  beta \\\n    -n \"${events}\" \\\n"));
            Assert.That(mix, Does.EndWith("    -o \"${mixed}\"\n}\n"));
            Assert.That(PipelineScript.FunctionOf(plan["reconstruct"], plan.Variables), Does.Contain("gamma \"${options[@]}\" -n \"${events}\" --label \"run ${events} of ${project}\""));
        }

        [Test]
        public void TheScriptsRecordsAreReadByRootView()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            var ran = Run(WriteScript(plan), null);
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);

            Pipeline again = Pipeline.Plan(declared);
            foreach (string id in new[] { "mix", "reconstruct" })
            {
                PlannedStep step = again[id];
                StepRecord record = step.Record;
                Assert.That(record, Is.Not.Null, id);
                Assert.That(record.Step, Is.EqualTo(id));
                Assert.That(record.By, Is.EqualTo(StepRecord.ByScript));
                Assert.That(record.State, Is.EqualTo(StepRecord.Done));
                Assert.That(record.Exit, Is.EqualTo(0));
                Assert.That(record.Line, Is.EqualTo(step.Fingerprint), id + ": the fingerprint RootView makes of its line");
                Assert.That(record.Host, Is.Not.Empty);
                Assert.That(record.Started, Does.Match(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$"));
                Assert.That(step.State, Is.EqualTo(StepState.Done));
                Assert.That(step.StateSaid, Does.StartWith("Done").And.EndWith(" (script)."));
                Assert.That(step.ChangedSince, Is.Null, id + ": nothing changed since the script ran it");
                // what RootView would keep of the same run, key for key
                StepRecord ours = StepRecord.Of(step, StepRecord.Done, DateTime.UtcNow, 0, 0, project);
                Assert.That(record.Files, Is.EquivalentTo(ours.Files), id);
                Assert.That(record.Values.Keys, Is.EquivalentTo(ours.Values.Keys), id);
            }
            StepRecord reconstruct = again["reconstruct"].Record;
            Assert.That(reconstruct.Files["mixed"], Is.EqualTo("var/data/reconstruction/events.mixed.root"));
            Assert.That(reconstruct.Values["project"], Is.EqualTo("."));
            Assert.That(reconstruct.Values["tag"], Is.EqualTo("it's v1"));
            Assert.That(again["simulate"].Record, Is.Null, "off: not run");

            // another line since: said
            declared.Kept = new[] { new StepKept { Id = "reconstruct", Line = "gamma -n {events} -o {output} {mixed}" } };
            Assert.That(Pipeline.Plan(declared)["reconstruct"].ChangedSince, Is.EqualTo("Its line changed since."));
            declared.Kept = null;
            Assert.That(Pipeline.Plan(declared, new PipelineRun { Events = 5 })["mix"].ChangedSince, Is.EqualTo("events was 3, now 5."));
        }

        [Test]
        public void AShellTextReachesTheProgramAsWritten()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "noise", string.Empty);
            PipelineStandIn.Set(declared, "options", "-x 1 -y \"two words\" -t {tag} '$HOME' \\* -k=\"{tag}\"");
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan.Cannot, Is.Null);
            var ran = Run(WriteScript(plan), null);
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            string[] gamma = Calls(log).Single(call => call[0] == "gamma");
            Assert.That(gamma.Skip(1).Take(9), Is.EqualTo(new[] { "-x", "1", "-y", "two words", "-t", "it's v1", "$HOME", "*", "-k=it's v1" }));

            // as RootView's line gives them
            string rootView = Path.Combine(project, "rootview.log");
            Directory.CreateDirectory(plan.WorkingFolder);
            PipelineStandIn.Run("/bin/sh", project, bin, new Dictionary<string, string> { ["ARGV_LOG"] = rootView }, "-c", plan["reconstruct"].AsItRuns);
            Assert.That(Calls(rootView).Single(), Is.EqualTo(gamma));
        }

        [Test]
        public void AVariableIsSetFromOutsideByItsName()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "noise", string.Empty);
            Pipeline plan = Pipeline.Plan(declared);
            string script = WriteScript(plan);

            var ran = Run(script, new Dictionary<string, string> { ["events"] = "7", ["tag"] = "v2" }, "--only", "reconstruct");
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            string[] gamma = Calls(log).Last();
            Assert.That(gamma, Does.Contain("7").And.Contain("run 7 of " + project));
            Assert.That(gamma, Does.Contain("v2"), "a name in a shell text takes its value from outside too");

            ran = Run(script, new Dictionary<string, string> { ["options_text"] = "-k 2" }, "--only", "reconstruct");
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(Calls(log).Last().Skip(1).Take(2), Is.EqualTo(new[] { "-k", "2" }), "a shell text by its name and _text");

            // a file set: its step on; set to nothing: off
            Assert.That(Run(script, null, "--list").Out, Does.Contain("off  mix"));
            Assert.That(Run(script, new Dictionary<string, string> { ["noise"] = PipelineStandIn.Noise(project) }, "--list").Out, Does.Contain("on   mix"));
            declared = PipelineStandIn.Declaration(project);
            script = WriteScript(Pipeline.Plan(declared));
            Assert.That(Run(script, new Dictionary<string, string> { ["noise"] = string.Empty }, "--list").Out, Does.Contain("off  mix"));

            // the run's name and place
            ran = Run(script, new Dictionary<string, string> { ["name"] = "run7", ["noise"] = string.Empty });
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            string folder = Path.Combine(project, "var", "data", "reconstruction");
            Assert.That(File.Exists(Path.Combine(folder, "run7.reconstructed.root")), Is.True);
            Assert.That(File.Exists(Path.Combine(folder, "run7.pipeline", "reconstruct.state")), Is.True);

            // paths from the folder the script started in: made whole, as each step runs in a folder of its own
            ran = Run(script, new Dictionary<string, string> { ["folder"] = "out", ["noise"] = "var/data/sim/noise.root" });
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(File.Exists(Path.Combine(project, "out", "events.mixed.root")), Is.True);
            Assert.That(File.Exists(Path.Combine(project, "out", "events.pipeline", "mix.state")), Is.True);
            string[] beta = Calls(log).Last(call => call[0] == "beta");
            string noise = beta[Array.IndexOf(beta, "--noise") + 1];
            Assert.That(noise, Does.StartWith("/").And.EndWith("/My Project/var/data/sim/noise.root"), "the folder started in may be named by its real path");
            Assert.That(File.Exists(noise), Is.True, noise);
            Assert.That(Run(script, new Dictionary<string, string> { ["events"] = string.Empty }, "--only", "mix").Exit, Is.EqualTo(64), "a value its line needs, emptied");
        }

        [Test]
        public void AStepWithoutALineSaysSoAndEnds64()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            string script = WriteScript(plan);
            var ran = Run(script, null, "--only", "segment");
            Assert.That(ran.Exit, Is.EqualTo(64));
            Assert.That(ran.Error, Does.Contain("Segment has no line yet. Its program is not known yet. Write its line in RootView, then write this script again."));
            Assert.That(File.Exists(plan["segment"].RecordFile), Is.False, "no record of a step that has no line");
            Assert.That(Programs(), Is.Empty);
            Assert.That(Run(script, null, "--show", "segment").Out, Does.StartWith("step_segment() {"));

            // a line naming what the table does not have: said, and 64
            declared.Kept = new[] { new StepKept { Id = "reconstruct", Line = "gamma {nothing} -o {output} {mixed}" } };
            ran = Run(WriteScript(Pipeline.Plan(declared)), null, "--only", "reconstruct");
            Assert.That(ran.Exit, Is.EqualTo(64));
            Assert.That(ran.Error, Does.Contain("Reconstruct: {nothing} is not a variable of the script."));
            Assert.That(Programs(), Is.Empty);
        }

        [Test]
        public void OnlyRunsAStepThatIsOffWhereItWouldMakeItsFileNeverOverTheOneChosen()
        {
            // Mix switched off in RootView, the simulation chosen: --only runs it all the same
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            declared.Chosen = new[] { "input", "noise" };
            declared.Kept = new[] { new StepKept { Id = "mix", Off = true } };
            Pipeline plan = Pipeline.Plan(declared);
            string script = WriteScript(plan);
            string input = PipelineStandIn.Input(project), made = Path.Combine(plan.Folder, "events.mixed.root");
            var ran = Run(script, null, "--only", "mix");
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(File.ReadAllText(input), Is.EqualTo("the events\n"), "the simulation chosen, as it was");
            Assert.That(File.ReadAllText(made), Is.EqualTo("made by beta\n"));
            string[] beta = Calls(log).Single();
            Assert.That(beta[Array.IndexOf(beta, "--signal") + 1], Is.EqualTo(input));
            Assert.That(beta[Array.IndexOf(beta, "-o") + 1], Is.EqualTo(made), "where RootView's line of the step writes it");
            Assert.That(plan["mix"].Writes["mixed"], Is.EqualTo(made));
            Assert.That(ran.Out, Does.Contain("mix wrote {mixed}: var/data/reconstruction/events.mixed.root"));
            StepRecord record = StepRecord.Read(plan["mix"].RecordFile);
            Assert.That(record.Files, Is.EquivalentTo(StepRecord.Of(plan["mix"], StepRecord.Done, DateTime.UtcNow, 0, 0, project).Files), "as RootView would keep it");

            // run whole, Mix stays off: Reconstruct reads the simulation
            File.Delete(log);
            ran = Run(script, null);
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(Programs(), Is.EqualTo(new[] { "gamma" }));
            Assert.That(Calls(log)[0].Last(), Is.EqualTo(input));

            // off for want of what it needs, set so from outside: the same
            declared = PipelineStandIn.Declaration(project);
            declared.Chosen = new[] { "input", "noise" };
            PipelineStep mix = declared.Steps[1];
            mix.Line = CommandTemplate.Continued("beta", new[] { "-n {events}", "--signal {input}", "--noise {noise}", "--noise-events {noise_events}", "-o {mixed}" });
            mix.OnlyWith.Add("noise_events");
            declared.Variables = new List<CommandVariable>(declared.Variables)
            {
                new CommandVariable { Name = "noise_events", Value = "4", Kind = CommandVariableKind.Setting, Type = VariableType.Count, Label = "Noise events" },
            };
            script = WriteScript(Pipeline.Plan(declared));
            var none = new Dictionary<string, string> { ["noise_events"] = "0" };
            Assert.That(Run(script, none, "--list").Out, Does.Contain("off  mix").And.Contain("mixed=" + input), "what Reconstruct reads, as it is off");
            File.Delete(made);
            File.Delete(log);
            ran = Run(script, none, "--only", "mix");
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(File.ReadAllText(input), Is.EqualTo("the events\n"));
            Assert.That(File.ReadAllText(made), Is.EqualTo("made by beta\n"));
            Assert.That(Calls(log).Single(), Does.Contain("0"));

            // Simulate switched off, generated events chosen: it writes beside the others, never over the simulation chosen
            declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "generation", PipelineStandIn.Generation(project));
            declared.Chosen = new[] { "input", "noise", "generation" };
            declared.Kept = new[] { new StepKept { Id = "simulate", Off = true } };
            plan = Pipeline.Plan(declared);
            string simulated = Path.Combine(plan.Folder, "events.simulated.root");
            File.Delete(log);
            ran = Run(WriteScript(plan), null, "--only", "simulate");
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(File.ReadAllText(input), Is.EqualTo("the events\n"));
            Assert.That(File.ReadAllText(simulated), Is.EqualTo("made by alpha\n"));
            Assert.That(plan["simulate"].Writes["input"], Is.EqualTo(simulated), "where RootView says it writes it");
            Assert.That(Programs(), Is.EqualTo(new[] { "alpha" }));
        }

        [Test]
        public void AVariableTheScriptCannotTakeIsRefused()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Assert.That(PipelineScript.Refused(declared.Variables), Is.Null);
            foreach (string name in new[] { "PATH", "HOME", "IFS", "name", "folder", "records", "rootview_work", "options_text" })
            {
                var rows = new List<CommandVariable>(declared.Variables)
                {
                    new CommandVariable { Name = name, Value = "x", Kind = CommandVariableKind.Yours, Type = VariableType.ShellText, AsWritten = true },
                };
                Assert.That(PipelineScript.Refused(rows), Is.EqualTo($"{{{name}}} cannot be a variable of the script: rename it."), name);
            }
            var lower = new List<CommandVariable>(declared.Variables) { new CommandVariable { Name = "path", Value = "x", Kind = CommandVariableKind.Yours, AsWritten = true } };
            Assert.That(PipelineScript.Refused(lower), Is.Null, "the shell's own names are upper case");

            declared.Variables = new List<CommandVariable>(declared.Variables)
            {
                new CommandVariable { Name = "PATH", Value = "/opt/bin", Kind = CommandVariableKind.Yours, Type = VariableType.ShellText, AsWritten = true },
            };
            var refused = Assert.Throws<InvalidOperationException>(() => PipelineScript.Write(Pipeline.Plan(declared), new PipelineScript.Options()));
            Assert.That(refused.Message, Is.EqualTo("{PATH} cannot be a variable of the script: rename it."));
        }

        [Test]
        public void EachStepRunsInItsRecordsFolderOrInLibraryBesideAssets()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            var ran = Run(WriteScript(plan), null);
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            Assert.That(File.ReadAllLines(log + ".where").Select(line => line.Split('|')[1]).Distinct(), Is.EqualTo(new[] { plan.Records }));

            // records inside Assets: the steps run in the project's Library, where Unity imports nothing
            File.Delete(log + ".where");
            plan = Pipeline.Plan(declared, new PipelineRun { Folder = Path.Combine(project, "Assets", "Out") });
            ran = Run(WriteScript(plan), null);
            Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
            string library = Path.Combine(project, "Library", "RootView", "Pipeline", "events");
            Assert.That(plan.WorkingFolder, Is.EqualTo(library));
            Assert.That(File.ReadAllLines(log + ".where").Select(line => line.Split('|')[1]).Distinct(), Is.EqualTo(new[] { library }));
            Assert.That(File.Exists(Path.Combine(project, "Assets", "Out", "events.pipeline", "mix.state")), Is.True, "the records stay beside the files");
        }

        [Test]
        public void AScriptIsComparedWithoutTheLineOfItsDate()
        {
            Pipeline plan = Pipeline.Plan(PipelineStandIn.Declaration(project));
            var options = new PipelineScript.Options { Title = "the setup \"stand-in\"", ProjectFromScript = "../../..", Written = new DateTime(2026, 12, 12) };
            string written = PipelineScript.Write(plan, options);
            Assert.That(written, Does.StartWith("#!/usr/bin/env bash\n"));
            Assert.That(written, Does.Contain("\n" + PipelineScript.WrittenOn + "2026-12-12.\n"));
            options.Written = new DateTime(2027, 1, 2);
            Assert.That(PipelineScript.Same(written, PipelineScript.Write(plan, options)), Is.True, "another day, the same script");
            Assert.That(PipelineScript.Same(written, written.Replace("\n", "\r\n")), Is.True);
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "events", "4");
            Assert.That(PipelineScript.Same(written, PipelineScript.Write(Pipeline.Plan(declared), options)), Is.False, "another value");
            Assert.That(PipelineScript.FileName("pions with noise"), Is.EqualTo("pions-with-noise.pipeline.sh"));
            Assert.That(PipelineScript.FileName(" "), Is.EqualTo("pipeline" + PipelineScript.Ending));
        }
    }
}
