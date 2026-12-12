using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// Hits a file holds more than once, exactly, kept but once where an event is read (<see cref="ExactRepeats"/>): the
    /// copies left out and whatever related to them on the first copy, a hit that differs in anything kept, the other
    /// collections as they were, the count said, an event without any read as before; the record of what was left out
    /// through a file of events, two events laid together and a stage kept alone; numbers in the order of the hits still
    /// on their hits.
    /// </summary>
    public sealed class ExactRepeatsTests
    {
        private const string Rec = "CaloRecHits", Sim = "CaloSimHits";

        private static Hit Copy(long id, ulong cell = 7, double energy = 1.5, double time = 4.25, double x = 10, double y = 20, double z = 30, string collection = Rec,
            Stage stage = Stage.Reconstruction, int particle = -1) =>
            new Hit { Stage = stage, Collection = collection, Id = id, CellId = cell, Energy = energy, Time = time, Position = new Vec3(x, y, z), Particle = particle };

        private static Link Linked(string collection, long id, ItemRef from, ItemRef to, double weight) =>
            new Link { Stage = Stage.Reconstruction, Collection = collection, Id = id, From = from, To = to, Weight = weight };

        private static ItemRef HitAt(int i) => new ItemRef(ItemKind.Hit, i);

        private static ItemKey RecKey(long id) => new ItemKey(ItemKind.Hit, Rec, id);

        private static ItemKey SimKey(long id) => new ItemKey(ItemKind.Hit, Sim, id);

        // Two particles; three simulated hits; five reconstructed hits of one collection, of which 1 and 3 repeat 0 and 4
        // repeats 2; a cluster made of 0, 1 and 3; truth links, a raw hit's link of one end, the hits' numbers (a copy's
        // those of the hit it repeats), and a track point owned by a copy.
        private static Event WithCopies()
        {
            var b = new EventBuilder { Header = new EventHeader { Source = "repeats.root", Entry = 3 } };
            for (int k = 0; k < 2; k++)
                b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = k, Pdg = 211, Charge = 1, Mass = 0.13957, Momentum = new Vec3(1 + k, 0, 0), Parent = -1 });
            int s0 = b.Add(Copy(0, cell: 7, energy: 0.01, time: 4, collection: Sim, stage: Stage.Simulation, particle: 0));
            int s1 = b.Add(Copy(1, cell: 7, energy: 0.02, time: 4, collection: Sim, stage: Stage.Simulation, particle: 1));
            int s2 = b.Add(Copy(2, cell: 9, energy: 0.03, time: 5, collection: Sim, stage: Stage.Simulation, particle: 0));
            int r0 = b.Add(Copy(0));
            int r1 = b.Add(Copy(1));
            int r2 = b.Add(Copy(2, cell: 9, energy: 2.5, x: 40));
            int r3 = b.Add(Copy(3));
            int r4 = b.Add(Copy(4, cell: 9, energy: 2.5, x: 40));
            int cluster = b.Add(new Cluster { Stage = Stage.Reconstruction, Collection = "CaloClusters", Id = 0, Position = new Vec3(10, 20, 30), Energy = 4.5, Size = 3 });
            var c = new ItemRef(ItemKind.Cluster, cluster);
            // truth: the simulated end first, as the bridge writes them
            b.Add(Linked("CaloRecHitAssociations", 0, HitAt(s0), HitAt(r0), 0.25));
            b.Add(Linked("CaloRecHitAssociations", 1, HitAt(s0), HitAt(r1), 0.25)); // what r0 says already: kept once
            b.Add(Linked("CaloRecHitAssociations", 2, HitAt(s1), HitAt(r1), 1));    // new to r0: moved
            b.Add(Linked("CaloRecHitAssociations", 3, HitAt(s1), HitAt(r3), 1));    // what r1's moved link says: kept once
            b.Add(Linked("CaloRecHitAssociations", 4, HitAt(s2), HitAt(r2), 1));
            b.Add(Linked("CaloRecHitAssociations", 5, HitAt(s2), HitAt(r4), 0.5));  // another weight: moved
            // the cluster's relation to its hits, two of them copies
            b.Add(Linked("CaloClusters.hits", 0, c, HitAt(r0), 1));
            b.Add(Linked("CaloClusters.hits", 1, c, HitAt(r1), 1));
            b.Add(Linked("CaloClusters.hits", 2, c, HitAt(r3), 1));
            // a raw hit's link to a simulated hit the file does not hold: one end
            b.Add(Linked("CaloRawHitAssociations", 0, HitAt(r1), ItemRef.None, 0.7));
            // two simulated hits linked to each other: no copy in it
            b.Add(Linked("SimLinks", 0, HitAt(s0), HitAt(s1), 1));
            b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Points", Id = 0, Position = new Vec3(10, 20, 30), Owner = HitAt(r3) });
            EventHeader header = b.Header;
            header.Values = new EventValues(new List<ValueColumn>
            {
                // two fields of one collection, an element for each reconstructed hit: a copy's are those of the hit it
                // repeats, or it would be no copy
                new ValueColumn { Collection = "Labels", Field = "label", Values = new double[] { 10, 10, 12, 10, 12 }, Of = new[] { RecKey(0), RecKey(1), RecKey(2), RecKey(3), RecKey(4) } },
                new ValueColumn { Collection = "Labels", Field = "score", Values = new double[] { 0.5, 0.5, 0.25, 0.5, 0.25 }, Of = new[] { RecKey(0), RecKey(1), RecKey(2), RecKey(3), RecKey(4) } },
                // numbers of the simulated hits alone: no copy among them
                new ValueColumn { Collection = "Deposits", Field = "fraction", Values = new double[] { 0.1, 0.2, 0.3 }, Of = new[] { SimKey(0), SimKey(1), SimKey(2) } },
                // numbers of no item
                new ValueColumn { Collection = "Event", Field = "weights", Values = new double[] { 1, 2 } },
            });
            b.Header = header;
            return b.Build();
        }

        private static int Find(Event e, string collection, long id)
        {
            for (int i = 0; i < e.Hits.Count; i++)
                if (e.CollectionName(ItemKind.Hit, i) == collection && e.Hits.Id[i] == id) return i;
            return -1;
        }

        private static List<(string, ItemRef, ItemRef, double)> LinksOf(Event e)
        {
            var all = new List<(string, ItemRef, ItemRef, double)>();
            for (int k = 0; k < e.Links.Count; k++) all.Add((e.CollectionName(ItemKind.Link, k), e.Links.From[k], e.Links.To[k], e.Links.Weight[k]));
            return all;
        }

        [Test]
        public void ExactRepeatsAreLeftOutAndWhateverRelatedToThemIsOnTheFirstCopy()
        {
            Event e = WithCopies();
            Event read = ExactRepeats.LeaveOut(e);

            Assert.That(read, Is.Not.SameAs(e));
            Assert.That(read.Hits.Count, Is.EqualTo(5), "three simulated hits and the two reconstructed hits that are no copy");
            Assert.That(e.Hits.Count, Is.EqualTo(8), "the event read from is not changed");
            int r0 = Find(read, Rec, 0), r2 = Find(read, Rec, 2), s0 = Find(read, Sim, 0), s1 = Find(read, Sim, 1), s2 = Find(read, Sim, 2);
            Assert.That(new[] { r0, r2 }, Is.EqualTo(new[] { 3, 4 }), "the first copies, under their own numbers");
            Assert.That(new[] { Find(read, Rec, 1), Find(read, Rec, 3), Find(read, Rec, 4) }, Is.EqualTo(new[] { -1, -1, -1 }));

            // the record
            RepeatsLeftOut left = read.Header.Repeats;
            Assert.That(left, Is.Not.Null);
            Assert.That(left.Count, Is.EqualTo(3));
            var said = new List<(string, long, long)>();
            for (int k = 0; k < left.Count; k++) said.Add((left.Collection(k), left.Id(k), left.KeptId(k)));
            Assert.That(said, Is.EqualTo(new[] { (Rec, 1L, 0L), (Rec, 3L, 0L), (Rec, 4L, 2L) }));
            Assert.That(left.In(Rec), Is.EqualTo(3));
            Assert.That(left.In(Sim), Is.Zero);

            // every link on the copy kept, a link that says what one of it already says kept once, nothing on a copy
            var links = LinksOf(read);
            var c = new ItemRef(ItemKind.Cluster, 0);
            Assert.That(links, Is.EqualTo(new[]
            {
                ("CaloRecHitAssociations", HitAt(s0), HitAt(r0), 0.25),
                ("CaloRecHitAssociations", HitAt(s1), HitAt(r0), 1.0),
                ("CaloRecHitAssociations", HitAt(s2), HitAt(r2), 1.0),
                ("CaloRecHitAssociations", HitAt(s2), HitAt(r2), 0.5),
                ("CaloClusters.hits", c, HitAt(r0), 1.0),
                ("CaloRawHitAssociations", HitAt(r0), ItemRef.None, 0.7),
                ("SimLinks", HitAt(s0), HitAt(s1), 1.0),
            }));
            foreach (var (_, from, to, _) in links)
                foreach (ItemRef end in new[] { from, to })
                    if (end.Kind == ItemKind.Hit && end.IsValid) Assert.That(end.Index, Is.LessThan(read.Hits.Count));
            Assert.That(read.TrackPoints.Owner[0], Is.EqualTo(HitAt(r0)), "a track point's owner: the copy kept");

            // the numbers of the hits: the copies', the same as the copy kept's, left out with them; one hit, one number,
            // the fields of a collection still in step
            ValueColumn labels = read.Header.Values.Find("Labels", "label"), scores = read.Header.Values.Find("Labels", "score");
            Assert.That(labels.Values, Is.EqualTo(new double[] { 10, 12 }));
            Assert.That(labels.Of, Is.EqualTo(new[] { RecKey(0), RecKey(2) }));
            Assert.That(scores.Values, Is.EqualTo(new double[] { 0.5, 0.25 }));
            Assert.That(scores.Of, Is.EqualTo(new[] { RecKey(0), RecKey(2) }));
            Assert.That(read.Header.Values.Find("Deposits", "fraction"), Is.SameAs(e.Header.Values.Find("Deposits", "fraction")), "numbers of no copy as they were");
            Assert.That(read.Header.Values.Find("Event", "weights"), Is.SameAs(e.Header.Values.Find("Event", "weights")), "numbers of no item as they were");
            var copies = new[] { RecKey(1), RecKey(3), RecKey(4) };
            foreach (ValueColumn column in read.Header.Values.Columns)
                foreach (ItemKey key in column.Of)
                    Assert.That(Array.IndexOf(copies, key), Is.EqualTo(-1), column.Collection + "." + column.Field + ": no number of a copy left out");
            Assert.That(e.Header.Values.Find("Labels", "label").Of[1], Is.EqualTo(RecKey(1)), "the event read from keeps its own");

            // judged with the links of every copy: both particles' simulated hits, so ambiguous
            Assert.That(RecoQuality.Compare(e).OfHit(Find(e, Rec, 0)), Is.EqualTo(Reconstructed.Good), "alone, the first copy stands for one particle");
            Assert.That(RecoQuality.Compare(read).OfHit(r0), Is.EqualTo(Reconstructed.Ambiguous), "with its copies' links, for two");

            // left out once: read again, nothing more goes
            Assert.That(ExactRepeats.LeaveOut(read), Is.SameAs(read));
        }

        [Test]
        public void AHitThatDiffersInAnythingIsKept()
        {
            double Next(double v) => BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v) + 1);
            var near = new Dictionary<string, Hit>
            {
                ["cell"] = Copy(1, cell: 8),
                ["energy, by the least step a double takes"] = Copy(1, energy: Next(1.5)),
                ["time"] = Copy(1, time: Next(4.25)),
                ["x"] = Copy(1, x: Next(10)),
                ["y"] = Copy(1, y: Next(20)),
                ["z"] = Copy(1, z: Next(30)),
                ["collection"] = Copy(1, collection: "OtherRecHits"),
                ["stage"] = Copy(1, stage: Stage.Simulation),
                ["particle"] = Copy(1, particle: 0),
            };
            foreach (KeyValuePair<string, Hit> one in near)
            {
                var b = new EventBuilder();
                b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Pdg = 211, Parent = -1 });
                b.Add(Copy(0));
                b.Add(one.Value);
                Event e = b.Build();
                Assert.That(ExactRepeats.LeaveOut(e), Is.SameAs(e), one.Key);
                Assert.That(ExactRepeats.Of(ExactRepeats.LeaveOut(e)), Is.Zero, one.Key);
            }

            // nought and minus nought are equal numbers, not the same bits: kept
            var signed = new EventBuilder();
            signed.Add(Copy(0, energy: 0.0));
            signed.Add(Copy(1, energy: BitConverter.Int64BitsToDouble(long.MinValue)));
            Event both = signed.Build();
            Assert.That(ExactRepeats.LeaveOut(both), Is.SameAs(both));

            // the same bits of something that is not a number are the same: left out
            var nan = new EventBuilder();
            nan.Add(Copy(0, time: double.NaN));
            nan.Add(Copy(1, time: double.NaN));
            Assert.That(ExactRepeats.LeaveOut(nan.Build()).Hits.Count, Is.EqualTo(1));

            // two hits alike in all else, not in the numbers the file relates to them (a label, an error the reader
            // keeps): another hit, so that no number is left of no hit
            ValueColumn Column(string field, double[] numbers, params long[] of) =>
                new ValueColumn { Collection = "CaloRecHitValues", Field = field, Values = numbers, Of = Array.ConvertAll(of, RecKey) };
            var numbered = new Dictionary<string, ValueColumn[]>
            {
                ["another label"] = new[] { Column("label", new double[] { 1, 2 }, 0, 1) },
                ["the same label, another error"] = new[] { Column("label", new double[] { 1, 1 }, 0, 1), Column("energyError", new double[] { 0.01, 0.3 }, 0, 1) },
                ["a label of one alone"] = new[] { Column("label", new double[] { 1 }, 1) },
                ["two labels of one, one of the other"] = new[] { Column("label", new double[] { 1, 1, 1 }, 0, 1, 1) },
                ["the same number in another field"] = new[] { Column("label", new double[] { 1 }, 0), Column("other", new double[] { 1 }, 1) },
            };
            foreach (KeyValuePair<string, ValueColumn[]> one in numbered)
            {
                var b = new EventBuilder { Header = new EventHeader { Values = new EventValues(one.Value) } };
                b.Add(Copy(0));
                b.Add(Copy(1));
                Event e = b.Build();
                Assert.That(ExactRepeats.LeaveOut(e), Is.SameAs(e), one.Key);
            }
            // the same numbers, field for field: a copy, left out with its numbers
            var alike = new EventBuilder { Header = new EventHeader { Values = new EventValues(new[] { Column("label", new double[] { 1, 1 }, 0, 1), Column("energyError", new double[] { 0.01, 0.01 }, 0, 1) }) } };
            alike.Add(Copy(0));
            alike.Add(Copy(1));
            Event read = ExactRepeats.LeaveOut(alike.Build());
            Assert.That(read.Hits.Count, Is.EqualTo(1));
            ValueColumn error = read.Header.Values.Find("CaloRecHitValues", "energyError");
            Assert.That(error.Values, Is.EqualTo(new[] { 0.01 }));
            Assert.That(error.Of, Is.EqualTo(new[] { RecKey(0) }));
        }

        [Test]
        public void EveryOtherCollectionIsAsItWas()
        {
            Event e = WithCopies();
            Event read = ExactRepeats.LeaveOut(e);
            Assert.That(read.Collections, Is.EqualTo(e.Collections));
            // simulated hits, item for item
            for (int i = 0; i < 3; i++)
            {
                Assert.That(read.CollectionName(ItemKind.Hit, i), Is.EqualTo(Sim));
                Assert.That((read.Hits.Id[i], read.Hits.CellId[i], read.Hits.Energy[i], read.Hits.Time[i], read.Hits.Position[i], read.Hits.Particle[i], read.Hits.Stage[i]),
                    Is.EqualTo((e.Hits.Id[i], e.Hits.CellId[i], e.Hits.Energy[i], e.Hits.Time[i], e.Hits.Position[i], e.Hits.Particle[i], e.Hits.Stage[i])), $"simulated hit {i}");
            }
            // the kept reconstructed hits, field for field
            foreach (long id in new long[] { 0, 2 })
            {
                int was = Find(e, Rec, id), now = Find(read, Rec, id);
                Assert.That((read.Hits.CellId[now], read.Hits.Energy[now], read.Hits.Time[now], read.Hits.Position[now], read.Hits.Particle[now]),
                    Is.EqualTo((e.Hits.CellId[was], e.Hits.Energy[was], e.Hits.Time[was], e.Hits.Position[was], e.Hits.Particle[was])), $"hit {id}");
            }
            // particles, clusters, track points
            Assert.That(read.Particles.Count, Is.EqualTo(e.Particles.Count));
            for (int i = 0; i < e.Particles.Count; i++)
                Assert.That((read.Particles.Id[i], read.Particles.Pdg[i], read.Particles.Momentum[i], read.Particles.Parent[i]),
                    Is.EqualTo((e.Particles.Id[i], e.Particles.Pdg[i], e.Particles.Momentum[i], e.Particles.Parent[i])));
            Assert.That((read.Clusters.Count, read.Clusters.Energy[0], read.Clusters.Size[0]), Is.EqualTo((1, 4.5, 3)), "a cluster keeps what its file says of it");
            Assert.That(read.TrackPoints.Position[0], Is.EqualTo(e.TrackPoints.Position[0]));
            Assert.That((read.Header.Source, read.Header.Entry), Is.EqualTo(("repeats.root", 3L)));
        }

        [Test]
        public void TheCountIsSaid()
        {
            Assert.That(ExactRepeats.Said(0), Is.Empty);
            Assert.That(ExactRepeats.Said(1), Is.EqualTo("1 exact repeat left out"));
            Assert.That(ExactRepeats.Said(36), Is.EqualTo("36 exact repeats left out"));
            Assert.That(ExactRepeats.Said(1234), Is.EqualTo("1,234 exact repeats left out"));

            Event read = ExactRepeats.LeaveOut(WithCopies());
            Assert.That(ExactRepeats.Of(read), Is.EqualTo(3));
            Assert.That(ExactRepeats.Of(read, Rec), Is.EqualTo(3));
            Assert.That(ExactRepeats.Of(read, Sim), Is.Zero);
            Assert.That(ExactRepeats.Of(read, null), Is.Zero);
            Assert.That(ExactRepeats.Of(null), Is.Zero);
            Assert.That(EventPlayer.Describe(read), Is.EqualTo("repeats.root #3: 2 particles, 5 hits (3 exact repeats left out)"), "where the event says what it holds");
            Assert.That(EventPlayer.Describe(WithCopies()), Is.EqualTo("repeats.root #3: 2 particles, 8 hits"), "none said when none was left out");
        }

        [Test]
        public void AnEventWithoutRepeatsIsReadExactlyAsBefore()
        {
            var b = new EventBuilder { Header = new EventHeader { Source = "plain.root", Entry = 1 } };
            for (int i = 0; i < 50; i++) b.Add(Copy(i, cell: (ulong)i));
            b.Add(Linked("Links", 0, HitAt(0), HitAt(1), 1));
            b.Add(Linked("Links", 1, HitAt(0), HitAt(1), 1)); // two links alike, no copy in them: both stay
            Event e = b.Build();
            Assert.That(ExactRepeats.LeaveOut(e), Is.SameAs(e), "the very event: nothing is built again");
            Assert.That(ExactRepeats.LeaveOut(Event.Empty), Is.SameAs(Event.Empty));
            Assert.That(ExactRepeats.LeaveOut(null), Is.Null);

            var stream = new MemoryStream();
            EventIO.Write(stream, new[] { e });
            byte[] written = stream.ToArray();
            Event back = EventIO.Read(new MemoryStream(written))[0];
            Assert.That(back.Header.Repeats, Is.Null);
            Assert.That(back.Hits.Count, Is.EqualTo(50));
            Assert.That(back.Links.Count, Is.EqualTo(2));
            for (int i = 0; i < 50; i++)
                Assert.That((back.Hits.Id[i], back.Hits.CellId[i], back.Hits.Energy[i], back.Hits.Position[i]), Is.EqualTo((e.Hits.Id[i], e.Hits.CellId[i], e.Hits.Energy[i], e.Hits.Position[i])));
            var again = new MemoryStream();
            EventIO.Write(again, new[] { back });
            Assert.That(again.ToArray(), Is.EqualTo(written), "written again, byte for byte: no part after the events");
        }

        [Test]
        public void WhatWasLeftOutGoesThroughAFileOfEvents()
        {
            // a file written before repeats were left out holds the copies: read, they go
            Event withCopies = WithCopies();
            var old = new MemoryStream();
            EventIO.Write(old, new[] { withCopies, Event.Empty });
            long oldLength = old.Length;
            old.Position = 0;
            List<Event> read = EventIO.Read(old);
            Assert.That(read[0].Hits.Count, Is.EqualTo(5));
            Assert.That(ExactRepeats.Of(read[0]), Is.EqualTo(3));
            Assert.That(read[1].IsEmpty);

            // written again: the copies are not in it, and the record is kept after the events
            var kept = new MemoryStream();
            EventIO.Write(kept, read);
            Assert.That(kept.Length, Is.LessThan(oldLength), "the copies and their links are not written");
            kept.Position = 0;
            List<Event> back = EventIO.Read(kept);
            Assert.That(kept.Position, Is.EqualTo(kept.Length), "the part after the events read whole");
            RepeatsLeftOut left = back[0].Header.Repeats;
            Assert.That(left?.Count, Is.EqualTo(3));
            Assert.That((left.Collection(2), left.Id(2), left.KeptId(2)), Is.EqualTo((Rec, 4L, 2L)));
            Assert.That(back[1].Header.Repeats, Is.Null);
            Assert.That(LinksOf(back[0]), Is.EqualTo(LinksOf(read[0])));

            // something else after the events is not taken for it, and is left where it was
            byte[] events = old.ToArray();
            var longer = new MemoryStream();
            longer.Write(events, 0, events.Length);
            longer.Write(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, 0, 12);
            longer.Position = 0;
            Assert.That(EventIO.Read(longer)[0].Hits.Count, Is.EqualTo(5));
            Assert.That(longer.Position, Is.EqualTo(oldLength));

            // a stream that cannot look ahead: the copies still go, what was left out before is not known
            List<Event> once = EventIO.Read(new OneWay(kept.ToArray()));
            Assert.That(once[0].Hits.Count, Is.EqualTo(5));
            Assert.That(once[0].Header.Repeats, Is.Null);
            once = EventIO.Read(new OneWay(old.ToArray()));
            Assert.That(ExactRepeats.Of(once[0]), Is.EqualTo(3), "found again as it is read");
        }

        // A stream read once, front to back.
        private sealed class OneWay : Stream
        {
            private readonly MemoryStream inside;
            public OneWay(byte[] bytes) => inside = new MemoryStream(bytes);
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count) => inside.Read(buffer, offset, count);
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        [Test]
        public void TheRecordGoesWithItsHits()
        {
            Event read = ExactRepeats.LeaveOut(WithCopies());
            // a stage kept alone keeps what concerns its own hits
            Assert.That(EventMerge.StageOnly(read, Stage.Reconstruction).Header.Repeats?.Count, Is.EqualTo(3));
            Assert.That(EventMerge.StageOnly(read, Stage.Simulation).Header.Repeats, Is.Null, "none of its hits were left out");

            // two events laid together keep both records, not the header's
            var generation = new EventBuilder();
            generation.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Parent = -1 });
            EventHeader stale = read.Header;
            stale.Repeats = new RepeatsLeftOut(new[] { Rec }, new long[] { 9 }, new long[] { 0 });
            Event both = EventMerge.Combine(generation.Build(), EventMerge.StageOnly(read, Stage.Reconstruction), stale);
            Assert.That(both.Header.Repeats?.Count, Is.EqualTo(3));
            Assert.That(ExactRepeats.Of(both, Rec), Is.EqualTo(3));

            // records joined: each hit once
            RepeatsLeftOut a = new RepeatsLeftOut(new[] { Rec, Rec }, new long[] { 1, 3 }, new long[] { 0, 0 });
            RepeatsLeftOut b = new RepeatsLeftOut(new[] { Rec, "Other" }, new long[] { 3, 3 }, new long[] { 0, 2 });
            RepeatsLeftOut joined = RepeatsLeftOut.Joined(a, b);
            Assert.That(joined.Count, Is.EqualTo(3));
            Assert.That((joined.In(Rec), joined.In("Other")), Is.EqualTo((2, 1)));
            Assert.That(RepeatsLeftOut.Joined(a, null), Is.SameAs(a));
            Assert.That(RepeatsLeftOut.Joined(null, null), Is.Null);
        }

        [Test]
        public void NumbersInTheOrderOfTheHitsStayOnTheirHits()
        {
            // four tracker hits, the third a copy of the second; two calorimeter hits: six numbers, one for each hit the
            // file held
            Event Segmented(params double[] numbers)
            {
                var b = new EventBuilder { Header = new EventHeader { Source = "segmented.root", Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Segmentation", Field = "weights", Values = numbers } }) } };
                b.Add(Copy(0, cell: 1, collection: "TrackerHits"));
                b.Add(Copy(1, cell: 2, collection: "TrackerHits"));
                b.Add(Copy(2, cell: 2, collection: "TrackerHits"));
                b.Add(Copy(3, cell: 3, collection: "TrackerHits"));
                b.Add(Copy(0, cell: 4, collection: "CaloHits"));
                b.Add(Copy(1, cell: 5, collection: "CaloHits"));
                return ExactRepeats.LeaveOut(b.Build());
            }
            var layout = new VerdictLayout { SegmentationCollection = "Segmentation", SlotField = "weights", SegmentationHits = new[] { "TrackerHits", "CaloHits" } };
            int[] Slots(Verdict v, Event e)
            {
                var slots = new int[e.Hits.Count];
                for (int i = 0; i < slots.Length; i++) slots[i] = v.SlotOf(e, i);
                return slots;
            }

            Event e = Segmented(1, 2, 3, 4, 5, 6);
            Assert.That(e.Hits.Count, Is.EqualTo(5));
            Verdict v = Verdict.Of(e, layout);
            Assert.That(Slots(v, e), Is.EqualTo(new[] { 1, 2, 4, 5, 6 }), "the copy's place is kept: the numbers after it stay on their hits");
            Assert.That(v.Mismatch, Is.Empty, "one number for each hit the file held");

            // the copy's number goes to the one kept only when that one has none of its own
            e = Segmented(1, -1, 3, 4, 5, 6);
            Assert.That(Slots(Verdict.Of(e, layout), e), Is.EqualTo(new[] { 1, 3, 4, 5, 6 }));
        }

        [Test]
        public void ManyHitsAreSortedOutAlike()
        {
            // twenty thousand hits, one in ten a copy of the hit before it
            var b = new EventBuilder();
            int copies = 0;
            for (int i = 0; i < 20000; i++)
            {
                bool copy = i % 10 == 9;
                int of = copy ? i - 1 : i;
                b.Add(Copy(i, cell: (ulong)of * 2654435761UL, energy: of * 1e-3, time: of % 97, x: of % 13, y: of % 7, z: of));
                if (copy) copies++;
            }
            Event read = ExactRepeats.LeaveOut(b.Build());
            Assert.That(read.Hits.Count, Is.EqualTo(20000 - copies));
            Assert.That(ExactRepeats.Of(read, Rec), Is.EqualTo(copies));
            RepeatsLeftOut left = read.Header.Repeats;
            for (int k = 0; k < left.Count; k++) Assert.That(left.KeptId(k), Is.EqualTo(left.Id(k) - 1));
        }
    }
}
