using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// What a reconstruction made of an event, as its file holds it beside the hits: the class of
    /// physics it took the event for and the collision of each hit (a classifier's verdict), and the
    /// true collision of each hit when the file says it too, read through a layout of names, and numbers
    /// in the order of the hits that are not one for each hit said once for their file; the
    /// caption saying it; the hits coloured by collision. And which collisions Fire chooses among:
    /// those that fill the detector.
    /// </summary>
    public sealed class VerdictTests
    {
        private static Particle Primary(int pdg, double charge, Vec3 momentum) => new Particle
        {
            Stage = Stage.Generator, Collection = "MCParticles", Pdg = pdg, Charge = charge, Mass = 0.13957, Status = ParticleStatus.Primary, Momentum = momentum, Parent = -1,
        };

        // An event with four reconstructed hits of one collection and two of another, and what a
        // classifier wrote about it: its class (5, p = 0.87) and the collision of four of the hits.
        private static Event Scored(EventValues values)
        {
            var b = new EventBuilder { Header = new EventHeader { Source = "builder.root", Entry = 4, Process = "DIS, Q² > 10 GeV²", Values = values } };
            b.Add(Primary(211, 1, new Vec3(1, 0, 0)));
            for (int i = 0; i < 4; i++)
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = i, Position = new Vec3(10 * (i + 1), 0, 0), Energy = 1e-4, Time = i, Particle = 0 });
            for (int i = 0; i < 2; i++)
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "CaloHits", Id = i, Position = new Vec3(100, 10 * i, 0), Energy = 0.1, Time = 5, Particle = 0 });
            return b.Build();
        }

        private static EventValues Values() => new EventValues(new List<ValueColumn>
        {
            new ValueColumn { Collection = "Scores", Field = "physicsClass", Values = new double[] { 5 } },
            new ValueColumn { Collection = "Scores", Field = "probability", Values = new double[] { 0.87 } },
            new ValueColumn { Collection = "Scores", Field = "pFake", Values = new double[] { 0.02 } },
            new ValueColumn
            {
                Collection = "Segmentation", Field = "slot", Values = new double[] { 1, 2, 0, 3 },
                Of = new[]
                {
                    new ItemKey(ItemKind.Hit, "TrackerHits", 0), new ItemKey(ItemKind.Hit, "TrackerHits", 1),
                    new ItemKey(ItemKind.Hit, "TrackerHits", 2), new ItemKey(ItemKind.Hit, "CaloHits", 1),
                },
            },
        });

        private static VerdictLayout Layout() => new VerdictLayout
        {
            ClassCollection = "Scores", ClassField = "physicsClass", ProbabilityField = "probability",
            ClassNames = new[] { "c0", "c1", "c2", "c3", "c4", "DIS" },
            SegmentationCollection = "Segmentation", SlotField = "slot",
        };

        [Test]
        public void TheClassAndEachHitsCollisionAreReadThroughTheLayout()
        {
            Event e = Scored(Values());
            Verdict v = Verdict.Of(e, Layout());
            Assert.IsNotNull(v);
            Assert.AreEqual("DIS", v.Class);
            Assert.AreEqual(0.87, v.Probability, 1e-12);
            Assert.AreEqual("Reconstructed as: DIS (p = 0.87)", v.Line);
            CollectionAssert.AreEqual(new[] { 1, 2, 0, -1, -1, 3 }, new[] { v.SlotOf(e, 0), v.SlotOf(e, 1), v.SlotOf(e, 2), v.SlotOf(e, 3), v.SlotOf(e, 4), v.SlotOf(e, 5) },
                "by the hit's collection and number; a hit the segmentation does not hold is -1");

            // a class without a name is said by its number
            VerdictLayout unnamed = Layout();
            unnamed.ClassNames = new string[0];
            Assert.AreEqual("class 5", Verdict.Of(e, unnamed).Class);

            // a classifier named: it is said what made the verdict
            VerdictLayout named = Layout();
            named.Classifier = "GNN";
            Assert.AreEqual("Classified by the GNN as DIS (p = 0.87)", Verdict.Of(e, named).Line);

            // nothing of it: no verdict, so no label anywhere
            Assert.IsNull(Verdict.Of(e, null), "no layout");
            Assert.IsNull(Verdict.Of(Scored(null), Layout()), "no numbers in the file");
            Assert.IsNull(Verdict.Of(Scored(new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Other", Values = new double[] { 1 } } })), Layout()),
                "none of the layout's collections");
        }

        [Test]
        public void ScoresGiveTheHighestClassAndPlainNumbersFollowTheHitsOrder()
        {
            // probabilities summing to one: as they are
            (int best, double p) = Verdict.Highest(new[] { 0.1, 0.7, 0.2 });
            Assert.AreEqual(1, best);
            Assert.AreEqual(0.7, p, 1e-12);
            // raw scores: through a softmax
            (best, p) = Verdict.Highest(new[] { 0.0, 2.0, 0.0 });
            Assert.AreEqual(1, best);
            Assert.AreEqual(Math.Exp(2) / (Math.Exp(2) + 2), p, 1e-12);

            var values = new EventValues(new List<ValueColumn>
            {
                new ValueColumn { Collection = "ClassScores", Values = new[] { 0.05, 0.05, 0.9 } },
                new ValueColumn { Collection = "Segmentation", Values = new double[] { 2, 2, 1, 0, 1 } }, // tracker hits 0-3, then calorimeter hit 0
            });
            Event e = Scored(values);
            var layout = new VerdictLayout
            {
                ClassCollection = "ClassScores", ClassNames = new[] { "a", "b", "upsilon" },
                SegmentationCollection = "Segmentation", SegmentationHits = new[] { "TrackerHits", "CaloHits" },
            };
            Verdict v = Verdict.Of(e, layout);
            Assert.AreEqual("upsilon", v.Class);
            Assert.AreEqual(0.9, v.Probability, 1e-12);
            CollectionAssert.AreEqual(new[] { 2, 2, 1, 0, 1, -1 }, new[] { v.SlotOf(e, 0), v.SlotOf(e, 1), v.SlotOf(e, 2), v.SlotOf(e, 3), v.SlotOf(e, 4), v.SlotOf(e, 5) });
        }

        private static ItemKey Tracker(long id) => new ItemKey(ItemKind.Hit, "TrackerHits", id);
        private static ItemKey Calo(long id) => new ItemKey(ItemKind.Hit, "CaloHits", id);

        // What the segmentation says of each hit of an event, in order; and the truth.
        private static int[] Slots(Verdict v, Event e)
        {
            var slots = new int[e.Hits.Count];
            for (int i = 0; i < slots.Length; i++) slots[i] = v.SlotOf(e, i);
            return slots;
        }

        private static int[] TrueSlots(Verdict v, Event e)
        {
            var slots = new int[e.Hits.Count];
            for (int i = 0; i < slots.Length; i++) slots[i] = v.TrueSlotOf(e, i);
            return slots;
        }

        [Test]
        public void AFieldMayNameOneNumberOfAColumn()
        {
            (string, int) At(string named) => (Verdict.FieldAt(named, out int place), place);
            Assert.AreEqual(("weights", 1), At("weights[1]"));
            Assert.AreEqual(("weights", 0), At(" weights [0] "));
            Assert.AreEqual(("probability", 0), At("probability"), "a field named alone: its first number");
            Assert.AreEqual(("a[b]", 0), At("a[b]"), "no number between the brackets: the name as it is");
            Assert.AreEqual((string.Empty, 0), At(null));

            // an event header's weights, read whole: [class, its probability, P(fake), collisions, accepted]
            Event e = Scored(new EventValues(new List<ValueColumn>
            {
                new ValueColumn { Collection = "Label", Field = "weight", Values = new double[] { 1 } },
                new ValueColumn { Collection = "Label", Field = "weights", Values = new[] { 5, 0.75, 0.125, 1, 1 } },
            }));
            var layout = new VerdictLayout { ClassCollection = "Label", ClassField = "weights[0]", ProbabilityField = "weights[1]", ClassNames = Layout().ClassNames };
            Assert.AreEqual("Reconstructed as: DIS (p = 0.75)", Verdict.Of(e, layout).Line);
            layout.ProbabilityField = "weights[9]";
            Verdict v = Verdict.Of(e, layout);
            Assert.AreEqual("DIS", v.Class);
            Assert.IsTrue(double.IsNaN(v.Probability), "a number the column does not have: not known");
            layout.ProbabilityField = "weight";
            Assert.AreEqual(1.0, Verdict.Of(e, layout).Probability, 1e-12, "a field of its own, beside the member");
            layout.ClassField = "weights";
            Assert.AreEqual("DIS", Verdict.Of(e, layout).Class, "the column named alone: its first number");
            layout.ClassField = "weights[9]";
            Assert.IsNull(Verdict.Of(e, layout), "no number where the layout says: no class");
        }

        [Test]
        public void TheLabelsFakeMultiplicityAndAcceptanceAreRead()
        {
            // [class, its probability, P(fake), collisions, accepted], and a segmentation (a verdict without a class too)
            EventValues Label(double classNumber) => new EventValues(new List<ValueColumn>
            {
                new ValueColumn { Collection = "Label", Field = "weights", Values = new[] { classNumber, 0.87, 0.04, 2, 0 } },
                Values().Columns[3],
            });
            var layout = new VerdictLayout
            {
                ClassCollection = "Label", ClassField = "weights[0]", ProbabilityField = "weights[1]", ClassNames = Layout().ClassNames,
                SegmentationCollection = "Segmentation", SlotField = "slot",
                FakeField = "weights[2]", MultiplicityField = "weights[3]", AcceptedField = "weights[4]", MultiplicityOrMore = 4,
            };
            Event e = Scored(Label(5));
            Verdict v = Verdict.Of(e, layout);
            Assert.AreEqual(0.04, v.Fake, 1e-12);
            Assert.AreEqual(2, v.Multiplicity);
            Assert.AreEqual(false, v.Accepted);
            Assert.AreEqual(false, Verdict.AcceptedOf(e, layout), "from the label alone");
            Assert.AreEqual("Reconstructed as: DIS (p = 0.87)", v.Line, "the line as it was");

            Verdict noClass = Verdict.Of(Scored(Label(double.NaN)), layout);
            Assert.IsFalse(noClass.HasClass);
            Assert.AreEqual(0.04, noClass.Fake, 1e-12, "read when the class is not a number too");
            Assert.AreEqual(2, noClass.Multiplicity);
            Assert.AreEqual(false, noClass.Accepted);

            var silent = new VerdictLayout { ClassCollection = "Label", ClassField = "weights[0]", ClassNames = Layout().ClassNames };
            Verdict notSaid = Verdict.Of(e, silent);
            Assert.IsTrue(double.IsNaN(notSaid.Fake), "no field named: not said");
            Assert.AreEqual(-1, notSaid.Multiplicity);
            Assert.IsNull(notSaid.Accepted);
            Assert.IsNull(Verdict.AcceptedOf(e, silent));
            layout.AcceptedField = "weights[9]";
            Assert.IsNull(Verdict.AcceptedOf(e, layout), "a number the column does not have");
            Assert.IsNull(Verdict.AcceptedOf(Scored(null), layout), "no numbers in the file");
        }

        [Test]
        public void ANumberBelowZeroIsAHitNotScoredAndOneTooLargeIsNoCollision()
        {
            // related to the hits: -1 the hit was not scored; 300 is no collision's; 2.4 is 2
            Event e = Scored(new EventValues(new List<ValueColumn>
            {
                new ValueColumn
                {
                    Collection = "Segmentation", Field = "slot", Values = new[] { 1, -1, 0, 2.4, Verdict.LargestSlot + 45, double.NaN },
                    Of = new[] { Tracker(0), Tracker(1), Tracker(2), Tracker(3), Calo(0), Calo(1) },
                },
            }));
            Verdict v = Verdict.Of(e, Layout());
            CollectionAssert.AreEqual(new[] { 1, -1, 0, 2, -1, -1 }, Slots(v, e), "a hit not held is -1, as one the segmentation leaves out");
            Assert.AreEqual(3, v.Slots.Count);

            // plain numbers, in the order of the hits: the same
            var layout = new VerdictLayout { SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = new[] { "TrackerHits", "CaloHits" } };
            e = Scored(new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Segmentation", Field = "weights", Values = new double[] { -1, -1, 1, 0, 2, Verdict.LargestSlot } } }));
            v = Verdict.Of(e, layout);
            CollectionAssert.AreEqual(new[] { -1, -1, 1, 0, 2, Verdict.LargestSlot }, Slots(v, e));

            // nothing scored: no segmentation, so no verdict
            e = Scored(new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Segmentation", Field = "weights", Values = new double[] { -1, -1, -1, -1, -1, -1 } } }));
            Assert.IsNull(Verdict.Of(e, layout));
        }

        [Test]
        public void TheTrueCollisionOfEachHitIsReadInTheFormsOfTheSegmentation()
        {
            // related to the hits: 0 none of the event's collisions, -1 not known
            var columns = new List<ValueColumn>(Values().Columns)
            {
                new ValueColumn { Collection = "Truth", Field = "trueSlot", Values = new double[] { 2, 0, -1, 1 }, Of = new[] { Tracker(0), Tracker(1), Tracker(3), Calo(1) } },
            };
            Event e = Scored(new EventValues(columns));
            VerdictLayout layout = Layout();
            layout.TruthCollection = "Truth";
            layout.TruthSlotField = "trueSlot";
            Verdict v = Verdict.Of(e, layout);
            Assert.IsTrue(v.HasTrueSlots);
            CollectionAssert.AreEqual(new[] { 1, 2, 0, -1, -1, 3 }, Slots(v, e), "the segmentation, as without a truth");
            CollectionAssert.AreEqual(new[] { 2, 0, -1, -1, -1, 1 }, TrueSlots(v, e), "a hit the truth does not hold, or holds as -1: not known");
            CollectionAssert.AreEqual(new[] { "Scores", "Segmentation", "Truth" }, new List<string>(layout.Collections), "what the reader is asked for");
            Assert.IsFalse(Verdict.Of(e, Layout()).HasTrueSlots, "a layout without a truth");

            // plain numbers, in the order of the hits, as the segmentation's: its collections' hits found once for both
            layout = new VerdictLayout
            {
                SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = new[] { "TrackerHits", "CaloHits" },
                TruthCollection = "Truth", TruthSlotField = "weights",
            };
            e = Scored(new EventValues(new List<ValueColumn>
            {
                new ValueColumn { Collection = "Segmentation", Field = "weights", Values = new double[] { -1, 2, 2, 1, 0, 1 } },
                new ValueColumn { Collection = "Truth", Field = "weights", Values = new double[] { 0, 1, 1, 2, 0 } }, // one number short
            }));
            v = Verdict.Of(e, layout);
            CollectionAssert.AreEqual(new[] { -1, 2, 2, 1, 0, 1 }, Slots(v, e));
            CollectionAssert.AreEqual(new[] { 0, 1, 1, 2, 0, -1 }, TrueSlots(v, e), "a hit beyond the numbers: not known");

            // a truth alone is no verdict; and a truth in the segmentation's own collection is asked for once
            e = Scored(new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Truth", Field = "weights", Values = new double[] { 1, 1, 1, 1, 1, 1 } } }));
            Assert.IsNull(Verdict.Of(e, layout));
            layout.TruthCollection = "Segmentation";
            CollectionAssert.AreEqual(new[] { "Segmentation" }, new List<string>(layout.Collections));
        }

        [Test]
        public void NumbersInTheOrderOfTheHitsFollowTheNamedCollectionsEachHitByItsNumber()
        {
            // tracker hits 0, 1, 2; none of the collection the event lacks; calorimeter hits 0, 1; then numbers of hits it does not have
            var values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Segmentation", Field = "weights", Values = new double[] { 1, 2, 3, 0, 1, 2, 2 } } });
            var b = new EventBuilder { Header = new EventHeader { Source = "builder.root", Values = values } };
            // the hits as a file may hold them: the collections mixed, each one's hits out of order, and a collection not named
            void Add(string collection, long id) => b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = new Vec3(id, 0, 0), Energy = 1e-4, Particle = -1 });
            Add("CaloHits", 1);
            Add("TrackerHits", 2);
            Add("TriggerHits", 0);
            Add("TrackerHits", 0);
            Add("CaloHits", 0);
            Add("TrackerHits", 1);
            Event e = b.Build();
            var layout = new VerdictLayout { SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = new[] { "TrackerHits", "MissingHits", "CaloHits" } };
            Verdict v = Verdict.Of(e, layout);
            CollectionAssert.AreEqual(new[] { 1, 3, -1, 1, 0, 2 }, Slots(v, e), "a collection the event lacks counts as empty; a collection not named is not segmented");
            Assert.AreEqual(5, v.Slots.Count, "the numbers beyond the hits are left over");
        }

        // Numbers that relate to no hit, in an event of a file of its own (each test's said once for its file):
        // three tracker hits and two calorimeter hits, read in that order.
        private static Event InOrder(string file, params double[] numbers)
        {
            var values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Segmentation", Field = "weights", Values = numbers } });
            var b = new EventBuilder { Header = new EventHeader { Source = file, Entry = 7, Values = values } };
            for (int i = 0; i < 3; i++) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = i, Position = new Vec3(i, 0, 0), Energy = 1e-4, Particle = -1 });
            for (int i = 0; i < 2; i++) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "CaloHits", Id = i, Position = new Vec3(0, i, 0), Energy = 1e-4, Particle = -1 });
            return b.Build();
        }

        private static VerdictLayout InOrderLayout(params string[] hits) => new VerdictLayout
        {
            SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = hits.Length > 0 ? hits : new[] { "TrackerHits", "CaloHits" },
        };

        // What is said of a file's numbers (Verdict.Mismatched), while a test runs.
        private sealed class Heard : IDisposable
        {
            private readonly string file;
            public readonly List<string> Said = new List<string>();

            public Heard(string file)
            {
                this.file = file;
                Verdict.Mismatched += Hear;
            }

            private void Hear(string what)
            {
                if (what.StartsWith(file, StringComparison.Ordinal)) Said.Add(what);
            }

            public void Dispose() => Verdict.Mismatched -= Hear;
        }

        [Test]
        public void MoreNumbersThanHitsInOrderAreSaidOnceForTheFile()
        {
            string file = "more-" + Guid.NewGuid().ToString("N") + ".root";
            using (var heard = new Heard(file))
            {
                // two numbers beyond the hits: those of a collection the file does not hold (or that was not read)
                Event e = InOrder(file, 1, 1, 2, 0, 2, 1, 1);
                Verdict v = Verdict.Of(e, InOrderLayout());
                CollectionAssert.AreEqual(new[] { 1, 1, 2, 0, 2 }, Slots(v, e), "one for each hit, as far as both go");
                Assert.AreEqual("Segmentation: 7 numbers for 5 hits in order, 2 left over", v.Mismatch);
                Assert.AreEqual(1, heard.Said.Count, "said");
                StringAssert.StartsWith(file + " (entry 7): Segmentation: 7 numbers for 5 hits in order, 2 left over.", heard.Said[0]);
                StringAssert.Contains("TrackerHits, CaloHits", heard.Said[0], "and the collections they are read against");

                // the file's other events: said once for the file
                Assert.AreEqual("Segmentation: 6 numbers for 5 hits in order, 1 left over", Verdict.Of(InOrder(file, 1, 1, 2, 0, 2, 1), InOrderLayout()).Mismatch);
                Assert.AreEqual(1, heard.Said.Count, "once for the file");

                // read against other collections, the numbers fall on other hits: said again
                Assert.AreEqual("Segmentation: 7 numbers for 3 hits in order, 4 left over", Verdict.Of(e, InOrderLayout("TrackerHits")).Mismatch);
                Assert.AreEqual(2, heard.Said.Count);

                // one number for each hit, or numbers related to their hits: nothing to say
                Assert.IsEmpty(Verdict.Of(InOrder(file, 1, 1, 2, 0, 2), InOrderLayout()).Mismatch);
                Assert.IsEmpty(Verdict.Of(Scored(Values()), Layout()).Mismatch);
                Assert.AreEqual(2, heard.Said.Count);
            }
        }

        [Test]
        public void FewerNumbersThanHitsInOrderAreSaidOnceForTheFile()
        {
            string file = "fewer-" + Guid.NewGuid().ToString("N") + ".root";
            using (var heard = new Heard(file))
            {
                // the last two hits without a number: a collection the file holds that the numbers do not count
                Event e = InOrder(file, 2, 1, 0);
                Verdict v = Verdict.Of(e, InOrderLayout());
                CollectionAssert.AreEqual(new[] { 2, 1, 0, -1, -1 }, Slots(v, e), "a hit beyond the numbers: not segmented");
                Assert.AreEqual("Segmentation: 3 numbers for 5 hits in order, 2 hits without one", v.Mismatch);
                Assert.AreEqual(1, heard.Said.Count);
                StringAssert.StartsWith(file + " (entry 7): Segmentation: 3 numbers for 5 hits in order, 2 hits without one.", heard.Said[0]);
                Verdict.Of(InOrder(file, 2, 1, 0, 1), InOrderLayout());
                Assert.AreEqual(1, heard.Said.Count, "once for the file");

                // the truth's numbers short too: both said, in one
                VerdictLayout layout = InOrderLayout();
                layout.TruthCollection = "Truth";
                layout.TruthSlotField = "weights";
                string other = "truth-" + Guid.NewGuid().ToString("N") + ".root";
                using (var heardOther = new Heard(other))
                {
                    var values = new EventValues(new List<ValueColumn>
                    {
                        new ValueColumn { Collection = "Segmentation", Field = "weights", Values = new double[] { 2, 1, 0, 1 } },
                        new ValueColumn { Collection = "Truth", Field = "weights", Values = new double[] { 2, 1, 0, 1, 1, 0 } },
                    });
                    var b = new EventBuilder { Header = new EventHeader { Source = other, Entry = 3, Values = values } };
                    for (int i = 0; i < 5; i++) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = i < 3 ? "TrackerHits" : "CaloHits", Id = i < 3 ? i : i - 3, Position = new Vec3(i, 0, 0), Energy = 1e-4, Particle = -1 });
                    Verdict both = Verdict.Of(b.Build(), layout);
                    Assert.AreEqual("Segmentation: 4 numbers for 5 hits in order, 1 hit without one; Truth: 6 numbers for 5 hits in order, 1 left over", both.Mismatch);
                    Assert.AreEqual(1, heardOther.Said.Count, "one warning for the file");
                }
            }
        }

        [Test]
        public void TheNumbersAreKeptWithTheEvent()
        {
            var stream = new MemoryStream();
            EventIO.Write(stream, new[] { Scored(Values()), Scored(null) });
            stream.Position = 0;
            List<Event> back = EventIO.Read(stream);
            Verdict v = Verdict.Of(back[0], Layout());
            Assert.AreEqual("Reconstructed as: DIS (p = 0.87)", v.Line);
            Assert.AreEqual(3, v.SlotOf(back[0], 5));
            Assert.AreEqual(4, back[0].Header.Values.Find("Segmentation", "slot").Of.Length);
            Assert.IsNull(back[1].Header.Values, "an event without them has none");
            // and through what keeps a stage of an event: the hits are found by their names, not their places
            Event reconstruction = EventMerge.StageOnly(back[0], Stage.Reconstruction);
            Assert.AreEqual(3, Verdict.Of(reconstruction, Layout()).SlotOf(reconstruction, reconstruction.Hits.Count - 1));
        }

        [Test]
        public void TheCaptionSaysTheProcessAndWhatTheReconstructionTookItFor()
        {
            VerdictLayout users = Verdict.Layout;
            EventFilter usersFilter = EventFilter.Current;
            EventFilter.Current = new EventFilter();
            try
            {
                string view = OutreachDisplay.ViewDescription();
                List<string> Lines(OutreachLook look, Event e)
                {
                    // the view and the stages shown are the user's Scene view's: left out of the comparison
                    List<string> lines = OutreachDisplay.CaptionLines(look, e, 0);
                    string stage = OutreachDisplay.StageDescription(e);
                    lines.RemoveAll(line => (view.Length > 0 && line.Contains(view)) || (stage.Length > 0 && line.Contains(stage)));
                    return lines;
                }
                Verdict.Layout = Layout();
                var old = new OutreachLook { Lines = "{process}\n{runevent}" }; // written before there was a verdict
                CollectionAssert.AreEqual(new[] { "Process: DIS, Q² > 10 GeV²", "Reconstructed as: DIS (p = 0.87)", "Event 4" }, Lines(old, Scored(Values())));
                CollectionAssert.AreEqual(new[] { "Process: DIS, Q² > 10 GeV²", "Reconstructed as: DIS (p = 0.87)", "Event 4", "builder.root" }, Lines(new OutreachLook(), Scored(Values())));
                CollectionAssert.AreEqual(new[] { "Process: DIS, Q² > 10 GeV²", "Event 4", "builder.root" }, Lines(new OutreachLook(), Scored(null)),
                    "no verdict in the file: no line for it, empty or not");
                Verdict.Layout = null;
                CollectionAssert.AreEqual(new[] { "Process: DIS, Q² > 10 GeV²", "Event 4", "builder.root" }, Lines(new OutreachLook(), Scored(Values())),
                    "an experiment without a classifier: nothing said of one");
            }
            finally
            {
                Verdict.Layout = users;
                EventFilter.Current = usersFilter;
            }
        }

        [Test]
        public void HitsAreColouredByTheirCollisionAndGreyWhenRejected()
        {
            Assert.AreEqual(HitLayer.SlotColours[0], HitLayer.SlotColour(1));
            Assert.AreEqual(HitLayer.SlotColours[1], HitLayer.SlotColour(2));
            Assert.AreEqual(HitLayer.SlotColours[2], HitLayer.SlotColour(3));
            Assert.AreEqual(HitLayer.SlotColours[2], HitLayer.SlotColour(7), "the third and later share a colour");
            Assert.AreEqual(HitLayer.UnsegmentedGrey, HitLayer.SlotColour(0), "rejected");

            var host = new GameObject("RootView test verdict hits") { hideFlags = HideFlags.HideAndDontSave };
            var kept = new KeptSession();
            VerdictLayout users = Verdict.Layout;
            bool stages = StageColours.On;
            try
            {
                StageColours.On = false;
                EventSelection.Particle = -1;
                EventDrawing.ShowHits = true;
                EventFilter.Current = new EventFilter();
                Verdict.Layout = null;
                var layer = host.AddComponent<HitLayer>();
                layer.AllHits = true;
                EventQueue.Push(Scored(Values()));
                Assert.AreEqual(6, layer.Hits);
                Color[] plain = Colours(host);
                for (int hit = 0; hit < 6; hit++)
                    Assert.AreNotEqual(HitLayer.UnsegmentedGrey, plain[4 * hit], "no grey without a segmentation");

                Verdict.Layout = Layout();
                layer.Rebuild();
                Color[] colours = Colours(host);
                var expected = new[] { HitLayer.SlotColour(1), HitLayer.SlotColour(2), HitLayer.SlotColour(0), plain[12], plain[16], HitLayer.SlotColour(3) };
                for (int hit = 0; hit < 6; hit++)
                    Assert.AreEqual(expected[hit], colours[4 * hit], "hit " + hit + " (four corners each); one the segmentation does not hold keeps its colour");
            }
            finally
            {
                Verdict.Layout = users;
                StageColours.On = stages;
                UnityEngine.Object.DestroyImmediate(host);
                kept.Dispose();
            }
        }

        [Test]
        public void WithTheStagesToldApartTheCollisionStillColoursTheReconstructedHitsAndLeavesTheSimulatedAlone()
        {
            var host = new GameObject("RootView test verdict stages") { hideFlags = HideFlags.HideAndDontSave };
            var kept = new KeptSession();
            VerdictLayout users = Verdict.Layout;
            bool stages = StageColours.On;
            try
            {
                StageColours.On = true;
                EventSelection.Particle = -1;
                EventDrawing.ShowHits = true;
                EventFilter.Current = new EventFilter();
                var b = new EventBuilder { Header = new EventHeader { Source = "builder.root", Entry = 4, Values = Values() } };
                b.Add(Primary(211, 1, new Vec3(1, 0, 0)));
                for (int i = 0; i < 4; i++)
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = i, Position = new Vec3(10 * (i + 1), 0, 0), Energy = 1e-4, Time = i, Particle = 0 });
                for (int i = 0; i < 2; i++)
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "CaloHits", Id = i, Position = new Vec3(100, 10 * i, 0), Energy = 0.1, Time = 5, Particle = 0 });
                // what was simulated where the first tracker hits are: they are good
                for (int i = 0; i < 2; i++)
                    b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = i, Position = new Vec3(10 * (i + 1), 0, 0), Energy = 1e-4, Time = i, Particle = 0 });
                Event e = b.Build();

                Verdict.Layout = null;
                var layer = host.AddComponent<HitLayer>();
                layer.AllHits = true;
                EventQueue.Push(e);
                Assert.AreEqual(8, layer.Hits);
                Color[] plain = Colours(host);
                Verdict.Layout = Layout();
                layer.Rebuild();
                Color[] colours = Colours(host);
                Assert.AreEqual(HitLayer.SlotColour(1), colours[0], "a hit reconstructed well: its collision's colour over the quality's");
                Assert.AreEqual(HitLayer.SlotColour(2), colours[4]);
                Assert.AreEqual(HitLayer.SlotColour(0), colours[8], "rejected: grey");
                Assert.AreEqual(plain[12], colours[12], "not segmented: as the stages have it");
                Assert.AreEqual(HitLayer.SlotColour(3), colours[20]);
                Assert.AreEqual(plain[24], colours[24], "a simulated hit is left alone");
                Assert.AreEqual(plain[28], colours[28]);
                Assert.AreNotEqual(HitLayer.UnsegmentedGrey, colours[24], "a simulated hit is not grey");
            }
            finally
            {
                Verdict.Layout = users;
                StageColours.On = stages;
                UnityEngine.Object.DestroyImmediate(host);
                kept.Dispose();
            }
        }

        private static Color[] Colours(GameObject host)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == "Hits") return f.sharedMesh.colors;
            Assert.Fail("no hits drawn");
            return null;
        }

        [Test]
        public void FireChoosesCollisionsThatFillTheDetector()
        {
            // pT 1 GeV each; along the beam (η 3) or across it (η 0)
            Event With(int across, int along, int entry)
            {
                var b = new EventBuilder { Header = new EventHeader { Entry = entry } };
                for (int i = 0; i < across; i++) b.Add(Primary(211, 1, new Vec3(Math.Cos(i), Math.Sin(i), 0)));
                for (int i = 0; i < along; i++) b.Add(Primary(211, 1, new Vec3(Math.Cos(i), Math.Sin(i), Math.Sinh(3))));
                b.Add(Primary(22, 0, new Vec3(1, 0, 0))); // neutral: not a track
                return b.Build();
            }
            (int tracks, double pt) = Collisions.Wide(With(2, 5, 0));
            Assert.AreEqual(2, tracks);
            Assert.AreEqual(2.0, pt, 1e-9);
            Assert.IsTrue(Collisions.Lively(With(Collisions.WideTracks, 0, 0)));
            Assert.IsFalse(Collisions.Lively(With(Collisions.WideTracks - 1, 9, 0)), "many tracks, but along the beams");

            // two that fill it: first, the widest first; then the best of the others up to the least choice
            var all = new List<Event>();
            for (int i = 0; i < 10; i++) all.Add(With(i == 3 ? 5 : i == 7 ? 4 : i % 3, 6, i));
            List<Event> pool = Collisions.Choice(all);
            Assert.AreEqual(Collisions.LeastChoice, pool.Count, "too few fill the detector: the best-ranked others join them");
            Assert.AreEqual(3, pool[0].Header.Entry);
            Assert.AreEqual(7, pool[1].Header.Entry);
            CollectionAssert.AreEqual(new[] { 3, 7, 2, 5, 8, 1 }, pool.ConvertAll(one => (int)one.Header.Entry), "then those with most wide tracks, in the file's order");

            // many that fill it: only those
            var many = new List<Event>();
            for (int i = 0; i < 12; i++) many.Add(With(i < 8 ? 3 + i % 2 : 0, 0, i));
            Assert.AreEqual(8, Collisions.Choice(many).Count);

            // one wide track at least to join; none anywhere: all of them rather than none
            var narrow = new List<Event> { With(3, 0, 0), With(0, 4, 1), With(1, 0, 2) };
            CollectionAssert.AreEqual(new[] { 0, 2 }, Collisions.Choice(narrow).ConvertAll(one => (int)one.Header.Entry));
            Assert.AreEqual(2, Collisions.Choice(new List<Event> { With(0, 3, 0), With(0, 2, 1) }).Count);
        }
    }
}
