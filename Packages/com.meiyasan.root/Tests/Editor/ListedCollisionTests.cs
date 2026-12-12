using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// A candidate whose file lists its collisions (<see cref="VerdictLayout.CollisionsCollection"/>): how many, then for each
    /// its time and its stream. The candidate's collision k is the k-th of the list, the one a link's slot k names; a slot of
    /// 0 names none. Each collision's time is the listed one. A particle is of the listed collision whose stream and time are
    /// its own, and of none when no listed collision has both (another collision of the same stream, one the candidate does
    /// not list). The impact is the listed time of the true collision matched to the reconstruction's busiest collision,
    /// whether or not the event holds a primary of it; of several the file prefers none of, none (the display's, where the
    /// hits are densest), and a list that names none starts none. A reconstruction's collision is matched to the true
    /// collision it shares the most hits with: none on a tie, and two may be matched to the same one. A hit whose links name
    /// two collisions is the one the file's per-hit truth gives it. Hits the reconstruction did not score, or rejected, are of
    /// none under its collisions. A collision with nothing timed is at the impact. Without a list, a process two slots name
    /// is of none.
    /// </summary>
    public sealed class ListedCollisionTests
    {
        private static GeneratorStatusCode Scheme() => new GeneratorStatusCode
        {
            ClassStep = 1000, FirstClassAt = 10000, BandStep = 1000, SlotStep = 1000000,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "noise", "beam gas" },
        };

        // The list in "Info", from its first number: how many, then a time and a stream for each (a stream × 1000 is a
        // status without its code).
        private static VerdictLayout Layout() => new VerdictLayout
        {
            SegmentationCollection = "Segmentation", SlotField = "slot",
            CollisionsCollection = "Info", CollisionsField = "list[0]", CollisionStatusStep = 1000,
        };

        // The same list, without the reconstruction's segmentation.
        private static VerdictLayout ListAlone() => new VerdictLayout { CollisionsCollection = "Info", CollisionsField = "list[0]", CollisionStatusStep = 1000 };

        private const double AlphaTime = 1030, BetaTime = 1045, LaterAlphaTime = 1100; // the listed collisions' times, ns
        private const int AlphaStream = 10, BetaStream = 11;
        private static readonly double[] TheList = { 3, AlphaTime, AlphaStream, BetaTime, BetaStream, LaterAlphaTime, AlphaStream };
        private static readonly Vec3 AlphaVertex = new Vec3(0, 0, -2), BetaVertex = new Vec3(0, 0, 4);

        // What a raw hit's link weighs: the candidate's collision k × 1 000 000 + the status of what made the hit.
        private const int Slot = 1000000;
        private const int OfAlpha = Slot + 10001, OfBeta = 2 * Slot + 11001, OfLaterAlpha = 3 * Slot + 10001, UnlistedAlpha = 10001;

        // Places in the frame below.
        private const int AlphaParticle = 0, AlphaPartner = 1, BetaParticle = 2, AnotherAlpha = 3, GammaParticle = 4, BeamGasParticle = 5,
                          AlphaAsAFloat = 6, AlphaOffByAHundredth = 7, MadeByBeta = 8;
        private const int NotScored = 8, Rejected = 9, SlotZero = 12, TieFirst = 13, TieSecond = 14;

        // A candidate as the reader gives it:
        //   the list: alpha at 1030 ns (collision 1), beta at 1045 (2), alpha again at 1100 (3), no primary of which the
        //   candidate holds
        //   particles: alpha's final state at 1030 ns (two), beta's at 1045, an alpha at 1060 (a collision the candidate does
        //   not list), gamma's at 1000 (not listed), a beam-gas photon, an alpha at 1030.0004 ns (its time kept as a float),
        //   an alpha at 1030.01 ns, what Geant4 made of beta's
        //   hits, by the reconstruction's collision and what their links name: five in 1 that name 1, three in 2 that name 2,
        //   one not scored and one rejected that name 1, two in 3 that name 1, one in 1 whose link names slot 0 (an alpha of a
        //   collision the candidate does not list), two in 4 that name 2 and 3 (one each: a tie)
        // list: the numbers in "Info" (null: the list above; empty: none in the event)
        // slotsInLinks: the links' weights with their slots (else their statuses alone)
        // busierBeta: so many more of beta's hits, in 2
        // untimedLink: two hits with no time in the reconstruction's collision 9, their links of that weight (0: no link)
        private static Event Frame(double[] list = null, bool slotsInLinks = true, int busierBeta = 0, int untimedLink = -1)
        {
            var b = new EventBuilder();
            var keys = new List<ItemKey>();
            var statuses = new List<double>();
            void Generated(int status, Vec3 vertex, double time, int parent = -1)
            {
                int id = statuses.Count;
                b.Add(new Particle
                {
                    Stage = status != 0 ? Stage.Generator : Stage.Simulation, Collection = "MCParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957,
                    Status = status != 0 ? ParticleStatus.Intermediate : ParticleStatus.Secondary, Vertex = vertex, Momentum = new Vec3(0, 1, 0), Time = time, Parent = parent,
                });
                keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                statuses.Add(status);
            }
            Generated(10001, AlphaVertex, AlphaTime);
            Generated(10001, AlphaVertex, AlphaTime);
            Generated(11001, BetaVertex, BetaTime);
            Generated(10001, new Vec3(0, 0, 7), 1060);
            Generated(12001, new Vec3(0, 0, 9), 1000);
            Generated(2001, new Vec3(0, 5, -300), 1020); // beam gas: background merged in, so the generator's final state is the frame's own
            Generated(10001, AlphaVertex, AlphaTime + 0.0004);
            Generated(10001, AlphaVertex, AlphaTime + 0.01);
            Generated(0, BetaVertex, BetaTime + 1, parent: BetaParticle);

            var hitKeys = new List<ItemKey>();
            var slots = new List<double>();
            var ids = new Dictionary<string, int>();
            int made = 0;
            void AddHit(string collection, double time, int slot, int link)
            {
                ids.TryGetValue(collection, out int id);
                ids[collection] = id + 1;
                int hit = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = new Vec3(10 + made++, 0, 0), Energy = 0.01, Time = time, Particle = -1 });
                if (link > 0)
                    b.Add(new Link { Stage = Stage.Reconstruction, Collection = collection + "RawHitLinks", Id = id, From = new ItemRef(ItemKind.Hit, hit), To = ItemRef.None, Weight = slotsInLinks ? link : link % Slot });
                if (slot < 0) return; // not scored
                hitKeys.Add(new ItemKey(ItemKind.Hit, collection, id));
                slots.Add(slot);
            }
            for (int k = 0; k < 5; k++) AddHit("Tracker", 1031 + k, 1, OfAlpha); // hits 0-4
            for (int k = 0; k < 3; k++) AddHit("Tracker", 1046 + k, 2, OfBeta); // 5-7
            AddHit("Tracker", 1033, -1, OfAlpha); // 8: not scored
            AddHit("Tracker", 1034, 0, OfAlpha); // 9: rejected
            AddHit("Tracker", 1036, 3, OfAlpha); // 10
            AddHit("Tracker", 1037, 3, OfAlpha); // 11
            AddHit("Tracker", 1032, 1, UnlistedAlpha); // 12: slot 0
            AddHit("Tracker", 1101, 4, OfBeta); // 13
            AddHit("Tracker", 1102, 4, OfLaterAlpha); // 14
            if (untimedLink >= 0)
                for (int k = 0; k < 2; k++) AddHit("Untimed", double.NaN, 9, untimedLink); // 15-16
            for (int k = 0; k < busierBeta; k++) AddHit("Tracker", 1049, 2, OfBeta);

            var columns = new List<ValueColumn>
            {
                new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() },
                new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() },
            };
            list = list ?? TheList;
            if (list.Length > 0) columns.Add(new ValueColumn { Collection = "Info", Field = "list", Values = list });
            b.Header = new EventHeader { Source = "candidates.root", Entry = 11, Values = new EventValues(columns) };
            return b.Build();
        }

        // The scene's layout and scheme set for a test, and given back after.
        private sealed class Scene : IDisposable
        {
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;

            public Scene(VerdictLayout with = null)
            {
                Verdict.Layout = with ?? Layout();
                Truth.Code = Scheme();
            }

            // The candidate with its statuses decoded, as the editor reads it with the experiment's scheme.
            public static Event Decoded(Event e)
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

        // The true collision a particle is of, through the collision shown it belongs to; 0 none.
        private static int TrueCollisionOf(FrameCollisions f, int particle)
        {
            int place = f.CollisionOf(ItemKind.Particle, particle);
            return place >= 1 ? f.Collisions[place - 1].TrueCollision : place;
        }

        // ---- the list ----

        [Test]
        public void TheListGivesEachCollisionItsTimeAndWhatMadeIt()
        {
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame());
                IReadOnlyList<ListedCollision> list = Verdict.ListedCollisions(e, Verdict.Layout);
                Assert.That(list.Count, Is.EqualTo(3));
                Assert.That((list[0].Time, list[0].Status, list[1].Status, list[2].Time, list[2].Status), Is.EqualTo((AlphaTime, 10000, 11000, LaterAlphaTime, 10000)),
                    "a stream × 1000: a status without its code");
                Assert.That(Verdict.ListedCollisions(e, new VerdictLayout()), Is.Null, "a layout that names no list");
                Assert.That(Verdict.ListedCollisions(Scene.Decoded(Frame(list: new double[] { 2, AlphaTime, AlphaStream })), Verdict.Layout), Is.Null,
                    "more collisions than numbers follow: not a list");

                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.OfCandidate, Is.True);
                Assert.That(f.Listed.Count, Is.EqualTo(3));
                Assert.That(f.Starts.Count, Is.EqualTo(3), "a start for each listed collision, at its time");
                Assert.That((f.Starts[0].Time, f.Starts[0].TrueCollision, f.Starts[0].Primary), Is.EqualTo((AlphaTime, 1, AlphaParticle)));
                Assert.That(f.Starts[0].Primaries, Is.EqualTo(new[] { AlphaParticle, AlphaPartner, AlphaAsAFloat }), "the own primaries of its stream at its time");
                Assert.That((f.Starts[1].Time, f.Starts[1].TrueCollision, f.Starts[1].Primary), Is.EqualTo((BetaTime, 2, BetaParticle)));
                Assert.That((f.Starts[2].Time, f.Starts[2].TrueCollision, f.Starts[2].Primary), Is.EqualTo((LaterAlphaTime, 3, -1)), "listed with no primary of it in the event");
            }
        }

        [Test]
        public void AParticleIsOfTheListedCollisionOfItsStreamAndItsTimeElseOfNone()
        {
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame());
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That((TrueCollisionOf(f, AlphaParticle), TrueCollisionOf(f, AlphaPartner), TrueCollisionOf(f, BetaParticle)), Is.EqualTo((1, 1, 2)));
                Assert.That(TrueCollisionOf(f, AnotherAlpha), Is.EqualTo(0), "alpha's stream at a time the list does not hold: a collision the candidate does not list, of none");
                Assert.That(TrueCollisionOf(f, GammaParticle), Is.EqualTo(0), "a stream the list does not hold");
                Assert.That(TrueCollisionOf(f, BeamGasParticle), Is.EqualTo(0), "the background");
                Assert.That(TrueCollisionOf(f, AlphaAsAFloat), Is.EqualTo(1), $"within {FrameCollisions.SameTimeNs} ns: the same time, kept as a float");
                Assert.That(TrueCollisionOf(f, AlphaOffByAHundredth), Is.EqualTo(0), "a hundredth of a ns off: another time");
                Assert.That(TrueCollisionOf(f, MadeByBeta), Is.EqualTo(2), "what the simulation made: its generator's ancestor's");
                for (int i = 0; i < e.Particles.Count; i++)
                    Assert.That(f.CollisionOf(ItemKind.Particle, i), Is.GreaterThanOrEqualTo(0), $"particle {i}: of a collision shown or of none");
            }
        }

        [Test]
        public void EachCollisionIsAtItsListedTimeAndTheImpactIsTheBusiests()
        {
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame());
                FrameCollisions f = FrameCollisions.Of(e);
                IReadOnlyList<FrameCollisions.Collision> all = f.Collisions;
                Assert.That(all.Count, Is.EqualTo(4));
                Assert.That((all[0].Time, all[0].TimeFrom, all[0].HasVertex, all[0].Vertex), Is.EqualTo((AlphaTime, FrameCollisions.TimeSource.Listed, true, AlphaVertex)));
                Assert.That((all[1].Time, all[1].TimeFrom, all[1].Vertex), Is.EqualTo((BetaTime, FrameCollisions.TimeSource.Listed, BetaVertex)));
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(AlphaTime), "the listed time of the true collision matched to the busiest (6 hits)");
                Assert.That(f.ImpactPrimary, Is.EqualTo(AlphaParticle));
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex) && vertex.Equals(AlphaVertex), Is.True);
            }
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame(busierBeta: 4));
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(BetaTime), "beta's: the reconstruction's busiest now (7 hits), though alpha's comes first");
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex) && vertex.Equals(BetaVertex), Is.True);
            }
        }

        [Test]
        public void ACollisionListedWithoutAPrimaryIsAtItsTimeAndHasNoOtherCollisionsVertex()
        {
            // the reconstruction put its hits in one collision, whose links name the candidate's collision 1, listed at
            // 1100 ns; the event holds no primary of it, only an alpha 40 ns before (another collision of the stream) and a
            // crowd of hits long before
            var b = new EventBuilder();
            var keys = new List<ItemKey>();
            var statuses = new List<double>();
            void Generated(int status, Vec3 vertex, double time)
            {
                int id = statuses.Count;
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Intermediate, Vertex = vertex, Momentum = new Vec3(1, 0, 0), Time = time, Parent = -1 });
                keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                statuses.Add(status);
            }
            Generated(10001, new Vec3(0, 0, 7), 1060);
            Generated(2001, new Vec3(0, 5, -300), 1020);
            var hitKeys = new List<ItemKey>();
            var slots = new List<double>();
            for (int i = 0; i < 4; i++)
            {
                int hit = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Tracker", Id = i, Position = new Vec3(10 + i, 0, 0), Energy = 0.01, Time = 1101 + i, Particle = -1 });
                b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackerRawHitLinks", Id = i, From = new ItemRef(ItemKind.Hit, hit), To = ItemRef.None, Weight = OfAlpha });
                hitKeys.Add(new ItemKey(ItemKind.Hit, "Tracker", i));
                slots.Add(1);
            }
            for (int i = 0; i < 40; i++)
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Calo", Id = i, Position = new Vec3(100, 0, i), Energy = 0.01, Time = 900 + i, Particle = -1 });
            b.Header = new EventHeader
            {
                Source = "candidates.root", Entry = 34,
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() },
                    new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() },
                    new ValueColumn { Collection = "Info", Field = "list", Values = new double[] { 1, LaterAlphaTime, AlphaStream } },
                }),
            };
            using (new Scene())
            {
                Event e = Scene.Decoded(b.Build());
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That((f.Collisions[0].TrueCollision, f.Collisions[0].Time, f.Collisions[0].TimeFrom), Is.EqualTo((1, LaterAlphaTime, FrameCollisions.TimeSource.Listed)));
                Assert.That(f.Collisions[0].HasVertex, Is.False, "the alpha 40 ns before is another collision of the stream");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(LaterAlphaTime), "its listed time: not where the hits are densest, nor the other alpha's start");
                Assert.That(f.ImpactPrimary, Is.EqualTo(-1));
                Assert.That(InteractionPoint.TryFind(e, out _), Is.False, "no vertex of it is known: no other collision's stands for it");
                Assert.That(f.CollisionOf(ItemKind.Particle, 0), Is.EqualTo(0), "the other alpha is of none");
            }
        }

        [Test]
        public void AnEmptyListNamesNoCollisionAndLeavesTheImpactToTheDisplay()
        {
            using (new Scene())
            {
                // the list says none, and no link names a slot; the event holds primaries of collisions the candidate does not have
                Event e = Scene.Decoded(Frame(list: new double[] { 0 }, slotsInLinks: false));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Listed.Count, Is.Zero);
                Assert.That(f.OfCandidate, Is.True, "a list, though empty: the candidate's collisions, none");
                for (int i = 0; i < e.Particles.Count; i++) Assert.That(f.CollisionOf(ItemKind.Particle, i), Is.EqualTo(0), $"particle {i}");
                Assert.That(f.Collisions.Count, Is.EqualTo(4), "the reconstruction's");
                foreach (FrameCollisions.Collision c in f.Collisions) Assert.That(c.TrueCollision, Is.Zero, $"the reconstruction's collision {c.Number}: matched to none");
                Assert.That(f.Starts, Is.Empty, "no collision of the candidate starts: not the earliest primary of one it does not have (gamma's at 1000 ns)");
                Assert.That(f.ImpactStart, Is.EqualTo(-1));
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(1031), "the display's: the start of the 100 ns where the hits are densest");
                Assert.That(InteractionPoint.TryFind(e, out _), Is.False, "no vertex of another collision stands for it");
            }
        }

        [Test]
        public void OfSeveralListedCollisionsNoneIsTheImpactWhereNothingPrefersOne()
        {
            double[] two = { 2, AlphaTime, AlphaStream, BetaTime, BetaStream };
            // without a segmentation and with no hit named as either's: no rule of time picks the first
            using (new Scene(ListAlone()))
            {
                Event e = Scene.Decoded(Frame(list: two, slotsInLinks: false));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That((f.Starts.Count, f.Starts[0].CollisionHits, f.Starts[1].CollisionHits), Is.EqualTo((2, 0, 0)));
                Assert.That(f.ImpactStart, Is.EqualTo(-1), "alpha's starts first, and nothing else prefers it");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(1031), "the display's: where the hits are densest");
                Assert.That(InteractionPoint.TryFind(e, out _), Is.False, "neither's vertex stands for it");
            }
            // as many hits named as each's (nine): a tie, none
            using (new Scene(ListAlone()))
            {
                Event e = Scene.Decoded(Frame(list: two, busierBeta: 5));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That((f.Starts[0].CollisionHits, f.Starts[1].CollisionHits), Is.EqualTo((9, 9)));
                Assert.That(f.ImpactStart, Is.EqualTo(-1));
            }
            // one more of beta's: beta's
            using (new Scene(ListAlone()))
            {
                Event e = Scene.Decoded(Frame(list: two, busierBeta: 6));
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(BetaTime), "the true collision the file names the most hits of");
            }
            // one listed collision: its start, though nothing names a hit of it
            using (new Scene(ListAlone()))
            {
                Event e = Scene.Decoded(Frame(list: new double[] { 1, AlphaTime, AlphaStream }, slotsInLinks: false));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That((f.Starts.Count, f.ImpactStart), Is.EqualTo((1, 0)));
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(AlphaTime), "the only collision of the candidate");
                Assert.That(InteractionPoint.TryFind(e, out Vec3 vertex) && vertex.Equals(AlphaVertex), Is.True);
            }
        }

        // ---- the reconstruction's collisions ----

        [Test]
        public void HitsTheReconstructionDidNotScoreOrRejectedAreOfNoneAndItsCountsAreItsOwn()
        {
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame());
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That((f.TrueCollisionOfHit(NotScored), f.TrueCollisionOfHit(Rejected)), Is.EqualTo((1, 1)), "their links name alpha's collision");
                Assert.That(f.CollisionOf(ItemKind.Hit, NotScored), Is.EqualTo(0), "not scored: of none under the reconstruction's collisions");
                Assert.That(f.CollisionOf(ItemKind.Hit, Rejected), Is.EqualTo(0), "rejected: of none");
                Assert.That((f.Collisions[0].Hits, f.Collisions[1].Hits, f.Collisions[2].Hits, f.Collisions[3].Hits), Is.EqualTo((6, 3, 2, 2)), "the hits the reconstruction put in each, no more");
                Assert.That(f.Starts[0].CollisionHits, Is.EqualTo(9), "the hits the links name alpha's, scored or not");
            }
        }

        [Test]
        public void ACollisionIsMatchedToTheTrueOneItSharesTheMostHitsWithNoneOnATieAndTwoMayShareOne()
        {
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame());
                FrameCollisions f = FrameCollisions.Of(e);
                IReadOnlyList<FrameCollisions.Collision> all = f.Collisions;
                Assert.That((all[0].TrueCollision, all[1].TrueCollision, all[2].TrueCollision, all[3].TrueCollision), Is.EqualTo((1, 2, 1, 0)),
                    "1 and 3 both share the most hits with alpha's; 4 shares one with beta's and one with the later alpha's: none");
                Assert.That((all[0].Process, all[2].Process, all[3].Process), Is.EqualTo(("alpha", "alpha", "")));
                Assert.That((all[3].Time, all[3].TimeFrom), Is.EqualTo((1101.0, FrameCollisions.TimeSource.Hits)), "matched to none: its first hit");

                // what belongs to alpha's collision stays with each of the two; beta's is left out with either
                Assert.That(f.LeftOutUnder(1, ItemKind.Particle, AlphaParticle), Is.False);
                Assert.That(f.LeftOutUnder(3, ItemKind.Particle, AlphaParticle), Is.False);
                Assert.That(f.LeftOutUnder(1, ItemKind.Particle, BetaParticle), Is.True);
                Assert.That(f.LeftOutUnder(4, ItemKind.Particle, AlphaParticle), Is.True, "a collision matched to none: what is another's is left out");
                Assert.That(f.LeftOutUnder(2, ItemKind.Particle, GammaParticle), Is.False, "what is of none stays");
                Assert.That(f.LeftOutUnder(3, ItemKind.Hit, 0), Is.True, "a hit the reconstruction put in 1 is 1's");

                var filter = new EventFilter();
                filter.ChooseCollision(e, 3);
                Assert.That(filter.OfAnotherCollision(e, ItemKind.Particle, AlphaPartner), Is.False, "alpha's, as 3 is");
                Assert.That(filter.OfAnotherCollision(e, ItemKind.Particle, BetaParticle), Is.True);
                Assert.That(filter.OfAnotherCollision(e, ItemKind.Particle, AnotherAlpha), Is.False, "of none: it stays, as round 11 decided");
            }
        }

        [Test]
        public void AHitItsLinksShareIsTheOneTheFilesTruthGivesIt()
        {
            // the reconstruction's collision 1: two hits whose links name the candidate's collision 1 alone, two that name its
            // collision 2 alone, and one whose links name both; the file's per-hit truth numbers the two the other way round
            // (its 2 is the links' 1, as the hits whose links name one alone pair them)
            Event Shared(double truthOfShared, bool withTruth = true)
            {
                var b = new EventBuilder();
                var keys = new List<ItemKey>();
                var statuses = new List<double>();
                foreach ((int status, double time) in new[] { (10001, AlphaTime), (11001, BetaTime) })
                {
                    int id = statuses.Count;
                    b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Intermediate, Vertex = new Vec3(0, 0, id), Momentum = new Vec3(1, 0, 0), Time = time, Parent = -1 });
                    keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                    statuses.Add(status);
                }
                int[][] linksOf = { new[] { OfAlpha }, new[] { OfAlpha }, new[] { OfBeta }, new[] { OfBeta }, new[] { OfAlpha, OfBeta } };
                double[] truthOf = { 2, 2, 1, 1, truthOfShared };
                var hitKeys = new List<ItemKey>();
                var slots = new List<double>();
                for (int i = 0; i < linksOf.Length; i++)
                {
                    int hit = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Tracker", Id = i, Position = new Vec3(10 + i, 0, 0), Energy = 0.01, Time = 1031 + i, Particle = -1 });
                    foreach (int weight in linksOf[i])
                        b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackerRawHitLinks", Id = i, From = new ItemRef(ItemKind.Hit, hit), To = ItemRef.None, Weight = weight });
                    hitKeys.Add(new ItemKey(ItemKind.Hit, "Tracker", i));
                    slots.Add(1);
                }
                var columns = new List<ValueColumn>
                {
                    new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() },
                    new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = hitKeys.ToArray() },
                    new ValueColumn { Collection = "Info", Field = "list", Values = new double[] { 2, AlphaTime, AlphaStream, BetaTime, BetaStream } },
                };
                if (withTruth) columns.Add(new ValueColumn { Collection = "Truth", Field = "slot", Values = truthOf, Of = hitKeys.ToArray() });
                b.Header = new EventHeader { Source = "shared.root", Entry = 265, Values = new EventValues(columns) };
                return b.Build();
            }
            VerdictLayout layout = Layout();
            layout.TruthCollection = "Truth";
            layout.TruthSlotField = "slot";
            using (new Scene(layout))
            {
                FrameCollisions f = FrameCollisions.Of(Scene.Decoded(Shared(2)));
                Assert.That((f.TrueCollisionOfHit(4), f.SharedHits), Is.EqualTo((1, 0)), "the truth's 2: the links' 1");
                Assert.That((f.Collisions[0].TrueCollision, f.Collisions[0].SharedHits), Is.EqualTo((1, 0)), "three of alpha's hits to two of beta's: the shared hit breaks the tie");

                f = FrameCollisions.Of(Scene.Decoded(Shared(0)));
                Assert.That((f.TrueCollisionOfHit(4), f.SharedHits), Is.EqualTo((0, 1)), "the truth gives it none: shared, of none");
                Assert.That(f.Collisions[0].TrueCollision, Is.Zero, "two and two: a tie, none");

                f = FrameCollisions.Of(Scene.Decoded(Shared(2, withTruth: false)));
                Assert.That((f.TrueCollisionOfHit(4), f.SharedHits, f.Collisions[0].TrueCollision), Is.EqualTo((0, 1, 0)), "a file without its truth: shared");
            }
        }

        [Test]
        public void ASlotOfNoneLeavesAHitOfNoneAndSaysWhatMadeIt()
        {
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame());
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.TrueCollisionOfHit(SlotZero), Is.EqualTo(0), "slot 0: no collision of the candidate");
                Assert.That(f.TryOriginOfHit(SlotZero, out GeneratorStatusCode.Origin o), Is.True);
                Assert.That((o.Slot, o.Class, o.Code), Is.EqualTo((0, 1, 1)), "alpha's stream, of a collision the candidate does not list");
                Assert.That(f.CollisionOf(ItemKind.Hit, SlotZero), Is.EqualTo(1), "the reconstruction put it in its collision 1");
                Assert.That((f.TrueCollisionOfHit(TieFirst), f.TrueCollisionOfHit(TieSecond)), Is.EqualTo((2, 3)));
            }
        }

        [Test]
        public void ACollisionWithNothingTimedIsAtTheImpact()
        {
            // the reconstruction's collision 9: two hits with no time, which no link names, of no particle; worked out while
            // the impact was looked for
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame(untimedLink: 0));
                FrameCollisions f = FrameCollisions.Of(e);
                FrameCollisions.Collision untimed = f.Collisions[f.Collisions.Count - 1];
                Assert.That((untimed.Number, untimed.TrueCollision, untimed.Hits), Is.EqualTo((9, 0, 2)));
                Assert.That(f.Impact, Is.EqualTo(AlphaTime));
                Assert.That((untimed.Time, untimed.TimeFrom), Is.EqualTo((AlphaTime, FrameCollisions.TimeSource.Impact)), "at the impact, not at 0");
                Assert.That(untimed.Window(0), Is.EqualTo((AlphaTime - FrameCollisions.NarrowestNs / 2, AlphaTime + FrameCollisions.NarrowestNs / 2)));
            }
            // without a segmentation: a true collision gamma's slot 5 names, with no time and no particle of it; worked out after
            // the impact
            using (new Scene(ListAlone()))
            {
                Event e = Scene.Decoded(Frame(untimedLink: 5 * Slot + 12001));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Impact, Is.EqualTo(AlphaTime), "the true collision the links name the most hits of");
                FrameCollisions.Collision untimed = f.Collisions[f.Collisions.Count - 1];
                Assert.That((untimed.Number, untimed.Process, untimed.Hits), Is.EqualTo((5, "gamma", 2)));
                Assert.That((untimed.Time, untimed.TimeFrom), Is.EqualTo((AlphaTime, FrameCollisions.TimeSource.Impact)));
            }
        }

        // ---- without a list ----

        [Test]
        public void WithoutAListTheTimesAreThePrimariesAndAProcessTwoSlotsNameIsOfNone()
        {
            using (new Scene())
            {
                Event e = Scene.Decoded(Frame(list: new double[0]));
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Listed, Is.Null);
                Assert.That(f.OfCandidate, Is.True, "the links name slots: the candidate's collisions");
                // slots 1 and 3 both name alpha's process: its particles are of none, never left out with both
                Assert.That((f.CollisionOf(ItemKind.Particle, AlphaParticle), f.CollisionOf(ItemKind.Particle, AlphaAsAFloat)), Is.EqualTo((0, 0)));
                Assert.That(TrueCollisionOf(f, BetaParticle), Is.EqualTo(2), "beta's process: one slot alone names it");
                Assert.That((f.Collisions[0].TrueCollision, f.Collisions[0].HasVertex), Is.EqualTo((1, false)), "alpha's: no particle is known to be of it");
                Assert.That((f.Collisions[0].Time, f.Collisions[0].TimeFrom), Is.EqualTo((1031.0, FrameCollisions.TimeSource.Hits)));
                Assert.That((f.Collisions[1].Time, f.Collisions[1].TimeFrom), Is.EqualTo((BetaTime, FrameCollisions.TimeSource.Primaries)), "its own primaries' start");
                Assert.That(EventFilter.ImpactTime(e), Is.EqualTo(BetaTime), "the busiest's true collision has no start: the next busiest's");
                for (int i = 0; i < e.Particles.Count; i++)
                    Assert.That(f.CollisionOf(ItemKind.Particle, i), Is.GreaterThanOrEqualTo(0), $"particle {i}");
            }
        }

        [Test]
        public void TwoListedCollisionsOfOneStreamAreToldApartByTheirTimes()
        {
            // two collisions of alpha's stream, slots 1 and 2, its particles at 1030 and 1045 ns; no segmentation
            Event Twice(bool listed)
            {
                var b = new EventBuilder();
                var keys = new List<ItemKey>();
                var statuses = new List<double>();
                foreach (double time in new[] { AlphaTime, BetaTime })
                {
                    int id = statuses.Count;
                    b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Intermediate, Vertex = new Vec3(0, 0, id), Momentum = new Vec3(1, 0, 0), Time = time, Parent = -1 });
                    keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                    statuses.Add(10001);
                }
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = 2, Pdg = 22, Mass = 0, Status = ParticleStatus.Intermediate, Vertex = new Vec3(0, 5, -300), Momentum = new Vec3(0, 0, 1), Time = 1020, Parent = -1 });
                keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", 2));
                statuses.Add(2001);
                for (int i = 0; i < 2; i++)
                {
                    int hit = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Tracker", Id = i, Position = new Vec3(10 + i, 0, 0), Energy = 0.01, Time = 1031 + 15 * i, Particle = -1 });
                    b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackerRawHitLinks", Id = i, From = new ItemRef(ItemKind.Hit, hit), To = ItemRef.None, Weight = (i + 1) * Slot + 10001 });
                }
                var columns = new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() } };
                if (listed) columns.Add(new ValueColumn { Collection = "Info", Field = "list", Values = new double[] { 2, AlphaTime, AlphaStream, BetaTime, AlphaStream } });
                b.Header = new EventHeader { Source = "twice.root", Entry = 265, Values = new EventValues(columns) };
                return b.Build();
            }
            using (new Scene(ListAlone()))
            {
                FrameCollisions f = FrameCollisions.Of(Scene.Decoded(Twice(listed: false)));
                Assert.That(f.Collisions.Count, Is.EqualTo(2), "the two slots");
                Assert.That((f.CollisionOf(ItemKind.Hit, 0), f.CollisionOf(ItemKind.Hit, 1)), Is.EqualTo((1, 2)), "each hit as its link names it");
                Assert.That((f.CollisionOf(ItemKind.Particle, 0), f.CollisionOf(ItemKind.Particle, 1)), Is.EqualTo((0, 0)), "a process two slots name: of none");

                f = FrameCollisions.Of(Scene.Decoded(Twice(listed: true)));
                Assert.That((f.CollisionOf(ItemKind.Particle, 0), f.CollisionOf(ItemKind.Particle, 1)), Is.EqualTo((1, 2)), "with the list: each by its time");
                Assert.That((f.Collisions[0].Time, f.Collisions[1].Time), Is.EqualTo((AlphaTime, BetaTime)));
                Assert.That((f.Collisions[0].HasVertex, f.Collisions[1].Vertex), Is.EqualTo((true, new Vec3(0, 0, 1))));
            }
        }
    }
}
