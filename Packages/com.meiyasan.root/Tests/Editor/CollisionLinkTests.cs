using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// Which collision of a time frame an item belongs to, read from the file's links and from nothing else. A raw hit's
    /// link to what made it weighs the candidate's collision k × 1 000 000 + the generator status of the particle that made
    /// it: it names the candidate's collision k for the hit that stands for the raw hit, and that collision's process. A
    /// slot of 0 names no collision of the candidate (the background, or a collision the candidate does not list), and
    /// still says what made the hit; a weight that is a share, or no link at all, names none; links that name two
    /// collisions leave the hit of none (shared, and counted with each). The reconstruction's tracks, clusters and particles
    /// are of the collision a link's weight names for them, else, as a hit is, of the collision what the file links them to
    /// belongs to: of none when that is several, or none. A link of one item alone, or between two items of the
    /// reconstruction, is no truth link, and every copy of an event keeps it.
    /// </summary>
    public sealed class CollisionLinkTests
    {
        private static GeneratorStatusCode Scheme() => new GeneratorStatusCode
        {
            ClassStep = 1000, FirstClassAt = 10000, BandStep = 1000, SlotStep = 1000000,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "noise", "beam gas" },
        };

        // What a link weighs: the candidate's collision 1 by alpha, its collision 2 by beta, gamma's status alone (slot 0: a
        // collision the candidate does not list), a beam-gas particle's status alone (the background), and a share (an
        // ordinary association's).
        private const double AlphaLink = 1000000 + 10001, BetaLink = 2000000 + 11001, GammaLink = 12001, BeamGasLink = 2001, Share = 0.75;

        // Places in the event built below.
        private const int AlphaParticle = 0, BetaParticle = 1, GammaParticle = 2, BeamGasParticle = 3;
        private const int MadeOfAlphasTrack = 4, NamedBeta = 5, Unlinked = 6, MadeOfATie = 7, LinkedByAShare = 8;
        private const int Alpha0 = 0, Alpha1 = 1, Beta0 = 2, Shared = 3, BeamGas = 4, NoLink = 5, Gamma0 = 6, ShareOnly = 7, Beta1 = 8;
        private const int OfAlpha = 0, OfATie = 1, MostlyAlpha = 2, OfNothing = 3, OfBeta = 4;

        // A frame as a reader gives it:
        //   particles 0-3: the generator's final state of alpha, beta and gamma, and a beam-gas photon (statuses decoded
        //   with the scheme); 4-8: the reconstruction's, made of track 0; named beta's by a link's weight; with no link; made
        //   of tracks 0 and 4 (alpha's and beta's); linked to alpha's particle by a share
        //   hits: two of alpha's, one of beta's, one whose two links name alpha and beta, one of the beam gas, one with no
        //   link, one of gamma's, one whose link is a share, another of beta's: each link of one item alone (the raw hit's
        //   link to a simulated hit the file does not hold)
        //   tracks, made of hits (relations read as links): 0 of alpha's two, 1 of one of alpha's and one of beta's, 2 of
        //   alpha's two and one of beta's, 3 of none, 4 of beta's two
        // clusters: with four clusters made of hits, 0 of alpha's two, 1 of alpha's two and one of beta's, 2 of the hit whose
        // links name both, 3 of the beam gas's and one of alpha's
        private static Event Frame(bool clusters = false)
        {
            var b = new EventBuilder();
            var keys = new List<ItemKey>();
            var statuses = new List<double>();
            void Generated(int status, double time, Vec3 momentum)
            {
                int id = statuses.Count;
                b.Add(new Particle
                {
                    Stage = Stage.Generator, Collection = "MCParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Intermediate,
                    Vertex = new Vec3(0, 0, id), Momentum = momentum, Time = time, Parent = -1,
                });
                keys.Add(new ItemKey(ItemKind.Particle, "MCParticles", id));
                statuses.Add(status);
            }
            Generated(10001, 100, new Vec3(1, 0, 0));
            Generated(11001, 120, new Vec3(0, 1, 0));
            Generated(12001, 60, new Vec3(-1, 0, 0));
            Generated(2001, 90, new Vec3(0, 0, 1));
            for (int id = 0; id < 5; id++)
                b.Add(new Particle { Stage = Stage.Reconstruction, Collection = "ReconstructedParticles", Id = id, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 1, 0), Time = double.NaN, Parent = -1 });

            int linkId = 0;
            void Raw(int hit, double weight) =>
                b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackerRawHitLinks", Id = linkId++, From = new ItemRef(ItemKind.Hit, hit), To = ItemRef.None, Weight = weight });
            double[][] linksOfHit =
            {
                new[] { AlphaLink }, new[] { AlphaLink }, new[] { BetaLink }, new[] { AlphaLink, BetaLink }, new[] { BeamGasLink },
                new double[0], new[] { GammaLink }, new[] { Share }, new[] { BetaLink },
            };
            for (int i = 0; i < linksOfHit.Length; i++)
            {
                int hit = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = i, Position = new Vec3(10 + i, 0, 0), Energy = 1e-4, Time = 100 + i, Particle = -1 });
                foreach (double weight in linksOfHit[i]) Raw(hit, weight);
            }

            int[][] hitsOfTrack = { new[] { Alpha0, Alpha1 }, new[] { Alpha0, Beta0 }, new[] { Alpha0, Alpha1, Beta0 }, new int[0], new[] { Beta0, Beta1 } };
            int relationId = 0;
            for (int t = 0; t < hitsOfTrack.Length; t++)
            {
                int track = b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", Id = t, QOverP = 1, Theta = 1.2, Phi = 0.3, FirstPoint = -1, PointCount = 0 });
                foreach (int hit in hitsOfTrack[t])
                    b.Add(new Link { Stage = Stage.Reconstruction, Collection = "Tracks.measurements", Id = relationId++, From = new ItemRef(ItemKind.Track, track), To = new ItemRef(ItemKind.Hit, hit), Weight = 1 });
            }
            void MadeOf(int particle, int track) =>
                b.Add(new Link { Stage = Stage.Reconstruction, Collection = "ReconstructedParticles.tracks", Id = relationId++, From = new ItemRef(ItemKind.Particle, particle), To = new ItemRef(ItemKind.Track, track), Weight = 1 });
            if (clusters)
            {
                int[][] hitsOfCluster = { new[] { Alpha0, Alpha1 }, new[] { Alpha0, Alpha1, Beta0 }, new[] { Shared }, new[] { BeamGas, Alpha1 } };
                for (int c = 0; c < hitsOfCluster.Length; c++)
                {
                    int cluster = b.Add(new Cluster { Stage = Stage.Reconstruction, Collection = "Clusters", Id = c, Position = new Vec3(0, 50, c), Energy = 1, Time = 105, Size = hitsOfCluster[c].Length });
                    foreach (int hit in hitsOfCluster[c])
                        b.Add(new Link { Stage = Stage.Reconstruction, Collection = "Clusters.hits", Id = relationId++, From = new ItemRef(ItemKind.Cluster, cluster), To = new ItemRef(ItemKind.Hit, hit), Weight = 1 });
                }
            }
            MadeOf(MadeOfAlphasTrack, OfAlpha);
            MadeOf(MadeOfATie, OfAlpha);
            MadeOf(MadeOfATie, OfBeta);
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "ReconstructedParticleLinks", Id = 0, From = new ItemRef(ItemKind.Particle, BetaParticle), To = new ItemRef(ItemKind.Particle, NamedBeta), Weight = BetaLink });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "ReconstructedParticleLinks", Id = 1, From = new ItemRef(ItemKind.Particle, AlphaParticle), To = new ItemRef(ItemKind.Particle, LinkedByAShare), Weight = 0.8 });

            b.Header = new EventHeader
            {
                Source = "frame.root", Entry = 3,
                Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = statuses.ToArray(), Of = keys.ToArray() } }),
            };
            return b.Build();
        }

        // The scene's scheme set for a test, without a layout (no segmentation), and given back after.
        private sealed class Scene : IDisposable
        {
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;

            public Scene(bool withScheme = true)
            {
                Verdict.Layout = null;
                Truth.Code = withScheme ? Scheme() : null;
            }

            public void Dispose()
            {
                Verdict.Layout = layout;
                Truth.Code = code;
            }
        }

        private static int[] HitCollisions(FrameCollisions f, Event e)
        {
            var of = new int[e.Hits.Count];
            for (int i = 0; i < of.Length; i++) of[i] = f.CollisionOf(ItemKind.Hit, i);
            return of;
        }

        // ---- hits ----

        [Test]
        public void AParticleAndWhatItMadeAreOneWhenATrackOrAHitIsJudged()
        {
            var b = new EventBuilder();
            int pion = b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = 0, Pdg = -211, Charge = -1, Status = ParticleStatus.Primary, Parent = -1 });
            int delta = b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = 1, Pdg = 11, Charge = -1, Status = ParticleStatus.Secondary, Parent = pion });
            int ofDelta = b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = 2, Pdg = 22, Charge = 0, Status = ParticleStatus.Secondary, Parent = delta });
            int other = b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = 3, Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Parent = -1 });
            ParticleTable particles = b.Build().Particles;
            Assert.AreEqual(1, RecoQuality.Families(new HashSet<int> { pion, delta }, particles), "a delta electron the pion knocked out: the pion's track");
            Assert.AreEqual(1, RecoQuality.Families(new HashSet<int> { pion, ofDelta }, particles), "what its delta made, too");
            Assert.AreEqual(2, RecoQuality.Families(new HashSet<int> { pion, other }, particles), "two pions: ambiguous");
            Assert.AreEqual(2, RecoQuality.Families(new HashSet<int> { delta, other }, particles));
            Assert.AreEqual(2, RecoQuality.Families(new HashSet<int> { pion, delta, other }, particles));
            Assert.AreEqual(1, RecoQuality.Families(new HashSet<int> { -1, -1 }, particles));
        }

        [Test]
        public void AHitIsOfTheCollisionItsLinksWeightNamesAndOfNoneWhereTheFileSaysNone()
        {
            using (new Scene())
            {
                Event e = Frame();
                FrameCollisions f = FrameCollisions.Of(e);
                IReadOnlyList<FrameCollisions.Collision> all = f.Collisions;
                Assert.That(all.Count, Is.EqualTo(2), "the candidate's two collisions the links name; gamma's status alone (slot 0) names none of the candidate's");
                Assert.That((all[0].TrueCollision, all[0].Process), Is.EqualTo((1, "alpha")), "the candidate's collision 1");
                Assert.That((all[1].TrueCollision, all[1].Process), Is.EqualTo((2, "beta")), "its collision 2");

                int[] of = HitCollisions(f, e);
                Assert.That((of[Alpha0], of[Alpha1], of[Beta0], of[Beta1]), Is.EqualTo((1, 1, 2, 2)));
                Assert.That(of[Gamma0], Is.EqualTo(0), "slot 0: of no collision of the candidate");
                Assert.That(of[Shared], Is.EqualTo(0), "its links name two collisions: of none");
                Assert.That(of[BeamGas], Is.EqualTo(0), "a status of the background names none");
                Assert.That(of[NoLink], Is.EqualTo(0), "no link: the file says nothing of it");
                Assert.That(of[ShareOnly], Is.EqualTo(0), "a weight that is a share names none");
                Assert.That(f.SharedHits, Is.EqualTo(1));
                Assert.That((f.TrueCollisionOfHit(Alpha0), f.TrueCollisionOfHit(Gamma0), f.TrueCollisionOfHit(Shared)), Is.EqualTo((1, 0, 0)));
                Assert.That((all[0].Hits, all[1].Hits), Is.EqualTo((2, 2)));
                Assert.That((all[0].SharedHits, all[1].SharedHits), Is.EqualTo((1, 1)), "the hit whose links name both: shared, counted with each");
            }
        }

        [Test]
        public void AHitsLinksSayWhatMadeItTheCandidatesCollisionAndTheStream()
        {
            using (new Scene())
            {
                Event e = Frame();
                FrameCollisions f = FrameCollisions.Of(e);
                (int Slot, int Class, int Band, int Code) Origin(int hit)
                {
                    Assert.That(f.TryOriginOfHit(hit, out GeneratorStatusCode.Origin o), Is.True, $"hit {hit}");
                    return (o.Slot, o.Class, o.Band, o.Code);
                }
                Assert.That(Origin(Alpha0), Is.EqualTo((1, 1, 0, 1)), "the candidate's collision 1, alpha's class, code 1");
                Assert.That(Origin(Beta1), Is.EqualTo((2, 2, 0, 1)));
                Assert.That(Origin(Gamma0), Is.EqualTo((0, 3, 0, 1)), "slot 0, no collision of the candidate: gamma's stream alone, for the display's categories");
                Assert.That(Origin(BeamGas), Is.EqualTo((0, 0, 2, 1)), "the background's second band: no collision of the candidate, a stream");
                Assert.That(f.TryOriginOfHit(Shared, out _), Is.False, "its links say two things");
                Assert.That(f.TryOriginOfHit(NoLink, out _), Is.False, "the file says nothing of it");
                Assert.That(f.TryOriginOfHit(ShareOnly, out _), Is.False, "a share says nothing of what made it");
            }
        }

        [Test]
        public void AParticleIsOfTheCollisionWhoseProcessItsStatusNames()
        {
            using (new Scene())
            {
                Event e = Frame();
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.CollisionOf(ItemKind.Particle, AlphaParticle), Is.EqualTo(1));
                Assert.That(f.CollisionOf(ItemKind.Particle, BetaParticle), Is.EqualTo(2));
                Assert.That(f.CollisionOf(ItemKind.Particle, GammaParticle), Is.EqualTo(0), "gamma's process: no slot names it, of none");
                Assert.That(f.CollisionOf(ItemKind.Particle, BeamGasParticle), Is.EqualTo(0), "the background is of none");
                Assert.That((f.Collisions[0].Time, f.Collisions[1].Time), Is.EqualTo((100.0, 120.0)), "each one's time is its own particles'");
            }
        }

        [Test]
        public void WithoutASchemeTheWeightsNameNothing()
        {
            using (new Scene(withScheme: false))
            {
                Event e = Frame();
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Collisions, Is.Empty);
                Assert.That(HitCollisions(f, e), Has.All.EqualTo(0));
                Assert.That(f.SharedHits, Is.Zero);
            }
        }

        // ---- the reconstruction's tracks, clusters and particles ----

        [Test]
        public void ATrackIsOfTheCollisionItsHitsAreOfAndOfNoneWhenTheyAreOfSeveral()
        {
            using (new Scene())
            {
                Event e = Frame();
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.CollisionOf(ItemKind.Track, OfAlpha), Is.EqualTo(1), "both its hits alpha's");
                Assert.That(f.CollisionOf(ItemKind.Track, OfATie), Is.EqualTo(0), "one hit of each: none");
                Assert.That(f.CollisionOf(ItemKind.Track, MostlyAlpha), Is.EqualTo(0), "two of alpha's hits and one of beta's: of several, none (no vote)");
                Assert.That(f.CollisionOf(ItemKind.Track, OfNothing), Is.EqualTo(0), "made of nothing the file names");
                Assert.That(f.CollisionOf(ItemKind.Track, OfBeta), Is.EqualTo(2));
            }
        }

        [Test]
        public void AClusterIsOfTheCollisionItsHitsAreOfAndOfNoneWhenTheyAreOfSeveral()
        {
            // clusters made of the frame's hits (relations read as links): of alpha's two; of alpha's two and beta's; of a hit
            // whose links name both; of the beam gas's and one of alpha's (what is of none does not count)
            using (new Scene())
            {
                Event e = Frame(clusters: true);
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.Collisions.Count, Is.EqualTo(2));
                Assert.That(f.CollisionOf(ItemKind.Cluster, 0), Is.EqualTo(1), "both its hits alpha's");
                Assert.That(f.CollisionOf(ItemKind.Cluster, 1), Is.EqualTo(0), "two of alpha's and one of beta's: of several, none (no vote)");
                Assert.That(f.CollisionOf(ItemKind.Cluster, 2), Is.EqualTo(0), "a shared hit is of none");
                Assert.That(f.CollisionOf(ItemKind.Cluster, 3), Is.EqualTo(1), "the beam gas's hit is of none: alpha's alone");
            }
        }

        [Test]
        public void AReconstructedParticleIsOfTheCollisionItsLinksNameOrWhatItIsMadeOfAndElseOfNone()
        {
            using (new Scene())
            {
                Event e = Frame();
                FrameCollisions f = FrameCollisions.Of(e);
                Assert.That(f.CollisionOf(ItemKind.Particle, MadeOfAlphasTrack), Is.EqualTo(1), "through its track, to that track's hits");
                Assert.That(f.CollisionOf(ItemKind.Particle, NamedBeta), Is.EqualTo(2), "a link's weight names its collision");
                Assert.That(f.CollisionOf(ItemKind.Particle, Unlinked), Is.EqualTo(0), "no link: no collision, and no guess");
                Assert.That(f.CollisionOf(ItemKind.Particle, MadeOfATie), Is.EqualTo(0), "a track of alpha's and one of beta's: none");
                Assert.That(f.CollisionOf(ItemKind.Particle, LinkedByAShare), Is.EqualTo(1), "linked to alpha's particle by an ordinary association");
            }
        }

        // ---- the links themselves ----

        [Test]
        public void ALinkOfOneItemOrOfTwoOfTheReconstructionIsNoTruthLink()
        {
            Event e = Frame();
            LinkTable l = e.Links;
            int oneEnded = 0, relations = 0, truth = 0;
            for (int k = 0; k < l.Count; k++)
            {
                bool isTruth = TruthLinks.IsTruthLink(e, k);
                string collection = e.CollectionName(ItemKind.Link, k);
                if (!l.To[k].IsValid)
                {
                    oneEnded++;
                    Assert.That(isTruth, Is.False, collection);
                }
                else if (collection.Contains("."))
                {
                    relations++;
                    Assert.That(isTruth, Is.False, collection);
                }
                else
                {
                    truth++;
                    Assert.That(isTruth, Is.True, collection);
                }
            }
            Assert.That((oneEnded, relations, truth), Is.EqualTo((9, 12, 2)));
            Assert.That(TruthLinks.Of(e, new ItemRef(ItemKind.Track, OfAlpha)), Is.Empty, "what a track is made of is no truth of it");
            Assert.That(TruthLinks.Of(e, new ItemRef(ItemKind.Hit, Alpha0)), Is.Empty, "nor a link to what the file does not hold");
            Assert.That(TruthLinks.IndicesOf(e, new ItemRef(ItemKind.Particle, NamedBeta), ItemKind.Particle), Is.EquivalentTo(new[] { BetaParticle }));
            Assert.That((TruthLinks.Matched(e, ItemKind.Track), TruthLinks.Matched(e, ItemKind.Hit)), Is.EqualTo((0, 0)));
        }

        [Test]
        public void EachItemsTruthLinksAreFoundOnceForTheEventAsAScanOfItsLinksFindsThem()
        {
            // what one pass over the links finds for each item: the links a scan of them all finds, in their order
            Event e = Frame(clusters: true);
            LinkTable l = e.Links;
            foreach (ItemKind kind in new[] { ItemKind.Particle, ItemKind.Hit, ItemKind.Track, ItemKind.Cluster })
                for (int i = 0; i < e.Count(kind); i++)
                {
                    var item = new ItemRef(kind, i);
                    var scanned = new List<int>();
                    for (int k = 0; k < l.Count; k++)
                        if (TruthLinks.IsTruthLink(e, k) && (l.From[k].Equals(item) || l.To[k].Equals(item))) scanned.Add(k);
                    Assert.That(TruthLinks.LinksOf(e, item).ToArray(), Is.EqualTo(scanned.ToArray()), $"{kind} {i}");
                    Assert.That(TruthLinks.Of(e, item).Count, Is.EqualTo(scanned.Count), $"{kind} {i}");
                }
            Assert.That(TruthLinks.Matched(e, ItemKind.Particle), Is.EqualTo(4), "the two generator particles and the two of the reconstruction the two truth links pair");
            Assert.That(TruthLinks.LinksOf(e, ItemRef.None).Length, Is.Zero);
            Assert.That(TruthLinks.LinksOf(e, new ItemRef(ItemKind.Particle, e.Particles.Count + 5)).Length, Is.Zero, "an item the event does not hold");
        }

        [Test]
        public void EveryCopyOfAnEventKeepsALinkOfOneItem()
        {
            using (new Scene())
            {
                Event e = Frame();
                int OneEnded(Event of)
                {
                    int n = 0;
                    for (int k = 0; k < of.Links.Count; k++)
                        if (of.Links.From[k].IsValid && !of.Links.To[k].IsValid) n++;
                    return n;
                }
                int[] expected = HitCollisions(FrameCollisions.Of(e), e);

                // written and read back
                var stream = new MemoryStream();
                EventIO.Write(stream, new[] { e });
                stream.Position = 0;
                Event read = EventIO.Read(stream)[0];
                Assert.That(read.Links.Count, Is.EqualTo(e.Links.Count));
                for (int k = 0; k < e.Links.Count; k++)
                    Assert.That((read.Links.From[k], read.Links.To[k], read.Links.Weight[k]), Is.EqualTo((e.Links.From[k], e.Links.To[k], e.Links.Weight[k])), $"link {k}");
                Assert.That(HitCollisions(FrameCollisions.Of(read), read), Is.EqualTo(expected), "the weights still name the hits' collisions");

                // with paths drawn
                Event filled = Paths.Fill(e, null, out _);
                Assert.That(OneEnded(filled), Is.EqualTo(9));
                Assert.That(HitCollisions(FrameCollisions.Of(filled), filled), Is.EqualTo(expected));

                // with a stage alone: the links to the generator's particles go with them, the others stay
                Event reconstruction = EventMerge.StageOnly(e, Stage.Reconstruction);
                Assert.That(OneEnded(reconstruction), Is.EqualTo(9));
                Assert.That(reconstruction.Links.Count, Is.EqualTo(e.Links.Count - 2));

                // two events made one: the second's links of one item follow its hits
                Event both = EventMerge.Combine(e, e, e.Header);
                Assert.That(OneEnded(both), Is.EqualTo(18));
                int last = both.Links.Count - 1;
                while (both.Links.To[last].IsValid) last--;
                Assert.That(both.Links.From[last], Is.EqualTo(new ItemRef(ItemKind.Hit, e.Hits.Count + Beta1)), "the second's last raw hit link, moved with its hit");
                Assert.That(both.Links.Weight[last], Is.EqualTo(BetaLink));
            }
        }
    }
}
