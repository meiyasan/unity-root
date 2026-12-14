using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using UnityEngine.Serialization;

namespace EIC
{
    // The EIC's contract: the files and settings of its pipeline, its steps and the files each makes. Read from top to
    // bottom it is the chain: npsim, timeframe_builder, EICrecon, then EICrecon's GNN event builder with a trained model.
    // Your own variables are added in the Experiment section and kept with the setup. What the files hold (classes,
    // statuses, collections) is in EICEventDisplay.cs.
    public sealed partial class EICEventDisplay
    {
        // ---- the files: every serialized field of the display is here, in the order the table lists them ----

        [EventInput("Simulation", Required = true)]
        [Tooltip("npsim's output for the ePIC detector (EDM4hep, .edm4hep.root): the generated particles and what Geant4 made of them.")]
        public string SimulationFile;

        [EventInput("Noise", Placeholder = "noise")]
        [Tooltip("A simulation of background (npsim's output too: beam gas, synchrotron radiation…). Its events are laid over each event of the simulation at random times within the frame, by timeframe_builder, before EICrecon, which then reconstructs the two together. Shown apart from the simulation, as background.")]
        public string NoiseFile;

        [EventInput("Generation", Placeholder = "generation", Extension = "")]
        [Tooltip("Generated events npsim simulates first: HepMC3 (.hepmc3, .hepmc3.tree.root) or EDM4hep MCParticles (.edm4hep.root). Empty: the Simulation above is reconstructed as it is. A fired event's generation is written by RootView.")]
        public string GenerationFile;

        [EventInput("Segmented", Placeholder = "segmented")]
        [Tooltip("The GNN event builder's output (edm4eic.root): what Segment makes, here or on the cluster. Read on Segment's row shows it.")]
        public string SegmentedFile;

        [EventInput("GNN model", Placeholder = "gnn_model", Extension = "onnx")]
        [Tooltip("The event builder's trained candidate GNN (ONNX), its .settings.json beside it: eic-shell's share/models/candidate-gnn-20261209-prod12.onnx, say. With one, Segment runs here. The model brings the reconstruction settings it was trained with; prod12's are for frames of 2 µs (Frame 2000).")]
        public string GNNModelFile;

        /// <summary>The model eic-shell ships, under its folder (EIC_SHELL, else ~/Software/eic-shell).</summary>
        public const string ShippedModel = "share/models/candidate-gnn-20261209-prod12.onnx";

        // Whether the shipped model was put in GNN model once: a model taken out by hand stays out.
        [SerializeField, HideInInspector] private bool shippedModelOffered;

        /// <summary>eic-shell's model (<see cref="ShippedModel"/>) where it is on this computer; null where it is not.</summary>
        public static string ShippedModelPath()
        {
            string shell = Environment.GetEnvironmentVariable("EIC_SHELL");
            if (string.IsNullOrEmpty(shell))
                shell = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Software", "eic-shell");
            string model = System.IO.Path.Combine(shell, ShippedModel);
            return System.IO.File.Exists(model) ? model : null;
        }

        // GNN model empty and never filled: eic-shell's model, so Segment runs with the model the repository ships. Only for
        // a display kept in a saved scene: one made for a moment (DontSave, a test's) keeps what it was given.
        private void OfferShippedModel()
        {
            if (shippedModelOffered || !string.IsNullOrEmpty(GNNModelFile)) return;
            if ((gameObject.hideFlags & HideFlags.DontSave) != 0 || !gameObject.scene.IsValid() || string.IsNullOrEmpty(gameObject.scene.path)) return;
            string model = ShippedModelPath();
            if (model == null) return;
            GNNModelFile = model;
            shippedModelOffered = true;
        }

        protected override void OnValidate()
        {
            OfferShippedModel();
            base.OnValidate();
        }

        // ---- the settings ----

