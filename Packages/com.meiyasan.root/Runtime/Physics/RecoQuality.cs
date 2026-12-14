using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RootView.Physics
{
    /// <summary>How well something reconstructed stands for what the simulation of the same event holds.</summary>
    public enum Reconstructed : byte
    {
        /// <summary>Nothing to compare with: the event holds no simulation, or no link says what it came from.</summary>
        Unknown = 0,
        /// <summary>It stands for one thing of the simulation.</summary>
        Good = 1,
        /// <summary>It could stand for several, or lies only near what it should stand for.</summary>
        Ambiguous = 2,
        /// <summary>Nothing of the simulation is where it is: noise, a ghost, a wrong combination.</summary>
        Wrong = 3,
        /// <summary>
        /// Nothing of the simulation is where it is, in a collection the experiment says holds its detector's
        /// noise (<see cref="RecoQuality.NoiseIn"/>): electronics noise the reconstruction adds, not a mistake of it.
        /// </summary>
        Noise = 4,
        /// <summary>
        /// It stands only for what was merged into the event from another source (<see cref="Particle.Source"/>):
        /// background, reconstructed as it should be, neither the event's own nor a mistake.
        /// </summary>
        Background = 5,
    }

    /// <summary>
    /// The reconstruction of an event held against its simulation — which only makes sense when the two
    /// are of the same event (a file read as it is; never a simulation run again beside a file's
    /// reconstruction). Any experiment's: nothing is asked of a collection's name.
    ///
    /// A reconstructed hit is compared with the simulated hits: by the file's own links where it has
    /// them, else by where it lies — good with the hits of one particle within <see cref="GoodCm"/>,
    /// ambiguous with several particles' there or with one only within <see cref="FarCm"/>, wrong with
    /// none where other hits of its collection stand for something simulated, and not judged in a
    /// collection none of whose hits does (the event holds nothing of its detector's simulation to
    /// compare it with). A simulated hit with no reconstructed hit within <see cref="FarCm"/> was missed.
    /// The hits of a step of the reconstruction kept in its output (<see cref="CollectionRoles"/>: light
    /// attenuated along fibres, photo-electrons counted) are not the simulation and never missed. A
    /// reconstructed hit whose links name such hits is judged by their particles, and stands for the simulated
    /// hits of its cell as it is read out (<see cref="CollectionRoles.ReadoutMask"/>); with none there, and only
    /// where the cells cannot be compared (a readout cell not declared), for those of the same particles within
    /// <see cref="FarCm"/>, never for another detector's whose cells can. One with no link is compared with a
    /// step's hits of its cell only where no simulated hit is in it (a file that kept the step and not the
    /// simulated hits it was made from).
    /// A reconstructed track is compared by the links to the particles: one particle, good; several,
    /// ambiguous; none, wrong where other tracks of its collection have links, and not judged in a
    /// collection that has none (nothing to compare it with), nor when it has no point of its own (a
    /// segment that draws nothing, or a track its segments draw: what is drawn of it is judged there).
    /// A charged particle that left hits and has no track was missed.
    ///
    /// In an event with background merged into it (particles of another source), a reconstructed hit
    /// or track that stands only for background is <see cref="Reconstructed.Background"/>, and what the
    /// background simulated is never missed: the reconstruction is judged on the event's own.
    /// </summary>
    public sealed class RecoQuality
    {
        /// <summary>Within this of a simulated hit, a reconstructed hit stands for it, cm.</summary>
        public static double GoodCm = 1.0;
        /// <summary>Beyond this, nothing of the simulation is taken to be what a reconstructed hit stands for, cm.</summary>
        public static double FarCm = 3.0;
        /// <summary>A charged particle with at least this many simulated hits should have a track.</summary>
        public const int HitsForATrack = 3;

        private Reconstructed[] hit = Array.Empty<Reconstructed>(), track = Array.Empty<Reconstructed>();
        private bool[] hitMissed = Array.Empty<bool>(), particleMissed = Array.Empty<bool>();
        // The particles each reconstructed hit was matched to, one after another: those of hit i end at
        // particlesEnd[i] and begin where those of hit i - 1 end. Empty when the hits are not compared.
        private int[] particlesEnd = Array.Empty<int>(), particlesOf = Array.Empty<int>();

        /// <summary>Whether the event holds anything simulated: only then is what was generated one stage among others.</summary>
        public bool HasSimulation { get; private set; }
        /// <summary>Whether the event holds both a reconstruction and a simulation to hold it against.</summary>
        public bool Compared { get; private set; }
        /// <summary>Whether the reconstructed hits are held against simulated ones: the event holds both.</summary>
        public bool HitsCompared { get; private set; }
        /// <summary>Whether the reconstructed tracks are held against the particles: the file links some of them to particles.</summary>
        public bool TracksLinked { get; private set; }
        public int Good { get; private set; }
        public int Ambiguous { get; private set; }
        public int Wrong { get; private set; }
        /// <summary>Reconstructed hits with nothing simulated about them, in collections that hold noise.</summary>
        public int Noise { get; private set; }
        /// <summary>Reconstructed hits and tracks not judged, in an event that is compared: their collection has nothing to hold them against.</summary>
        /// <remarks>
        /// A hit: no hit of its collection stands for anything simulated. A track: no track of its collection is linked to a particle,
        /// or it has no link and no point of its own (nothing is drawn as it).
        /// </remarks>
        public int NotJudged { get; private set; }
        /// <summary>Reconstructed hits and tracks that stand only for background merged into the event.</summary>
        public int Background { get; private set; }
        /// <summary>Whether anything of the event was merged into it from another source.</summary>
        public bool HasBackground { get; private set; }
        /// <summary>The event's particles merged into it from other sources.</summary>
        public int BackgroundParticles { get; private set; }
        /// <summary>The simulated hits of those particles.</summary>
        public int BackgroundHits { get; private set; }

        private static Func<string, bool> noiseIn;

        /// <summary>
        /// Which collections of reconstructed hits hold the detector's own noise, by name: said by the
        /// experiment's event display (the package asks nothing of a name itself). A hit of such a collection
        /// with nothing simulated about it is <see cref="Reconstructed.Noise"/>, not wrong. Null: none.
        /// </summary>
        public static Func<string, bool> NoiseIn
        {
            get => noiseIn;
            set
            {
                noiseIn = value;
                ForgetAll(); // judged again
            }
        }
        /// <summary>Simulated hits and particles the reconstruction has nothing for.</summary>
        public int Missed { get; private set; }

        // The reconstructed tracks alone, by quality (the counts above hold hits and tracks together).
        private readonly int[] tracksBy = new int[6];

        /// <summary>How many reconstructed tracks are judged this well; <see cref="Reconstructed.Unknown"/>: those not judged.</summary>
        public int Tracks(Reconstructed quality) => (int)quality < tracksBy.Length ? tracksBy[(int)quality] : 0;

        public Reconstructed OfHit(int i) => i >= 0 && i < hit.Length ? hit[i] : Reconstructed.Unknown;
        public Reconstructed OfTrack(int i) => i >= 0 && i < track.Length ? track[i] : Reconstructed.Unknown;
        public bool HitMissed(int i) => i >= 0 && i < hitMissed.Length && hitMissed[i];
        public bool ParticleMissed(int i) => i >= 0 && i < particleMissed.Length && particleMissed[i];

        /// <summary>
        /// The particles of the simulated hits a reconstructed hit was matched to, by index, each once, in order:
        /// by the file's links, by the same cell, else within <see cref="GoodCm"/> (nothing there: within
        /// <see cref="FarCm"/>). Empty when it was matched to none, or the hits are not compared.
        /// </summary>
        public IReadOnlyList<int> ParticlesOf(int hit)
        {
            if (hit < 0 || hit >= particlesEnd.Length) return Array.Empty<int>();
            int from = hit == 0 ? 0 : particlesEnd[hit - 1];
            return from == particlesEnd[hit] ? (IReadOnlyList<int>)Array.Empty<int>() : new ArraySegment<int>(particlesOf, from, particlesEnd[hit] - from);
        }

        // The comparison of each event as worked out, kept as long as the event is (several layers draw the event shown, and
        // going back to one just seen works nothing out again), with what it was worked out with: the distances, and how
        // many of its particles were background (said of an event after it was made).
        private sealed class Kept
        {
            public RecoQuality Quality;
            public double Good, Far;
            public int Background;
        }

        private static ConditionalWeakTable<Event, Kept> kept = new ConditionalWeakTable<Event, Kept>();
        private static readonly ConditionalWeakTable<Event, Kept>.CreateValueCallback NewKept = e => new Kept();

        // Judged again when the experiment says otherwise of its collections: another step, another readout cell.
        static RecoQuality() => CollectionRoles.Changed += ForgetAll;

        // Every event judged again when next asked.
        private static void ForgetAll() => kept = new ConditionalWeakTable<Event, Kept>();

        /// <summary>The comparison for an event, worked out once for it (again with other distances, or once more of it is background).</summary>
        public static RecoQuality Of(Event e)
        {
            if (e == null) e = Event.Empty;
            Kept one = kept.GetValue(e, NewKept);
            lock (one)
            {
                if (one.Quality != null && one.Good == GoodCm && one.Far == FarCm && one.Background == e.BackgroundParticles) return one.Quality;
                double good = GoodCm, far = FarCm;
                int background = e.BackgroundParticles;
                RecoQuality q = Compare(e);
                one.Good = good;
                one.Far = far;
                one.Background = background;
                one.Quality = q;
                return q;
            }
        }

        /// <summary>Whether an event's comparison is worked out already, as <see cref="Of"/> would give it: for what works it out ahead (the events next to the one shown).</summary>
        public static bool IsWorkedOut(Event e)
        {
            if (e == null) e = Event.Empty;
            return kept.TryGetValue(e, out Kept one) && one.Quality != null && one.Good == GoodCm && one.Far == FarCm && one.Background == e.BackgroundParticles;
        }

        private void Count(Reconstructed q)
        {
            if (q == Reconstructed.Good) Good++;
            else if (q == Reconstructed.Ambiguous) Ambiguous++;
            else if (q == Reconstructed.Wrong) Wrong++;
            else if (q == Reconstructed.Noise) Noise++;
            else if (q == Reconstructed.Background) Background++;
            else NotJudged++;
        }

        private static long Cell(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

        /// <summary>Works the comparison out afresh.</summary>
        public static RecoQuality Compare(Event e)
        {
            var q = new RecoQuality();
            HitTable hits = e.Hits;
            TrackTable tracks = e.Tracks;
            ParticleTable particles = e.Particles;
            q.hit = new Reconstructed[hits.Count];
            q.hitMissed = new bool[hits.Count];
            q.track = new Reconstructed[tracks.Count];
            q.particleMissed = new bool[particles.Count];

            // A step of the reconstruction kept in its output (CollectionRoles) is not the simulation: its hits are
            // kept apart, never missed, and compared with only where nothing else is.
            IReadOnlyList<CollectionRole> roles = CollectionRoles.In(e);
            bool IsStep(int i) => roles[hits.Collection[i]] == CollectionRole.Step;
            var simulated = new List<int>();
            var stepped = new List<int>();
            var reconstructed = new List<int>();
            for (int i = 0; i < hits.Count; i++)
            {
                if (hits.Stage[i] == Stage.Simulation) (IsStep(i) ? stepped : simulated).Add(i);
                else if (hits.Stage[i] == Stage.Reconstruction) reconstructed.Add(i);
            }
            bool tracksLinked = TruthLinks.Matched(e, ItemKind.Track) > 0;
            q.HasSimulation = simulated.Count > 0 || stepped.Count > 0 || e.Count(ItemKind.Particle, Stage.Simulation) > 0;
            q.HitsCompared = (simulated.Count > 0 || stepped.Count > 0) && reconstructed.Count > 0;
            q.TracksLinked = tracksLinked;
            q.Compared = q.HitsCompared || tracksLinked;
            q.HasBackground = e.HasBackground;
            q.BackgroundParticles = e.BackgroundParticles;
            if (q.HasBackground)
                foreach (int s in simulated)
                    if (particles.IsBackground(hits.Particle[s])) q.BackgroundHits++;

            // ---- hits ----
            if (q.HitsCompared)
            {
                double far = Math.Max(1e-6, FarCm), good = Math.Min(Math.Max(0, GoodCm), far);
                var grid = new Dictionary<long, List<int>>();
                int At(double v) => (int)Math.Floor(v / far);
                void Put(Dictionary<long, List<int>> into, int i)
                {
                    Vec3 p = hits.Position[i];
                    long cell = Cell(At(p.X), At(p.Y), At(p.Z));
                    if (!into.TryGetValue(cell, out List<int> there)) into[cell] = there = new List<int>();
                    there.Add(i);
                }
                foreach (int s in simulated) Put(grid, s);
                // The detector's own word for "the same place": the cell a hit is in, as it is read out (a simulated
                // hit's cell id can name something finer that the readout leaves out, a fibre within the cell:
                // CollectionRoles.ReadoutMask). A calorimeter's cell is wider than any distance worth asking for, and
                // its reconstructed hit sits at the cell's centre.
                var masks = new ulong[e.Collections.Count];
                for (int c = 0; c < masks.Length; c++) masks[c] = CollectionRoles.ReadoutMask(e.Collections[c]);
                ulong ReadoutCell(int i) => hits.CellId[i] & masks[hits.Collection[i]];
                var byCell = new Dictionary<ulong, List<int>>();
                foreach (int s in simulated)
                {
                    ulong id = ReadoutCell(s);
                    if (id == 0) continue;
                    if (!byCell.TryGetValue(id, out List<int> there)) byCell[id] = there = new List<int>();
                    there.Add(s);
                }
                // The steps' hits by their cell: for a reconstructed hit with no link and no simulated hit in its cell (a
                // file that kept a step and not the simulated hits it was made from), they still say which particles
                // made it.
                var stepsByCell = new Dictionary<ulong, List<int>>();
                foreach (int s in stepped)
                {
                    ulong id = ReadoutCell(s);
                    if (id == 0) continue;
                    if (!stepsByCell.TryGetValue(id, out List<int> there)) stepsByCell[id] = there = new List<int>();
                    there.Add(s);
                }
                var seen = new HashSet<int>();
                var seenFar = new HashSet<int>(); // the particles within FarCm, for a hit with nothing within GoodCm
                var stoodFor = new bool[hits.Count];
                // Whether a collection's cells can be compared, found once for each asked about: a reconstructed one's when
                // one of its hits shares its readout cell with a simulated hit, a simulated one's when one of its hits shares
                // its readout cell with a reconstructed hit or a step's.
                var compared = new Dictionary<int, bool>();
                HashSet<ulong> madeCells = null; // the readout cells of the reconstructed hits and the steps' hits
                bool CellsCompared(int collection, bool simulation)
                {
                    if (compared.TryGetValue(collection, out bool known)) return known;
                    bool shared = false;
                    if (simulation)
                    {
                        if (madeCells == null)
                        {
                            madeCells = new HashSet<ulong>(stepsByCell.Keys);
                            foreach (int r in reconstructed)
                            {
                                ulong id = ReadoutCell(r);
                                if (id != 0) madeCells.Add(id);
                            }
                        }
                        foreach (int s in simulated)
                            if (hits.Collection[s] == collection && madeCells.Contains(ReadoutCell(s))) { shared = true; break; }
                    }
                    else
                        foreach (int r in reconstructed)
                            if (hits.Collection[r] == collection && byCell.ContainsKey(ReadoutCell(r))) { shared = true; break; }
                    compared[collection] = shared;
                    return shared;
                }
                // What a reconstructed hit made through a step stands for (its links name the step's hits, made from the
                // simulated hits on the way: the fibres' light counted at their ends): the simulated hits of its readout
                // cell. With none there, and only where its collection's cells cannot be compared (a readout cell not
                // declared), those of the particles its links name (of) within FarCm whose cells cannot be compared either:
                // another detector's hits, told apart by their cells, are not what it was made from.
                void StandFor(int r, HashSet<int> of)
                {
                    ulong cell = ReadoutCell(r);
                    if (cell != 0 && byCell.TryGetValue(cell, out List<int> sameCell))
                    {
                        foreach (int s in sameCell) stoodFor[s] = true;
                        return;
                    }
                    if (CellsCompared(hits.Collection[r], false)) return;
                    Vec3 p = hits.Position[r];
                    int cx = At(p.X), cy = At(p.Y), cz = At(p.Z);
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                if (!grid.TryGetValue(Cell(cx + dx, cy + dy, cz + dz), out List<int> there)) continue;
                                foreach (int s in there)
                                    if (of.Contains(hits.Particle[s]) && (hits.Position[s] - p).Magnitude <= far && !CellsCompared(hits.Collection[s], true))
                                        stoodFor[s] = true;
                            }
                }
                // each hit's particles kept, in the order of the hits (the reconstructed are in that order)
                q.particlesEnd = new int[hits.Count];
                var matched = new List<int>();
                var sorted = new List<int>();
                int keptUpTo = 0;
                void Keep(int r, HashSet<int> particlesOfHit)
                {
                    for (; keptUpTo < r; keptUpTo++) q.particlesEnd[keptUpTo] = matched.Count;
                    sorted.Clear();
                    foreach (int particle in particlesOfHit)
                        if (particle >= 0) sorted.Add(particle);
                    sorted.Sort();
                    matched.AddRange(sorted);
                    q.particlesEnd[r] = matched.Count;
                    keptUpTo = r + 1;
                }
                // The collections with a hit that stands for something simulated: only there is a hit
                // with nothing simulated about it a mistake. Elsewhere the event holds nothing of that
                // detector's simulation (a file that kept only the reconstruction of it).
                var comparedIn = new HashSet<int>();
                // the hits each reconstructed hit's links name (found once for the event: TruthLinks.LinksOf)
                var linked = new HashSet<int>();
                LinkTable links = e.Links;
                foreach (int r in reconstructed)
                {
                    // the file's own word first: links from this hit to simulated hits
                    linked.Clear();
                    var me = new ItemRef(ItemKind.Hit, r);
                    foreach (int k in TruthLinks.LinksOf(e, me))
                    {
                        ItemRef other = links.From[k].Equals(me) ? links.To[k] : links.From[k];
                        if (other.Kind == ItemKind.Hit) linked.Add(other.Index);
                    }
                    if (linked.Count > 0)
                    {
                        seen.Clear();
                        bool own = false, throughStep = false;
                        foreach (int s in linked)
                        {
                            if (s < 0 || s >= hits.Count) continue;
                            if (IsStep(s)) throughStep = true;
                            else stoodFor[s] = true;
                            seen.Add(hits.Particle[s]);
                            own |= !particles.IsBackground(hits.Particle[s]);
                        }
                        q.hit[r] = seen.Count > 0 && !own ? Reconstructed.Background : Families(seen, particles) <= 1 ? Reconstructed.Good : Reconstructed.Ambiguous;
                        comparedIn.Add(hits.Collection[r]);
                        Keep(r, seen);
                        if (throughStep) StandFor(r, seen);
                        continue;
                    }
                    ulong readout = ReadoutCell(r);
                    if (readout != 0 && (byCell.TryGetValue(readout, out List<int> sameCell) || stepsByCell.TryGetValue(readout, out sameCell)))
                    {
                        seen.Clear();
                        bool own = false;
                        foreach (int s in sameCell)
                        {
                            stoodFor[s] = true;
                            seen.Add(hits.Particle[s]);
                            own |= !particles.IsBackground(hits.Particle[s]);
                        }
                        q.hit[r] = seen.Count > 0 && !own ? Reconstructed.Background : Families(seen, particles) <= 1 ? Reconstructed.Good : Reconstructed.Ambiguous;
                        comparedIn.Add(hits.Collection[r]);
                        Keep(r, seen);
                        continue;
                    }
                    Vec3 p = hits.Position[r];
                    int cx = At(p.X), cy = At(p.Y), cz = At(p.Z);
                    seen.Clear();
                    seenFar.Clear();
                    // ownNear, ownFar: a simulated hit of the event's own (not background) within reach
                    bool near = false, anywhere = false, unowned = false, ownNear = false, ownFar = false;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                if (!grid.TryGetValue(Cell(cx + dx, cy + dy, cz + dz), out List<int> there)) continue;
                                foreach (int s in there)
                                {
                                    double d = (hits.Position[s] - p).Magnitude;
                                    if (d > far) continue;
                                    anywhere = true;
                                    stoodFor[s] = true;
                                    bool own = !particles.IsBackground(hits.Particle[s]);
                                    ownFar |= own;
                                    seenFar.Add(hits.Particle[s]);
                                    if (d > good) continue;
                                    near = true;
                                    ownNear |= own;
                                    if (hits.Particle[s] >= 0) seen.Add(hits.Particle[s]);
                                    else unowned = true;
                                }
                            }
                    q.hit[r] = !anywhere ? (noiseIn != null && noiseIn(e.Collections[hits.Collection[r]]) ? Reconstructed.Noise : Reconstructed.Wrong)
                        : !near ? (ownFar ? Reconstructed.Ambiguous : Reconstructed.Background)
                        : !ownNear ? Reconstructed.Background
                        : Families(seen, particles) + (unowned && seen.Count == 0 ? 1 : 0) <= 1 ? Reconstructed.Good : Reconstructed.Ambiguous;
                    if (anywhere) comparedIn.Add(hits.Collection[r]);
                    if (near) Keep(r, seen);
                    else if (anywhere) Keep(r, seenFar);
                }
                for (; keptUpTo < hits.Count; keptUpTo++) q.particlesEnd[keptUpTo] = matched.Count;
                q.particlesOf = matched.ToArray();
                foreach (int r in reconstructed)
                {
                    if (q.hit[r] == Reconstructed.Wrong && !comparedIn.Contains(hits.Collection[r])) q.hit[r] = Reconstructed.Unknown;
                    q.Count(q.hit[r]);
                }
                foreach (int s in simulated)
                    if (!stoodFor[s] && !particles.IsBackground(hits.Particle[s])) { q.hitMissed[s] = true; q.Missed++; }
            }

            // ---- tracks ----
            if (tracksLinked)
            {
                var found = new bool[particles.Count];
                var of = new HashSet<int>[tracks.Count];
                // A collection the file links none of to a particle (a projection, a detector's own segments)
                // has nothing to compare with: its tracks are not judged, not wrong. Nor is a track with no link
                // and no point of its own: a segment that draws nothing (its track's links go to the segments
                // that draw it), or a track its segments draw, which are judged as it is.
                var linkedIn = new HashSet<int>();
                for (int t = 0; t < tracks.Count; t++)
                {
                    of[t] = TruthLinks.IndicesOf(e, new ItemRef(ItemKind.Track, t), ItemKind.Particle);
                    if (of[t].Count > 0) linkedIn.Add(tracks.Collection[t]);
                }
                // whether a track has a point of its own: its count, else a point that names it (looked for once, when asked)
                bool[] owning = null;
                bool HasPoints(int t)
                {
                    if (tracks.PointCount[t] > 0) return true;
                    if (owning == null)
                    {
                        owning = new bool[tracks.Count];
                        ReadOnlySpan<ItemRef> owners = e.TrackPoints.Owner;
                        foreach (ItemRef owner in owners)
                            if (owner.Kind == ItemKind.Track && owner.Index >= 0 && owner.Index < owning.Length) owning[owner.Index] = true;
                    }
                    return owning[t];
                }
                for (int t = 0; t < tracks.Count; t++)
                {
                    // a particle and what it made (a delta electron it knocked out, linked by a hit or two) are one: the track is its
                    int n = Families(of[t], particles);
                    bool own = false;
                    foreach (int p in of[t]) own |= !particles.IsBackground(p);
                    q.track[t] = n > 0 && !own ? Reconstructed.Background : n == 1 ? Reconstructed.Good : n > 1 ? Reconstructed.Ambiguous
                        : linkedIn.Contains(tracks.Collection[t]) && HasPoints(t) ? Reconstructed.Wrong : Reconstructed.Unknown;
                    q.Count(q.track[t]);
                    q.tracksBy[(int)q.track[t]]++;
                    foreach (int p in of[t])
                        if (p >= 0 && p < found.Length) found[p] = true;
                }
                var left = new int[particles.Count];
                foreach (int s in simulated)
                    if (hits.Particle[s] >= 0 && hits.Particle[s] < left.Length) left[hits.Particle[s]]++;
                for (int p = 0; p < particles.Count; p++)
                    if (!found[p] && particles.Charge[p] != 0 && left[p] >= HitsForATrack && !particles.IsBackground(p)) { q.particleMissed[p] = true; q.Missed++; }
            }
            return q;
        }

        /// <summary>
        /// How many particles of a set are apart: one whose ancestors (its parent, its parent's…) include another of the set
        /// counts with it, as what that one made — a delta electron a pion knocked out, sharing a hit of its track. A track or
        /// a hit of a particle and of its own secondaries is that particle's, not ambiguous.
        /// </summary>
        public static int Families(HashSet<int> of, ParticleTable particles)
        {
            if (of.Count <= 1) return of.Count;
            ReadOnlySpan<int> parent = particles.Parent;
            int apart = 0;
            foreach (int p in of)
            {
                bool madeByAnother = false;
                int up = p >= 0 && p < parent.Length ? parent[p] : -1;
                for (int steps = 0; up >= 0 && up < parent.Length && steps < 64; steps++)
                {
                    if (of.Contains(up)) { madeByAnother = true; break; }
                    up = parent[up];
                }
                if (!madeByAnother) apart++;
            }
            return Math.Max(1, apart);
        }
    }
}
