using System;
using System.Collections.Generic;
using System.Globalization;

namespace RootView.Physics
{
    /// <summary>
    /// Hits a file holds more than once, exactly, are kept but once, where an event is read (<see cref="EventIO.Read"/>),
    /// whatever the experiment: so that what is drawn, counted, summed into towers and judged sees each hit once.
    ///
    /// Exact: the same collection and stage, cell, energy, position and time, bit for bit, the same particle, and the same
    /// numbers the file relates to the hit (<see cref="EventValues"/>, field by field, bit for bit); a hit that differs in
    /// anything is kept (made by another particle, labelled otherwise, the same background laid over the event twice, it
    /// is another hit). The first copy stays, under its own number, and takes whatever related to the others: links of
    /// every kind (truth, associations, a raw hit's, a cluster's or a track's relations) and a track point's owner. A link
    /// that then says what one of the first copy already says is kept once, so nothing refers to a copy left out; the
    /// copies' numbers, the same as its own, are left out with them. Numbers the file gives in the order of the hits,
    /// related to none, cannot be compared here: <see cref="Verdict"/> keeps each copy's place in that order. What was
    /// left out goes with the event (<see cref="EventHeader.Repeats"/>), through a file of events too, and is said where
    /// the event says what it holds (<see cref="Said"/>).
    /// </summary>
    public static class ExactRepeats
    {
        // Where they come from. Seen in the reconstruction of a calorimeter of scintillating fibres read at both ends, in
        // three events read with their simulation and the same three without it: 140 of its 636 reconstructed hits (36, 59
        // and 45) repeat another exactly, in groups of two to four, every field the same (the errors, the layer and the
        // sector too); left out, each readout cell holds one hit. Each copy comes from a raw hit of its own (its one-to-one
        // relation), and a cell's raw hits are all alike (cell, amplitude, time stamp): as many as the hits of one end in
        // that cell (its photo-electrons), in all 496 cells, while the other end's count matches in 446. Each raw hit's
        // associations name one hit of the other end, the cell's last, the same for every copy, and 108 of the 636 also a
        // hit of the first end, another for each copy; none names the fibres' simulated deposits, which do not repeat. So
        // the copies are made where the two ends are combined: once for each hit of one end, each time with the same hit of
        // the other, the cell's raw hit is written again, and the reconstruction makes a hit of each. Its clusters hold 134
        // of the 140 copies, their energies summed. Without the simulation, the file holds the same copies with no truth.
        // No other hit collection of those files repeats, but the raw hits the copies come from, nor does any cluster or
        // track, nor any hit of 12,013 frames segmented by a GNN (23 hit collections each).

        /// <summary>
        /// The event without the hits that repeat an earlier one exactly, whatever related to them on the one they repeat
        /// (<see cref="ExactRepeats"/>); the event itself when it holds none, or is null.
        /// </summary>
        public static Event LeaveOut(Event e)
        {
            if (e == null || e.Hits.Count < 2) return e;
            int[] repeats = Find(e, out int left);
            return left == 0 ? e : Without(e, repeats, left);
        }

        /// <summary>How many hits of a collection were left out of an event as exact repeats (<see cref="EventHeader.Repeats"/>).</summary>
        public static int Of(Event e, string collection) => e?.Header.Repeats?.In(collection) ?? 0;

        /// <summary>How many hits were left out of an event as exact repeats, of all its collections.</summary>
        public static int Of(Event e) => e?.Header.Repeats?.Count ?? 0;

        /// <summary>"36 exact repeats left out", "1 exact repeat left out"; empty for none.</summary>
        public static string Said(int count) =>
            count <= 0 ? string.Empty : count.ToString("N0", CultureInfo.InvariantCulture) + (count == 1 ? " exact repeat" : " exact repeats") + " left out";

