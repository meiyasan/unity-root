using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RootView.Physics
{
    /// <summary>
    /// The collisions of an event, read from its file once for it. A time frame of an event builder holds microseconds of
    /// beam crossings: several collisions, the background about them, and a candidate whose hits a reconstruction
    /// put into collisions (<see cref="Verdict"/>). Nothing here decides by a rule of its own which collision something
    /// belongs to: what the file says is taken, and where it says nothing, an item belongs to none.
    ///
    /// The true collisions are the candidate's, as its file numbers them: the candidate's collision k is the k-th its file
    /// lists (<see cref="VerdictLayout.CollisionsCollection"/>: when it happens and what made it) and the one a status's slot k
    /// names (<see cref="GeneratorStatusCode.SlotStep"/>: in the weight of a raw hit's link to what made it, say). A slot of 0
    /// names none: the item is of no collision of the candidate (the background, or a collision the candidate does not
    /// list), and what made it is still said (<see cref="TryOriginOfHit"/>). Where nothing lists or names one, each
    /// collision the particles' statuses name (<see cref="Truth"/>).
    ///
    /// A particle is of the collision a link's weight or its status's slot names; else of the listed collision whose stream
    /// (the class of its process, or its band of background) and time are its own, the same to <see cref="SameTimeNs"/> (what
    /// the simulation made, of its generator's ancestor's); without a list, of the collision whose process its status names,
    /// when one alone has it; else of none. A hit is of the collision its links name; of one of several they name when the
    /// file's per-hit truth (<see cref="VerdictLayout.TruthCollection"/>) gives it that one, its numbers read as the links'
    /// slots by the hits whose links name one alone; else of none (shared). A hit without such links is of its particle's.
    ///
    /// The collisions shown (<see cref="Collisions"/>): those a reconstruction separated its hits into, each matched to the
    /// true collision it shares the most hits with (none on a tie; two may be matched to the same one); without a
    /// segmentation, the true collisions. Each is a group by what belongs to it, not by time: the hits the reconstruction put
    /// in it (those it rejected or did not score are of none), the particles of its true collision and what they made, the
    /// reconstruction's tracks and particles the file links to it alone; with its time (the one the file lists; else its own
    /// primaries' start) and its vertex (its own primaries', where the event holds them).
    ///
    /// When its collisions start (<see cref="Starts"/>): each collision the file lists, at its time (none when the list is
    /// empty: the file says the candidate has none); without a list, its own final-state primaries, one start for each true
    /// collision. Of them the event's own, its impact (<see cref="Impact"/>): with a segmentation, the start of the true
    /// collision matched to the reconstruction's collision that holds the most hits; else the start of the true collision
    /// the file names the most hits of (none on a tie); else the only start there is (where the file numbers the candidate's
    /// collisions, the only one of theirs). None of several the file prefers none of: no rule of time picks one. Without a
    /// start for it, a choice of the display: where its hits (with none, the points of its paths) are densest, in the span
    /// the display sets (<see cref="EventFilter.ImpactSpanNs"/>). Nothing of any one experiment here.
    /// </summary>
    public sealed class FrameCollisions
    {
        /// <summary>The narrowest window about a collision, ns: a window of no width holds no clock.</summary>
        public const double NarrowestNs = 1;
        /// <summary>
        /// For an event with nothing to say when its collision happens (a list of its collisions that names none; without a
        /// list, no own primary; or several collisions the file prefers none of): the span of time, ns, whose start is taken
        /// for its impact where its hits (with none, the points of its paths) are densest, until the display sets another
        /// (<see cref="EventFilter.ImpactSpanNs"/>). Where to look first, a choice of the display; it says nothing of which
        /// collision anything belongs to.
        /// </summary>
        public const double BusiestSpanNs = 100;
        /// <summary>
        /// How near a particle's time must be to a listed collision's for the particle to be of it, ns. The file writes the
        /// same time twice, the list's equal to its particles' to the last bit: this only lets the two agree where one was
        /// kept as a float and the other as a double (a float of a time of some microseconds is within 0.0005 ns of it). The
        /// collisions of a frame are nanoseconds apart and more.
        /// </summary>
        public const double SameTimeNs = 0.001;
        /// <summary>
        /// The share of a reconstructed track's scored hits (those the segmentation put in a collision or rejected) that one
        /// collision must hold for the track to be of it, where no link's weight names one: 0.6, three hits in five.
        /// </summary>
        public static double TrackPurity = 0.6;

        /// <summary>A start of the event's collisions: one its file lists, or the own final-state primaries of one of them.</summary>
        public sealed class Start
        {
            /// <summary>When it starts, ns: the time the file lists; else its first primary's.</summary>
            public double Time;
            /// <summary>Its first own primary (the particle's index), whose vertex is where it happens; -1 when the event holds none of it.</summary>
            public int Primary = -1;
            /// <summary>Where it happens, cm (while <see cref="Primary"/> is one).</summary>
            public Vec3 Vertex;
            /// <summary>The true collision it is the start of (<see cref="Collision.TrueCollision"/>'s numbers: 1, 2, 3…); 0 when the file names none for its primaries.</summary>
            public int TrueCollision;
            /// <summary>How many hits the file names as its collision's.</summary>
            public int CollisionHits;
            /// <summary>Its own primaries, by their index, in time.</summary>
            public readonly List<int> Primaries = new List<int>();
        }

        /// <summary>Where a collision's time comes from.</summary>
        public enum TimeSource : byte
        {
            /// <summary>Nothing of it holds a time: the event's impact.</summary>
            Impact,
            /// <summary>Its first hit.</summary>
            Hits,
            /// <summary>When the first of its particles was made.</summary>
            Births,
            /// <summary>Its own primaries' start.</summary>
            Primaries,
            /// <summary>The time the file lists for it.</summary>
            Listed,
        }

        /// <summary>One collision of the event: a group of hits and particles, with its time and its vertex.</summary>
        public sealed class Collision
        {
            /// <summary>Its number: the reconstruction's (1, 2, 3…), or, without a segmentation, the true collision's (<see cref="TrueCollision"/>).</summary>
            public int Number;
            /// <summary>Whether it is one the reconstruction made (else a true collision).</summary>
            public bool OfSegmentation;
            /// <summary>
            /// The true collision matched to it: the candidate's collision k (the k-th the file lists, the one a status's slot k
            /// names: 1, 2, 3…); where nothing lists or names one, the truth's (<see cref="Truth.Slots"/>); 0 when none is matched.
            /// </summary>
            public int TrueCollision;
            /// <summary>Its process, as the file names it; empty when not known.</summary>
            public string Process = string.Empty;
            /// <summary>When it happens, ns: the time the file lists; else its own primaries' start; else when the first of its particles was made, or its first hit; else the impact.</summary>
            public double Time = double.NaN;
            /// <summary>Where <see cref="Time"/> comes from.</summary>
            public TimeSource TimeFrom;
            /// <summary>Whether <see cref="Vertex"/> is its own primaries' (whose time is its <see cref="Time"/>).</summary>
            public bool HasVertex;
            /// <summary>Where it happens, cm (while <see cref="HasVertex"/>).</summary>
            public Vec3 Vertex;
            /// <summary>The first and last time of its group, ns: of its time, its hits and the births of its particles.</summary>
            public double First = double.NaN, Last = double.NaN;
            /// <summary>How many hits and particles belong to it.</summary>
            public int Hits, Particles;
            /// <summary>
            /// How many hits the file ties both to its true collision and to another (their links name the two) and does not
            /// give to one of them (its per-hit truth names neither): shared, of neither of those true collisions.
            /// </summary>
            public int SharedHits;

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

        /// <summary>
        /// When the event's collisions start, in time: those its file lists (none when the list is empty); without a list, its own
        /// final-state primaries' (none when it has none with a time).
        /// </summary>
        public IReadOnlyList<Start> Starts => starts;
        /// <summary>
        /// The start that is the event's own (its impact), by its place in <see cref="Starts"/>; -1 when the impact is not a start's:
        /// the event has none, or several the file prefers none of (its impact is then where its hits are densest).
        /// </summary>
        public int ImpactStart { get; private set; } = -1;
        /// <summary>When the event's collision happens, ns (<see cref="EventFilter.ImpactTime"/>).</summary>
        public double Impact { get; private set; }
        /// <summary>The collisions the file lists for the event, collision 1 first (<see cref="Verdict.ListedCollisions"/>); null when it lists none.</summary>
        public IReadOnlyList<ListedCollision> Listed => listed;
        /// <summary>
        /// Whether the true collisions are the candidate's (<see cref="Collision.TrueCollision"/>): those its file lists, or a
        /// slot of a link's weight or a status names. Else they are the truth's, each process the particles' statuses name.
        /// </summary>
        public bool OfCandidate { get; private set; }

        private readonly List<Start> starts = new List<Start>();
        private readonly Event e;
        private readonly VerdictLayout layout;
        private readonly GeneratorStatusCode code;
        // the span the impact of an event without a start is looked for in, ns (the display's)
        private readonly double span;
        private volatile List<Collision> collisions;
        private readonly object grouping = new object();
        // whether the impact is known: a collision whose group holds no time is placed at it
        private bool impactKnown;
        // what each item belongs to: a collision's place in the list + 1; -1 a true collision none of them is matched to;
        // OfSeveral + t a true collision t several of them are matched to; 0 none the file names
        private int[] hitOf, particleOf, trackOf, clusterOf;
        // each true collision → the places (+ 1) of the collisions matched to it
        private Dictionary<int, List<int>> placesOf = new Dictionary<int, List<int>>();
        private const int OfSeveral = 1 << 24;

        private static readonly ConditionalWeakTable<Event, FrameCollisions> known = new ConditionalWeakTable<Event, FrameCollisions>();

        /// <summary>
        /// The collisions of an event, with the scene's layout (<see cref="Verdict.Layout"/>) and scheme (<see cref="Truth.Code"/>),
        /// and the display's span for an impact nothing else says (<see cref="EventFilter.ImpactSpanNs"/>); worked out once for
        /// each (the span matters only to an event whose impact is no start's).
        /// </summary>
        public static FrameCollisions Of(Event e)
        {
            if (e == null) e = Event.Empty;
            VerdictLayout layout = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            double span = EventFilter.Current.ImpactSpanNs;
            lock (known)
            {
                if (known.TryGetValue(e, out FrameCollisions kept))
                {
                    if (ReferenceEquals(kept.layout, layout) && ReferenceEquals(kept.code, code) && (kept.span.Equals(span) || kept.ImpactStart >= 0)) return kept;
                    known.Remove(e);
                }
                var made = new FrameCollisions(e, layout, code, span);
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

        private FrameCollisions(Event e, VerdictLayout layout, GeneratorStatusCode code, double span)
        {
            this.e = e;
            this.layout = layout;
            this.code = code;
            this.span = span;
            if (e.IsEmpty) return;
            ReadTruth();
            FindStarts();
            Impact = FindImpact();
            impactKnown = true;
            // the collisions grouped while the impact was looked for: those with nothing timed placed at it
            if (collisions != null) PlaceUntimed(collisions);
        }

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

        // ---- the true collisions: what the file names ----

        // A true collision: one the file lists or a slot names (the candidate's), or, without them, the truth's.
        private sealed class TrueOne
        {
            public int Number;
            public string Process = string.Empty;
            // listed: when it happens; what made it (the class or band its particles' statuses say), where known
            public bool Listed;
            public double Time = double.NaN;
            public GeneratorStatusCode.Origin Made = new GeneratorStatusCode.Origin { Class = -1 };
        }

        private readonly List<TrueOne> trueOnes = new List<TrueOne>();
        private readonly Dictionary<int, TrueOne> trueByNumber = new Dictionary<int, TrueOne>();
        // the collisions the file lists; null when it lists none
        private IReadOnlyList<ListedCollision> listed;
        // the true collision each item's links name: 0 none, its number, Several when they name more than one
        private int[] hitNamed, particleNamed, trackNamed, clusterNamed;
        private const int Several = -2;
        // the collisions the links of a hit they name several of name, by the hit
        private readonly Dictionary<int, List<int>> sharedBy = new Dictionary<int, List<int>>();
        // each item's true collision: its number, 0 none
        private int[] hitTrue, particleTrue;
        // what the links' weights say made each hit, and how many different things they say (0, 1, 2: several)
        private GeneratorStatusCode.Origin[] hitOrigin;
        private byte[] hitOrigins;

        private void ReadTruth()
        {
            Truth truth = TruthOf();
            ParticleTable p = e.Particles;
            HitTable hits = e.Hits;
            hitNamed = new int[hits.Count];
            particleNamed = new int[p.Count];
            trackNamed = new int[e.Tracks.Count];
            clusterNamed = new int[e.Clusters.Count];
            hitOrigin = new GeneratorStatusCode.Origin[hits.Count];
            hitOrigins = new byte[hits.Count];

            // the links whose weight holds a status: what made each item they link; with a slot of 1 or more, the candidate's
            // collision it is of, and what made that collision; a slot of 0, none of the candidate's
            var classes = new Dictionary<int, Dictionary<int, int>>(); // a slot → the classes named with it, as often as named
            void Named(int slot, int c)
            {
                if (!classes.TryGetValue(slot, out Dictionary<int, int> of)) classes[slot] = of = new Dictionary<int, int>();
                of.TryGetValue(c, out int n);
                of[c] = n + 1;
            }
            LinkTable links = e.Links;
            for (int k = 0; k < links.Count; k++)
            {
                if (!Decodes(links.Weight[k], out GeneratorStatusCode.Origin o)) continue;
                MadeBy(links.From[k], o);
                MadeBy(links.To[k], o);
                if (o.Slot < 1) continue;
                Name(links.From[k], o.Slot);
                Name(links.To[k], o.Slot);
                Named(o.Slot, o.Class);
            }
            // a status that names a slot itself (a scheme whose generator statuses hold the collision of the frame)
            if (truth != null)
                for (int i = 0; i < p.Count && i < truth.Origins.Length; i++)
                    if (truth.Origins[i].Slot >= 1) Named(truth.Origins[i].Slot, truth.Origins[i].Class);

            // the candidate's collisions: those the file lists (collision k the k-th) and those a slot names; without them,
            // the truth's, each process its particles' statuses name
            listed = code != null ? Verdict.ListedCollisions(e, layout) : null;
            var numbers = new SortedSet<int>(classes.Keys);
            if (listed != null)
                for (int k = 1; k <= listed.Count; k++) numbers.Add(k);
            foreach (int number in numbers)
            {
                var one = new TrueOne { Number = number };
                if (listed != null && number <= listed.Count)
                {
                    one.Listed = true;
                    one.Time = listed[number - 1].Time;
                    if (listed[number - 1].Status > 0) one.Made = code.Decode(listed[number - 1].Status);
                }
                else
                {
                    // what the statuses naming it say made it, the most named (the least class on a tie)
                    int best = -1, most = 0;
                    foreach (KeyValuePair<int, int> c in classes[number])
                        if (c.Key >= 0 && (c.Value > most || (c.Value == most && c.Key < best))) { most = c.Value; best = c.Key; }
                    one.Made = new GeneratorStatusCode.Origin { Class = best };
                }
                if (one.Made.Known && code != null) one.Process = code.Name(one.Made);
                trueOnes.Add(one);
            }
            bool candidate = trueOnes.Count > 0 || listed != null;
            OfCandidate = candidate;
            if (!candidate && truth != null)
                for (int c = 1; c <= truth.Processes.Count; c++)
                    trueOnes.Add(new TrueOne { Number = c, Process = truth.Processes[c - 1] ?? string.Empty });
            foreach (TrueOne one in trueOnes) trueByNumber[one.Number] = one;
            // a hit whose links name several: the one of them the file's per-hit truth gives it, where it gives one
            GiveSharedHitsTheirTruth();

            // each particle's true collision, then each hit's
            ParticlesTrue(truth, candidate);
            hitTrue = new int[hits.Count];
            for (int i = 0; i < hits.Count; i++)
            {
                if (hitNamed[i] != 0)
                {
                    hitTrue[i] = Math.Max(0, hitNamed[i]);
                    continue;
                }
                int particle = hits.Particle[i];
                if (particle >= 0 && particle < particleTrue.Length) hitTrue[i] = particleTrue[particle];
            }
        }

        // Each particle's true collision: the one a link's weight names for it (of none when they name several); else the one its
        // status's slot names; else, of the candidate's collisions, the listed one whose stream and time are its own (with a
        // list), or the one alone whose process its status names (without); else, of the truth's, its own. What the simulation
        // made is of its generator's ancestor's; the background, and what nothing ties to one, of none.
        private void ParticlesTrue(Truth truth, bool candidate)
        {
            ParticleTable p = e.Particles;
            particleTrue = new int[p.Count];
            // without a list: the candidate's collision of each process, where one alone has it (Several: more than one)
            var ofClass = new Dictionary<int, int>();
            if (listed == null)
                foreach (TrueOne one in trueOnes)
                    if (one.Made.Class > 0) ofClass[one.Made.Class] = ofClass.ContainsKey(one.Made.Class) ? Several : one.Number;

            // a generator's particle (or one with no ancestor to follow) by what the file says of it
            int Own(int i)
            {
                if (p.IsBackground(i) || truth == null || i >= truth.Origins.Length) return 0;
                GeneratorStatusCode.Origin o = truth.Origins[i];
                if (o.Slot >= 1) return o.Slot;
                if (!candidate) return i < truth.Slots.Length ? truth.Slots[i] : 0;
                if (!o.Known) return 0;
                if (listed != null)
                {
                    int found = 0;
                    foreach (TrueOne one in trueOnes)
                        if (one.Listed && SameStream(o, one.Made) && Math.Abs(p.Time[i] - one.Time) <= SameTimeNs)
                            found = found == 0 ? one.Number : Several;
                    return Math.Max(0, found);
                }
                return o.Class > 0 && ofClass.TryGetValue(o.Class, out int number) ? Math.Max(0, number) : 0;
            }

            // each particle once: what a link names; the reconstruction's left to its links (Linked); the simulation's, its
            // line of ancestors up to the generator's particle it comes from
            const int Unknown = int.MinValue;
            for (int i = 0; i < p.Count; i++) particleTrue[i] = Unknown;
            var chain = new List<int>();
            for (int i = 0; i < p.Count; i++)
            {
                if (particleTrue[i] != Unknown) continue;
                chain.Clear();
                int at = i, of = 0;
                while (true)
                {
                    if (particleTrue[at] != Unknown) { of = particleTrue[at]; break; }
                    if (particleNamed[at] != 0) { of = Math.Max(0, particleNamed[at]); chain.Add(at); break; }
                    if (p.Stage[at] == Stage.Reconstruction) { of = 0; chain.Add(at); break; }
                    chain.Add(at);
                    int parent = p.Parent[at];
                    bool follow = p.Stage[at] == Stage.Simulation && parent >= 0 && parent < p.Count && p.Stage[parent] != Stage.Reconstruction
                                  && chain.Count < 4096;
                    if (!follow)
                    {
                        // the generator's particle the line comes from, or the first of it (what the file cuts off is of none)
                        of = Own(at);
                        break;
                    }
                    at = parent;
                }
                foreach (int c in chain)
                    particleTrue[c] = p.Stage[c] == Stage.Reconstruction || p.IsBackground(c) ? 0 : of;
            }
        }

        // Whether two origins say the same stream: the same class of process, or the same band of background.
        private static bool SameStream(GeneratorStatusCode.Origin a, GeneratorStatusCode.Origin b) =>
            a.Known && b.Known && a.Class == b.Class && (a.Class != 0 || a.Band == b.Band);

        // Whether a link's weight is a status the scheme reads, of what made the item it links: a whole number with the
        // candidate's collision (its number in the slot), a process or a band of background. It names a collision when its
        // slot is 1 or more. A weight that is a share (0.75), or the plain 1 of a link, is no status.
        private bool Decodes(double weight, out GeneratorStatusCode.Origin origin)
        {
            origin = default;
            if (code == null || code.SlotStep <= 0 || !(weight >= 1) || weight > int.MaxValue || weight != Math.Floor(weight)) return false;
            origin = code.Decode((int)weight);
            return origin.Slot >= 1 || origin.Known;
        }

        // What a link's weight says made a hit.
        private void MadeBy(ItemRef item, GeneratorStatusCode.Origin o)
        {
            if (!item.IsValid || item.Kind != ItemKind.Hit || item.Index >= hitOrigins.Length) return;
            int i = item.Index;
            if (hitOrigins[i] == 0)
            {
                hitOrigin[i] = o;
                hitOrigins[i] = 1;
            }
            else if (hitOrigins[i] == 1)
            {
                GeneratorStatusCode.Origin was = hitOrigin[i];
                if (was.Slot != o.Slot || was.Class != o.Class || was.Band != o.Band || was.Code != o.Code) hitOrigins[i] = 2;
            }
        }

        /// <summary>
        /// What the file says made a hit, read from its links' weights with the scheme: the candidate's collision it was made in
        /// (<see cref="GeneratorStatusCode.Origin.Slot"/>: its number, the k-th the file lists; 0 none of the candidate's), its
        /// stream (the class of a process, or a band of background) and the generator's code of the particle. A slot of 0 with
        /// the class of a process: a collision the candidate does not list. False when no link's weight says it, or its links
        /// say different things.
        /// </summary>
        public bool TryOriginOfHit(int hit, out GeneratorStatusCode.Origin origin)
        {
            origin = default;
            if (hitOrigins == null || hit < 0 || hit >= hitOrigins.Length || hitOrigins[hit] != 1) return false;
            origin = hitOrigin[hit];
            return true;
        }

        // An item a link names the collision of.
        private void Name(ItemRef item, int number)
        {
            if (!item.IsValid) return;
            int[] named;
            switch (item.Kind)
            {
                case ItemKind.Hit: named = hitNamed; break;
                case ItemKind.Particle: named = particleNamed; break;
                case ItemKind.Track: named = trackNamed; break;
                case ItemKind.Cluster: named = clusterNamed; break;
                default: return;
            }
            if (item.Index >= named.Length) return;
            int was = named[item.Index];
            named[item.Index] = was == 0 || was == number ? number : Several;
            if (item.Kind != ItemKind.Hit || was == 0 || was == number) return;
            // a hit its links tie to several: which, for each collision to say how many it shares
            if (!sharedBy.TryGetValue(item.Index, out List<int> those)) sharedBy[item.Index] = those = new List<int> { was };
            if (!those.Contains(number)) those.Add(number);
        }

        /// <summary>
        /// The true collision of a hit, as the file names it: the candidate's collision its links name (of several, the one the
        /// file's per-hit truth gives it), or, without such links, its particle's (<see cref="Collision.TrueCollision"/>'s
        /// numbers); 0 none, or several its links name and the truth gives none of (shared).
        /// </summary>
        public int TrueCollisionOfHit(int hit) => hitTrue != null && hit >= 0 && hit < hitTrue.Length ? hitTrue[hit] : 0;

        /// <summary>
        /// How many hits the links name several collisions of and the file's per-hit truth (<see cref="VerdictLayout.TruthCollection"/>)
        /// gives none of them: shared by them, and of none. A hit the truth gives one of them is that one's.
        /// </summary>
        public int SharedHits => sharedBy.Count;

        // The hits whose links name several of the candidate's collisions, each given the one of them the file's per-hit truth
        // names. The truth numbers the collisions in its own way (a split candidate's own collision is its 1): a number of it is
        // the links' slot that all its hits whose links name one slot alone are in, when no other number is that slot's. A hit
        // the truth gives 0, or a collision its links do not name, stays shared, of none.
        private void GiveSharedHitsTheirTruth()
        {
            if (sharedBy.Count == 0) return;
            Verdict verdict = VerdictOf();
            if (verdict == null || !verdict.HasTrueSlots) return;
            var slotOf = new Dictionary<int, int>(); // a number of the truth → the links' slot of its hits; Several when they are in several
            for (int i = 0; i < hitNamed.Length; i++)
            {
                if (hitNamed[i] < 1) continue;
                int number = verdict.TrueSlotOf(e, i);
                if (number < 1) continue;
                slotOf[number] = !slotOf.TryGetValue(number, out int was) || was == hitNamed[i] ? hitNamed[i] : Several;
            }
            var numbersOf = new Dictionary<int, int>(); // how many numbers of the truth each slot is
            foreach (int slot in slotOf.Values)
                if (slot >= 1) numbersOf[slot] = numbersOf.TryGetValue(slot, out int n) ? n + 1 : 1;
            var given = new List<int>();
            foreach (KeyValuePair<int, List<int>> shared in sharedBy)
            {
                int number = verdict.TrueSlotOf(e, shared.Key);
                if (number < 1 || !slotOf.TryGetValue(number, out int slot) || slot < 1 || numbersOf[slot] != 1 || !shared.Value.Contains(slot)) continue;
                hitNamed[shared.Key] = slot;
                given.Add(shared.Key);
            }
            foreach (int hit in given) sharedBy.Remove(hit);
        }

        // ---- the starts and the impact ----

        // The collisions the file lists, each at its time, with its own primaries (none when the list is empty: the file says the
        // candidate has none, whatever primaries of other collisions the event holds); without a list, the own primaries, a
        // start for each true collision (and one for those of none the file names). In time.
        private void FindStarts()
        {
            ParticleTable p = e.Particles;
            var own = new List<int>();
            for (int i = 0; i < p.Count; i++)
                if (IsOwnPrimary(e, i)) own.Add(i);
            own.Sort((a, b) => p.Time[a] != p.Time[b] ? p.Time[a].CompareTo(p.Time[b]) : a.CompareTo(b));
            var byCollision = new Dictionary<int, Start>();
            if (listed != null)
            {
                foreach (TrueOne one in trueOnes)
                {
                    if (!one.Listed || double.IsNaN(one.Time)) continue;
                    var s = new Start { Time = one.Time, TrueCollision = one.Number };
                    byCollision[one.Number] = s;
                    starts.Add(s);
                }
                foreach (int i in own)
                {
                    if (!byCollision.TryGetValue(particleTrue[i], out Start s)) continue;
                    if (s.Primary < 0)
                    {
                        s.Primary = i;
                        s.Vertex = p.Vertex[i];
                    }
                    s.Primaries.Add(i);
                }
            }
            else
                foreach (int i in own)
                {
                    int of = particleTrue[i];
                    if (!byCollision.TryGetValue(of, out Start s))
                    {
                        byCollision[of] = s = new Start { Time = p.Time[i], Primary = i, Vertex = p.Vertex[i], TrueCollision = of };
                        starts.Add(s);
                    }
                    s.Primaries.Add(i);
                }
            starts.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.TrueCollision.CompareTo(b.TrueCollision));
            // the hits the file names as each start's collision's
            var named = new Dictionary<int, int>();
            foreach (int t in hitTrue)
                if (t >= 1)
                {
                    named.TryGetValue(t, out int n);
                    named[t] = n + 1;
                }
            foreach (Start s in starts)
                if (s.TrueCollision >= 1 && named.TryGetValue(s.TrueCollision, out int n)) s.CollisionHits = n;
        }

        // When the event's collision happens: the start the file says is its own (ChosenStart). Without one: where its hits
        // (with none, the points of its paths) are densest, the start of the span the display sets (EventFilter.ImpactSpanNs)
        // that holds the most of them; else its first item. What the reconstruction holds no time for, placed at the impact
        // (Paths.Placed), is no part of it.
        private double FindImpact()
        {
            ImpactStart = ChosenStart();
            if (ImpactStart >= 0) return starts[ImpactStart].Time;
            double impact = double.NaN;
            var times = new List<double>();
            if (e.Hits.Count > 0)
                foreach (double t in e.Hits.Time)
                {
                    if (!double.IsNaN(t)) times.Add(t);
                }
            else
            {
                ReadOnlySpan<double> points = e.TrackPoints.Time;
                for (int k = 0; k < points.Length; k++)
                    if (!double.IsNaN(points[k]) && !e.IsPlacedPoint(k)) times.Add(points[k]);
            }
            times.Sort();
            int best = 0;
            for (int low = 0, high = 0; low < times.Count; low++)
            {
                while (high < times.Count && times[high] <= times[low] + span) high++;
                if (high - low > best) { best = high - low; impact = times[low]; }
            }
            return double.IsNaN(impact) ? e.FirstUnplacedTime : impact;
        }

        // The start the file says is the event's own: with a segmentation, the start of the true collision matched to the
        // reconstruction's collision that holds the most of its hits (the next busiest if that one is matched to none, or to one
        // without a start); else the start of the true collision the file names the most hits of, none on a tie; else the only
        // start there is. -1 when there is none, or several the file prefers none of: no rule of time picks one. Where the
        // candidate's collisions are known (OfCandidate), a start of primaries of none of them is never its own.
        private int ChosenStart()
        {
            if (starts.Count == 0) return -1;
            int busiest = StartOfBusiestCollision();
            if (busiest >= 0) return busiest;
            int most = -1, only = -1, eligible = 0;
            bool tie = false;
            for (int k = 0; k < starts.Count; k++)
            {
                if (OfCandidate && starts[k].TrueCollision < 1) continue;
                eligible++;
                only = k;
                int named = starts[k].CollisionHits;
                if (named <= 0) continue;
                if (most < 0 || named > starts[most].CollisionHits)
                {
                    most = k;
                    tie = false;
                }
                else if (named == starts[most].CollisionHits) tie = true;
            }
            if (most >= 0) return tie ? -1 : most;
            return eligible == 1 ? only : -1;
        }

        // With a segmentation: the start of the true collision matched to the reconstruction's collision that holds the most of
        // its hits, or of the next busiest if that one is matched to none or its true collision has no start; -1 without a
        // segmentation, or when no start is any of theirs.
        private int StartOfBusiestCollision()
        {
            Verdict verdict = VerdictOf();
            if (verdict == null || !verdict.HasSegmentation) return -1;
            IReadOnlyList<Collision> all = Collisions;
            if (all.Count == 0) return -1;
            var held = new int[all.Count];
            var place = new Dictionary<int, int>();
            for (int k = 0; k < all.Count; k++) place[all[k].Number] = k;
            for (int i = 0; i < e.Hits.Count; i++)
                if (place.TryGetValue(verdict.SlotOf(e, i), out int k)) held[k]++;
            var order = new List<int>();
            for (int k = 0; k < all.Count; k++) order.Add(k);
            order.Sort((a, b) => held[a] != held[b] ? held[b].CompareTo(held[a]) : a.CompareTo(b));
            foreach (int k in order)
            {
                int c = all[k].TrueCollision;
                if (c < 1 || held[k] == 0) continue;
                for (int s = 0; s < starts.Count; s++)
                    if (starts[s].TrueCollision == c) return s;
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

        // The event's verdict with the layout it was worked out with; null without one, and for a frame's candidates laid over
        // one another (each candidate's collisions are its own). Read once.
        private Verdict VerdictOf()
        {
            if (verdictKnown) return knownVerdict;
            verdictKnown = true;
            if (FrameOverlay.IsOverlay(e)) return knownVerdict = null;
            return knownVerdict = layout != null ? Verdict.Of(e, layout) : null;
        }

        private Verdict knownVerdict;
        private bool verdictKnown;

        /// <summary>The own primary the impact is the start of (the particle's index); -1 when the impact is not a start's, or its collision has no primary in the event.</summary>
        public int ImpactPrimary => ImpactStart >= 0 ? starts[ImpactStart].Primary : -1;

        // ---- the collisions ----

        /// <summary>
        /// The collisions of the event, in their order: those its reconstruction put hits in (by their number), or, without a
        /// segmentation, its true collisions when there are several (by their number). Worked out when first asked for.
        /// </summary>
        public IReadOnlyList<Collision> Collisions
        {
            get
            {
                if (collisions == null)
                    lock (grouping)
                        if (collisions == null) Group();
                return collisions;
            }
        }

        /// <summary>
        /// The collision an item belongs to: its place in <see cref="Collisions"/> + 1 (1, 2, 3…); of a true collision several of
        /// them are matched to, the first of those (it belongs to each: <see cref="LeftOutUnder"/>); -1 a true collision none of
        /// them was matched to; 0 none the file names (the background, the detector's noise, what was rejected or not scored,
        /// what nothing links to a collision of the candidate, what its links tie to several).
        /// </summary>
        public int CollisionOf(ItemKind kind, int index)
        {
            int of = Of(kind, index);
            return of >= OfSeveral ? placesOf[of - OfSeveral][0] : of;
        }

        /// <summary>
        /// Whether an item is left out with one of the collisions chosen (its place in <see cref="Collisions"/> + 1): it belongs to
        /// another collision, or to a true collision none of them was matched to. What belongs to none stays; what belongs to a
        /// true collision several of them are matched to stays with each of those.
        /// </summary>
        public bool LeftOutUnder(int chosen, ItemKind kind, int index)
        {
            int of = Of(kind, index);
            if (of == 0 || of == chosen) return false;
            return of < OfSeveral || !placesOf[of - OfSeveral].Contains(chosen);
        }

        /// <summary>
        /// Whether an item belongs to one of the collisions (its place in <see cref="Collisions"/> + 1): it is of it, or of a true
        /// collision several of them are matched to, it among them. False for what belongs to none.
        /// </summary>
        public bool IsOf(int chosen, ItemKind kind, int index)
        {
            int of = Of(kind, index);
            return chosen >= 1 && (of == chosen || (of >= OfSeveral && placesOf[of - OfSeveral].Contains(chosen)));
        }

        private int Of(ItemKind kind, int index)
        {
            if (collisions == null) _ = Collisions;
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
            var made = new List<Collision>();
            HitTable hits = e.Hits;
            ParticleTable p = e.Particles;
            hitOf = new int[hits.Count];
            particleOf = new int[p.Count];
            trackOf = new int[e.Tracks.Count];
            clusterOf = new int[e.Clusters.Count];
            var places = new Dictionary<int, List<int>>();
            if (e.IsEmpty)
            {
                placesOf = places;
                collisions = made;
                return;
            }
            Verdict verdict = VerdictOf();
            if (verdict != null && !verdict.HasSegmentation) verdict = null;

            // the collisions, and the places of those matched to each true collision
            var place = new Dictionary<int, int>(); // the reconstruction's number → its place + 1
            if (verdict != null)
            {
                var numbers = new SortedSet<int>();
                var common = new Dictionary<(int, int), int>(); // the hits each of its collisions shares with each true one
                for (int i = 0; i < hits.Count; i++)
                {
                    int slot = verdict.SlotOf(e, i);
                    if (slot < 1) continue;
                    numbers.Add(slot);
                    int t = hitTrue[i];
                    if (t < 1) continue;
                    common.TryGetValue((slot, t), out int n);
                    common[(slot, t)] = n + 1;
                }
                Dictionary<int, int> matched = Match(common);
                foreach (int number in numbers)
                {
                    matched.TryGetValue(number, out int c);
                    trueByNumber.TryGetValue(c, out TrueOne one);
                    made.Add(new Collision { Number = number, OfSegmentation = true, TrueCollision = c, Process = one?.Process ?? string.Empty });
                    place[number] = made.Count;
                    if (c > 0) Add(places, c, made.Count);
                }
            }
            else if (trueOnes.Count >= 2)
                foreach (TrueOne one in trueOnes)
                {
                    made.Add(new Collision { Number = one.Number, TrueCollision = one.Number, Process = one.Process });
                    Add(places, one.Number, made.Count);
                }
            placesOf = places;
            if (made.Count == 0)
            {
                collisions = made;
                return;
            }

            // what belongs to each: the hits the reconstruction put in one (those it rejected or did not score: none), the
            // rest by their true collision
            int Of(int t) => t < 1 ? 0 : !places.TryGetValue(t, out List<int> at) ? -1 : at.Count == 1 ? at[0] : OfSeveral + t;
            for (int i = 0; i < hits.Count; i++)
            {
                if (verdict != null && hits.Stage[i] == Stage.Reconstruction)
                {
                    int slot = verdict.SlotOf(e, i);
                    hitOf[i] = slot >= 1 && place.TryGetValue(slot, out int at) ? at : 0;
                }
                else hitOf[i] = Of(hitTrue[i]);
            }
            for (int i = 0; i < p.Count; i++)
                if (p.Stage[i] != Stage.Reconstruction) particleOf[i] = Of(particleTrue[i]);
            // the reconstruction's tracks, particles and clusters: by what the file links them to
            Linked(Of, verdict);

            // each one's time and vertex: the time the file lists, else its own primaries' start (their vertex where the event
            // holds them); else when the first of its particles was made, or its first hit; else, once known, the impact. Its
            // group from the first to the last of its time, its hits and its particles' births.
            foreach (Collision c in made)
            {
                if (c.TrueCollision <= 0 || !trueByNumber.TryGetValue(c.TrueCollision, out TrueOne one)) continue;
                if (one.Listed && !double.IsNaN(one.Time))
                {
                    c.Time = one.Time;
                    c.TimeFrom = TimeSource.Listed;
                }
                int first = -1;
                for (int i = 0; i < p.Count; i++)
                    if (particleTrue[i] == c.TrueCollision && p.Stage[i] != Stage.Reconstruction && p.Status[i] == ParticleStatus.Primary && p.Source[i] == 0
                        && !double.IsNaN(p.Time[i]) && (first < 0 || p.Time[i] < p.Time[first]))
                        first = i;
                if (first < 0) continue;
                if (c.TimeFrom != TimeSource.Listed)
                {
                    c.Time = p.Time[first];
                    c.TimeFrom = TimeSource.Primaries;
                }
                c.Vertex = p.Vertex[first];
                c.HasVertex = true;
            }
            // the hits the file ties to each one's true collision and to another
            foreach (KeyValuePair<int, List<int>> shared in sharedBy)
                foreach (int t in shared.Value)
                    if (places.TryGetValue(t, out List<int> at))
                        foreach (int k in at) made[k - 1].SharedHits++;
            var firstHit = new double[made.Count];
            var lastHit = new double[made.Count];
            var firstMade = new double[made.Count];
            var lastMade = new double[made.Count];
            for (int k = 0; k < made.Count; k++) firstHit[k] = lastHit[k] = firstMade[k] = lastMade[k] = double.NaN;
            void Hit(int k, double t)
            {
                made[k].Hits++;
                if (double.IsNaN(t)) return;
                if (!(t >= firstHit[k])) firstHit[k] = t;
                if (!(t <= lastHit[k])) lastHit[k] = t;
            }
            void Particle(int k, int i)
            {
                made[k].Particles++;
                double t = p.Time[i];
                // when its particles were made (what the reconstruction made of them holds no time of its own)
                if (p.Stage[i] == Stage.Reconstruction || double.IsNaN(t)) return;
                if (!(t >= firstMade[k])) firstMade[k] = t;
                if (!(t <= lastMade[k])) lastMade[k] = t;
            }
            for (int i = 0; i < hits.Count; i++)
                foreach (int at in Places(hitOf[i]))
                    Hit(at - 1, hits.Time[i]);
            for (int i = 0; i < p.Count; i++)
                foreach (int at in Places(particleOf[i]))
                    Particle(at - 1, i);
            for (int k = 0; k < made.Count; k++)
            {
                Collision c = made[k];
                if (double.IsNaN(c.Time) && !double.IsNaN(firstMade[k]))
                {
                    c.Time = firstMade[k];
                    c.TimeFrom = TimeSource.Births;
                }
                else if (double.IsNaN(c.Time) && !double.IsNaN(firstHit[k]))
                {
                    c.Time = firstHit[k];
                    c.TimeFrom = TimeSource.Hits;
                }
                c.First = Least(c.Time, firstHit[k], firstMade[k]);
                c.Last = Most(c.Time, lastHit[k], lastMade[k]);
            }
            // those whose group holds no time at the impact, once it is known (it may be looked for with them)
            if (impactKnown) PlaceUntimed(made);
            collisions = made;
        }

        // The collisions whose group holds no time, at the impact.
        private void PlaceUntimed(List<Collision> all)
        {
            foreach (Collision c in all)
            {
                if (!double.IsNaN(c.Time)) continue;
                c.Time = Impact;
                c.TimeFrom = TimeSource.Impact;
                c.First = Least(c.Time, c.First, double.NaN);
                c.Last = Most(c.Time, c.Last, double.NaN);
            }
        }

        // The places an item's collision value stands for: its place, each place matched to its true collision, or none.
        private IEnumerable<int> Places(int of)
        {
            if (of >= OfSeveral)
            {
                foreach (int at in placesOf[of - OfSeveral]) yield return at;
            }
            else if (of >= 1) yield return of;
        }

        private static void Add(Dictionary<int, List<int>> places, int t, int at)
        {
            if (!places.TryGetValue(t, out List<int> list)) places[t] = list = new List<int>();
            list.Add(at);
        }

        // The least and the most of three times, those that are not known left out; NaN when none is.
        private static double Least(double a, double b, double c) => Fold(Fold(a, b, Math.Min), c, Math.Min);
        private static double Most(double a, double b, double c) => Fold(Fold(a, b, Math.Max), c, Math.Max);
        private static double Fold(double a, double b, Func<double, double, double> pick) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : pick(a, b);

        // Each of the reconstruction's collisions to the true collision it shares the most hits with; none on a tie. Two of
        // them may be matched to the same one.
        private static Dictionary<int, int> Match(Dictionary<(int, int), int> shared)
        {
            var most = new Dictionary<int, (int True, int Hits, bool Tie)>();
            foreach (KeyValuePair<(int, int), int> pair in shared)
            {
                (int number, int t) = pair.Key;
                if (!most.TryGetValue(number, out (int True, int Hits, bool Tie) was) || pair.Value > was.Hits) most[number] = (t, pair.Value, false);
                else if (pair.Value == was.Hits) most[number] = (was.True, was.Hits, true);
            }
            var matched = new Dictionary<int, int>();
            foreach (KeyValuePair<int, (int True, int Hits, bool Tie)> one in most)
                if (!one.Value.Tie) matched[one.Key] = one.Value.True;
            return matched;
        }

        // The reconstruction's tracks, clusters and particles: the collision a link's weight names for them; else, as a hit's,
        // that of what the file links them to, when it is of one collision alone (of none when it is of several: shared): first
        // the tracks and clusters, by their hits and the particles of the truth; then the particles, by those and their tracks
        // and clusters. None when they link to nothing of a collision. With a segmentation, a track whose links name no collision
        // and that holds scored hits is of the collision most of them are in (Majority).
        private void Linked(Func<int, int> of, Verdict verdict)
        {
            ParticleTable p = e.Particles;
            for (int i = 0; i < trackOf.Length; i++) trackOf[i] = Named(trackNamed[i], of);
            for (int i = 0; i < clusterOf.Length; i++) clusterOf[i] = Named(clusterNamed[i], of);
            for (int i = 0; i < p.Count; i++)
                if (p.Stage[i] == Stage.Reconstruction) particleOf[i] = Named(particleNamed[i], of);
            LinkTable links = e.Links;
            if (links.Count == 0) return;
            bool IsReconstructed(ItemRef item) => item.IsValid && (item.Kind == ItemKind.Track || item.Kind == ItemKind.Cluster
                                                                   || (item.Kind == ItemKind.Particle && item.Index < p.Count && p.Stage[item.Index] == Stage.Reconstruction));
            // what an item a link points at belongs to, as found so far
            int OfItem(ItemRef item)
            {
                if (!item.IsValid) return 0;
                switch (item.Kind)
                {
                    case ItemKind.Hit: return item.Index < hitOf.Length ? hitOf[item.Index] : 0;
                    case ItemKind.Particle: return item.Index < particleOf.Length ? particleOf[item.Index] : 0;
                    case ItemKind.Track: return item.Index < trackOf.Length ? trackOf[item.Index] : 0;
                    case ItemKind.Cluster: return item.Index < clusterOf.Length ? clusterOf[item.Index] : 0;
                    default: return 0;
                }
            }
            int[] NamedOf(ItemKind kind) => kind == ItemKind.Track ? trackNamed : kind == ItemKind.Cluster ? clusterNamed : particleNamed;
            int[] Found(ItemKind kind) => kind == ItemKind.Track ? trackOf : kind == ItemKind.Cluster ? clusterOf : particleOf;
            // the tracks and clusters first (the particles are made of them), then the particles
            foreach (bool particles in new[] { false, true })
            {
                var linkedTo = new Dictionary<ItemRef, int>(); // what each is linked to belongs to; Several: more than one
                void Collect(ItemRef item, ItemRef other)
                {
                    if (!IsReconstructed(item) || (item.Kind == ItemKind.Particle) != particles || item.Index >= NamedOf(item.Kind).Length || NamedOf(item.Kind)[item.Index] != 0) return;
                    int at = OfItem(other);
                    if (at == 0) return;
                    linkedTo[item] = linkedTo.TryGetValue(item, out int was) && was != at ? Several : at;
                }
                for (int k = 0; k < links.Count; k++)
                {
                    Collect(links.From[k], links.To[k]);
                    Collect(links.To[k], links.From[k]);
                }
                foreach (KeyValuePair<ItemRef, int> item in linkedTo)
                {
                    int[] found = Found(item.Key.Kind);
                    if (item.Key.Index < found.Length) found[item.Key.Index] = item.Value == Several ? 0 : item.Value;
                }
                if (!particles && verdict != null) Majority(verdict);
            }
        }

        // The tracks no link's weight names a collision for, by their reconstructed hits the segmentation scored: of the one
        // collision that holds the most of them, when it holds TrackPurity of them or more (the rejected count among them);
        // else of none. A track with no scored hit keeps what its links agree on.
        private void Majority(Verdict verdict)
        {
            LinkTable links = e.Links;
            HitTable hits = e.Hits;
            var scored = new int[trackOf.Length];
            var votes = new Dictionary<int, Dictionary<int, int>>();
            var counted = new HashSet<(int, int)>();
            void Vote(ItemRef track, ItemRef hit)
            {
                if (!track.IsValid || track.Kind != ItemKind.Track || track.Index >= trackOf.Length || trackNamed[track.Index] != 0) return;
                if (!hit.IsValid || hit.Kind != ItemKind.Hit || hit.Index >= hits.Count || hits.Stage[hit.Index] != Stage.Reconstruction) return;
                if (!counted.Add((track.Index, hit.Index))) return;
                if (verdict.SlotOf(e, hit.Index) < 0) return;
                scored[track.Index]++;
                int at = hitOf[hit.Index];
                if (at < 1 || at >= OfSeveral) return;
                if (!votes.TryGetValue(track.Index, out Dictionary<int, int> of)) votes[track.Index] = of = new Dictionary<int, int>();
                of.TryGetValue(at, out int n);
                of[at] = n + 1;
            }
            for (int k = 0; k < links.Count; k++)
            {
                Vote(links.From[k], links.To[k]);
                Vote(links.To[k], links.From[k]);
            }
            for (int t = 0; t < trackOf.Length; t++)
            {
                if (scored[t] == 0) continue;
                int top = 0, most = 0;
                bool tie = false;
                if (votes.TryGetValue(t, out Dictionary<int, int> of))
                    foreach (KeyValuePair<int, int> vote in of)
                    {
                        if (vote.Value > most) { top = vote.Key; most = vote.Value; tie = false; }
                        else if (vote.Value == most) tie = true;
                    }
                trackOf[t] = top > 0 && !tie && (double)most / scored[t] >= TrackPurity ? top : 0;
            }
        }

        // The collision a link's weight names for an item: its place, -1 a true collision none is matched to, 0 none (or several).
        private static int Named(int named, Func<int, int> of) => named >= 1 ? of(named) : 0;
    }
}
