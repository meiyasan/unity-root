using System;
using System.Collections.Generic;

namespace RootView.Rendering
{
    /// <summary>
    /// Where each solid a detector draws sits in its placement tree: the placed volumes met on the way down
    /// from the world to it — its part (a daughter of the world), the volume placed in that part, and so on
    /// down to the solid's own placement. What a click goes down through, one level at a time, as Unity opens
    /// nested prefabs; and what a level picked out is drawn from.
    ///
    /// Made during the walk that draws the detector (<see cref="DetectorRenderer"/>), which goes depth first,
    /// so that the solids a placed volume holds come one after another. Only the placed volumes holding
    /// something drawn are kept, five numbers each (the walk of a large detector meets many more that hold
    /// nothing). Once the solids are in the order they are kept in, each placed volume's are one run of that
    /// order (<see cref="FirstSolid"/>, <see cref="SolidCount"/>): a level is drawn, or looked through, by
    /// going over its run. A placed volume is called a place here, and numbered from 0.
    /// </summary>
    public sealed class PlacementTree
    {
        private readonly List<int> nodes = new List<int>(), parents = new List<int>(), depths = new List<int>();
        private int[] first = Array.Empty<int>(), count = Array.Empty<int>(), placeOf = Array.Empty<int>();
        // Where the walk is: at each depth, the node there and its place (-1 while nothing under it is drawn).
        private readonly List<int> wayNodes = new List<int>(), wayPlaces = new List<int>();

        /// <summary>How many places are kept: the placed volumes holding something drawn.</summary>
        public int Count => nodes.Count;

        /// <summary>How many solids the tree was finished with (see <see cref="Finish"/>).</summary>
        public int Solids => placeOf.Length;

        /// <summary>True once <see cref="Finish"/> found every place's solids to be one run of the order they are kept in.</summary>
        public bool Runs { get; private set; } = true;

        // ---- made during the walk ----------------------------------------------------------------

        /// <summary>
        /// The walk has come to a placed volume: <paramref name="node"/>, an index into the bundle's nodes (-1
        /// for the world), at <paramref name="depth"/> (0 the world, 1 a part, 2 what is placed in a part, …).
        /// What the walk left at that depth and below is behind it.
        /// </summary>
        public void Enter(int depth, int node)
        {
            if (depth < 0) return;
            while (wayNodes.Count <= depth)
            {
                wayNodes.Add(-1);
                wayPlaces.Add(-1);
            }
            wayNodes[depth] = node;
            wayPlaces[depth] = -1;
        }

        /// <summary>
        /// A solid is drawn where the walk is, at <paramref name="depth"/>: its own place, made now with those
        /// above it that were not made yet. The world drawn as itself (depth 0: it is all there is) is a part of
        /// its own, at depth 1.
        /// </summary>
        public int Drawn(int depth)
        {
            if (depth <= 0) return Make(-1, -1, 1);
            int above = -1;
            for (int k = 1; k <= depth && k < wayNodes.Count; k++)
            {
                if (wayPlaces[k] < 0) wayPlaces[k] = Make(wayNodes[k], above, k);
                above = wayPlaces[k];
            }
            return above;
        }

        private int Make(int node, int parent, int depth)
        {
            nodes.Add(node);
            parents.Add(parent);
            depths.Add(depth);
            return nodes.Count - 1;
        }

        /// <summary>
        /// The solids in the order they are kept in, each given by the place <see cref="Drawn"/> gave it: each
        /// place's run of them is found. The walk's own order does, as does any that keeps the order of the walk
        /// among the solids of each part (the renderer groups them by part).
        /// </summary>
        public void Finish(int[] placeOfSolid)
        {
            placeOf = placeOfSolid ?? Array.Empty<int>();
            first = new int[nodes.Count];
            count = new int[nodes.Count];
            for (int p = 0; p < first.Length; p++) first[p] = -1;
            Runs = true;
            for (int s = 0; s < placeOf.Length; s++)
                for (int p = placeOf[s]; p >= 0 && p < nodes.Count; p = parents[p])
                {
                    if (first[p] < 0) first[p] = s;
                    else if (first[p] + count[p] != s) Runs = false;
                    count[p]++;
                }
            wayNodes.Clear();
            wayPlaces.Clear();
            nodes.TrimExcess();
            parents.TrimExcess();
            depths.TrimExcess();
        }

        // ---- read ----------------------------------------------------------------------------------

        /// <summary>The bundle node that put a place's volume there (an index into the bundle's nodes); -1 for the world drawn as itself.</summary>
        public int Node(int place) => nodes[place];

