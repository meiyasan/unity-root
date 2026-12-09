using System.Collections.Generic;
using System.IO;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using UnityEngine.Serialization;

namespace EIC
{
    /// <summary>
    /// The EIC's event display: a simulation of the ePIC detector (npsim's output, EDM4hep) shown as it
    /// is — its generation and its simulation — and reconstructed by EICrecon, as a command line run where
    /// EICrecon is installed (inside eic-shell, or with a build of its own). The reconstruction is made
    /// from that very simulation, so the three stages are of the same events.
    /// </summary>
    [AddComponentMenu("EIC/EIC Event Display")]
    public sealed class EICEventDisplay : EventDisplay
    {
        [EventInput("Simulation", Required = true)]
        [Tooltip("npsim's output for the ePIC detector (EDM4hep, .edm4hep.root): the generated particles and what Geant4 made of them.")]
        public string SimulationFile;

        [EventInput("Noise", Placeholder = "noise")]
        [Tooltip("A simulation of background (npsim's output too: beam gas, synchrotron radiation…). Its events are laid over each event of the simulation at random times within the frame, by timeframe_builder, before EICrecon, which then reconstructs the two together. Shown apart from the simulation, as background.")]
        public string NoiseFile;

        [EventSetting("Noise events", Placeholder = "noise_events", UsedWith = nameof(NoiseFile))]
        [Tooltip("How many events of the noise are laid over each event of the simulation; 0: no noise.")]
        [Min(0)] public int NoiseEvents = 4;

        [EventSetting("Frame (ns)", Placeholder = "frame", UsedWith = nameof(NoiseFile))]
        [Tooltip("The time frame the noise is spread over at random.")]
        [FormerlySerializedAs("FrameNs")]
        [Min(1)] public double Frame = 200;

        [EventSetting("Seed", Placeholder = "seed", UsedWith = nameof(NoiseFile))]
        [Tooltip("The seed of the noise's random times; 0: another one each time.")]
        public int Seed = 1;

        [EventSetting("Detector config", Placeholder = "detector_config")]
        [Tooltip("The detector configuration EICrecon reconstructs in (DETECTOR_CONFIG: epic_craterlake, say); empty: the one your terminal has set (eic-shell sets one).")]
        public string DetectorConfig = "";

        [EventSetting("Parameters", Placeholder = "parameters", AsWritten = true)]
        [Tooltip("More of EICrecon's parameters, written into the command as on EICrecon's own: -Pname=value …")]
        public string Parameters = "";

        public override string Experiment => "EIC";

        // The classes of physics of the event builder's candidate GNN, by its number: 0-based, as the
        // first of CandidateGNNLabel's weights gives it. They are the streaming-readout campaign's
        // processes too, each the directory name of its samples (a status's class, below, is its stream
        // − 10 in this list). The one list of them: the scheme of the statuses is made from it.
        private static readonly string[] Classes =
        {
            "ncdisq1", "ncdisq10", "ncdisq100", "ncdisq1000", "ccdisq100", "ccdisq1000", "ddis", "dvcs", "ddvcs",
            "dvmp", "dempq3to10", "dempq10to20", "dempq20to35", "tcs", "jpsi", "jpsiphoto", "urho", "cohrho", "upi0",
            "upsilon", "mesonsf", "cohphi", "rho", "spectroscopy", "omega", "photoprod",
        };

        // The background's sources, by their stream (a status of 1000 × stream + code): 1 the noise
        // timeframe_builder lays over the simulation here (StatusStep), then the machine's (2 synchrotron
        // radiation … 6 proton beam gas).
        private static readonly string[] Bands =
        {
            "noise", "synchrotron radiation", "electron beam gas", "Coulomb", "Touschek", "proton beam gas",
        };

