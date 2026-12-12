using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// Events shaped like an event builder's candidates: two collisions of a time frame 1.5 µs in, the
    /// background laid over them, what a reconstruction made of it (particles and tracks with no time of
    /// their own) and what it said of each hit's collision. The experiment's scheme says which of the
    /// generator's particles are the final state, and the background's final state is never taken for the
    /// collision's own; the impact is the collisions', never the reconstruction's; the time window holds every
    /// hit of the collisions; what the reconstruction holds no time for is placed with the collision; and the
    /// clock runs over the collisions, not from 0. An event with no own primary to say when its collision happens has its
    /// impact where its hits are densest, in a span the display sets; what was placed at it follows it when it moves.
    /// </summary>
    public sealed class TimeFrameTests
    {
        // code + 1000 × stream: streams 1 and 2 the background's bands, 10 and up the classes of physics
        private static GeneratorStatusCode Scheme() => new GeneratorStatusCode
        {
            ClassStep = 1000, FirstClassAt = 10000, BandStep = 1000, SlotStep = 1000000,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "noise", "beam gas" },
        };

        private static VerdictLayout Layout() => new VerdictLayout
        {
            SegmentationCollection = "Segmentation", SlotField = "slot", TruthCollection = "Truth", TruthSlotField = "slot",
        };

        private const double First = 1509.9, Second = 1525.6; // when the two collisions happen, ns
        private const double Late = 165; // how long after the first collision a detector far down the beam sees it, ns
        private const double TimedTrack = 1512; // the time of the one reconstructed particle whose track was timed, ns
        private const double PionMass = 0.13957;
        private static readonly double[] Along = { 10, 30, 60 }; // the track segment's points: how far along it, cm
        private const int Stragglers = 2;

        // A candidate as the reader gives it (with the generator statuses): every status but 1 taken for the
        // generator's history, 0 for what the simulation made.
        //   particles 0-2: collision 1 (alpha) at z = -2.5 cm: a final-state electron and pion, a rho that decayed
        //   particles 3-4: collision 2 (beta) at z = 5 cm, 15.7 ns later: its final state
        //   particles 5-6: the beam gas's final state: a photon 55 ns before collision 1, a pion leaving sideways after it
        //   particle 7: what Geant4 made of the pion
        //   particles 8-9: the reconstruction's charged particles: one with no time (as the reader gives it), one
        //   with its track's
        //   track 0: a fit at the vertex with no time, followed through the field; track 1: a segment of three
        //   points with no time
        //   hits: collision 1's from 1499.0 ns (the last of them a slow calorimeter's, 70 ns after it, and one seen
        //   far down the beam that the reconstruction left out), collision 2's from 1511.5 ns, the silicon's
        //   (not scored) about them, and a neighbouring frame's stragglers microseconds later
        //   links: each scored hit's raw hit to what made it (a hit the file does not hold): collision 1's name the
        //   candidate's collision 1, collision 2's its collision 2, the background's the beam gas's; the silicon's none (noise)
        // earlier: a collision of another process, 45 ns before collision 1 at z = 8 cm, that no hit of the candidate
        // comes from and no slot names (particle 10, after the reconstruction's)
        // oneCollision: the reconstruction put collision 2's hits in its collision 1 too: one collision, none to choose among
        private static Event Frame(double reconstructedAt = double.NaN, bool earlier = false, bool oneCollision = false)
        {
            var b = new EventBuilder();
            var particleKeys = new List<ItemKey>();
            var statuses = new List<double>();
            void Generated(int pdg, double charge, double mass, int status, Vec3 vertex, Vec3 momentum, double time, int parent = -1, bool ends = true)
            {
                int id = statuses.Count;
                b.Add(new Particle
                {
                    Stage = status != 0 ? Stage.Generator : Stage.Simulation, Collection = "MCParticles", Id = id, Pdg = pdg, Charge = charge, Mass = mass,
                    Status = status == 1 ? ParticleStatus.Primary : status != 0 ? ParticleStatus.Intermediate : ParticleStatus.Secondary,
                    Vertex = vertex, Momentum = momentum, Time = time, HasEndpoint = ends, Endpoint = ends ? vertex + momentum * (100 / momentum.Magnitude) : default,
                    Parent = parent,
                });
                particleKeys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                statuses.Add(status);
            }
            var one = new Vec3(0, 0, -2.5);
            var two = new Vec3(0, 0, 5);
            Generated(11, -1, 0.000511, 10001, one, new Vec3(1, 0, -3), First);
            Generated(211, 1, PionMass, 10001, one, new Vec3(0.5, 0.5, 1), First);
            Generated(113, 0, 0.775, 10002, one, new Vec3(0.2, -0.1, 2), First, ends: false);
            Generated(-211, -1, PionMass, 11001, two, new Vec3(-1, 0.2, 0.5), Second);
            Generated(321, 1, 0.4937, 11001, two, new Vec3(0.3, -0.8, 0.2), Second);
            Generated(22, 0, 0, 2001, new Vec3(0, 3, -200), new Vec3(0, 0.001, 0.01), 1455.3);
            Generated(211, 1, PionMass, 2001, new Vec3(1, 0, 300), new Vec3(1, 0, 0.5), 1555.2);
            Generated(11, -1, 0.000511, 0, new Vec3(30, 30, 60), new Vec3(0.01, 0.01, 0.01), 1510.3, parent: 1);
            b.Add(new Particle
            {
                Stage = Stage.Reconstruction, Collection = "ReconstructedChargedParticles", Id = 0, Pdg = 211, Charge = 1, Mass = PionMass,
                Status = ParticleStatus.Primary, Vertex = one, Momentum = new Vec3(0.5, 0.5, 1), Time = reconstructedAt, Parent = -1,
            });
            b.Add(new Particle
            {
                Stage = Stage.Reconstruction, Collection = "ReconstructedChargedParticles", Id = 1, Pdg = -211, Charge = -1, Mass = PionMass,
                Status = ParticleStatus.Primary, Vertex = two, Momentum = new Vec3(-1, 0.2, 0.5), Time = TimedTrack, Parent = -1,
            });

            if (earlier)
            {
                b.Add(new Particle
                {
                    Stage = Stage.Generator, Collection = "MCParticles", Id = statuses.Count, Pdg = 211, Charge = 1, Mass = PionMass, Status = ParticleStatus.Intermediate,
                    Vertex = new Vec3(0, 0, 8), Momentum = new Vec3(0.3, 0, 1), Time = First - 45, Parent = -1,
                });
                particleKeys.Add(new ItemKey(ItemKind.Particle, "MCParticles", statuses.Count));
                statuses.Add(12001);
            }

            b.Add(new TrackPoint
            {
                Stage = Stage.Reconstruction, Collection = "Tracks", Id = 0, Position = new Vec3(0, 0, 0), Momentum = new Vec3(1, 0, 0), HasMomentum = true,
                Time = reconstructedAt, PathLength = 0, Owner = new ItemRef(ItemKind.Track, 0),
            });
            for (int k = 0; k < Along.Length; k++)
                b.Add(new TrackPoint
                {
                    Stage = Stage.Reconstruction, Collection = "Segments", Id = k, Position = new Vec3(0, Along[k], 0), Momentum = new Vec3(0, 2, 0), HasMomentum = true,
                    Time = reconstructedAt, PathLength = Along[k], Owner = new ItemRef(ItemKind.Track, 1),
                });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", Id = 0, QOverP = 1, Theta = Math.PI / 2, Phi = 0, FirstPoint = 0, PointCount = 1 });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Segments", Id = 0, QOverP = 0.5, Theta = Math.PI / 2, Phi = Math.PI / 2, FirstPoint = 1, PointCount = Along.Length });

            var hitKeys = new List<ItemKey>();
            var slots = new List<double>();
            var truths = new List<double>();
            var ids = new Dictionary<string, int>();
            void AddHit(string collection, Vec3 at, double time, int slot = -1, int truth = -1)
            {
                ids.TryGetValue(collection, out int id);
                ids[collection] = id + 1;
                int hit = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = at, Energy = 0.01, Time = time, Particle = -1 });
                if (slot < 0) return; // not scored, and no link: the silicon's noise
                // the candidate's collision k × 1 000 000 + the status of what made the hit; the background's status alone (slot 0)
                int link = truth == 1 ? 1000000 + 10001 : truth == 2 ? 2000000 + 11001 : 2001;
                b.Add(new Link { Stage = Stage.Reconstruction, Collection = collection + "RawHitLinks", Id = id, From = new ItemRef(ItemKind.Hit, hit), To = ItemRef.None, Weight = link });
                hitKeys.Add(new ItemKey(ItemKind.Hit, collection, id));
                slots.Add(slot);
                truths.Add(truth);
            }
            // collision 1's: two on the way of track 0, a slow calorimeter's, and one far down the beam, left out
            AddHit("Tracker", new Vec3(3, 0, 0), 1499.0, 1, 1);
            AddHit("Tracker", new Vec3(50, 0, 0.5), 1505.0, 1, 1);
            AddHit("Tracker", new Vec3(0, 40, 0), 1520.0, 1, 1);
            AddHit("Tracker", new Vec3(0, -40, 20), 1557.7, 1, 1);
            AddHit("Calo", new Vec3(0, 0, -120), First + 70, 1, 1);
            AddHit("ZDC", new Vec3(0, 0, 3500), First + Late, 0, 1);
            // collision 2's
            int secondSlot = oneCollision ? 1 : 2;
            AddHit("Tracker", new Vec3(20, 20, 10), 1511.5, secondSlot, 2);
            AddHit("Tracker", new Vec3(-30, 10, 40), 1530.0, secondSlot, 2);
            AddHit("Tracker", new Vec3(10, -35, -20), 1548.3, secondSlot, 2);
            // the background's, scored and not
            AddHit("Tracker", new Vec3(60, 60, 0), 1475.3, 0, 0);
            for (int i = 0; i < 500; i++)
            {
                double angle = 2 * Math.PI * i / 500;
                AddHit("SiHits", new Vec3(5 * Math.Cos(angle), 5 * Math.Sin(angle), i % 50 - 25), 1460 + 95.0 * i / 500);
            }
            for (int i = 0; i < Stragglers; i++) AddHit("SiHits", new Vec3(-5, 0, i), 9000 + i);

            b.Header = new EventHeader
            {
                Source = "candidates.root", Entry = 5581,
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = particleKeys.ToArray() },
                    new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() },
                    new ValueColumn { Collection = "Truth", Field = "slot", Values = truths.ToArray(), Of = hitKeys.ToArray() },
                }),
            };
            return b.Build();
        }

        // The candidate with its statuses decoded, as the editor reads it with the experiment's scheme.
        private static Event Decoded(Event e)
        {
            Assert.That(Truth.Of(e, Scheme()), Is.Not.Null);
            return e;
        }

        private static ParticleStatus[] Statuses(Event e, int count)
        {
            var s = new ParticleStatus[count];
            for (int i = 0; i < count; i++) s[i] = e.Particles.Status[i];
            return s;
        }

        private static double PionSpeed(double momentum) => momentum / Math.Sqrt(momentum * momentum + PionMass * PionMass) * LorentzStepper.LightSpeed;

        // ---- the statuses: the scheme's code, not the raw status ----

        [Test]
        public void TheSchemeSaysWhichOfTheGeneratorsParticlesAreTheFinalState()
        {
            Event e = Frame();
            Assert.That(e.Particles.Status[0], Is.EqualTo(ParticleStatus.Intermediate), "the reader takes every status but 1 for the generator's history");
            Decoded(e);
            Assert.That(Statuses(e, 8), Is.EqualTo(new[]
            {
                ParticleStatus.Primary, ParticleStatus.Primary, ParticleStatus.Intermediate, // collision 1: its final state, the rho that decayed
                ParticleStatus.Primary, ParticleStatus.Primary, // collision 2
                ParticleStatus.Primary, ParticleStatus.Primary, // the beam gas's final state
                ParticleStatus.Secondary, // what Geant4 made stays as it was
            }));
            Assert.That(e.Particles.Source.ToArray(), Is.EqualTo(new byte[] { 0, 0, 0, 0, 0, 2, 2, 0, 0, 0 }), "the background's band is its source");
            Assert.That(e.Particles.Status[8], Is.EqualTo(ParticleStatus.Primary), "the reconstruction's particles stay as read");

            Event plain = Frame();
            Assert.That(Truth.Of(plain, null), Is.Null);
            Assert.That(Statuses(plain, 10), Is.EqualTo(Statuses(Frame(), 10)), "without a scheme nothing changes");
        }

        [Test]
        public void TheBackgroundsFinalStateIsNeverTakenForTheCollisionsOwn()
        {
            Event e = Decoded(Frame());
            ParticleTable p = e.Particles;

            // primaries only: the collisions' final state and the reconstruction's particles
            var only = new EventFilter { PrimariesOnly = true };
            var shown = new List<int>();
            for (int i = 0; i < p.Count; i++)
                if (only.PassesParticle(e, i)) shown.Add(i);
            Assert.That(shown, Is.EqualTo(new[] { 0, 1, 3, 4, 8, 9 }));

            // the vertex: where the first collision's final state leaves, not the background's nor the reconstruction's
            Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex), Is.True);
            Assert.That(vertex, Is.EqualTo(new Vec3(0, 0, -2.5)));

            // what Fire sends to Geant4 from a collision file: that collision's final state alone
            Event collision = InteractionPoint.Collision(e);
            Assert.That(collision.Particles.Count, Is.EqualTo(2));
            Assert.That(collision.BackgroundParticles, Is.EqualTo(0));
            Assert.That(Collisions.Wide(e).Tracks, Is.EqualTo(3), "the pions and the kaon leave sideways; the background's pion is not counted");

            // the jets: of the collisions' particles
            var members = new List<int>();
            foreach (Jet jet in ConeJets.Find(e, minimumGeV: 0)) members.AddRange(jet.Members);
            members.Sort();
            Assert.That(members, Is.EqualTo(new[] { 1, 3, 4 }));
        }

        [Test]
        public void TheKinematicsAreTheCollisionsNotTheBackgrounds()
        {
            // an electron of 10 GeV against a proton of 100 GeV, the lepton coming out with 8 GeV (Q² = 20, as in
            // KinematicsTests); beside them a beam-gas electron of 18 GeV come from nothing, and its final state
            Particle Generated(int pdg, ParticleStatus status, Vec3 momentum, byte source = 0) =>
                new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = pdg, Status = status, Momentum = momentum, Parent = -1, Source = source };
            var b = new EventBuilder();
            b.Add(Generated(11, ParticleStatus.Intermediate, new Vec3(0, 0, -10)));
            b.Add(Generated(2212, ParticleStatus.Intermediate, new Vec3(0, 0, 100)));
            Particle lepton = Generated(11, ParticleStatus.Primary, new Vec3(Math.Sqrt(15), 0, -7));
            lepton.Parent = 0;
            b.Add(lepton);
            b.Add(Generated(11, ParticleStatus.Intermediate, new Vec3(0, 0, -18), 3));
            b.Add(Generated(11, ParticleStatus.Primary, new Vec3(0, 1, -12), 3));
            Kinematics k = Kinematics.Compute(b.Build());
            Assert.That(k, Is.Not.Null);
            Assert.That((k.LeptonBeam, k.HadronBeam, k.Scattered), Is.EqualTo((0, 1, 2)));
            Assert.That(k.Q2, Is.EqualTo(20).Within(1e-9));
        }

        // ---- the impact and the time window ----

        [Test]
        public void TheImpactIsTheCollisionsNeverTheReconstructions()
        {
            Assert.That(EventFilter.ImpactTime(Decoded(Frame())), Is.EqualTo(First).Within(1e-9));
            Assert.That(EventFilter.ImpactTime(Decoded(Frame(reconstructedAt: 0))), Is.EqualTo(First).Within(1e-9),
                "a reader that gives the reconstruction's particles and tracks t = 0 changes nothing");

            // background merged, none of the collision's own primaries, a reconstructed particle at 0: where the hits are densest
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Pdg = 22, Status = ParticleStatus.Primary, Time = 1455.3, Parent = -1, Source = 2 });
            b.Add(new Particle { Stage = Stage.Reconstruction, Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Time = 0, Parent = -1 });
            for (int i = 0; i < 40; i++) b.Add(new Hit { Collection = "A", Energy = 1, Time = 1500 + i });
            Assert.That(EventFilter.ImpactTime(b.Build()), Is.EqualTo(1500).Within(1e-9));
        }

        [Test]
        public void TheImpactIsWorkedOutAgainOnceTheStatusesAreDecoded()
        {
            // as the reader gives it, with no scheme in the scene to decode its statuses, nothing is the final state: the
            // impact is where the hits are densest
            GeneratorStatusCode code = Truth.Code;
            try
            {
                Truth.Code = null;
                Event e = Frame();
                double before = EventFilter.ImpactTime(e);
                Assert.That(before, Is.Not.EqualTo(First).Within(1));
                // the statuses decoded say which particles are the collisions' final state and which the background: worked out again
                Decoded(e);
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(First).Within(1e-9));
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex) && vertex.Equals(new Vec3(0, 0, -2.5)), Is.True);
            }
            finally
            {
                Truth.Code = code;
            }
        }

        [Test]
        public void TheImpactIsTheCollisionTheReconstructionPutTheMostHitsInNotAnEarlierOne()
        {
            VerdictLayout before = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            try
            {
                Verdict.Layout = Layout();
                Truth.Code = Scheme();
                Event e = Decoded(Frame(earlier: true));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Starts.Count, Is.EqualTo(3), "a start for each collision: the earlier one, 1 and 2");
                Assert.That(f.Starts[0].Time, Is.EqualTo(First - 45), "the frame's first own collision");
                Assert.That((f.Starts[0].TrueCollision, f.Starts[0].CollisionHits), Is.EqualTo((0, 0)), "of a process no slot names: of no collision of the candidate, no hit is its");
                Assert.That((f.Starts[1].TrueCollision, f.Starts[1].CollisionHits), Is.EqualTo((1, 6)), "collision 1: the candidate's collision 1, six hits its links name");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(First).Within(1e-9), "the start of the collision matched to the reconstruction's busiest");
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex), Is.True);
                Assert.That(vertex, Is.EqualTo(new Vec3(0, 0, -2.5)), "its vertex, not the earlier collision's");
                Event placed = Paths.Placed(e);
                Assert.That(placed.Particles.Time[8], Is.EqualTo(First).Within(1e-9), "the reconstruction placed with it");

                Verdict.Layout = null;
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(First).Within(1e-9), "without a segmentation: the collision the links name the most hits of");
            }
            finally
            {
                Verdict.Layout = before;
                Truth.Code = code;
            }
        }

        [Test]
        public void WithNoOwnPrimaryTheImpactIsWhereTheHitsAreDensestInTheSpanTheDisplaySets()
        {
            // hits alone, nothing of the truth: a stray one at 0 ns, four from 500 ns
            var b = new EventBuilder();
            foreach (double t in new[] { 0.0, 500, 510, 520, 530 })
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Position = new Vec3(10, 0, 0), Energy = 1e-4, Time = t, Particle = -1 });
            Event e = b.Build();
            EventFilter own = EventFilter.Own;
            try
            {
                EventFilter.Own = new EventFilter();
                Assert.That(EventFilter.Current.ImpactSpanNs, Is.EqualTo(FrameCollisions.BusiestSpanNs), "the display's default");
                Assert.That(FrameCollisions.Of(e).Starts, Is.Empty);
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(500), "the start of the 100 ns that hold the most hits");
                EventFilter.Current.ImpactSpanNs = 1000;
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(0), "a span that holds them all: its start is the first hit; worked out again");
            }
            finally
            {
                EventFilter.Own = own;
            }
        }

        [Test]
        public void TheWindowAboutTheImpactHoldsEveryHitOfTheCollisions()
        {
            VerdictLayout before = Verdict.Layout;
            try
            {
                Verdict.Layout = Layout();
                // a frame the reconstruction found one collision in: the window is the switch's (with two to choose among,
                // All is the frame whole)
                Event e = Decoded(Frame(oneCollision: true));
                var filter = new EventFilter { TimeWindow = true, TimeAtImpact = true, TimeHalfWidth = 50 };
                Assert.That(filter.IsWholeFrame(e), Is.False);
                (double from, double to) = filter.WindowFor(e);
                Assert.That(from, Is.EqualTo(First - 50).Within(1e-9));
                Assert.That(to, Is.EqualTo(First + Late).Within(1e-9), "as far as the hit seen far down the beam, which the reconstruction left out");

                Verdict verdict = Verdict.Of(e, Layout());
                int held = 0;
                for (int i = 0; i < e.Hits.Count; i++)
                {
                    if (verdict.SlotOf(e, i) < 1 && verdict.TrueSlotOf(e, i) < 1) continue;
                    Assert.That(filter.PassesHit(e, i), Is.True, $"hit {i} at {e.Hits.Time[i]} ns");
                    held++;
                }
                Assert.That(held, Is.EqualTo(9), "every hit put in a collision or truly of one");
                for (int i = e.Hits.Count - Stragglers; i < e.Hits.Count; i++) Assert.That(filter.PassesHit(e, i), Is.False, "a neighbouring frame's straggler");

                filter.HoldClockOf(e);
                Assert.That(e.TimeMax, Is.EqualTo(First + Late).Within(1e-9), "the clock runs to the window's end");
                Assert.That(e.TimeMin, Is.GreaterThanOrEqualTo(First - 50));
                e.FreeClock();

                // two collisions to choose among: All is the frame whole, a neighbouring frame's stragglers and all
                Event two = Decoded(Frame());
                Assert.That(filter.IsWholeFrame(two), Is.True);
                Assert.That(filter.HasWindow(two), Is.False);
                Assert.That(filter.PassesHit(two, two.Hits.Count - 1), Is.True, "a straggler, in the frame whole");

                Verdict.Layout = null;
                (from, to) = filter.WindowFor(e);
                Assert.That(from, Is.EqualTo(First - 50).Within(1e-9), "with nothing said of its collisions: about the impact alone");
                Assert.That(to, Is.EqualTo(First + 50).Within(1e-9));
            }
            finally
            {
                Verdict.Layout = before;
            }
        }

        // ---- the reconstruction's times and the clock ----

        [Test]
        public void WhatTheReconstructionHoldsNoTimeForIsPlacedWithTheCollision()
        {
            Event read = Decoded(Frame());
            Event placed = Paths.Placed(read);
            Assert.That(placed.Particles.Time[8], Is.EqualTo(First).Within(1e-9), "a reconstructed particle with no time starts at the impact");
            Assert.That(placed.Particles.Time[9], Is.EqualTo(TimedTrack), "one with its track's time keeps it");
            Assert.That(placed.TrackPoints.Time[0], Is.EqualTo(First).Within(1e-9), "the fit at the vertex: at the impact");
            for (int k = 0; k < Along.Length; k++)
                Assert.That(placed.TrackPoints.Time[1 + k], Is.EqualTo(First + Along[k] / PionSpeed(2)).Within(1e-9), "a segment's point: as long after it as a pion flies to it");
            Assert.That(Paths.Placed(placed), Is.SameAs(placed), "nothing left without a time: the event as it is");

            // drawn: track 0 followed from the impact, nothing of the reconstruction at 0 or without a time
            Event filled = Paths.Fill(read, NoField.Instance, out _, out int onHits);
            Assert.That(onHits, Is.EqualTo(1), "track 0 is followed to its last hit");
            double started = double.PositiveInfinity;
            for (int k = 0; k < filled.TrackPoints.Count; k++)
            {
                if (filled.TrackPoints.Stage[k] != Stage.Reconstruction) continue;
                double t = filled.TrackPoints.Time[k];
                Assert.That(t, Is.GreaterThanOrEqualTo(First - 1e-9), $"point {k}");
                ItemRef owner = filled.TrackPoints.Owner[k];
                if (owner.Kind == ItemKind.Track && owner.Index >= 0 && filled.CollectionName(ItemKind.Track, owner.Index) == "Tracks") started = Math.Min(started, t);
            }
            Assert.That(started, Is.EqualTo(First).Within(1e-9));
            for (int i = 0; i < filled.Particles.Count; i++)
                if (filled.Particles.Stage[i] == Stage.Reconstruction) Assert.That(filled.Particles.Time[i], Is.GreaterThanOrEqualTo(First - 1e-9));
        }

        [Test]
        public void WhatWasPlacedAtTheImpactFollowsItWhenItMoves()
        {
            // the reconstruction alone, nothing of the truth: ten hits from 100 ns, half a ns apart, twenty from 300 ns, 5 ns
            // apart; a particle and a track's point with no time
            var b = new EventBuilder();
            for (int i = 0; i < 10; i++) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "A", Id = i, Energy = 1e-4, Time = 100 + 0.5 * i, Particle = -1 });
            for (int i = 0; i < 20; i++) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "B", Id = i, Energy = 1e-4, Time = 300 + 5 * i, Particle = -1 });
            b.Add(new Particle { Stage = Stage.Reconstruction, Collection = "Reco", Pdg = 211, Charge = 1, Mass = PionMass, Status = ParticleStatus.Primary, Momentum = new Vec3(2, 0, 0), Time = double.NaN, Parent = -1 });
            b.Add(new TrackPoint
            {
                Stage = Stage.Reconstruction, Collection = "Segments", Id = 0, Position = new Vec3(0, 30, 0), Momentum = new Vec3(0, 2, 0), HasMomentum = true,
                Time = double.NaN, PathLength = 30, Owner = new ItemRef(ItemKind.Track, 0),
            });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Segments", Id = 0, QOverP = 0.5, Theta = Math.PI / 2, Phi = Math.PI / 2, FirstPoint = 0, PointCount = 1 });
            Event read = b.Build();
            double flown = 30 / PionSpeed(2);
            EventFilter own = EventFilter.Own;
            try
            {
                EventFilter.Own = new EventFilter();
                Event placed = Paths.Placed(read);
                Assert.That(EventFilter.ImpactTime(placed), Is.EqualTo(300), "the start of the 100 ns that hold the most hits");
                Assert.That((placed.PlacedAt, placed.Particles.Time[0], placed.Particles.TimePlaced[0]), Is.EqualTo((300.0, 300.0, true)));
                Assert.That(placed.TrackPoints.Time[0], Is.EqualTo(300 + flown).Within(1e-9), "as long after it as a pion flies to the point");
                Assert.That(placed.TrackPoints.TimePlaced[0], Is.True);
                Assert.That(Paths.PlaceAgain(placed), Is.SameAs(placed), "the impact has not moved");

                // the display's span narrowed: the impact moves to the first ten hits, and what was placed moves with it
                EventFilter.Current.ImpactSpanNs = 5;
                Assert.That(EventFilter.ImpactTime(placed), Is.EqualTo(100));
                Event again = Paths.PlaceAgain(placed);
                Assert.That(again, Is.Not.SameAs(placed));
                Assert.That((again.PlacedAt, again.Particles.Time[0], again.Particles.TimePlaced[0]), Is.EqualTo((100.0, 100.0, true)));
                Assert.That(again.TrackPoints.Time[0], Is.EqualTo(100 + flown).Within(1e-9), "as long after the impact as before");
                Assert.That(again.Hits.Time[10], Is.EqualTo(300), "what was read stays as read");
                Assert.That(Paths.Placed(again), Is.SameAs(again), "nothing left without a time, and the impact where it was placed");

                // placed again the other way, by Placed too
                EventFilter.Current.ImpactSpanNs = 100;
                Assert.That(Paths.Placed(again).Particles.Time[0], Is.EqualTo(300));
            }
            finally
            {
                EventFilter.Own = own;
            }
        }

        [Test]
        public void WhatWasPlacedIsNoPartOfWhereTheImpactIsLookedFor()
        {
            // no hits: ten points of a timed path from 500 ns, and thirty of an untimed track 30 m along it, which placed at
            // the impact would come 100 ns after it: counted, they would move the densest span's start to 501 ns
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Pdg = 211, Charge = 1, Mass = PionMass, Status = ParticleStatus.Secondary, Time = 500, Parent = -1 });
            for (int k = 0; k < 10; k++)
                b.Add(new TrackPoint { Stage = Stage.Simulation, Collection = "MCParticles", Id = k, Position = new Vec3(k, 0, 0), Time = 500 + k, PathLength = k, Owner = new ItemRef(ItemKind.Particle, 0) });
            for (int k = 0; k < 30; k++)
                b.Add(new TrackPoint
                {
                    Stage = Stage.Reconstruction, Collection = "Segments", Id = k, Position = new Vec3(0, 3000 + k, 0), Momentum = new Vec3(0, 2, 0), HasMomentum = true,
                    Time = double.NaN, PathLength = 3000 + k, Owner = new ItemRef(ItemKind.Track, 0),
                });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Segments", Id = 0, QOverP = 0.5, Theta = Math.PI / 2, Phi = Math.PI / 2, FirstPoint = 10, PointCount = 30 });
            EventFilter own = EventFilter.Own;
            try
            {
                EventFilter.Own = new EventFilter();
                Event placed = Paths.Placed(b.Build());
                Assert.That(placed.TrackPoints.Time[10], Is.EqualTo(500 + 3000 / PionSpeed(2)).Within(1e-9));
                Assert.That(EventFilter.ImpactTime(placed), Is.EqualTo(500), "the times read alone");
                Assert.That(placed.FirstUnplacedTime, Is.EqualTo(500));
                Assert.That(Paths.Placed(placed), Is.SameAs(placed));
            }
            finally
            {
                EventFilter.Own = own;
            }
        }

        [Test]
        public void WhatWasPlacedIsWrittenWithTheEventAndAnEventWithNothingPlacedInTheLayoutBefore()
        {
            Event placed = Paths.Placed(Decoded(Frame()));
            Assert.That(placed.HasPlacedTimes, Is.True);
            var stream = new MemoryStream();
            EventIO.Write(stream, new[] { placed });
            byte[] file = stream.ToArray();
            Assert.That(BitConverter.ToInt32(file, 4), Is.EqualTo(EventIO.Version), "the layout that holds what was placed");
            Event read = EventIO.Read(new MemoryStream(file))[0];
            Assert.That(read.PlacedAt, Is.EqualTo(placed.PlacedAt));
            Assert.That(read.Particles.TimePlaced.ToArray(), Is.EqualTo(placed.Particles.TimePlaced.ToArray()));
            Assert.That(read.TrackPoints.TimePlaced.ToArray(), Is.EqualTo(placed.TrackPoints.TimePlaced.ToArray()));
            Assert.That(read.Particles.TimePlaced[8], Is.True, "the reconstruction's particle with no time");
            Assert.That(read.Particles.TimePlaced[9], Is.False, "the one with its track's");

            Event plain = Decoded(Frame());
            Assert.That(plain.HasPlacedTimes, Is.False);
            stream = new MemoryStream();
            EventIO.Write(stream, new[] { plain });
            file = stream.ToArray();
            Assert.That(BitConverter.ToInt32(file, 4), Is.EqualTo(4), "nothing placed: the layout every reader of it reads");
            Event back = EventIO.Read(new MemoryStream(file))[0];
            Assert.That((back.HasPlacedTimes, back.Particles.Count), Is.EqualTo((false, plain.Particles.Count)));
        }

        [Test]
        public void AFramesClockStartsWithItsCollisionsAndShowsThemInTurn()
        {
            VerdictLayout before = Verdict.Layout;
            double pace0 = EventPlayer.Pace;
            try
            {
                Verdict.Layout = Layout();
                // (a frame the reconstruction found one collision in: the time window about the impact holds its clock; with
                // two to choose among, All is the frame whole)
                Event e = Paths.Fill(Decoded(Frame(oneCollision: true)), NoField.Instance, out _);
                // The clock starts with what the frame itself holds, not at 0: its first hit (the silicon's, at 1460 ns,
                // with the background laid about the collisions). The background's generator particles are not traced
                // (what the simulation made of them is drawn), so its photon at 1455.3 ns gives no path to start it.
                double firstHit = double.PositiveInfinity;
                for (int i = 0; i < e.Hits.Count; i++) firstHit = Math.Min(firstHit, e.Hits.Time[i]);
                Assert.That(firstHit, Is.EqualTo(1460.0));
                Assert.That(e.TimeMin, Is.EqualTo(firstHit).Within(1e-9), "at the frame's own first item, not at 0 nor at the background's photon");

                // each collision's first hit, in the clock's run: collision 1's before collision 2's
                Verdict verdict = Verdict.Of(e, Layout());
                double one = double.PositiveInfinity, two = double.PositiveInfinity;
                for (int i = 0; i < e.Hits.Count; i++)
                {
                    int truth = verdict.TrueSlotOf(e, i);
                    if (truth == 1) one = Math.Min(one, e.Hits.Time[i]);
                    if (truth == 2) two = Math.Min(two, e.Hits.Time[i]);
                }
                Assert.That((one, two), Is.EqualTo((1499.0, 1511.5)));
                Assert.That(e.TimeMin, Is.LessThanOrEqualTo(one));
                Assert.That(one, Is.LessThan(two));
                Assert.That(e.TimeMax, Is.GreaterThanOrEqualTo(1548.3), "collision 2's last hit is within the run");

                // a neighbouring frame's stragglers do not take the clock with them
                Assert.That(e.TimeMax, Is.LessThan(9000));
                Assert.That(e.TimeLast, Is.EqualTo(9000 + Stragglers - 1));

                // held to the window about the impact, the play shows collision 1 before collision 2, both within the run,
                // evenly in time and paced by what happens
                var filter = new EventFilter { TimeWindow = true, TimeAtImpact = true, TimeHalfWidth = 50 };
                filter.HoldClockOf(e);
                Assert.That(one, Is.InRange(e.TimeMin, e.TimeMax));
                Assert.That(two, Is.InRange(e.TimeMin, e.TimeMax));
                foreach (double pace in new[] { 0.0, 1.0 })
                {
                    EventPlayer.Pace = pace;
                    double atOne = EventPlayer.ProgressAt(e, one), atTwo = EventPlayer.ProgressAt(e, two);
                    Assert.That(atOne, Is.LessThan(atTwo), $"pace {pace}");
                    Assert.That(atTwo, Is.LessThan(1), $"pace {pace}");
                    Assert.That(EventPlayer.ClockAt(e, 0.9), Is.LessThan(e.TimeMax), $"pace {pace}: the clock reaches the window's end with the play");
                }
            }
            finally
            {
                Verdict.Layout = before;
                EventPlayer.Pace = pace0;
            }
        }
    }
}
