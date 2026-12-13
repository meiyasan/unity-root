using System;
using System.Collections.Generic;
using RootView.Physics;

namespace EIC
{
    /// <summary>
    /// What EICrecon's collections are, beside what their types say, and the sampling fractions of the EIC's
    /// calorimeters: what <see cref="EICEventDisplay"/> declares (<see cref="CollectionRoles"/>). Each says where it
    /// comes from: EICrecon's chain (what a collection is made from, as its factories' input tags say), its parameters
    /// (as a local eicrecon prints them: -Pjana:parameter_verbosity=3), or a measurement.
    /// </summary>
    public static class EICCollections
    {
        // Steps of EICrecon on its way, kept in its default output: neither the simulation nor what it made.
        private static readonly string[] Steps =
        {
            // The barrel ECal's fibres, digitised in steps (edm4hep::SimCalorimeterHit, each of them): the light
            // attenuated along the fibre to either end, made from EcalBarrelScFiHits; then the photo-electrons counted
            // there, made from the attenuated hits, whose "energy" is a count (6,137 and 7,095 over one event).
            "EcalBarrelScFiNAttenuatedHits", "EcalBarrelScFiPAttenuatedHits",
            "EcalBarrelScFiNNpeHits", "EcalBarrelScFiPNpeHits",
            // The imaging layers' simulated hits processed before they are digitised, made from EcalBarrelImagingHits.
            "EcalBarrelImagingProcessedHits",
            // Why the event builder's trigger fired, for each candidate: the fast hits of the coincidence that fired,
            // its tracklets (numbers in an event header) and the clusters summed into its calorimeter energy, copied
            // from the frame's hits and clusters.
            "TriggerFastHits", "TriggerCaloClusters", "TriggerTracklets",
        };

        // Particle flow's clusters on its way, for each calorimeter it runs on (EcalEndcapN, HcalEndcapN, EcalBarrel,
        // HcalBarrel, EcalEndcapP, LFHCAL, HcalEndcapPInsert): the clusters split and merged by the tracks matched to
        // them, what is left of them once the tracks' share is taken away, and the share expected of the tracks; all
        // made from <calorimeter>Clusters, the tracks' matches and their projections. Told by their ending: particle
        // flow alone ends a collection's name so.
        // The event builder's own steps, told the same way (EICrecon's eventbuilder alone ends names so): each
        // detector's hits and clusters, their times taken back to the collision by their flight from the origin
        // (TimeAlign), then those kept within a candidate's time gate (TimeCoinc, TrkCoinc, Coinc). Steps of the
        // frame on the way to its candidates: what a candidate is made of is its own RecHits and Clusters.
        private static readonly string[] StepEndings =
        {
            "SplitMergeClusters", "RemnantClusters", "ExpectedClusters",
            "TimeAlignRecHits", "TimeAlignClusters", "TimeCoincRecHits", "TrkCoincRecHits", "CoincClusters",
        };

        // What EICrecon made, again: in another form or by another route.
        private static readonly string[] Repeats =
        {
            // Hits merged into coarser cells, made from HcalBarrelRecHits, HcalEndcapNRecHits and HcalEndcapPInsertRecHits:
            // the same energy (summed over an event, to the last digit), each tower drawn twice.
            "HcalBarrelMergedHits", "HcalEndcapNMergedHits", "HcalEndcapPInsertMergedHits",
            // Hits split into finer cells, made from HcalFarForwardZDCRecHits.
            "HcalFarForwardZDCSubcellHits",
            // The barrel ECal's clusters, its two parts' together: made from EcalBarrelScFiClusters and EcalBarrelImagingClusters.
            "EcalBarrelClusters",
            // Another clustering of the same hits: the fibres' topological one, made from EcalBarrelScFiRecHits, and the
            // hadronic ZDC's baseline, made from HcalFarForwardZDCRecHits.
            "EcalBarrelScFiTopoClusters", "HcalFarForwardZDCClustersBaseline",
            // CentralCKFTracks' tracks before the ambiguity solver filters them (Unfiltered), fitted with their time (Time),
            // seeded from the simulation's truth (TruthSeeded, from CentralTrackerTruthSeeds), and each of these together:
            // all made from CentralTrackerMeasurements, drawn over one another.
            "CentralCKFTracksUnfiltered", "CentralCKFTimeTracks", "CentralCKFTimeTracksUnfiltered",
            "CentralCKFTruthSeededTracks", "CentralCKFTruthSeededTracksUnfiltered",
            "CentralCKFTruthSeededTimeTracks", "CentralCKFTruthSeededTimeTracksUnfiltered",
            // The same of the B0 tracker's B0TrackerCKFTracks, made from B0TrackerMeasurements.
            "B0TrackerCKFTracksUnfiltered", "B0TrackerCKFTruthSeededTracks", "B0TrackerCKFTruthSeededTracksUnfiltered",
            // Particle flow's other particles: ReconstructedChargedParticles together with neutrals made of the ECal
            // clusters no track matches (ReconstructedNeutralParticlesZero), beside ReconstructedParticles.
            "ReconstructedParticlesZero", "ReconstructedNeutralParticlesZero",
        };

        // Clusters made with the simulation's truth, of each calorimeter. For most, its reconstructed hits gathered by
        // particle through the raw hits' links (HcalBarrelTruthClusters, made from HcalBarrelTruthProtoClusters, themselves
        // from HcalBarrelRecHits and HcalBarrelRawHitLinks; the same for the endcaps' and the ZDC's, from the merged hits for
        // HcalEndcapN). For the barrel ECal, its fibres' and imaging layers' clusters merged by particle through their
        // associations (EcalBarrelTruthClusters, made from EcalBarrelScFiClusters and EcalBarrelImagingClusters). Told by
        // their ending, which EICrecon gives those alone.
        private const string RepeatEnding = "TruthClusters";