        [EventSetting("Noise events", Placeholder = "noise_events", UsedWith = nameof(NoiseFile))]
        [Tooltip("How many events of the noise are laid over each event of the simulation; 0: no noise.")]
        [Min(0)] public int NoiseEvents = 4;

        [EventSetting("Frame (ns)", Placeholder = "frame", UsedWith = nameof(NoiseFile))]
        [Tooltip("The time frame the noise is spread over at random. The frames Segment's event builder reads: its model is trained on frames of one length (prod12's: 2000 ns), and refuses another.")]
        [FormerlySerializedAs("FrameNs")]
        [Min(1)] public double Frame = 2000;

        [EventSetting("Seed", Placeholder = "seed", UsedWith = nameof(NoiseFile))]
        [Tooltip("The seed of the noise's random times; 0: another one each time.")]
        public int Seed = 1;

        [EventSetting("Detector config", Placeholder = "detector_config")]
        [Tooltip("The detector configuration npsim simulates in and EICrecon reconstructs in (DETECTOR_CONFIG: epic_craterlake, say); empty: the one your terminal has set (eic-shell sets one). The geometry shown (epic_craterlake_10x100, say) puts a fired event's hits where the detector is drawn.")]
        public string DetectorConfig = "";

        [EventSetting("Simulation options", Placeholder = "simulation_options", AsWritten = true)]
        [Tooltip("More of npsim's options, written into its line as on npsim's own: --random.seed 3 …")]
        public string SimulationOptions = "";

        [EventSetting("Parameters", Placeholder = "parameters", AsWritten = true)]
        [Tooltip("More of EICrecon's parameters, written into the command as on EICrecon's own: -Pname=value …")]
        public string Parameters = "";

        public override string EventFile => SimulationFile;

        // The collisions Fire takes: the scene's event file, EICrecon's output of deep inelastic
        // scattering, whose generated particles (and beams) are simulated again here.
        public override string CollisionFile => GetComponent<ExperimentScene>() is ExperimentScene scene ? scene.EventFile : null;

        // ---- the steps ----

        /// <summary>
        /// The EIC's chain, as the settings make it (<see cref="StepsOf"/>): Simulate (npsim), Merge (timeframe_builder),
        /// Reconstruct (EICrecon), then Segment (EICrecon's GNN event builder, with the GNN model chosen). Merge and
        /// Reconstruct joined are the EIC's command of before, word for word. Made once and given again while what they are
        /// made of stays as it is (<see cref="StepsMadeOf"/>): a window drawn asks for them a dozen times a pass, and each
        /// making was some 100 KB of garbage.
        /// </summary>
        public override IReadOnlyList<PipelineStep> Steps =>
            KeptSteps(StepsMadeOf, from => StepsOf(from.DetectorConfig, from.SimulationOptions, from.Parameters));

        /// <summary>
        /// What <see cref="StepsOf"/> makes the steps of, as the settings stand: the detector configuration as written, whether
        /// npsim's options and EICrecon's parameters of the user's are there. Everything else StepsOf reads is the EIC's own
        /// and never changes (the calorimeters kept, the collections Segment writes, the model's guard), and the values of the
        /// files and settings go into the lines as {placeholders}, filled in by the plan: the steps stay the same while this
        /// does.
        /// </summary>
        public (string DetectorConfig, bool SimulationOptions, bool Parameters) StepsMadeOf =>
            (DetectorConfig, !string.IsNullOrWhiteSpace(SimulationOptions), !string.IsNullOrWhiteSpace(Parameters));