        // For each hit, the earlier one it repeats exactly, or -1 (null when none does); how many do.
        private static int[] Find(Event e, out int left)
        {
            HitTable h = e.Hits;
            int n = h.Count;
            ReadOnlySpan<Stage> stage = h.Stage;
            ReadOnlySpan<int> collection = h.Collection, particle = h.Particle;
            ReadOnlySpan<ulong> cell = h.CellId;
            ReadOnlySpan<double> energy = h.Energy, time = h.Time;
            ReadOnlySpan<Vec3> position = h.Position;
            // each hit's fields summed up in one number: hits of the same number are compared field by field
            var first = new Dictionary<ulong, int>(n);
            int[] others = null;  // hits of the same number that differ, one after another from the first
            int[] repeats = null;
            Dictionary<ItemKey, List<(int Column, int Element)>> numbers = null; // found when two hits are first alike
            left = 0;
            for (int i = 0; i < n; i++)
            {
                Vec3 at = position[i];
                ulong sum = unchecked(Mix(Mix(Mix(Mix(Mix(Mix(Mix(((ulong)(uint)collection[i] << 8) | (byte)stage[i], (ulong)(uint)particle[i]), cell[i]),
                    Bits(energy[i])), Bits(time[i])), Bits(at.X)), Bits(at.Y)), Bits(at.Z)));
                if (!first.TryGetValue(sum, out int j))
                {
                    first.Add(sum, i);
                    continue;
                }
                int same = -1;
                for (int k = j; k >= 0; k = others != null ? others[k] : -1)
                {
                    Vec3 there = position[k];
                    if (collection[k] == collection[i] && stage[k] == stage[i] && particle[k] == particle[i] && cell[k] == cell[i]
                        && Bits(energy[k]) == Bits(energy[i]) && Bits(time[k]) == Bits(time[i])
                        && Bits(there.X) == Bits(at.X) && Bits(there.Y) == Bits(at.Y) && Bits(there.Z) == Bits(at.Z)
                        && SameNumbers(e, k, i, ref numbers))
                    {
                        same = k;
                        break;
                    }
                }
                if (same >= 0)
                {
                    repeats ??= Unset(n);
                    repeats[i] = same;
                    left++;
                }
                else
                {
                    others ??= Unset(n);
                    others[i] = others[j];
                    others[j] = i;
                }
            }
            return repeats;
        }

        private static int[] Unset(int n)
        {
            var all = new int[n];
            for (int i = 0; i < n; i++) all[i] = -1;
            return all;
        }

        // Whether two hits have the same numbers the file relates to them: none, or as many of each field, bit for bit,
        // in the same order. What each hit has is found once, the first time two hits are alike in everything else.
        private static bool SameNumbers(Event e, int a, int b, ref Dictionary<ItemKey, List<(int Column, int Element)>> numbers)
        {
            EventValues values = e.Header.Values;
            if (values == null || values.Columns.Count == 0) return true;
            numbers ??= NumbersOfHits(values);
            if (numbers.Count == 0) return true;
            numbers.TryGetValue(ItemKey.Of(e, ItemKind.Hit, a), out List<(int Column, int Element)> ofA);
            numbers.TryGetValue(ItemKey.Of(e, ItemKind.Hit, b), out List<(int Column, int Element)> ofB);
            int count = ofA?.Count ?? 0;
            if (count != (ofB?.Count ?? 0)) return false;
            for (int m = 0; m < count; m++)
            {
                if (ofA[m].Column != ofB[m].Column) return false;
                double[] field = values.Columns[ofA[m].Column].Values;
                if (Bits(field[ofA[m].Element]) != Bits(field[ofB[m].Element])) return false;
            }
            return true;
        }

        // The numbers the file relates to each hit: for each, the column and the element of each, column by column.
        private static Dictionary<ItemKey, List<(int Column, int Element)>> NumbersOfHits(EventValues values)
        {
            var numbers = new Dictionary<ItemKey, List<(int Column, int Element)>>();
            for (int c = 0; c < values.Columns.Count; c++)
            {
                ValueColumn column = values.Columns[c];
                if (!RelatesEach(column)) continue;
                for (int k = 0; k < column.Of.Length; k++)
                {
                    ItemKey key = column.Of[k];
                    if (key.Kind != ItemKind.Hit || !key.IsValid) continue;
                    if (!numbers.TryGetValue(key, out List<(int Column, int Element)> of)) numbers.Add(key, of = new List<(int Column, int Element)>(1));
                    of.Add((c, k));
                }
            }
            return numbers;
        }

