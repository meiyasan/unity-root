using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace RootView.Physics
{
    /// <summary>
    /// The candidates of one time frame laid over one another, as one event. An event builder cuts a frame of time into
    /// candidates whose windows overlap (<see cref="VerdictLayout.CandidatesPerFrame"/>: the header's number is
    /// frame × that + candidate); the overlay is made of the candidates the player keeps (<see cref="EventPlayer.Events"/>),
    /// so that the editor and a build show the same for the same list.
    ///
    /// Each item keeps its candidate and its index there (<see cref="CandidateOf"/>, <see cref="LocalIndex"/>); each hit its
    /// own candidate's slots (an indexed <see cref="Verdict"/>). An item several candidates hold, the same to the last bit, is
    /// drawn once (<see cref="Shows"/>): the lit candidate's copy, else that of the first candidate shown; the others are
    /// left out by the filter, and stay in the event.
    ///
    /// The cursors (<see cref="LitCandidate"/>, <see cref="LitCollision"/>) light one candidate or one collision of the event
    /// shown: they grey the rest and hide nothing. Both go back to all when another event is shown. Nothing of any one
    /// experiment here.
    /// </summary>
    public sealed class FrameOverlay
    {
        // ---- the switches and the cursors ----

        private static bool on;

        /// <summary>Whether the player shows the frame of the candidate it is on, its candidates laid over one another, and steps frame by frame.</summary>
        public static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                EventPlayer.ShowAgain();
            }
        }

        /// <summary>The candidate lit, by its place in <see cref="Candidates"/> of the overlay shown; -1: all of them.</summary>
        public static int LitCandidate { get; private set; } = -1;

        /// <summary>The collision lit, its place + 1 in <see cref="FrameCollisions.Collisions"/> of <see cref="Target"/>; 0: all of them.</summary>
        public static int LitCollision { get; private set; }

        // the event the cursors are for: they are let go when another is shown
        private static Event cursorsFor;

        /// <summary>
        /// Lights one candidate of the overlay shown (its place in <see cref="Candidates"/>), the rest grey; -1, a candidate
        /// left out (<see cref="Hidden"/>) or a place it does not have: all. The collision lit is let go.
        /// </summary>
        public static void LightCandidate(Event shown, int place)
        {
            Adopt(shown);
            FrameOverlay overlay = Of(shown);
            LitCandidate = overlay != null && place >= 0 && place < overlay.Candidates.Count && !Hidden(overlay.Candidates[place]) ? place : -1;
            LitCollision = 0;
            EventQueue.NotifyStyleChanged();
        }

        /// <summary>Lights a kept event, if it is one of the candidates of the overlay shown; else all of them.</summary>
        public static void LightCandidateOf(Event shown, Event candidate)
        {
            FrameOverlay overlay = Of(shown);
            LightCandidate(shown, overlay != null ? overlay.PlaceOf(candidate) : -1);
        }

        /// <summary>Lights the next candidate shown (or the one before): all, the first, …, the last, all again.</summary>
        public static void StepCandidate(Event shown, int step)
        {
            FrameOverlay overlay = Of(shown);
            if (overlay == null || step == 0) return;
            IReadOnlyList<int> visible = overlay.Visible;
            int lit = CandidateLitIn(shown);
            int n = visible.Count + 1, at = 0; // 0: all; k: visible[k - 1]
            for (int k = 0; k < visible.Count; k++)
                if (visible[k] == lit) at = k + 1;
            at = ((at + step) % n + n) % n;
            LightCandidate(shown, at == 0 ? -1 : visible[at - 1]);
        }

        /// <summary>
        /// Lights one collision of <see cref="Target"/> (its place + 1 in <see cref="FrameCollisions.Collisions"/>), what is not
        /// of it grey; 0, or a number it does not have: all. Refused (all) in an overlay with no candidate lit.
        /// </summary>
        public static void LightCollision(Event shown, int number)
        {
            Adopt(shown);
            Event target = Target(shown);
            LitCollision = target != null && !target.IsEmpty && number >= 1 && number <= FrameCollisions.Of(target).Collisions.Count ? number : 0;
            EventQueue.NotifyStyleChanged();
        }

        /// <summary>
        /// The cursors kept only for the event shown (<see cref="EventQueue.Push"/>): another event, both go back to all. The
        /// overlay of the same frame made again (a candidate placed again, another read) keeps its candidate lit.
        /// </summary>
        internal static void KeepCursorsOnlyFor(Event shown)
        {
            if (ReferenceEquals(shown, cursorsFor)) return;
            FrameOverlay was = Of(cursorsFor), now = Of(shown);
            Event lit = was != null && LitCandidate >= 0 && LitCandidate < was.Candidates.Count ? was.Candidates[LitCandidate] : null;
            int place = lit != null && now != null && now.Frame == was.Frame && now.Merged.Header.Run == was.Merged.Header.Run
                        && string.Equals(now.Merged.Header.Source, was.Merged.Header.Source, StringComparison.Ordinal) ? now.PlaceOf(lit) : -1;
            bool same = place >= 0;
            if (!same && lit != null && now != null)
                for (int k = 0; k < now.Candidates.Count && place < 0; k++)
                    if (now.Candidates[k].Header.Number == lit.Header.Number && SameFrame(now.Candidates[k], lit)) place = k;
            cursorsFor = shown;
            LitCandidate = place >= 0 && !Hidden(now.Candidates[place]) ? place : -1;
            if (!same || LitCandidate < 0) LitCollision = 0;
        }

        // The cursors taken for an event: those of another are let go.
        private static void Adopt(Event shown)
        {
            if (ReferenceEquals(shown, cursorsFor)) return;
            cursorsFor = shown;
            LitCandidate = -1;
            LitCollision = 0;
        }

        /// <summary>The candidate lit in an event shown: its place in the overlay's <see cref="Candidates"/>; -1 all, or not an overlay.</summary>
        public static int CandidateLitIn(Event shown)
        {
            if (LitCandidate < 0 || shown == null || !ReferenceEquals(shown, cursorsFor)) return -1;
            FrameOverlay overlay = Of(shown);
            return overlay != null && LitCandidate < overlay.Candidates.Count && !Hidden(overlay.Candidates[LitCandidate]) ? LitCandidate : -1;
        }

        /// <summary>The collision lit in an event shown (place + 1 in the collisions of its <see cref="Target"/>); 0: all.</summary>
        public static int CollisionLitIn(Event shown)
        {
            if (LitCollision < 1 || shown == null || !ReferenceEquals(shown, cursorsFor)) return 0;
            return IsOverlay(shown) && CandidateLitIn(shown) < 0 ? 0 : LitCollision;
        }

        /// <summary>The event whose collisions the collision cursor lights: the candidate lit of an overlay (null with all), else the event itself.</summary>
        public static Event Target(Event shown)
        {
            FrameOverlay overlay = Of(shown);
            if (overlay == null) return shown;
            int lit = CandidateLitIn(shown);
            return lit >= 0 ? overlay.Candidates[lit] : null;
        }

        /// <summary>What the cursors make of an event, for what keeps counts by it: "o1c3k2".</summary>
        public static string StateKey(Event shown) =>
            "o" + (IsOverlay(shown) ? "1" : "0") + "c" + CandidateLitIn(shown).ToString(CultureInfo.InvariantCulture)
            + "k" + CollisionLitIn(shown).ToString(CultureInfo.InvariantCulture);

        // ---- the collisions predicted and found ----

        /// <summary>
        /// Whether a number of collisions predicted agrees with the number found: each read as the numbers it may stand for,
        /// predicted n as n alone, or n and more from <paramref name="orMore"/> on (0: every number exact); found m as m alone,
        /// or m and more where <paramref name="foundOrMore"/> (a collision of the slot that lumps the later ones). They agree
        /// when the two share a number; a prediction below 0 (not said) always agrees.
        /// </summary>
        public static bool MultiplicitiesAgree(int predicted, int orMore, int found, bool foundOrMore)
        {
            if (predicted < 0) return true;
            bool predictedOpen = orMore > 0 && predicted >= orMore;
            int low = Math.Max(predicted, found);
            long high = Math.Min(predictedOpen ? long.MaxValue : predicted, foundOrMore ? long.MaxValue : found);
            return low <= high;
        }

        /// <summary>
        /// The collisions the classifier predicts for an event (-1 not said) and those its segmentation found (its collisions
        /// of the segmentation; <c>FoundOrMore</c>: one of them is of <see cref="VerdictLayout.SlotOrMore"/> or more), and whether
        /// they agree (<see cref="MultiplicitiesAgree"/>), by the scene's layout.
        /// </summary>
        public static (int Predicted, int Found, bool FoundOrMore, bool Agree) MultiplicityOf(Event target)
        {
            VerdictLayout layout = Verdict.Layout;
            int predicted = target != null ? Verdict.Of(target)?.Multiplicity ?? -1 : -1;
            int found = 0;
            bool orMore = false;
            if (target != null && !target.IsEmpty)
                foreach (FrameCollisions.Collision c in FrameCollisions.Of(target).Collisions)
                {
                    if (!c.OfSegmentation) continue;
                    found++;
                    orMore |= layout != null && layout.SlotOrMore > 0 && c.Number >= layout.SlotOrMore;
                }
            return (predicted, found, orMore, MultiplicitiesAgree(predicted, layout?.MultiplicityOrMore ?? 0, found, orMore));
        }

        // ---- what an event is ----

        /// <summary>
        /// The frame and the candidate an event is, by its number and the scene's layout (<see cref="VerdictLayout.CandidatesPerFrame"/>);
        /// false when the layout says events are not candidates, its number is below 0, or it is an overlay.
        /// </summary>
        public static bool TryFrameOf(Event e, out long frame, out int candidate)
        {
            frame = 0;
            candidate = 0;
            int k = Verdict.Layout?.CandidatesPerFrame ?? 0;
            if (k <= 0 || e == null || e.IsEmpty || e.Header.Number < 0 || IsOverlay(e)) return false;
            // only the event builder's candidates: those its classifier labelled (a plain reconstruction's events are numbered too)
            string labels = Verdict.Layout.ClassCollection;
            if (string.IsNullOrEmpty(labels) || e.Header.Values == null || !e.Header.Values.Has(labels)) return false;
            frame = e.Header.Number / k;
            candidate = (int)(e.Header.Number % k);
            return true;
        }

        /// <summary>Whether two events are candidates of one frame: of the same file and run, and the same frame.</summary>
        public static bool SameFrame(Event a, Event b)
        {
            if (!TryFrameOf(a, out long fa, out _) || !TryFrameOf(b, out long fb, out _)) return false;
            return fa == fb && a.Header.Run == b.Header.Run && string.Equals(a.Header.Source ?? string.Empty, b.Header.Source ?? string.Empty, StringComparison.Ordinal);
        }

        // whether each event is rejected, with the layout it was read with
        private sealed class Rejection
        {
            public VerdictLayout Layout;
            public bool Rejected;
        }

        private static readonly ConditionalWeakTable<Event, Rejection> rejections = new ConditionalWeakTable<Event, Rejection>();

        /// <summary>Whether the classifier rejected a candidate (<see cref="VerdictLayout.AcceptedField"/> 0), by the scene's layout. Read once for each event.</summary>
        public static bool IsRejected(Event e)
        {
            if (e == null) return false;
            VerdictLayout layout = Verdict.Layout;
            lock (rejections)
            {
                if (rejections.TryGetValue(e, out Rejection known))
                {
                    if (ReferenceEquals(known.Layout, layout)) return known.Rejected;
                    rejections.Remove(e);
                }
                bool rejected = Verdict.AcceptedOf(e, layout) == false;
                rejections.Add(e, new Rejection { Layout = layout, Rejected = rejected });
                return rejected;
            }
        }

        /// <summary>Whether a candidate is left out: rejected, with <see cref="EventFilter.HideRejectedCandidates"/> on.</summary>
        public static bool Hidden(Event e) => EventFilter.Current.HideRejectedCandidates && IsRejected(e);

        private static readonly ConditionalWeakTable<Event, FrameOverlay> overlays = new ConditionalWeakTable<Event, FrameOverlay>();

        // the last event asked about and its overlay (asked for every item drawn, from several threads: one reference, written whole)
        private sealed class Asked
        {
            public Event Of;
            public FrameOverlay Overlay;
        }

        private static volatile Asked lastAsked;

        /// <summary>The overlay an event is (its <see cref="Merged"/>); null if it is none.</summary>
        public static FrameOverlay Of(Event e)
        {
            if (e == null) return null;
            Asked last = lastAsked;
            if (last != null && ReferenceEquals(last.Of, e)) return last.Overlay;
            overlays.TryGetValue(e, out FrameOverlay overlay);
            lastAsked = new Asked { Of = e, Overlay = overlay };
            return overlay;
        }

        /// <summary>Whether an event is a frame's candidates laid over one another.</summary>
        public static bool IsOverlay(Event e) => e != null && Of(e) != null;

        // the overlays made, by frame: one is made again only when its candidates change
        private static readonly Dictionary<(string Source, long Run, long Frame), FrameOverlay> made = new Dictionary<(string, long, long), FrameOverlay>();
        // how many frames are kept made
        private const int FramesKept = 16;

        /// <summary>
        /// The overlay of a kept candidate's frame: the candidates of the frame the player keeps, of its list
        /// (<see cref="EventPlayer.SameList"/>), the rejected among them. Null when the event is no candidate, is not kept,
        /// or is alone in its frame.
        /// </summary>
        public static FrameOverlay For(Event candidate)
        {
            if (!TryFrameOf(candidate, out long frame, out _)) return null;
            IReadOnlyList<Event> kept = EventPlayer.Events;
            var members = new List<(long Number, int At, Event Event)>();
            bool held = false;
            for (int i = 0; i < kept.Count; i++)
            {
                Event e = kept[i];
                if (!SameFrame(candidate, e) || (EventPlayer.SameList != null && !EventPlayer.SameList(candidate, e))) continue;
                members.Add((e.Header.Number, i, e));
                held |= ReferenceEquals(e, candidate);
            }
            if (!held || members.Count < 2) return null;
            members.Sort((a, b) => a.Number != b.Number ? a.Number.CompareTo(b.Number) : a.At.CompareTo(b.At));
            var candidates = new Event[members.Count];
            for (int k = 0; k < candidates.Length; k++) candidates[k] = members[k].Event;

            VerdictLayout layout = Verdict.Layout;
            var key = (candidate.Header.Source ?? string.Empty, candidate.Header.Run, frame);
            if (made.TryGetValue(key, out FrameOverlay known) && ReferenceEquals(known.layout, layout) && known.Holds(candidates)) return known;
            if (made.Count >= FramesKept) made.Clear();
            var overlay = new FrameOverlay(candidates, frame, layout);
            made[key] = overlay;
            lock (overlays)
            {
                overlays.Remove(overlay.Merged);
                overlays.Add(overlay.Merged, overlay);
            }
            lastAsked = null;
            return overlay;
        }

        // ---- one overlay ----

        /// <summary>The candidates as one event: each item's index is its index in its candidate plus the counts of those before.</summary>
        public Event Merged { get; }
        /// <summary>The frame's candidates the player keeps, by their number.</summary>
        public IReadOnlyList<Event> Candidates => candidates;
        /// <summary>The frame's number.</summary>
        public long Frame { get; }

        private readonly Event[] candidates;
        private readonly VerdictLayout layout;
        private readonly int perFrame;
        // the first index of each candidate's items, by kind (one more than the candidates: the last is the count)
        private readonly int[][] offsets = new int[KindCount][];
        // each item's group of copies across candidates (-1: none), by kind
        private readonly int[][] groups = new int[KindCount][];
        // the places of the candidates that hold each group, lowest first, by kind
        private readonly List<int>[][] holders = new List<int>[KindCount][];

        private const int KindCount = 6;

        private FrameOverlay(Event[] candidates, long frame, VerdictLayout layout)
        {
            this.candidates = candidates;
            this.layout = layout;
            perFrame = layout?.CandidatesPerFrame ?? 0;
            Frame = frame;
            Event first = candidates[0];
            var header = new EventHeader
            {
                Run = first.Header.Run, Source = first.Header.Source, Entry = first.Header.Entry, TimeOrigin = first.Header.TimeOrigin,
                Timestamp = first.Header.Timestamp, Number = frame * perFrame, Process = string.Empty, Values = null,
            };
            Merged = EventMerge.CombineAll(candidates, header);
            for (int kind = 0; kind < KindCount; kind++)
            {
                var at = new int[candidates.Length + 1];
                for (int c = 0; c < candidates.Length; c++) at[c + 1] = at[c] + candidates[c].Count((ItemKind)kind);
                offsets[kind] = at;
            }
            GiveSlots();
            FindCopies();
        }

        // whether the overlay is of these candidates, the same in the same order
        private bool Holds(Event[] those)
        {
            if (those.Length != candidates.Length) return false;
            for (int k = 0; k < those.Length; k++)
                if (!ReferenceEquals(those[k], candidates[k])) return false;
            return true;
        }

        // Each hit's slots, its own candidate's (their ids collide across candidates): an indexed verdict given to the merged event.
        private void GiveSlots()
        {
            if (layout == null) return;
            int hits = Merged.Hits.Count;
            int[] slots = null, trueSlots = null;
            int[] at = offsets[(int)ItemKind.Hit];
            for (int c = 0; c < candidates.Length; c++)
            {
                Verdict verdict = Verdict.Of(candidates[c], layout);
                if (verdict == null) continue;
                if (slots == null)
                {
                    slots = new int[hits];
                    trueSlots = new int[hits];
                    for (int i = 0; i < hits; i++) slots[i] = trueSlots[i] = -1;
                }
                for (int i = 0; i < candidates[c].Hits.Count; i++)
                {
                    slots[at[c] + i] = verdict.SlotOf(candidates[c], i);
                    trueSlots[at[c] + i] = verdict.TrueSlotOf(candidates[c], i);
                }
            }
            if (slots != null) Verdict.Attach(Merged, Verdict.Indexed(Merged, layout.Classifier, slots, trueSlots));
        }

        private static long Bits(double d) => BitConverter.DoubleToInt64Bits(d);

        // The items several candidates hold, the same to the last bit (track points go with what they are of; links are not drawn).
        private void FindCopies()
        {
            Event m = Merged;
            ParticleTable p = m.Particles;
            HitTable h = m.Hits;
            TrackTable t = m.Tracks;
            ClusterTable cl = m.Clusters;
            Group(ItemKind.Particle, i => (p.Stage[i], m.CollectionName(ItemKind.Particle, i), (long)p.Pdg[i], (long)p.Status[i],
                Bits(p.Vertex[i].X), Bits(p.Vertex[i].Y), Bits(p.Vertex[i].Z), Bits(p.Momentum[i].X), Bits(p.Momentum[i].Y), Bits(p.Momentum[i].Z), Bits(p.Time[i])));
            Group(ItemKind.Hit, i => (h.Stage[i], m.CollectionName(ItemKind.Hit, i), unchecked((long)h.CellId[i]), Bits(h.Position[i].X),
                Bits(h.Position[i].Y), Bits(h.Position[i].Z), Bits(h.Time[i]), Bits(h.Energy[i]), 0L, 0L, 0L));
            Group(ItemKind.Track, i => (t.Stage[i], m.CollectionName(ItemKind.Track, i), Bits(t.QOverP[i]), Bits(t.Theta[i]), Bits(t.Phi[i]),
                Bits(t.D0[i]), Bits(t.Z0[i]), 0L, 0L, 0L, 0L));
            Group(ItemKind.Cluster, i => (cl.Stage[i], m.CollectionName(ItemKind.Cluster, i), Bits(cl.Position[i].X), Bits(cl.Position[i].Y),
                Bits(cl.Position[i].Z), Bits(cl.Energy[i]), Bits(cl.Time[i]), 0L, 0L, 0L, 0L));
        }

        private void Group(ItemKind kind, Func<int, (Stage, string, long, long, long, long, long, long, long, long, long)> keyOf)
        {
            int[] at = offsets[(int)kind];
            int n = at[candidates.Length];
            var group = new int[n];
            var byKey = new Dictionary<(Stage, string, long, long, long, long, long, long, long, long, long), int>();
            var held = new List<List<int>>();
            for (int c = 0; c < candidates.Length; c++)
                for (int i = at[c]; i < at[c + 1]; i++)
                {
                    var key = keyOf(i);
                    if (!byKey.TryGetValue(key, out int g))
                    {
                        byKey[key] = g = held.Count;
                        held.Add(new List<int>(1));
                    }
                    group[i] = g;
                    List<int> places = held[g];
                    if (places.Count == 0 || places[places.Count - 1] != c) places.Add(c);
                }
            // a group one candidate holds alone is no copy
            for (int i = 0; i < n; i++)
                if (held[group[i]].Count < 2) group[i] = -1;
            groups[(int)kind] = group;
            holders[(int)kind] = held.ToArray();
        }

        /// <summary>A candidate's number in its frame (<see cref="EventHeader.Number"/> modulo the layout's step).</summary>
        public int CandidateNumber(int place) => perFrame > 0 ? (int)(candidates[place].Header.Number % perFrame) : 0;

        /// <summary>The place in <see cref="Candidates"/> of a kept event; -1 if it is none of them.</summary>
        public int PlaceOf(Event candidate)
        {
            for (int k = 0; k < candidates.Length; k++)
                if (ReferenceEquals(candidates[k], candidate)) return k;
            return -1;
        }

        /// <summary>The candidate an item of <see cref="Merged"/> is of: its place in <see cref="Candidates"/>; -1 for an index it does not have.</summary>
        public int CandidateOf(ItemKind kind, int index)
        {
            if ((int)kind >= KindCount) return -1;
            int[] at = offsets[(int)kind];
            if (index < 0 || index >= at[at.Length - 1]) return -1;
            int low = 0, high = candidates.Length - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (at[mid] <= index) low = mid;
                else high = mid - 1;
            }
            return low;
        }

        /// <summary>An item's index in its own candidate; -1 for an index the overlay does not have.</summary>
        public int LocalIndex(ItemKind kind, int index)
        {
            int c = CandidateOf(kind, index);
            return c < 0 ? -1 : index - offsets[(int)kind][c];
        }

        // what is drawn, with the candidate lit and the switch it was worked out with (one reference, written whole)
        private sealed class Drawn
        {
            public int Lit;
            public bool Hide;
            public bool[][] Shows;
        }

        private volatile Drawn drawn;

        /// <summary>
        /// Whether an item of <see cref="Merged"/> is drawn: false for an item of a candidate left out (<see cref="Hidden"/>),
        /// and for a copy of an item several candidates hold that is not the one drawn (the lit candidate's, else that of the
        /// first candidate shown). A track point goes with what it is of.
        /// </summary>
        public bool Shows(ItemKind kind, int index)
        {
            int lit = ReferenceEquals(Merged, cursorsFor) ? LitCandidate : -1; // (one left out is taken for all, below)
            bool hide = EventFilter.Current.HideRejectedCandidates;
            Drawn now = drawn;
            if (now == null || now.Lit != lit || now.Hide != hide) drawn = now = WorkOut(lit, hide);
            bool[] shows = (int)kind < now.Shows.Length ? now.Shows[(int)kind] : null;
            return shows == null || index < 0 || index >= shows.Length || shows[index];
        }

        private Drawn WorkOut(int lit, bool hide)
        {
            var hidden = new bool[candidates.Length];
            for (int c = 0; c < candidates.Length; c++) hidden[c] = hide && IsRejected(candidates[c]);
            if (lit >= candidates.Length || (lit >= 0 && hidden[lit])) lit = -1;
            var shows = new bool[KindCount][];
            foreach (ItemKind kind in new[] { ItemKind.Particle, ItemKind.Hit, ItemKind.Cluster, ItemKind.Track, ItemKind.Link })
            {
                int[] at = offsets[(int)kind];
                int[] group = groups[(int)kind];
                List<int>[] held = holders[(int)kind];
                // the candidate whose copy of each group is drawn
                int[] drawnBy = null;
                if (held != null)
                {
                    drawnBy = new int[held.Length];
                    for (int g = 0; g < held.Length; g++)
                    {
                        drawnBy[g] = -1;
                        if (lit >= 0 && held[g].Contains(lit)) drawnBy[g] = lit;
                        else
                            foreach (int c in held[g])
                                if (!hidden[c]) { drawnBy[g] = c; break; }
                    }
                }
                var of = new bool[at[candidates.Length]];
                for (int c = 0; c < candidates.Length; c++)
                    for (int i = at[c]; i < at[c + 1]; i++)
                        of[i] = !hidden[c] && (group == null || group[i] < 0 || drawnBy[group[i]] == c);
                shows[(int)kind] = of;
            }
            // track points with what they are of
            int[] points = offsets[(int)ItemKind.TrackPoint];
            var pointShows = new bool[points[candidates.Length]];
            ReadOnlySpan<ItemRef> owners = Merged.TrackPoints.Owner;
            for (int c = 0; c < candidates.Length; c++)
                for (int k = points[c]; k < points[c + 1]; k++)
                {
                    ItemRef owner = owners[k];
                    bool[] ownerShows = owner.IsValid && (int)owner.Kind < KindCount ? shows[(int)owner.Kind] : null;
                    pointShows[k] = ownerShows != null && owner.Index >= 0 && owner.Index < ownerShows.Length ? ownerShows[owner.Index] : !hidden[c];
                }
            shows[(int)ItemKind.TrackPoint] = pointShows;
            return new Drawn { Lit = lit, Hide = hide, Shows = shows };
        }

        /// <summary>The places in <see cref="Candidates"/> of those not left out (<see cref="Hidden"/>).</summary>
        public IReadOnlyList<int> Visible
        {
            get
            {
                var visible = new List<int>(candidates.Length);
                for (int c = 0; c < candidates.Length; c++)
                    if (!Hidden(candidates[c])) visible.Add(c);
                return visible;
            }
        }

        /// <summary>How many of the candidates are left out (<see cref="Hidden"/>).</summary>
        public int HiddenCount => candidates.Length - Visible.Count;

        /// <summary>When the frame's collision happens, ns: the first candidate shown's impact, whatever the cursors light.</summary>
        public double Impact
        {
            get
            {
                IReadOnlyList<int> visible = Visible;
                return FrameCollisions.Of(candidates[visible.Count > 0 ? visible[0] : 0]).Impact;
            }
        }
    }
}