        private static readonly Dictionary<string, CollectionRole> ByName = Named();

        private static Dictionary<string, CollectionRole> Named()
        {
            var named = new Dictionary<string, CollectionRole>(StringComparer.Ordinal);
            foreach (string name in Steps) named[name] = CollectionRole.Step;
            foreach (string name in Repeats) named[name] = CollectionRole.Repeat;
            return named;
        }

        /// <summary>
        /// A collection's role, by its name: a step of EICrecon kept in its output (the fibres' attenuated light and
        /// photo-electrons, the imaging layers' processed hits, particle flow's clusters on the way), a repeat of what
        /// another collection holds (merged or split hits, the barrel ECal's clusters together, another clustering,
        /// clusters made with the truth, the tracks before their filter, with time or seeded from the truth), or its own.
        /// </summary>
        public static CollectionRole RoleOf(string collection)
        {
            if (string.IsNullOrEmpty(collection)) return CollectionRole.Own;
            if (ByName.TryGetValue(collection, out CollectionRole role)) return role;
            foreach (string ending in StepEndings)
                if (collection.EndsWith(ending, StringComparison.Ordinal)) return CollectionRole.Step;
            return collection.EndsWith(RepeatEnding, StringComparison.Ordinal) ? CollectionRole.Repeat : CollectionRole.Own;
        }

        // The sampling fraction of each calorimeter, by its collection of simulated hits: the share of a shower's energy
        // its sensitive layers take. EICrecon's own, those it calibrates the reconstructed hits of the same readout with
        // (<calorimeter>RecHits:samplingFraction in its parameters). It has 1 for EcalEndcapP, EcalFarForwardZDC and
        // EcalLumiSpec, and for HcalEndcapPInsert and HcalFarForwardZDC, which take theirs (0.0257, 0.0273) to their
        // clusters instead: 1 here, as for any collection not named.
        private static readonly Dictionary<string, double> Fractions = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["HcalBarrelHits"] = 0.033,
            ["EcalEndcapNHits"] = 0.96,
            ["HcalEndcapNHits"] = 0.0095,
            ["EcalBarrelImagingHits"] = 0.00429453,
            ["B0ECalHits"] = 0.998,
            // EICrecon's is "(rlayerz == 0) ? 0.019 : 0.037": 0.019 for the first layer, 0.037 for every other. One value here.
            ["LFHCALHits"] = 0.037,
            // EICrecon has none for the fibres: it calibrates them from the photo-electrons counted at both ends
            // (EcalBarrelScFiCalibration, a slope of 13.02). Measured: three events of pions reconstructed again with every
            // calorimeter's simulated hits kept, the reconstructed energy 13.31, 13.36 and 13.33 times the simulated; the
            // fraction is 1 over their mean, 0.075. Measured on the hits as RootView reads them: EICrecon's digitisation
            // writes a fibre cell's raw hit once for each photo-electron hit of one end (EcalBarrelScFiPNpeHits), each
            // time with the same one of the other, so some cells' hits two to four times over (EcalBarrelScFiRawHits, then
            // EcalBarrelScFiRecHits: 36, 59 and 45 of 191, 221 and 224), and an exact repeat is kept but once. With every
            // copy it was 17.4, 20.2 and 16.0 times, and 0.056. Whole events agree; cells still differ, because the
            // fibres' response per readout cell is affine (about 11.2 times the deposit plus 20 MeV), which no single
            // fraction removes: the cells' median, 1/18, would make whole events 1.25 to 1.38 times too large.
            ["EcalBarrelScFiHits"] = 1 / ((13.31 + 13.36 + 13.33) / 3),
        };

        /// <summary>
        /// The sampling fraction of a calorimeter, by its collection of simulated hits (the share of a shower's energy
        /// its sensitive layers take): EICrecon's own where it has one, the barrel ECal's fibres' measured; 1 for any other.
        /// </summary>
        public static double SamplingFraction(string collection) =>
            collection != null && Fractions.TryGetValue(collection, out double fraction) ? fraction : 1;

        // The bits of a collection's cell ids that name the cell it is read out in, where its simulated hits name more.
        // The barrel ECal's fibres: EcalBarrelScFiHits name each fibre and the place along it, the fields "fiber" and "z"
        // in bits 34 to 63 (the file's encoding: system:0:8,sector:8:6,layer:14:6,slice:20:4,grid:24:10,fiber:34:16,
        // z:50:-14), which EICrecon merges away first (EcalBarrelScFi{P,N}AttenuatedHits:hitMergeFields "fiber,z" in its
        // parameters): the readout cell is bits 0 to 33, system to grid. Its attenuated hits, photo-electrons and
        // reconstructed hits hold the readout cell alone, bits 34 to 63 zero. Measured on the three events of pions
        // reconstructed again: every one of the 4,651, 4,759 and 6,302 fibres' hits has bits 34 to 63 set, and the lower
        // 34 bits of every reconstructed hit's cell (155, 162 and 179 cells) are those of fibres' hits. The imaging
        // layers' hits are read out in their own cells (their processed hits merge nothing): every bit, as for any
        // collection not named.
        private static readonly Dictionary<string, ulong> ReadoutMasks = new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["EcalBarrelScFiHits"] = (1UL << 34) - 1,
        };

        /// <summary>
        /// The bits of a collection's cell ids that name the cell its hits are read out in: the barrel ECal fibres'
        /// lower 34 bits, system to grid (the fibre and the place along it left out, as EICrecon merges them); every bit
        /// for any other.
        /// </summary>
        public static ulong ReadoutMask(string collection) =>
            collection != null && ReadoutMasks.TryGetValue(collection, out ulong mask) ? mask : ulong.MaxValue;
    }
}
