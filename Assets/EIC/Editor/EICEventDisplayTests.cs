using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace EIC.Tests
{
    /// <summary>
    /// The EIC's reconstruction as a command line: EICrecon on the simulation, or timeframe_builder then
    /// EICrecon with noise, run where EICrecon is installed; each file given whole, quoted for the shell;
    /// laid out one option a line, and the same command, word for word, as it was on one line; every
    /// calorimeter's simulated hits kept, the command that kept four of them one of the EIC's of before. What
    /// the files say of each event: the campaign's statuses, and the event builder's GNN as its files hold it.
    /// And what EICrecon's collections are (its steps on the way and its repeats, each off at first) and the
    /// calorimeters' sampling fractions, declared while the display is on.
    /// </summary>
    public sealed class EICEventDisplayTests
    {
        private const string Output = "/Users/someone/My Project/var/data/reconstruction/pions.reconstructed.root";
        private const string Merged = "/Users/someone/My Project/var/data/reconstruction/pions.reconstructed.merged.edm4hep.root";

        // The calorimeters' simulated hits and their links, kept in EICrecon's output: every calorimeter's.
        private const string Kept = "-Ppodio:output_include_collections=" + FourCalorimeters + "," + SevenMore;

        // As they were kept before: the four calorimeters' only.
        private const string KeptBefore = "-Ppodio:output_include_collections=" + FourCalorimeters;

        private const string FourCalorimeters = "HcalBarrelHits,HcalBarrelHitsContributions,HcalBarrelRawHitAssociations,HcalBarrelRawHitLinks,EcalEndcapPHits,EcalEndcapPHitsContributions,EcalEndcapPRawHitAssociations,EcalEndcapPRawHitLinks,EcalEndcapNHits,EcalEndcapNHitsContributions,EcalEndcapNRawHitAssociations,EcalEndcapNRawHitLinks,HcalEndcapNHits,HcalEndcapNHitsContributions,HcalEndcapNRawHitAssociations,HcalEndcapNRawHitLinks";
        private const string SevenMore = "EcalBarrelScFiHits,EcalBarrelScFiHitsContributions,EcalBarrelScFiRawHitAssociations,EcalBarrelScFiRawHitLinks,EcalBarrelImagingHits,EcalBarrelImagingHitsContributions,EcalBarrelImagingRawHitAssociations,EcalBarrelImagingRawHitLinks,LFHCALHits,LFHCALHitsContributions,LFHCALRawHitAssociations,LFHCALRawHitLinks,HcalEndcapPInsertHits,HcalEndcapPInsertHitsContributions,HcalEndcapPInsertRawHitAssociations,HcalEndcapPInsertRawHitLinks,B0ECalHits,B0ECalHitsContributions,B0ECalRawHitAssociations,B0ECalRawHitLinks,EcalFarForwardZDCHits,EcalFarForwardZDCHitsContributions,EcalFarForwardZDCRawHitAssociations,EcalFarForwardZDCRawHitLinks,HcalFarForwardZDCHits,HcalFarForwardZDCHitsContributions,HcalFarForwardZDCRawHitAssociations,HcalFarForwardZDCRawHitLinks";

        // The commands as the display wrote them before they were laid out one option a line.
        private const string WithoutNoiseBefore = "eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} " + Kept + " {input}";
        private const string WithNoiseBefore = "timeframe_builder -n {events} -d {frame} --random-seed {seed}"
            + " --source:signal:input_files {input} --source:signal:static_events true --source:signal:events_per_frame 1"
            + " --source:noise:input_files {noise} --source:noise:static_events true --source:noise:events_per_frame {noise_events}"
            + " --source:noise:repeat_on_eof true --source:noise:status_offset 1000 -o {merged} &&\n"
            + "eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} " + Kept + " {merged}";

        // The EIC's command as it was first written, on one line: before EICrecon kept the calorimeters'
        // simulated hits and timeframe_builder set the background apart.
        private const string FormerWithNoise = "timeframe_builder -n {events} -d {frame} --random-seed {seed}"
            + " --source:signal:input_files {input} --source:signal:static_events true --source:signal:events_per_frame 1"
            + " --source:noise:input_files {noise} --source:noise:static_events true --source:noise:events_per_frame {noise_events}"
            + " --source:noise:repeat_on_eof true -o {merged} &&\n"
            + "eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} {merged}";

        private static EICEventDisplay Make(out GameObject holder)
        {
            holder = new GameObject("EIC display under test") { hideFlags = HideFlags.HideAndDontSave };
            var display = holder.AddComponent<EICEventDisplay>();
            display.SimulationFile = "/Users/someone/My Project/var/data/sim/pions.edm4hep.root";
            display.NoiseFile = string.Empty;
            return display;
        }

        // A command as it was before, filled in with the display's values of now.
        private static string Before(EICEventDisplay display, string template)
        {
            string line = CommandTemplate.Expand(template, display.Placeholders(Output), out string problem);
            Assert.That(problem, Is.Null);
            return line;
        }

        [Test]
        public void TheCampaignsStatusesSayTheirStreamsProcessOrBackground()
        {
            GeneratorStatusCode code = EICEventDisplay.Campaign;
            string Named(int status) => code.Name(code.Decode(status));
            // streams 10 and up: the processes, a status's class its stream - 10 in the GNN's list
            Assert.That(Named(10001), Is.EqualTo("ncdisq1"));
            Assert.That(Named(15001), Is.EqualTo("ccdisq1000"));
            Assert.That(Named(17001), Is.EqualTo("dvcs"));
            Assert.That(Named(20001), Is.EqualTo("dempq3to10"));
            Assert.That(Named(30001), Is.EqualTo("mesonsf"));
            Assert.That(Named(31001), Is.EqualTo("cohphi"));
            Assert.That(Named(32001), Is.EqualTo("rho"));
            Assert.That(Named(35001), Is.EqualTo("photoprod"));
            Assert.That(Named(35999), Is.EqualTo("photoprod"), "the largest status in the files");
            // streams 1 to 6: the background, in its bands
            Assert.That(Named(2001), Is.EqualTo("synchrotron radiation"));
            Assert.That(Named(3001), Is.EqualTo("electron beam gas"));
            Assert.That(Named(6001), Is.EqualTo("proton beam gas"));
            Assert.That(Named(1001), Is.EqualTo("noise"), "what timeframe_builder lays over the simulation here");
            Assert.That(code.Decode(3001).IsBackground, Is.True);
            Assert.That(code.Decode(17001).IsBackground, Is.False);
            // stream 0: the generator's own code, nothing said
            Assert.That(code.Decode(1).Known, Is.False);
            Assert.That(code.Name(code.Decode(1)), Is.Empty);
            Assert.That(code.Decode(4).Known, Is.False);
            // a collision of the frame, were it said
            GeneratorStatusCode.Origin o = code.Decode(1017001);
            Assert.That((o.Slot, code.Name(o), o.Code), Is.EqualTo((1, "dvcs", 1)), "dvcs, of the candidate's collision 1");
            Assert.That(code.Through16Bits, Is.False, "35 999 fits in npsim's 16 bits: nothing to recover");
        }

        // The GNN's collections of hits, in the order of its numbers per hit (CandidateGNN_factory's 11 trackers, the Roman
        // pots fourth, then its 11 calorimeters).
        private static readonly string[] SegmentedHits =
        {
            "SiBarrelVertexRecHits", "SiBarrelTrackerRecHits", "SiEndcapTrackerRecHits", "ForwardRomanPotRecHits",
            "B0TrackerRecHits", "MPGDBarrelRecHits", "OuterMPGDBarrelRecHits", "BackwardMPGDEndcapRecHits",
            "ForwardMPGDEndcapRecHits", "TOFBarrelRecHits", "TOFEndcapRecHits",
            "EcalBarrelScFiRecHits", "EcalBarrelImagingRecHits", "EcalEndcapNRecHits", "EcalEndcapPRecHits",
            "EcalFarForwardZDCRecHits", "B0ECalRecHits", "HcalBarrelRecHits", "HcalEndcapNRecHits",
            "HcalEndcapPInsertRecHits", "HcalFarForwardZDCRecHits", "LFHCALRecHits",
        };

        // An event as the event builder's files hold one: two hits in each of the GNN's collections (each
        // collection's second hit first, as a file need not keep them in order), and its numbers as event
        // headers' weights. The label: dvcs (class 7) with p 0.95, two collisions, accepted. Per hit, in
        // the collections' order and each one's hits by their number: the GNN's collision (-1 for the
        // silicon's, not scored; 1 for the first hit of each other collection, 2 for the second) and the
        // truth's, numbered again (2 and 1; the silicon's 0, background). Without the Roman pots' hits there
        // are no numbers for them, as EICrecon writes one number for each hit there is: the collections after
        // them (the fourth) take theirs.
        private static Event Candidate(bool romanPots)
        {
            var predicted = new List<double>();
            var truth = new List<double>();
            var b = new EventBuilder();
            int along = 0;
            foreach (string collection in SegmentedHits)
            {
                if (!romanPots && collection == "ForwardRomanPotRecHits") continue;
                bool silicon = collection.StartsWith("Si", System.StringComparison.Ordinal);
                for (int id = 0; id < 2; id++)
                {
                    predicted.Add(silicon ? -1 : id + 1);
                    truth.Add(silicon ? 0 : 2 - id);
                }
                for (int id = 1; id >= 0; id--)
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = new Vec3(10 * ++along, id, 0), Energy = 1e-3, Particle = -1 });
            }
            b.Header = new EventHeader
            {
                Source = "chk_prod11rp_disp_o.root", Entry = 3712,
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weight", Values = new double[] { 1 } },
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weights_begin", Values = new double[] { 0 } },
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weights_end", Values = new double[] { 5 } },
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weights", Values = new[] { 7, 0.95, 0.01, 2, 1 } },
                    new ValueColumn { Collection = "CandidateGNNSegmentation", Field = "weights", Values = predicted.ToArray() },
                    new ValueColumn { Collection = "CandidateGNNSegmentationTruth", Field = "weights", Values = truth.ToArray() },
                }),
            };
            return b.Build();
        }

        private static int HitOf(Event e, string collection, long id)
        {
            for (int i = 0; i < e.Hits.Count; i++)
                if (e.CollectionName(ItemKind.Hit, i) == collection && e.Hits.Id[i] == id) return i;
            Assert.Fail($"no hit {id} of {collection}");
            return -1;
        }

        [Test]
        public void TheGNNsVerdictIsReadAsTheEventBuildersFilesHoldIt()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                VerdictLayout layout = display.Classifier;
                Assert.That(layout.SegmentationHits, Is.EqualTo(SegmentedHits), "the collections, in the order of the numbers");
                Assert.That(System.Array.IndexOf(layout.SegmentationHits, "ForwardRomanPotRecHits"), Is.EqualTo(3), "the Roman pots are the GNN's fourth collection (EICrecon db992bd8)");
                Assert.That(layout.Collections, Is.EqualTo(new[] { "CandidateGNNLabel", "CandidateGNNSegmentation", "CandidateGNNSegmentationTruth", "EventBuilderInfo" }), "what the reader is asked for");
                Assert.That(layout.CandidatesPerFrame, Is.EqualTo(1000), "eventNumber = frame × 1000 + candidate");
                Assert.That((layout.MultiplicityOrMore, layout.SlotOrMore), Is.EqualTo((4, 3)), "4: four or more collisions predicted; slot 3: 3+");
                Assert.That(layout.ClassNames.Length, Is.EqualTo(26));
                Assert.That((layout.ClassNames[0], layout.ClassNames[7], layout.ClassNames[25]), Is.EqualTo(("ncdisq1", "dvcs", "photoprod")), "the GNN's classes, from 0");
                var withBackground = new List<string> { "background" };
                withBackground.AddRange(layout.ClassNames);
                Assert.That(EICEventDisplay.Campaign.ClassNames, Is.EqualTo(withBackground), "the statuses' classes: the same list, one up");

                foreach (bool romanPots in new[] { true, false })
                {
                    Event e = Candidate(romanPots);
                    string which = romanPots ? "with the Roman pots" : "without the Roman pots' hits";
                    Verdict v = Verdict.Of(e, layout);
                    Assert.That(v, Is.Not.Null, which);
                    Assert.That(v.Line, Is.EqualTo("Classified by the GNN as dvcs (p = 0.95)"), which);
                    Assert.That((v.Fake, v.Multiplicity, v.Accepted), Is.EqualTo((0.01, 2, (bool?)true)), which + ": P(fake), the collisions predicted, accepted");
                    Assert.That(Verdict.AcceptedOf(e, layout), Is.True, which);
                    foreach (string collection in SegmentedHits)
                    {
                        if (!romanPots && collection == "ForwardRomanPotRecHits") continue;
                        bool silicon = collection.StartsWith("Si", System.StringComparison.Ordinal);
                        for (int id = 0; id < 2; id++)
                        {
                            int hit = HitOf(e, collection, id);
                            Assert.That(v.SlotOf(e, hit), Is.EqualTo(silicon ? -1 : id + 1), $"{which}: {collection} {id}: the GNN's collision; -1 not scored");
                            Assert.That(v.TrueSlotOf(e, hit), Is.EqualTo(silicon ? 0 : 2 - id), $"{which}: {collection} {id}: the truth's");
                        }
                    }

                    // held against the truth the file gives: the GNN's 1 is the truth's 2, and every scored hit right
                    SegmentationQuality s = SegmentationQuality.Judge(e, v, null, null);
                    Assert.That(s, Is.Not.Null, which + ": no simulated hits needed");
                    Assert.That((s.CollisionOfSlot(1), s.CollisionOfSlot(2)), Is.EqualTo((2, 1)), which);
                    int scored = 2 * (romanPots ? 19 : 18);
                    Assert.That((s.Right, s.Wrong, s.Shared, s.NotJudged), Is.EqualTo((scored, 0, 0, 0)), which + ": the silicon's hits, not scored, not counted");
                    Assert.That(s.OfHit(HitOf(e, "SiBarrelVertexRecHits", 0)), Is.EqualTo(Segmented.Unknown), which);
                }
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheCandidatesCollisionsAreReadFromTheEventBuildersList()
        {
            // EventBuilderInfo's weights from 25: how many collisions, then each one's time (ns) and stream, collision 1 first
            // (entry 5581: dempq10to20 at 1509.94 ns, cohrho at 1525.57 ns)
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                var info = new double[25 + 1 + 4];
                info[25] = 2;
                info[26] = 1509.94; info[27] = 21;
                info[28] = 1525.57; info[29] = 27;
                var b = new EventBuilder
                {
                    Header = new EventHeader
                    {
                        Source = "chk_prod11rp_disp_o.root", Entry = 5581,
                        Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "EventBuilderInfo", Field = "weights", Values = info } }),
                    },
                };
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "SiBarrelTrackerRecHits", Id = 0, Energy = 1e-3, Particle = -1 });
                IReadOnlyList<ListedCollision> listed = Verdict.ListedCollisions(b.Build(), display.Classifier);
                Assert.That(listed, Is.Not.Null);
                Assert.That(listed.Count, Is.EqualTo(2));
                GeneratorStatusCode code = EICEventDisplay.Campaign;
                Assert.That((listed[0].Time, code.Name(code.Decode(listed[0].Status))), Is.EqualTo((1509.94, "dempq10to20")), "the candidate's collision 1: a status's stream, its thousands");
                Assert.That((listed[1].Time, code.Name(code.Decode(listed[1].Status))), Is.EqualTo((1525.57, "cohrho")));
                Assert.That(code.Decode(listed[0].Status).Slot, Is.Zero, "the list's own order numbers the collisions, not the status");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ACollisionsTrueQ2SaysWhichOfTheCampaignsClassesItCanBe()
        {
            IReadOnlyList<string> Of(double q2, bool cc = false, bool whole = false) =>
                EICEventDisplay.CampaignClasses(new Kinematics { Q2 = q2, ChargedCurrent = cc, HadronWhole = whole });
            Assert.That(Of(7.4), Is.EqualTo(new[] { "ncdisq1" }));
            Assert.That(Of(50), Is.EqualTo(new[] { "ncdisq1", "ncdisq10" }), "the samples overlap: both said");
            Assert.That(Of(2000), Is.EqualTo(new[] { "ncdisq1", "ncdisq10", "ncdisq100", "ncdisq1000" }));
            Assert.That(Of(0.3), Is.EqualTo(new[] { "photoprod" }));
            Assert.That(Of(500, cc: true), Is.EqualTo(new[] { "ccdisq100" }));
            Assert.That(Of(50, cc: true), Is.Empty);
            Assert.That(Of(50, whole: true), Is.Empty, "exclusive or diffractive: not told by Q² alone");
        }

        [Test]
        public void TheGNNsClassesSayWhatTheyAreForTheTooltips()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                VerdictLayout layout = display.Classifier;
                Assert.That(layout.ClassTitles.Length, Is.EqualTo(layout.ClassNames.Length), "place for place with the classes");
                Assert.That(layout.TitleOf("ncdisq10"), Is.EqualTo("NC DIS, Q² ≥ 10 GeV²"));
                Assert.That(layout.TitleOf("ncdisq1"), Is.EqualTo("NC DIS, Q² ≥ 1 GeV²"));
                Assert.That(layout.TitleOf("tcs"), Is.EqualTo("timelike Compton scattering"));
                Assert.That(layout.TitleOf("urho"), Is.EqualTo("ultra-peripheral ρ"));
                Assert.That(layout.TitleOf("photoprod"), Is.EqualTo("photoproduction, Q² < 1 GeV²"));
                foreach (string name in layout.ClassNames)
                    if (name != "spectroscopy") Assert.That(layout.TitleOf(name), Is.Not.Empty, name + ": every class but the one its name says all of");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        // A candidate of a fired collision's frame as the GNN's file holds it (fewer hits): its label (null: none, and no
        // segmentation), one collision number per hit of the MPGD barrel's (the first kept ones 1, the rest 0, rejected),
        // and the event builder's list of its collisions (weights[25] on: how many, then each one's time and stream).
        private static Event FiredFramesCandidate(int c, double[] label, int hits, int kept, int listed)
        {
            var b = new EventBuilder();
            var slots = new double[hits];
            for (int i = 0; i < hits; i++)
            {
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "MPGDBarrelRecHits", Id = i, Position = new Vec3(10 * (i + 1), c, 0), Energy = 1e-3, Particle = -1 });
                slots[i] = i < kept ? 1 : 0;
            }
            var info = new double[25 + 1 + 2 * listed];
            info[25] = listed;
            for (int k = 0; k < listed; k++) info[26 + 2 * k] = 3798.5;
            var columns = new List<ValueColumn> { new ValueColumn { Collection = "EventBuilderInfo", Field = "weights", Values = info } };
            if (label != null)
            {
                columns.Add(new ValueColumn { Collection = "CandidateGNNLabel", Field = "weights", Values = label });
                columns.Add(new ValueColumn { Collection = "CandidateGNNSegmentation", Field = "weights", Values = slots });
            }
            b.Header = new EventHeader { Source = "fired-6.segmented.edm4eic.root", Number = c, Entry = c, Values = new EventValues(columns) };
            return b.Build();
        }

        [Test]
        public void AFiredCollisionsRowSaysWhatTheGNNFoundOfItsFrameAgainstItsTrueClass()
        {
            // fired-6's frame (12 candidates, its hits fewer): the noise taken for tcs, the collision (Q² 7.46 GeV², ncdisq1) in
            // c7, c8 and c11, all three ncdisq10, the more probable c8 of c7's very hits; c9 and c10 rejected, c0 and c6 unlabelled
            var frame = new List<Event>
            {
                FiredFramesCandidate(0, null, 3, 0, 0),
                FiredFramesCandidate(1, new[] { 13, 0.8229, 0.1705, 1, 1 }, 4, 3, 0),
                FiredFramesCandidate(2, new[] { 13, 0.5913, 0.1544, 0, 1 }, 3, 0, 0),
                FiredFramesCandidate(3, new[] { 13, 0.9996, 0.000014, 1, 1 }, 5, 4, 0),
                FiredFramesCandidate(4, new[] { 13, 0.9994, 0.000005, 1, 1 }, 5, 4, 0),
                FiredFramesCandidate(5, new[] { 13, 0.9985, 0.000024, 1, 1 }, 5, 4, 0),
                FiredFramesCandidate(6, null, 3, 0, 0),
                FiredFramesCandidate(7, new[] { 1, 0.7679, 0.000084, 1, 1 }, 9, 8, 1),
                FiredFramesCandidate(8, new[] { 1, 0.8146, 0.000391, 1, 1 }, 9, 8, 1),
                FiredFramesCandidate(9, new[] { 1, 0.0857, 0.8916, 0, 0 }, 8, 1, 0),
                FiredFramesCandidate(10, new[] { 16, 0.00002, 0.99996, 0, 0 }, 7, 0, 0),
                FiredFramesCandidate(11, new[] { 1, 0.7066, 0.000288, 1, 1 }, 3, 3, 1),
            };
            EICEventDisplay display = Make(out GameObject holder);
            System.Func<Kinematics, IReadOnlyList<string>> classes = Kinematics.ClassesOf;
            try
            {
                VerdictLayout layout = display.Classifier;
                Kinematics.ClassesOf = EICEventDisplay.CampaignClasses;
                CandidateSummary summary = CandidateSummary.Of(frame, layout);
                Assert.That(summary, Is.Not.Null);
                Assert.That(summary.Candidates.Count, Is.EqualTo(12));
                CandidateSummary.Candidate own = summary.Own;
                Assert.That((own.Name, own.Class, own.Accepted), Is.EqualTo(("c8", "ncdisq10", (bool?)true)));
                Assert.That(own.Probability, Is.EqualTo(0.8146).Within(1e-9));
                Assert.That(own.Short, Is.EqualTo("ncdisq10 .81"));
                Assert.That(summary.Holding, Is.EqualTo(3), "c7, c8 and c11 hold it");
                Assert.That(summary.Candidates[10].Short, Is.EqualTo("✕ urho"));

                // the row: its kind and Q² from the true kinematics, then what simulated it; held against the GNN's class
                var k = new Kinematics { Q2 = 7.46 };
                string source = "Collision from plain.eicrecon.root + npsim + reconstruction";
                Assert.That(EventNames.Named(EventNames.KindOf(null, null, k), k, EventNames.SimulatorOf(source)), Is.EqualTo("ncdisq1 · Q² 7.5 · npsim"));
                Assert.That(EventNames.ProcessSaid(k), Is.EqualTo("ncdisq1 (NC DIS, Q² 7.5)"));
                List<string> truth = EventNames.TrueClasses(null, null, k, layout.ClassNames);
                Assert.That(truth, Is.EqualTo(new[] { "ncdisq1" }));
                int agrees = EventNames.Agreement(own.Class, truth);
                Assert.That(agrees, Is.EqualTo(-1), "Q² 7.46 GeV² is below ncdisq10's samples");
                Assert.That(summary.Line(agrees), Is.EqualTo("GNN: ncdisq10 (p = 0.81) ✗"));
                Assert.That(summary.Tooltip(null, layout).Split('\n')[0], Is.EqualTo("Classified by the GNN as ncdisq10 (NC DIS, Q² ≥ 10 GeV²), p = 0.81; P(fake) 0.0004, 1 collision predicted, accepted."));
                Assert.That(EventNames.Agreement(own.Class, EventNames.TrueClasses(null, null, new Kinematics { Q2 = 50 }, layout.ClassNames)), Is.EqualTo(1), "Q² 50: ncdisq1 and ncdisq10 both");
            }
            finally
            {
                Kinematics.ClassesOf = classes;
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void WithoutNoiseEICreconReconstructsTheSimulation()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(display.DefaultCommand, Is.EqualTo("eicrecon \\\n  -Ppodio:output_file={output} \\\n  -Pjana:nevents={events} \\\n  " + Kept + " \\\n  {input}"));
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Problem, Is.Null);
                Assert.That(asked.Line, Is.EqualTo(
                    $"eicrecon \\\n  -Ppodio:output_file='{Output}' \\\n  -Pjana:nevents={display.Events} \\\n  {Kept} \\\n  '/Users/someone/My Project/var/data/sim/pions.edm4hep.root'"));
                Assert.That(asked.Line, Does.Not.Contain("docker").And.Not.Contain("/in/").And.Not.Contain("/out/"));
                Assert.That(CommandTemplate.Words(asked.Line), Is.EqualTo(CommandTemplate.Words(Before(display, WithoutNoiseBefore))), "word for word the line of before");

                // a configuration and parameters of the user's go on EICrecon's line
                display.DetectorConfig = "epic_craterlake_10x100";
                display.Parameters = "-Pdd4hep:xml_files=a.xml\n  -Pjana:debug_plugin_loading=1";
                Assert.That(display.DefaultCommand, Is.EqualTo(
                    "DETECTOR_CONFIG={detector_config} eicrecon \\\n  -Ppodio:output_file={output} \\\n  -Pjana:nevents={events} \\\n  " + Kept + " \\\n  {parameters} \\\n  {input}"));
                asked = display.Reconstruction(Output);
                Assert.That(asked.Line, Does.StartWith("DETECTOR_CONFIG=epic_craterlake_10x100 eicrecon \\\n"));
                Assert.That(asked.Line, Does.Contain("\\\n  -Pdd4hep:xml_files=a.xml   -Pjana:debug_plugin_loading=1 \\\n"), "the parameters as written, on one line");
                string before = "DETECTOR_CONFIG={detector_config} eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} " + Kept + " -Pdd4hep:xml_files=a.xml   -Pjana:debug_plugin_loading=1 {input}";
                Assert.That(CommandTemplate.Words(asked.Line), Is.EqualTo(CommandTemplate.Words(Before(display, before))));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void WithNoiseTimeframeBuilderLaysItOverTheSimulationBeforeEICrecon()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                display.NoiseEvents = 4;
                display.Frame = 200;
                display.Seed = 1;
                Assert.That(display.DefaultCommand, Is.EqualTo(
                    "timeframe_builder \\\n"
                    + "  -n {events} \\\n"
                    + "  -d {frame} \\\n"
                    + "  --random-seed {seed} \\\n"
                    + "  --source:signal:input_files {input} \\\n"
                    + "  --source:signal:static_events true \\\n"
                    + "  --source:signal:events_per_frame 1 \\\n"
                    + "  --source:noise:input_files {noise} \\\n"
                    + "  --source:noise:static_events true \\\n"
                    + "  --source:noise:events_per_frame {noise_events} \\\n"
                    + "  --source:noise:repeat_on_eof true \\\n"
                    + "  --source:noise:status_offset 1000 \\\n"
                    + "  -o {merged} && \\\n"
                    + "eicrecon \\\n"
                    + "  -Ppodio:output_file={output} \\\n"
                    + "  -Pjana:nevents={events} \\\n"
                    + "  " + Kept + " \\\n"
                    + "  {merged}"));
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Problem, Is.Null);
                Assert.That(asked.Line, Does.Contain("\\\n  --source:signal:input_files '/Users/someone/My Project/var/data/sim/pions.edm4hep.root' \\\n"));
                Assert.That(asked.Line, Does.Contain($"\\\n  -o '{Merged}' && \\\neicrecon \\\n"));
                Assert.That(CommandTemplate.Words(asked.Line), Is.EqualTo(CommandTemplate.Words(Before(display, WithNoiseBefore))), "word for word the line of before");

                Assert.That(display.SourceStatusStep, Is.EqualTo(1000), "the noise's particles read back as background, source 1");

                display.Frame = 12.5;
                Assert.That(display.Reconstruction(Output).Line, Does.Contain("\\\n  -d 12.5 \\\n"), "a number with a point");
                display.NoiseEvents = 0;
                Assert.That(display.DefaultCommand, Does.StartWith("eicrecon "), "no noise events: no noise");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheSettingsAreVariablesOfTheCommandWithTheValuesTheyHad()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                List<CommandVariable> rows = display.Variables(Output);
                Assert.That(rows.ConvertAll(one => one.Name), Is.EqualTo(new[]
                {
                    "input", "output", "events", "project", "noise", "generation", "segmented", "gnn_model", "merged",
                    "noise_events", "frame", "seed", "detector_config", "simulation_options", "parameters",
                }));
                CommandVariable merged = rows.Find(one => one.Name == "merged");
                Assert.That((merged.Kind, merged.MadeBy), Is.EqualTo((CommandVariableKind.Computed, "merge")));
                Assert.That(merged.Value, Is.EqualTo(rows[0].Value), "no noise: Merge is off and passes the simulation on");
                Assert.That(merged.From, Does.Contain("timeframe_builder"));
                var settings = rows.FindAll(one => one.Kind == CommandVariableKind.Setting);
                Assert.That(settings.ConvertAll(one => (one.Name, one.Field, one.Value, one.AsWritten)), Is.EqualTo(new[]
                {
                    ("noise_events", "NoiseEvents", "4", false), ("frame", "Frame", "2000", false), ("seed", "Seed", "1", false),
                    ("detector_config", "DetectorConfig", "", false), ("simulation_options", "SimulationOptions", "", true), ("parameters", "Parameters", "", true),
                }), "the values of before, kept under the fields' names");
                Assert.That(settings.ConvertAll(one => one.Label), Is.EqualTo(new[] { "Noise events", "Frame (ns)", "Seed", "Detector config", "Simulation options", "Parameters" }));
                Assert.That(settings.ConvertAll(one => one.Used), Is.EqualTo(new[] { false, false, false, true, true, true }), "the noise's greyed without its file");
                Assert.That(settings[1].From, Does.Contain("The time frame the noise is spread over at random."), "its tooltip");
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                rows = display.Variables(Output);
                Assert.That(rows.FindAll(one => one.Kind == CommandVariableKind.Setting).ConvertAll(one => one.Used), Is.All.True);
                Assert.That(rows.Find(one => one.Name == "merged").Value, Is.EqualTo(Merged), "with noise: beside the output, as before");

                // the scene's own fields, which hold the values set before, and the files and settings of the steps
                var serialized = new SerializedObject(display);
                foreach (string field in new[] { "GenerationFile", "SegmentedFile", "GNNModelFile", "NoiseEvents", "Frame", "Seed", "DetectorConfig", "SimulationOptions", "Parameters" })
                    Assert.That(serialized.FindProperty(field), Is.Not.Null, field);
                Assert.That(display.YourVariables, Is.Empty, "none of the user's until they add one");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ACommandOfTheUsersThatAsksForNoNoiseChosenDoesNotRun()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                var serialized = new SerializedObject(display);
                serialized.FindProperty(EventDisplay.CommandField).stringValue = "timeframe_builder --source:noise:input_files {noise} -o {merged} && eicrecon {merged}";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Line, Is.Null);
                Assert.That(asked.Problem, Does.StartWith("{noise} has no value"));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ASetupSavedWhenEICreconRanInDockerIsReadAsItWas()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                var said = JObject.Parse(@"{
                    ""SimulationFile"": ""var/data/sim/pions.edm4hep.root"", ""NoiseFile"": ""var/data/sim/noise.edm4hep.root"",
                    ""NoiseEvents"": 6, ""FrameNs"": 150.0, ""Seed"": 3,
                    ""Image"": ""eic-shell-container"", ""Platform"": ""linux/amd64"", ""DetectorConfig"": """", ""Parameters"": """" }");
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That((display.NoiseEvents, display.Frame, display.Seed), Is.EqualTo((6, 150.0, 3)), "the frame under its name of now");
                Assert.That(display.CommandIsDefault, Is.True);
                Assert.That(display.YourVariables, Is.Empty);
                var now = new JObject { ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)) };
                var saved = new JObject { ["reconstruction"] = said };
                Assert.That(EventDisplaySetup.Differs(saved, now, null, display.GetType(), display.DefaultCommand), Is.False, "the Docker settings gone, the rest the same");
                Assert.That(display.Reconstruction(Output).Line, Does.StartWith("timeframe_builder \\\n  -n "), "with its noise");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ASetupThatKeptTheEICsCommandOnOneLineHasTheEICsOwn()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                var said = JObject.Parse(JsonUtility.ToJson(display));
                said[EventDisplay.CommandField] = FormerWithNoise;
                Assert.That(CommandTemplate.SameWords(FormerWithNoise, display.DefaultCommand), Is.False, "a command of before, not the EIC's of now");
                var now = new JObject { ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)) };
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = said }, now, null, display.GetType(), display.DefaultCommand, display.FormerDefaultCommands), Is.False,
                    "the setup is not changed for the EIC's command of before");
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That(display.CommandIsDefault, Is.True, "the EIC's own, not the user's: no Reset");
                Assert.That(display.Command, Does.StartWith("timeframe_builder \\\n  -n {events} \\\n"), "laid out one option a line");
                Assert.That(display.Command, Does.Contain("--source:noise:status_offset").And.Contain(EICEventDisplay.KeptCollections), "the EIC's of now");
                Assert.That(new SerializedObject(display).FindProperty(EventDisplay.CommandField).stringValue, Is.Empty);
                // a line of the user's, near it, stays theirs
                said[EventDisplay.CommandField] = FormerWithNoise.Replace("-n {events}", "-n 3");
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That(display.CommandIsDefault, Is.False);
                said[EventDisplay.CommandField] = string.Empty;
                EventDisplaySetup.ApplyTo(display, said);
                // and it follows the settings again
                display.NoiseFile = string.Empty;
                Assert.That(display.Command, Does.StartWith("eicrecon \\\n"));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheLineLaidOutRunsAsTheLineOfBefore()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor) Assert.Ignore("POSIX shells only.");
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                display.DetectorConfig = "epic_craterlake";
                display.Parameters = "-Pjana:debug_plugin_loading=1 -Pname='a b'";
                EventDisplayCommand made = display.Reconstruction(Output);
                string line = made.Line;
                // shown in colours, it is the line as it runs: the colours only around what the variables gave
                Assert.That(System.Text.RegularExpressions.Regex.Replace(PanelStyle.Coloured(line, made.Filled, PanelStyle.CodeVariable), "</?color[^>]*>", string.Empty), Is.EqualTo(line));
                Assert.That(made.Filled.Exists(span => line.Substring(span.Start, span.Length) == "'" + display.NoiseFile + "'"), Is.True, "the noise file, as it went in");
                string before = Before(display, WithNoiseBefore.Replace("{merged} &&\neicrecon -P", "{merged} &&\nDETECTOR_CONFIG={detector_config} eicrecon -P")
                    .Replace(Kept + " {merged}", Kept + " -Pjana:debug_plugin_loading=1 -Pname='a b' {merged}"));
                // the two programs as functions that say what they are given
                const string Programs = "timeframe_builder() { printf 'timeframe_builder'; printf '|%s' \"$@\"; printf '\\n'; }\n"
                    + "eicrecon() { printf 'eicrecon %s' \"$DETECTOR_CONFIG\"; printf '|%s' \"$@\"; printf '\\n'; }\n";
                foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
                {
                    if (!System.IO.File.Exists(shell)) continue;
                    string said = RunIn(shell, Programs + line);
                    Assert.That(said, Does.Contain("|-o|" + Merged + "\n").And.Contain("eicrecon epic_craterlake|-Ppodio:output_file=" + Output + "|-Pjana:nevents="), shell);
                    Assert.That(said, Does.Contain("|-Pjana:debug_plugin_loading=1|-Pname=a b|" + Merged), shell + ": the parameters as written");
                    Assert.That(said, Is.EqualTo(RunIn(shell, Programs + before)), shell + ": as the line of before");
                }
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheCommandThatKeptFourCalorimetersIsTheEICsOfBefore()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(EICEventDisplay.KeptCollections, Is.EqualTo(Kept));
                string withoutNoise = WithoutNoiseBefore.Replace(Kept, KeptBefore);
                Assert.That(CommandTemplate.SameWords(withoutNoise, display.DefaultCommand), Is.False, "not the EIC's of now");
                Assert.That(display.IsDefaultCommand(withoutNoise), Is.True, "the EIC's of before");

                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                string withNoise = WithNoiseBefore.Replace(Kept, KeptBefore);
                Assert.That(CommandTemplate.SameWords(withNoise, display.DefaultCommand), Is.False, "not the EIC's of now");
                Assert.That(display.IsDefaultCommand(withNoise), Is.True, "the EIC's of before, the background set apart");
                Assert.That(display.IsDefaultCommand(FormerWithNoise), Is.True, "and the first of all, as before");
                Assert.That(display.IsDefaultCommand(withNoise.Replace("-n {events}", "-n 3")), Is.False, "a line of the user's, near it, stays theirs");

                // a setup that kept it is not changed for it, and has the EIC's of now
                var said = JObject.Parse(JsonUtility.ToJson(display));
                said[EventDisplay.CommandField] = withNoise;
                var now = new JObject { ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)) };
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = said }, now, null, display.GetType(), display.DefaultCommand, display.FormerDefaultCommands), Is.False);
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That(display.CommandIsDefault, Is.True, "the EIC's own, not the user's: no Reset");
                Assert.That(display.Command, Does.Contain(EICEventDisplay.KeptCollections), "every calorimeter's simulated hits kept");

                // a scene that kept it follows the settings again
                var serialized = new SerializedObject(display);
                serialized.FindProperty(EventDisplay.CommandField).stringValue = withNoise;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(display.CommandIsDefault, Is.True);
                Assert.That(display.Command, Is.EqualTo(display.DefaultCommand));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void EICreconKeepsEveryCalorimetersSimulatedHitsAndTheirLinks()
        {
            Assert.That(EICEventDisplay.KeptCollections, Does.StartWith("-Ppodio:output_include_collections="));
            List<string> kept = new List<string>(EICEventDisplay.KeptCollections.Substring("-Ppodio:output_include_collections=".Length).Split(','));
            Assert.That(kept, Does.Contain("EcalBarrelScFiHits").And.Contain("EcalBarrelScFiRawHitLinks"), "the barrel ECal's fibres");
            foreach (string calorimeter in new[] { "HcalBarrel", "EcalEndcapP", "EcalEndcapN", "HcalEndcapN", "EcalBarrelScFi", "EcalBarrelImaging", "LFHCAL", "HcalEndcapPInsert", "B0ECal", "EcalFarForwardZDC", "HcalFarForwardZDC" })
                Assert.That(kept, Does.Contain(calorimeter + "Hits").And.Contain(calorimeter + "HitsContributions").And.Contain(calorimeter + "RawHitAssociations").And.Contain(calorimeter + "RawHitLinks"), calorimeter);
            Assert.That(kept, Is.Unique);
            Assert.That(kept.Count, Is.EqualTo(44));
        }

        [Test]
        public void EICreconsStepsAndRepeatsAreSaidByName()
        {
            // its steps on the way, kept in its output: the fibres' attenuated light and photo-electrons, the imaging
            // layers' hits processed, particle flow's clusters (each such name of its output)
            string[] steps =
            {
                "EcalBarrelScFiNAttenuatedHits", "EcalBarrelScFiPAttenuatedHits", "EcalBarrelScFiNNpeHits", "EcalBarrelScFiPNpeHits",
                "EcalBarrelImagingProcessedHits",
                "EcalEndcapNSplitMergeClusters", "EcalEndcapNRemnantClusters", "EcalEndcapNExpectedClusters",
                "HcalEndcapNSplitMergeClusters", "HcalEndcapNRemnantClusters", "HcalEndcapNExpectedClusters",
                "EcalBarrelRemnantClusters", "EcalBarrelExpectedClusters",
                "HcalBarrelSplitMergeClusters", "HcalBarrelRemnantClusters", "HcalBarrelExpectedClusters",
                "EcalEndcapPSplitMergeClusters", "EcalEndcapPRemnantClusters", "EcalEndcapPExpectedClusters",
                "LFHCALSplitMergeClusters", "LFHCALRemnantClusters", "LFHCALExpectedClusters",
                "HcalEndcapPInsertRemnantClusters", "HcalEndcapPInsertExpectedClusters",
            };
            // what it made, again: hits merged or split, the barrel ECal's clusters together, another clustering,
            // clusters seeded from the truth, the tracks before their filter, with their time or seeded from the truth
            string[] repeats =
            {
                "HcalBarrelMergedHits", "HcalEndcapNMergedHits", "HcalEndcapPInsertMergedHits", "HcalFarForwardZDCSubcellHits",
                "EcalBarrelClusters", "EcalBarrelScFiTopoClusters", "HcalFarForwardZDCClustersBaseline",
                "EcalEndcapNTruthClusters", "EcalEndcapPTruthClusters", "EcalBarrelTruthClusters", "EcalLumiSpecTruthClusters",
                "HcalEndcapNTruthClusters", "HcalBarrelTruthClusters", "EcalFarForwardZDCTruthClusters", "HcalFarForwardZDCTruthClusters",
                "CentralCKFTracksUnfiltered", "CentralCKFTimeTracks", "CentralCKFTimeTracksUnfiltered",
                "CentralCKFTruthSeededTracks", "CentralCKFTruthSeededTracksUnfiltered",
                "CentralCKFTruthSeededTimeTracks", "CentralCKFTruthSeededTimeTracksUnfiltered",
                "B0TrackerCKFTracksUnfiltered", "B0TrackerCKFTruthSeededTracks", "B0TrackerCKFTruthSeededTracksUnfiltered",
            };
            foreach (string name in steps) Assert.That(EICCollections.RoleOf(name), Is.EqualTo(CollectionRole.Step), name);
            foreach (string name in repeats) Assert.That(EICCollections.RoleOf(name), Is.EqualTo(CollectionRole.Repeat), name);
        }

        [Test]
        public void TheSimulationAndWhatEICreconMadeOfItAreTheirOwn()
        {
            string[] own =
            {
                // the simulated hits: of every calorimeter, the fibres' and the imaging layers' among them, and of a tracker
                "EcalBarrelScFiHits", "EcalBarrelImagingHits", "HcalBarrelHits", "EcalEndcapPHits", "EcalEndcapNHits", "HcalEndcapNHits",
                "LFHCALHits", "HcalEndcapPInsertHits", "B0ECalHits", "EcalFarForwardZDCHits", "HcalFarForwardZDCHits", "SiBarrelHits",
                // what EICrecon made of them: the hits, the clusters, the tracks and the particles
                "EcalBarrelScFiRecHits", "EcalBarrelImagingRecHits", "HcalBarrelRecHits", "HcalEndcapNRecHits", "HcalEndcapPInsertRecHits",
                "HcalFarForwardZDCRecHits", "LFHCALRecHits", "SiBarrelTrackerRecHits",
                "EcalBarrelScFiClusters", "EcalBarrelImagingClusters", "HcalBarrelClusters", "HcalFarForwardZDCClusters", "LFHCALClusters",
                "CentralCKFTracks", "B0TrackerCKFTracks", "ReconstructedParticles", "MCParticles",
            };
            foreach (string name in own) Assert.That(EICCollections.RoleOf(name), Is.EqualTo(CollectionRole.Own), name);
            Assert.That((EICCollections.RoleOf(null), EICCollections.RoleOf(string.Empty)), Is.EqualTo((CollectionRole.Own, CollectionRole.Own)));
        }

        [Test]
        public void TheSamplingFractionsAreEICreconsAndTheFibresMeasured()
        {
            Assert.That(EICCollections.SamplingFraction("HcalBarrelHits"), Is.EqualTo(0.033));
            Assert.That(EICCollections.SamplingFraction("EcalBarrelScFiHits"), Is.EqualTo(0.075).Within(0.001), "1 over the mean of 13.31, 13.36 and 13.33: the exact repeats left out");
            Assert.That(EICCollections.SamplingFraction("EcalEndcapNHits"), Is.EqualTo(0.96));
            Assert.That(EICCollections.SamplingFraction("HcalEndcapNHits"), Is.EqualTo(0.0095));
            Assert.That(EICCollections.SamplingFraction("EcalBarrelImagingHits"), Is.EqualTo(0.00429453));
            Assert.That(EICCollections.SamplingFraction("B0ECalHits"), Is.EqualTo(0.998));
            Assert.That(EICCollections.SamplingFraction("LFHCALHits"), Is.EqualTo(0.037), "one value: every layer's but the first");
            // 1: EICrecon's own 1, those that take theirs to their clusters, the reconstructed hits, a tracker, no name
            foreach (string whole in new[] { "EcalEndcapPHits", "EcalFarForwardZDCHits", "EcalLumiSpecHits", "HcalEndcapPInsertHits", "HcalFarForwardZDCHits", "HcalBarrelRecHits", "SiBarrelHits", null })
                Assert.That(EICCollections.SamplingFraction(whole), Is.EqualTo(1), whole ?? "no name");
        }

        [Test]
        public void TheFibresAreReadOutInTheCellTheirLowerBitsName()
        {
            Assert.That(EICCollections.ReadoutMask("EcalBarrelScFiHits"), Is.EqualTo(0x00000003FFFFFFFFUL), "system to grid, bits 0 to 33: the fibre and the place along it left out");
            // the imaging layers' hits are read out in their own cells; the steps and the reconstructed hits hold the readout cell
            foreach (string whole in new[] { "EcalBarrelImagingHits", "EcalBarrelScFiPNpeHits", "EcalBarrelScFiRecHits", "HcalBarrelHits", null })
                Assert.That(EICCollections.ReadoutMask(whole), Is.EqualTo(ulong.MaxValue), whole ?? "no name");
        }

        [Test]
        public void TheDisplayDeclaresThemWhileItIsOn()
        {
            System.Func<string, CollectionRole> roles = CollectionRoles.RoleOf;
            System.Func<string, double> fractions = CollectionRoles.SamplingFractionOf;
            System.Func<string, ulong> masks = CollectionRoles.ReadoutMaskOf;
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That((display.RoleOf("HcalBarrelMergedHits"), display.SamplingFraction("HcalBarrelHits")), Is.EqualTo((CollectionRole.Repeat, 0.033)));
                Assert.That(CollectionRoles.Of("EcalBarrelScFiNNpeHits"), Is.EqualTo(CollectionRole.Step), "declared while the display is on");
                Assert.That(CollectionRoles.SamplingFraction("HcalBarrelHits"), Is.EqualTo(0.033));
                Assert.That(CollectionRoles.ReadoutMask("EcalBarrelScFiHits"), Is.EqualTo(0x00000003FFFFFFFFUL));
                var filter = new EventFilter();
                Assert.That((filter.ShowsCollection("CentralCKFTracksUnfiltered"), filter.ShowsCollection("CentralCKFTracks")), Is.EqualTo((false, true)), "a repeat off at first");
                display.enabled = false;
                Assert.That(CollectionRoles.Declared, Is.False, "let go when off");
                Assert.That(CollectionRoles.ReadoutMask("EcalBarrelScFiHits"), Is.EqualTo(ulong.MaxValue));
            }
            finally
            {
                Object.DestroyImmediate(holder);
                CollectionRoles.RoleOf = roles;
                CollectionRoles.SamplingFractionOf = fractions;
                CollectionRoles.ReadoutMaskOf = masks;
            }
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
