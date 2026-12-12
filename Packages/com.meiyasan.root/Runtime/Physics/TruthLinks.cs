using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RootView.Physics
{
    /// <summary>
    /// What an event's links say: which reconstructed item stands for which truth item, as the file's
    /// association (or link) collections give it. A link is read either way round, so a particle
    /// finds its tracks and a track its particle. A link of one item alone (the file does not hold the
    /// other), and one between two items of the reconstruction (what a particle or a track is made of),
    /// is none of these. The links of each item are found once for an event, in one pass over its links.
    /// </summary>
    public static class TruthLinks
    {
        /// <summary>The items linked to <paramref name="item"/>, of one kind (or of any, if null), with their weights.</summary>
        public static List<(ItemRef Item, double Weight)> Of(Event e, ItemRef item, ItemKind? kind = null)
        {
            var found = new List<(ItemRef, double)>();
            if (e == null || !item.IsValid) return found;
            LinkTable l = e.Links;
            foreach (int i in LinksOf(e, item))
            {
                ItemRef other = l.From[i].Equals(item) ? l.To[i] : l.From[i];
                if (kind == null || other.Kind == kind.Value) found.Add((other, l.Weight[i]));
            }
            return found;
        }

        /// <summary>The indices of the items of one kind linked to an item.</summary>
        public static HashSet<int> IndicesOf(Event e, ItemRef item, ItemKind kind)
        {
            var found = new HashSet<int>();
            if (e == null || !item.IsValid) return found;
            LinkTable l = e.Links;
            foreach (int i in LinksOf(e, item))
            {
                ItemRef other = l.From[i].Equals(item) ? l.To[i] : l.From[i];
                if (other.Kind == kind) found.Add(other.Index);
            }
            return found;
        }

        /// <summary>
        /// The truth links of an item (<see cref="IsTruthLink"/>), by their places in the event's links, in their order, each
        /// once; empty when it has none.
        /// </summary>
        public static ReadOnlySpan<int> LinksOf(Event e, ItemRef item)
        {
            if (e == null || !item.IsValid || e.Links.Count == 0) return ReadOnlySpan<int>.Empty;
            Index index = IndexOf(e);
            int kind = (int)item.Kind;
            if (kind < 0 || kind >= index.Start.Length) return ReadOnlySpan<int>.Empty;
            int[] start = index.Start[kind];
            if (start == null || item.Index + 1 >= start.Length) return ReadOnlySpan<int>.Empty;
            return new ReadOnlySpan<int>(index.Links[kind], start[item.Index], start[item.Index + 1] - start[item.Index]);
        }

        /// <summary>How many items of a kind have at least one link.</summary>
        public static int Matched(Event e, ItemKind kind)
        {
            if (e == null || e.Links.Count == 0) return 0;
            Index index = IndexOf(e);
            int k = (int)kind;
            int[] start = k >= 0 && k < index.Start.Length ? index.Start[k] : null;
            if (start == null) return 0;
            int n = 0;
            for (int i = 0; i + 1 < start.Length; i++)
                if (start[i + 1] > start[i]) n++;
            return n;
        }

        /// <summary>Whether a link of the event pairs two items, one of them not the reconstruction's.</summary>
        public static bool IsTruthLink(Event e, int link)
        {
            LinkTable l = e.Links;
            ItemRef from = l.From[link], to = l.To[link];
            return from.IsValid && to.IsValid && !(OfReconstruction(e, from) && OfReconstruction(e, to));
        }

        // Whether an item is the reconstruction's: a track, a cluster, or a particle or hit of the reconstruction stage.
        private static bool OfReconstruction(Event e, ItemRef item)
        {
            switch (item.Kind)
            {
                case ItemKind.Track:
                case ItemKind.Cluster: return true;
                case ItemKind.Particle: return item.Index < e.Particles.Count && e.Particles.Stage[item.Index] == Stage.Reconstruction;
                case ItemKind.Hit: return item.Index < e.Hits.Count && e.Hits.Stage[item.Index] == Stage.Reconstruction;
                default: return false;
            }
        }

        // ---- each item's links, found once for an event ----

        // For each kind of item (by its number), where each item's truth links begin among Links (the item's are from Start[i]
        // to Start[i + 1]); null for a kind no truth link names.
        private sealed class Index
        {
            public readonly int[][] Start = new int[6][];
            public readonly int[][] Links = new int[6][];
        }

        private static readonly ConditionalWeakTable<Event, Index> indexes = new ConditionalWeakTable<Event, Index>();

        private static Index IndexOf(Event e) => indexes.GetValue(e, Build);

        private static Index Build(Event e)
        {
            var index = new Index();
            LinkTable l = e.Links;
            var truth = new bool[l.Count];
            // whether an end names an item the event holds (a link to one it does not is read as none)
            bool Held(ItemRef r) => r.IsValid && (int)r.Kind < index.Start.Length && r.Kind != ItemKind.Link && r.Index < e.Count(r.Kind);
            void Room(ItemRef r)
            {
                if (index.Start[(int)r.Kind] == null) index.Start[(int)r.Kind] = new int[e.Count(r.Kind) + 1];
            }
            for (int i = 0; i < l.Count; i++)
            {
                truth[i] = IsTruthLink(e, i) && Held(l.From[i]) && Held(l.To[i]);
                if (!truth[i]) continue;
                Room(l.From[i]);
                Room(l.To[i]);
            }
            // how many each item has, then where each item's begin, then the links in their order
            void Count(ItemRef r) => index.Start[(int)r.Kind][r.Index + 1]++;
            for (int i = 0; i < l.Count; i++)
            {
                if (!truth[i]) continue;
                Count(l.From[i]);
                if (!l.To[i].Equals(l.From[i])) Count(l.To[i]);
            }
            for (int k = 0; k < index.Start.Length; k++)
            {
                int[] start = index.Start[k];
                if (start == null) continue;
                for (int i = 1; i < start.Length; i++) start[i] += start[i - 1];
                index.Links[k] = new int[start[start.Length - 1]];
            }
            var next = new int[index.Start.Length][];
            for (int k = 0; k < next.Length; k++)
                if (index.Start[k] != null) next[k] = (int[])index.Start[k].Clone();
            void Put(ItemRef r, int link) => index.Links[(int)r.Kind][next[(int)r.Kind][r.Index]++] = link;
            for (int i = 0; i < l.Count; i++)
            {
                if (!truth[i]) continue;
                Put(l.From[i], i);
                if (!l.To[i].Equals(l.From[i])) Put(l.To[i], i);
            }
            return index;
        }
    }
}
