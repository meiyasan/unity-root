using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The collisions of a time frame and the one chosen among them. A frame of three collisions: the first with no hit
    /// of the candidate's, the two others put by the reconstruction in its collisions 1 and 2 (which the truth numbers
    /// the other way round). Its impact is the start of the collision the reconstruction put the most hits in, not the
    /// first there is; a collision is a group by what belongs to it (its hits, the particles of the true collision matched
    /// to it in space and time, what they made); one chosen leaves the others out and holds the clock to its own window,
    /// narrowed about its time on demand; all of them are the frame whole; and each event starts with all of them. A frame
    /// whose file says nothing of its collisions is as before.
    /// </summary>
    public sealed class CollisionChoiceTests
    {
        private static GeneratorStatusCode Scheme() => new GeneratorStatusCode
        {
            ClassStep = 1000, FirstClassAt = 10000, BandStep = 1000, SlotStep = 1000000,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "noise", "beam gas" },
        };

        private static VerdictLayout Layout() => new VerdictLayout
        {
            SegmentationCollection = "Segmentation", SlotField = "slot", TruthCollection = "Truth", TruthSlotField = "slot",
        };

        private const double Early = 1000, Alpha = 1030, Beta = 1045; // when the three collisions happen, ns
        private static readonly Vec3 EarlyAt = new Vec3(0, 0, 9), AlphaAt = new Vec3(0, 0, -2), BetaAt = new Vec3(0, 0, 4);

        // A frame as the reader gives it, with the generator statuses (every status but 1 the generator's history):
        //   particles 0-1: beta's final state (the truth's collision 1: the first class its particles name)
        //   particles 2-3: alpha's (the truth's 2), 15 ns before
        //   particle 4: gamma's (the truth's 3), 30 ns before alpha: no hit of the candidate follows it
        //   particle 5: a beam-gas photon (background)
        //   particles 6-7: what Geant4 made of particles 2 and 0
        //   paths: particle 2 along x, particle 0 along y
        //   hits: alpha's put in the reconstruction's collision 1 (one of them in 2), beta's in 2, one rejected, one not
        //   scored, a simulated hit of particle 6, and two more of alpha's (the reconstruction's collision 1 the busiest)
        // segmented: without the reconstruction's segmentation and truth (the simulated hit kept)
        // moreOfBeta: so many more of beta's hits, put in 2, after the others
        private static Event Frame(bool segmented = true, int moreOfBeta = 0)
        {
            var b = new EventBuilder();
            var particleKeys = new List<ItemKey>();
            var statuses = new List<double>();
            void Generated(int status, Vec3 vertex, Vec3 momentum, double time, int parent = -1)
            {
                int id = statuses.Count;
                b.Add(new Particle
                {
                    Stage = status != 0 ? Stage.Generator : Stage.Simulation, Collection = "MCParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957,
                    Status = status == 1 ? ParticleStatus.Primary : status != 0 ? ParticleStatus.Intermediate : ParticleStatus.Secondary,
                    Vertex = vertex, Momentum = momentum, Time = time, HasEndpoint = true, Endpoint = vertex + momentum * (40 / momentum.Magnitude), Parent = parent,
                });
                particleKeys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                statuses.Add(status);
            }
            Generated(11001, BetaAt, new Vec3(0, 1, 0), Beta);
            Generated(11001, BetaAt, new Vec3(0, -1, 0.2), Beta);
            Generated(10001, AlphaAt, new Vec3(1, 0, 0), Alpha);
            Generated(10001, AlphaAt, new Vec3(0, 0.3, 1), Alpha);
            Generated(12001, EarlyAt, new Vec3(-1, 0, 0), Early);
            Generated(2001, new Vec3(0, 5, -300), new Vec3(0, 0, 1), 1020);
            Generated(0, new Vec3(40, 0, -2), new Vec3(0.1, 0.1, 0), Alpha + 2, parent: 2);
            Generated(0, new Vec3(0, 40, 4), new Vec3(0.1, 0, 0.1), Beta + 2, parent: 0);

            for (int k = 1; k <= 7; k++)
            {
                b.Add(new TrackPoint { Stage = Stage.Generator, Collection = "MCParticles", Id = k, Position = new Vec3(5 * k, 0, -2), Time = Alpha + 0.2 * k, PathLength = 5 * k, Owner = new ItemRef(ItemKind.Particle, 2) });
                b.Add(new TrackPoint { Stage = Stage.Generator, Collection = "MCParticles", Id = 10 + k, Position = new Vec3(0, 5 * k, 4), Time = Beta + 0.2 * k, PathLength = 5 * k, Owner = new ItemRef(ItemKind.Particle, 0) });
            }

            var hitKeys = new List<ItemKey>();
            var slots = new List<double>();
            var truths = new List<double>();
            var ids = new Dictionary<string, int>();
            void AddHit(string collection, Vec3 at, double time, int slot = -1, int truth = -1, Stage stage = Stage.Reconstruction, int particle = -1)
            {
                ids.TryGetValue(collection, out int id);
                ids[collection] = id + 1;
                b.Add(new Hit { Stage = stage, Collection = collection, Id = id, Position = at, Energy = 0.01, Time = time, Particle = particle });
                if (slot < 0) return; // not scored
                hitKeys.Add(new ItemKey(ItemKind.Hit, collection, id));
                slots.Add(slot);
                truths.Add(truth);
            }
            AddHit("Tracker", new Vec3(10, 0, -2), 1031.0, 1, 1); // hit 0
            AddHit("Tracker", new Vec3(20, 0, -2), 1031.5, 1, 1); // 1
            AddHit("Tracker", new Vec3(30, 0, -2), 1032.0, 1, 1); // 2
            AddHit("Tracker", new Vec3(25, 0, -2), 1032.0, 2, 1); // 3: alpha's, put in 2
            AddHit("Tracker", new Vec3(0, 10, 4), 1046.0, 2, 2); // 4
            AddHit("Tracker", new Vec3(0, 20, 4), 1046.5, 2, 2); // 5
            AddHit("Tracker", new Vec3(0, 30, 4), 1047.0, 2, 2); // 6
            AddHit("Tracker", new Vec3(50, 50, 50), 1040.0, 0, 0); // 7: rejected
            AddHit("SiHits", new Vec3(5, 5, 0), 1044.0); // 8: not scored
            AddHit("SimHits", new Vec3(40, 0, -2), 1033.0, stage: Stage.Simulation, particle: 6); // 9: what particle 6 left
            AddHit("Tracker", new Vec3(15, 0, -2), 1031.2, 1, 1); // 10
            AddHit("Tracker", new Vec3(35, 0, -2), 1031.8, 1, 1); // 11
            for (int k = 0; k < moreOfBeta; k++) AddHit("Tracker", new Vec3(0, 32 + k, 4), 1047.2, 2, 2);

            var columns = new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = particleKeys.ToArray() } };
            if (segmented)
            {
                columns.Add(new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() });
                columns.Add(new ValueColumn { Collection = "Truth", Field = "slot", Values = truths.ToArray(), Of = hitKeys.ToArray() });
            }
            b.Header = new EventHeader { Source = "frames.root", Entry = 7, Values = new EventValues(columns) };
            return b.Build();
        }

        // The scene's layout and scheme set for a test (the collisions are worked out with them), and given back after.
        private sealed class Scene : IDisposable
        {
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            public readonly GeneratorStatusCode Code = Scheme();

            public Scene(bool withLayout = true)
            {
                Verdict.Layout = withLayout ? Layout() : null;
                Truth.Code = Code;
            }

            public Event Decoded(Event e)
            {
                Assert.That(Truth.Of(e), Is.Not.Null);
                return e;
            }

            public void Dispose()
            {
                Verdict.Layout = layout;
                Truth.Code = code;
            }
        }

        // ---- the impact: the candidate's collision ----

        [Test]
        public void TheImpactIsTheStartOfTheCollisionTheReconstructionPutTheMostHitsInNotTheFirstThereIs()
        {
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame());
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Starts.Count, Is.EqualTo(3), "three own collisions, more than 5 ns apart");
                Assert.That(f.Starts[0].CollisionHits, Is.EqualTo(0), "no hit of the collisions follows gamma");
                Assert.That(f.Starts[1].CollisionHits, Is.EqualTo(9), "all nine follow alpha, from 5 ns before it to 25 ns after");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(Alpha).Within(1e-9), "alpha's: matched to the reconstruction's collision 1, which holds 5 of its hits to 2's 4");
                Assert.That(f.ImpactStart, Is.EqualTo(1));
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex), Is.True);
                Assert.That(vertex, Is.EqualTo(AlphaAt), "the vertex is the impact's own primary's");
                Assert.That(InteractionPoint.Collision(e).Particles.Count, Is.EqualTo(2), "what Fire sends to Geant4: alpha's final state");
            }
            using (var scene = new Scene(withLayout: false))
            {
                Event e = scene.Decoded(Frame());
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(Early).Within(1e-9), "nothing says which hits are the collisions': the first, as before");
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex), Is.True);
                Assert.That(vertex, Is.EqualTo(EarlyAt));
            }
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame(moreOfBeta: 3));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Starts[1].CollisionHits, Is.GreaterThanOrEqualTo(FrameCollisions.LeastHits), "alpha's start is still followed by hits enough");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(Beta).Within(1e-9), "beta's: the reconstruction put the most hits (7) in the collision matched to it, though alpha's start comes first");
                Assert.That(f.ImpactStart, Is.EqualTo(2));
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex), Is.True);
                Assert.That(vertex, Is.EqualTo(BetaAt));
            }
        }

        [Test]
        public void WithoutACollisionMatchedAStartAFewStrayHitsFollowIsNotTheImpact()
        {
            // two own collisions 30 ns apart; the reconstruction's hits lie on no path and name no particle, so neither of its
            // collisions is matched to a true one: the impact is the first start enough hits follow — 3 follow the first, 40 the
            // second, and 3 is less than a tenth of 40
            var b = new EventBuilder();
            var keys = new List<ItemKey>();
            var statuses = new List<double>();
            void Primary(int status, Vec3 at, double time)
            {
                int id = statuses.Count;
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Intermediate, Vertex = at, Momentum = new Vec3(0, 0, 1), Time = time, Parent = -1 });
                keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                statuses.Add(status);
            }
            Primary(10001, AlphaAt, 1000);
            Primary(11001, BetaAt, 1030);
            Primary(2001, new Vec3(0, 5, -300), 990); // beam gas: background merged in, so the generator's final state is the frame's own
            var hitKeys = new List<ItemKey>();
            var slots = new List<double>();
            for (int i = 0; i < 43; i++)
            {
                bool early = i < 3;
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Tracker", Id = i, Position = new Vec3(500, 500, 500 + i), Energy = 0.01, Time = early ? 1001 : 1031, Particle = -1 });
                hitKeys.Add(new ItemKey(ItemKind.Hit, "Tracker", i));
                slots.Add(early ? 1 : 2);
            }
            b.Header = new EventHeader
            {
                Source = "stray.root", Entry = 1,
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() },
                    new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() },
                }),
            };
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(b.Build());
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Collisions.Count, Is.EqualTo(2));
                Assert.That(f.Collisions[0].TrueCollision + f.Collisions[1].TrueCollision, Is.EqualTo(0), "matched to none");
                Assert.That((f.Starts[0].CollisionHits, f.Starts[1].CollisionHits), Is.EqualTo((3, 40)));
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(1030).Within(1e-9), "the second: 3 hits are fewer than a tenth of the busiest start's");
            }
        }

        [Test]
        public void TheReconstructionHoldsNoVertexOfItsOwnAtTheImpact()
        {
            // a generator primary and a reconstructed particle placed at the same time: the vertex is the generator's,
            // whichever comes first in the event
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Reconstruction, Collection = "Reco", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Vertex = new Vec3(0, 0, 50), Time = 3, Parent = -1 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = "Gen", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Vertex = new Vec3(0, 0, 1), Time = 3, Parent = -1 });
            Assert.That(InteractionPoint.TryFind(b.Build(), out Vec3 vertex), Is.True);
            Assert.That(vertex, Is.EqualTo(new Vec3(0, 0, 1)));
        }

        // ---- the collisions: groups by what belongs to them ----

        [Test]
        public void ACollisionIsItsHitsAndTheParticlesOfTheTrueCollisionMatchedToIt()
        {
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame());
                IReadOnlyList<FrameCollisions.Collision> all = FrameCollisions.Of(e).Collisions;
                Assert.That(all.Count, Is.EqualTo(2), "the reconstruction's two: gamma, with no hit of the candidate, is none of them");
                FrameCollisions.Collision one = all[0], two = all[1];
                Assert.That((one.Number, one.OfSegmentation, two.Number), Is.EqualTo((1, true, 2)));
                Assert.That((one.TrueCollision, one.Process), Is.EqualTo((2, "alpha")), "matched by where its hits lie: on alpha's paths, which the truth numbers second");
                Assert.That((two.TrueCollision, two.Process), Is.EqualTo((1, "beta")));
                Assert.That((one.Time, one.HasVertex, one.Vertex), Is.EqualTo((Alpha, true, AlphaAt)), "its own primaries' time and vertex");
                Assert.That((two.Time, two.Vertex), Is.EqualTo((Beta, BetaAt)));
                Assert.That(one.Hits, Is.EqualTo(6), "its five hits and what particle 6 left");
                Assert.That(two.Hits, Is.EqualTo(4), "its three and the one of alpha's the reconstruction put in it");

                FrameCollisions f = FrameCollisions.Of(e);
                int[] hits = new int[e.Hits.Count];
                for (int i = 0; i < hits.Length; i++) hits[i] = f.CollisionOf(ItemKind.Hit, i);
                Assert.That(hits, Is.EqualTo(new[] { 1, 1, 1, 2, 2, 2, 2, 0, 0, 1, 1, 1 }), "rejected and not scored: of none");
                int[] particles = new int[e.Particles.Count];
                for (int i = 0; i < particles.Length; i++) particles[i] = f.CollisionOf(ItemKind.Particle, i);
                Assert.That(particles, Is.EqualTo(new[] { 2, 2, 1, 1, -1, 0, 1, 2 }), "gamma's a collision not among them, the background none's, what Geant4 made its parent's");

                // its window: from its first hit to its last, or as long as its particles fly out — but from no earlier than
                // 5 ns before its time: the hit of alpha's put in it (1032 ns) cannot be beta's; narrowed about its time
                Assert.That((two.First, two.Last), Is.EqualTo((Beta - FrameCollisions.HitsBeforeNs, Beta + FrameCollisions.FlightNs)));
                Assert.That(two.Window(0), Is.EqualTo((Beta - FrameCollisions.HitsBeforeNs, Beta + FrameCollisions.FlightNs)));
                Assert.That(two.Window(2), Is.EqualTo((Beta - 2, Beta + 2)));
                Assert.That(two.Window(1000), Is.EqualTo(two.Window(0)), "as far as the group reaches: the group whole");
                Assert.That(one.Window(0).From, Is.EqualTo(Alpha), "no hit before its time: from its time");
            }
        }

        [Test]
        public void AHitIsMatchedToThePathThatPassesItsPlaceAtItsTime()
        {
            // two collisions 40 ns apart whose particles fly along the same line down the beam (as into a far-forward detector),
            // alpha's half a centimetre from the reconstruction's hits, beta's a centimetre and a half: the hits, made as beta's
            // particle passed, are beta's, though alpha's path lies nearer
            var b = new EventBuilder();
            var keys = new List<ItemKey>();
            var statuses = new List<double>();
            void Primary(int status, Vec3 at, double time)
            {
                int id = statuses.Count;
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = id, Pdg = 2112, Charge = 0, Mass = 0.9396, Status = ParticleStatus.Intermediate, Vertex = at, Momentum = new Vec3(0, 0, 100), Time = time, Parent = -1 });
                keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                statuses.Add(status);
            }
            Primary(10001, AlphaAt, 1000);
            Primary(11001, BetaAt, 1040);
            Primary(2001, new Vec3(0, 5, -300), 990); // beam gas: background merged in, so the generator's final state is the frame's own
            var hitKeys = new List<ItemKey>();
            var slots = new List<double>();
            for (int k = 0; k < 10; k++)
            {
                double z = 1000 + 10 * k, flown = z / 30; // at the speed of light, 30 cm/ns
                b.Add(new TrackPoint { Stage = Stage.Generator, Collection = "MCParticles", Id = k, Position = new Vec3(0, 0, z), Time = 1000 + flown, PathLength = z, Owner = new ItemRef(ItemKind.Particle, 0) });
                b.Add(new TrackPoint { Stage = Stage.Generator, Collection = "MCParticles", Id = 100 + k, Position = new Vec3(2, 0, z), Time = 1040 + flown, PathLength = z, Owner = new ItemRef(ItemKind.Particle, 1) });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "FarHits", Id = k, Position = new Vec3(0.5, 0, z), Energy = 0.01, Time = 1040.5 + flown, Particle = -1 });
                hitKeys.Add(new ItemKey(ItemKind.Hit, "FarHits", k));
                slots.Add(1);
            }
            b.Header = new EventHeader
            {
                Source = "forward.root", Entry = 2,
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() },
                    new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() },
                }),
            };
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(b.Build());
                IReadOnlyList<FrameCollisions.Collision> all = FrameCollisions.Of(e).Collisions;
                Assert.That(all.Count, Is.EqualTo(1));
                Assert.That((all[0].TrueCollision, all[0].Process, all[0].Time), Is.EqualTo((2, "beta", 1040.0)), "beta's: its path passed there when the hits were made");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(1040).Within(1e-9), "the impact at beta's start too");
                Assert.That(new EventFilter { TimeWindow = true }.IsWholeFrame(e), Is.False, "one collision: the time window is the switch's");
            }
        }

        [Test]
        public void WithoutASegmentationTheCollisionsAreTheTruths()
        {
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame(segmented: false));
                FrameCollisions f = FrameCollisions.Of(e);
                IReadOnlyList<FrameCollisions.Collision> all = f.Collisions;
                Assert.That(all.Count, Is.EqualTo(3));
                Assert.That(new[] { all[0].Process, all[1].Process, all[2].Process }, Is.EqualTo(new[] { "beta", "alpha", "gamma" }));
                Assert.That(all[2].Time, Is.EqualTo(Early), "gamma, with no hit, at its primaries' time");
                Assert.That(f.CollisionOf(ItemKind.Hit, 9), Is.EqualTo(2), "a simulated hit: its particle's collision");
                Assert.That(f.CollisionOf(ItemKind.Hit, 0), Is.EqualTo(0), "a reconstructed hit that names no particle: none that can be said");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(Early).Within(1e-9), "nothing says which hits are the collisions': the first collision");
            }
        }

        [Test]
        public void AnEventWhoseFileSaysNothingOfItsCollisionsIsAsBefore()
        {
            // a simulation of one's own: its primaries at 0, hits about them, no statuses, no segmentation
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "Gen", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Vertex = new Vec3(0, 0, 3), Time = 0, Parent = -1 });
            b.Add(new Particle { Stage = Stage.Simulation, Collection = "Sim", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Vertex = new Vec3(0, 0, 3), Time = 0, Parent = -1 });
            for (int i = 0; i < 10; i++) b.Add(new Hit { Stage = Stage.Simulation, Collection = "A", Id = i, Energy = 1, Time = 1 + i, Particle = 1 });
            Event e = b.Build();
            using (new Scene())
            {
                Assert.That(FrameCollisions.Of(e).Collisions.Count, Is.EqualTo(0));
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(0));
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex) && vertex.Equals(new Vec3(0, 0, 3)), Is.True);
                var filter = new EventFilter();
                filter.ChooseCollision(e, 1);
                Assert.That(filter.CollisionOf(e), Is.EqualTo(0), "no collision to choose");
                Assert.That(filter.HasWindow(e), Is.False);
                Assert.That(filter.IsOpen, Is.True);
            }
        }

        // ---- a collision chosen ----

        [Test]
        public void ACollisionChosenLeavesTheOthersOutAndHoldsTheClockToItsWindow()
        {
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame());
                var filter = new EventFilter();
                Assert.That(filter.HasWindow(e), Is.False, "All: the whole frame");
                filter.ChooseCollision(e, 2);
                Assert.That(filter.CollisionOf(e), Is.EqualTo(2));
                Assert.That(filter.ChosenCollision(e).Process, Is.EqualTo("beta"));
                Assert.That(filter.IsOpen, Is.False);
                Assert.That(filter.HasWindow(e), Is.True, "a window of its own, the time window switched off");
                Assert.That(filter.TimeCentreFor(e), Is.EqualTo(Beta));

                var shown = new List<int>();
                for (int i = 0; i < e.Hits.Count; i++)
                    if (filter.PassesHit(e, i)) shown.Add(i);
                Assert.That(shown, Is.EqualTo(new[] { 4, 5, 6, 7, 8 }), "its hits, and what is of no collision within its window (alpha's hit put in it, 13 ns before it, is before its window)");
                shown.Clear();
                for (int i = 0; i < e.Particles.Count; i++)
                    if (filter.PassesParticle(e, i)) shown.Add(i);
                Assert.That(shown, Is.EqualTo(new[] { 0, 1, 7 }), "its particles and what Geant4 made of them; the background's photon is before its window");

                filter.HoldClockOf(e);
                Assert.That(e.TimeMin, Is.EqualTo(Beta - FrameCollisions.HitsBeforeNs).Within(1e-9), "the clock from 5 ns before the collision's time (its first hit is earlier)");
                Assert.That(e.TimeMax, Is.LessThanOrEqualTo(Beta + FrameCollisions.FlightNs));
                Assert.That(e.TimeMax, Is.GreaterThanOrEqualTo(1047.0), "to its last");

                // a part of it about its time
                filter.CollisionHalfWidth = 2;
                Assert.That(filter.WindowFor(e), Is.EqualTo((Beta - 2, Beta + 2)));
                Assert.That(filter.PassesHit(e, 4), Is.True);
                Assert.That(filter.PassesHit(e, 7), Is.False, "the rejected hit, 5 ns before it");
                filter.HoldClockOf(e);
                Assert.That((e.TimeMin, e.TimeMax), Is.EqualTo((Beta - 2, Beta + 2)));

                // the other collision
                filter.CollisionHalfWidth = 0;
                filter.ChooseCollision(e, 1);
                Assert.That(filter.PassesHit(e, 0), Is.True);
                Assert.That(filter.PassesHit(e, 9), Is.True, "what its particle left");
                Assert.That(filter.PassesHit(e, 4), Is.False);
                Assert.That(filter.PassesParticle(e, 4), Is.False, "gamma's, a collision not among the reconstruction's, is another's");

                // all of them again
                filter.ChooseCollision(e, 0);
                Assert.That(filter.HasWindow(e), Is.False);
                Assert.That(filter.PassesHit(e, 4), Is.True);
                filter.HoldClockOf(e);
                Assert.That(e.TimeMin, Is.EqualTo(e.TimeFirst), "the clock over the whole frame");
            }
        }

        [Test]
        public void AllOfAFramesCollisionsIsTheFrameWholeWhateverTheTimeWindowSays()
        {
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame());
                var filter = new EventFilter { TimeWindow = true, TimeAtImpact = true, TimeHalfWidth = 2 };
                Assert.That(filter.IsWholeFrame(e), Is.True, "two collisions of the reconstruction to choose among");
                Assert.That(filter.HasWindow(e), Is.False, "All: no time window, though the switch is on");
                Assert.That(filter.PassesHit(e, 4), Is.True, "beta's hit, 15 ns after the impact, well out of ±2 ns");
                filter.HoldClockOf(e);
                Assert.That(e.TimeMin, Is.EqualTo(e.TimeFirst), "the clock free, over the whole frame");

                filter.ChooseCollision(e, 1);
                Assert.That(filter.HasWindow(e), Is.True, "a collision chosen: its own window");
                filter.ChooseCollision(e, 0);

                // a file that does not separate the collisions: its truth's are there to choose among, the switch holds
                Event plain = scene.Decoded(Frame(segmented: false));
                Assert.That(FrameCollisions.Of(plain).Collisions.Count, Is.EqualTo(3));
                Assert.That(filter.IsWholeFrame(plain), Is.False);
                Assert.That(filter.HasWindow(plain), Is.True, "the time window, as the switch says");
                Assert.That(filter.PassesHit(plain, 9), Is.False, "33 ns after the impact (gamma's, the first): out of ±2 ns");
                filter.TimeWindow = false;
                Assert.That(filter.HasWindow(plain), Is.False);
            }
        }

        [Test]
        public void ACollisionIsChosenForOneEventAlone()
        {
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame()), other = scene.Decoded(Frame());
                var filter = new EventFilter();
                filter.ChooseCollision(e, 2);
                Assert.That(filter.CollisionOf(other), Is.EqualTo(0), "another event has all its collisions");
                Assert.That(filter.HasWindow(other), Is.False);
                filter.KeepCollisionOnlyFor(e);
                Assert.That(filter.CollisionOf(e), Is.EqualTo(2), "kept while its event is shown");
                filter.KeepCollisionOnlyFor(other);
                Assert.That(filter.CollisionOf(e), Is.EqualTo(0), "let go for the next");
                filter.ChooseCollision(e, 3);
                Assert.That(filter.CollisionOf(e), Is.EqualTo(0), "there is no third");
            }
        }

        // ---- the play's pace within a window ----

        [Test]
        public void AHeldClockPacedByActivityPlaysToItsEndNotBefore()
        {
            // a thousand hits in the first 100 ns, three thousand after them: held to the first 100 ns, the clock paced by
            // what happens reaches its end with the play, not with a quarter of it to go
            var b = new EventBuilder();
            for (int i = 0; i < 1000; i++) b.Add(new Hit { Collection = "A", Id = i, Energy = 1, Time = 0.1 * i });
            for (int i = 0; i < 3000; i++) b.Add(new Hit { Collection = "B", Id = i, Energy = 1, Time = 200 + 0.03 * i });
            Event e = b.Build();
            e.HoldClock(0, 100);
            double pace = EventPlayer.Pace;
            try
            {
                EventPlayer.Pace = 1;
                Assert.That(e.TimeMax, Is.EqualTo(100));
                Assert.That(EventPlayer.ClockAt(e, 0.9), Is.LessThan(e.TimeMax));
                Assert.That(EventPlayer.ClockAt(e, 0.5), Is.EqualTo(50).Within(1), "evenly, as its hits are");
                Assert.That(EventPlayer.ProgressAt(e, 99), Is.GreaterThan(0.95));
                e.FreeClock();
                Assert.That(EventPlayer.ClockAt(e, 0.5), Is.GreaterThan(200), "free: three quarters of what happens comes after 200 ns");
            }
            finally
            {
                EventPlayer.Pace = pace;
            }
        }

        // ---- in the editor: the queue, the light ----

        [Test]
        public void TheLightStandsAtTheCollisionChosenAndEachNewEventStartsWithAll()
        {
            using (new KeptSession())
            using (var scene = new Scene())
            {
                Event e = scene.Decoded(Frame()), next = scene.Decoded(Frame());
                EventQueue.Push(e);
                Assert.That(OutreachLayer.DefaultLightPlace(e, out OutreachLayer.LightPlace place), Is.True);
                Assert.That((place.Point, place.Time), Is.EqualTo((AlphaAt, Alpha)), "All: at the candidate's collision");

                EventFilter.Current.ChooseCollision(e, 2);
                EventFilter.NotifyChanged();
                Assert.That((e.TimeMin, EventQueue.Clock >= e.TimeMin && EventQueue.Clock <= e.TimeMax), Is.EqualTo((Beta - FrameCollisions.HitsBeforeNs, true)), "the clock held to its window");
                Assert.That(OutreachLayer.DefaultLightPlace(e, out place), Is.True);
                Assert.That((place.Point, place.Time), Is.EqualTo((BetaAt, Beta)), "at the collision chosen's vertex, at its time");

                EventQueue.Push(next);
                Assert.That(EventFilter.Current.CollisionOf(e), Is.EqualTo(0), "let go");
                Assert.That(EventFilter.Current.HasWindow(next), Is.False);
                Assert.That(next.TimeMin, Is.EqualTo(next.TimeFirst), "the next frame whole");
            }
        }
    }
}
