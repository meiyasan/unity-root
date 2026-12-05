using System;
using System.Collections.Generic;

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
    }

    /// <summary>
    /// The reconstruction of an event held against its simulation — which only makes sense when the two
    /// are of the same event (a file read as it is; never a simulation run again beside a file's
    /// reconstruction). Any experiment's: nothing is asked of a collection's name.
    ///
    /// A reconstructed hit is compared with the simulated hits: by the file's own links where it has
    /// them, else by where it lies — good with the hits of one particle within <see cref="GoodCm"/>,
    /// ambiguous with several particles' there or with one only within <see cref="FarCm"/>, wrong with
    /// none. A simulated hit with no reconstructed hit within <see cref="FarCm"/> was missed.
    /// A reconstructed track is compared by the links to the particles: one particle, good; several,
    /// ambiguous; none (in an event that has such links), wrong. A charged particle that left hits and
    /// has no track was missed.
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

        /// <summary>Whether the event holds anything simulated: only then is what was generated one stage among others.</summary>
        public bool HasSimulation { get; private set; }
        /// <summary>Whether the event holds both a reconstruction and a simulation to hold it against.</summary>
        public bool Compared { get; private set; }
        public int Good { get; private set; }
        public int Ambiguous { get; private set; }
        public int Wrong { get; private set; }
        /// <summary>Reconstructed hits with nothing simulated about them, in collections that hold noise.</summary>
        public int Noise { get; private set; }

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
                kept = null; // judged again
            }
        }
        /// <summary>Simulated hits and particles the reconstruction has nothing for.</summary>
        public int Missed { get; private set; }

        public Reconstructed OfHit(int i) => i >= 0 && i < hit.Length ? hit[i] : Reconstructed.Unknown;
        public Reconstructed OfTrack(int i) => i >= 0 && i < track.Length ? track[i] : Reconstructed.Unknown;
        public bool HitMissed(int i) => i >= 0 && i < hitMissed.Length && hitMissed[i];
        public bool ParticleMissed(int i) => i >= 0 && i < particleMissed.Length && particleMissed[i];

        // One event at a time is drawn, by several layers: the last worked out is kept.
        private static Event keptFor;
        private static RecoQuality kept;
        private static double keptGood, keptFar;

        /// <summary>The comparison for an event, worked out once.</summary>
        public static RecoQuality Of(Event e)
        {
            if (e == null) e = Event.Empty;
            if (kept != null && ReferenceEquals(keptFor, e) && keptGood == GoodCm && keptFar == FarCm) return kept;
            kept = Compare(e);
            keptFor = e;
            keptGood = GoodCm;
            keptFar = FarCm;
            return kept;
        }

        private void Count(Reconstructed q)
        {
            if (q == Reconstructed.Good) Good++;
            else if (q == Reconstructed.Ambiguous) Ambiguous++;
            else if (q == Reconstructed.Wrong) Wrong++;
            else if (q == Reconstructed.Noise) Noise++;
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

            var simulated = new List<int>();
            var reconstructed = new List<int>();
            for (int i = 0; i < hits.Count; i++)
            {
                if (hits.Stage[i] == Stage.Simulation) simulated.Add(i);
                else if (hits.Stage[i] == Stage.Reconstruction) reconstructed.Add(i);
            }
            bool tracksLinked = TruthLinks.Matched(e, ItemKind.Track) > 0;
            q.HasSimulation = simulated.Count > 0 || e.Count(ItemKind.Particle, Stage.Simulation) > 0;
            q.Compared = (simulated.Count > 0 && reconstructed.Count > 0) || tracksLinked;

            // ---- hits ----
            if (simulated.Count > 0 && reconstructed.Count > 0)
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
                // The detector's own word for "the same place": the cell a hit is in. A calorimeter's cell is
                // wider than any distance worth asking for, and its reconstructed hit sits at the cell's centre.
                var byCell = new Dictionary<ulong, List<int>>();
                foreach (int s in simulated)
                {
                    ulong id = hits.CellId[s];
                    if (id == 0) continue;
                    if (!byCell.TryGetValue(id, out List<int> there)) byCell[id] = there = new List<int>();
                    there.Add(s);
                }
                var seen = new HashSet<int>();
                var stoodFor = new bool[hits.Count];
                foreach (int r in reconstructed)
                {
                    // the file's own word first: links from this hit to simulated hits
                    HashSet<int> linked = TruthLinks.IndicesOf(e, new ItemRef(ItemKind.Hit, r), ItemKind.Hit);
                    if (linked != null && linked.Count > 0)
                    {
                        seen.Clear();
                        foreach (int s in linked)
                        {
                            if (s < 0 || s >= hits.Count) continue;
                            stoodFor[s] = true;
                            seen.Add(hits.Particle[s]);
                        }
                        q.hit[r] = seen.Count <= 1 ? Reconstructed.Good : Reconstructed.Ambiguous;
                        q.Count(q.hit[r]);
                        continue;
                    }
                    if (hits.CellId[r] != 0 && byCell.TryGetValue(hits.CellId[r], out List<int> sameCell))
                    {
                        seen.Clear();
                        foreach (int s in sameCell)
                        {
                            stoodFor[s] = true;
                            seen.Add(hits.Particle[s]);
                        }
                        q.hit[r] = seen.Count <= 1 ? Reconstructed.Good : Reconstructed.Ambiguous;
                        q.Count(q.hit[r]);
                        continue;
                    }
                    Vec3 p = hits.Position[r];
                    int cx = At(p.X), cy = At(p.Y), cz = At(p.Z);
                    seen.Clear();
                    bool near = false, anywhere = false, unowned = false;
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
                                    if (d > good) continue;
                                    near = true;
                                    if (hits.Particle[s] >= 0) seen.Add(hits.Particle[s]);
                                    else unowned = true;
                                }
                            }
                    q.hit[r] = !anywhere ? (noiseIn != null && noiseIn(e.Collections[hits.Collection[r]]) ? Reconstructed.Noise : Reconstructed.Wrong)
                        : !near ? Reconstructed.Ambiguous
                        : seen.Count + (unowned && seen.Count == 0 ? 1 : 0) <= 1 ? Reconstructed.Good : Reconstructed.Ambiguous;
                    q.Count(q.hit[r]);
                }
                foreach (int s in simulated)
                    if (!stoodFor[s]) { q.hitMissed[s] = true; q.Missed++; }
            }

            // ---- tracks ----
            if (tracksLinked)
            {
                var found = new bool[particles.Count];
                for (int t = 0; t < tracks.Count; t++)
                {
                    HashSet<int> of = TruthLinks.IndicesOf(e, new ItemRef(ItemKind.Track, t), ItemKind.Particle);
                    int n = of?.Count ?? 0;
                    q.track[t] = n == 1 ? Reconstructed.Good : n > 1 ? Reconstructed.Ambiguous : Reconstructed.Wrong;
                    q.Count(q.track[t]);
                    if (of != null)
                        foreach (int p in of)
                            if (p >= 0 && p < found.Length) found[p] = true;
                }
                var left = new int[particles.Count];
                foreach (int s in simulated)
                    if (hits.Particle[s] >= 0 && hits.Particle[s] < left.Length) left[hits.Particle[s]]++;
                for (int p = 0; p < particles.Count; p++)
                    if (!found[p] && particles.Charge[p] != 0 && left[p] >= HitsForATrack) { q.particleMissed[p] = true; q.Missed++; }
            }
            return q;
        }
    }
}