        /// <summary>The place a place is in; -1 for a part.</summary>
        public int Parent(int place) => parents[place];

        /// <summary>How deep a place is: 1 for a part (a daughter of the world), 2 for what is placed in a part, and so on.</summary>
        public int Depth(int place) => depths[place];

        /// <summary>The first of the solids within a place: they are a run of the order the solids are kept in.</summary>
        public int FirstSolid(int place) => first[place];

        /// <summary>How many solids are drawn within a place.</summary>
        public int SolidCount(int place) => count[place];

        /// <summary>A solid's own place: the placement it is drawn by; -1 for no such solid.</summary>
        public int PlaceOf(int solid) => solid >= 0 && solid < placeOf.Length ? placeOf[solid] : -1;

        /// <summary>
        /// The solid a place draws itself: the one solid within it, when that solid's own placement is the place
        /// (a leaf of the tree: a solid's own place, or a part drawn as one solid, nothing it holds being drawn at
        /// that level of detail); -1 for a place whose solids are those of what it holds, or for none. (A volume
        /// drawn stands for what it holds, which is then not drawn: a place drawing a solid holds no other.)
        /// </summary>
        public int SolidOf(int place) =>
            place >= 0 && place < first.Length && count[place] == 1 && placeOf[first[place]] == place ? first[place] : -1;

        /// <summary>Whether a solid is within a place: in its run.</summary>
        public bool Holds(int place, int solid) =>
            place >= 0 && place < first.Length && first[place] >= 0 && solid >= first[place] && solid < first[place] + count[place];

        /// <summary>The place at <paramref name="depth"/> on the way down to <paramref name="place"/> (itself at its own depth); -1 if it is not that deep.</summary>
        public int Above(int place, int depth)
        {
            while (place >= 0 && depths[place] > depth) place = parents[place];
            return place >= 0 && depths[place] == depth ? place : -1;
        }

        /// <summary>The place one level below <paramref name="place"/> on the way down to <paramref name="solid"/>; -1 if the solid is not within it, or is its own.</summary>
        public int Below(int place, int solid) => Holds(place, solid) ? Above(placeOf[solid], depths[place] + 1) : -1;

        /// <summary>The places on the way down to <paramref name="place"/>: its part first, itself last (none for -1).</summary>
        public void Chain(int place, List<int> into)
        {
            into.Clear();
            for (int p = place; p >= 0; p = parents[p]) into.Add(p);
            into.Reverse();
        }

        /// <summary>
        /// The place reached going down from <paramref name="place"/> by <paramref name="names"/>, one level a
        /// name (a place's name as <paramref name="nameOf"/> says it): as deep as they lead.
        /// <paramref name="matched"/> says how many of them were found.
        /// </summary>
        public int Along(int place, IReadOnlyList<string> names, Func<int, string> nameOf, out int matched)
        {
            matched = 0;
            if (place < 0 || place >= first.Length || names == null || nameOf == null) return place;
            foreach (string name in names)
            {
                int found = -1;
                // the places one level below, each once: from one to the end of its run
                for (int s = first[place]; s >= 0 && s < first[place] + count[place];)
                {
                    int below = Below(place, s);
                    if (below < 0) break; // a solid's own place: nothing below it
                    if (nameOf(below) == name)
                    {
                        found = below;
                        break;
                    }
                    s = first[below] + count[below];
                }
                if (found < 0) break;
                place = found;
                matched++;
            }
            return place;
        }

        /// <summary>
        /// How deep a click on a solid picks, given what of its detector is selected, one level a click as Unity
        /// opens nested prefabs. <paramref name="selected"/>: null when nothing of the detector is selected, empty
        /// when the detector itself is, else the places from its part down to the level picked.
        /// <paramref name="under"/>: the places from the part of the solid clicked down to the solid's own.
        /// Returns how many of <paramref name="under"/> the click goes down: 0 the detector itself, 1 the part,
        /// and so on to under.Count, the solid itself. Within what is picked the click goes one level deeper (on
        /// the picked solid it stays); elsewhere it picks the level just below the deepest the two share — another
        /// part, that part; a sibling volume, that sibling.
        /// </summary>
        public static int NextLevel(IReadOnlyList<int> selected, IReadOnlyList<int> under)
        {
            if (selected == null || under == null || under.Count == 0) return 0;
            int shared = 0;
            while (shared < selected.Count && shared < under.Count && selected[shared] == under[shared]) shared++;
            return Math.Min(shared + 1, under.Count);
        }
    }
}
