using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// What a classifier made of a fired event's time frame, kept on the event's row (<see cref="CandidateSummary"/>): each
    /// candidate's class, probability, P(fake), collisions, acceptance and hits; which candidate is the row's own (of those
    /// the file lists a collision for, the one that put the most hits in one, the more probable on a tie; else the most
    /// probable accepted); kept under a collection of its own, so that the row is taken for no candidate and keeps it when
    /// saved; and what is said of it.
    /// </summary>
    public sealed class CandidateSummaryTests
    {
        // A classifier's numbers as a file of candidates holds them: [class, P(class), P(fake), collisions, accepted] in the
        // label, one collision number per hit in the order of the tracker's hits (-1 not scored), and the collisions the file
        // lists from the third number of its list: how many, then each one's time and stream.
        private static VerdictLayout Layout() => new VerdictLayout
        {
            Classifier = "GNN",
            ClassCollection = "Label", ClassField = "weights[0]", ProbabilityField = "weights[1]", FakeField = "weights[2]",
            MultiplicityField = "weights[3]", AcceptedField = "weights[4]", MultiplicityOrMore = 4,
            ClassNames = new[] { "dis1", "dis10", "rho", "jpsi" }, ClassTitles = new[] { "NC DIS, Q² ≥ 1 GeV²", "NC DIS, Q² ≥ 10 GeV²" },
            SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = new[] { "TrackerHits" },
            CollisionsCollection = "Info", CollisionsField = "weights[2]",
            CandidatesPerFrame = 1000,
        };

        // Candidate c of a frame (3 unless said): its label (null: none), its hits' collision numbers, how many collisions its
        // file lists.
        private static Event Candidate(int c, double[] label, double[] slots, int listed, int frame = 3)
        {
            var b = new EventBuilder();
            for (int i = 0; i < Math.Max(1, slots.Length); i++)
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = i, Position = new Vec3(10 * (i + 1), c, 0), Energy = 1e-3, Particle = -1 });
            var columns = new List<ValueColumn>();
            if (label != null) columns.Add(new ValueColumn { Collection = "Label", Field = "weights", Values = label });
            if (slots.Length > 0) columns.Add(new ValueColumn { Collection = "Segmentation", Field = "weights", Values = slots });
            var info = new List<double> { 0, 0, listed };
            for (int k = 0; k < listed; k++) info.AddRange(new[] { 3798.5 + k, 0 });
            columns.Add(new ValueColumn { Collection = "Info", Field = "weights", Values = info.ToArray() });
            b.Header = new EventHeader { Source = "fired-6.segmented.root", Number = frame * 1000 + c, Entry = c, Values = new EventValues(columns) };
            return b.Build();
        }

        // A frame as a classifier leaves one for a collision fired: an unlabelled candidate, the noise taken for rho, the
        // collision in three candidates (two of the same hits, the more probable second), and one rejected holding some of it.
        private static List<Event> Frame() => new List<Event>
        {
            Candidate(0, null, Array.Empty<double>(), 0),
            Candidate(1, new[] { 2, 0.99, 0.0001, 1, 1 }, new double[] { 1, 1, 0, -1 }, 0),
            Candidate(7, new[] { 1, 0.768, 0.00008, 1, 1 }, new double[] { 1, 1, 1, 1, -1 }, 1),
            Candidate(8, new[] { 1, 0.8147, 0.00039, 1, 1 }, new double[] { 1, 1, 1, 1, -1 }, 1),
            Candidate(11, new[] { 1, 0.707, 0.0003, 1, 1 }, new double[] { 1, 1 }, 1),
            Candidate(9, new[] { 1, 0.086, 0.89, 0, 0 }, new double[] { 1, 0, 0, 0, 0, 0 }, 0),
        };

        [Test]
        public void TheRowsOwnCandidateIsTheOneThatPutTheMostHitsInACollisionTheFileLists()
        {
            VerdictLayout layout = Layout();
            CandidateSummary s = CandidateSummary.Of(Frame(), layout);
            Assert.That(s, Is.Not.Null);
            Assert.That(s.Frame, Is.EqualTo(3));
            Assert.That(s.By, Is.EqualTo("GNN"));
            Assert.That(s.Candidates.ConvertAll(c => c.Number), Is.EqualTo(new[] { 0, 1, 7, 8, 9, 11 }), "by their number in the frame");
            CandidateSummary.Candidate own = s.Own;
            Assert.That(own, Is.Not.Null);
            Assert.That((own.Name, own.Class, own.ClassNumber, own.Accepted, own.Multiplicity), Is.EqualTo(("c8", "dis10", 1, (bool?)true, 1)), "c7 puts as many hits in it: the more probable");
            Assert.That(own.Probability, Is.EqualTo(0.8147).Within(1e-12));
            Assert.That(own.Fake, Is.EqualTo(0.00039).Within(1e-12));
            Assert.That((own.Hits, own.Kept, own.Listed), Is.EqualTo((4, 4, 1)), "the hit not scored is not counted");
            Assert.That(s.Holding, Is.EqualTo(3), "c7, c8, c11 hold the collision");
            CandidateSummary.Candidate rejected = s.Candidates.Find(c => c.Number == 9);
            Assert.That((rejected.Accepted, rejected.Hits, rejected.Kept, rejected.Listed), Is.EqualTo(((bool?)false, 6, 1, 0)));
            Assert.That(rejected.Short, Is.EqualTo("✕ dis10"));
            Assert.That(s.Candidates.Find(c => c.Number == 0).HasClass, Is.False, "unlabelled");
            Assert.That(own.Short, Is.EqualTo("dis10 .81"));

            // a candidate of another frame is not of it
            List<Event> two = Frame();
            two.Add(Candidate(4, new[] { 0, 0.9, 0.001, 1, 1 }, new double[] { 1, 1, 1, 1, 1, 1, 1 }, 1, 4));
            CandidateSummary first = CandidateSummary.Of(two, layout);
            Assert.That(first.Candidates.Count, Is.EqualTo(6), "frame 4's candidate left out");
            Assert.That(first.Own.Name, Is.EqualTo("c8"), "frame 4's, though it put more hits in a collision");
            Assert.That(CandidateSummary.Of(new List<Event>(), layout), Is.Null);
            Assert.That(CandidateSummary.Of(Frame(), null), Is.Null, "no layout");
        }

        [Test]
        public void WithoutACollisionListedTheRowsCandidateIsTheMostProbableAccepted()
        {
            var c = new List<CandidateSummary.Candidate>
            {
                new CandidateSummary.Candidate { Number = 1, Class = "rho", Probability = 0.99, Accepted = false, Kept = 40 },
                new CandidateSummary.Candidate { Number = 2, Class = "jpsi", Probability = 0.6, Accepted = true, Kept = 3 },
                new CandidateSummary.Candidate { Number = 3, Class = "dis1", Probability = 0.7, Accepted = true, Kept = 1 },
                new CandidateSummary.Candidate { Number = 4, Probability = 0.95, Accepted = true },
            };
            Assert.That(CandidateSummary.Choose(c), Is.EqualTo(2), "the rejected and the unlabelled are not taken");
            c[0].Listed = 1;
            Assert.That(CandidateSummary.Choose(c), Is.EqualTo(0), "one that lists a collision comes first, accepted or not");
            Assert.That(CandidateSummary.Choose(new List<CandidateSummary.Candidate>()), Is.EqualTo(-1));
            Assert.That(CandidateSummary.Choose(new[] { new CandidateSummary.Candidate { Number = 5, Class = "rho", Accepted = false } }), Is.EqualTo(-1), "none accepted, none listing");
        }

        [Test]
        public void TheSummaryIsKeptOnTheRowUnderACollectionOfItsOwnAndSavedWithIt()
        {
            VerdictLayout layout = Layout();
            VerdictLayout scenes = Verdict.Layout;
            string path = Path.Combine(Path.GetTempPath(), "rootview-candidates-" + Guid.NewGuid().ToString("N") + ".rve");
            try
            {
                Verdict.Layout = layout;
                CandidateSummary s = CandidateSummary.Of(Frame(), layout);
                Event row = Row(), twin = Row();
                row.PutValues(CandidateSummary.Collection, s.Columns());
                twin.PutValues(CandidateSummary.Collection, s.Columns());
                Assert.That(CandidateSummary.Holds(row), Is.True);
                Assert.That(row.Header.Values.Find("MCParticles", Truth.StatusField), Is.Not.Null, "the row's own numbers kept");

                // no candidate: not in a frame, no verdict of its own, not rejected, not laid over another
                Assert.That(FrameOverlay.TryFrameOf(row, out _, out _), Is.False);
                Assert.That(FrameOverlay.SameFrame(row, twin), Is.False);
                Assert.That(FrameOverlay.IsRejected(row), Is.False);
                Assert.That(Verdict.Of(row, layout), Is.Null);
                Assert.That(Verdict.ClassOf(row, layout), Is.Null);
                Assert.That(Verdict.AcceptedOf(row, layout), Is.Null);

                // read back as it was made
                CandidateSummary back = CandidateSummary.Of(row, layout);
                Same(back, s);

                // and so once saved and loaded
                EventIO.Save(path, new[] { row });
                Event loaded = EventIO.Load(path)[0];
                Same(CandidateSummary.Of(loaded, layout), s);

                // put again: in place of the first; none: gone, the rest kept
                var one = CandidateSummary.Of(new List<Event> { Frame()[3] }, layout);
                row.PutValues(CandidateSummary.Collection, one.Columns());
                Assert.That(CandidateSummary.Of(row, layout).Candidates.Count, Is.EqualTo(1));
                row.PutValues(CandidateSummary.Collection, null);
                Assert.That(CandidateSummary.Holds(row), Is.False);
                Assert.That(row.Header.Values.Find("MCParticles", Truth.StatusField), Is.Not.Null);
                Event.Empty.PutValues(CandidateSummary.Collection, s.Columns());
                Assert.That(CandidateSummary.Holds(Event.Empty), Is.False, "the one empty event is everyone's");
                Assert.That(CandidateSummary.Of(Row(), layout), Is.Null, "a row without one");
            }
            finally
            {
                Verdict.Layout = scenes;
                if (File.Exists(path)) File.Delete(path);
            }
        }

        // A fired collision's row, as a run reads it back: its generator's particles and their statuses, numbered as the
        // collision file numbers it (the classifier's frame numbering is no business of the row's).
        private static Event Row()
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = 0, Pdg = 11, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, -8), Parent = -1 });
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = 0, Position = new Vec3(10, 0, 0), Energy = 1e-3, Particle = -1 });
            b.Header = new EventHeader
            {
                Source = "Collision from collisions.root + fastsim + reconstruction", Number = 6, Entry = 6,
                Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = new double[] { 1 }, Of = new[] { new ItemKey(ItemKind.Particle, "MCParticles", 0) } } }),
            };
            return b.Build();
        }

        private static void Same(CandidateSummary back, CandidateSummary made)
        {
            Assert.That(back, Is.Not.Null);
            Assert.That((back.Frame, back.Chosen, back.By, back.OrMore), Is.EqualTo((made.Frame, made.Chosen, made.By, made.OrMore)));
            Assert.That(back.Candidates.Count, Is.EqualTo(made.Candidates.Count));
            for (int i = 0; i < made.Candidates.Count; i++)
            {
                CandidateSummary.Candidate a = back.Candidates[i], b = made.Candidates[i];
                Assert.That((a.Number, a.ClassNumber, a.Class, a.Multiplicity, a.Accepted, a.Hits, a.Kept, a.Listed), Is.EqualTo((b.Number, b.ClassNumber, b.Class, b.Multiplicity, b.Accepted, b.Hits, b.Kept, b.Listed)), b.Name);
                Assert.That(a.Probability, Is.EqualTo(b.Probability), b.Name);
                Assert.That(a.Fake, Is.EqualTo(b.Fake), b.Name);
            }
        }

        [Test]
        public void TheSummaryIsSaidInALineAndInFullAgainstTheTruth()
        {
            VerdictLayout layout = Layout();
            CandidateSummary s = CandidateSummary.Of(Frame(), layout);
            Assert.That(s.Line(-1), Is.EqualTo("GNN: dis10 (p = 0.81) ✗"), "the truth says another class");
            Assert.That(s.Line(1), Is.EqualTo("GNN: dis10 (p = 0.81) ✓"));
            Assert.That(s.Line(0), Is.EqualTo("GNN: dis10 (p = 0.81)"), "the truth names none");
            Assert.That(s.Said(s.Own), Is.EqualTo("c8: dis10 (p = 0.81), P(fake) 0.0004, 1 collision predicted, accepted; 4 of its 4 hits scored put in a collision, 1 collision listed"));

            string full = s.Tooltip("Truth: dis1, Q² = 7.46 GeV²: not the GNN's class (red).", layout);
            string[] lines = full.Split('\n');
            Assert.That(lines[0], Is.EqualTo("Classified by the GNN as dis10 (NC DIS, Q² ≥ 10 GeV²), p = 0.81; P(fake) 0.0004, 1 collision predicted, accepted."));
            Assert.That(lines[1], Does.StartWith("Its candidate: c8 of the 6 of frame 3"));
            Assert.That(lines[2], Does.StartWith("Truth: dis1"));
            Assert.That(lines[3], Is.EqualTo("The frame's other candidates:"));
            Assert.That(lines.Length, Is.EqualTo(4 + 5), "the five others, a line each");
            Assert.That(full, Does.Contain("c9: dis10 (p = 0.09), P(fake) 0.89, 0 collisions predicted, rejected"));
            Assert.That(full, Does.Contain("c0: no class"));

            // no candidate of its own
            var none = new CandidateSummary { By = "GNN" };
            none.Candidates.Add(new CandidateSummary.Candidate { Number = 1, Class = "rho", Accepted = false });
            Assert.That(none.Line(0), Is.EqualTo("GNN: no candidate of its own"));
            Assert.That(none.Tooltip(null, layout), Does.StartWith("None of the 1 candidates the GNN found in the frame is this collision's"));
        }
    }
}