        // The hit collections the GNN's numbers per hit are of, in their order: the 21 of the event builder,
        // then the Roman pots' (in the files that have them). A file without the Roman pots' hits still has
        // numbers for them at the end: those are left over, and not read.
        private static readonly string[] SegmentedHits =
        {
            "SiBarrelVertexRecHits", "SiBarrelTrackerRecHits", "SiEndcapTrackerRecHits", "B0TrackerRecHits",
            "MPGDBarrelRecHits", "OuterMPGDBarrelRecHits", "BackwardMPGDEndcapRecHits", "ForwardMPGDEndcapRecHits",
            "TOFBarrelRecHits", "TOFEndcapRecHits", "EcalBarrelScFiRecHits", "EcalBarrelImagingRecHits",
            "EcalEndcapNRecHits", "EcalEndcapPRecHits", "EcalFarForwardZDCRecHits", "B0ECalRecHits",
            "HcalBarrelRecHits", "HcalEndcapNRecHits", "HcalEndcapPInsertRecHits", "HcalFarForwardZDCRecHits",
            "LFHCALRecHits", "ForwardRomanPotRecHits",
        };

        // The event builder's candidate GNN (CandidateGNN_factory in EICrecon's event builder), as its
        // files hold it: EDM4hep event headers, whose weights (a vector member, "_CandidateGNNLabel_weights")
        // are the numbers, read whole. Kept here rather than as settings of the display, so that a saved
        // setup does not change with them.
        //   CandidateGNNLabel             [class, P(class), P(fake), collisions (4: four or more), accepted]:
        //                                 the class (Classes) is weights[0], its probability weights[1].
        //   CandidateGNNSegmentation      one number per hit, in the order of SegmentedHits: -1 not scored
        //                                 (the model does not use the silicon's hits), 0 rejected, 1, 2, 3+
        //                                 the candidate's collisions.
        //   CandidateGNNSegmentationTruth the same order, the truth: 0 none of the candidate's collisions
        //                                 (background, or a collision of a neighbouring frame), 1, 2, 3+. In
        //                                 the files of split candidates it is numbered again (1 the split
        //                                 event's own collision) while the prediction keeps the candidate's
        //                                 numbers: the two are matched by the hits they share.
        // (CandidateGNNScores, [P(fake), P(class 0) … P(class 25)], is not read: the label says the class taken.)
        private static readonly VerdictLayout CandidateGNN = new VerdictLayout
        {
            Classifier = "GNN",
            ClassCollection = "CandidateGNNLabel", ClassField = "weights[0]", ProbabilityField = "weights[1]", ClassNames = Classes,
            SegmentationCollection = "CandidateGNNSegmentation", SlotField = "weights", SegmentationHits = SegmentedHits,
            TruthCollection = "CandidateGNNSegmentationTruth", TruthSlotField = "weights",
        };

        public override VerdictLayout Classifier => CandidateGNN;

        /// <summary>
        /// The streaming-readout campaign's ground truth, in each particle's generator status: 1000 × its
        /// stream + its code (to 999). Streams 10 and up are the processes of physics, a status's class its
        /// stream − 10 in the GNN's list (10 ncdisq1 … 35 photoprod); streams 1 to 6 the background's sources
        /// (1 the noise timeframe_builder lays over the simulation here, 2 synchrotron radiation … 6 proton
        /// beam gas); stream 0 the generator's own code, nothing said. A collision of the frame would be
        /// 1 000 000 × it more; the statuses say none (the raw hits' links do, apart), so each process is a
        /// collision of its own. The largest status, 35 999, fits in the 16 bits npsim keeps (DD4hep's
        /// Geant4Particle::genStatus): nothing is lost, nothing to recover.
        /// </summary>
        public static readonly GeneratorStatusCode Campaign = new GeneratorStatusCode
        {
            ClassStep = StatusStep, FirstClassAt = 10 * StatusStep, BandStep = StatusStep, SlotStep = 1000000,
            ClassNames = WithBackground(Classes), BandNames = Bands,
        };

