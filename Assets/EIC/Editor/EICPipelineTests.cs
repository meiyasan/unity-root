using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace EIC.Tests
{
    /// <summary>
    /// The EIC's pipeline: its steps read as its chain (npsim, timeframe_builder, EICrecon, then EICrecon's GNN event
    /// builder with the model chosen), each on as the files chosen say; Merge and Reconstruct joined, the EIC's command of before; a fired
    /// event simulated from its generation, then merged and reconstructed; the files made where they were made before; the
    /// shipped setups chosen as they are, with the EIC's steps; the Docker line only suggested, never pulled, with ROOT's
    /// Python set up; the EIC's programs registered with the toolchain; what a failure says, and where Run in is; a setup's
    /// script running the steps as RootView does. Most of it is planned from a declaration built here as the display builds
    /// it, so that it runs without a scene.
    /// </summary>
    public sealed class EICPipelineTests
    {
        private string temporary;
        private Func<string, (string RunIn, string SetUp)> runnerOf;

        // The runner the user keeps on this computer is theirs: the display's plans here run in the login shell.
        [SetUp]
        public void KeepRunner()
        {
            runnerOf = Pipeline.RunnerOf;
            Pipeline.RunnerOf = null;
        }

        [TearDown]
        public void PutBack()
        {
            Pipeline.RunnerOf = runnerOf;
            if (temporary != null && Directory.Exists(temporary)) Directory.Delete(temporary, true);
            temporary = null;
        }

        private const string Project = "/Users/someone/My Project";
        private const string Simulation = Project + "/var/data/sim/pions.edm4hep.root";
        private const string Noise = Project + "/var/data/sim/noise.edm4hep.root";

        // What the EIC's display gives Plan (EventDisplay.Declaration), built here from its settings: the table's rows before
        // the steps' own (the files' full paths, the settings as the fields hold them), the files chosen, the EIC's endings.
        private static PipelineDeclaration Declared(string project, string simulation, string noise = "", string generation = "", string segmented = "",
            int events = 3, int noiseEvents = 4, double frame = 2000, int seed = 1, string detectorConfig = "", string simulationOptions = "", string parameters = "", string gnnModel = "")
        {
            string name = Path.GetFileName(simulation ?? string.Empty);
            foreach (string ending in new[] { ".edm4hep.root", ".root" })
                if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) { name = name.Substring(0, name.Length - ending.Length); break; }
            if (name.Length == 0) name = "events";
            bool withNoise = !string.IsNullOrEmpty(noise);
            CommandVariable Setting(string placeholder, string field, string label, string value, VariableType type, bool usedWithNoise = false) => new CommandVariable
            {
                Name = placeholder, Field = field, Label = label, Value = value, Kind = CommandVariableKind.Setting, Type = type,
                AsWritten = type == VariableType.ShellText, Used = !usedWithNoise || withNoise, From = label,
            };
            var rows = new List<CommandVariable>
            {
                CommandVariable.Computed("input", simulation, "The event file the reconstruction reads, chosen in Files above: its full path."),
                CommandVariable.Computed("output", Path.Combine(project, "var", "data", "reconstruction", name + ".reconstructed.root"), "Where the reconstruction is written, as a full path: Read result reads it."),
                CommandVariable.Computed("events", events.ToString(CultureInfo.InvariantCulture), "How many events are read.", VariableType.Count),
                CommandVariable.Computed("project", project, "The project's folder.", VariableType.Folder),
                CommandVariable.Computed("noise", noise, "The Noise file, chosen in Files above: its full path."),
                CommandVariable.Computed("generation", generation, "The Generation file, chosen in Files above: its full path."),
                CommandVariable.Computed("segmented", segmented, "The Segmented file, chosen in Files above: its full path."),
                CommandVariable.Computed("gnn_model", gnnModel, "The GNN model file, chosen in Files above: its full path."),
                Setting("noise_events", "NoiseEvents", "Noise events", noiseEvents.ToString(CultureInfo.InvariantCulture), VariableType.Count, true),
                Setting("frame", "Frame", "Frame (ns)", frame.ToString("R", CultureInfo.InvariantCulture), VariableType.Number, true),
                Setting("seed", "Seed", "Seed", seed.ToString(CultureInfo.InvariantCulture), VariableType.Count, true),
                Setting("detector_config", "DetectorConfig", "Detector config", detectorConfig, VariableType.Word),
                Setting("simulation_options", "SimulationOptions", "Simulation options", simulationOptions, VariableType.ShellText),
                Setting("parameters", "Parameters", "Parameters", parameters, VariableType.ShellText),
            };
            var chosen = new List<string>();
            if (!string.IsNullOrEmpty(simulation)) chosen.Add("input");
            if (withNoise) chosen.Add("noise");
            if (!string.IsNullOrEmpty(generation)) chosen.Add("generation");
            if (!string.IsNullOrEmpty(segmented)) chosen.Add("segmented");
            if (!string.IsNullOrEmpty(gnnModel)) chosen.Add("gnn_model");
            return new PipelineDeclaration
            {
                Experiment = "EIC",
                Project = project,
                Steps = EICEventDisplay.StepsOf(detectorConfig, !string.IsNullOrWhiteSpace(simulationOptions), !string.IsNullOrWhiteSpace(parameters)),
                Variables = rows,
                Kept = new List<StepKept>(),
                Chosen = chosen,
                Endings = EICEventDisplay.Endings,
                Events = events,
                RunIn = string.Empty,
                SetUp = string.Empty,
            };
        }

        // A project of the test's own, a space in its path, with a simulation and a noise to read. Its folder is named as the
        // shell's pwd -P names it (the computer's temporary folder can be reached through a link), so that a path a script
        // works out from its own place is the same as RootView's.
        private string TemporaryProject()
        {
            temporary = Path.Combine(Path.GetTempPath(), "EIC pipeline " + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temporary);
            if (File.Exists("/bin/sh"))
            {
                string physical = RunIn("/bin/sh", "cd " + CommandTemplate.Quote(temporary) + " && pwd -P").Trim();
                if (physical.Length > 0 && Directory.Exists(physical)) temporary = physical;
            }
            string project = Path.Combine(temporary, "My Project");
            string sim = Path.Combine(project, "var", "data", "sim");
            Directory.CreateDirectory(sim);
            File.WriteAllText(Path.Combine(sim, "pions.edm4hep.root"), "a simulation");
            File.WriteAllText(Path.Combine(sim, "noise.edm4hep.root"), "a noise");
            return project;
        }

        private static string[] Ids(IEnumerable<PipelineStep> steps) => steps.Select(step => step.Id).ToArray();

        private static string[] Ids(IEnumerable<PlannedStep> steps) => steps.Select(step => step.Step.Id).ToArray();

        [Test]
        public void TheEICsStepsReadAsItsChain()
        {
            IReadOnlyList<PipelineStep> steps = EICEventDisplay.StepsOf(string.Empty, false, false);
            Assert.That(Ids(steps), Is.EqualTo(new[] { "simulate", "merge", "reconstruct", "segment" }));
            Assert.That(steps.Select(step => step.Title), Is.EqualTo(new[] { "Simulate", "Merge", "Reconstruct", "Segment" }));
            Assert.That(steps.Select(step => step.Program), Is.EqualTo(new[] { "npsim", "timeframe_builder", "eicrecon", "eicrecon" }), "the event builder is EICrecon's");
            PipelineStep simulate = steps[0], merge = steps[1], reconstruct = steps[2], segment = steps[3];

            // what each reads and writes, and the ending its file takes after the run's name
            Assert.That(steps.Select(step => string.Join(" ", step.Reads) + " -> " + string.Join(" ", step.Writes.Select(file => file.Key + file.Value))), Is.EqualTo(new[]
            {
                "generation -> input.simulated.edm4hep.root",
                "input noise -> merged.reconstructed.merged.edm4hep.root",
                "merged -> output.reconstructed.root",
                "merged -> segmented.segmented.edm4eic.root",
            }));
            // and what each file is, which the table's row of a file a step makes says after the step
            Assert.That(steps.SelectMany(step => step.Writes.Select(file => step.Writes.WhatOf(file.Key) ?? string.Empty)), Has.None.Empty);
            CommandVariable merged = Pipeline.Plan(Declared(Project, Simulation, Noise)).Variables.First(one => one.Name == "merged");
            Assert.That(merged.From, Does.Contain("Merge (timeframe_builder)").And.Contain(merge.Writes.WhatOf("merged")));

            // generation → simulation → reconstruction: only npsim is the experiment's simulation
            Assert.That(steps.Select(step => (step.Takes, step.Makes)), Is.EqualTo(new[]
            {
                (Stage.Generator, Stage.Simulation), (Stage.Simulation, Stage.Simulation), (Stage.Simulation, Stage.Reconstruction), (Stage.Simulation, Stage.Reconstruction),
            }));
            Assert.That(steps.Select(step => step.Simulates), Is.EqualTo(new[] { true, false, false, false }));

            // Merge and Reconstruct were the EIC's one command; Reconstruct is the pipeline's point
            Assert.That(steps.Select(step => step.InCommand), Is.EqualTo(new[] { false, true, true, false }));
            Assert.That(steps.Select(step => step.CanSwitch), Is.EqualTo(new[] { true, true, false, true }));
            Assert.That(simulate.OnlyWith, Is.EqualTo(new[] { "generation" }));
            Assert.That(simulate.OffWhy, Does.StartWith("No Generation file"));
            Assert.That(merge.OnlyWith, Is.EqualTo(new[] { "noise", "noise_events" }));
            Assert.That(merge.OffGives.ToArray(), Is.EqualTo(new[] { Pair("merged", "input") }), "off, EICrecon reads the simulation itself");
            Assert.That(merge.OffWhy, Does.StartWith("No noise"));
            Assert.That(reconstruct.OnlyWith, Is.Empty);
            Assert.That((simulate.TimeoutSeconds, merge.TimeoutSeconds, reconstruct.TimeoutSeconds, segment.TimeoutSeconds), Is.EqualTo((6 * 3600, 3600, 3600, 6 * 3600)), "npsim is slow under emulation, the event builder on a frame's many candidates");

            // every step runs here; Segment once a GNN model is chosen, and says so while there is none
            Assert.That(steps.Select(step => step.Place), Is.All.EqualTo(StepPlace.Here));
            Assert.That(segment.OnlyWith, Is.EqualTo(new[] { "gnn_model" }));
            Assert.That(segment.OffWhy, Does.StartWith("No GNN model").And.Contain("candidate-gnn-20261209-prod12.onnx"));

            // each line runs its program, and names only the table's variables
            var names = new[] { "input", "output", "events", "project", "noise", "generation", "segmented", "gnn_model", "merged", "noise_events", "frame", "seed", "detector_config", "simulation_options", "parameters" };
            foreach (bool configured in new[] { false, true })
                foreach (bool options in new[] { false, true })
                    foreach (PipelineStep step in EICEventDisplay.StepsOf(configured ? "epic_craterlake" : string.Empty, options, options))
                    {
                        Assert.That(Pipeline.ProgramOf(step.Line), Is.EqualTo(step.Program), step.Id);
                        Assert.That(CommandTemplate.Used(step.Line), Is.SubsetOf(names), step.Id);
                        Assert.That(step.Line, Does.Not.Contain("&&"), step.Id + ": one program a step");
                    }

            // a run is named after its file, whichever of the EIC's formats it is
            Assert.That(new[] { "pions.edm4hep.root", "majestic.hepmc3.tree.root", "gen.hepmc3", "gen.hepmc3.gz", "chk_prod11rp_disp_o.edm4eic.root", "plain.root" }
                .Select(file => Pipeline.NameOf("/data/" + file, EICEventDisplay.Endings)), Is.EqualTo(new[] { "pions", "majestic", "gen", "gen", "chk_prod11rp_disp_o", "plain" }));
        }

        private static KeyValuePair<string, string> Pair(string key, string value) => new KeyValuePair<string, string>(key, value);

        [Test]
        public void SegmentRunsTheEventBuilderWithTheModelChosen()
        {
            if (Path.DirectorySeparatorChar == '\\') Assert.Ignore("POSIX shells only.");
            string project = TemporaryProject();
            string simulation = Path.Combine(project, "var", "data", "sim", "pions.edm4hep.root");
            string noise = Path.Combine(project, "var", "data", "sim", "noise.edm4hep.root");
            string model = Path.Combine(project, "var", "models", "candidate-gnn-20261209-prod12.onnx");
            Directory.CreateDirectory(Path.GetDirectoryName(model) ?? project);
            File.WriteAllText(model, "a model");

            // without a model, Segment is off and says why
            Pipeline plan = Pipeline.Plan(Declared(project, simulation, noise));
            Assert.That((plan["segment"].On, plan["segment"].Off), Is.EqualTo((false, plan["segment"].Step.OffWhy)));
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "merge", "reconstruct" }));

            // with one, it runs after Reconstruct, on the frames Merge made, into a file of its own
            plan = Pipeline.Plan(Declared(project, simulation, noise, gnnModel: model));
            Assert.That(plan.Cannot, Is.Null);
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "merge", "reconstruct", "segment" }));
            string merged = plan.Value("merged"), segmented = plan.Value("segmented");
            Assert.That(plan["segment"].Reads.Values, Is.EqualTo(new[] { merged }));
            Assert.That(segmented, Does.EndWith("pions.segmented.edm4eic.root"));

            // its line, through each shell: the event builder on with the model, the frames' length as the model's guard, the
            // collections named one by one
            const string Programs = "eicrecon() { printf 'eicrecon'; printf '|%s' \"$@\"; printf '\\n'; }\n";
            string expected = "eicrecon|-Ppodio:output_file=" + segmented + "|-Pjana:nevents=3|-Peventbuilder=true|-Pplugins=eventbuilder"
                + "|-Pplugins_to_ignore=particle_flow|-Pnthreads=8|-Pjana:parameter_strictness=1|-Peventbuilder:unfolder:frame_shift_ns=2000"
                + "|-Peventbuilder:candidate_gnn:onnx_model=" + model + "|-Ppodio:output_collections=" + string.Join(",", EICEventDisplay.SegmentedCollections)
                + "|" + merged + "\n";
            foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
                if (File.Exists(shell)) Assert.That(RunIn(shell, Programs + plan["segment"].Command.Line), Is.EqualTo(expected), shell);

            // what it writes holds what the display reads of the GNN, and each tracker hit's truth to its particle
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                VerdictLayout layout = display.Classifier;
                Assert.That(layout.Collections.Concat(layout.SegmentationHits), Is.SubsetOf(EICEventDisplay.SegmentedCollections));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
            Assert.That(EICEventDisplay.SegmentedCollections, Is.Unique);
            foreach (string readout in new[] { "SiBarrel", "ForwardRomanPot", "TOFBarrel" })
                Assert.That(new[] { readout + "RawHits", readout + "RawHitLinks", readout + "SimHits" }, Is.SubsetOf(EICEventDisplay.SegmentedCollections), readout);
            Assert.That(EICEventDisplay.SegmentedCollections, Has.Member("MCParticles").And.No.Member("TimesliceHeader"), "the header of the frame is not a candidate's");

            // a model trained on other frames: what EICrecon's guard says is said again, with what to change
            string refused = "The candidate GNN m.onnx was trained with other reconstruction settings (m.settings.json):\n  eventbuilder:unfolder:frame_shift_ns = 200 (model: 2000)";
            Assert.That(EICEventDisplay.FailureSaid(plan["segment"].Step, 1, refused), Does.Contain("Frame").And.Contain("2000"));
        }

        /// <summary>
        /// A Frame other than the one the GNN model was trained on stops the run before it starts, saying both lengths: the
        /// event builder would refuse it only once npsim, timeframe_builder and EICrecon had run. The model's own length,
        /// or a model with no .settings.json beside it, runs.
        /// </summary>
        [Test]
        public void AFrameTheModelWasNotTrainedOnStopsTheRunBeforeItStarts()
        {
            if (Path.DirectorySeparatorChar == '\\') Assert.Ignore("POSIX shells only.");
            string project = TemporaryProject();
            string simulation = Path.Combine(project, "var", "data", "sim", "pions.edm4hep.root");
            string noise = Path.Combine(project, "var", "data", "sim", "noise.edm4hep.root");
            string model = Path.Combine(project, "var", "models", "candidate-gnn-20261209-prod12.onnx");
            Directory.CreateDirectory(Path.GetDirectoryName(model) ?? project);
            File.WriteAllText(model, "a model");

            Pipeline plan = Pipeline.Plan(Declared(project, simulation, noise, frame: 200, gnnModel: model));
            Assert.That(plan.Cannot, Is.Null, "no .settings.json beside it: nothing to hold the line against");

            File.WriteAllText(Path.ChangeExtension(model, null) + ".settings.json",
                "{\n  \"eventbuilder:unfolder:frame_shift_ns\": \"2000\",\n  \"eventbuilder:cal_time_error\": \"x\"\n}\n");
            plan = Pipeline.Plan(Declared(project, simulation, noise, frame: 200, gnnModel: model));
            Assert.That(plan["segment"].Cannot, Does.Contain("Frame is 200 ns").And.Contain("frames of 2000 ns").And.Contain("set Frame to 2000"));
            Assert.That(plan.Cannot, Does.StartWith("Segment: "), "the run says which step");

            plan = Pipeline.Plan(Declared(project, simulation, noise, frame: 2000, gnnModel: model));
            Assert.That(plan.Cannot, Is.Null, "the model's own length");
            Assert.That(EICEventDisplay.ModelRefuses(new Dictionary<string, string> { ["gnn_model"] = model, ["frame"] = "2000.0" }), Is.Null);
            Assert.That(EICEventDisplay.ModelRefuses(new Dictionary<string, string> { ["frame"] = "200" }), Is.Null, "no model, nothing asked");
        }

        [Test]
        public void MergeAndReconstructJoinedAreTheEICsCommandOfBefore()
        {
            string kept = EICEventDisplay.KeptCollections;
            const string Merge = "timeframe_builder \\\n  -n {events} \\\n  -d {frame} \\\n  --random-seed {seed} \\\n"
                + "  --source:signal:input_files {input} \\\n  --source:signal:static_events true \\\n  --source:signal:events_per_frame 1 \\\n"
                + "  --source:noise:input_files {noise} \\\n  --source:noise:static_events true \\\n  --source:noise:events_per_frame {noise_events} \\\n"
                + "  --source:noise:repeat_on_eof true \\\n  --source:noise:status_offset 1000 \\\n  -o {merged}";
            string Reconstruct(string read) => "eicrecon \\\n  -Ppodio:output_file={output} \\\n  -Pjana:nevents={events} \\\n  " + kept + " \\\n  " + read;
            Func<string, bool> withNoise = name => name == "noise" || name == "noise_events";
            Func<string, bool> without = name => name == "noise_events";

            IReadOnlyList<PipelineStep> steps = EICEventDisplay.StepsOf(string.Empty, false, false);
            Assert.That(Pipeline.CommandOf(steps, withNoise), Is.EqualTo(Merge + " && \\\n" + Reconstruct("{merged}")), "with noise, as the EIC's command was");
            Assert.That(Pipeline.CommandOf(steps, without), Is.EqualTo(Reconstruct("{input}")), "without: Merge off passes the simulation on");
            Assert.That(Pipeline.CommandOf(steps, name => name == "generation"), Is.EqualTo(Reconstruct("{input}")), "Simulate is not part of the command");

            // a detector configuration, npsim's options and EICrecon's parameters: EICrecon's line takes the two of its own
            steps = EICEventDisplay.StepsOf("epic_craterlake", true, true);
            Assert.That(Pipeline.CommandOf(steps, withNoise), Is.EqualTo(Merge + " && \\\nDETECTOR_CONFIG={detector_config} " + Reconstruct("{parameters} \\\n  {merged}")));
            Assert.That(steps[0].Line, Is.EqualTo("npsim \\\n  --compactFile \"${DETECTOR_PATH}/{detector_config}.xml\" \\\n  --inputFiles {generation} \\\n"
                + "  --outputFile {input} \\\n  --numberOfEvents {events} \\\n  {simulation_options}"));
            Assert.That(EICEventDisplay.StepsOf(string.Empty, false, false)[0].Line, Does.Contain("--compactFile \"${DETECTOR_PATH}/${DETECTOR_CONFIG}.xml\" \\\n"),
                "the shell's configuration, as EICrecon takes it");
        }

        [Test]
        public void SimulateIsOnWithAGenerationFileAndUsesTheDetectorConfig()
        {
            string project = TemporaryProject();
            string simulation = Path.Combine(project, "var", "data", "sim", "pions.edm4hep.root");
            string noise = Path.Combine(project, "var", "data", "sim", "noise.edm4hep.root");
            string folder = Path.Combine(project, "var", "data", "reconstruction");

            // without a Generation file, Simulate is off and says why: the Simulation chosen is read as it is
            Pipeline plan = Pipeline.Plan(Declared(project, simulation, noise));
            PlannedStep simulate = plan["simulate"];
            Assert.That((simulate.On, simulate.Here), Is.EqualTo((false, false)));
            Assert.That(simulate.Off, Is.EqualTo(simulate.Step.OffWhy));
            Assert.That(plan.Value("input"), Is.EqualTo(simulation));
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "merge", "reconstruct" }));
            Assert.That(plan.Simulator, Is.Null);

            // with one, npsim simulates it first, into a simulation of the run's own the later steps read: the one chosen stays as it is
            string generation = Path.Combine(project, "var", "data", "gen", "majestic.hepmc3.tree.root");
            plan = Pipeline.Plan(Declared(project, simulation, noise, generation: generation));
            simulate = plan["simulate"];
            Assert.That((simulate.On, simulate.Here, simulate.Off), Is.EqualTo((true, true, (string)null)));
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "simulate", "merge", "reconstruct" }));
            Assert.That(plan.Simulator, Is.SameAs(simulate));
            Assert.That(plan.Name, Is.EqualTo("majestic"), "named after the generation, its first file");
            string made = Path.Combine(folder, "majestic.simulated.edm4hep.root");
            Assert.That((plan.Value("input"), simulate.Writes["input"], plan["merge"].Reads["input"]), Is.EqualTo((made, made, made)));
            Assert.That(simulate.Reads["generation"], Is.EqualTo(generation));
            Assert.That(File.Exists(simulation), Is.True);
            string line = simulate.Command.Line;
            Assert.That(simulate.Command.Problem, Is.Null);
            Assert.That(line, Does.StartWith("npsim \\\n  --compactFile \"${DETECTOR_PATH}/${DETECTOR_CONFIG}.xml\" \\\n"), "the shell's configuration");
            Assert.That(line, Does.Contain("\\\n  --inputFiles " + CommandTemplate.Quote(generation) + " \\\n").And.Contain("\\\n  --outputFile " + CommandTemplate.Quote(made) + " \\\n"));
            Assert.That(line, Does.EndWith("\\\n  --numberOfEvents 3"));
            Assert.That(simulate.Step.TimeoutSeconds, Is.EqualTo(6 * 3600));

            // a detector configuration: npsim simulates in the one EICrecon reconstructs in; npsim's own options as written
            plan = Pipeline.Plan(Declared(project, simulation, noise, generation: generation, detectorConfig: "epic_craterlake_10x100", simulationOptions: "--random.seed 3 --part.userParticleHandler=''"));
            line = plan["simulate"].Command.Line;
            Assert.That(line, Does.Contain("--compactFile \"${DETECTOR_PATH}/epic_craterlake_10x100.xml\" \\\n"));
            Assert.That(line, Does.EndWith("\\\n  --numberOfEvents 3 \\\n  --random.seed 3 --part.userParticleHandler=''"));
            Assert.That(plan["reconstruct"].Command.Line, Does.StartWith("DETECTOR_CONFIG=epic_craterlake_10x100 eicrecon \\\n"));
            CommandVariable config = plan.Variables.First(one => one.Name == "detector_config");
            Assert.That(config.UsedBy, Is.EqualTo(new[] { "simulate", "reconstruct", "segment" }), "Segment's EICrecon too, once it has a model");
            CommandVariable options = plan.Variables.First(one => one.Name == "simulation_options");
            Assert.That(options.UsedBy, Is.EqualTo(new[] { "simulate" }));
            Assert.That(options.Used, Is.True);

            // npsim's options while Simulate is off: not used, and said so
            plan = Pipeline.Plan(Declared(project, simulation, noise, simulationOptions: "--random.seed 3"));
            options = plan.Variables.First(one => one.Name == "simulation_options");
            Assert.That(options.Used, Is.False, "Simulate is off");
        }

        [Test]
        public void AFiredEventIsSimulatedFromItsGenerationThenMergedAndReconstructed()
        {
            if (Path.DirectorySeparatorChar == '\\') Assert.Ignore("POSIX shells only.");
            string project = TemporaryProject();
            string simulation = Path.Combine(project, "var", "data", "sim", "pions.edm4hep.root");
            string noise = Path.Combine(project, "var", "data", "sim", "noise.edm4hep.root");
            string folder = Path.Combine(project, "var", "cache", "reconstruction");
            string generation = Path.Combine(folder, "fired-13.generation.edm4hep.root");

            // as a fired event's Reconstruct (ROOT > Viewer > Events) asks for it: its generation given, one event, the steps elsewhere left out
            var fired = new PipelineRun { Folder = folder, Name = "fired-13", Events = 1, HereOnly = true };
            fired.Given["generation"] = generation;
            Pipeline plan = Pipeline.Plan(Declared(project, simulation, noise, segmented: string.Empty, detectorConfig: "epic_craterlake"), fired);
            Assert.That(plan.Cannot, Is.Null, "its generation given counts as there; the noise is there");
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "simulate", "merge", "reconstruct" }));
            Assert.That((plan["segment"].Here, plan["segment"].Off), Is.EqualTo((false, plan["segment"].Step.OffWhy)), "no GNN model chosen");
            Assert.That(plan.Records, Is.EqualTo(Path.Combine(folder, "fired-13.pipeline")));
            string simulated = Path.Combine(folder, "fired-13.simulated.edm4hep.root");
            string merged = Path.Combine(folder, "fired-13.reconstructed.merged.edm4hep.root");
            string output = Path.Combine(folder, "fired-13.reconstructed.root");
            Assert.That((plan.Value("input"), plan.Value("merged"), plan.Value("output"), plan.Value("events")), Is.EqualTo((simulated, merged, output, "1")));
            Assert.That(File.Exists(simulation), Is.True, "the Simulation chosen is never written");

            // the three lines, joined, through each shell: each program gets its words
            EventDisplayCommand joined = plan.Command();
            Assert.That(joined.Problem, Is.Null);
            const string Programs = "npsim() { printf 'npsim'; printf '|%s' \"$@\"; printf '\\n'; }\n"
                + "timeframe_builder() { printf 'timeframe_builder'; printf '|%s' \"$@\"; printf '\\n'; }\n"
                + "eicrecon() { printf 'eicrecon %s' \"$DETECTOR_CONFIG\"; printf '|%s' \"$@\"; printf '\\n'; }\n"
                + "DETECTOR_PATH=/opt/detector\n";
            string expected = "npsim|--compactFile|/opt/detector/epic_craterlake.xml|--inputFiles|" + generation + "|--outputFile|" + simulated + "|--numberOfEvents|1\n"
                + "timeframe_builder|-n|1|-d|2000|--random-seed|1|--source:signal:input_files|" + simulated
                + "|--source:signal:static_events|true|--source:signal:events_per_frame|1|--source:noise:input_files|" + noise
                + "|--source:noise:static_events|true|--source:noise:events_per_frame|4|--source:noise:repeat_on_eof|true|--source:noise:status_offset|1000|-o|" + merged + "\n"
                + "eicrecon epic_craterlake|-Ppodio:output_file=" + output + "|-Pjana:nevents=1|" + EICEventDisplay.KeptCollections + "|" + merged + "\n";
            foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
            {
                if (!File.Exists(shell)) continue;
                Assert.That(RunIn(shell, Programs + joined.Line), Is.EqualTo(expected), shell);
                // and each step alone, as the runner runs them
                Assert.That(string.Concat(plan.Running.Select(step => RunIn(shell, Programs + step.Command.Line))), Is.EqualTo(expected), shell + ": step by step");
            }

            // without noise, Merge is off: EICrecon reads npsim's simulation itself
            plan = Pipeline.Plan(Declared(project, simulation, string.Empty), fired);
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "simulate", "reconstruct" }));
            Assert.That(plan["reconstruct"].Reads.Values, Is.EqualTo(new[] { simulated }));
            Assert.That(plan["reconstruct"].Command.Line, Does.EndWith("\\\n  " + CommandTemplate.Quote(simulated)));
        }

        [Test]
        public void TheMadeFilesKeepTheirPathsOfBefore()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = Noise;
                string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? string.Empty, "var", "data", "reconstruction");
                Pipeline plan = display.PlanFor();
                Assert.That(plan.Name, Is.EqualTo("pions"), "named after the event file, as before");
                Assert.That(plan.Value("output"), Is.EqualTo(Path.Combine(folder, "pions.reconstructed.root")));
                Assert.That(display.ReconstructionOutput, Is.EqualTo(plan.Value("output")), "what Read result reads");
                Assert.That(plan.Value("merged"), Is.EqualTo(Path.Combine(folder, "pions.reconstructed.merged.edm4hep.root")), "beside the reconstruction, as before");
                Assert.That(plan.Records, Is.EqualTo(Path.Combine(folder, "pions.pipeline")));
                EventDisplayCommand asked = display.Reconstruction(display.ReconstructionOutput);
                Assert.That(asked.Line, Does.Contain("\\\n  -o " + CommandTemplate.Quote(plan.Value("merged")) + " && \\\neicrecon \\\n"));
                Assert.That(asked.Output, Is.EqualTo(display.ReconstructionOutput));

                // the files made before records were kept are the same files
                display.NoiseFile = string.Empty;
                plan = display.PlanFor();
                Assert.That(plan.Value("output"), Is.EqualTo(Path.Combine(folder, "pions.reconstructed.root")));
                Assert.That(plan.Value("merged"), Is.EqualTo(plan.Value("input")), "no noise: EICrecon reads the simulation");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheStepsAreMadeOnceWhileWhatTheyAreMadeOfStays()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                IReadOnlyList<PipelineStep> made = display.Steps;
                Assert.That(display.Steps, Is.SameAs(made), "asked again: the same steps, not made anew");
                Assert.That(made.Select(Said), Is.EqualTo(EICEventDisplay.StepsOf(string.Empty, false, false).Select(Said)), "the steps StepsOf makes of the settings");

                // what the steps are not made of goes into their lines as placeholders: the same steps
                display.NoiseFile = Noise;
                display.NoiseEvents = 7;
                display.Frame = 1000;
                display.Seed = 3;
                display.GNNModelFile = "model.onnx";
                Assert.That(display.Steps, Is.SameAs(made));

                // each thing they are made of: made again, as StepsOf makes them, and kept again
                display.DetectorConfig = "epic_craterlake";
                IReadOnlyList<PipelineStep> configured = display.Steps;
                Assert.That(configured, Is.Not.SameAs(made));
                Assert.That(configured.Select(Said), Is.EqualTo(EICEventDisplay.StepsOf("epic_craterlake", false, false).Select(Said)));
                Assert.That(display.Steps, Is.SameAs(configured));
                display.DetectorConfig = "epic_craterlake_10x100";
                IReadOnlyList<PipelineStep> another = display.Steps;
                Assert.That(another, Is.Not.SameAs(configured), "another configuration, as written");

                display.SimulationOptions = "--random.seed 3";
                IReadOnlyList<PipelineStep> withOptions = display.Steps;
                Assert.That(withOptions, Is.Not.SameAs(another));
                Assert.That(withOptions[0].Line, Does.Contain("{simulation_options}"));
                display.SimulationOptions = "--random.seed 4";
                Assert.That(display.Steps, Is.SameAs(withOptions), "other options of the user's: npsim's line is the same, {simulation_options}");

                display.Parameters = "-Pdd4hep:print_level=1";
                IReadOnlyList<PipelineStep> withParameters = display.Steps;
                Assert.That(withParameters, Is.Not.SameAs(withOptions));
                Assert.That(withParameters[2].Line, Does.Contain("{parameters}"));
                display.Parameters = "  ";
                Assert.That(display.Steps, Is.Not.SameAs(withParameters));
                Assert.That(display.Steps[2].Line, Does.Not.Contain("{parameters}"), "blank: no parameters of the user's");
                Assert.That(display.Steps.Select(Said), Is.EqualTo(EICEventDisplay.StepsOf("epic_craterlake_10x100", true, false).Select(Said)));

                // what reads them leaves them as they were: the steps kept are shared by every reader
                IReadOnlyList<PipelineStep> kept = display.Steps;
                string[] before = kept.Select(Said).ToArray();
                display.ForgetPlan();
                Pipeline plan = display.PlanFor();
                string output = display.ReconstructionOutput;
                display.Missing();
                display.Variables(output);
                display.Reconstruction(output);
                Assert.That(display.DefaultCommand, Is.Not.Empty);
                Assert.That(display.FormerDefaultCommands.ToList(), Is.Not.Empty);
                Assert.That(display.Simulator, Is.SameAs(kept[0]), "Simulate is the step that simulates");
                Assert.That(display.SimulatedWith, Is.SameAs(NpsimSimulator.Instance), "the EIC's events are simulated with npsim, not RootView's Geant4");
                Assert.That((display.SimulatedWith.Name, display.SimulatedWith.RunsHere), Is.EqualTo(("npsim", false)));
                Assert.That(NpsimSimulator.Instance.StepIn(display), Is.SameAs(kept[0]), "npsim's step is the chain's first");
                Assert.That(Said(kept[0]), Is.EqualTo(Said(NpsimSimulator.StepOf("epic_craterlake_10x100", true))), "the chain's Simulate is npsim's step as its simulator makes it");
                display.ForgetStepsIfDefault();
                Assert.That(display.Steps, Is.SameAs(kept));
                Assert.That(kept.Select(Said), Is.EqualTo(before), "nothing that reads them changed them");
                Assert.That(plan["reconstruct"].Step, Is.SameAs(kept[2]), "the plan reads the display's own steps");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        // Everything a step says of itself, in a line: what is compared to see that two are made alike, or that nothing changed one.
        private static string Said(PipelineStep step) => string.Join(" | ", step.Id, step.Title, step.Program, step.Does, step.Line, step.LineHint,
            string.Join(",", step.Reads), string.Join(",", step.Writes.Select(written => written.Key + "=" + written.Value + ":" + step.Writes.WhatOf(written.Key))),
            string.Join(",", step.OnlyWith), step.OffWhy, string.Join(",", step.OffGives.Select(given => given.Key + "=" + given.Value)), step.CanSwitch, step.Place,
            step.Elsewhere, step.InCommand, string.Join(",", step.FormerLines), step.TimeoutSeconds, step.Takes, step.Makes, step.Check?.Method.Name);

        [Test]
        public void WhatTheDisplayGivesPlanIsWhatTheseTestsPlan()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = Noise;
                display.GenerationFile = Project + "/var/data/gen/majestic.hepmc3";
                display.DetectorConfig = "epic_craterlake";
                display.Parameters = "-Pjana:debug_plugin_loading=1";
                PipelineDeclaration given = display.Declaration();
                PipelineDeclaration built = Declared(given.Project, Simulation, Noise, generation: display.GenerationFile, events: display.Events, detectorConfig: "epic_craterlake", parameters: "-Pjana:debug_plugin_loading=1");
                Assert.That(given.Variables.Select(Said), Is.EqualTo(built.Variables.Select(Said)), "the rows, in their order");
                Assert.That(given.Chosen, Is.EquivalentTo(built.Chosen));
                Assert.That(given.Endings, Is.EqualTo(EICEventDisplay.Endings));
                Assert.That(Ids(given.Steps), Is.EqualTo(Ids(built.Steps)));
                Assert.That(given.Steps.Select(step => step.Line), Is.EqualTo(built.Steps.Select(step => step.Line)));
                Assert.That((given.YourCommand, given.Kept.Count, given.Events), Is.EqualTo(((string)null, 0, built.Events)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static string Said(CommandVariable one) => $"{one.Name} {one.Kind} {one.Type} {one.AsWritten} {one.Used} {one.Field} '{one.Value}'";

        [Test]
        public void TheShippedSetupsComeBackWithTheEICsSteps()
        {
            string folder = Path.Combine(Application.dataPath, "EIC", "Setups");
            var changed = new List<string>();
            foreach (string name in new[] { "pions with noise", "majestic collision" })
            {
                string file = Path.Combine(folder, name + ".setup.json");
                string before = File.ReadAllText(file);
                JObject saved = JObject.Parse(before);
                Assert.That(Parts.Where(part => !(saved[part] is JObject)), Is.Empty, name + ": the parts a setup holds");
                EICEventDisplay display = Make(out GameObject holder);
                try
                {
                    // chosen, the whole setup is taken in, then compared with its file as the Setup row compares them
                    ExperimentScene scene = holder.GetComponent<ExperimentScene>();
                    JObject now = Chosen(saved, scene, display);
                    Assert.That(display.StepsKept, Is.Empty, name + ": saved before steps, it has the EIC's");
                    Assert.That(display.CommandIsDefault, Is.True, name);
                    Func<JObject, JObject, bool> differs = (said, inUse) => EventDisplaySetup.Differs(said, inUse, scene.GetType(), display.GetType(), display.DefaultCommand, display.FormerDefaultCommands, display.Steps);
                    if (differs(saved, now)) changed.Add(name + ": " + ChangedParts(saved, now, differs));

                    bool noise = name == "pions with noise";
                    Pipeline plan = display.PlanFor();
                    Assert.That(Ids(plan.Steps), Is.EqualTo(new[] { "simulate", "merge", "reconstruct", "segment" }), name);
                    Assert.That((plan["simulate"].On, plan["merge"].On, plan["reconstruct"].On, plan["segment"].Here), Is.EqualTo((false, noise, true, false)), name);
                    Assert.That(Ids(plan.Running), Is.EqualTo(noise ? new[] { "merge", "reconstruct" } : new[] { "reconstruct" }), name);
                    Assert.That(display.Command, Is.EqualTo(display.DefaultCommand), name);
                    Assert.That(display.DefaultCommand, Does.StartWith(noise ? "timeframe_builder \\\n" : "eicrecon \\\n"), name);
                    Assert.That(File.ReadAllText(file), Is.EqualTo(before), name + ": read only");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(holder);
                }
            }
            // a setup shown "(changed)" offers "● Save", which would write over a file shipped as it is
            Assert.That(changed, Is.Empty, "chosen, a shipped setup is changed: neither the steps nor what was added since it was saved should change it");
        }

        // The parts of a setup: the scene's files, the generation (the gun), the simulation (Geant4) and the reconstruction.
        private static readonly string[] Parts = { "scene", "generation", "simulation", "reconstruction" };

        // A setup chosen, taken into the scene's objects as EventDisplaySetup.Choose takes it; then what is in use, as
        // EventDisplaySetup.Current writes it for Save and for the Setup row's comparison with the file. The gun's settings
        // and Geant4's are objects of the test's own, taken in as Choose takes them (EventDisplaySetup.TakeIn): the session's,
        // and the user's files that keep them, stay as they are.
        private static JObject Chosen(JObject saved, ExperimentScene scene, EventDisplay display)
        {
            JsonUtility.FromJsonOverwrite(EventDisplaySetup.UnderNamesOfNow((JObject)saved["scene"], scene.GetType()).ToString(), scene);
            EventDisplaySetup.ApplyTo(display, (JObject)saved["reconstruction"]);
            // holding what a setup of the user's chosen first may have left (the scoring surfaces off, among others): what the
            // file does not hold takes its default, not these
            var gun = new EventTools.FireSetup { ScoreSurfaces = false, Simulate = 0, Replace = true, Pdg = 11 };
            EventDisplaySetup.TakeIn((JObject)saved["generation"], gun);
            var geant4 = new ToolchainSettings.SavedGeant4 { WithoutHidden = false, Threads = 3, MaxTimeNs = 5 };
            EventDisplaySetup.TakeIn((JObject)saved["simulation"], geant4);
            JObject generation = JObject.Parse(JsonUtility.ToJson(gun));
            generation.Remove(nameof(EventTools.FireSetup.GenerationEntry)); // where a Read has got to in the file is the session's
            return new JObject
            {
                ["rootViewSetup"] = 1,
                ["experiment"] = scene.Experiment,
                ["scene"] = JObject.Parse(JsonUtility.ToJson(scene)),
                ["generation"] = generation,
                ["simulation"] = JObject.FromObject(geant4),
                ["display"] = display.GetType().FullName,
                ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)),
            };
        }

        // The parts of a setup in use that differ from its file, each with the settings it holds that the file does not
        // (added since the file was saved, or renamed): what a failure says.
        private static string ChangedParts(JObject saved, JObject now, Func<JObject, JObject, bool> differs)
        {
            var said = new List<string>();
            foreach (string part in Parts)
            {
                if (!(saved[part] is JObject file) || !(now[part] is JObject inUse)) continue;
                if (!differs(new JObject { [part] = file.DeepClone() }, new JObject { [part] = inUse.DeepClone() })) continue;
                string[] added = inUse.Properties().Where(setting => file[setting.Name] == null)
                    .Select(setting => setting.Name + " " + setting.Value.ToString(Newtonsoft.Json.Formatting.None)).ToArray();
                said.Add(part + (added.Length > 0 ? " (not in the file: " + string.Join(", ", added) + ")" : string.Empty));
            }
            return said.Count > 0 ? string.Join("; ", said) : "its experiment, display or format";
        }

        [Test]
        public void TheDockerLineIsOnlySuggestedNeverPulledAndSetsUpROOTsPython()
        {
            RunnerSuggestion local = EICEventDisplay.LocalImage;
            Assert.That(local.RunIn, Does.StartWith("docker run --rm --init --pull never ").And.EndWith(" bash -lc {line}"));
            Assert.That(local.RunIn, Does.Contain("-v \"{project}:{project}\""), "the project's folder, where it is on this computer");
            Assert.That(local.RunIn, Does.Contain(" -e PYTHONUNBUFFERED=1 "), "npsim's lines as they come: the runner's own setting does not reach into the container");
            Assert.That(local.RunIn, Does.Not.Contain(" -w ").And.Not.Contain("docker pull"), "each step goes to its own folder itself");
            Assert.That(local.SetUp, Is.EqualTo("export PYTHONPATH=/opt/local/lib/root${PYTHONPATH:+:$PYTHONPATH}"));
            Assert.That(local.Name, Does.Contain("never pulled"));
            Assert.That(local.Note, Does.Contain("never pulled").And.Contain("ROOT's Python").And.Contain("--init"));

            // nothing runs in it until the user picks it: their runner is empty at first, and the EIC's code never sets one
            ToolchainSettings.SavedRunner first = new ToolchainSettings().RunnerOf("EIC");
            Assert.That((first.RunIn, first.SetUp), Is.EqualTo((string.Empty, string.Empty)), "the login shell, nothing around the lines");
            foreach (string source in Directory.GetFiles(EICFolder(), "*.cs", SearchOption.AllDirectories))
            {
                if (source.EndsWith("Tests.cs", StringComparison.Ordinal)) continue;
                string text = File.ReadAllText(source);
                Assert.That(text, Does.Not.Contain("SetRunner(").And.Not.Contain("KeepRunner(").And.Not.Contain("RunnerOf ="), source);
            }

            // as the runner wraps a step's line in it: the container gets the line as one word, after Set up, in the step's folder
            if (Path.DirectorySeparatorChar == '\\') Assert.Ignore("POSIX shells only.");
            string records = Project + "/var/data/reconstruction/pions.pipeline";
            string wrapped = Pipeline.Wrap("npsim --help", records, local.SetUp, local.RunIn, new Dictionary<string, string> { ["project"] = Project }, out string problem);
            Assert.That(problem, Is.Null);
            const string Docker = "docker() { for a in \"$@\"; do printf '[%s]\\n' \"$a\"; done; }\n";
            string expected = "[run]\n[--rm]\n[--init]\n[--pull]\n[never]\n[--platform]\n[linux/amd64]\n[-e]\n[PYTHONUNBUFFERED=1]\n[-v]\n[" + Project + ":" + Project + "]\n"
                + "[eic-shell-container:latest]\n[bash]\n[-lc]\n"
                + "[set -e\nexport PYTHONPATH=/opt/local/lib/root${PYTHONPATH:+:$PYTHONPATH}\nset +e\ncd '" + records + "' && npsim --help]\n";
            foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
                if (File.Exists(shell)) Assert.That(RunIn(shell, Docker + wrapped), Is.EqualTo(expected), shell);
        }

        [Test]
        public void TheCondaLineRunsEachStepInBashAfterSetupSh()
        {
            RunnerSuggestion conda = EICEventDisplay.CondaEnvironment;
            Assert.That(conda.RunIn, Is.EqualTo("bash -c {line}"));
            Assert.That(conda.RunIn, Does.Not.Contain("docker"), "no container");
            Assert.That(conda.SetUp, Is.EqualTo("source \"${EIC_SHELL:-$HOME/Software/eic-shell}/setup.sh\""));
            Assert.That(conda.Name, Does.Contain("conda").And.Contain("setup.sh"));
            Assert.That(conda.Note, Does.Contain("./setup.sh init").And.Contain("EIC_SHELL"));
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(display.SuggestedRunners.Select(one => one.Name), Is.EqualTo(new[] { conda.Name, EICEventDisplay.LocalImage.Name }),
                    "offered first, the image after it");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }

            // as the runner wraps a step's line in it: bash gets the line as one word, Set up first, in the step's folder
            if (Path.DirectorySeparatorChar == '\\') Assert.Ignore("POSIX shells only.");
            string records = Project + "/var/data/reconstruction/pions.pipeline";
            string wrapped = Pipeline.Wrap("npsim --help", records, conda.SetUp, conda.RunIn, new Dictionary<string, string> { ["project"] = Project }, out string problem);
            Assert.That(problem, Is.Null);
            const string Bash = "bash() { for a in \"$@\"; do printf '[%s]\\n' \"$a\"; done; }\n";
            string expected = "[-c]\n[set -e\nsource \"${EIC_SHELL:-$HOME/Software/eic-shell}/setup.sh\"\nset +e\ncd '" + records + "' && npsim --help]\n";
            foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
                if (File.Exists(shell)) Assert.That(RunIn(shell, Bash + wrapped), Is.EqualTo(expected), shell);
        }

        // The EIC's sources: around this file as it was compiled, else in the project's Assets.
        private static string EICFolder([CallerFilePath] string path = "")
        {
            string folder = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(path)));
            return folder != null && File.Exists(Path.Combine(folder, "EICEventDisplay.cs")) ? folder : Path.Combine(Application.dataPath, "EIC");
        }

        [Test]
        public void TheEICRegistersItsProgramsWithTheToolchain()
        {
            Assert.That(EICTools.Programs.Select(program => program.Key), Is.EqualTo(new[] { "eicrecon", "npsim", "ddsim", "timeframe_builder" }));
            foreach (ToolSpec program in EICTools.Programs)
            {
                Assert.That((program.Executable, program.Owner), Is.EqualTo((program.Key, "EIC")), program.Key);
                Assert.That(program.Purpose, Is.Not.Empty, program.Key);
            }
            // every program a step runs is one of them
            foreach (PipelineStep step in EICEventDisplay.StepsOf(string.Empty, false, false))
                if (step.Program != null) Assert.That(EICTools.Programs.Select(program => program.Key), Does.Contain(step.Program), step.Id);

            // registered as the editor loaded, under the EIC's name, the package's own rows left as they are
            foreach (ToolSpec program in EICTools.Programs)
            {
                ToolSpec registered = Toolchain.Registered.FirstOrDefault(spec => spec.Key == program.Key);
                Assert.That(registered, Is.Not.Null, program.Key + ": registered as the editor loaded");
                Assert.That((registered.Executable, registered.Owner, registered.Purpose), Is.EqualTo((program.Executable, "EIC", program.Purpose)), program.Key);
            }
        }

        [Test]
        public void NpsimWithoutROOTsPythonSaysWhatToSetUp()
        {
            IReadOnlyList<PipelineStep> steps = EICEventDisplay.StepsOf(string.Empty, false, false);
            PipelineStep simulate = steps[0], merge = steps[1], reconstruct = steps[2];
            const string NoRoot = "Traceback (most recent call last):\n  File \"/opt/local/bin/npsim\", line 5, in <module>\n    import ROOT\nModuleNotFoundError: No module named 'ROOT'\n";
            string said = EICEventDisplay.FailureSaid(simulate, 1, NoRoot);
            Assert.That(said, Does.StartWith("npsim needs ROOT's Python").And.Contain("Set up"));
            Assert.That(said, Does.EndWith(EICEventDisplay.LocalImage.SetUp), "the very line the local image's Set up holds");

            // the other failures the EIC knows of
            Assert.That(EICEventDisplay.FailureSaid(merge, 125, "Unable to find image 'eic-shell-container:latest' locally\ndocker: Error response from daemon: No such image: eic-shell-container:latest."),
                Does.Contain("never pulls it"));
            Assert.That(EICEventDisplay.FailureSaid(merge, 125, "docker: Cannot connect to the Docker daemon at unix:///var/run/docker.sock. Is the docker daemon running?"),
                Does.StartWith("Docker is not running"));
            Assert.That(EICEventDisplay.FailureSaid(simulate, 1, "DDSim INFO ...\nERROR: The compact file '/opt/detector/epic_nothing.xml' does not exist"),
                Does.Contain("Detector config").And.Contain("DETECTOR_PATH"));
            Assert.That(EICEventDisplay.FailureSaid(reconstruct, 127, "bash: line 1: eicrecon: command not found"), Does.Contain("Run in"));
            Assert.That(EICEventDisplay.FailureSaid(reconstruct, 1, "reading geometry from epic.xml\n[ERROR] a collection was not found"), Is.Null,
                "a line that does not name the description: nothing more to say");
            Assert.That(EICEventDisplay.FailureSaid(null, 2, null), Is.Null);
        }

        // Lines of a reconstruction that ended well (fired-6: Simulate, Merge, Reconstruct, Segment), as its logs hold them: every
        // kind of line that bears an error's mark, and others about them.
        private static readonly string[] RunThatEndedWell =
        {
            "Info in <TGeoManager::TGeoManager>: Geometry default, Detector Geometry created",
            "Geant4Kernel     WARN  +++ Multi-threaded mode requested, but not supported by this compilation of Geant4.",
            "Abort gap: 100 crossings",
            "Error in <TChain::SetBranchAddress>: unknown branch -> SubEventHeaders",
            "Error in <TChain::SetBranchAddress>: unknown branch -> DIRCBarHits",
            "Error in <TChain::SetBranchAddress>: unknown branch -> _DIRCBarHits_particle",
            "16:10:11.005  [warn] Setting signal handler USR1. Use to write status info to the named pipe.",
            "16:10:11.005  [info]   Install prefix:  /Users/someone/.conda/envs/eic" + new string('\0', 222),
            "VolumeManager    ERROR lookupContext: Failed to search Volume context 000B00510608B11F [Unknown identifier]",
            "[e:0] [BVTX:SiBarrelVertexRecHits] [error] Failed to get position and dimension for cell ID b00510608b11f: VolumeManager: lookupContext: Failed to search Volume context 000B00510608B11F [Unknown identifier]",
            "[e:0] [MPGD:MPGDBarrelRecHits] [error] Failed to get position and dimension for cell ID ff9bff4d0002603d: VolumeManager: lookupContext: Failed to search Volume context FF9BFF4D0002603D [Unknown identifier]",
            "[e:0] [LOWQ2:TaggerTrackerTransportationPreML] [error] No beam electrons found",
            "[e:0] [FOFFMTRK:ForwardOffMRecParticles] [error] No beam protons found",
            "[e:0] [RPOTS:ForwardRomanPotStaticRecParticles] [error] No beam protons found",
            "[e:0] [JEventProcessorPODIO] [error] Omitting PODIO collection 'ForwardOffMRecLabFrameParticles' due to exception: JOmniFactory: Failed to get collection ForwardOffMRecParticles: No beam protons found.",
            "[e:0] [JEventProcessorPODIO] [error] Omitting PODIO collection 'ForwardOffMRecParticles' due to exception: No beam protons found.",
            "16:10:34.374  [info]    description: Time error (ns) assumed for calorimeter hits that carry none, per hit collection prefix: prefix=a,b;... gives hypot(a/sqrt(E[GeV]), b).",
            "[e:0] [BVTX:SiBarrelVertexRecHitFrame] [error] Failed to get position and dimension for cell ID b00510608b11f: VolumeManager: lookupContext: Failed to search Volume context 000B00510608B11F [Unknown identifier]",
        };

        [Test]
        public void ALogOfARunThatEndedWellHoldsNoError()
        {
            // as the log shows them while the steps run: RootView's own reading, then the EIC's word on its lines
            var generic = new RunLog();
            var eic = new RunLog();
            foreach (string line in RunThatEndedWell)
            {
                generic.Add(line);
                eic.Add(line, false, EICEventDisplay.LineKindOf);
            }
            Assert.That(generic.Errors, Is.EqualTo(12), "what bears an error's mark, read without the EIC");
            Assert.That(eic.Errors, Is.Zero, "every one of them known harmless");
            Assert.That(eic.Warnings, Is.EqualTo(2), "the warnings stay warnings");
            var lines = new RunLog.Line[RunThatEndedWell.Length];
            eic.CopyLast(lines, out _);
            Assert.That(lines.Count(one => one.Kind == LogLineKind.Quiet), Is.EqualTo(12), "shown grey");
            Assert.That(lines.First(one => one.Text.Contains("Install prefix")).Text, Does.EndWith("/envs/eic"), "the NULs of JANA2's banner taken out");
            Assert.That(EICEventDisplay.LineKindOf("Abort gap: 100 crossings"), Is.Null, "what the EIC does not know is RootView's to read");
            Assert.That(EICEventDisplay.LineKindOf(null), Is.Null);

            // what says a step cannot end well, whatever its marks
            Assert.That(EICEventDisplay.LineKindOf("  Message:  The candidate GNN /Users/someone/Software/eic-shell/share/models/candidate-gnn-20261209-prod12.onnx was trained with other reconstruction settings (/Users/someone/Software/eic-shell/share/models/candidate-gnn-20261209-prod12.settings.json):"),
                Is.EqualTo(LogLineKind.Error));
            Assert.That(EICEventDisplay.LineKindOf("ModuleNotFoundError: No module named 'ROOT'"), Is.EqualTo(LogLineKind.Error));
            Assert.That(EICEventDisplay.LineKindOf("docker: Cannot connect to the Docker daemon at unix:///var/run/docker.sock. Is the docker daemon running?"), Is.EqualTo(LogLineKind.Error));
            Assert.That(EICEventDisplay.LineKindOf("Unable to find image 'eic-shell-container:latest' locally"), Is.EqualTo(LogLineKind.Error));

            // the display's word is the same, whichever step
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                foreach (string line in RunThatEndedWell)
                    Assert.That(display.KindOfLogLine(null, line), Is.EqualTo(EICEventDisplay.LineKindOf(line)), line);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheEICNamesWhereRunInIsAsThePackageDoes()
        {
            // Run in and Set up are behind the Experiment section's Expand row: the EIC's texts name that place as the package's
            // own do, so that a status saying both names it one way
            string where = "(" + PipelineRunner.PipelineWhere + ")";
            IReadOnlyList<PipelineStep> steps = EICEventDisplay.StepsOf(string.Empty, false, false);
            Assert.That(EICEventDisplay.FailureSaid(steps[0], 1, "ModuleNotFoundError: No module named 'ROOT'"), Does.Contain("Set up " + where));
            // a program not found: the status is the package's own text, which names the place, then the EIC's, which says
            // whose the programs are without naming it again (as the runner joins them)
            const string notFound = "bash: line 1: eicrecon: command not found";
            string said = PipelineRunner.NotFoundSaid(notFound, steps[2].Program, null) + " " + EICEventDisplay.FailureSaid(steps[2], 127, notFound);
            Assert.That(said.Split(new[] { where }, StringSplitOptions.None).Length - 1, Is.EqualTo(1), said);
            Assert.That(said, Does.Contain("Run in's menu offers the conda environment").And.Contain("the local eic-shell image"));
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(display.CommandNote, Does.Contain("Run in " + where), "its note on its programs names Run in's place as the package does");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheScriptOfASetupRunsTheStepsAsRootViewWould()
        {
            if (!File.Exists("/bin/bash")) Assert.Ignore("The script runs in bash.");
            string project = TemporaryProject();
            string simulation = Path.Combine(project, "var", "data", "sim", "pions.edm4hep.root");
            string noise = Path.Combine(project, "var", "data", "sim", "noise.edm4hep.root");
            Pipeline plan = Pipeline.Plan(Declared(project, simulation, noise, parameters: "-Pjana:debug_plugin_loading=1 -Pname='a b'"));
            Assert.That(plan.Cannot, Is.Null);
            Assert.That(Ids(plan.Running), Is.EqualTo(new[] { "merge", "reconstruct" }));

            // stand-ins for the EIC's programs: each says its words into a log, and writes the file it is asked to
            string stubs = Path.Combine(temporary, "programs");
            Directory.CreateDirectory(stubs);
            const string Stub = "#!/bin/bash\n"
                + "name=$(basename \"$0\")\n"
                + "{ printf '%s' \"$name\"; for a in \"$@\"; do printf '|%s' \"$a\"; done; printf '\\n'; } >> \"$ARGV_LOG\"\n"
                + "prev=\"\"\n"
                + "for a in \"$@\"; do\n"
                + "  case \"$prev\" in -o|--outputFile) echo \"made by $name\" > \"$a\";; esac\n"
                + "  case \"$a\" in -Ppodio:output_file=*) echo \"made by $name\" > \"${a#-Ppodio:output_file=}\";; esac\n"
                + "  prev=$a\n"
                + "done\n";
            foreach (string program in new[] { "npsim", "timeframe_builder", "eicrecon" })
                File.WriteAllText(Path.Combine(stubs, program), Stub);
            Assert.That(Run("/bin/chmod", null, null, "+x", Path.Combine(stubs, "npsim"), Path.Combine(stubs, "timeframe_builder"), Path.Combine(stubs, "eicrecon")).Exit, Is.Zero);

            // the setup's script, beside the setup, as Write script… writes it
            string script = PipelineScript.Write(plan, new PipelineScript.Options
            {
                Title = "pions with noise", ProjectFromScript = "../../..", Written = new DateTime(2026, 12, 12, 16, 0, 0, DateTimeKind.Utc),
            });
            string setups = Path.Combine(project, "Assets", "EIC", "Setups");
            Directory.CreateDirectory(setups);
            string file = Path.Combine(setups, PipelineScript.FileName("pions with noise"));
            File.WriteAllText(file, script);

            // run where the programs are, as on the cluster
            string scriptLog = Path.Combine(temporary, "script.log");
            (int exit, string said) = Run("/bin/bash", stubs, scriptLog, file);
            Assert.That(exit, Is.Zero, said);

            // RootView's lines, as its runner runs them
            string rootViewLog = Path.Combine(temporary, "rootview.log");
            Directory.CreateDirectory(plan.WorkingFolder);
            foreach (PlannedStep step in plan.Running)
            {
                Assert.That(step.AsItRuns, Is.Not.Null, step.Step.Id);
                (int code, string output) = Run("/bin/bash", stubs, rootViewLog, "-c", step.AsItRuns);
                Assert.That(code, Is.Zero, step.Step.Id + ": " + output);
            }
            string ran = File.ReadAllText(rootViewLog);
            Assert.That(ran.Split('\n').Count(one => one.Length > 0), Is.EqualTo(2), "timeframe_builder, then EICrecon");
            Assert.That(File.ReadAllText(scriptLog), Is.EqualTo(ran), "the same programs, with the same words, in the same order");
            Assert.That(ran, Does.Contain("|-Pjana:debug_plugin_loading=1|-Pname=a b|"), "the parameters as written");

            // what the script kept of each step is read by RootView
            foreach (PlannedStep step in plan.Running)
            {
                StepRecord record = StepRecord.Read(step.RecordFile);
                Assert.That(record, Is.Not.Null, step.Step.Id);
                Assert.That((record.Step, record.State, record.By, record.Line, record.Exit), Is.EqualTo((step.Step.Id, StepRecord.Done, "script", step.Fingerprint, (int?)0)), step.Step.Id);
            }
        }

        // A program run to its end: its exit code and what it said (both streams), with the stand-ins first on PATH and their log.
        private static (int Exit, string Said) Run(string program, string stubs, string log, params string[] arguments)
        {
            var start = new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            if (stubs != null) start.Environment["PATH"] = stubs + ":" + (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin");
            if (log != null) start.Environment["ARGV_LOG"] = log;
            using (var run = System.Diagnostics.Process.Start(start))
            {
                var error = run.StandardError.ReadToEndAsync();
                string said = run.StandardOutput.ReadToEnd();
                Assert.That(run.WaitForExit(60000), Is.True, program);
                return (run.ExitCode, said + error.Result);
            }
        }

        private static EICEventDisplay Make(out GameObject holder)
        {
            holder = new GameObject("EIC display under test") { hideFlags = HideFlags.HideAndDontSave };
            var display = holder.AddComponent<EICEventDisplay>();
            display.SimulationFile = Simulation;
            display.NoiseFile = string.Empty;
            return display;
        }

        private static string RunIn(string shell, string line)
        {
            var start = new System.Diagnostics.ProcessStartInfo(shell) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(line);
            using (var run = System.Diagnostics.Process.Start(start))
            {
                string said = run.StandardOutput.ReadToEnd();
                Assert.That(run.WaitForExit(10000), Is.True, shell);
                return said;
            }
        }
    }
}
