using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// A reconstruction's segmentation of the hits into collisions held against the ground truth's: each of
    /// its collision numbers matched to the truth's collision it shares the most hits with, and each segmented
    /// hit right, shared, wrong or not judged; through the simulated hits and their particles (as the truth has
    /// them now), or by the true collision the reconstruction's file gives each hit; the particles each
    /// reconstructed hit was matched to; and the segmented hits drawn green, orange or red in the plain look,
    /// what was rejected quieter, by collision otherwise; the legend's switches kept through Show all and Back.
    /// </summary>
    public sealed class SegmentationQualityTests
    {
        // code + 100 × class + 10 000 × collision; background in bands of 10 within class 0
        private static GeneratorStatusCode Scheme() => new GeneratorStatusCode
        {
            ClassStep = 100, SlotStep = 10000, BandStep = 10, LargestCode = 9,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "band one", "band two" },
        };

        private const int Alpha = 10101, Gamma = 20301, BandOne = 11, GeneratorsOwn = 1;

        private static VerdictLayout Layout() => new VerdictLayout { SegmentationCollection = "Segmentation", SlotField = "slot" };

        // An event built a hit at a time: particles with their statuses (each a particle of the generator and
        // what the simulation made of it), their simulated hits, and reconstructed hits with their collision.
        private sealed class Frame
        {
            private readonly EventBuilder b = new EventBuilder();
            private readonly List<ItemKey> particleKeys = new List<ItemKey>(), hitKeys = new List<ItemKey>(), trueKeys = new List<ItemKey>();
            private readonly List<double> statuses = new List<double>(), slots = new List<double>(), trueSlots = new List<double>();
            private int particles;
            private long ids;

            // the particle the simulation made, by its index (its origin is its parent's)
            public int Particle(int status)
            {
                int parent = b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = particles, Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                particleKeys.Add(new ItemKey(ItemKind.Particle, "MCParticles", particles++));
                statuses.Add(status);
                int made = b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = particles, Pdg = 11, Charge = -1, Status = ParticleStatus.Secondary, Momentum = new Vec3(0, 1, 0), Parent = parent });
                particleKeys.Add(new ItemKey(ItemKind.Particle, "MCParticles", particles++));
                statuses.Add(0);
                return made;
            }

            // cell: the detector's cell it is in (0: none said)
            public int SimHit(int particle, double x, ulong cell = 0) =>
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSim", Id = ids++, Position = new Vec3(x, 0, 0), Energy = 1e-4, Particle = particle, CellId = cell });

            // slot: the collision the segmentation put it in (0 rejected); below 0, not in the segmentation. truly: the
            // collision the reconstruction's file says it truly belongs to (TruthLayout); none said if left out
            public int RecHit(double x, int slot, string collection = "TrackerRec", int? truly = null, ulong cell = 0)
            {
                long id = ids++;
                int i = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = new Vec3(x, 0, 0), Energy = 1e-4, Particle = -1, CellId = cell });
                if (slot >= 0)
                {
                    hitKeys.Add(new ItemKey(ItemKind.Hit, collection, id));
                    slots.Add(slot);
                }
                if (truly.HasValue)
                {
                    trueKeys.Add(new ItemKey(ItemKind.Hit, collection, id));
                    trueSlots.Add(truly.Value);
                }
                return i;
            }

            // the file's own word that a reconstructed hit stands for a simulated one
            public void Link(int reconstructed, int simulated) =>
                b.Add(new Link { Stage = Stage.Reconstruction, Collection = "HitLinks", From = new ItemRef(ItemKind.Hit, reconstructed), To = new ItemRef(ItemKind.Hit, simulated), Weight = 1 });

            public Event Build()
            {
                var columns = new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = particleKeys.ToArray() } };
                if (slots.Count > 0) columns.Add(new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() });
                if (trueSlots.Count > 0) columns.Add(new ValueColumn { Collection = "Truth", Field = "trueSlot", Values = trueSlots.ToArray(), Of = trueKeys.ToArray() });
                b.Header = new EventHeader { Source = "frame.root", Values = new EventValues(columns) };
                return b.Build();
            }
        }

        // The judgement worked out with the test's own layout and scheme (the truth first: it says the background).
        private static SegmentationQuality Judge(Event e)
        {
            Truth truth = Truth.Of(e, Scheme());
            return SegmentationQuality.Judge(e, Verdict.Of(e, Layout()), truth, RecoQuality.Compare(e));
        }

        [Test]
        public void TheReconstructionsNumbersAreMatchedToTheTruthsCollisionsByTheHitsInCommon()
        {
            var f = new Frame();
            int a = f.Particle(Alpha), g = f.Particle(Gamma); // the truth's collisions 1 (alpha) and 2 (gamma)
            for (int k = 0; k < 3; k++) f.SimHit(a, 10 * (k + 1));
            for (int k = 0; k < 2; k++) f.SimHit(g, 100 + 10 * k);
            // the reconstruction numbers them the other way round
            var hits = new List<int>();
            for (int k = 0; k < 3; k++) hits.Add(f.RecHit(10 * (k + 1), 2));
            for (int k = 0; k < 2; k++) hits.Add(f.RecHit(100 + 10 * k, 1));
            Event e = f.Build();

            SegmentationQuality s = Judge(e);
            Assert.IsNotNull(s);
            CollectionAssert.AreEqual(new[] { 1, 2 }, s.Slots);
            Assert.AreEqual(1, s.CollisionOfSlot(2));
            Assert.AreEqual(2, s.CollisionOfSlot(1));
            Assert.AreEqual(0, s.CollisionOfSlot(3), "a number the reconstruction does not use");
            Assert.AreEqual("alpha", s.ProcessOfSlot(2));
            Assert.AreEqual("gamma", s.ProcessOfSlot(1));
            foreach (int hit in hits) Assert.AreEqual(Segmented.Right, s.OfHit(hit), "hit " + hit);
            Assert.AreEqual((5, 0, 0, 0), (s.Right, s.Shared, s.Wrong, s.NotJudged));
        }

        [Test]
        public void EachHitIsRightSharedWrongOrNotJudged()
        {
            Func<string, bool> noise = RecoQuality.NoiseIn;
            try
            {
                RecoQuality.NoiseIn = name => name == "NoisyRec";
                var f = new Frame();
                int a = f.Particle(Alpha), g = f.Particle(Gamma), background = f.Particle(BandOne), unknown = f.Particle(GeneratorsOwn);
                for (int k = 0; k < 4; k++) f.SimHit(a, 10 * (k + 1));
                f.SimHit(g, 110);
                f.SimHit(g, 120);
                f.SimHit(a, 200);
                f.SimHit(g, 200.5);
                f.SimHit(background, 300);
                f.SimHit(background, 310);
                f.SimHit(unknown, 400);

                int right1 = f.RecHit(10, 2), right2 = f.RecHit(20, 2); // alpha's hits mostly in 2: 2 is alpha
                int rejectedWrongly = f.RecHit(30, 0);                  // a collision's hit rejected
                int elsewhere = f.RecHit(40, 1);                        // alpha's hit in gamma's number
                int right3 = f.RecHit(110, 1), right4 = f.RecHit(120, 1);
                int shared = f.RecHit(200.25, 1);                       // within reach of both collisions' hits
                int ghostRejected = f.RecHit(-500, 0);                  // nothing simulated there: rightly rejected
                int ghostKept = f.RecHit(-600, 2);                      // and wrongly kept
                int backgroundRejected = f.RecHit(300, 0), backgroundKept = f.RecHit(310, 2);
                int ofUnknown = f.RecHit(400, 1);                       // the truth does not say its collision
                int notCompared = f.RecHit(-700, 0, "CaloRec");         // its collection holds nothing to compare with
                int notSegmented = f.RecHit(20, -1);
                int noiseRejected = f.RecHit(-800, 0, "NoisyRec"), noiseKept = f.RecHit(-900, 1, "NoisyRec");
                Event e = f.Build();

                SegmentationQuality s = Judge(e);
                Assert.IsNotNull(s);
                Assert.AreEqual(2, s.CollisionOfSlot(1), "gamma: two hits in common, against alpha's one");
                Assert.AreEqual(1, s.CollisionOfSlot(2), "alpha: two hits in common");

                void Is(Segmented expected, int hit, string what) => Assert.AreEqual(expected, s.OfHit(hit), what);
                Is(Segmented.Right, right1, "in its collision's number");
                Is(Segmented.Right, right2, "in its collision's number");
                Is(Segmented.Right, right3, "in its collision's number");
                Is(Segmented.Right, right4, "in its collision's number");
                Is(Segmented.Wrong, rejectedWrongly, "a collision's hit rejected");
                Is(Segmented.Wrong, elsewhere, "in another collision's number");
                Is(Segmented.Shared, shared, "of two collisions");
                Is(Segmented.Right, ghostRejected, "nothing simulated, rejected");
                Is(Segmented.Wrong, ghostKept, "nothing simulated, put in a collision");
                Is(Segmented.Right, backgroundRejected, "background, rejected");
                Is(Segmented.Wrong, backgroundKept, "background, put in a collision");
                Is(Segmented.Unknown, ofUnknown, "its particle's collision unknown");
                Is(Segmented.Unknown, notCompared, "nothing to compare it with");
                Is(Segmented.Unknown, notSegmented, "not in the segmentation");
                Is(Segmented.Right, noiseRejected, "the detector's noise, rejected");
                Is(Segmented.Wrong, noiseKept, "the detector's noise, put in a collision");

                Assert.AreEqual((7, 1, 5, 2), (s.Right, s.Shared, s.Wrong, s.NotJudged), "a hit not in the segmentation is not counted");
                Assert.AreEqual((3, 1, 3), (s.RejectedRightly, s.RejectedWrongly, s.KeptWrongly));
                Assert.AreEqual(s.Wrong, s.Count(Segmented.Wrong));
                Assert.AreEqual(1, s.NotScored, "the hit not in the segmentation, counted apart");
                Assert.IsFalse(s.NotScoredNotJudged, "the hits are held against simulated ones: that judges the hit not scored");

                // what the comparison with the simulation found of the hits it holds: what the legend's qualities leave to it
                Assert.AreEqual((7, 1, 2, 2, 2, 1),
                    (s.Holds(Reconstructed.Good), s.Holds(Reconstructed.Ambiguous), s.Holds(Reconstructed.Wrong), s.Holds(Reconstructed.Noise), s.Holds(Reconstructed.Background), s.Holds(Reconstructed.Unknown)));
            }
            finally
            {
                RecoQuality.NoiseIn = noise;
            }
        }

        [Test]
        public void TwoNumbersOfOneCollisionLeaveTheSmallerWrong()
        {
            var f = new Frame();
            int a = f.Particle(Alpha);
            f.Particle(Gamma); // a second collision, with no hits
            var most = new List<int>();
            var fewer = new List<int>();
            for (int k = 0; k < 5; k++)
            {
                f.SimHit(a, 10 * (k + 1));
                (k < 3 ? most : fewer).Add(f.RecHit(10 * (k + 1), k < 3 ? 1 : 2));
            }
            SegmentationQuality s = Judge(f.Build());
            Assert.AreEqual(1, s.CollisionOfSlot(1));
            Assert.AreEqual(0, s.CollisionOfSlot(2), "a collision is matched to one number only");
            Assert.AreEqual(string.Empty, s.ProcessOfSlot(2));
            foreach (int hit in most) Assert.AreEqual(Segmented.Right, s.OfHit(hit));
            foreach (int hit in fewer) Assert.AreEqual(Segmented.Wrong, s.OfHit(hit), "put in a number matched to no collision of the truth");
        }

        [Test]
        public void ATieGoesToTheLowerNumberThenToTheLowerCollision()
        {
            // two numbers with as many hits of one collision: the lower number has it (the 2's hits met first)
            var f = new Frame();
            int a = f.Particle(Alpha);
            for (int k = 0; k < 4; k++) f.SimHit(a, 10 * (k + 1));
            int inTwo = f.RecHit(10, 2);
            f.RecHit(20, 2);
            int inOne = f.RecHit(30, 1);
            f.RecHit(40, 1);
            SegmentationQuality s = Judge(f.Build());
            Assert.AreEqual((1, 0), (s.CollisionOfSlot(1), s.CollisionOfSlot(2)), "two hits each: the lower number first");
            Assert.AreEqual((Segmented.Right, Segmented.Wrong), (s.OfHit(inOne), s.OfHit(inTwo)));

            // one number with as many hits of two collisions: the lower collision, the other left to the next number
            f = new Frame();
            a = f.Particle(Alpha);
            int g = f.Particle(Gamma);
            f.SimHit(g, 100);
            f.SimHit(g, 110);
            f.SimHit(a, 10);
            f.SimHit(a, 20);
            f.SimHit(g, 200);
            int gammasInOne = f.RecHit(100, 1); // gamma's hits met first
            f.RecHit(110, 1);
            int alphasInOne = f.RecHit(10, 1);
            f.RecHit(20, 1);
            int gammasInTwo = f.RecHit(200, 2);
            s = Judge(f.Build());
            Assert.AreEqual((1, 2), (s.CollisionOfSlot(1), s.CollisionOfSlot(2)), "two hits each of collisions 1 and 2 in the 1: the lower collision first");
            Assert.AreEqual((Segmented.Right, Segmented.Wrong, Segmented.Right), (s.OfHit(alphasInOne), s.OfHit(gammasInOne), s.OfHit(gammasInTwo)));
        }

        [Test]
        public void AHitOfACollisionAndTheBackgroundIsSharedAndOneOfAParticleOfNoSaidCollisionIsNotJudged()
        {
            var f = new Frame();
            int a = f.Particle(Alpha), background = f.Particle(BandOne), unknown = f.Particle(GeneratorsOwn);
            f.SimHit(a, 10);
            f.SimHit(background, 10.5);
            f.SimHit(a, 50);
            f.SimHit(unknown, 50.5);
            f.SimHit(background, 90);
            f.SimHit(unknown, 90.5);
            f.SimHit(a, 130);
            int shared = f.RecHit(10.25, 1);       // within reach of the collision's hit and the background's
            int withUnknown = f.RecHit(50.25, 1);  // of the collision's and of a particle the truth says no collision of
            int unknownAndBackground = f.RecHit(90.25, 0);
            int right = f.RecHit(130, 1);
            SegmentationQuality s = Judge(f.Build());
            Assert.AreEqual(Segmented.Shared, s.OfHit(shared), "a collision and the background: no one collision is right");
            Assert.AreEqual(Segmented.Unknown, s.OfHit(withUnknown), "that particle could be any collision's");
            Assert.AreEqual(Segmented.Unknown, s.OfHit(unknownAndBackground), "nor is it known to be of none");
            Assert.AreEqual(Segmented.Right, s.OfHit(right));
            Assert.AreEqual(1, s.CollisionOfSlot(1), "matched by the hit known to be the collision's alone");
            Assert.AreEqual((1, 1, 0, 2), (s.Right, s.Shared, s.Wrong, s.NotJudged));
        }

        [Test]
        public void WhatAHitStandsForIsTheTruthsAsItIsNowNotTheComparisonsBackground()
        {
            var f = new Frame();
            int a = f.Particle(Alpha), merged = f.Particle(BandOne);
            f.SimHit(a, 10);
            f.SimHit(merged, 50);
            f.SimHit(merged, 60);
            int right = f.RecHit(10, 1), rejected = f.RecHit(50, 0), kept = f.RecHit(60, 2);
            Event e = f.Build();
            Verdict verdict = Verdict.Of(e, Layout());

            // the comparison worked out before the truth said which particles are background (the drawing's order)
            RecoQuality early = RecoQuality.Compare(e);
            Assert.AreEqual(Reconstructed.Good, early.OfHit(rejected), "nothing is background yet");
            SegmentationQuality s = SegmentationQuality.Judge(e, verdict, Truth.Of(e, Scheme()), early);
            Assert.AreEqual((Segmented.Right, Segmented.Right, Segmented.Wrong), (s.OfHit(right), s.OfHit(rejected), s.OfHit(kept)), "background by the truth: rightly rejected, wrongly kept");
            Assert.AreEqual((1, 1), (s.RejectedRightly, s.KeptWrongly));

            // the comparison kept from a scheme that made it background, and the truth of another that makes it a collision
            RecoQuality kept2 = RecoQuality.Compare(e);
            Assert.AreEqual(Reconstructed.Background, kept2.OfHit(kept));
            var other = new GeneratorStatusCode { ClassStep = 10, SlotStep = 10000, LargestCode = 9, ClassNames = new[] { "background", "eleven" } };
            Truth now = Truth.Of(e, other);
            Assert.AreEqual(2, now.Slots[merged], "status 11 is now a collision's: the second");
            s = SegmentationQuality.Judge(e, verdict, now, kept2);
            Assert.AreEqual(2, s.CollisionOfSlot(2));
            Assert.AreEqual(Segmented.Right, s.OfHit(kept), "put in its collision's number, whatever the comparison said of background");
            Assert.AreEqual(Segmented.Wrong, s.OfHit(rejected), "a collision's hit, rejected");
            Assert.AreEqual((0, 1, 0), (s.RejectedRightly, s.RejectedWrongly, s.KeptWrongly));
        }

        [Test]
        public void ANumberOfAnySizeIsHeldWithoutATableAsLargeAsIt()
        {
            var f = new Frame();
            int a = f.Particle(Alpha);
            f.SimHit(a, 10);
            f.SimHit(a, 20);
            int largest = f.RecHit(10, 1), large = f.RecHit(20, 2);
            Event e = f.Build();
            Verdict v = Verdict.Of(e, Layout());
            // numbers no reader keeps (the verdict holds 0 to Verdict.LargestSlot), set by hand
            v.Slots[ItemKey.Of(e, ItemKind.Hit, largest)] = int.MaxValue;
            v.Slots[ItemKey.Of(e, ItemKind.Hit, large)] = 1_000_000_000;
            SegmentationQuality s = SegmentationQuality.Judge(e, v, Truth.Of(e, Scheme()), RecoQuality.Compare(e));
            CollectionAssert.AreEqual(new[] { 1_000_000_000, int.MaxValue }, s.Slots);
            Assert.AreEqual((1, 0), (s.CollisionOfSlot(1_000_000_000), s.CollisionOfSlot(int.MaxValue)), "a hit each of collision 1: the lower number first");
            Assert.AreEqual((Segmented.Right, Segmented.Wrong), (s.OfHit(large), s.OfHit(largest)));
            Assert.AreEqual(0, s.CollisionOfSlot(1), "a number it does not use");
        }

        [Test]
        public void WithoutTruthSegmentationOrSimulatedHitsThereIsNoJudgement()
        {
            var f = new Frame();
            int a = f.Particle(Alpha);
            f.SimHit(a, 10);
            f.RecHit(10, 1);
            Event e = f.Build();
            Assert.IsNotNull(Judge(e));
            RecoQuality q = RecoQuality.Compare(e);
            Assert.IsNull(SegmentationQuality.Judge(e, Verdict.Of(e, Layout()), null, q), "no truth");
            Assert.IsNull(SegmentationQuality.Judge(e, null, Truth.Of(e, Scheme()), q), "no segmentation");
            Assert.IsNull(SegmentationQuality.Judge(e, new Verdict { Class = "alpha" }, Truth.Of(e, Scheme()), q), "a class, and no segmentation");

            var said = new Frame();
            int p = said.Particle(GeneratorsOwn);
            said.SimHit(p, 10);
            said.RecHit(10, 1);
            Event silent = said.Build();
            Assert.IsNull(Truth.Of(silent, Scheme()), "statuses that say no collision and no background");
            Assert.IsNull(Judge(silent));

            var unsimulated = new Frame();
            unsimulated.Particle(Alpha);
            unsimulated.RecHit(10, 1);
            Assert.IsNull(Judge(unsimulated.Build()), "no simulated hits to hold the reconstructed against");

            // the background said, and no collision: nothing to hold the reconstruction's numbers against
            var merged = new Frame();
            int background = merged.Particle(BandOne), own = merged.Particle(GeneratorsOwn);
            merged.SimHit(background, 10);
            merged.SimHit(own, 20);
            merged.RecHit(10, 0);
            merged.RecHit(20, 1);
            Event noCollision = merged.Build();
            Truth truth = Truth.Of(noCollision, Scheme());
            Assert.IsNotNull(truth, "the background is said");
            Assert.IsFalse(truth.HasProcess);
            Assert.IsNull(Judge(noCollision), "a truth that names no collision: the hits keep their collisions' colours");
        }

        [Test]
        public void TheJudgementIsKeptForItsEventUntilWhatItIsWorkedOutFromChanges()
        {
            VerdictLayout layout = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            Func<string, bool> noise = RecoQuality.NoiseIn;
            double good = RecoQuality.GoodCm, far = RecoQuality.FarCm;
            try
            {
                var f = new Frame();
                int a = f.Particle(Alpha);
                f.SimHit(a, 10);
                f.RecHit(10, 1);
                Event e = f.Build();
                Verdict.Layout = Layout();
                Truth.Code = Scheme();
                SegmentationQuality s = SegmentationQuality.Of(e);
                Assert.IsNotNull(s);
                Assert.AreSame(s, SegmentationQuality.Of(e), "kept");

                Verdict.Layout = Layout();
                Assert.AreNotSame(s, s = SegmentationQuality.Of(e), "another layout");
                Truth.Code = Scheme();
                Assert.AreNotSame(s, s = SegmentationQuality.Of(e), "another scheme");
                RecoQuality.GoodCm = 0.5;
                Assert.AreNotSame(s, s = SegmentationQuality.Of(e), "another distance");
                RecoQuality.FarCm = 2.5;
                Assert.AreNotSame(s, s = SegmentationQuality.Of(e), "another reach");
                RecoQuality.NoiseIn = name => false;
                Assert.AreNotSame(s, s = SegmentationQuality.Of(e), "other collections of noise");
                Assert.IsNotNull(s);

                Truth.Code = null;
                Assert.IsNull(SegmentationQuality.Of(e), "no scheme: no truth");
                Truth.Code = Scheme();
                Verdict.Layout = null;
                Assert.IsNull(SegmentationQuality.Of(e), "no layout: no segmentation");
            }
            finally
            {
                Verdict.Layout = layout;
                Truth.Code = code;
                RecoQuality.NoiseIn = noise;
                RecoQuality.GoodCm = good;
                RecoQuality.FarCm = far;
            }
        }

        [Test]
        public void AReconstructedHitKeepsTheParticlesItWasMatchedTo()
        {
            var f = new Frame();
            int a = f.Particle(Alpha), g = f.Particle(Gamma);
            int simulated = f.SimHit(a, 10);
            f.SimHit(g, 10.5);
            f.SimHit(a, 50);
            f.SimHit(-1, 80); // of no particle
            int both = f.RecHit(10.25, 1), near = f.RecHit(52, 1), none = f.RecHit(-500, 0), unowned = f.RecHit(80, 1);
            Event e = f.Build();
            Truth.Of(e, Scheme());
            RecoQuality q = RecoQuality.Compare(e);
            CollectionAssert.AreEqual(new[] { Math.Min(a, g), Math.Max(a, g) }, q.ParticlesOf(both), "both within reach, each once, in order");
            Assert.AreEqual(Reconstructed.Ambiguous, q.OfHit(near));
            CollectionAssert.AreEqual(new[] { a }, q.ParticlesOf(near), "nothing within GoodCm: those within FarCm");
            CollectionAssert.IsEmpty(q.ParticlesOf(none), "nothing simulated there");
            Assert.AreEqual(Reconstructed.Good, q.OfHit(unowned));
            CollectionAssert.IsEmpty(q.ParticlesOf(unowned), "a simulated hit of no particle");
            CollectionAssert.IsEmpty(q.ParticlesOf(simulated), "a simulated hit is not matched");
            CollectionAssert.IsEmpty(q.ParticlesOf(-1));
            CollectionAssert.IsEmpty(q.ParticlesOf(e.Hits.Count));
            CollectionAssert.IsEmpty(RecoQuality.Compare(Event.Empty).ParticlesOf(0), "not compared");

            // by the file's own links, wherever the hits lie; by the detector's cell, beyond any distance
            var g2 = new Frame();
            int alpha = g2.Particle(Alpha), gamma = g2.Particle(Gamma);
            int ofAlpha = g2.SimHit(alpha, 10), ofGamma = g2.SimHit(gamma, 500);
            g2.SimHit(alpha, 900, cell: 42);
            int linked = g2.RecHit(-300, 1), inTheCell = g2.RecHit(950, 1, cell: 42);
            g2.Link(linked, ofAlpha);
            g2.Link(linked, ofGamma);
            RecoQuality q2 = RecoQuality.Compare(g2.Build());
            CollectionAssert.AreEqual(new[] { Math.Min(alpha, gamma), Math.Max(alpha, gamma) }, q2.ParticlesOf(linked), "by the links, far from the hits");
            Assert.AreEqual(Reconstructed.Ambiguous, q2.OfHit(linked));
            CollectionAssert.AreEqual(new[] { alpha }, q2.ParticlesOf(inTheCell), "by the cell, 50 cm away");
            Assert.AreEqual(Reconstructed.Good, q2.OfHit(inTheCell));
        }

        // ---- held against the true collisions the reconstruction's file gives each hit ----

        // The file's truth beside the segmentation, related to the hits (Frame's truly).
        private static VerdictLayout TruthLayout() => new VerdictLayout
        {
            SegmentationCollection = "Segmentation", SlotField = "slot", TruthCollection = "Truth", TruthSlotField = "trueSlot",
        };

        // The segmentation and the file's truth as numbers in the order of one collection's hits (Told), as an event
        // builder's files hold them.
        private static VerdictLayout NumbersLayout() => new VerdictLayout
        {
            SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = new[] { "TrackerRec" },
            TruthCollection = "Truth", TruthSlotField = "weights",
        };

        // Reconstructed hits alone (no particle, nothing simulated), with the reconstruction's collision of each and
        // the true one: -1 not scored, or nothing said.
        private static Event Told(int[] slots, int[] truths)
        {
            var b = new EventBuilder();
            for (int i = 0; i < slots.Length; i++)
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Id = i, Position = new Vec3(10 * i, 0, 0), Energy = 1e-4, Particle = -1 });
            b.Header = new EventHeader
            {
                Source = "candidates.root",
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "Segmentation", Field = "weights", Values = Array.ConvertAll(slots, s => (double)s) },
                    new ValueColumn { Collection = "Truth", Field = "weights", Values = Array.ConvertAll(truths, t => (double)t) },
                }),
            };
            return b.Build();
        }

        private static SegmentationQuality ByTruth(Event e) => SegmentationQuality.Judge(e, Verdict.Of(e, NumbersLayout()), null, null);

        [Test]
        public void TheTrueCollisionsTheFileGivesAreMatchedByTheHitsInCommonNotByTheirNumbers()
        {
            // the reconstruction's 2 is the truth's 1 (a candidate split, its truth numbered again), its 1 the truth's 2
            Event e = Told(new[] { 2, 2, 2, 2, 1, 1, 1, 0, 0, -1 }, new[] { 1, 1, 1, 0, 2, 2, 2, 0, 1, 1 });
            SegmentationQuality s = ByTruth(e);
            Assert.IsNotNull(s, "no particle, nothing simulated, no scheme: the file's truth is enough");
            Assert.IsTrue(s.FromTrueSlots);
            CollectionAssert.AreEqual(new[] { 1, 2 }, s.Slots);
            Assert.AreEqual((1, 2), (s.CollisionOfSlot(2), s.CollisionOfSlot(1)));
            Assert.AreEqual(string.Empty, s.ProcessOfSlot(2), "the file's truth gives numbers, no process");

            var expected = new[]
            {
                Segmented.Right, Segmented.Right, Segmented.Right, // in the number of its true collision
                Segmented.Wrong,                                   // of none of the event's collisions, kept in one
                Segmented.Right, Segmented.Right, Segmented.Right,
                Segmented.Right,                                   // of none, rejected
                Segmented.Wrong,                                   // a collision's, rejected
                Segmented.Unknown,                                 // not scored: not in the segmentation
            };
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], s.OfHit(i), "hit " + i);
            Assert.AreEqual((7, 0, 2, 0), (s.Right, s.Shared, s.Wrong, s.NotJudged), "a hit not scored is not counted");
            Assert.AreEqual((1, 1, 1), (s.RejectedRightly, s.RejectedWrongly, s.KeptWrongly));
        }

        [Test]
        public void ANumberIsMatchedByTheCollisionHitsItHoldsHoweverManyOfNoneItHoldsBesides()
        {
            // the event builder's slot 1 holds a collision and much of the background: the collision's hits decide
            Event e = Told(new[] { 1, 1, 1, 1, 1, 2, 3, 3, 3, 3, 4, 4, 5, 5, 1 }, new[] { 0, 0, 0, 1, 1, 1, 0, 0, 2, 2, 3, 3, 3, 3, -1 });
            SegmentationQuality s = ByTruth(e);
            Assert.AreEqual(1, s.CollisionOfSlot(1), "two hits of collision 1 among three of none: matched to collision 1");
            Assert.AreEqual(0, s.CollisionOfSlot(2), "collision 1 went to the 1, which holds more of it");
            Assert.AreEqual(2, s.CollisionOfSlot(3), "as many hits of none as of collision 2: collision 2");
            Assert.AreEqual(3, s.CollisionOfSlot(4), "as many hits of collision 3 as the 5 has: the lower number first");
            Assert.AreEqual(0, s.CollisionOfSlot(5), "a collision is matched to one number only");

            Assert.AreEqual(Segmented.Right, s.OfHit(3), "of collision 1, in the number matched to it");
            Assert.AreEqual(Segmented.Wrong, s.OfHit(0), "of none, kept");
            Assert.AreEqual(Segmented.Wrong, s.OfHit(5), "of collision 1, in a number matched to none");
            Assert.AreEqual(Segmented.Wrong, s.OfHit(6), "of none, kept");
            Assert.AreEqual(Segmented.Right, s.OfHit(8));
            Assert.AreEqual(Segmented.Wrong, s.OfHit(12), "of collision 3, in the number it was not matched to");
            Assert.AreEqual(Segmented.Unknown, s.OfHit(14), "the truth says nothing of it (-1)");
            Assert.AreEqual((6, 0, 8, 1), (s.Right, s.Shared, s.Wrong, s.NotJudged), "a hit the truth says nothing of: segmented, not judged");
            Assert.AreEqual((0, 0, 5), (s.RejectedRightly, s.RejectedWrongly, s.KeptWrongly));
        }

        [Test]
        public void TheTruthTheFileGivesComesBeforeTheParticlesWhichStayForFilesWithoutIt()
        {
            var f = new Frame();
            int a = f.Particle(Alpha), g = f.Particle(Gamma);
            f.SimHit(a, 10);
            f.SimHit(a, 20);
            f.SimHit(g, 100);
            // by the particles the first two hits are alpha's (collision 1); the file says the second is collision 2's
            int one = f.RecHit(10, 1, truly: 1), two = f.RecHit(20, 1, truly: 2), three = f.RecHit(100, 2, truly: 2);
            int unsaid = f.RecHit(-500, 0); // nothing simulated there, and the file says nothing of it
            Event e = f.Build();

            SegmentationQuality byParticles = Judge(e);
            Assert.IsFalse(byParticles.FromTrueSlots, "a layout without the file's truth: through the simulated hits");
            Assert.AreEqual((4, 0), (byParticles.Right, byParticles.Wrong));
            Assert.AreEqual("alpha", byParticles.ProcessOfSlot(1));

            SegmentationQuality byFile = SegmentationQuality.Judge(e, Verdict.Of(e, TruthLayout()), Truth.Of(e, Scheme()), RecoQuality.Compare(e));
            Assert.IsTrue(byFile.FromTrueSlots);
            Assert.AreEqual((1, 2), (byFile.CollisionOfSlot(1), byFile.CollisionOfSlot(2)), "a hit each of 1 and 2 in the 1: the lower collision first");
            Assert.AreEqual((Segmented.Right, Segmented.Wrong, Segmented.Right), (byFile.OfHit(one), byFile.OfHit(two), byFile.OfHit(three)));
            Assert.AreEqual(Segmented.Unknown, byFile.OfHit(unsaid), "rightly rejected by the particles, but the file says nothing of it");
            Assert.AreEqual((2, 1, 1), (byFile.Right, byFile.Wrong, byFile.NotJudged));
            Assert.AreEqual(string.Empty, byFile.ProcessOfSlot(1), "the statuses' processes are not the file's collisions");
        }

        [Test]
        public void WithTheTruthInTheFileTheJudgementNeedsNoSchemeNorSimulatedHits()
        {
            VerdictLayout layout = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            try
            {
                Event e = Told(new[] { 1, 1, 0 }, new[] { 1, 1, 0 });
                Verdict.Layout = NumbersLayout();
                Truth.Code = null;
                SegmentationQuality s = SegmentationQuality.Of(e);
                Assert.IsNotNull(s);
                Assert.IsTrue(s.FromTrueSlots);
                Assert.AreEqual((3, 0), (s.Right, s.Wrong));
                Assert.AreSame(s, SegmentationQuality.Of(e), "kept");

                // a truth that holds none of the hits: nothing to judge by, as without one
                Assert.IsNull(SegmentationQuality.Of(Told(new[] { 1, 1, 0 }, new[] { -1, -1, -1 })));
            }
            finally
            {
                Verdict.Layout = layout;
                Truth.Code = code;
            }
        }

        // ---- drawn ----

        // Everything the colours are decided by, as a test wants them, and all of it given back.
        private sealed class Drawn : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly bool stages = StageColours.On, judge = StageColours.JudgeSegmentation, missed = StageColours.ShowMissed;
            private readonly bool[] shown = new bool[6], shownSegmented = new bool[4];
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            private readonly Func<string, bool> noise = RecoQuality.NoiseIn;
            private readonly int picked = EventSelection.Particle;
            public readonly GameObject Host = new GameObject("RootView test segmentation") { hideFlags = HideFlags.HideAndDontSave };

            public Drawn()
            {
                for (int q = 0; q < shown.Length; q++) shown[q] = StageColours.Shows((Reconstructed)q);
                for (int j = 0; j < shownSegmented.Length; j++) shownSegmented[j] = StageColours.Shows((Segmented)j);
                StageColours.On = true;
                StageColours.JudgeSegmentation = true;
                StageColours.ShowAll();
                Verdict.Layout = Layout();
                Truth.Code = Scheme();
                RecoQuality.NoiseIn = null;
                EventSelection.Particle = -1;
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Host);
                EventSelection.Particle = picked;
                RecoQuality.NoiseIn = noise;
                Truth.Code = code;
                Verdict.Layout = layout;
                for (int q = 0; q < shown.Length; q++) StageColours.Show((Reconstructed)q, shown[q]);
                for (int j = 0; j < shownSegmented.Length; j++) StageColours.Show((Segmented)j, shownSegmented[j]);
                StageColours.ShowMissed = missed;
                StageColours.JudgeSegmentation = judge;
                StageColours.On = stages;
                session.Dispose();
            }
        }

        private static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        private static Mesh HitMesh(GameObject host)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == "Hits") return f.sharedMesh;
            Assert.Fail("no hits drawn");
            return null;
        }

        private static Color[] Colours(GameObject host)
        {
            Color[] corners = HitMesh(host).colors;
            var hits = new Color[corners.Length / 4];
            for (int i = 0; i < hits.Length; i++) hits[i] = corners[4 * i];
            return hits;
        }

        // The size of each hit's mark (its four corners carry the one).
        private static float[] Sizes(GameObject host)
        {
            var when = new List<Vector2>();
            HitMesh(host).GetUVs(1, when);
            var sizes = new float[when.Count / 4];
            for (int i = 0; i < sizes.Length; i++) sizes[i] = when[4 * i].y;
            return sizes;
        }

        // Whether a hit layer's last build could draw the segmented hits by their judgement, and did: what the legend asks
        // (HitLayer.JudgesSegmentation), of this layer alone, whatever else the scene holds.
        private static (bool Could, bool Did) Judging(HitLayer layer)
        {
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            return ((bool)typeof(HitLayer).GetField("segmentationJudgeable", hidden).GetValue(layer), (bool)typeof(HitLayer).GetField("segmentationJudged", hidden).GetValue(layer));
        }

        [Test]
        public void InThePlainLookASegmentedHitIsDrawnByWhetherItIsInTheRightCollision()
        {
            using (var drawn = new Drawn())
            {
                var layer = drawn.Host.AddComponent<HitLayer>();
                layer.AllHits = true;
                var f = new Frame();
                int a = f.Particle(Alpha), g = f.Particle(Gamma);
                for (int k = 0; k < 3; k++) f.SimHit(a, 10 * (k + 1));
                f.SimHit(g, 100);
                f.SimHit(g, 110);
                f.SimHit(a, 200);
                f.SimHit(g, 200.5);
                int right = f.RecHit(10, 2);
                f.RecHit(20, 2);
                int wrong = f.RecHit(30, 0);                // alpha's, rejected
                f.RecHit(100, 1);
                f.RecHit(110, 1);
                int shared = f.RecHit(200.25, 1);
                int ghost = f.RecHit(-500, 1);              // nothing simulated, kept
                int notSegmented = f.RecHit(-600, -1);      // wrong, and in no collision: its quality's colour
                Event e = f.Build();
                EventQueue.Push(e);
                Assert.AreEqual(e.Hits.Count, layer.Hits, "every hit drawn, in the event's order");

                Color[] hits = Colours(drawn.Host);
                Assert.That(Same(hits[right], StageColours.Good), "the right collision: " + hits[right]);
                Assert.That(Same(hits[wrong], StageColours.Wrong), "a collision's hit rejected: " + hits[wrong]);
                Assert.That(Same(hits[shared], StageColours.Ambiguous), "of two collisions: " + hits[shared]);
                Assert.That(Same(hits[ghost], StageColours.Wrong), "nothing simulated, put in a collision: " + hits[ghost]);
                Assert.That(Same(hits[notSegmented], StageColours.Wrong), "not segmented: as the stages have it");
                // green, orange and red are the judgement's: the simulated hits in the simulation's colour, not their collision's
                Assert.That(Same(hits[0], StageColours.Simulated), "a simulated hit of collision 1: " + hits[0]);
                Assert.That(Same(hits[3], StageColours.Simulated), "a simulated hit of collision 2, not in the shared hits' orange: " + hits[3]);
                Assert.IsTrue(Judging(layer).Did);

                // what was rejected, quieter and under the rest: the kept hits' green and red stay readable
                float[] sizes = Sizes(drawn.Host);
                Assert.AreEqual(layer.Size * HitLayer.NoiseSize, sizes[wrong], 1e-4f, "rejected: smaller");
                Assert.AreEqual(HitLayer.NoiseOpacity, hits[wrong].a, 1e-4f, "and fainter");
                Assert.AreEqual(layer.Size, sizes[right], 1e-4f, "kept in a collision: its full mark");
                Assert.AreEqual(layer.Size, sizes[ghost], 1e-4f);
                Assert.AreEqual(4 * wrong, HitMesh(drawn.Host).triangles[0], "the rejected hit's mark first: under the others");

                // a judgement switched off in the legend leaves its hits out; a quality, only the hits not segmented
                StageColours.Show(Segmented.Wrong, false);
                Assert.AreEqual(e.Hits.Count - 2, layer.Hits);
                StageColours.Show(Segmented.Wrong, true);
                StageColours.Show(Reconstructed.Wrong, false);
                Assert.AreEqual(e.Hits.Count - 1, layer.Hits, "the ghost in a collision is drawn by its judgement's colour");
                StageColours.Show(Reconstructed.Wrong, true);

                // the judgement off: a colour per collision, as before
                StageColours.JudgeSegmentation = false;
                Assert.AreEqual(SegmentationColouring.Collisions, StageColours.Segmentation, "the switch of old chooses the collisions' colours");
                hits = Colours(drawn.Host);
                Assert.AreEqual(HitLayer.SlotColour(2), hits[right]);
                Assert.AreEqual(HitLayer.SlotColour(0), hits[wrong], "rejected: grey");
                Assert.AreEqual(layer.Size, Sizes(drawn.Host)[wrong], 1e-4f, "its full mark");
                Assert.AreEqual(HitLayer.SlotColour(1), hits[ghost]);
                Assert.AreEqual(HitLayer.SlotColour(1), hits[0], "the simulated hits in the truth's collisions' colours again");
                Assert.AreEqual(HitLayer.SlotColour(2), hits[3]);
                Assert.AreEqual((true, false), Judging(layer), "could, and does not");
                StageColours.Show(Segmented.Wrong, false);
                Assert.AreEqual(e.Hits.Count, layer.Hits, "what is not judged is not left out by a judgement");
                StageColours.Show(Segmented.Wrong, true);
                StageColours.JudgeSegmentation = true;
                Assert.That(Same(Colours(drawn.Host)[right], StageColours.Good));

                // the outreach look draws what is chosen too, the same in both looks: the judgement, or the collisions; beside
                // the judgement, what was simulated in the look's quiet grey (its chip's, the look's colours not decoded), not in
                // its collision's colour: collision 2's orange is the shared hits' too
                TrackLayer.StyleOverride = OutreachDisplay.Style(new OutreachLook());
                ParticleStyleTable.NotifyChanged();
                hits = Colours(drawn.Host);
                Assert.That(Same(hits[right], StageColours.Good), "the right collision: " + hits[right]);
                Assert.That(Same(hits[wrong], StageColours.Wrong), "a collision's hit rejected: " + hits[wrong]);
                Color grey = StageColours.FromSRGB(StageColours.SimulatedJudged);
                Assert.That(Same(hits[0], grey), "a simulated hit of collision 1, in the outreach look: " + hits[0]);
                Assert.That(Same(hits[3], grey), "a simulated hit of collision 2, not in the shared hits' orange: " + hits[3]);
                StageColours.Segmentation = SegmentationColouring.Collisions;
                hits = Colours(drawn.Host);
                Assert.AreEqual(HitLayer.SlotColour(2), hits[right]);
                Assert.AreEqual(HitLayer.SlotColour(0), hits[wrong]);
                Assert.AreEqual(HitLayer.SlotColour(1), hits[0], "by collision, the outreach look's picture as it was: the simulated hits in the truth's collisions' colours");
                Assert.AreEqual(HitLayer.SlotColour(2), hits[3]);
                StageColours.Segmentation = SegmentationColouring.RightOrWrong;
                TrackLayer.StyleOverride = null;
                ParticleStyleTable.NotifyChanged();

                // no truth to hold the segmentation against: the collisions' colours
                Truth.Code = null;
                layer.Rebuild();
                Assert.AreEqual(HitLayer.SlotColour(2), Colours(drawn.Host)[right]);
            }
        }

        [Test]
        public void BesideTheJudgementWhatWasSimulatedIsNeverInTheOutreachLooksGreen()
        {
            using (var drawn = new Drawn())
            {
                var layer = drawn.Host.AddComponent<HitLayer>();
                layer.AllHits = true;
                var f = new Frame();
                int a = f.Particle(Alpha), g = f.Particle(Gamma);
                int[] simulated = { f.SimHit(a, 10), f.SimHit(a, 20), f.SimHit(g, 100) };
                int right = f.RecHit(10, 1);
                f.RecHit(20, 1);
                f.RecHit(100, 2);
                Event e = f.Build();
                // the outreach look as its display sets it: its style, and its one colour for every hit
                var look = new OutreachLook();
                TrackLayer.StyleOverride = OutreachDisplay.Style(look);
                HitLayer.ColourOverride = look.HitColour;
                EventQueue.Push(e);
                Assert.AreEqual(e.Hits.Count, layer.Hits);
                Assert.IsTrue(Judging(layer).Did, "the judgement drawn in the outreach look");
                Color[] hits = Colours(drawn.Host);
                Assert.That(Same(hits[right], StageColours.Good), "the right collision's green: " + hits[right]);

                // what was simulated: not the look's green (0.35, 1, 0.4), read as the right collision's (0.15, 1, 0.3), but a
                // quiet grey, so that only what is judged is green, orange or red; as solid as the look's hits
                Color grey = StageColours.FromSRGB(StageColours.SimulatedJudged);
                foreach (int i in simulated)
                {
                    Assert.IsFalse(Same(hits[i], look.HitColour), "simulated hit " + i + ", not in the look's green: " + hits[i]);
                    Assert.IsFalse(Same(hits[i], StageColours.Good), "simulated hit " + i + ", not in the judgement's: " + hits[i]);
                    Assert.That(Same(hits[i], grey), "simulated hit " + i + ", in the quiet grey: " + hits[i]);
                    Assert.AreEqual(look.HitColour.a, hits[i].a, 1e-4f, "simulated hit " + i + ", as solid as the look's hits");
                    Assert.AreEqual(layer.Size, Sizes(drawn.Host)[i], 1e-4f, "simulated hit " + i + ", its full mark");
                }

                // the judgement not drawn, the look's picture as it was: what was simulated in its collision's colour
                StageColours.Segmentation = SegmentationColouring.Collisions;
                hits = Colours(drawn.Host);
                Assert.AreEqual((true, false), Judging(layer));
                Assert.AreEqual(HitLayer.SlotColour(1), hits[simulated[0]]);
                Assert.AreEqual(HitLayer.SlotColour(2), hits[simulated[2]]);
                StageColours.Segmentation = SegmentationColouring.RightOrWrong;
            }
        }

        [Test]
        public void InThePlainLookTheTruthTheFileGivesJudgesHitsWithNothingSimulated()
        {
            using (var drawn = new Drawn())
            {
                var layer = drawn.Host.AddComponent<HitLayer>();
                layer.AllHits = true;
                // the reconstruction's 2 is the truth's 1, its 1 the truth's 2; the third hit is of no collision; the last not scored
                Event e = Told(new[] { 2, 2, 2, 1, -1 }, new[] { 1, 1, 0, 2, 1 });
                Verdict.Layout = null;
                EventQueue.Push(e);
                Assert.AreEqual(e.Hits.Count, layer.Hits);
                Color notScored = Colours(drawn.Host)[4];
                Assert.That(Same(notScored, StageColours.Good), "nothing to hold it against: the reconstruction's plain colour");

                Verdict.Layout = NumbersLayout();
                layer.Rebuild();
                Color[] hits = Colours(drawn.Host);
                Assert.That(Same(hits[0], StageColours.Good), "in the number of its true collision: " + hits[0]);
                Assert.That(Same(hits[3], StageColours.Good), "the same, numbered the other way: " + hits[3]);
                Assert.That(Same(hits[2], StageColours.Wrong), "of no collision of the event, kept in one: " + hits[2]);
                Assert.That(Same(hits[4], StageColours.NotJudged), "not scored, and nothing simulated to judge it: not judged, not the right collision's green: " + hits[4]);
                Assert.AreEqual(layer.Size * HitLayer.NoiseSize, Sizes(drawn.Host)[4], 1e-4f, "not scored: quiet, as what was rejected, out of the way of what was kept");
                StageColours.Show(Segmented.Unknown, false);
                Assert.AreEqual(e.Hits.Count - 1, layer.Hits, "switched with the hits whose collision is not judged");
                StageColours.Show(Segmented.Unknown, true);

                // by collision: the reconstruction's colours, and still nothing for the hit not scored (not the rejected grey)
                StageColours.JudgeSegmentation = false;
                hits = Colours(drawn.Host);
                Assert.AreEqual(HitLayer.SlotColour(2), hits[0]);
                Assert.AreEqual(notScored, hits[4]);
            }
        }

        // The numbers in the order of the hits of two collections, as an event builder's files give them.
        private static VerdictLayout BuilderLayout() => new VerdictLayout
        {
            SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = new[] { "InnerRec", "OuterRec" },
            TruthCollection = "Truth", TruthSlotField = "weights",
        };

        // An event as an event builder's files hold one: the particles with their statuses (two collisions and the
        // background; the first linked to the track), reconstructed hits and a track, nothing simulated. The segmentation
        // and the file's truth as numbers, in the order of the inner hits (not scored, -1) and the outer ones: the
        // reconstruction's 2 is the truth's 1 and its 1 the truth's 2; then a hit of no collision rejected, and one of collision 1.
        private static Event Built()
        {
            var b = new EventBuilder();
            var keys = new List<ItemKey>();
            var statuses = new List<double>();
            foreach (int status in new[] { Alpha, Gamma, BandOne })
            {
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = keys.Count, Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", keys.Count));
                statuses.Add(status);
            }
            for (int id = 0; id < 2; id++)
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "InnerRec", Id = id, Position = new Vec3(5, 5 * id, 0), Energy = 1e-4, Particle = -1 });
            for (int id = 0; id < 5; id++)
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "OuterRec", Id = id, Position = new Vec3(50 + 10 * id, 0, 0), Energy = 1e-3, Particle = -1 });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", QOverP = 1, FirstPoint = -1 });
            for (int k = 0; k < 2; k++)
                b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Tracks", Position = new Vec3(40 * k, 0, 0), Time = k, PathLength = 40 * k, Owner = new ItemRef(ItemKind.Track, 0) });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, 0), To = new ItemRef(ItemKind.Particle, 0), Weight = 1 });
            b.Header = new EventHeader
            {
                Source = "candidates.root",
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() },
                    new ValueColumn { Collection = "Segmentation", Field = "weights", Values = new double[] { -1, -1, 2, 2, 1, 0, 0 } },
                    new ValueColumn { Collection = "Truth", Field = "weights", Values = new double[] { 0, 0, 1, 1, 2, 0, 1 } },
                }),
            };
            return b.Build();
        }

        [Test]
        public void AnEventBuildersFileWithNothingSimulatedIsJudgedByItsOwnTruth()
        {
            using (var drawn = new Drawn())
            {
                var layer = drawn.Host.AddComponent<HitLayer>();
                layer.AllHits = true;
                Verdict.Layout = BuilderLayout();
                Event e = Built();
                RecoQuality q = RecoQuality.Of(e);
                Assert.AreEqual((true, false), (q.Compared, q.HitsCompared), "its track held against its particles, its hits against nothing simulated");
                Assert.AreEqual(2, Truth.Of(e).Processes.Count, "the statuses name two collisions");

                SegmentationQuality s = SegmentationQuality.Of(e);
                Assert.IsNotNull(s);
                Assert.IsTrue(s.FromTrueSlots);
                Assert.AreEqual((2, 1), (s.CollisionOfSlot(1), s.CollisionOfSlot(2)));
                Assert.AreEqual((4, 0, 1, 0), (s.Right, s.Shared, s.Wrong, s.NotJudged));
                Assert.AreEqual((1, 1, 0), (s.RejectedRightly, s.RejectedWrongly, s.KeptWrongly));
                Assert.AreEqual((2, true), (s.NotScored, s.NotScoredNotJudged), "the inner hits, not scored: nothing else judges them");
                Assert.AreEqual(0, s.Holds(Reconstructed.Unknown), "the hits are held against nothing simulated: the qualities count none of them");
                Assert.AreEqual(string.Empty, s.ProcessOfSlot(1), "the statuses' processes are not the file's collisions");

                // the legend's mapping: the reconstruction's numbers, the file's truth's, and no process
                MethodInfo slotsFound = typeof(EventsWindow).GetMethod("SlotsFound", BindingFlags.NonPublic | BindingFlags.Static);
                Assert.AreEqual("\n\nThe reconstruction's collisions, matched by the most hits in common to the true ones its file gives: its 1 is the truth's 2; its 2 is the truth's 1.",
                    slotsFound.Invoke(null, new object[] { s }));

                EventQueue.Push(e);
                Assert.AreEqual(e.Hits.Count, layer.Hits);
                Assert.AreEqual((true, true), Judging(layer));
                Assert.IsTrue(HitLayer.JudgesSegmentation(e));
                Color[] hits = Colours(drawn.Host);
                float[] sizes = Sizes(drawn.Host);
                for (int i = 0; i < 2; i++)
                {
                    Assert.That(Same(hits[i], StageColours.NotJudged), "inner hit " + i + ", not scored: not judged, not the right collision's green: " + hits[i]);
                    Assert.AreEqual(layer.Size * HitLayer.NoiseSize, sizes[i], 1e-4f, "not scored: smaller, under what was kept (529 of 931 on a frame crowded the judged ones)");
                }
                for (int i = 2; i < 5; i++)
                {
                    Assert.That(Same(hits[i], StageColours.Good), "outer hit " + (i - 2) + ", in its true collision's number: " + hits[i]);
                    Assert.AreEqual(layer.Size, sizes[i], 1e-4f);
                }
                Assert.That(Same(hits[5], StageColours.Faint) && hits[5].a <= StageColours.FaintOpacity + 1e-4f, "of no collision, rightly rejected: noise, faint grey, never a collision's colour: " + hits[5]);
                Assert.That(Same(hits[6], StageColours.Wrong), "collision 1's, rejected: " + hits[6]);
                Assert.AreEqual(layer.Size * HitLayer.NoiseSize, sizes[5], 1e-4f, "what was rejected, smaller");
                Assert.AreEqual(layer.Size * HitLayer.NoiseSize, sizes[6], 1e-4f);

                // each colour a switch of its hits; while the hits are drawn so, a colour left out is something left out
                StageColours.Show(Segmented.Unknown, false);
                Assert.AreEqual(e.Hits.Count - 2, layer.Hits, "the hits not scored go with those whose collision is not judged");
                Assert.IsTrue(StageColours.AnyHidden);
                StageColours.JudgeSegmentation = false;
                Assert.AreEqual(e.Hits.Count, layer.Hits, "by collision: no judgement's colour leaves anything out");
                Assert.IsFalse(StageColours.AnyHidden, "nor says anything is left out");
                Assert.AreEqual((true, false), Judging(layer));
                Assert.IsFalse(HitLayer.JudgesSegmentation(e), "the legend: no judgement's colours");
                Assert.IsTrue(HitLayer.JudgesSegmentation(e, orCould: true), "the legend: the switch back to them");
                StageColours.JudgeSegmentation = true;
                StageColours.Show(Segmented.Unknown, true);

                // the hits coloured by their collection: theirs, and nothing for the legend to judge them by
                layer.ColourBy = HitColour.Collection;
                Assert.AreEqual(HitLayer.CollectionColour(e.Hits.Collection[2], e.Collections.Count), Colours(drawn.Host)[2]);
                Assert.AreEqual((false, false), Judging(layer));
                layer.ColourBy = HitColour.Particle;
                Assert.AreEqual((true, true), Judging(layer));
            }
        }
    }
}