        // The classes of a status: 0 the background, then the GNN's, each one up.
        private static string[] WithBackground(string[] classes)
        {
            var all = new string[classes.Length + 1];
            all[0] = "background";
            System.Array.Copy(classes, 0, all, 1, classes.Length);
            return all;
        }

        public override GeneratorStatusCode StatusCode => Campaign;

        /// <summary>
        /// The campaign's classes of deep inelastic scattering a collision's true kinematics fall in, by the
        /// least Q² of each class's samples (its name: ncdisq10 from 10 GeV²). The samples overlap, so a
        /// collision of Q² 50 GeV² can be of ncdisq1 or ncdisq10: both are said. Under 1 GeV², photoproduction.
        /// A hadron come out whole (exclusive or diffractive: ddis, dvcs, dvmp, tcs…) is not told by its
        /// kinematics alone: none is said.
        /// </summary>
        public static IReadOnlyList<string> CampaignClasses(Kinematics k)
        {
            var classes = new List<string>();
            if (k == null || k.HadronWhole) return classes;
            if (k.ChargedCurrent)
            {
                if (k.Q2 >= 100) classes.Add("ccdisq100");
                if (k.Q2 >= 1000) classes.Add("ccdisq1000");
                return classes;
            }
            if (k.Q2 < Kinematics.PhotoproductionQ2) classes.Add("photoprod");
            foreach (int least in new[] { 1, 10, 100, 1000 })
                if (k.Q2 >= least) classes.Add("ncdisq" + least);
            return classes;
        }

        public override IReadOnlyList<string> ClassesOf(Kinematics k) => CampaignClasses(k);
        public override string EventFile => SimulationFile;

        // The collisions Fire takes: the scene's event file, EICrecon's output of deep inelastic
        // scattering, whose generated particles (and beams) are simulated again here.
        public override string CollisionFile => GetComponent<ExperimentScene>() is ExperimentScene scene ? scene.EventFile : null;

        /// <summary>
        /// EICrecon on the simulation; with noise, timeframe_builder first lays the noise over each event
        /// at random times, into a file beside the output ({merged}), which EICrecon then reconstructs. One
        /// option a line, so that the command reads as a list. The builder marks the noise's particles by
        /// <see cref="StatusStep"/> on their generator status, and the display reads them back as background,
        /// apart from the simulation's own (<see cref="SourceStatusStep"/>).
        /// </summary>
        public override string DefaultCommand => Made(true, true);

        /// <summary>
        /// The EIC's command as it was before EICrecon was asked to keep the calorimeters' simulated hits
        /// (<see cref="KeptCollections"/>) and timeframe_builder to set the background apart
        /// (status_offset): a setup or scene that kept one of those was never the user's.
        /// </summary>
        public override IEnumerable<string> FormerDefaultCommands => new[] { Made(false, false), Made(true, false) };

        // The command, with or without the calorimeters' collections kept and the background's status offset.
        private string Made(bool keepCalorimeters, bool backgroundApart)
        {
            string eicrecon = (string.IsNullOrWhiteSpace(DetectorConfig) ? string.Empty : "DETECTOR_CONFIG={detector_config} ") + "eicrecon";
            var recon = new List<string> { "-Ppodio:output_file={output}", "-Pjana:nevents={events}" };
            if (keepCalorimeters) recon.Add(KeptCollections);
            // the user's own parameters, as written, on EICrecon's line
            if (!string.IsNullOrWhiteSpace(Parameters)) recon.Add("{parameters}");
            if (!WithNoise)
            {
                recon.Add("{input}");
                return CommandTemplate.Continued(eicrecon, recon);
            }
            recon.Add("{merged}");
            var merge = new List<string>
            {
                "-n {events}", "-d {frame}", "--random-seed {seed}",
                "--source:signal:input_files {input}", "--source:signal:static_events true", "--source:signal:events_per_frame 1",
                "--source:noise:input_files {noise}", "--source:noise:static_events true", "--source:noise:events_per_frame {noise_events}",
                "--source:noise:repeat_on_eof true",
            };
            if (backgroundApart) merge.Add("--source:noise:status_offset " + StatusStep.ToString(System.Globalization.CultureInfo.InvariantCulture));
            merge.Add("-o {merged} &&");
            return CommandTemplate.Continued("timeframe_builder", merge) + " \\\n" + CommandTemplate.Continued(eicrecon, recon);
        }

