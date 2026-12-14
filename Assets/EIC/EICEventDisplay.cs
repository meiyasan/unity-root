using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace EIC
{
    /// <summary>
    /// The EIC's event display: a simulation of the ePIC detector (npsim's output, EDM4hep) shown as it
    /// is — its generation and its simulation — and reconstructed by EICrecon, as a command line run where
    /// EICrecon is installed (inside eic-shell, or with a build of its own). The reconstruction is made
    /// from that very simulation, so the three stages are of the same events. Its files, settings and steps
    /// (npsim, timeframe_builder, EICrecon, the GNN event builder) are in EICEventDisplay.Contract.cs; what the
    /// files hold is here.
    /// </summary>
    [AddComponentMenu("EIC/EIC Event Display")]
    public sealed partial class EICEventDisplay : EventDisplay
    {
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

        // What each class is, in words, for the tooltips (the lists keep the short names): place for place with Classes,
        // the campaign's samples by their directory names, a "u" before a meson for its ultra-peripheral production. One
        // whose name says all there is (spectroscopy) has none.
        private static string TitleOf(string name)
        {
            switch (name)
            {
                case "ncdisq1": return "NC DIS, Q² ≥ 1 GeV²";
                case "ncdisq10": return "NC DIS, Q² ≥ 10 GeV²";
                case "ncdisq100": return "NC DIS, Q² ≥ 100 GeV²";
                case "ncdisq1000": return "NC DIS, Q² ≥ 1000 GeV²";
                case "ccdisq100": return "CC DIS, Q² ≥ 100 GeV²";
                case "ccdisq1000": return "CC DIS, Q² ≥ 1000 GeV²";
                case "ddis": return "diffractive DIS";
                case "dvcs": return "deeply virtual Compton scattering";
                case "ddvcs": return "double deeply virtual Compton scattering";
                case "dvmp": return "deeply virtual meson production";
                case "dempq3to10": return "deep exclusive meson production, Q² 3–10 GeV²";
                case "dempq10to20": return "deep exclusive meson production, Q² 10–20 GeV²";
                case "dempq20to35": return "deep exclusive meson production, Q² 20–35 GeV²";
                case "tcs": return "timelike Compton scattering";
                case "jpsi": return "J/ψ production";
                case "jpsiphoto": return "J/ψ photoproduction";
                case "urho": return "ultra-peripheral ρ";
                case "cohrho": return "coherent ρ production";
                case "upi0": return "ultra-peripheral π⁰";
                case "upsilon": return "Υ production";
                case "mesonsf": return "meson structure functions";
                case "cohphi": return "coherent φ production";
                case "rho": return "ρ production";
                case "omega": return "ω production";
                case "photoprod": return "photoproduction, Q² < 1 GeV²";
                default: return string.Empty;
            }
        }

        private static string[] TitlesOf(string[] classes)
        {
            var titles = new string[classes.Length];
            for (int i = 0; i < classes.Length; i++) titles[i] = TitleOf(classes[i]);
            return titles;
        }

        // The background's sources, by their stream (a status of 1000 × stream + code): 1 the noise
        // timeframe_builder lays over the simulation here (StatusStep), then the machine's (2 synchrotron
        // radiation … 6 proton beam gas).
        private static readonly string[] Bands =
        {
            "noise", "synchrotron radiation", "electron beam gas", "Coulomb", "Touschek", "proton beam gas",
        };

        // The hit collections the GNN's numbers per hit are of, in their order (CandidateGNN_factory's): its 11
        // trackers, the Roman pots fourth, then its 11 calorimeters. One number for each hit a candidate has, none
        // for a collection it has no hits in. The Roman pots are read since EICrecon db992bd8: a file made before
        // has no numbers for them, and is read right only where its candidates have no Roman pot hits.
        private static readonly string[] SegmentedHits =
        {
            "SiBarrelVertexRecHits", "SiBarrelTrackerRecHits", "SiEndcapTrackerRecHits", "ForwardRomanPotRecHits",
            "B0TrackerRecHits", "MPGDBarrelRecHits", "OuterMPGDBarrelRecHits", "BackwardMPGDEndcapRecHits",
            "ForwardMPGDEndcapRecHits", "TOFBarrelRecHits", "TOFEndcapRecHits",
            "EcalBarrelScFiRecHits", "EcalBarrelImagingRecHits", "EcalEndcapNRecHits", "EcalEndcapPRecHits",
            "EcalFarForwardZDCRecHits", "B0ECalRecHits", "HcalBarrelRecHits", "HcalEndcapNRecHits",
            "HcalEndcapPInsertRecHits", "HcalFarForwardZDCRecHits", "LFHCALRecHits",
        };

        // The event builder's candidate GNN (CandidateGNN_factory in EICrecon's event builder), as its
        // files hold it: EDM4hep event headers, whose weights (a vector member, "_CandidateGNNLabel_weights")
        // are the numbers, read whole. Kept here rather than as settings of the display, so that a saved
        // setup does not change with them.
        //   CandidateGNNLabel             [class, P(class), P(fake), collisions (4: four or more), accepted]:
        //                                 the class (Classes) is weights[0], its probability weights[1], P(fake)
        //                                 weights[2], the collisions predicted weights[3] and accepted weights[4]
        //                                 (0 rejected).
        //   CandidateGNNSegmentation      one number per hit, in the order of SegmentedHits: -1 not scored
        //                                 (the silicon's hits, which the model leaves out, or hits beyond the
        //                                 2048 it takes), 0 rejected, 1, 2, 3+ the candidate's collisions (the
        //                                 model's "slot3" target: prod12's).
        //   CandidateGNNSegmentationTruth the same order, the truth: -1 none known (no raw hit link), 0 none of
        //                                 the candidate's collisions (background, or a collision the candidate
        //                                 does not list), 1, 2, 3+ its collisions by their order in time. A split
        //                                 candidate's events are scored again, each on its own hits, truth and
        //                                 prediction alike (1 the split event's own collision); prediction and
        //                                 truth are matched by the hits they share. Below 0 is not read.
        //   EventBuilderInfo              the candidate's collisions, in the weights of its one event header from
        //                                 index 25: how many (n), then n pairs (time, ns; stream), collision k the
        //                                 k-th, the one a raw hit link's slot k names (a weight of 1 000 000 × k +
        //                                 the status). The stream is a status's thousands (StatusStep).
        // (CandidateGNNScores, [P(fake), P(class 0) … P(class 25)], is not read: the label says the class taken.)
        // The event builder numbers each candidate eventNumber = frame × 1000 + candidate (CandidatesPerFrame):
        // the candidates of one time frame are laid over one another by the frame overlay.
        private static readonly VerdictLayout CandidateGNN = new VerdictLayout
        {
            Classifier = "GNN",
            ClassCollection = "CandidateGNNLabel", ClassField = "weights[0]", ProbabilityField = "weights[1]", ClassNames = Classes, ClassTitles = TitlesOf(Classes),
            SegmentationCollection = "CandidateGNNSegmentation", SlotField = "weights", SegmentationHits = SegmentedHits,
            TruthCollection = "CandidateGNNSegmentationTruth", TruthSlotField = "weights",
            CollisionsCollection = "EventBuilderInfo", CollisionsField = "weights[25]", CollisionStatusStep = StatusStep,
            FakeField = "weights[2]", MultiplicityField = "weights[3]", MultiplicityOrMore = 4,
            AcceptedField = "weights[4]", SlotOrMore = 3, CandidatesPerFrame = 1000,
        };

        public override VerdictLayout Classifier => CandidateGNN;

        /// <summary>
        /// The streaming-readout campaign's ground truth, in each particle's generator status: 1000 × its
        /// stream + its code (to 999). Streams 10 and up are the processes of physics, a status's class its
        /// stream − 10 in the GNN's list (10 ncdisq1 … 35 photoprod); streams 1 to 6 the background's sources
        /// (1 the noise timeframe_builder lays over the simulation here, 2 synchrotron radiation … 6 proton
        /// beam gas); stream 0 the generator's own code, nothing said. A collision of the candidate would be
        /// 1 000 000 × it more; the statuses say none (the raw hits' links do, apart): a particle is of the
        /// collision the candidate lists with its stream and its time (EventBuilderInfo, in the layout above).
        /// The largest status, 35 999, fits in the 16 bits npsim keeps (DD4hep's Geant4Particle::genStatus):
        /// nothing is lost, nothing to recover.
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

        // ePIC's convention for what is merged into an event (its timeframe builder's configurations): each
        // source of background offsets its particles' generator status by a multiple of 1000 (synchrotron
        // radiation 2000, bremsstrahlung beam gas 3000, ... hadron beam gas 6000). The noise laid over the
        // simulation here is source 1.
        private const int StatusStep = 1000;

        public override int SourceStatusStep => StatusStep;

        // EICrecon adds the electronics noise of the silicon trackers to what it digitises
        // (SiBarrelNoiseRawHits, SiEndcapTrackerNoiseRawHits, SiBarrelVertexNoiseRawHits…).
        public override bool HoldsNoise(string collection) =>
            collection != null && collection.StartsWith("Si", System.StringComparison.Ordinal) && collection.EndsWith("RecHits", System.StringComparison.Ordinal);

        // EICrecon's steps on its way and its repeats, kept in its output (EICCollections says which, and why).
        public override CollectionRole RoleOf(string collection) => EICCollections.RoleOf(collection);

        // The calorimeters' sampling fractions, by their simulated hits: EICrecon's own, the fibres' measured (EICCollections).
        public override double SamplingFraction(string collection) => EICCollections.SamplingFraction(collection);

        // The cell each collection's hits are read out in: the barrel ECal fibres' hits name more (EICCollections).
        public override ulong ReadoutMask(string collection) => EICCollections.ReadoutMask(collection);

        // ePIC's own types that are known here and hold nothing an event display draws: raw signals without a
        // place in space, and numbers about the whole event. (A type is taken off this list of "other" when it
        // is read as something drawn.)
        private static readonly string[] NotDrawn =
        {
            "edm4eic::RawTrackerHitData", "edm4eic::RawCALOROCHitData", "edm4hep::RawCalorimeterHitData", "edm4eic::SimPulseData",
            "edm4eic::InclusiveKinematicsData", "edm4eic::HadronicFinalStateData",
            // how far the whole event's reconstruction is from the truth, one number and its parts (EDM4eic 8.11's Truthiness)
            "edm4eic::TruthinessData",
        };

        public override IEnumerable<KeyValuePair<string, string>> Types
        {
            get
            {
                foreach (string type in NotDrawn) yield return new KeyValuePair<string, string>(type, "other");
            }
        }
    }
}