        // A column each element of which is about an item, as its readers take it (Verdict, Truth); any other relates to none.
        private static bool RelatesEach(ValueColumn column) => column?.Of != null && column.Of.Length > 0 && column.Of.Length == column.Values?.Length;

        private static ulong Bits(double value) => unchecked((ulong)BitConverter.DoubleToInt64Bits(value));

        private static ulong Mix(ulong sum, ulong value)
        {
            unchecked
            {
                sum ^= value * 0xC2B2AE3D27D4EB4FUL;
                sum = (sum << 31) | (sum >> 33);
                return sum * 0x9E3779B97F4A7C15UL;
            }
        }

        // The event again without the hits left out, what related to each on the one it repeats.
        private static Event Without(Event e, int[] repeats, int left)
        {
            HitTable h = e.Hits;
            int n = h.Count;
            // where each hit is now (a copy left out: where the one it repeats is), and which are kept for copies
            var at = new int[n];
            var keptFor = new bool[n];
            for (int i = 0, next = 0; i < n; i++) at[i] = repeats[i] < 0 ? next++ : -1;
            for (int i = 0; i < n; i++)
                if (repeats[i] >= 0)
                {
                    at[i] = at[repeats[i]];
                    keptFor[repeats[i]] = true;
                }
            bool IsHit(ItemRef r) => r.Kind == ItemKind.Hit && r.Index >= 0 && r.Index < n;
            bool LeftOut(ItemRef r) => IsHit(r) && repeats[r.Index] >= 0;
            bool OfKept(ItemRef r) => IsHit(r) && keptFor[r.Index];
            ItemRef Moved(ItemRef r) => IsHit(r) ? new ItemRef(ItemKind.Hit, at[r.Index]) : r;

            var builder = new EventBuilder { PlacedAt = e.PlacedAt };
            ParticleTable p = e.Particles;
            for (int i = 0; i < p.Count; i++)
                builder.Add(new Particle
                {
                    Stage = p.Stage[i], Collection = e.CollectionName(ItemKind.Particle, i), Id = p.Id[i], Pdg = p.Pdg[i], Charge = p.Charge[i], Mass = p.Mass[i],
                    Status = p.Status[i], Vertex = p.Vertex[i], Momentum = p.Momentum[i], Time = p.Time[i], Endpoint = p.Endpoint[i], HasEndpoint = p.HasEndpoint[i],
                    Parent = p.Parent[i], Source = p.Source[i], TimePlaced = p.TimePlaced[i],
                });
            TrackPointTable tp = e.TrackPoints;
            for (int i = 0; i < tp.Count; i++)
                builder.Add(new TrackPoint
                {
                    Stage = tp.Stage[i], Collection = e.CollectionName(ItemKind.TrackPoint, i), Id = tp.Id[i], Position = tp.Position[i], Momentum = tp.Momentum[i],
                    HasMomentum = tp.HasMomentum[i], Time = tp.Time[i], PathLength = tp.PathLength[i], Owner = Moved(tp.Owner[i]), TimePlaced = tp.TimePlaced[i],
                });
            for (int i = 0; i < n; i++)
                if (repeats[i] < 0)
                    builder.Add(new Hit
                    {
                        Stage = h.Stage[i], Collection = e.CollectionName(ItemKind.Hit, i), Id = h.Id[i], Position = h.Position[i], Energy = h.Energy[i], Time = h.Time[i],
                        CellId = h.CellId[i], Particle = h.Particle[i],
                    });
            ClusterTable c = e.Clusters;
            for (int i = 0; i < c.Count; i++)
                builder.Add(new Cluster
                {
                    Stage = c.Stage[i], Collection = e.CollectionName(ItemKind.Cluster, i), Id = c.Id[i], Position = c.Position[i], Energy = c.Energy[i], Time = c.Time[i], Size = c.Size[i],
                });
            TrackTable t = e.Tracks;
            for (int i = 0; i < t.Count; i++)
                builder.Add(new Track
                {
                    Stage = t.Stage[i], Collection = e.CollectionName(ItemKind.Track, i), Id = t.Id[i], QOverP = t.QOverP[i], Theta = t.Theta[i], Phi = t.Phi[i],
                    D0 = t.D0[i], Z0 = t.Z0[i], Chi2 = t.Chi2[i], Ndf = t.Ndf[i], FirstPoint = t.FirstPoint[i], PointCount = t.PointCount[i],
                });

            // A link moved from a copy to the one kept is kept once when it says what another of that one already says:
            // the same collection, stage, ends and weight (a cluster's relation to two copies of a hit, say). One that
            // does not move is never left out.
            LinkTable l = e.Links;
            var said = new HashSet<(Stage, int, ItemRef, ItemRef, ulong)>();
            for (int i = 0; i < l.Count; i++)
                if (!LeftOut(l.From[i]) && !LeftOut(l.To[i]) && (OfKept(l.From[i]) || OfKept(l.To[i])))
                    said.Add((l.Stage[i], l.Collection[i], Moved(l.From[i]), Moved(l.To[i]), Bits(l.Weight[i])));
            for (int i = 0; i < l.Count; i++)
            {
                ItemRef from = Moved(l.From[i]), to = Moved(l.To[i]);
                if ((LeftOut(l.From[i]) || LeftOut(l.To[i])) && !said.Add((l.Stage[i], l.Collection[i], from, to, Bits(l.Weight[i])))) continue;
                builder.Add(new Link { Stage = l.Stage[i], Collection = e.CollectionName(ItemKind.Link, i), Id = l.Id[i], From = from, To = to, Weight = l.Weight[i] });
            }

            var collections = new List<string>(left);
            var ids = new List<long>(left);
            var kept = new List<long>(left);
            for (int i = 0; i < n; i++)
                if (repeats[i] >= 0)
                {
                    collections.Add(e.CollectionName(ItemKind.Hit, i));
                    ids.Add(h.Id[i]);
                    kept.Add(h.Id[repeats[i]]);
                }
            EventHeader header = e.Header;
            header.Values = ValuesWithout(e, header.Values, repeats);
            header.Repeats = RepeatsLeftOut.Joined(header.Repeats, new RepeatsLeftOut(collections, ids, kept));
            builder.Header = header;
            return builder.Build();
        }