        // The calorimeters whose simulated hits EICrecon leaves out of its output by default. Without them
        // the file holds nothing to hold these calorimeters' reconstructed hits against; with them, and
        // the raw hits' links to them, each reconstructed hit is compared with the simulated hit of its cell.
        private static readonly string[] KeptCalorimeters = { "HcalBarrel", "EcalEndcapP", "EcalEndcapN", "HcalEndcapN" };

        /// <summary>
        /// EICrecon's option that adds the calorimeters' simulated hits, their contributions and their raw
        /// hits' links to them (<see cref="KeptCalorimeters"/>) to the collections it writes. A name EICrecon
        /// does not have is left out, with a warning of its own.
        /// </summary>
        public static string KeptCollections
        {
            get
            {
                var names = new List<string>();
                foreach (string c in KeptCalorimeters)
                    names.AddRange(new[] { c + "Hits", c + "HitsContributions", c + "RawHitAssociations", c + "RawHitLinks" });
                return "-Ppodio:output_include_collections=" + string.Join(",", names);
            }
        }

        // ePIC's convention for what is merged into an event (its timeframe builder's configurations): each
        // source of background offsets its particles' generator status by a multiple of 1000 (synchrotron
        // radiation 2000, bremsstrahlung beam gas 3000, ... hadron beam gas 6000). The noise laid over the
        // simulation here is source 1.
        private const int StatusStep = 1000;

        public override int SourceStatusStep => StatusStep;

        public override string CommandNote =>
            "eicrecon and, with noise, timeframe_builder must be on the terminal's PATH: inside eic-shell, or with your own EICrecon set up.";

        // The simulation with the noise laid over it, written beside the reconstruction.
        protected override IEnumerable<CommandVariable> MoreVariables(string output)
        {
            yield return CommandVariable.Computed("merged",
                string.IsNullOrEmpty(output) ? string.Empty : Path.Combine(Path.GetDirectoryName(output) ?? string.Empty, Path.GetFileNameWithoutExtension(output) + ".merged.edm4hep.root"),
                "The simulation with the noise laid over it: timeframe_builder writes it beside the reconstruction, EICrecon reads it. Its full path.");
        }

        // EICrecon adds the electronics noise of the silicon trackers to what it digitises
        // (SiBarrelNoiseRawHits, SiEndcapTrackerNoiseRawHits, SiBarrelVertexNoiseRawHits…).
        public override bool HoldsNoise(string collection) =>
            collection != null && collection.StartsWith("Si", System.StringComparison.Ordinal) && collection.EndsWith("RecHits", System.StringComparison.Ordinal);

        // ePIC's own types that are known here and hold nothing an event display draws: raw signals without a
        // place in space, and numbers about the whole event. (A type is taken off this list of "other" when it
        // is read as something drawn.)
        private static readonly string[] NotDrawn =
        {
            "edm4eic::RawTrackerHitData", "edm4eic::RawCALOROCHitData", "edm4hep::RawCalorimeterHitData", "edm4eic::SimPulseData",
            "edm4eic::InclusiveKinematicsData", "edm4eic::HadronicFinalStateData",
        };

        public override IEnumerable<KeyValuePair<string, string>> Types
        {
            get
            {
                foreach (string type in NotDrawn) yield return new KeyValuePair<string, string>(type, "other");
            }
        }

        private bool WithNoise => !string.IsNullOrEmpty(NoiseFile) && NoiseEvents > 0;
    }
}