        /// <summary>
        /// The EIC's chain as the settings make it, made anew at each call: with a detector configuration (empty: the one
        /// the shell has, DETECTOR_CONFIG), npsim's options of the user's or not, EICrecon's parameters of the user's or not.
        /// Static, so that it is read without a scene.
        /// <list type="number">
        /// <item>Simulate: npsim simulates the Generation file into the simulation ({generation} → {input}); on with a
        /// Generation file, and for a fired event, whose generation RootView writes.</item>
        /// <item>Merge: timeframe_builder lays the noise over each event at random times within the frame ({input},
        /// {noise} → {merged}), its particles' generator status offset by <see cref="StatusStep"/>, so that the display
        /// reads them back as background (<see cref="SourceStatusStep"/>). On with noise; off, EICrecon reads the
        /// simulation itself ({merged} is {input}).</item>
        /// <item>Reconstruct: EICrecon, every calorimeter's simulated hits kept (<see cref="KeptCollections"/>)
        /// ({merged} → {output}, which Read result reads). Always on.</item>
        /// <item>Segment: EICrecon's GNN event builder ({merged} → {segmented}): finds the collisions of each frame, sorts
        /// the frame's hits into them and says each one's class, with the trained model chosen ({gnn_model}, which brings
        /// its own reconstruction settings) and its frames' length as a guard ({frame}). On with a GNN model.</item>
        /// </list>
        /// </summary>
        public static IReadOnlyList<PipelineStep> StepsOf(string detectorConfig, bool simulationOptions, bool parameters)
        {
            bool configured = !string.IsNullOrWhiteSpace(detectorConfig);
            var simulation = new List<string>
            {
                "--compactFile \"${DETECTOR_PATH}/" + (configured ? "{detector_config}" : "${DETECTOR_CONFIG}") + ".xml\"",
                "--inputFiles {generation}",
                "--outputFile {input}",
                "--numberOfEvents {events}",
            };
            // the user's own options, as written, on npsim's line
            if (simulationOptions) simulation.Add("{simulation_options}");
            var simulate = new PipelineStep("simulate", "Simulate", "npsim")
            {
                Does = "Simulates the generated events in ePIC (npsim: DD4hep's Geant4), into what the detector scored (EDM4hep).",
                Line = CommandTemplate.Continued("npsim", simulation),
                Reads = { "generation" },
                Writes = { { "input", ".simulated.edm4hep.root", "the generated events simulated in ePIC" } },
                Takes = Stage.Generator,
                Makes = Stage.Simulation,
                OnlyWith = { "generation" },
                OffWhy = "No Generation file: the Simulation chosen above is used as it is (npsim runs for a fired event).",
                TimeoutSeconds = 6 * 3600,
            };
            var merge = new PipelineStep("merge", "Merge", "timeframe_builder")
            {
                Does = "Lays the noise over each event of the simulation at random times within the frame (timeframe_builder), its particles marked as background.",
                Line = MergeLine(true),
                Reads = { "input", "noise" },
                Writes = { { "merged", ".reconstructed.merged.edm4hep.root", "the simulation with the noise laid over it" } },
                Takes = Stage.Simulation,
                Makes = Stage.Simulation,
                OnlyWith = { "noise", "noise_events" },
                OffWhy = "No noise (no Noise file, or Noise events 0): EICrecon reads the simulation as it is.",
                OffGives = { ["merged"] = "input" },
                InCommand = true,
            };
            var reconstruct = new PipelineStep("reconstruct", "Reconstruct", "eicrecon")
            {
                Does = "Reconstructs the events as ePIC does (EICrecon): hits, clusters, tracks and particles, with the calorimeters' simulated hits kept beside them.",
                Line = ReconstructLine(configured, KeptCalorimeters, parameters),
                Reads = { "merged" },
                Writes = { { "output", ".reconstructed.root", "the reconstruction, which Read result reads" } },
                Takes = Stage.Simulation,
                Makes = Stage.Reconstruction,
                CanSwitch = false,
                InCommand = true,
            };
            var segment = new PipelineStep("segment", "Segment", "eicrecon")
            {
                Does = "The GNN event builder (EICrecon's eventbuilder): finds the collisions in each frame, sorts the frame's hits into them and says each one's class, with the GNN model chosen.",
                Line = SegmentLine(configured),
                Reads = { "merged" },
                Writes = { { "segmented", ".segmented.edm4eic.root", "each frame's hits sorted into the collisions they come from" } },
                Takes = Stage.Simulation,
                Makes = Stage.Reconstruction,
                OnlyWith = { "gnn_model" },
                OffWhy = "No GNN model: choose the event builder's trained model (.onnx) in Files, eic-shell's share/models/candidate-gnn-20261209-prod12.onnx say.",
                TimeoutSeconds = 6 * 3600,
                Check = ModelRefuses,
            };
            return new[] { simulate, merge, reconstruct, segment };
        }