        // The numbers the file relates to the copies left out go with them: they are the copy kept's own (Find compares
        // them), so none is lost and none is left of no item. The fields of a collection lose the same elements, and stay
        // in step. Columns that relate to no item, or to no copy, stay as they are.
        private static EventValues ValuesWithout(Event e, EventValues values, int[] repeats)
        {
            if (values == null || values.Columns.Count == 0) return values;
            HashSet<ItemKey> copies = null;
            List<ValueColumn> columns = null;
            for (int c = 0; c < values.Columns.Count; c++)
            {
                ValueColumn column = values.Columns[c];
                if (!RelatesEach(column)) continue;
                if (copies == null)
                {
                    copies = new HashSet<ItemKey>();
                    for (int i = 0; i < repeats.Length; i++)
                        if (repeats[i] >= 0) copies.Add(ItemKey.Of(e, ItemKind.Hit, i));
                }
                int kept = 0;
                foreach (ItemKey key in column.Of)
                    if (!copies.Contains(key)) kept++;
                if (kept == column.Of.Length) continue;
                var of = new ItemKey[kept];
                var numbers = new double[kept];
                for (int k = 0, m = 0; k < column.Of.Length; k++)
                    if (!copies.Contains(column.Of[k]))
                    {
                        of[m] = column.Of[k];
                        numbers[m++] = column.Values[k];
                    }
                columns ??= new List<ValueColumn>(values.Columns);
                columns[c] = new ValueColumn { Collection = column.Collection, Field = column.Field, Values = numbers, Of = of };
            }
            return columns == null ? values : new EventValues(columns);
        }
    }
}
