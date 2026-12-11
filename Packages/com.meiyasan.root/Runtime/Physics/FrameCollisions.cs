using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RootView.Physics
{
    /// <summary>
    /// The collisions of an event, worked out once for it. A time frame of an event builder holds microseconds of
    /// beam crossings: several collisions, the background about them, and a candidate whose hits a reconstruction
    /// put into collisions (<see cref="Verdict"/>).
    ///
    /// When its own collisions start (<see cref="Starts"/>): its own final-state primaries close in time, and of
    /// them the event's own, its impact (<see cref="Impact"/>): with a segmentation, the start of the true collision
    /// matched to the reconstruction's collision that holds the most hits; else the first that enough of the hits of
    /// its collisions follow.
    /// And the collisions a reconstruction separated its hits into, or, without a segmentation, those its truth
    /// names (<see cref="Collisions"/>): each a group by what belongs to it, not by time — its hits, the particles
    /// of the true collision matched to it and what they made, the reconstruction's tracks and particles linked to
    /// them — with its time and its vertex. Nothing of any one experiment here.
    /// </summary>
    public sealed class FrameCollisions
    {
        /// <summary>Own primaries further apart in time than this, ns, start another collision.</summary>
        public const double StartGapNs = 5;
        /// <summary>The hits of the collisions that follow a start: from this long before it, ns…</summary>
        public const double HitsBeforeNs = 5;
        /// <summary>…to this long after it, ns.</summary>
        public const double HitsAfterNs = 25;
        /// <summary>How many hits of the collisions must follow a start for it to be the event's own (without a segmentation to say which), at least.</summary>
        public const int LeastHits = 3;
        /// <summary>…and at least this share of those that follow the start most followed: a start a few stray hits follow is not the one the hits were found for.</summary>
        public const double LeastShareOfHits = 0.1;
        /// <summary>How long a collision's group lasts at least, ns: its particles fly out through the detector (as long as its hits are taken to follow it).</summary>
        public const double FlightNs = HitsAfterNs;
        /// <summary>The share of the births of a collision's particles its group reaches to: the rest are stragglers.</summary>
        public const double LastShare = 0.99;
        /// <summary>The narrowest window about a collision, ns.</summary>
        public const double NarrowestNs = 1;
        /// <summary>How near a hit must lie to the path of a collision's particle to be taken for one of its, cm (when it names no particle).</summary>
        public const double NearPathCm = 30;
        /// <summary>
        /// What a nanosecond between a hit and a point of a path weighs against a centimetre between them, cm/ns, when the path
        /// nearest a hit is sought: about the speed of light, so that a path passing a hit's place long before or after the hit
        /// does not take it (the far-forward detectors lie on the paths of several collisions, tens of ns apart).
        /// </summary>
        public const double NearPathCmPerNs = 30;
        /// <summary>
        /// How far in time from a hit a point of a path may be for the path to take the hit, ns. A hit's time is taken both as
        /// it is and as a readout may give it, less the time light takes to come from the interaction point (the nearer of
        /// the two): a tracker 6 m down the beam that gives its hits so is 20 ns off the paths otherwise.
        /// </summary>
        public const double NearPathNs = 10;
        private const double LightCmPerNs = 29.9792458;

        /// <summary>A start of the event's own collisions: its own final-state primaries close in time.</summary>
        public sealed class Start
        {
            /// <summary>When it starts: its first primary's time, ns.</summary>
            public double Time;
            /// <summary>Its first primary (the particle's index), whose vertex is where it happens.</summary>
            public int Primary;
            /// <summary>Where it happens, cm.</summary>
            public Vec3 Vertex;
            /// <summary>How many hits of the collisions follow it (<see cref="HitsBeforeNs"/> to <see cref="HitsAfterNs"/>).</summary>
            public int CollisionHits;
            /// <summary>Its primaries, by their index, in time.</summary>
            public readonly List<int> Primaries = new List<int>();
        }

        /// <summary>One collision of the event: a group of hits and particles, with its time and its vertex.</summary>
        public sealed class Collision
        {
            /// <summary>Its number: the reconstruction's (1, 2, 3…), or, without a segmentation, the truth's.</summary>
            public int Number;
            /// <summary>Whether it is one the reconstruction made (else one the truth names).</summary>
            public bool OfSegmentation;
            /// <summary>The truth's collision matched to it (<see cref="Truth.Slots"/>: 1, 2, 3…); 0 when it cannot be said.</summary>
            public int TrueCollision;
            /// <summary>Its process, as the truth names it; empty when not known.</summary>
            public string Process = string.Empty;
            /// <summary>When it happens, ns: its own primaries' start; else when its first hits were made.</summary>
            public double Time = double.NaN;
            /// <summary>Whether <see cref="Time"/> and <see cref="Vertex"/> are its own primaries'.</summary>
            public bool HasVertex;
            /// <summary>Where it happens, cm (while <see cref="HasVertex"/>).</summary>
            public Vec3 Vertex;
            /// <summary>
            /// The first and last time of its group, ns: from its first hit (or its time; with <see cref="HasVertex"/>, no earlier
            /// than <see cref="HitsBeforeNs"/> before its time) to its last hit, or its particles' last births, and at least
            /// <see cref="FlightNs"/> after its time.
            /// </summary>
            public double First = double.NaN, Last = double.NaN;
            /// <summary>How many hits and particles belong to it.</summary>
            public int Hits, Particles;

            /// <summary>How far its group reaches from its time, before or after, ns: the widest window about it needs no more.</summary>
            public double Reach => Math.Max(0, Math.Max(Time - First, Last - Time));

            /// <summary>
            /// The window of time about it, ns: <paramref name="halfWidth"/> before and after its time, within its group's
            /// first and last time; its group whole when the half-width is 0 or less (or reaches as far).
            /// </summary>
            public (double From, double To) Window(double halfWidth)
            {
                (double from, double to) = !(halfWidth > 0) || halfWidth >= Reach ? (First, Last) : (Math.Max(First, Time - halfWidth), Math.Min(Last, Time + halfWidth));
                // a window of no width holds no clock: the narrowest is a nanosecond about its time
                return to - from >= NarrowestNs ? (from, to) : (Time - NarrowestNs / 2, Time + NarrowestNs / 2);
            }
        }

        /// <summary>When the event's own collisions start, in time; empty when it has no own final-state primary with a time.</summary>
        public IReadOnlyList<Start> Starts => starts;
        /// <summary>The start that is the event's own (its impact), by its place in <see cref="Starts"/>; -1 when the impact is not a start's.</summary>
        public int ImpactStart { get; private set; } = -1;
        /// <summary>When the event's collision happens, ns (<see cref="EventFilter.ImpactTime"/>).</summary>
        public double Impact { get; private set; }

        private readonly List<Start> starts = new List<Start>();
        private readonly Event e;
        private readonly VerdictLayout layout;
        private readonly GeneratorStatusCode code;
        private List<Collision> collisions;
        // what each item belongs to: a collision's place in the list + 1; -1 a collision not in it (the truth's, matched to
        // none of the reconstruction's); 0 none that can be said
        private int[] hitOf, particleOf, trackOf, clusterOf;

        private static readonly ConditionalWeakTable<Event, FrameCollisions> known = new ConditionalWeakTable<Event, FrameCollisions>();

        /// <summary>The collisions of an event, with the scene's layout (<see cref="Verdict.Layout"/>) and scheme (<see cref="Truth.Code"/>); worked out once for each.</summary>
        public static FrameCollisions Of(Event e)
        {
            if (e == null) e = Event.Empty;
            VerdictLayout layout = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            lock (known)
            {
                if (known.TryGetValue(e, out FrameCollisions kept))
                {
                    if (ReferenceEquals(kept.layout, layout) && ReferenceEquals(kept.code, code)) return kept;
                    known.Remove(e);
                }
                var made = new FrameCollisions(e, layout, code);
                known.Add(e, made);
                return made;
            }
        }

        /// <summary>Forgets what was worked out for an event: what its particles are, or where they come from, changed.</summary>
        internal static void Forget(Event e)
        {
            if (e == null) return;
            lock (known) known.Remove(e);
        }

        private FrameCollisions(Event e, VerdictLayout layout, GeneratorStatusCode code)
        {
            this.e = e;
            this.layout = layout;
            this.code = code;
            if (e.IsEmpty) return;
            // with a segmentation, whose collisions say the impact, the truth first: it says which particles are background, and
            // what each of the generator's is, which the starts ask (without one, the truth is asked for later, as before)
            Verdict verdict = VerdictOf();
            if (verdict != null && verdict.HasSegmentation) TruthOf();
            FindStarts();
            Impact = FindImpact();
        }

        // ---- the starts and the impact ----

        /// <summary>
        /// Whether a particle is one of the event's own final-state primaries: the simulation's; in an event with background
        /// merged into it, the generator's too, whatever the background's do — never what a reconstruction made of it, whose
        /// particles hold no time of their own.
        /// </summary>
        public static bool IsOwnPrimary(Event e, int i)
        {
            ParticleTable p = e.Particles;
            bool own = p.Stage[i] == Stage.Simulation || (e.HasBackground && p.Stage[i] == Stage.Generator);
            return own && p.Status[i] == ParticleStatus.Primary && p.Source[i] == 0 && !double.IsNaN(p.Time[i]);
        }

        private void FindStarts()
        {
            ParticleTable p = e.Particles;
            var own = new List<int>();
            for (int i = 0; i < p.Count; i++)
                if (IsOwnPrimary(e, i)) own.Add(i);
            if (own.Count == 0) return;
            own.Sort((a, b) => p.Time[a] != p.Time[b] ? p.Time[a].CompareTo(p.Time[b]) : a.CompareTo(b));
            Start open = null;
            double last = double.NegativeInfinity;
            foreach (int i in own)
            {
                if (open == null || p.Time[i] - last > StartGapNs)
                {
                    open = new Start { Time = p.Time[i], Primary = i, Vertex = p.Vertex[i] };
                    starts.Add(open);
                }
                open.Primaries.Add(i);
                last = p.Time[i];
            }
            // the hits of the collisions that follow each start
            List<double> hits = CollisionHitTimes();
            foreach (Start s in starts)
                s.CollisionHits = CountWithin(hits, s.Time - HitsBeforeNs, s.Time + HitsAfterNs);
        }

        // The times of the hits of the event's collisions, sorted: those its reconstruction put in one, and those its file
        // says truly belong to one (as EventFilter.CollisionTimes has them); empty when it says neither.
        private List<double> CollisionHitTimes()
        {
            var times = new List<double>();
            Verdict verdict = VerdictOf();
            if (verdict == null || (!verdict.HasSegmentation && !verdict.HasTrueSlots)) return times;
            for (int i = 0; i < e.Hits.Count; i++)
            {
                double t = e.Hits.Time[i];
                if (double.IsNaN(t) || (verdict.SlotOf(e, i) < 1 && verdict.TrueSlotOf(e, i) < 1)) continue;
                times.Add(t);
            }
            times.Sort();
            return times;
        }

        private static int CountWithin(List<double> sorted, double from, double to)
        {
            int low = LowerBound(sorted, from), n = 0;
            for (int k = low; k < sorted.Count && sorted[k] <= to; k++) n++;
            return n;
        }

        private static int LowerBound(List<double> sorted, double value)
        {
            int low = 0, high = sorted.Count;
            while (low < high)
            {
                int mid = (low + high) / 2;
                if (sorted[mid] < value) low = mid + 1;
                else high = mid;
            }
            return low;
        }

        // When the event's collision happens. Its own collisions' starts: with a segmentation, the start of the true collision
        // matched to the reconstruction's collision that holds the most of its hits (the next busiest if that one has none);
        // else the first that at least LeastHits hits of the collisions follow, and a tenth of those the busiest start has (a
        // frame's first collision is not always the candidate's: the one the hits were found for may come tens of ns later,
        // and a few stray hits follow many a start); the first, when none is followed so, or nothing says which hits are the
        // collisions'. Without an own primary: where its hits (or, without hits, its track points) are densest, the start of
        // the 100 ns that hold the most of them; else its first item.
        private double FindImpact()
        {
            if (starts.Count > 0)
            {
                ImpactStart = 0;
                int busiest = 0;
                foreach (Start s in starts) busiest = Math.Max(busiest, s.CollisionHits);
                if (busiest > 0)
                {
                    double least = Math.Max(LeastHits, LeastShareOfHits * busiest);
                    for (int k = 0; k < starts.Count; k++)
                        if (starts[k].CollisionHits >= least)
                        {
                            ImpactStart = k;
                            break;
                        }
                }
                // (what grouping the collisions falls back on for one with no time of its own; the segmentation's says last)
                Impact = starts[ImpactStart].Time;
                int segmented = StartOfBusiestCollision();
                if (segmented >= 0) ImpactStart = segmented;
                return starts[ImpactStart].Time;
            }
            double impact = double.NaN;
            ReadOnlySpan<double> from = e.Hits.Count > 0 ? e.Hits.Time : e.TrackPoints.Time;
            var times = new List<double>(from.Length);
            foreach (double t in from) if (!double.IsNaN(t)) times.Add(t);
            times.Sort();
            int best = 0;
            for (int low = 0, high = 0; low < times.Count; low++)
            {
                while (high < times.Count && times[high] <= times[low] + 100) high++;
                if (high - low > best) { best = high - low; impact = times[low]; }
            }
            return double.IsNaN(impact) ? e.TimeFirst : impact;
        }

        // With a segmentation: the start of the true collision matched to the reconstruction's collision that holds the most of
        // its hits (the first such start: the collision's own primaries begin there), or of the next busiest if that one is
        // matched to none or none of its primaries starts one; -1 without a segmentation, or when no start is any of theirs.
        private int StartOfBusiestCollision()
        {
            Verdict verdict = VerdictOf();
            if (verdict == null || !verdict.HasSegmentation) return -1;
            Truth truth = TruthOf();
            if (truth == null) return -1;
            IReadOnlyList<Collision> all = Collisions;
            if (all.Count == 0) return -1;
            var held = new int[all.Count];
            for (int i = 0; i < e.Hits.Count; i++)
                if (e.Hits.Stage[i] == Stage.Reconstruction && hitOf[i] >= 1) held[hitOf[i] - 1]++;
            var order = new List<int>();
            for (int k = 0; k < all.Count; k++) order.Add(k);
            order.Sort((a, b) => held[a] != held[b] ? held[b].CompareTo(held[a]) : a.CompareTo(b));
            foreach (int k in order)
            {
                int c = all[k].TrueCollision;
                if (c < 1 || held[k] == 0) continue;
                for (int s = 0; s < starts.Count; s++)
                    foreach (int i in starts[s].Primaries)
                        if (i < truth.Slots.Length && truth.Slots[i] == c) return s;
            }
            return -1;
        }

        // The event's truth with the scheme it was worked out with (the scene's is the one every layer asks for: kept for the
        // last event asked about); null without a scheme or a process. Worked out once.
        private Truth TruthOf()
        {
            if (truthKnown) return knownTruth;
            truthKnown = true;
            Truth of = code == null ? null : ReferenceEquals(code, Truth.Code) ? Truth.Of(e) : Truth.Of(e, code);
            return knownTruth = of != null && of.HasProcess ? of : null;
        }

        private Truth knownTruth;
        private bool truthKnown;

        // The event's verdict with the layout it was worked out with; null without one. Read once.
        private Verdict VerdictOf()
        {
            if (verdictKnown) return knownVerdict;
            verdictKnown = true;
            return knownVerdict = layout != null ? Verdict.Of(e, layout) : null;
        }

        private Verdict knownVerdict;
        private bool verdictKnown;

        /// <summary>The own primary the impact is the start of (the particle's index); -1 when the impact is not a start's.</summary>
        public int ImpactPrimary => ImpactStart >= 0 ? starts[ImpactStart].Primary : -1;

        // ---- the collisions ----

        /// <summary>
        /// The collisions of the event, in their order: those its reconstruction put hits in (by their number), or,
        /// without a segmentation, those its truth names (<see cref="Truth"/>). Worked out when first asked for.
        /// </summary>
        public IReadOnlyList<Collision> Collisions
        {
            get
            {
                if (collisions == null) Group();
                return collisions;
            }
        }

        /// <summary>
        /// The collision an item belongs to: its place in <see cref="Collisions"/> + 1 (1, 2, 3…); -1 a collision not
        /// among them (one the truth names that none of the reconstruction's was matched to); 0 none that can be said
        /// (the background, the detector's noise, what was rejected or not scored, what nothing links to a collision).
        /// </summary>
        public int CollisionOf(ItemKind kind, int index)
        {
            if (collisions == null) Group();
            int[] of;
            switch (kind)
            {
                case ItemKind.Hit: of = hitOf; break;
                case ItemKind.Particle: of = particleOf; break;
                case ItemKind.Track: of = trackOf; break;
                case ItemKind.Cluster: of = clusterOf; break;
                default: return 0;
            }
            return of != null && index >= 0 && index < of.Length ? of[index] : 0;
        }

        private void Group()
        {
            collisions = new List<Collision>();
            HitTable hits = e.Hits;
            ParticleTable p = e.Particles;
            hitOf = new int[hits.Count];
            particleOf = new int[p.Count];
            trackOf = new int[e.Tracks.Count];
            clusterOf = new int[e.Clusters.Count];
            if (e.IsEmpty) return;
            Verdict verdict = VerdictOf();
            if (verdict != null && !verdict.HasSegmentation) verdict = null;
            Truth truth = TruthOf();

            // the truth's collision of each of its collisions: matched to the reconstruction's, or each its own
            var trueOf = new Dictionary<int, int>(); // the truth's collision → place in the list + 1
            if (verdict != null)
            {
                var numbers = new SortedSet<int>();
                for (int i = 0; i < hits.Count; i++)
                {
                    int slot = verdict.SlotOf(e, i);
                    if (slot >= 1) numbers.Add(slot);
                }
                Dictionary<int, int> matched = truth != null ? MatchToTruth(verdict, truth, numbers) : new Dictionary<int, int>();
                var place = new Dictionary<int, int>();
                foreach (int number in numbers)
                {
                    matched.TryGetValue(number, out int c);
                    collisions.Add(new Collision { Number = number, OfSegmentation = true, TrueCollision = c, Process = ProcessOf(truth, c) });
                    place[number] = collisions.Count;
                    if (c > 0) trueOf[c] = collisions.Count;
                }
                for (int i = 0; i < hits.Count; i++)
                    if (hits.Stage[i] == Stage.Reconstruction)
                    {
                        int slot = verdict.SlotOf(e, i);
                        hitOf[i] = slot >= 1 && place.TryGetValue(slot, out int at) ? at : 0;
                    }
            }
            else if (truth != null && truth.Processes.Count >= 2)
                for (int c = 1; c <= truth.Processes.Count; c++)
                {
                    collisions.Add(new Collision { Number = c, TrueCollision = c, Process = ProcessOf(truth, c) });
                    trueOf[c] = collisions.Count;
                }
            if (collisions.Count == 0) return;

            // the particles of the truth's collisions (what the simulation made of them is theirs: Truth), and the hits
            // of a particle that the reconstruction did not put in a collision of its own (the simulation's)
            if (truth != null)
            {
                for (int i = 0; i < p.Count && i < truth.Slots.Length; i++)
                {
                    int c = truth.Slots[i];
                    if (c >= 1 && !p.IsBackground(i)) particleOf[i] = trueOf.TryGetValue(c, out int at) ? at : -1;
                }
                for (int i = 0; i < hits.Count; i++)
                {
                    if (verdict != null && hits.Stage[i] == Stage.Reconstruction) continue;
                    int particle = hits.Particle[i];
                    if (particle >= 0 && particle < particleOf.Length) hitOf[i] = particleOf[particle];
                }
            }
            // the reconstruction's tracks, particles and clusters: by what the file links them to
            Linked();

            // each one's time and vertex: its own primaries' start; else when its first hits were made
            foreach (Collision c in collisions)
            {
                if (c.TrueCollision <= 0) continue;
                int first = -1;
                for (int i = 0; i < p.Count && i < truth.Slots.Length; i++)
                    if (truth.Slots[i] == c.TrueCollision && p.Stage[i] != Stage.Reconstruction && p.Status[i] == ParticleStatus.Primary && p.Source[i] == 0 && !double.IsNaN(p.Time[i])
                        && (first < 0 || p.Time[i] < p.Time[first]))
                        first = i;
                if (first < 0) continue;
                c.Time = p.Time[first];
                c.Vertex = p.Vertex[first];
                c.HasVertex = true;
            }
            var times = new List<double>[collisions.Count];
            for (int k = 0; k < times.Length; k++) times[k] = new List<double>();
            for (int i = 0; i < hits.Count; i++)
            {
                int at = hitOf[i];
                if (at < 1) continue;
                collisions[at - 1].Hits++;
                if (!double.IsNaN(hits.Time[i])) times[at - 1].Add(hits.Time[i]);
            }
            for (int i = 0; i < p.Count; i++)
                if (particleOf[i] >= 1) collisions[particleOf[i] - 1].Particles++;
            // when its particles were made (what the reconstruction made of them aside): its showers and decays
            var flight = new List<double>[collisions.Count];
            for (int k = 0; k < flight.Length; k++) flight[k] = new List<double>();
            for (int i = 0; i < p.Count; i++)
                if (particleOf[i] >= 1 && p.Stage[i] != Stage.Reconstruction && !double.IsNaN(p.Time[i])) flight[particleOf[i] - 1].Add(p.Time[i]);
            for (int k = 0; k < collisions.Count; k++)
            {
                Collision c = collisions[k];
                List<double> t = times[k], f = flight[k];
                t.Sort();
                f.Sort();
                // without primaries, when its first hits were made: a tenth of them, so that one stray early hit does not say
                // it; without hits, when its particles were first made
                if (double.IsNaN(c.Time) && t.Count > 0) c.Time = t[t.Count / 10];
                if (double.IsNaN(c.Time) && f.Count > 0) c.Time = f[0];
                if (double.IsNaN(c.Time)) c.Time = Impact;
                // from its first hit (a hit's time is measured, and may come a little before it: with its own primaries' time,
                // no more than HitsBeforeNs before it, as an earlier hit cannot be its) to its last hit, or the last of its
                // particles made but a hundredth (a slow neutron's capture microseconds later is a straggler, not its group's),
                // and at least as long as its particles take to fly through the detector (FlightNs)
                c.First = t.Count > 0 ? Math.Min(t[0], c.Time) : c.Time;
                if (c.HasVertex) c.First = Math.Max(c.First, c.Time - HitsBeforeNs);
                c.Last = Math.Max(t.Count > 0 ? t[t.Count - 1] : c.Time, c.Time + FlightNs);
                if (f.Count > 0) c.Last = Math.Max(c.Last, f[(int)(LastShare * (f.Count - 1))]);
            }
        }

        private static string ProcessOf(Truth truth, int c) =>
            truth != null && c >= 1 && c <= truth.Processes.Count ? truth.Processes[c - 1] ?? string.Empty : string.Empty;

        // Each number of the reconstruction to the truth's collision (Truth.Slots) it stands for. With the true collision of
        // each hit in the reconstruction's file, its number to the true collision it shares the most hits with, and that
        // one, which the file numbers its own way, to the truth's collision its hits lie on; else its own hits to the truth's
        // collision they lie on. A hit lies on the collision of the particle it names, else of the particle whose path
        // passes nearest in space and time (within NearPathCm and NearPathNs). Each matched once at most, the largest share first.
        private Dictionary<int, int> MatchToTruth(Verdict verdict, Truth truth, SortedSet<int> numbers)
        {
            HitTable hits = e.Hits;
            var groups = new Dictionary<int, List<int>>(); // the hits that say each number's collision
            Dictionary<int, int> toTrue = null;
            if (verdict.HasTrueSlots)
            {
                var common = new Dictionary<(int, int), int>();
                var byTrue = new Dictionary<int, List<int>>();
                for (int i = 0; i < hits.Count; i++)
                {
                    int slot = verdict.SlotOf(e, i), t = verdict.TrueSlotOf(e, i);
                    if (t < 1) continue;
                    if (!byTrue.TryGetValue(t, out List<int> l)) byTrue[t] = l = new List<int>();
                    l.Add(i);
                    if (slot < 1) continue;
                    common.TryGetValue((slot, t), out int n);
                    common[(slot, t)] = n + 1;
                }
                toTrue = Match(common);
                foreach (KeyValuePair<int, int> pair in toTrue)
                    if (byTrue.TryGetValue(pair.Value, out List<int> l)) groups[pair.Key] = l;
            }
            foreach (int number in numbers)
            {
                if (groups.ContainsKey(number)) continue;
                var l = new List<int>();
                for (int i = 0; i < hits.Count; i++)
                    if (verdict.SlotOf(e, i) == number) l.Add(i);
                groups[number] = l;
            }
            var votes = new Dictionary<(int, int), int>();
            PathGrid grid = null;
            foreach (KeyValuePair<int, List<int>> group in groups)
                foreach (int i in group.Value)
                {
                    int c = CollisionOfHit(truth, i, ref grid);
                    if (c < 1) continue;
                    votes.TryGetValue((group.Key, c), out int n);
                    votes[(group.Key, c)] = n + 1;
                }
            return Match(votes);
        }

        // The truth's collision a hit lies on: its particle's; else that of the particle whose path passes nearest, in space and
        // time. 0: none.
        private int CollisionOfHit(Truth truth, int i, ref PathGrid grid)
        {
            int particle = e.Hits.Particle[i];
            if (particle >= 0 && particle < truth.Slots.Length) return truth.Slots[particle];
            if (grid == null) grid = new PathGrid(e, truth);
            return grid.Nearest(e.Hits.Position[i], e.Hits.Time[i]);
        }

        // Each first to a second, the largest share first (then the lower first, then the lower second); each matched once at most.
        private static Dictionary<int, int> Match(Dictionary<(int, int), int> shared)
        {
            var pairs = new List<KeyValuePair<(int A, int B), int>>();
            foreach (KeyValuePair<(int, int), int> pair in shared) pairs.Add(new KeyValuePair<(int A, int B), int>(pair.Key, pair.Value));
            pairs.Sort((x, y) => x.Value != y.Value ? y.Value.CompareTo(x.Value) : x.Key.A != y.Key.A ? x.Key.A.CompareTo(y.Key.A) : x.Key.B.CompareTo(y.Key.B));
            var matched = new Dictionary<int, int>();
            var taken = new HashSet<int>();
            foreach (KeyValuePair<(int A, int B), int> pair in pairs)
            {
                if (matched.ContainsKey(pair.Key.A) || taken.Contains(pair.Key.B)) continue;
                matched[pair.Key.A] = pair.Key.B;
                taken.Add(pair.Key.B);
            }
            return matched;
        }

        // The reconstruction's tracks and particles, and the clusters: the collision of what the file links them to (hits,
        // particles), the most linked; none when they link to nothing of a collision.
        private void Linked()
        {
            LinkTable links = e.Links;
            if (links.Count == 0) return;
            var votes = new Dictionary<ItemRef, Dictionary<int, double>>();
            void Vote(ItemRef item, ItemRef other, double weight)
            {
                if (!item.IsValid || !(item.Kind == ItemKind.Track || item.Kind == ItemKind.Cluster
                                       || (item.Kind == ItemKind.Particle && item.Index < e.Particles.Count && e.Particles.Stage[item.Index] == Stage.Reconstruction))) return;
                int of = other.IsValid ? OfItem(other) : 0;
                if (of == 0) return;
                if (!votes.TryGetValue(item, out Dictionary<int, double> by)) votes[item] = by = new Dictionary<int, double>();
                by.TryGetValue(of, out double w);
                by[of] = w + (weight > 0 ? weight : 1);
            }
            for (int k = 0; k < links.Count; k++)
            {
                Vote(links.From[k], links.To[k], links.Weight[k]);
                Vote(links.To[k], links.From[k], links.Weight[k]);
            }
            foreach (KeyValuePair<ItemRef, Dictionary<int, double>> item in votes)
            {
                int best = 0;
                double most = 0;
                foreach (KeyValuePair<int, double> by in item.Value)
                    if (by.Value > most || (by.Value == most && by.Key < best)) { most = by.Value; best = by.Key; }
                int index = item.Key.Index;
                switch (item.Key.Kind)
                {
                    case ItemKind.Track: if (index < trackOf.Length) trackOf[index] = best; break;
                    case ItemKind.Cluster: if (index < clusterOf.Length) clusterOf[index] = best; break;
                    case ItemKind.Particle: if (index < particleOf.Length && particleOf[index] == 0) particleOf[index] = best; break;
                }
            }
        }

        // What an item a link points at belongs to, by what was found before the links: a hit, or a particle not the reconstruction's.
        private int OfItem(ItemRef item)
        {
            switch (item.Kind)
            {
                case ItemKind.Hit: return item.Index < hitOf.Length ? hitOf[item.Index] : 0;
                case ItemKind.Particle:
                    return item.Index < particleOf.Length && e.Particles.Stage[item.Index] != Stage.Reconstruction ? particleOf[item.Index] : 0;
                default: return 0;
            }
        }

        // The points of the paths of the truth's collisions' particles, with their times, in cells: which collision's path
        // passes nearest a point at a time.
        private sealed class PathGrid
        {
            private const double Cell = 10; // cm
            private readonly Dictionary<(long, long, long), List<(Vec3 At, double Time, int Collision)>> cells = new Dictionary<(long, long, long), List<(Vec3, double, int)>>();

            public PathGrid(Event e, Truth truth)
            {
                TrackPointTable points = e.TrackPoints;
                ParticleTable p = e.Particles;
                for (int k = 0; k < points.Count; k++)
                {
                    ItemRef owner = points.Owner[k];
                    if (owner.Kind != ItemKind.Particle || owner.Index < 0 || owner.Index >= truth.Slots.Length || p.IsBackground(owner.Index)) continue;
                    int c = truth.Slots[owner.Index];
                    if (c < 1) continue;
                    (long, long, long) key = Key(points.Position[k]);
                    if (!cells.TryGetValue(key, out List<(Vec3, double, int)> l)) cells[key] = l = new List<(Vec3, double, int)>();
                    l.Add((points.Position[k], points.Time[k], c));
                }
            }

            private static (long, long, long) Key(Vec3 x) => ((long)Math.Floor(x.X / Cell), (long)Math.Floor(x.Y / Cell), (long)Math.Floor(x.Z / Cell));

            // The collision of the path that passes nearest a point at a time: of the points within NearPathCm and NearPathNs, the
            // one with the least distance + NearPathCmPerNs × the time between (the distance alone where either time is not
            // known); 0 none.
            public int Nearest(Vec3 at, double time)
            {
                if (cells.Count == 0 || double.IsNaN(at.X)) return 0;
                (long x, long y, long z) = Key(at);
                int reach = (int)Math.Ceiling(NearPathCm / Cell), found = 0;
                double best = double.PositiveInfinity;
                for (long dx = -reach; dx <= reach; dx++)
                for (long dy = -reach; dy <= reach; dy++)
                for (long dz = -reach; dz <= reach; dz++)
                {
                    if (!cells.TryGetValue((x + dx, y + dy, z + dz), out List<(Vec3 At, double Time, int Collision)> l)) continue;
                    foreach ((Vec3 point, double when, int c) in l)
                    {
                        double d = (point - at).Magnitude;
                        if (!(d < NearPathCm)) continue;
                        // the time between, as the hit's time is given or less light's flight from the interaction point
                        double dt = Math.Min(Math.Abs(time - when), Math.Abs(time - (when - point.Magnitude / LightCmPerNs)));
                        if (dt > NearPathNs) continue;
                        double rank = double.IsNaN(dt) ? d : d + NearPathCmPerNs * dt;
                        if (rank < best) { best = rank; found = c; }
                    }
                }
                return found;
            }
        }
    }
}