        // The setting of a model's .settings.json the frames' length must be: the event builder refuses another.
        private const string ModelFrameSetting = "eventbuilder:unfolder:frame_shift_ns";

        /// <summary>
        /// Why Segment cannot run with its line's values, asked before the run starts: the frames' length (Frame) is not the
        /// one the GNN model was trained on, as its .settings.json beside it says (EICrecon's event builder refuses it once
        /// npsim, timeframe_builder and the reconstruction have run). Null: it can, or the model says nothing of it.
        /// </summary>
        public static string ModelRefuses(IReadOnlyDictionary<string, string> uses)
        {
            if (uses == null || !uses.TryGetValue("gnn_model", out string model) || string.IsNullOrWhiteSpace(model)) return null;
            if (!uses.TryGetValue("frame", out string written)
                || !double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out double frame)) return null;
            string settings = ModelSettingsFile(model.Trim());
            if (settings == null) return null;
            string text;
            try { text = File.ReadAllText(settings); }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException) { return null; }
            Match match = Regex.Match(text, "\"" + Regex.Escape(ModelFrameSetting) + "\"\\s*:\\s*\"?([-+0-9.eE]+)");
            if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double trained)) return null;
            if (Math.Abs(frame - trained) <= 1e-6 * Math.Max(1, Math.Abs(trained))) return null;
            string Ns(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
            return $"Frame is {Ns(frame)} ns, but the GNN model {Path.GetFileNameWithoutExtension(model)} was trained on frames of {Ns(trained)} ns "
                + $"({Path.GetFileName(settings)}): set Frame to {Ns(trained)}. Merge lays the noise in frames of that length, and the event builder refuses any other.";
        }

        // The .settings.json beside a model (x.onnx: x.settings.json); a relative path, from the project's folder. Null: none there.
        private static string ModelSettingsFile(string model)
        {
            if (!Path.IsPathRooted(model)) model = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? string.Empty, model);
            string settings = Path.Combine(Path.GetDirectoryName(model) ?? string.Empty, Path.GetFileNameWithoutExtension(model) + ".settings.json");
            return File.Exists(settings) ? settings : null;
        }

        // EICrecon's line for the event builder, one option a line, as eic-shell's docs/eicrecon-live-reconstruction.md runs
        // it: the event builder on, particle flow off (it does not run on candidates), at least 3 threads (its unfolder
        // refuses fewer), unknown parameters warned of only; the model, whose settings come with it, and the frames' length
        // given as the model's own (a model refuses a value other than its own: Frame must be the model's frames); the
        // collections written named one by one (the writer's default list does not hold on candidate events).
        private static string SegmentLine(bool configured)
        {
            string eicrecon = (configured ? "DETECTOR_CONFIG={detector_config} " : string.Empty) + "eicrecon";
            var options = new List<string>
            {
                "-Ppodio:output_file={segmented}", "-Pjana:nevents={events}",
                "-Peventbuilder=true", "-Pplugins=eventbuilder", "-Pplugins_to_ignore=particle_flow",
                "-Pnthreads=8", "-Pjana:parameter_strictness=1",
                "-Peventbuilder:unfolder:frame_shift_ns={frame}",
                "-Peventbuilder:candidate_gnn:onnx_model={gnn_model}",
                "-Ppodio:output_collections=" + string.Join(",", SegmentedCollections),
                "{merged}",
            };
            return CommandTemplate.Continued(eicrecon, options);
        }

        /// <summary>
        /// What Segment writes of each candidate event, as EICrecon's event builder makes them (eventbuilder.cc, e9dcc4185):
        /// its headers and the GNN's verdict (<see cref="Classifier"/>), the particles, the hits the GNN scores
        /// (<see cref="SegmentedHits"/>, in its order), each tracker's raw hits, their links and the simulated hits the links
        /// point to (so that a hit's truth reaches its particle), the TOF's shared links, the calorimeters' raw hits' links,
        /// clusters and their associations, and the tracks found on the candidate.
        /// </summary>
        public static IReadOnlyList<string> SegmentedCollections => Segmented();

        // The trackers' readouts as their raw hits, links and simulated hits are named (SiBarrel, where the reconstructed
        // hits say SiBarrelTracker); the calorimeters that make clusters on candidates.
        private static readonly string[] SegmentedTrackerReadouts =
        {
            "SiBarrelVertex", "SiBarrel", "SiEndcapTracker", "ForwardRomanPot", "B0Tracker", "MPGDBarrel", "OuterMPGDBarrel",
            "BackwardMPGDEndcap", "ForwardMPGDEndcap", "TOFBarrel", "TOFEndcap",
        };

        private static readonly string[] SegmentedCalorimeters =
        {
            "EcalBarrelScFi", "EcalBarrelImaging", "EcalEndcapN", "EcalEndcapP", "EcalFarForwardZDC", "B0ECal", "HcalBarrel",
            "HcalEndcapN", "HcalEndcapPInsert", "HcalFarForwardZDC", "LFHCAL",
        };

        private static readonly string[] SegmentedClusters =
        {
            "B0ECal", "EcalBarrel", "EcalEndcapN", "EcalEndcapP", "HcalBarrel", "HcalEndcapPInsert", "LFHCAL", "EcalFarForwardZDC",
            "HcalFarForwardZDC",
        };

        private static List<string> Segmented()
        {
            var names = new List<string>
            {
                "EventHeader", "EventBuilderInfo", "EventBuilderFrameInfo", "CollisionInfo", "CandidateFrameContext",
                "CandidateGNNScores", "CandidateGNNLambdaK", "CandidateGNNLabel", "CandidateGNNSegmentation",
                "CandidateGNNSegmentationTruth", "MCParticles",
            };
            names.AddRange(SegmentedHits);
            foreach (string readout in SegmentedTrackerReadouts)
                names.AddRange(new[] { readout + "RawHits", readout + "RawHitLinks", readout + "SimHits" });
            names.AddRange(new[] { "TOFBarrelSharedRawHitLinks", "TOFEndcapSharedRawHitLinks", "TOFBarrelSharedSimHits", "TOFEndcapSharedSimHits", "TOFBarrelClusterHits", "TOFEndcapClusterHits" });
            foreach (string calorimeter in SegmentedCalorimeters) names.Add(calorimeter + "RawHitLinks");
            foreach (string calorimeter in SegmentedClusters) names.AddRange(new[] { calorimeter + "Clusters", calorimeter + "ClusterAssociations" });
            names.AddRange(new[] { "CentralCKFTracks", "CentralCKFTrackAssociations" });
            return names;
        }

        // timeframe_builder's line, one option a line, in the order the EIC's command has always had them: the noise's
        // particles set apart by their status or not (the command of before did not).
        private static string MergeLine(bool backgroundApart)
        {
            var options = new List<string>
            {
                "-n {events}", "-d {frame}", "--random-seed {seed}",
                "--source:signal:input_files {input}", "--source:signal:static_events true", "--source:signal:events_per_frame 1",
                "--source:noise:input_files {noise}", "--source:noise:static_events true", "--source:noise:events_per_frame {noise_events}",
                "--source:noise:repeat_on_eof true",
            };
            if (backgroundApart) options.Add("--source:noise:status_offset " + StatusStep.ToString(CultureInfo.InvariantCulture));
            options.Add("-o {merged}");
            return CommandTemplate.Continued("timeframe_builder", options);
        }

        // EICrecon's line, one option a line: in a configuration of the user's or the shell's, these calorimeters' simulated
        // hits kept (null: none), the user's parameters or not; it reads {merged}.
        private static string ReconstructLine(bool configured, string[] keptCalorimeters, bool parameters)
        {
            string eicrecon = (configured ? "DETECTOR_CONFIG={detector_config} " : string.Empty) + "eicrecon";
            var options = new List<string> { "-Ppodio:output_file={output}", "-Pjana:nevents={events}" };
            if (keptCalorimeters != null) options.Add(Kept(keptCalorimeters));
            // the user's own parameters, as written, on EICrecon's line
            if (parameters) options.Add("{parameters}");
            options.Add("{merged}");
            return CommandTemplate.Continued(eicrecon, options);
        }

        public override IReadOnlyList<string> FileEndings => Endings;

        /// <summary>What a file's name loses to name a run, longest first: the endings of the EIC's formats (EDM4hep, EDM4eic, HepMC3).</summary>
        public static readonly IReadOnlyList<string> Endings = Array.AsReadOnly(new[]
        {
            ".hepmc3.tree.root", ".edm4hep.root", ".edm4eic.root", ".hepmc3.bz2", ".hepmc3.gz", ".hepmc3.xz", ".hepmc.bz2",
            ".hepmc.gz", ".hepmc.xz", ".hepmc3", ".hepmc", ".root", ".sio",
        });

        // ---- where the steps run ----

        // The line that gives npsim ROOT's Python in the eic-shell image, whose login shell leaves PYTHONPATH empty.
        private const string RootPython = "export PYTHONPATH=/opt/local/lib/root${PYTHONPATH:+:$PYTHONPATH}";

        // Where Run in and Set up are set, named as the package's own texts name it: the Viewer's Experiment section,
        // behind its Expand row, in its Pipeline block.
        private const string PipelineWhere = Where.ViewerExperiment + " > Expand > Pipeline";

        /// <summary>
        /// The eic-shell image already on this computer, as Run in's menu offers it: each step's line in a container of
        /// it (Docker), never pulled, the project's folder seen at its own place, Python's lines written as they come
        /// (PYTHONUNBUFFERED, which the runner sets for the steps it starts but which does not reach into a container by
        /// itself); Set up gives npsim ROOT's Python. Offered only: it runs only once the user picks it.
        /// </summary>
        public static RunnerSuggestion LocalImage => new RunnerSuggestion
        {
            Name = "The local eic-shell image (Docker, never pulled)",
            RunIn = "docker run --rm --init --pull never --platform linux/amd64 -e PYTHONUNBUFFERED=1 -v \"{project}:{project}\" eic-shell-container:latest bash -lc {line}",
            SetUp = RootPython,
            Note = "The eic-shell image already on this computer: it is never pulled. Only the project's folder is seen inside it, at the same place. Set up gives npsim ROOT's Python, which a login shell of this image leaves out; --init lets Stop reach the program; PYTHONUNBUFFERED=1 has npsim's lines shown as they come.",
        };

        // The conda setup's script: its folder from EIC_SHELL, else where it is cloned on this computer.
        private const string CondaSetUp = "source \"${EIC_SHELL:-$HOME/Software/eic-shell}/setup.sh\"";

        /// <summary>
        /// The conda environment set up by eic-shell's setup.sh, as Run in's menu offers it: each step's line in bash, after
        /// setup.sh (npsim and the ePIC geometry from hep-forge, timeframe_builder and EICrecon built from its vendor/, the
        /// login shell's other ROOT left out). No container. Offered only: it runs only once the user picks it.
        /// </summary>
        public static RunnerSuggestion CondaEnvironment => new RunnerSuggestion
        {
            Name = "The conda environment (eic-shell's setup.sh, no container)",
            RunIn = "bash -c {line}",
            SetUp = CondaSetUp,
            Note = "Each step in bash on this computer, after setup.sh: the conda environment it activates has npsim and the ePIC geometry; timeframe_builder and EICrecon are the ones its vendor/ built (./setup.sh init, once). Its folder: EIC_SHELL, else ~/Software/eic-shell.",
        };

        public override IEnumerable<RunnerSuggestion> SuggestedRunners => new[] { CondaEnvironment, LocalImage };

        public override string CommandNote =>
            "npsim, timeframe_builder and eicrecon must be found: in the login shell, or through Run in (" + PipelineWhere + ").";

        public override string SaidOfFailure(PlannedStep step, int exit, string logEnd) => FailureSaid(step?.Step, exit, logEnd);

        public override LogLineKind? KindOfLogLine(PlannedStep step, string line) => LineKindOf(line);

        // What every run that ends well writes, though it says error: EICrecon's far-forward and low-Q² factories finding no
        // beam proton or electron in a collision that has none (and the collections made from them, left out), cell IDs of
        // the vertex and MPGD layers that the geometry has no volume for (DD4hep's VolumeManager, and the hits' factories
        // after it), and the branches timeframe_builder asks of a simulation that npsim does not write.
        private static readonly string[] HarmlessLines =
        {
            "No beam protons found", "No beam electrons found", "Omitting PODIO collection", "Failed to search Volume context",
            "Failed to get position and dimension for cell ID", "TChain::SetBranchAddress>: unknown branch",
        };

        // What says a step cannot end well, whatever marks it bears: the GNN model's guard, a Python module missing (npsim
        // without ROOT's Python), Docker not running, the image not on this computer (FailureSaid says what to do).
        private static readonly string[] FatalLines =
        {
            "was trained with other reconstruction settings", "No module named", "Cannot connect to the Docker daemon", "Unable to find image",
        };

        /// <summary>
        /// What a line of the EIC's steps' logs is, as the EIC knows it: <see cref="LogLineKind.Error"/> for one that says the
        /// step cannot end well, <see cref="LogLineKind.Quiet"/> for one every run that ends well writes though it says error;
        /// null: as RootView reads it. Plain work on the string: it is called off the main thread, for each line.
        /// </summary>
        public static LogLineKind? LineKindOf(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            foreach (string fatal in FatalLines)
                if (Holds(line, fatal)) return LogLineKind.Error;
            foreach (string harmless in HarmlessLines)
                if (Holds(line, harmless)) return LogLineKind.Quiet;
            return null;
        }

        /// <summary>
        /// What the EIC knows of a step's failure from its exit code and the end of its log; null: nothing more. npsim
        /// without ROOT's Python: the line for Set up. The image not on this computer: RootView never pulls it. Docker
        /// not running. The detector's description not found: Detector config, or DETECTOR_PATH. A program not found:
        /// they are eic-shell's.
        /// </summary>
        public static string FailureSaid(PipelineStep step, int exit, string logEnd)
        {
            string log = logEnd ?? string.Empty;
            string program = step?.Program ?? step?.Title ?? "The step";
            if (Holds(log, "No module named 'ROOT'") || Holds(log, "No module named ROOT"))
                return $"{program} needs ROOT's Python: add to Set up ({PipelineWhere}): {RootPython}";
            if (Holds(log, "Unable to find image") || Holds(log, "No such image"))
                return "The eic-shell image is not on this computer, and RootView never pulls it: name the image you have in Run in, or get it yourself.";
            if (Holds(log, "Cannot connect to the Docker daemon") || Holds(log, "Is the docker daemon running"))
                return "Docker is not running: start it, or choose another Run in.";
            // the event builder's guard: a setting given with another value than the model was trained with
            if (Holds(log, "was trained with other reconstruction settings"))
                return "The GNN model was trained with other settings than the line gives (EICrecon's log names each): Frame must be the length of its frames (2000 ns for prod12).";
            foreach (string line in log.Split('\n'))
                if (Holds(line, ".xml") && (Holds(line, "does not exist") || Holds(line, "not found") || Holds(line, "No such file") || Holds(line, "Could not find")))
                    return "The detector's description was not found: set Detector config to one of ePIC's (epic_craterlake_10x100, say), or check DETECTOR_PATH where the step runs.";
            // said after the package's own text for a program not found, which names where Run in is: not named twice
            if (exit == 127)
                return "npsim, timeframe_builder and eicrecon: Run in's menu offers the conda environment eic-shell's setup.sh sets up, and the local eic-shell image.";
            return null;
        }

        private static bool Holds(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        // ---- the command of before (setups and scenes that kept it) ----

        /// <summary>
        /// The EIC's command as it was before EICrecon was asked to keep the calorimeters' simulated hits
        /// (<see cref="KeptCollections"/>) and timeframe_builder to set the background apart (status_offset),
        /// and while EICrecon kept those of four calorimeters only: a setup or scene that kept one of those was
        /// never the user's.
        /// </summary>
        public override IEnumerable<string> FormerDefaultCommands => new[] { Former(null, false), Former(FormerKeptCalorimeters, false), Former(FormerKeptCalorimeters, true) };

        // The command as it was, with these calorimeters' simulated hits kept (null: none) and the background's status offset
        // or not, made with the settings of now: Merge (with noise, as its OnlyWith says) and Reconstruct joined.
        private string Former(string[] keptCalorimeters, bool backgroundApart)
        {
            string reconstruct = ReconstructLine(!string.IsNullOrWhiteSpace(DetectorConfig), keptCalorimeters, !string.IsNullOrWhiteSpace(Parameters));
            return IsSet("noise") && IsSet("noise_events")
                ? Pipeline.Joined(new[] { MergeLine(backgroundApart), reconstruct })
                : CommandTemplate.Rename(reconstruct, "merged", "input");
        }

        // The calorimeters whose simulated hits EICrecon leaves out of its output by default: every one of
        // them, each with its raw hits' links (EICrecon has RawHitLinks for each). Without them the file holds
        // nothing to hold these calorimeters' reconstructed hits against; with them, and the raw hits' links to
        // them, each reconstructed hit is compared with the simulated hit of its cell, and the towers of the two
        // stand side by side.
        private static readonly string[] KeptCalorimeters =
        {
            "HcalBarrel", "EcalEndcapP", "EcalEndcapN", "HcalEndcapN", "EcalBarrelScFi", "EcalBarrelImaging", "LFHCAL",
            "HcalEndcapPInsert", "B0ECal", "EcalFarForwardZDC", "HcalFarForwardZDC",
        };

        // Those it was asked to keep before: four of them.
        private static readonly string[] FormerKeptCalorimeters = { "HcalBarrel", "EcalEndcapP", "EcalEndcapN", "HcalEndcapN" };

        /// <summary>
        /// EICrecon's option that adds the calorimeters' simulated hits, their contributions and their raw
        /// hits' links to them (<see cref="KeptCalorimeters"/>) to the collections it writes. A name EICrecon
        /// does not have is left out, with a warning of its own.
        /// </summary>
        public static string KeptCollections => Kept(KeptCalorimeters);

        private static string Kept(string[] calorimeters)
        {
            var names = new List<string>();
            foreach (string c in calorimeters)
                names.AddRange(new[] { c + "Hits", c + "HitsContributions", c + "RawHitAssociations", c + "RawHitLinks" });
            return "-Ppodio:output_include_collections=" + string.Join(",", names);
        }
    }
}
