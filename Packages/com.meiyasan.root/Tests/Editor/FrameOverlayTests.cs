using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The candidates of a time frame laid over one another (<see cref="FrameOverlay"/>): an event's frame and candidate
    /// from its number; the frame's kept candidates made one event, each item keeping its candidate and its index there, each
    /// hit its own candidate's slot; an item several candidates hold drawn once, the lit candidate's copy; the candidates
    /// the classifier rejected left out of the overlay, the cursor and the player's stepping; the player stepping frame by
    /// frame; the cursors greying what they leave out of the light, and with no candidate lit each one's reconstruction in
    /// its colour; an overlay shown whole, neither judged nor chosen among; the collisions predicted held against those
    /// found; the overlay made again when its candidates are.
    /// </summary>
    public sealed class FrameOverlayTests
    {
        private const string File = "frames.root";

        private static VerdictLayout Layout(int perFrame = 1000) => new VerdictLayout
        {
            Classifier = "GNN", ClassCollection = "Label", ClassField = "weights[0]", ProbabilityField = "weights[1]",
            ClassNames = new[] { "dis", "dvcs" }, FakeField = "weights[2]", MultiplicityField = "weights[3]", MultiplicityOrMore = 4,
            AcceptedField = "weights[4]", SlotOrMore = 3, CandidatesPerFrame = perFrame,
            SegmentationCollection = "Segmentation", SlotField = "slot",
        };

        // Local indices in each candidate built below.
        private const int OwnParticle = 0, SharedParticle = 1;
        private const int OwnHit = 0, RejectedHit = 1, UnscoredHit = 2, SharedHit = 3, SimulatedHit = 4;
        private const int OwnTrack = 0, SharedTrack = 1;
        private const int OwnCluster = 0, SharedCluster = 1;

        // A candidate of a frame, as an event builder writes one: a primary of its own and a photon every candidate of the
        // frame holds (each with a path of two points); reconstructed hits of its own (put in collision 1, rejected, not
        // scored), one every candidate holds (in collision 1 or 2 by the candidate), and a simulated hit of the photon at a
        // place of its own; a track of its own and one every candidate holds (with two points); a cluster of each kind; each
        // track linked to its hit. The label: class, P(class), P(fake), collisions predicted, accepted.
        private static Event Candidate(long frame, int candidate, bool accepted = true, int predicted = 2, string source = File, long run = 1)
        {
            double c = candidate;
            var b = new EventBuilder();
            int own = b.Add(new Particle
            {
                Stage = Stage.Generator, Collection = "MCParticles", Id = 0, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Primary,
                Vertex = new Vec3(0, 0, c), Momentum = new Vec3(1, c, 0), Time = 10 * c, Parent = -1,
            });
            int shared = b.Add(new Particle
            {
                Stage = Stage.Generator, Collection = "MCParticles", Id = 1, Pdg = 22, Charge = 0, Mass = 0, Status = ParticleStatus.Primary,
                Vertex = new Vec3(0, 0, -1), Momentum = new Vec3(0, 1, 1), Time = 5, Parent = -1,
            });
            foreach (int particle in new[] { own, shared })
                for (int k = 0; k < 2; k++)
                    b.Add(new TrackPoint { Stage = Stage.Generator, Collection = "MCParticles", Position = new Vec3(10 * k, particle, c), Time = 5 + k, PathLength = 10 * k, Owner = new ItemRef(ItemKind.Particle, particle) });
            var keys = new List<ItemKey>();
            var slots = new List<double>();
            void Reconstructed(int id, Vec3 at, double time, int slot)
            {
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = id, Position = at, Energy = 1e-3, Time = time, Particle = -1 });
                if (slot < 0) return;
                keys.Add(new ItemKey(ItemKind.Hit, "TrackerHits", id));
                slots.Add(slot);
            }
            Reconstructed(0, new Vec3(100 + c, 0, 0), 20 + c, 1);
            Reconstructed(1, new Vec3(0, 100 + c, 0), 21 + c, 0);
            Reconstructed(2, new Vec3(0, 0, 100 + c), 22 + c, -1);
            Reconstructed(3, new Vec3(50, 50, 50), 7, 1 + candidate % 2);
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 0, Position = new Vec3(60 + c, 60, 60), Energy = 1e-4, Time = 6, Particle = shared });
            int ownTrack = b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", Id = 0, QOverP = 1, Theta = 1 + 0.1 * c, Phi = 0.3, FirstPoint = -1 });
            int sharedTrack = b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", Id = 1, QOverP = -1, Theta = 2, Phi = -0.3, FirstPoint = -1 });
            for (int k = 0; k < 2; k++)
                b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Tracks", Position = new Vec3(5 * k, 5, 5), Time = 7 + k, PathLength = 5 * k, Owner = new ItemRef(ItemKind.Track, sharedTrack) });
            b.Add(new Cluster { Stage = Stage.Reconstruction, Collection = "Clusters", Id = 0, Position = new Vec3(200 + c, 0, 0), Energy = 1, Time = 20 + c, Size = 1 });
            b.Add(new Cluster { Stage = Stage.Reconstruction, Collection = "Clusters", Id = 1, Position = new Vec3(300, 0, 0), Energy = 2, Time = 8, Size = 1 });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "Tracks.measurements", Id = 0, From = new ItemRef(ItemKind.Track, ownTrack), To = new ItemRef(ItemKind.Hit, OwnHit), Weight = 1 });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "Tracks.measurements", Id = 1, From = new ItemRef(ItemKind.Track, sharedTrack), To = new ItemRef(ItemKind.Hit, SharedHit), Weight = 1 });
            b.Header = new EventHeader
            {
                Source = source, Run = run, Entry = 100 * frame + candidate, Number = frame * 1000 + candidate,
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "Label", Field = "weights", Values = new[] { 1, 0.9, 0.05, predicted, accepted ? 1 : 0 } },
                    new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = keys.ToArray() },
                }),
            };
            return b.Build();
        }

        // The session, the scene's layout, the lists as one, no shuffle, nothing highlighted and the stages told apart; all given back.
        private sealed class Scene : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            private readonly Func<Event, Event, bool> sameList = EventPlayer.SameList;
            private readonly Func<Event, bool> shuffleAmong = EventPlayer.ShuffleAmong;
            private readonly bool shuffle = EventPlayer.Shuffle, stages = StageColours.On;

            public Scene()
            {
                Verdict.Layout = Layout();
                Truth.Code = null;
                EventPlayer.SameList = null;
                EventPlayer.ShuffleAmong = null;
                EventPlayer.Shuffle = false;
                StageColours.On = true;
            }

            // Kept, in this order.
            public static void Keep(params Event[] events)
            {
                foreach (Event e in events) EventPlayer.Add(e);
            }

            public void Dispose()
            {
                FrameOverlay.On = false;
                StageColours.On = stages;
                EventPlayer.Shuffle = shuffle;
                EventPlayer.ShuffleAmong = shuffleAmong;
                EventPlayer.SameList = sameList;
                Truth.Code = code;
                Verdict.Layout = layout;
                session.Dispose();
            }
        }

        // The first index of each candidate's items of a kind in the overlay.
        private static int[] Offsets(FrameOverlay o, ItemKind kind)
        {
            var at = new int[o.Candidates.Count + 1];
            for (int c = 0; c < o.Candidates.Count; c++) at[c + 1] = at[c] + o.Candidates[c].Count(kind);
            return at;
        }

        [Test]
        public void AnEventsFrameAndCandidateComeFromItsNumberByTheLayoutsStep()
        {
            using (new Scene())
            {
                Event e = Candidate(12, 3);
                Assert.IsTrue(FrameOverlay.TryFrameOf(e, out long frame, out int candidate));
                Assert.AreEqual((12L, 3), (frame, candidate));
                Assert.IsTrue(FrameOverlay.SameFrame(e, Candidate(12, 7)));
                Assert.IsFalse(FrameOverlay.SameFrame(e, Candidate(13, 3)), "another frame");
                Assert.IsFalse(FrameOverlay.SameFrame(e, Candidate(12, 7, source: "other.root")), "another file: another frame");
                Assert.IsFalse(FrameOverlay.SameFrame(e, Candidate(12, 7, run: 2)), "another run");

                // a plain reconstruction's event is numbered too, but no classifier labelled it: not a candidate
                var plain = new EventBuilder();
                plain.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                plain.Header = new EventHeader { Source = File, Run = 1, Entry = 4, Number = 4 };
                Event unlabelled = plain.Build();
                Assert.IsFalse(FrameOverlay.TryFrameOf(unlabelled, out _, out _), "an event without the classifier's label");
                Assert.IsFalse(FrameOverlay.SameFrame(unlabelled, Candidate(0, 4)), "nor of a frame with candidates");

                Verdict.Layout = Layout(0);
                Assert.IsFalse(FrameOverlay.TryFrameOf(e, out _, out _), "a layout whose events are not candidates");
                Verdict.Layout = null;
                Assert.IsFalse(FrameOverlay.TryFrameOf(e, out _, out _), "no layout");
            }
        }

        [Test]
        public void AFramesCandidatesAreOneEventEachItemKeepingItsCandidateAndIndex()
        {
            using (new Scene())
            {
                Event c0 = Candidate(12, 0), c1 = Candidate(12, 1), c3 = Candidate(12, 3), alone = Candidate(13, 0);
                Scene.Keep(c1, alone, c3, c0);
                FrameOverlay o = FrameOverlay.For(c1);
                Assert.IsNotNull(o);
                CollectionAssert.AreEqual(new[] { c0, c1, c3 }, o.Candidates, "by their number");
                Assert.AreEqual(12, o.Frame);
                Assert.AreEqual((0, 1, 3), (o.CandidateNumber(0), o.CandidateNumber(1), o.CandidateNumber(2)));
                Event m = o.Merged;
                Assert.AreEqual(12000, m.Header.Number);
                Assert.AreEqual(File, m.Header.Source);
                Assert.IsNull(m.Header.Values, "the candidates' numbers key their hits by ids that collide: none");
                Assert.AreSame(o, FrameOverlay.Of(m));
                Assert.IsTrue(FrameOverlay.IsOverlay(m) && !FrameOverlay.IsOverlay(c0));
                Assert.IsFalse(FrameOverlay.TryFrameOf(m, out _, out _), "an overlay is no candidate");
                Assert.AreSame(o, FrameOverlay.For(c3), "made once for the same candidates");

                foreach (ItemKind kind in new[] { ItemKind.Particle, ItemKind.TrackPoint, ItemKind.Hit, ItemKind.Cluster, ItemKind.Track, ItemKind.Link })
                {
                    int[] at = Offsets(o, kind);
                    Assert.AreEqual(at[3], m.Count(kind), kind + ": every item of every candidate");
                    for (int c = 0; c < 3; c++)
                        for (int i = 0; i < o.Candidates[c].Count(kind); i++)
                        {
                            Assert.AreEqual(c, o.CandidateOf(kind, at[c] + i), $"{kind} {i} of candidate {c}");
                            Assert.AreEqual(i, o.LocalIndex(kind, at[c] + i), $"{kind} {i} of candidate {c}");
                        }
                    Assert.AreEqual(-1, o.CandidateOf(kind, at[3]), "past the last");
                }

                // what refers to an item still refers to it
                int[] particles = Offsets(o, ItemKind.Particle), hits = Offsets(o, ItemKind.Hit), points = Offsets(o, ItemKind.TrackPoint), tracks = Offsets(o, ItemKind.Track);
                int[] links = Offsets(o, ItemKind.Link);
                for (int c = 0; c < 3; c++)
                {
                    Event one = o.Candidates[c];
                    Assert.AreEqual(particles[c] + SharedParticle, m.Hits.Particle[hits[c] + SimulatedHit], "a hit's particle");
                    Assert.AreEqual(one.Hits.Position[SharedHit], m.Hits.Position[hits[c] + SharedHit]);
                    for (int k = 0; k < one.TrackPoints.Count; k++)
                    {
                        ItemRef owner = one.TrackPoints.Owner[k];
                        int moved = owner.Kind == ItemKind.Particle ? particles[c] : tracks[c];
                        Assert.AreEqual(new ItemRef(owner.Kind, owner.Index + moved), m.TrackPoints.Owner[points[c] + k], $"point {k} of candidate {c}");
                    }
                    Assert.AreEqual(new ItemRef(ItemKind.Track, tracks[c] + SharedTrack), m.Links.From[links[c] + 1]);
                    Assert.AreEqual(new ItemRef(ItemKind.Hit, hits[c] + SharedHit), m.Links.To[links[c] + 1]);
                }

                Assert.IsNull(FrameOverlay.For(alone), "alone in its frame");
                Assert.IsNull(FrameOverlay.For(Candidate(12, 5)), "not kept");
            }
        }

        [Test]
        public void TheOverlaysVerdictGivesEachHitItsOwnCandidatesSlot()
        {
            using (new Scene())
            {
                Event c0 = Candidate(12, 0), c1 = Candidate(12, 1);
                Scene.Keep(c0, c1);
                FrameOverlay o = FrameOverlay.For(c0);
                Event m = o.Merged;
                Verdict v = Verdict.Of(m);
                Assert.IsNotNull(v);
                Assert.IsTrue(v.HasSegmentation);
                Assert.AreEqual("GNN", v.By);
                int[] hits = Offsets(o, ItemKind.Hit);
                for (int c = 0; c < 2; c++)
                {
                    Event one = o.Candidates[c];
                    Verdict own = Verdict.Of(one);
                    for (int i = 0; i < one.Hits.Count; i++)
                        Assert.AreEqual(own.SlotOf(one, i), v.SlotOf(m, hits[c] + i), $"hit {i} of candidate {c}");
                }
                Assert.AreEqual((1, 2), (v.SlotOf(m, hits[0] + SharedHit), v.SlotOf(m, hits[1] + SharedHit)), "the hit both hold: each copy its own candidate's slot");
                Assert.AreEqual(-1, v.SlotOf(c0, OwnHit), "the slots are the overlay's, by its indices");

                Assert.That(FrameCollisions.Of(m).Collisions, Is.Empty, "no collisions of its own: each candidate's are its own");
                Assert.IsNull(SegmentationQuality.Of(m), "not judged");
                Assert.AreEqual(SegmentationColouring.Collisions, StageColours.SegmentationOf(m, Stage.Reconstruction, SegmentationColouring.RightOrWrong));
                Assert.That(FrameCollisions.Of(c1).Collisions.Count, Is.EqualTo(2), "a candidate's own");
            }
        }

        [Test]
        public void AnItemSeveralCandidatesHoldIsDrawnOnceTheLitCandidatesCopy()
        {
            using (new Scene())
            {
                Event c0 = Candidate(12, 0), c1 = Candidate(12, 1), c2 = Candidate(12, 2);
                Scene.Keep(c0, c1, c2);
                FrameOverlay o = FrameOverlay.For(c0);
                Event m = o.Merged;
                EventFilter f = EventFilter.Current;
                Assert.IsFalse(f.IsOpenFor(m), "an overlay asks the filter for every item");
                int[] particles = Offsets(o, ItemKind.Particle), hits = Offsets(o, ItemKind.Hit), tracks = Offsets(o, ItemKind.Track);
                int[] clusters = Offsets(o, ItemKind.Cluster), points = Offsets(o, ItemKind.TrackPoint);

                void Drawn(int by, string said)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        string of = $"{said}, candidate {c}";
                        Assert.AreEqual(c == by, f.PassesParticle(m, particles[c] + SharedParticle), of + ": the photon");
                        Assert.AreEqual(c == by, f.PassesHit(m, hits[c] + SharedHit), of + ": the hit");
                        Assert.AreEqual(c == by, f.PassesTrack(m, tracks[c] + SharedTrack), of + ": the track");
                        Assert.AreEqual(c == by, f.PassesCluster(m, clusters[c] + SharedCluster), of + ": the cluster");
                        Assert.AreEqual(c == by, o.Shows(ItemKind.TrackPoint, points[c] + 4) && o.Shows(ItemKind.TrackPoint, points[c] + 5), of + ": the track's points with it");
                        Assert.AreEqual(c == by, o.Shows(ItemKind.TrackPoint, points[c] + 2), of + ": the photon's path with it");
                        Assert.AreEqual(c == by, f.Passes(m, new ItemRef(ItemKind.Track, tracks[c] + SharedTrack), Stage.Reconstruction), of + ": its path");
                        Assert.IsTrue(f.PassesParticle(m, particles[c] + OwnParticle) && f.PassesHit(m, hits[c] + OwnHit), of + ": its own");
                        Assert.IsTrue(f.PassesTrack(m, tracks[c] + OwnTrack) && f.PassesCluster(m, clusters[c] + OwnCluster), of + ": its own");
                        Assert.IsTrue(f.PassesHit(m, hits[c] + SimulatedHit), of + ": a hit of its own, whatever copy of its particle is drawn");
                    }
                }
                Drawn(0, "all: the first candidate's copy");
                FrameOverlay.LightCandidate(m, 1);
                Assert.AreEqual(1, FrameOverlay.LitCandidate);
                Drawn(1, "the second lit: its copy");
                FrameOverlay.LightCandidate(m, -1);
                Drawn(0, "all again");
            }
        }

        // Shows the next round of the player in turn, as at an event's end.
        private static bool NextRound() =>
            (bool)typeof(EventPlayer).GetMethod("NextRound", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);

        [Test]
        public void RejectedCandidatesHiddenLeaveTheOverlayTheCursorTheListAndTheStepping()
        {
            using (new Scene())
            {
                Event a0 = Candidate(12, 0), a1 = Candidate(12, 1, accepted: false), a2 = Candidate(12, 2);
                Event b0 = Candidate(13, 0, accepted: false), b1 = Candidate(13, 1, accepted: false);
                Event c0 = Candidate(14, 0);
                Scene.Keep(a0, a1, a2, b0, b1, c0);
                EventFilter f = EventFilter.Current;
                Assert.IsTrue(FrameOverlay.IsRejected(a1) && !FrameOverlay.IsRejected(a0));
                Assert.IsFalse(FrameOverlay.Hidden(a1), "the switch off: shown");
                f.HideRejectedCandidates = true;
                Assert.IsTrue(FrameOverlay.Hidden(a1));

                FrameOverlay o = FrameOverlay.For(a0);
                Assert.AreEqual(3, o.Candidates.Count, "the rejected are in it");
                CollectionAssert.AreEqual(new[] { 0, 2 }, o.Visible);
                Assert.AreEqual(1, o.HiddenCount);
                int[] hits = Offsets(o, ItemKind.Hit);
                for (int i = hits[1]; i < hits[2]; i++) Assert.IsFalse(o.Shows(ItemKind.Hit, i), "hit " + i + " of the rejected");
                Assert.IsTrue(o.Shows(ItemKind.Hit, hits[2] + OwnHit));

                // the cursor goes past it
                FrameOverlay.LightCandidate(o.Merged, 1);
                Assert.AreEqual(-1, FrameOverlay.LitCandidate, "a rejected candidate left out is not lit");
                var lit = new List<int>();
                for (int k = 0; k < 4; k++)
                {
                    FrameOverlay.StepCandidate(o.Merged, +1);
                    lit.Add(FrameOverlay.LitCandidate);
                }
                CollectionAssert.AreEqual(new[] { 0, 2, -1, 0 }, lit, "all, the first, the third, all");
                FrameOverlay.StepCandidate(o.Merged, -1);
                Assert.AreEqual(-1, FrameOverlay.LitCandidate);

                // the Viewer's list leaves them out (but for the one shown)
                MethodInfo rowsOf = typeof(RootView.EditorTools.EventsWindow).GetMethod("RowsOf", BindingFlags.NonPublic | BindingFlags.Static);
                object[] asked = { EventPlayer.Events, false, 0 };
                EventPlayer.Show(0);
                CollectionAssert.AreEqual(new[] { 0, 2, 5 }, (List<int>)rowsOf.Invoke(null, asked), "the rejected not listed");
                Assert.AreEqual(3, asked[2], "three rejected hidden");

                // the player goes past them, one by one
                EventPlayer.Show(0);
                Assert.AreEqual((0, 3), EventPlayer.InItsList, "the rejected not counted");
                Assert.IsTrue(EventPlayer.Next());
                Assert.AreEqual(2, EventPlayer.Index);
                Assert.IsTrue(EventPlayer.Next());
                Assert.AreEqual(5, EventPlayer.Index, "a frame all rejected gone past");
                Assert.AreEqual((2, 3), EventPlayer.InItsList);
                Assert.IsTrue(EventPlayer.Previous());
                Assert.AreEqual(2, EventPlayer.Index);

                // and frame by frame
                FrameOverlay.On = true;
                EventPlayer.Show(0);
                Assert.AreSame(o.Merged, EventQueue.Current);
                Assert.AreEqual((0, 2), EventPlayer.InItsList, "frames 12 and 14");
                Assert.IsTrue(EventPlayer.Next());
                Assert.AreEqual(5, EventPlayer.Index);
                Assert.AreSame(c0, EventQueue.Current, "alone in its frame: itself");
                Assert.IsTrue(EventPlayer.Previous());
                Assert.AreEqual(0, EventPlayer.Index, "frame 12 from its first");

                // shuffled: never a candidate left out, nor another of the frame shown
                EventPlayer.Shuffle = true;
                for (int k = 0; k < 6; k++)
                {
                    int was = EventPlayer.Index;
                    Assert.IsTrue(NextRound());
                    Assert.AreEqual(was == 0 ? 5 : 0, EventPlayer.Index, "round " + k);
                }
                EventPlayer.Shuffle = false;

                // the switch off: everything back
                f.HideRejectedCandidates = false;
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, o.Visible);
                Assert.IsTrue(o.Shows(ItemKind.Hit, hits[1] + OwnHit));
                EventPlayer.Show(0);
                Assert.IsTrue(EventPlayer.Next());
                Assert.AreEqual(3, EventPlayer.Index, "frame 13 again");
                Assert.AreEqual((1, 3), EventPlayer.InItsList);
            }
        }

        [Test]
        public void WithTheOverlayThePlayerStepsFrameByFrame()
        {
            using (new Scene())
            {
                Event a0 = Candidate(12, 0), a1 = Candidate(12, 1), a2 = Candidate(12, 2), b0 = Candidate(13, 0), b1 = Candidate(13, 1), c0 = Candidate(14, 0);
                Scene.Keep(a0, a1, a2, b0, b1, c0);
                FrameOverlay.On = true;
                Assert.IsTrue(EventPlayer.Show(1));
                Assert.AreSame(FrameOverlay.For(a1).Merged, EventQueue.Current, "the frame's overlay is pushed");
                Assert.AreEqual(1, EventPlayer.Index, "the candidate's row stays the one shown");
                Assert.AreEqual((0, 3), EventPlayer.InItsList, "the counter counts frames");

                // another candidate of the frame shown: not pushed again, lit
                long version = EventQueue.Version;
                Event shown = EventQueue.Current;
                Assert.IsTrue(EventPlayer.Show(2));
                Assert.AreEqual(version, EventQueue.Version, "the same overlay: no push, the clock goes on");
                Assert.AreSame(shown, EventQueue.Current);
                FrameOverlay.LightCandidateOf(EventQueue.Current, a2);
                Assert.AreEqual(2, FrameOverlay.LitCandidate);

                Assert.IsTrue(EventPlayer.Next());
                Assert.AreEqual(3, EventPlayer.Index, "the next frame, from its first");
                Assert.AreSame(FrameOverlay.For(b0).Merged, EventQueue.Current);
                Assert.AreEqual(-1, FrameOverlay.LitCandidate, "another event: all again");
                Assert.AreEqual((1, 3), EventPlayer.InItsList);

                Assert.IsTrue(EventPlayer.Next());
                Assert.AreEqual(5, EventPlayer.Index);
                Assert.AreSame(c0, EventQueue.Current);
                Assert.IsTrue(EventPlayer.Previous());
                Assert.AreEqual(3, EventPlayer.Index, "the frame before, from its first candidate");
                Assert.IsTrue(EventPlayer.Previous());
                Assert.AreEqual(0, EventPlayer.Index);
                Assert.IsTrue(EventPlayer.Previous());
                Assert.AreEqual(5, EventPlayer.Index, "round the start");

                // off: the candidate itself
                EventPlayer.Show(4);
                FrameOverlay.On = false;
                Assert.AreSame(b1, EventQueue.Current);
                Assert.AreEqual((4, 6), EventPlayer.InItsList);
            }
        }

        [Test]
        public void ForgettingCandidatesTakesThemOutOfTheOverlayShown()
        {
            using (new Scene())
            {
                Event a0 = Candidate(12, 0), a1 = Candidate(12, 1), a2 = Candidate(12, 2), b0 = Candidate(13, 0);
                Scene.Keep(a0, a1, a2, b0);
                FrameOverlay.On = true;
                Assert.IsTrue(EventPlayer.Show(1));
                Assert.AreEqual(3, FrameOverlay.Of(EventQueue.Current).Candidates.Count);

                // one of the frame, not the row shown: the overlay made again without it
                EventPlayer.Remove(2);
                FrameOverlay overlay = FrameOverlay.Of(EventQueue.Current);
                Assert.IsNotNull(overlay, "still an overlay: two candidates left");
                CollectionAssert.AreEqual(new[] { a0, a1 }, overlay.Candidates);
                Assert.AreEqual(1, EventPlayer.Index);

                // several, the row shown kept: the frame's one candidate left is shown as itself
                EventPlayer.Remove(new HashSet<Event> { a0 });
                Assert.AreSame(a1, EventQueue.Current, "alone in its frame: no overlay");
                Assert.AreEqual(0, EventPlayer.Index);

                // all forgotten: nothing shown
                EventPlayer.Remove(new HashSet<Event> { a1, b0 });
                Assert.AreEqual(0, EventPlayer.Events.Count);
                Assert.IsTrue(EventQueue.Current.IsEmpty, "nothing left drawn");
            }
        }

        // A host for the layers, showing every hit whatever the clock says; destroyed with the test.
        private static GameObject Layers(out HitLayer hits, out TrackLayer tracks)
        {
            var host = new GameObject("RootView test overlay") { hideFlags = HideFlags.HideAndDontSave };
            hits = host.AddComponent<HitLayer>();
            hits.AllHits = true;
            tracks = host.AddComponent<TrackLayer>();
            return host;
        }

        private static Mesh MeshNamed(GameObject host, string name)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == name) return f.sharedMesh;
            Assert.Fail("nothing drawn as " + name);
            return null;
        }

        private static bool SameColour(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        // The corners of the tracks drawn grey, and the others.
        private static (int Grey, int Other) TrackGrey(GameObject host)
        {
            int grey = 0, other = 0;
            foreach (Color c in MeshNamed(host, "Tracks").colors)
                if (SameColour(c, StageColours.Faint)) grey++;
                else other++;
            return (grey, other);
        }

        [Test]
        public void TheCandidateCursorGreysTheOthersAndTheCollisionCursorWhatIsNotOfIt()
        {
            using (new Scene())
            {
                GameObject host = Layers(out HitLayer hits, out TrackLayer tracks);
                try
                {
                    StageColours.On = false; // the stages not told apart: what is grey is the cursors' alone
                    Event c0 = Candidate(12, 0), c1 = Candidate(12, 1), c2 = Candidate(12, 2);
                    Scene.Keep(c0, c1, c2);
                    FrameOverlay o = FrameOverlay.For(c0);
                    Event m = o.Merged;
                    int[] at = Offsets(o, ItemKind.Hit);
                    EventQueue.Push(m);

                    // all: nothing grey; the hit every candidate holds drawn once
                    Assert.AreEqual(0, hits.Drew.Faint, "all: nothing grey");
                    Assert.AreEqual((13, 2), (hits.Hits, hits.Filtered), "five hits each, the shared one drawn once");
                    Assert.AreEqual(0, TrackGrey(host).Grey, "all: no track grey");
                    int tracksFiltered = tracks.Filtered;

                    // the second lit: the others' hits and tracks grey, nothing more left out
                    FrameOverlay.LightCandidate(m, 1);
                    Assert.AreEqual(8, hits.Drew.Faint, "the first and the third candidates' own four hits each");
                    Assert.AreEqual((13, 2), (hits.Hits, hits.Filtered), "nothing hidden");
                    (int grey, int other) = TrackGrey(host);
                    Assert.That(grey, Is.GreaterThan(0), "the others' paths grey");
                    Assert.That(other, Is.GreaterThan(0), "the lit candidate's paths in their colours");
                    Assert.AreEqual(tracksFiltered, tracks.Filtered, "no track hidden");
                    CandidateLight light = CandidateLight.For(m);
                    Assert.IsTrue(light.Greys(ItemKind.Hit, at[0] + OwnHit) && light.Greys(ItemKind.Hit, at[2] + SimulatedHit), "another candidate's");
                    Assert.IsFalse(light.Greys(ItemKind.Hit, at[1] + OwnHit) || light.Greys(ItemKind.Hit, at[1] + RejectedHit), "the lit candidate's");

                    // a collision of the lit candidate: what of it is not of that collision grey too
                    IReadOnlyList<FrameCollisions.Collision> ofC1 = FrameCollisions.Of(c1).Collisions;
                    int first = 0;
                    for (int k = 0; k < ofC1.Count; k++)
                        if (ofC1[k].Number == 1) first = k + 1;
                    Assert.That(first, Is.GreaterThan(0), "candidate 1 has a collision 1");
                    FrameOverlay.LightCollision(m, first);
                    Assert.AreEqual(first, FrameOverlay.CollisionLitIn(m));
                    light = CandidateLight.For(m);
                    Assert.IsFalse(light.Greys(ItemKind.Hit, at[1] + OwnHit), "of collision 1");
                    Assert.IsTrue(light.Greys(ItemKind.Hit, at[1] + SharedHit), "of collision 2");
                    Assert.IsTrue(light.Greys(ItemKind.Hit, at[1] + RejectedHit) && light.Greys(ItemKind.Hit, at[1] + UnscoredHit), "of no collision: rejected, not scored");
                    Assert.That(hits.Drew.Faint, Is.GreaterThanOrEqualTo(8 + 3));
                    Assert.AreEqual((13, 2), (hits.Hits, hits.Filtered), "nothing hidden");

                    // a plain event: its own collisions
                    EventQueue.Push(c1);
                    Assert.AreEqual((-1, 0), (FrameOverlay.CandidateLitIn(m), FrameOverlay.CollisionLitIn(c1)), "another event: both back to all");
                    Assert.AreEqual(0, hits.Drew.Faint, "nothing lit: nothing grey");
                    int drawn = hits.Hits, filtered = hits.Filtered;
                    FrameOverlay.LightCollision(c1, first);
                    FrameCollisions collisions = FrameCollisions.Of(c1);
                    int notOf = 0;
                    for (int i = 0; i < c1.Hits.Count; i++)
                        if (!collisions.IsOf(first, ItemKind.Hit, i)) notOf++;
                    Assert.That(notOf, Is.GreaterThanOrEqualTo(3), "the rejected, the not scored and the other collision's hits");
                    Assert.AreEqual(notOf, hits.Drew.Faint, "what is not of the collision lit grey");
                    Assert.AreEqual((drawn, filtered), (hits.Hits, hits.Filtered), "nothing hidden");

                    // another event shown: all again
                    EventQueue.Push(c0);
                    Assert.AreEqual(0, FrameOverlay.CollisionLitIn(c0));
                    Assert.AreEqual(0, hits.Drew.Faint);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
        }

        [Test]
        public void InAllModeEachCandidatesReconstructionIsInItsColour()
        {
            var shownQualities = new bool[6];
            for (int q = 0; q < shownQualities.Length; q++) shownQualities[q] = StageColours.Shows((Reconstructed)q);
            bool missed = StageColours.ShowMissed;
            using (new Scene())
            {
                GameObject host = Layers(out HitLayer hits, out _);
                try
                {
                    StageColours.ShowAll();
                    Event c0 = Candidate(12, 0), c1 = Candidate(12, 1), c2 = Candidate(12, 2);
                    Scene.Keep(c0, c1, c2);
                    FrameOverlay o = FrameOverlay.For(c0);
                    Event m = o.Merged;
                    int[] at = Offsets(o, ItemKind.Hit), tracks = Offsets(o, ItemKind.Track);
                    EventQueue.Push(m);
                    Assert.AreEqual(StageLook.On, StageColours.LookOf(Stage.Reconstruction));

                    // no candidate lit: each one's reconstruction in its colour, what is generated or simulated not
                    CandidateLight light = CandidateLight.For(m);
                    for (int c = 0; c < 3; c++)
                    {
                        Assert.IsTrue(light.Paints(ItemKind.Hit, at[c] + OwnHit, Stage.Reconstruction, out Color colour), "candidate " + c + "'s hit");
                        Assert.AreEqual(StageColours.CandidateColour(c), colour);
                        Assert.IsTrue(light.Paints(ItemKind.Track, tracks[c] + OwnTrack, Stage.Reconstruction, out colour), "candidate " + c + "'s track");
                        Assert.AreEqual(StageColours.CandidateColour(c), colour);
                        Assert.IsFalse(light.Paints(ItemKind.Hit, at[c] + SimulatedHit, Stage.Simulation, out _), "a simulated hit keeps its category's look");
                    }
                    Assert.That(hits.Hits, Is.GreaterThan(0));
                    Color[] drawn = MeshNamed(host, "Hits").colors;
                    for (int c = 0; c < 3; c++)
                        Assert.IsTrue(Array.Exists(drawn, d => SameColour(d, StageColours.CandidateColour(c))), "candidate " + c + "'s colour drawn");
                    Assert.AreEqual(0, hits.Drew.Collisions[0] + hits.Drew.Collisions[1] + hits.Drew.Collisions[2] + hits.Drew.Collisions[3], "drawn in their candidates' colours, not the collisions'");

                    // a candidate lit: none painted, its hits in the segmentation's colours again
                    FrameOverlay.LightCandidate(m, 1);
                    Assert.IsFalse(CandidateLight.For(m).Paints(ItemKind.Hit, at[1] + OwnHit, Stage.Reconstruction, out _), "a candidate lit");
                    Assert.That(hits.Drew.Collisions[0] + hits.Drew.Collisions[1] + hits.Drew.Collisions[2], Is.GreaterThan(0), "the lit candidate's by collision");
                    FrameOverlay.LightCandidate(m, -1);

                    // the reconstruction grey, or the stages not told apart: none painted
                    Assert.IsTrue(StageColours.SetLook(Stage.Reconstruction, StageLook.Grey, EventFilter.Current, out _));
                    Assert.IsFalse(CandidateLight.For(m).Paints(ItemKind.Hit, at[0] + OwnHit, Stage.Reconstruction, out _), "Reconstructed grey");
                    Assert.IsTrue(StageColours.SetLook(Stage.Reconstruction, StageLook.On, EventFilter.Current, out _));
                    Assert.IsTrue(CandidateLight.For(m).Paints(ItemKind.Hit, at[0] + OwnHit, Stage.Reconstruction, out _));
                    StageColours.On = false;
                    Assert.IsFalse(CandidateLight.For(m).Paints(ItemKind.Hit, at[0] + OwnHit, Stage.Reconstruction, out _), "the stages not told apart");
                    StageColours.On = true;

                    // a plain event: nothing of it
                    Assert.IsFalse(CandidateLight.For(c0).Active);
                    Assert.IsFalse(CandidateLight.For(c0).Paints(ItemKind.Hit, OwnHit, Stage.Reconstruction, out _));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(host);
                    for (int q = 0; q < shownQualities.Length; q++) StageColours.Show((Reconstructed)q, shownQualities[q]);
                    StageColours.ShowMissed = missed;
                }
            }
        }

        [Test]
        public void AnOverlayIsAWholeFrameNeitherJudgedNorChosenAmong()
        {
            using (new Scene())
            {
                Event a0 = Candidate(12, 0, accepted: false), a1 = Candidate(12, 1);
                Scene.Keep(a0, a1);
                FrameOverlay o = FrameOverlay.For(a0);
                Event m = o.Merged;
                EventFilter f = EventFilter.Current;
                Assert.IsTrue(f.IsWholeFrame(m));
                f.TimeWindow = true;
                Assert.IsFalse(f.HasWindow(m), "shown whole, its clock free");
                f.ChooseCollision(m, 1);
                Assert.AreEqual(0, f.CollisionOf(m), "no collision chosen of an overlay");
                Assert.AreEqual(FrameCollisions.Of(a0).Impact, EventFilter.ImpactTime(m), "the first candidate's impact");
                f.HideRejectedCandidates = true;
                Assert.AreEqual(FrameCollisions.Of(a1).Impact, EventFilter.ImpactTime(m), "the first shown");

                // the collision cursor: a candidate's, once one is lit
                FrameOverlay.LightCollision(m, 1);
                Assert.AreEqual(0, FrameOverlay.CollisionLitIn(m), "no candidate lit: refused");
                Assert.IsNull(FrameOverlay.Target(m));
                FrameOverlay.LightCandidate(m, 1);
                Assert.AreSame(a1, FrameOverlay.Target(m));
                FrameOverlay.LightCollision(m, 2);
                Assert.AreEqual(2, FrameOverlay.CollisionLitIn(m));
                FrameOverlay.LightCollision(m, 3);
                Assert.AreEqual(0, FrameOverlay.CollisionLitIn(m), "a collision it does not have: all");
                Assert.AreEqual("o1c1k0", FrameOverlay.StateKey(m));

                // a plain event: its own collisions
                FrameOverlay.LightCollision(a1, 1);
                Assert.AreSame(a1, FrameOverlay.Target(a1));
                Assert.AreEqual((1, -1), (FrameOverlay.CollisionLitIn(a1), FrameOverlay.CandidateLitIn(m)), "the cursors are the plain event's now");
                EventQueue.Push(m);
                Assert.AreEqual(0, FrameOverlay.CollisionLitIn(a1), "another event shown: all again");
            }
        }

        [Test]
        public void TheGnnsMultiplicityIsHeldAgainstTheCollisionsFound()
        {
            Assert.IsTrue(FrameOverlay.MultiplicitiesAgree(2, 4, 2, false), "2 and 2");
            Assert.IsTrue(FrameOverlay.MultiplicitiesAgree(4, 4, 3, true), "4+ and 3+");
            Assert.IsTrue(FrameOverlay.MultiplicitiesAgree(3, 4, 3, true), "3 and 3+");
            Assert.IsFalse(FrameOverlay.MultiplicitiesAgree(1, 4, 3, true), "1 and 3+");
            Assert.IsFalse(FrameOverlay.MultiplicitiesAgree(4, 4, 2, false), "4+ and 2");
            Assert.IsFalse(FrameOverlay.MultiplicitiesAgree(3, 4, 2, false), "3 and 2");
            Assert.IsTrue(FrameOverlay.MultiplicitiesAgree(-1, 4, 2, false), "not said");
            Assert.IsFalse(FrameOverlay.MultiplicitiesAgree(5, 0, 4, false), "every number exact");

            using (new Scene())
            {
                // candidate 1's hits are of collisions 1 and 2, candidate 0's of 1 alone
                Assert.AreEqual((2, 2, false, true), FrameOverlay.MultiplicityOf(Candidate(12, 1)));
                Assert.AreEqual((2, 1, false, false), FrameOverlay.MultiplicityOf(Candidate(12, 0)));
                Assert.AreEqual((4, 2, false, false), FrameOverlay.MultiplicityOf(Candidate(12, 1, predicted: 4)));
                Assert.AreEqual((-1, 2, false, true), FrameOverlay.MultiplicityOf(Candidate(12, 1, predicted: -1)));
            }
        }

        [Test]
        public void TheOverlayFollowsItsCandidatesWhenTheyAreReplaced()
        {
            using (new Scene())
            {
                Event a0 = Candidate(12, 0), a1 = Candidate(12, 1), b0 = Candidate(13, 0);
                Scene.Keep(a0, a1, b0);
                FrameOverlay.On = true;
                EventPlayer.Show(0);
                Event first = EventQueue.Current;
                Assert.AreSame(FrameOverlay.For(a0).Merged, first);

                // a candidate not shown, replaced: the overlay made again of it, shown again
                Event again = EventMerge.Stages(a1, s => true);
                Assert.IsTrue(EventPlayer.Replace(a1, again));
                FrameOverlay o = FrameOverlay.For(a0);
                Assert.AreNotSame(first, o.Merged);
                CollectionAssert.AreEqual(new[] { a0, again }, o.Candidates);
                EventPlayer.ShowAgain();
                Assert.AreSame(o.Merged, EventQueue.Current);

                // the one shown replaced: shown again at once
                Event first0 = EventMerge.Stages(a0, s => true);
                Assert.IsTrue(EventPlayer.Replace(a0, first0));
                Assert.AreSame(FrameOverlay.For(first0).Merged, EventQueue.Current);
                CollectionAssert.AreEqual(new[] { first0, again }, FrameOverlay.Of(EventQueue.Current).Candidates);

                // the impact followed: the overlay itself is not placed again
                Event shown = EventQueue.Current;
                Assert.AreEqual(0, Paths.FollowImpact(), "nothing placed at an impact");
                Assert.AreSame(shown, EventQueue.Current);
            }
        }
    }
}
