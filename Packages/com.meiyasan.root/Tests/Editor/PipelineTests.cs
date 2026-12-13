using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// An experiment's pipeline as RootView plans it (<see cref="Pipeline.Plan"/>), with no engine: which steps are on and
    /// why, the names a step that is off passes on, the files made and where, the user's whole command in place of the steps
    /// of the command, what stops a step, the line as the runner runs it, and the record each step leaves. The pipeline is
    /// one of stand-in programs (<see cref="PipelineStandIn"/>).
    /// </summary>
    public sealed class PipelineTests
    {
        private string project;
        private Func<string, (string RunIn, string SetUp)> runnerWas;
        private Func<string, bool> runningNowWas;

        [SetUp]
        public void SetUp()
        {
            runnerWas = Pipeline.RunnerOf;
            runningNowWas = Pipeline.RunningNow;
            Pipeline.RunnerOf = null;
            Pipeline.RunningNow = null;
            project = PipelineStandIn.NewProject();
        }

        [TearDown]
        public void TearDown()
        {
            Pipeline.RunnerOf = runnerWas;
            Pipeline.RunningNow = runningNowWas;
            PipelineStandIn.Forget(project);
        }

        [Test]
        public void AStepWhoseFileIsNotSetIsOffAndSaysWhy()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            PlannedStep simulate = plan["simulate"];
            Assert.That(simulate.On, Is.False);
            Assert.That(simulate.Here, Is.False);
            Assert.That(simulate.State, Is.EqualTo(StepState.Off));
            Assert.That(simulate.Off, Is.EqualTo("Off while {generation} is not set."), "what it needs, by its name");
            Assert.That(simulate.StateSaid, Is.EqualTo(simulate.Off));
            Assert.That(plan.Running, Has.None.SameAs(simulate));
            Assert.That(plan.Simulator, Is.Null);

            // in the experiment's own words, when it has them
            declared.Steps[0].OffWhy = "Off: no file of generated events.";
            Assert.That(Pipeline.Plan(declared)["simulate"].Off, Is.EqualTo("Off: no file of generated events."));

            // a file chosen: on, and run here
            PipelineStandIn.Set(declared, "generation", PipelineStandIn.Generation(project));
            plan = Pipeline.Plan(declared);
            Assert.That(plan["simulate"].On, Is.True);
            Assert.That(plan["simulate"].Here, Is.True);
            Assert.That(plan["simulate"].Off, Is.Null);
            Assert.That(plan.Simulator, Is.SameAs(plan["simulate"]));

            // what counts as set: a value that is not empty; a count or a number above 0
            Assert.That(Pipeline.IsSet(new CommandVariable { Value = " ", Type = VariableType.File }), Is.False);
            Assert.That(Pipeline.IsSet(new CommandVariable { Value = "0", Type = VariableType.Count }), Is.False);
            Assert.That(Pipeline.IsSet(new CommandVariable { Value = "3", Type = VariableType.Count }), Is.True);
            Assert.That(Pipeline.IsSet(new CommandVariable { Value = "0.5", Type = VariableType.Number }), Is.True);
            Assert.That(Pipeline.IsSet(new CommandVariable { Value = "-a", Type = VariableType.ShellText }), Is.True);
            Assert.That(Pipeline.IsSet(null), Is.False);
        }

        [Test]
        public void AStepThatIsOffPassesItsFileOnByItsName()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "noise", string.Empty);
            Pipeline plan = Pipeline.Plan(declared);
            PlannedStep mix = plan["mix"], reconstruct = plan["reconstruct"];
            string input = PipelineStandIn.Input(project);
            Assert.That(mix.On, Is.False);
            Assert.That(plan.Value("mixed"), Is.EqualTo(input), "the file it would make is the one it reads");
            Assert.That(reconstruct.Line, Does.Contain("{mixed}"), "the line as written");
            Assert.That(reconstruct.Template, Does.Contain("{input}").And.Not.Contain("{mixed}"), "read under the name passed on");
            Assert.That(reconstruct.Command.Line, Does.EndWith(" " + CommandTemplate.Quote(input)));
            Assert.That(reconstruct.Reads["mixed"], Is.EqualTo(input));
            Assert.That(reconstruct.Fingerprint, Is.EqualTo(StepRecord.Fingerprint(reconstruct.Line)),
                "a name passed on is not another line: its records keep the line as written");
            Assert.That(plan.Cannot, Is.Null);

            // with the noise, Mix makes the file under its own name
            PipelineStandIn.Set(declared, "noise", PipelineStandIn.Noise(project));
            plan = Pipeline.Plan(declared);
            Assert.That(plan["reconstruct"].Template, Is.EqualTo(plan["reconstruct"].Line));
            Assert.That(plan.Value("mixed"), Is.EqualTo(Path.Combine(plan.Folder, plan.Name + ".mixed.root")));
            Assert.That(plan["reconstruct"].Fingerprint, Is.EqualTo(reconstruct.Fingerprint));
        }

        [Test]
        public void TheStepsOfTheCommandJoinedAreTheCommandOfBefore()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            EventDisplayCommand joined = plan.Command();
            PlannedStep mix = plan["mix"], reconstruct = plan["reconstruct"];
            Assert.That(joined.Template, Is.EqualTo(Pipeline.CommandOf(declared.Steps, name => Pipeline.IsSet(PipelineStandIn.Row(declared, name)))),
                "the experiment's one command, as it was");
            Assert.That(joined.Template, Is.EqualTo(mix.Line + " && \\\n" + reconstruct.Line));
            Assert.That(joined.Problem, Is.Null);
            Assert.That(joined.Line, Is.EqualTo(mix.Command.Line + " && \\\n" + reconstruct.Command.Line));
            Assert.That(joined.Output, Is.EqualTo(plan.Value("output")));
            Assert.That(joined.WorkingDirectory, Is.EqualTo(plan.WorkingFolder));

            // the spans of each line, moved to where they stand in the whole
            int moved = mix.Command.Line.Length + " && \\\n".Length;
            var expected = new List<CommandSpan>(mix.Command.Filled);
            foreach (CommandSpan span in reconstruct.Command.Filled) expected.Add(new CommandSpan(span.Start + moved, span.Length, span.Name));
            Assert.That(joined.Filled.Select(one => one.ToString()), Is.EqualTo(expected.Select(one => one.ToString())));
            CommandSpan output = joined.Filled.Last(one => one.Name == "output");
            Assert.That(joined.Line.Substring(output.Start, output.Length), Is.EqualTo(CommandTemplate.Quote(plan.Value("output"))));

            // without the noise, the command of before is Reconstruct's line alone, reading the simulation
            PipelineStandIn.Set(declared, "noise", string.Empty);
            plan = Pipeline.Plan(declared);
            Assert.That(plan.Command().Template, Is.EqualTo(Pipeline.CommandOf(declared.Steps, name => Pipeline.IsSet(PipelineStandIn.Row(declared, name)))));
            Assert.That(plan.Command().Template, Is.EqualTo(plan["reconstruct"].Template));
        }

        [Test]
        public void AStepTheUserSwitchedOffIsOffButOneThatCannotBeSwitchedIsNot()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            declared.Kept = new[] { new StepKept { Id = "mix", Off = true }, new StepKept { Id = "reconstruct", Off = true } };
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan["mix"].On, Is.False);
            Assert.That(plan["mix"].SwitchedOff, Is.True);
            Assert.That(plan["mix"].Off, Is.EqualTo("Switched off."));
            Assert.That(plan.Value("mixed"), Is.EqualTo(plan.Value("input")), "switched off, it passes its file on all the same");
            Assert.That(plan["reconstruct"].On, Is.True, "a step that cannot be switched stays on");
            Assert.That(plan["reconstruct"].SwitchedOff, Is.False);
            Assert.That(plan.Running.Select(one => one.Step.Id), Is.EqualTo(new[] { "reconstruct" }));
            Assert.That(new StepKept { Id = "reconstruct", Off = true }.KeepsNothing(declared.Steps[2]), Is.True, "so nothing of it is kept");
            Assert.That(new StepKept { Id = "mix", Off = true }.KeepsNothing(declared.Steps[1]), Is.False);
        }

        [Test]
        public void MadeFilesAreNamedAfterTheRunsSourceAndNeverOverwriteAChosenFile()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            string folder = Path.Combine(project, "var", "data", "reconstruction");
            Assert.That(plan.Name, Is.EqualTo("events"), "named after the file read first, events.root");
            Assert.That(plan.Folder, Is.EqualTo(folder));
            Assert.That(plan.Records, Is.EqualTo(Path.Combine(folder, "events.pipeline")));
            Assert.That(plan["mix"].RecordFile, Is.EqualTo(Path.Combine(folder, "events.pipeline", "mix.state")));
            Assert.That(plan["mix"].LogFile, Is.EqualTo(Path.Combine(folder, "events.pipeline", "mix.log")));
            Assert.That(plan.Value("mixed"), Is.EqualTo(Path.Combine(folder, "events.mixed.root")));
            Assert.That(plan.Value("output"), Is.EqualTo(Path.Combine(folder, "events.reconstructed.root")));
            Assert.That(plan.Value("segmented"), Is.EqualTo(Path.Combine(folder, "events.segmented.root")), "where it would be: the lines still fill");

            // simulated here from a file of generated events: named after it, and the simulation the user chose is left alone
            string chosen = PipelineStandIn.Input(project);
            declared.Chosen = new[] { "input" };
            PipelineStandIn.Set(declared, "generation", PipelineStandIn.Generation(project));
            plan = Pipeline.Plan(declared);
            Assert.That(plan.Name, Is.EqualTo("collisions"));
            Assert.That(plan.Value("input"), Is.EqualTo(Path.Combine(folder, "collisions.simulated.root")));
            Assert.That(plan.Declared("input"), Is.EqualTo(chosen), "the file chosen is still the declared one");
            Assert.That(plan["simulate"].Writes["input"], Is.Not.EqualTo(chosen), "a file the user chose is never written");

            // a step elsewhere: the file chosen for it is the one read back; none chosen, the one it would make
            declared.Steps[3].Line = "delta -i {mixed} -o {segmented}";
            PipelineStandIn.Set(declared, "segmented", "/elsewhere/frames.segmented.root");
            Assert.That(Pipeline.Plan(declared).Value("segmented"), Is.EqualTo(Path.Combine(folder, "collisions.segmented.root")));
            declared.Chosen = new[] { "input", "segmented" };
            Assert.That(Pipeline.Plan(declared).Value("segmented"), Is.EqualTo("/elsewhere/frames.segmented.root"));

            // a run of its own name and place; a file the run gives stays the run's
            var run = new PipelineRun { Name = "run7", Folder = Path.Combine(project, "var", "other") };
            run.Given["output"] = Path.Combine(project, "var", "given.root");
            plan = Pipeline.Plan(declared, run);
            Assert.That(plan.Value("mixed"), Is.EqualTo(Path.Combine(project, "var", "other", "run7.mixed.root")));
            Assert.That(plan.Value("output"), Is.EqualTo(Path.Combine(project, "var", "given.root")));
            Assert.That(plan.Records, Is.EqualTo(Path.Combine(project, "var", "other", "run7.pipeline")));
        }

        [Test]
        public void NamesLoseTheEndingsTheDisplayDeclares()
        {
            string[] endings = { ".root", ".sim.root" };
            Assert.That(Pipeline.NameOf("/data/pions.sim.root", endings), Is.EqualTo("pions"), "the longest ending it has");
            Assert.That(Pipeline.NameOf("/data/pions.root", endings), Is.EqualTo("pions"));
            Assert.That(Pipeline.NameOf("/data/PIONS.SIM.ROOT", endings), Is.EqualTo("PIONS"), "case aside");
            Assert.That(Pipeline.NameOf("/data/pions.hepmc", endings), Is.EqualTo("pions.hepmc"), "none of the display's: the whole name");
            Assert.That(Pipeline.NameOf(string.Empty, endings), Is.Empty);
            Assert.That(Pipeline.NameOf("/data/pions.sim.root", null), Is.EqualTo("pions.sim.root"));

            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "input", Path.Combine(project, "var", "data", "sim", "pions.sim.root"));
            declared.Endings = endings;
            Assert.That(Pipeline.Plan(declared).Name, Is.EqualTo("pions"));
            declared.Endings = new[] { ".root" };
            Assert.That(Pipeline.Plan(declared).Name, Is.EqualTo("pions.sim"));
            // a run's own name wins
            Assert.That(Pipeline.Plan(declared, new PipelineRun { Name = "mine" }).Name, Is.EqualTo("mine"));
        }

        [Test]
        public void AStepElsewhereIsNeverRunHereButItsLineIsFilledForCopy()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            declared.Steps[3].Line = "delta -i {mixed} -o {segmented}";
            Pipeline plan = Pipeline.Plan(declared);
            PlannedStep segment = plan["segment"];
            Assert.That(segment.On, Is.True);
            Assert.That(segment.Here, Is.False);
            Assert.That(plan.Running, Has.None.SameAs(segment));
            Assert.That(segment.Off, Is.EqualTo("Runs on the cluster, not here."));
            Assert.That(segment.State, Is.EqualTo(StepState.Elsewhere));
            Assert.That(segment.Cannot, Is.Null, "nothing stops it here: it does not run here");
            Assert.That(segment.Command.Line,
                Is.EqualTo("delta -i " + CommandTemplate.Quote(plan.Value("mixed")) + " -o " + CommandTemplate.Quote(plan.Value("segmented"))),
                "filled in, to copy");
            Assert.That(plan.Command().Line, Does.Not.Contain("delta"), "the command joins the steps run here only");
            // its file, made elsewhere, read once it is back: Read result reads it
            Assert.That(plan["reconstruct"].Warning, Is.Null);
        }

        [Test]
        public void AStepWithoutALineIsOffAndSaysWhatItNeeds()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            PlannedStep segment = plan["segment"];
            Assert.That(segment.On, Is.False);
            Assert.That(segment.State, Is.EqualTo(StepState.NoLine));
            Assert.That(segment.Off, Is.EqualTo("Its program is not known yet."), "the experiment's hint");
            Assert.That(segment.StateSaid, Is.EqualTo("No line yet."));
            Assert.That(segment.Line, Is.Null);
            Assert.That(segment.Command.Line, Is.Null);
            Assert.That(segment.Command.Problem, Is.EqualTo(segment.Off));
            Assert.That(segment.Fingerprint, Is.EqualTo(StepRecord.NoLine));

            declared.Steps[3].LineHint = null;
            Assert.That(Pipeline.Plan(declared)["segment"].Off, Is.EqualTo("No line yet."));

            // a line of the user's turns it on
            declared.Kept = new[] { new StepKept { Id = "segment", Line = "delta -i {mixed} -o {segmented}" } };
            plan = Pipeline.Plan(declared);
            Assert.That(plan["segment"].On, Is.True);
            Assert.That(plan["segment"].Yours, Is.True);
            Assert.That(plan["segment"].Line, Is.EqualTo("delta -i {mixed} -o {segmented}"));
        }

        [Test]
        public void YourCommandTakesThePlaceOfTheStepsOfTheCommandOnly()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            declared.YourCommand = "omega -n {events} --in {input} --noise {noise} -o {output}";
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan.Steps.Select(one => one.Step.Id), Is.EqualTo(new[] { "simulate", Pipeline.CommandId, "segment" }),
                "Mix and Reconstruct, the steps of the command, are replaced; the others stay");
            PlannedStep yours = plan[Pipeline.CommandId];
            Assert.That(yours.Yours, Is.True);
            Assert.That(yours.Step.Title, Is.EqualTo("Your command"));
            Assert.That(yours.Step.Program, Is.EqualTo("omega"));
            Assert.That(yours.Step.CanSwitch, Is.False);
            Assert.That(yours.Step.Reads, Is.EquivalentTo(new[] { "input", "noise" }), "what the steps it replaces read and none of them writes");
            Assert.That(yours.Step.Writes.First, Is.EqualTo("output"), "what the last of them writes");
            Assert.That(yours.MayWrite.Select(one => one.Key), Is.EqualTo(new[] { "mixed" }), "Mix's file, where Mix wrote it");
            Assert.That(plan.Value("mixed"), Is.EqualTo(Path.Combine(plan.Folder, plan.Name + ".mixed.root")));
            Assert.That(PipelineStandIn.Row(plan, "mixed").MadeBy, Is.EqualTo(Pipeline.CommandId));
            Assert.That(plan.Command().Template, Is.EqualTo(declared.YourCommand), "the same line as before steps");
            Assert.That(plan.Command().Problem, Is.Null);

            // a display that declares no steps: its one step, Reconstruct, and the user's command in its place
            var none = new PipelineDeclaration
            {
                Project = project,
                Steps = new[] { Pipeline.OneStep("rho {input} {output}", null, null) },
                Variables = new[] { CommandVariable.Computed("input", PipelineStandIn.Input(project), "The event file.") },
            };
            Assert.That(Pipeline.Plan(none).Steps.Single().Step.Title, Is.EqualTo("Reconstruct"));
            Assert.That(Pipeline.Plan(none).Steps.Single().Yours, Is.False);
            none.YourCommand = "sigma {input} {output}";
            plan = Pipeline.Plan(none);
            Assert.That(plan.Steps.Single().Step.Title, Is.EqualTo("Reconstruct"), "it is still the display's one step");
            Assert.That(plan.Steps.Single().Yours, Is.True);
            Assert.That(plan.Command().Template, Is.EqualTo("sigma {input} {output}"));
        }

        [Test]
        public void AVariableSaysWhichStepsUseItAndWhichMakesIt()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            CommandVariable events = PipelineStandIn.Row(plan, "events");
            Assert.That(events.UsedBy, Is.EqualTo(new[] { "simulate", "mix", "reconstruct" }), "in the steps' order");
            Assert.That(plan.UsedSaid(events), Is.EqualTo("Used by Mix and Reconstruct."), "the steps on that use it");
            Assert.That(events.Used, Is.True);

            CommandVariable mixed = PipelineStandIn.Row(plan, "mixed");
            Assert.That(mixed.MadeBy, Is.EqualTo("mix"));
            Assert.That(plan.UsedSaid(mixed), Is.EqualTo("Used by Mix and Reconstruct. Made by Mix (beta)."));
            Assert.That(mixed.From, Is.EqualTo("Made by Mix (beta): the simulation with the noise laid over it. Its full path."));
            Assert.That(mixed.Kind, Is.EqualTo(CommandVariableKind.Computed));

            // a name in a shell text is used by the line that uses the text
            Assert.That(PipelineStandIn.Row(plan, "tag").UsedBy, Is.EqualTo(new[] { "reconstruct" }));

            // what turns a step that is off on: used, and said so
            CommandVariable generation = PipelineStandIn.Row(plan, "generation");
            Assert.That(generation.Used, Is.True);
            Assert.That(plan.UsedSaid(generation), Is.EqualTo("Used by Simulate, which is off until it is set."));
            Assert.That(PipelineStandIn.Row(plan, "frame").Used, Is.True);
            // only steps that are off use it, and it turns none on: not used
            PipelineStandIn.Set(declared, "noise", string.Empty);
            plan = Pipeline.Plan(declared);
            Assert.That(PipelineStandIn.Row(plan, "frame").Used, Is.False);
            Assert.That(plan.UsedSaid(PipelineStandIn.Row(plan, "frame")), Is.EqualTo("Not used: Mix is off."));
            Assert.That(plan.UsedSaid(PipelineStandIn.Row(plan, "segmented")), Is.EqualTo("Made by Segment."));
        }

        [Test]
        public void WhatTurnsAStepOnStaysUsedWhileTheStepWaitsForIt()
        {
            // as an experiment's count of noise events: 0, no noise, and the step that lays it over is off
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStep mix = declared.Steps[1];
            mix.Line = CommandTemplate.Continued("beta", new[] { "-n {events}", "-d {frame}", "--signal {input}", "--noise {noise}", "--noise-events {noise_events}", "-o {mixed}" });
            mix.OnlyWith.Add("noise_events");
            var count = new CommandVariable { Name = "noise_events", Value = "0", Kind = CommandVariableKind.Setting, Type = VariableType.Count, Label = "Noise events" };
            declared.Variables = new List<CommandVariable>(declared.Variables) { count };
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan["mix"].On, Is.False);
            Assert.That(plan["mix"].Waits, Is.True, "off only for want of what it needs");
            CommandVariable events = PipelineStandIn.Row(plan, "noise_events");
            Assert.That(events.Used, Is.True, "what turns Mix on stays one to set: a setting greyed at 0 could never be set again");
            Assert.That(plan.UsedSaid(events), Is.EqualTo("Used by Mix, which is off until it is above 0."));
            Assert.That(PipelineStandIn.Row(plan, "noise").Used, Is.True, "the file it needs too");
            Assert.That(plan.UsedSaid(PipelineStandIn.Row(plan, "noise")), Is.EqualTo("Used by Mix, which is off until {noise_events} is above 0."));
            Assert.That(PipelineStandIn.Row(plan, "frame").Used, Is.False, "only Mix uses it, and it does not turn Mix on");
            Assert.That(plan.UsedSaid(PipelineStandIn.Row(plan, "frame")), Is.EqualTo("Not used: Mix is off."));

            // above 0: Mix is on
            PipelineStandIn.Set(declared, "noise_events", "4");
            plan = Pipeline.Plan(declared);
            Assert.That((plan["mix"].On, plan["mix"].Waits), Is.EqualTo((true, false)));
            Assert.That(plan.UsedSaid(PipelineStandIn.Row(plan, "noise_events")), Is.EqualTo("Used by Mix."));

            // switched off by the user: it no longer turns Mix on, so nothing of Mix's is used
            PipelineStandIn.Set(declared, "noise_events", "0");
            declared.Kept = new[] { new StepKept { Id = "mix", Off = true } };
            plan = Pipeline.Plan(declared);
            Assert.That(plan["mix"].Waits, Is.False);
            Assert.That(PipelineStandIn.Row(plan, "noise_events").Used, Is.False);
            Assert.That(plan.UsedSaid(PipelineStandIn.Row(plan, "noise_events")), Is.EqualTo("Not used: Mix is off."));
        }

        [Test]
        public void AStepThatIsOffWritesWhereItWouldMakeItsFileNeverOverTheOneItPassesOn()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            declared.Chosen = new[] { "input", "noise" };
            declared.Kept = new[] { new StepKept { Id = "mix", Off = true } };
            Pipeline plan = Pipeline.Plan(declared);
            string input = PipelineStandIn.Input(project), made = Path.Combine(plan.Folder, "events.mixed.root");
            PlannedStep mix = plan["mix"];
            Assert.That(plan.Value("mixed"), Is.EqualTo(input), "the steps after it read the simulation");
            Assert.That(plan["reconstruct"].Reads["mixed"], Is.EqualTo(input));
            Assert.That(plan["reconstruct"].Command.Line, Does.EndWith(" " + CommandTemplate.Quote(input)));
            Assert.That(mix.Writes["mixed"], Is.EqualTo(made), "its own line makes its file where it would make it");
            Assert.That(mix.Command.Output, Is.EqualTo(made));
            Assert.That(mix.Command.Line, Does.Contain("--signal " + CommandTemplate.Quote(input)).And.EndWith("-o " + CommandTemplate.Quote(made)));
            Assert.That(mix.AsItRuns, Does.EndWith("-o " + CommandTemplate.Quote(made)));
            Assert.That(PipelineStandIn.Row(plan, "mixed").Value, Is.EqualTo(input), "the table keeps what the steps after it read");

            // copied as it runs and run all the same: the simulation chosen stays as it was
            if (File.Exists("/bin/sh"))
            {
                string bin = PipelineStandIn.Programs(project, PipelineStandIn.Program, "beta");
                Directory.CreateDirectory(plan.WorkingFolder);
                var ran = PipelineStandIn.Run("/bin/sh", project, bin, null, "-c", mix.AsItRuns);
                Assert.That(ran.Exit, Is.EqualTo(0), ran.Error);
                Assert.That(File.ReadAllText(input), Is.EqualTo("the events\n"));
                Assert.That(File.ReadAllText(made), Is.EqualTo("made by beta\n"));
            }

            // Simulate switched off, a file of generated events chosen: its line writes beside the others, never over the
            // simulation chosen, which the steps after it read
            PipelineStandIn.Set(declared, "generation", PipelineStandIn.Generation(project));
            declared.Chosen = new[] { "input", "noise", "generation" };
            declared.Kept = new[] { new StepKept { Id = "simulate", Off = true } };
            plan = Pipeline.Plan(declared);
            string simulated = Path.Combine(plan.Folder, plan.Name + ".simulated.root");
            Assert.That(plan.Value("input"), Is.EqualTo(input));
            Assert.That(plan["simulate"].Writes["input"], Is.EqualTo(simulated));
            Assert.That(plan["simulate"].Command.Line, Does.Contain("-o " + CommandTemplate.Quote(simulated)).And.Not.Contain(CommandTemplate.Quote(input)));
            Assert.That(plan["mix"].Reads["input"], Is.EqualTo(input), "Mix reads the simulation chosen");

            // off for want of what it needs (no noise): the same
            PipelineStandIn.Set(declared, "noise", string.Empty);
            declared.Kept = null;
            plan = Pipeline.Plan(declared);
            Assert.That(plan["mix"].Waits, Is.True);
            Assert.That(plan["mix"].Writes["mixed"], Is.EqualTo(Path.Combine(plan.Folder, plan.Name + ".mixed.root")));
            Assert.That(plan.Value("mixed"), Is.EqualTo(plan.Value("input")));
        }

        [Test]
        public void AFileNothingAfterReadsIsSaid()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Assert.That(Pipeline.Plan(declared)["mix"].Warning, Is.Null, "Reconstruct reads {mixed}");

            // Reconstruct's line reading the simulation itself: Mix runs for nothing, and that is said
            declared.Kept = new[] { new StepKept { Id = "reconstruct", Line = "gamma -n {events} -o {output} {input}" } };
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan["mix"].Here, Is.True);
            Assert.That(plan["reconstruct"].Step.Reads, Is.EqualTo(new[] { "mixed" }), "what it declares it reads");
            Assert.That(plan["reconstruct"].Reads.Keys, Is.Empty, "what its line reads of it");
            Assert.That(plan["mix"].Warning, Is.EqualTo("Mix writes {mixed}, which nothing after it reads."));
            Assert.That(plan.Cannot, Is.Null, "said, never in the way");

            // read through a shell text of the line: read
            declared.Kept = new[] { new StepKept { Id = "reconstruct", Line = "gamma {options} -o {output} {input}" } };
            PipelineStandIn.Set(declared, "options", "--also {mixed}");
            Assert.That(Pipeline.Plan(declared)["mix"].Warning, Is.Null);
        }

        [Test]
        public void AFileNotThereIsNamedAsTheLineReadsIt()
        {
            // no noise: Mix is off and passes the simulation on, which Reconstruct's line reads as {input}
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            PipelineStandIn.Set(declared, "noise", string.Empty);
            File.Delete(PipelineStandIn.Input(project));
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan["reconstruct"].Template, Does.EndWith("{input}"));
            Assert.That(plan["reconstruct"].Cannot, Is.EqualTo("Reconstruct needs {input}: var/data/sim/events.root is not there."));
            Assert.That(plan.Cannot, Is.EqualTo(plan["reconstruct"].Cannot));
        }

        [Test]
        public void ARelativePathOfTheProjectInALineIsSaidToBeReadWhereTheStepRuns()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            File.WriteAllText(Path.Combine(project, "a.xml"), "<a/>\n");
            Directory.CreateDirectory(Path.Combine(project, "config"));
            File.WriteAllText(Path.Combine(project, "config", "b.xml"), "<b/>\n");
            PipelineStandIn.Set(declared, "options", "-Pxml_files=a.xml -x 1");
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan.WorkingFolder, Is.EqualTo(plan.Records));
            Assert.That(plan["reconstruct"].Warning,
                Is.EqualTo("a.xml is read from var/data/reconstruction/events.pipeline, where the step runs, not from the project's folder: write {project}/a.xml."));
            Assert.That(plan.Cannot, Is.Null, "said, never in the way");

            // a word of its own, in quotes, after ./
            PipelineStandIn.Set(declared, "options", "--geometry './config/b.xml'");
            Assert.That(Pipeline.Plan(declared)["reconstruct"].Warning, Does.StartWith("config/b.xml is read from ").And.EndWith(": write {project}/config/b.xml."));

            // written from {project}: whole, nothing said; a path that is not the project's, or is there too, nothing either
            PipelineStandIn.Set(declared, "options", "-Pxml_files={project}/a.xml -x 1.5 --name run.v2");
            Assert.That(Pipeline.Plan(declared)["reconstruct"].Warning, Is.Null);
            PipelineStandIn.Set(declared, "options", "-Pxml_files=a.xml");
            Directory.CreateDirectory(plan.WorkingFolder);
            File.WriteAllText(Path.Combine(plan.WorkingFolder, "a.xml"), "<a/>\n");
            Assert.That(Pipeline.Plan(declared)["reconstruct"].Warning, Is.Null);

            // the rows say where a relative path is read from
            Assert.That(PipelineStandIn.Row(plan, "options").From,
                Does.EndWith("A relative path in it is read from var/data/reconstruction/events.pipeline, where the steps run: write {project}/… for a file of the project."));
            Assert.That(PipelineStandIn.Row(plan, "project").From, Does.StartWith("The project's folder. Each step runs in var/data/reconstruction/events.pipeline:"));
            Assert.That(PipelineStandIn.Row(plan, "events").From, Does.Not.Contain("relative"));
        }

        [Test]
        public void AStepTheEditorStoppedSaysWhy()
        {
            Pipeline plan = Pipeline.Plan(PipelineStandIn.Declaration(project));
            PlannedStep mix = plan["mix"];
            var started = DateTime.UtcNow.AddMinutes(-1);
            StepRecord stopped = StepRecord.Of(mix, StepRecord.Stopped, started, 2, null, project);
            stopped.Why = StepRecord.WhyReload;
            stopped.Write(mix.RecordFile);
            Assert.That(File.ReadAllLines(mix.RecordFile), Does.Contain("why=reload"));
            StepRecord read = StepRecord.Read(mix.RecordFile);
            Assert.That(read.Why, Is.EqualTo(StepRecord.WhyReload));
            PlannedStep now = Pipeline.Plan(PipelineStandIn.Declaration(project))["mix"];
            Assert.That(now.State, Is.EqualTo(StepState.Stopped));
            Assert.That(now.StateSaid, Does.StartWith("Stopped by a script reload after 2 s at ").And.EndWith(" (here)."));

            stopped.Why = StepRecord.WhyQuit;
            stopped.Write(mix.RecordFile);
            Assert.That(Pipeline.Plan(PipelineStandIn.Declaration(project))["mix"].StateSaid, Does.StartWith("Stopped as the editor closed after 2 s at "));

            // a Stop of the user's says no why, and reads as before
            stopped.Why = null;
            stopped.Write(mix.RecordFile);
            Assert.That(File.ReadAllText(mix.RecordFile), Does.Not.Contain("why="));
            Assert.That(StepRecord.Read(mix.RecordFile).Why, Is.Null);
            Assert.That(Pipeline.Plan(PipelineStandIn.Declaration(project))["mix"].StateSaid, Does.StartWith("Stopped after 2 s at ").And.EndWith(" (here)."));
        }

        [Test]
        public void AStepCannotRunWithoutWhatItReadsUnlessAStepBeforeMakesItOrTheRunGivesIt()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            string input = PipelineStandIn.Input(project);
            File.Delete(input);
            Pipeline plan = Pipeline.Plan(declared);
            Assert.That(plan["mix"].Cannot, Is.EqualTo("Mix needs {input}: var/data/sim/events.root is not there."));
            Assert.That(plan.Cannot, Is.EqualTo(plan["mix"].Cannot));

            // there: Mix can run, and Reconstruct reads what Mix makes before it
            File.WriteAllText(input, "the events\n");
            plan = Pipeline.Plan(declared);
            Assert.That(File.Exists(plan.Value("mixed")), Is.False);
            Assert.That(plan["reconstruct"].Cannot, Is.Null, "Mix makes it before");
            Assert.That(plan.Cannot, Is.Null);

            // given by the run: made before it runs
            File.Delete(input);
            var run = new PipelineRun();
            run.Given["input"] = Path.Combine(project, "var", "fired", "one.root");
            Assert.That(Pipeline.Plan(declared, run).Cannot, Is.Null);

            // a value its line needs, not set: said with the step
            File.WriteAllText(input, "the events\n");
            PipelineStandIn.Set(declared, "frame", string.Empty);
            plan = Pipeline.Plan(declared);
            Assert.That(plan["mix"].Cannot, Does.StartWith("{frame} has no value"));
            Assert.That(plan.Cannot, Does.StartWith("Mix: {frame} has no value"));
            Assert.That(plan.Command().Problem, Does.StartWith("Mix: {frame} has no value"), "said with its step, as several run");

            // nothing on here
            declared.Kept = new[] { new StepKept { Id = "mix", Off = true } };
            declared.Steps[2].Place = StepPlace.Elsewhere;
            Assert.That(Pipeline.Plan(declared).Cannot, Is.EqualTo("Nothing runs here: Reconstruct runs elsewhere."));
        }

        [Test]
        public void AFiredRunGivesTheSimulatorItsGenerationAndLeavesElsewhereOut()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            declared.Steps[3].Line = "delta -i {mixed} -o {segmented}";
            string fired = Path.Combine(project, "var", "fired");
            var run = new PipelineRun { HereOnly = true, Folder = fired, Events = 1 };
            run.Given["generation"] = Path.Combine(fired, "gun.root");
            Pipeline plan = Pipeline.Plan(declared, run);
            Assert.That(plan.Simulator, Is.SameAs(plan["simulate"]));
            Assert.That(plan["simulate"].Here, Is.True);
            Assert.That(plan.Name, Is.EqualTo("gun"));
            Assert.That(plan.Value("events"), Is.EqualTo("1"));
            Assert.That(plan.Value("input"), Is.EqualTo(Path.Combine(fired, "gun.simulated.root")));
            Assert.That(plan["segment"].On, Is.False);
            Assert.That(plan["segment"].Off, Is.EqualTo("Left out: an event's steps run here only."));
            Assert.That(plan.Running.Select(one => one.Step.Id), Is.EqualTo(new[] { "simulate", "mix", "reconstruct" }));
            Assert.That(plan.Cannot, Is.Null, "the generation is the run's, the simulation Simulate's");
            Assert.That(plan.Command().Output, Is.EqualTo(Path.Combine(fired, "gun.reconstructed.root")));
            // the same display's own plan keeps the step elsewhere on
            Assert.That(Pipeline.Plan(declared)["segment"].On, Is.True);
        }

        [Test]
        public void TheRunnersLineHoldsTheStepsLineAsOneWord()
        {
            if (!File.Exists("/bin/sh")) Assert.Ignore("POSIX shells only.");
            string bin = PipelineStandIn.Programs(project, PipelineStandIn.WordsProgram, "words");
            var values = new Dictionary<string, string>
            {
                ["input"] = Path.Combine(project, "var", "data", "sim", "it's a file.root"),
                ["project"] = project,
            };
            string line = CommandTemplate.Expand("words --in {input} --label \"run in {project}\" 'x  y' $((1+1))", values, out string problem);
            Assert.That(problem, Is.Null);
            string folder = Path.Combine(project, "var", "work here");
            Directory.CreateDirectory(folder);
            string expected = "<--in><" + values["input"] + "><--label><run in " + project + "><x  y><2>|" + folder + "|";
            Assert.That(PipelineStandIn.Run("/bin/sh", project, bin, null, "-c", "cd " + CommandTemplate.Quote(folder) + " && " + line).Out.Trim(),
                Is.EqualTo(expected), "the line itself");

            // within each shell's -c, Set up first, in the working folder: the same words
            foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
            {
                if (!File.Exists(shell)) continue;
                string wrapped = Pipeline.Wrap(line, folder, "export STANDIN_SETUP=yes", shell + " -c {line}", values, out problem);
                Assert.That(problem, Is.Null, shell);
                var ran = PipelineStandIn.Run("/bin/sh", project, bin, null, "-c", wrapped);
                Assert.That(ran.Exit, Is.EqualTo(0), shell + ": " + ran.Error);
                Assert.That(ran.Out.Trim(), Is.EqualTo(expected + "yes"), shell);
            }

            // Run in's own variables: a folder with spaces is one word
            string through = Pipeline.Wrap("words \"$STANDIN_PROJECT\"", null, null, "env STANDIN_PROJECT={project} /bin/sh -c {line}", values, out problem);
            Assert.That(problem, Is.Null);
            Assert.That(PipelineStandIn.Run("/bin/sh", project, bin, null, "-c", through).Out, Does.StartWith("<" + project + ">|"));

            // Set up stops at its first failure, before the line runs
            string failing = Pipeline.Wrap(line, folder, "false\nexport STANDIN_SETUP=late", "/bin/sh -c {line}", values, out problem);
            var stopped = PipelineStandIn.Run("/bin/sh", project, bin, null, "-c", failing);
            Assert.That(stopped.Exit, Is.Not.EqualTo(0));
            Assert.That(stopped.Out, Is.Empty, "the line never ran");

            // Run in without {line} cannot run a step; an empty one is the text itself
            Assert.That(Pipeline.Wrap(line, folder, null, "/bin/sh -c", values, out problem), Is.Null);
            Assert.That(problem, Is.EqualTo("Run in needs {line}: where each step's line goes."));
            Assert.That(Pipeline.Wrap(line, folder, null, "/bin/sh -c {nothing} {line}", values, out problem), Is.Null);
            Assert.That(problem, Does.StartWith("Run in: {nothing}"));
            Assert.That(Pipeline.Wrap(line, null, null, string.Empty, values, out problem), Is.EqualTo(line));
            Assert.That(Pipeline.Wrap(line, folder, " ", " ", values, out problem), Is.EqualTo("cd " + CommandTemplate.Quote(folder) + " && " + line));
            Assert.That(Pipeline.Wrap(" ", folder, null, null, values, out problem), Is.Null);
            Assert.That(problem, Is.EqualTo("There is no line."));
        }

        [Test]
        public void ARecordIsReadAsItWasWritten()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            PlannedStep reconstruct = plan["reconstruct"];
            var started = new DateTime(2026, 12, 11, 22, 15, 3, DateTimeKind.Utc);
            StepRecord.Of(reconstruct, StepRecord.Done, started, 41.5, 0, project).Write(reconstruct.RecordFile);
            Assert.That(File.Exists(reconstruct.RecordFile + ".new"), Is.False, "written whole, then moved over");

            StepRecord read = StepRecord.Read(reconstruct.RecordFile);
            Assert.That(read.Step, Is.EqualTo("reconstruct"));
            Assert.That(read.State, Is.EqualTo(StepRecord.Done));
            Assert.That(read.Started, Is.EqualTo("2026-12-11T22:15:03Z"));
            Assert.That(read.Seconds, Is.EqualTo(41.5));
            Assert.That(read.Exit, Is.EqualTo(0));
            Assert.That(read.By, Is.EqualTo(StepRecord.ByRootView));
            Assert.That(read.Host, Is.EqualTo(StepRecord.ThisHost));
            Assert.That(read.Line, Is.EqualTo(reconstruct.Fingerprint));
            Assert.That(read.Files["mixed"], Is.EqualTo("var/data/reconstruction/events.mixed.root"), "from the project's folder");
            Assert.That(read.Files["output"], Is.EqualTo("var/data/reconstruction/events.reconstructed.root"));
            Assert.That(read.Values["options"], Is.EqualTo("-x 1 -y \"two words\" -t {tag}"), "a shell text as written");
            Assert.That(read.Values["tag"], Is.EqualTo("it's v1"));
            Assert.That(read.Values["events"], Is.EqualTo("3"));
            Assert.That(read.Values["project"], Is.EqualTo("."), "the project's folder itself");
            Assert.That(read.Values.ContainsKey("mixed"), Is.False, "a file is among the files");

            // written over itself; a text on several lines kept on one; a path outside the project as it is
            PipelineStandIn.Set(declared, "options", "-a 1\n-b 2");
            PipelineStandIn.Set(declared, "noise", "/elsewhere/noise.root");
            plan = Pipeline.Plan(declared);
            StepRecord.Of(plan["reconstruct"], StepRecord.Failed, started, 2, 3, project).Write(plan["reconstruct"].RecordFile);
            StepRecord.Of(plan["mix"], StepRecord.Stopped, started, 2, null, project).Write(plan["mix"].RecordFile);
            read = StepRecord.Read(plan["reconstruct"].RecordFile);
            Assert.That(read.State, Is.EqualTo(StepRecord.Failed));
            Assert.That(read.Exit, Is.EqualTo(3));
            Assert.That(read.Values["options"], Is.EqualTo("-a 1 -b 2"));
            Assert.That(StepRecord.Read(plan["mix"].RecordFile).Files["noise"], Is.EqualTo("/elsewhere/noise.root"));
            Assert.That(StepRecord.Read(plan["mix"].RecordFile).Exit, Is.Null, "stopped: no exit code");

            // none, or not a record
            Assert.That(StepRecord.Read(Path.Combine(project, "none.state")), Is.Null);
            File.WriteAllText(Path.Combine(project, "other.state"), "nothing here\n");
            Assert.That(StepRecord.Read(Path.Combine(project, "other.state")), Is.Null);

            // a plan reads a record once, when asked; forgotten, it is read again
            PlannedStep step = plan["reconstruct"];
            Assert.That(step.State, Is.EqualTo(StepState.Failed));
            StepRecord.Of(step, StepRecord.Done, started, 2, 0, project).Write(step.RecordFile);
            Assert.That(step.State, Is.EqualTo(StepState.Failed), "kept as it was read");
            step.ForgetRecord();
            Assert.That(step.State, Is.EqualTo(StepState.Done));

            Assert.That(StepRecord.Kept(Path.Combine(project, "var", "a.root"), project), Is.EqualTo("var/a.root"));
            Assert.That(StepRecord.Kept(project, project), Is.EqualTo("."));
            Assert.That(StepRecord.Kept("/data/a.root", project), Is.EqualTo("/data/a.root"));
            Assert.That(StepRecord.Duration(12), Is.EqualTo("12 s"));
            Assert.That(StepRecord.Duration(130), Is.EqualTo("2 min 10 s"));
            Assert.That(StepRecord.Duration(41 * 60 + 20), Is.EqualTo("41 min"));
            Assert.That(StepRecord.Duration(3900), Is.EqualTo("1 h 5 min"));
        }

        [Test]
        public void ARecordSaysWhatChangedSince()
        {
            PipelineDeclaration declared = PipelineStandIn.Declaration(project);
            Pipeline plan = Pipeline.Plan(declared);
            PlannedStep mix = plan["mix"];
            string input = PipelineStandIn.Input(project), mixed = plan.Value("mixed");
            Directory.CreateDirectory(Path.GetDirectoryName(mixed));
            File.WriteAllText(mixed, "made\n");
            File.SetLastWriteTimeUtc(input, DateTime.UtcNow.AddMinutes(-5));
            File.SetLastWriteTimeUtc(PipelineStandIn.Noise(project), DateTime.UtcNow.AddMinutes(-5));
            File.SetLastWriteTimeUtc(mixed, DateTime.UtcNow.AddMinutes(-1));
            StepRecord.Of(mix, StepRecord.Done, DateTime.UtcNow.AddMinutes(-1), 12, 0, project).Write(mix.RecordFile);

            PlannedStep now = Pipeline.Plan(declared)["mix"];
            Assert.That(now.ChangedSince, Is.Null, "nothing changed");
            Assert.That(now.State, Is.EqualTo(StepState.Done));
            Assert.That(now.StateSaid, Does.StartWith("Done in 12 s at ").And.EndWith(" (here)."));

            Assert.That(Pipeline.Plan(declared, new PipelineRun { Events = 10 })["mix"].ChangedSince, Is.EqualTo("events was 3, now 10."));

            string other = Path.Combine(project, "var", "data", "sim", "other noise.root");
            File.WriteAllText(other, "other noise\n");
            File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddMinutes(-5));
            PipelineStandIn.Set(declared, "noise", other);
            Assert.That(Pipeline.Plan(declared)["mix"].ChangedSince, Is.EqualTo("{noise} was var/data/sim/noise.root, now var/data/sim/other noise.root."));
            PipelineStandIn.Set(declared, "noise", PipelineStandIn.Noise(project));

            declared.Kept = new[] { new StepKept { Id = "mix", Line = "beta -n {events} --signal {input} --noise {noise} -o {mixed}" } };
            Assert.That(Pipeline.Plan(declared)["mix"].ChangedSince, Is.EqualTo("Its line changed since."));
            declared.Kept = new[] { new StepKept { Id = "mix", Line = "beta -n {events} -d {frame} --signal {input} --noise {noise} -o {mixed}" } };
            Assert.That(Pipeline.Plan(declared)["mix"].ChangedSince, Is.Null, "the same line laid out otherwise");
            declared.Kept = null;

            File.SetLastWriteTimeUtc(input, DateTime.UtcNow);
            Assert.That(Pipeline.Plan(declared)["mix"].ChangedSince, Is.EqualTo("events.root changed after it ran."));

            // running: left by RootView here while nothing runs, it was stopped; the runner running it, it runs
            StepRecord.Of(mix, StepRecord.Running, DateTime.UtcNow, 0, null, project).Write(mix.RecordFile);
            Assert.That(Pipeline.Plan(declared)["mix"].State, Is.EqualTo(StepState.Stopped));
            Assert.That(Pipeline.Plan(declared)["mix"].StateSaid, Is.EqualTo("Stopped: the editor closed or scripts reloaded while it ran."));
            Pipeline.RunningNow = file => file == mix.RecordFile;
            Assert.That(Pipeline.Plan(declared)["mix"].State, Is.EqualTo(StepState.Running));
            Assert.That(Pipeline.Plan(declared)["mix"].StateSaid, Does.StartWith("Running since "));
            Pipeline.RunningNow = null;

            // run by the script on another computer
            StepRecord there = StepRecord.Of(mix, StepRecord.Done, DateTime.UtcNow.AddHours(-1), 41 * 60, 0, project, StepRecord.ByScript);
            there.Host = "node12";
            there.Write(mix.RecordFile);
            Assert.That(Pipeline.Plan(declared)["mix"].StateSaid, Does.StartWith("Done on node12 in 41 min at ").And.EndWith(" (script)."));
            there.State = StepRecord.Failed;
            there.Exit = 2;
            there.Write(mix.RecordFile);
            Assert.That(Pipeline.Plan(declared)["mix"].StateSaid, Does.StartWith("Failed (exit 2) on node12 after 41 min at "));

            // where the steps run: the records' folder; in the project's Library when Unity would import what is left there
            Assert.That(plan.WorkingFolder, Is.EqualTo(plan.Records));
            Pipeline inAssets = Pipeline.Plan(declared, new PipelineRun { Folder = Path.Combine(project, "Assets", "Out") });
            Assert.That(inAssets.WorkingFolder, Is.EqualTo(Path.Combine(project, "Library", "RootView", "Pipeline", "events")));
            Assert.That(inAssets.WorkingFolderSaid,
                Is.EqualTo("Runs in Library/RootView/Pipeline/events, so the files a program leaves where it runs stay with the step's records."));
            Assert.That(inAssets["mix"].AsItRuns, Does.StartWith("cd " + CommandTemplate.Quote(inAssets.WorkingFolder) + " && beta"));
            Assert.That(inAssets["mix"].Command.WorkingDirectory, Is.EqualTo(inAssets.WorkingFolder));
        }
    }

    /// <summary>
    /// A pipeline of stand-in programs, for the tests of the pipeline and of its script: Simulate (alpha, with a file of
    /// generated events), Mix (beta, with a file of noise; off, its file is the simulation), Reconstruct (gamma), and
    /// Segment (elsewhere, no line yet). Each test's project is a folder of its own, with a space in its name.
    /// </summary>
    internal static class PipelineStandIn
    {
        /// <summary>
        /// A program of the experiment's, standing in: notes its name and arguments (| between them) in $ARGV_LOG and where it
        /// ran, with what Set up exported, in $ARGV_LOG.where; fails with 3 when its name is in $STUB_FAIL; writes the file
        /// after -o unless its name is in $STUB_SILENT.
        /// </summary>
        public const string Program = @"#!/bin/bash
name=$(basename ""$0"")
if [ -n ""$ARGV_LOG"" ]; then
  { printf '%s' ""$name""; for a in ""$@""; do printf '|%s' ""$a""; done; printf '\n'; } >> ""$ARGV_LOG""
  printf '%s|%s|%s\n' ""$name"" ""$(pwd)"" ""${STANDIN_SETUP:-}"" >> ""$ARGV_LOG.where""
fi
case "" $STUB_FAIL "" in *"" $name ""*) echo ""$name: failing on purpose"" >&2; exit 3;; esac
case "" $STUB_SILENT "" in *"" $name ""*) echo ""$name: writing nothing""; exit 0;; esac
prev=""""
for a in ""$@""; do
  case ""$prev"" in -o) echo ""made by $name"" > ""$a"";; esac
  prev=$a
done
echo ""$name ran""
";

        /// <summary>A program that says its arguments, each in &lt;…&gt;, then where it ran and what Set up exported.</summary>
        public const string WordsProgram = @"#!/bin/sh
for a in ""$@""; do printf '<%s>' ""$a""; done
printf '|%s|%s\n' ""$(pwd)"" ""${STANDIN_SETUP:-}""
";

        /// <summary>The variables of the stand-in table, unset in the programs' environment before each run.</summary>
        public static readonly string[] Names =
            { "project", "name", "folder", "records", "input", "generation", "noise", "segmented", "mixed", "output", "events", "frame", "tag", "options_text", "STUB_FAIL", "STUB_SILENT", "STANDIN_SETUP" };

        /// <summary>A project of its own, in a folder with a space in its name, with the simulation and the noise in it.</summary>
        public static string NewProject()
        {
            string root = Path.Combine(Path.GetTempPath(), "rootview-pipeline-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string project = Path.Combine(root, "My Project");
            Directory.CreateDirectory(Path.Combine(project, "var", "data", "sim"));
            File.WriteAllText(Input(project), "the events\n");
            File.WriteAllText(Noise(project), "the noise\n");
            return project;
        }

        /// <summary>The project's folder taken away, with all in it.</summary>
        public static void Forget(string project)
        {
            if (string.IsNullOrEmpty(project)) return;
            string root = Path.GetDirectoryName(project);
            try
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public static string Input(string project) => Path.Combine(project, "var", "data", "sim", "events.root");

        public static string Noise(string project) => Path.Combine(project, "var", "data", "sim", "noise.root");

        /// <summary>A file of generated events, written.</summary>
        public static string Generation(string project)
        {
            string file = Path.Combine(project, "var", "data", "gen", "collisions.root");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "generated\n");
            return file;
        }

        public static PipelineStep Simulate() => new PipelineStep("simulate", "Simulate", "alpha")
        {
            Does = "Simulates the generated events.",
            Line = "alpha --in {generation} -o {input} -n {events}",
            Takes = Stage.Generator,
            Makes = Stage.Simulation,
            Reads = { "generation" },
            Writes = { { "input", ".simulated.root" } },
            OnlyWith = { "generation" },
        };

        public static PipelineStep Mix() => new PipelineStep("mix", "Mix", "beta")
        {
            Does = "Lays the noise over each event.",
            Line = CommandTemplate.Continued("beta", new[] { "-n {events}", "-d {frame}", "--signal {input}", "--noise {noise}", "-o {mixed}" }),
            Takes = Stage.Simulation,
            Makes = Stage.Simulation,
            Reads = { "input", "noise" },
            Writes = { { "mixed", ".mixed.root", "the simulation with the noise laid over it" } },
            OnlyWith = { "noise" },
            OffGives = { { "mixed", "input" } },
            InCommand = true,
        };

        public static PipelineStep Reconstruct() => new PipelineStep("reconstruct", "Reconstruct", "gamma")
        {
            Does = "Reconstructs the events.",
            Line = "gamma {options} -n {events} --label \"run {events} of {project}\" -o {output} {mixed}",
            Reads = { "mixed" },
            Writes = { { "output", ".reconstructed.root" } },
            InCommand = true,
            CanSwitch = false,
        };

        public static PipelineStep Segment() => new PipelineStep("segment", "Segment", null)
        {
            Does = "Cuts the frames into events.",
            LineHint = "Its program is not known yet.",
            Takes = Stage.Simulation,
            Makes = Stage.Reconstruction,
            Reads = { "mixed" },
            Writes = { { "segmented", ".segmented.root" } },
            Place = StepPlace.Elsewhere,
            Elsewhere = "on the cluster",
        };

        /// <summary>The stand-in pipeline's declaration, as a display gives it: its steps and its table.</summary>
        public static PipelineDeclaration Declaration(string project) => new PipelineDeclaration
        {
            Experiment = "TEST",
            Project = project,
            Steps = new[] { Simulate(), Mix(), Reconstruct(), Segment() },
            Variables = new List<CommandVariable>
            {
                CommandVariable.Computed("input", Input(project), "The simulation."),
                CommandVariable.Computed("generation", string.Empty, "A file of generated events."),
                CommandVariable.Computed("noise", Noise(project), "A simulation of background."),
                CommandVariable.Computed("segmented", string.Empty, "The frames cut into events."),
                new CommandVariable { Name = "events", Value = "3", Kind = CommandVariableKind.Setting, Type = VariableType.Count, Label = "Events" },
                new CommandVariable { Name = "frame", Value = "200.5", Kind = CommandVariableKind.Setting, Type = VariableType.Number, Label = "Frame (ns)" },
                new CommandVariable { Name = "tag", Value = "it's v1", Kind = CommandVariableKind.Setting, Type = VariableType.Word, Label = "Tag" },
                new CommandVariable
                {
                    Name = "options", Value = "-x 1 -y \"two words\" -t {tag}", Kind = CommandVariableKind.Setting, Type = VariableType.ShellText,
                    AsWritten = true, Label = "Options",
                },
            },
            Endings = new[] { ".root" },
        };

        /// <summary>A row of a declaration, by its name.</summary>
        public static CommandVariable Row(PipelineDeclaration declared, string name) =>
            declared.Variables.FirstOrDefault(one => string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>A row of a plan, by its name.</summary>
        public static CommandVariable Row(Pipeline plan, string name) =>
            plan.Variables.FirstOrDefault(one => string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>A row's value set.</summary>
        public static void Set(PipelineDeclaration declared, string name, string value) => Row(declared, name).Value = value;

        /// <summary>The stand-in programs, by their names, in the project's bin folder, made runnable: the folder.</summary>
        public static string Programs(string project, string text, params string[] names)
        {
            string bin = Path.Combine(project, "bin");
            Directory.CreateDirectory(bin);
            foreach (string name in names)
            {
                string file = Path.Combine(bin, name);
                File.WriteAllText(file, text);
                using (Process chmod = Process.Start(new ProcessStartInfo("/bin/chmod") { UseShellExecute = false, ArgumentList = { "+x", file } }))
                    chmod?.WaitForExit(10000);
            }
            return bin;
        }

        /// <summary>
        /// A program run in a folder, the programs of <paramref name="bin"/> found first, the stand-in table's variables unset
        /// but for those given: its exit code, what it said and what it said of errors.
        /// </summary>
        public static (int Exit, string Out, string Error) Run(string program, string folder, string bin, IDictionary<string, string> environment, params string[] arguments)
        {
            var start = new ProcessStartInfo(program)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = folder,
            };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            foreach (string name in Names) start.Environment.Remove(name);
            if (bin != null) start.Environment["PATH"] = bin + ":" + (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin");
            if (environment != null)
                foreach (KeyValuePair<string, string> one in environment) start.Environment[one.Key] = one.Value;
            using (Process run = Process.Start(start))
            {
                Task<string> errors = run.StandardError.ReadToEndAsync();
                string said = run.StandardOutput.ReadToEnd();
                if (!run.WaitForExit(60000))
                {
                    try
                    {
                        run.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    Assert.Fail($"{program} {string.Join(" ", arguments)} took more than a minute.");
                }
                return (run.ExitCode, said, errors.Result);
            }
        }
    }
}
