using System;
using System.Collections.Generic;
using System.IO;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What the particle gun fires in an experiment that has a file of collisions
    /// (<see cref="EventDisplay.CollisionFile"/>): one of the file's collisions, as its generator
    /// made it — the particles leaving the interaction point and the beams arriving there, nothing
    /// that a time frame laid over it — then simulated here as the gun's particles are.
    ///
    /// Two Fires do not give the same picture: with a seed (the simulation's, ROOT > Viewer >
    /// Geant4) the collision is that seed's — which of the file's, and how far it is turned about
    /// the beam axis — and Geant4 moves the seed on after each run, so the next Fire takes the next;
    /// with the seed at 0 both are drawn afresh each time. The collisions chosen among are those
    /// that fill the detector, with tracks leaving it sideways (<see cref="Choice"/>), not those
    /// that go all along the beams.
    /// </summary>
    public static class Collisions
    {
        /// <summary>How a collision's events begin their name: they are the gun's (<see cref="FireRun.OfTheGun"/>).</summary>
        public const string SourcePrefix = "Collision from ";

        /// <summary>The most entries of a file looked at: enough for variety, read once.</summary>
        public const int MostEntries = 24;

        private static string ChoiceKey => "RootView.GunFiresCollisions:" + Application.dataPath + ":" + (ExperimentScene.OfActiveScene()?.Experiment ?? string.Empty);

        /// <summary>The scene's file of collisions, full path; null if its experiment has none.</summary>
        public static string File
        {
            get
            {
                string file = EventDisplay.OfActiveScene()?.CollisionFile;
                return string.IsNullOrEmpty(file) ? null : ExperimentScene.Absolute(file);
            }
        }

        /// <summary>Whether the gun fires collisions where it can: per experiment, on unless the user chose single particles.</summary>
        public static bool Chosen
        {
            get => EditorPrefs.GetBool(ChoiceKey, true);
            set => EditorPrefs.SetBool(ChoiceKey, value);
        }

        /// <summary>Whether Fire fires a collision now: the experiment has a file of them, and they are chosen.</summary>
        public static bool On => File != null && Chosen;

        /// <summary>Why a collision cannot be fired, in a line; null if it can.</summary>
        public static string Unavailable =>
            File == null ? "This scene's experiment has no file of collisions."
            : !System.IO.File.Exists(File) ? "The file of collisions is not there: " + File
            : !Toolchain.BridgeIsBuilt ? "The bridge to ROOT is not built yet (" + Where.BuildBridge + ")."
            : null;

        /// <summary>What a Fire of collisions makes, in a line ("Collision from collisions.root").</summary>
        public static string What => SourcePrefix + Path.GetFileName(File ?? string.Empty);

        private static List<Physics.Event> kept;
        private static string keptFor;

        // Which of a frame's collisions is taken (FrameCollisions: the one its impact is the start of, the time its file
        // lists for the candidate's busiest collision where it lists them; none where the file prefers none); a new rule,
        // a new number.
        private const int CollisionRule = 4;

        /// <summary>
        /// The collisions of the file (of its first <see cref="MostEntries"/> entries), each the
        /// collision alone. Read once and kept, in memory and in the Library (a few kilobytes, where the
        /// file is many megabytes); read again when the file changes. Null and why if they cannot be.
        /// </summary>
        public static IReadOnlyList<Physics.Event> All(out string problem)
        {
            problem = Unavailable;
            if (problem != null) return null;
            string file = File;
            var info = new FileInfo(file);
            // (with the rule that says which of a frame's collisions is its own: kept collisions found by another are read again)
            string stamp = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{MostEntries}|{CollisionRule}";
            if (kept != null && keptFor == stamp) return kept;
            string cache = Path.Combine(Toolchain.ProjectDirectory, "Library", "RootView", "collisions-" + Hash(stamp) + ".rve");
            List<Physics.Event> made = null;
            if (System.IO.File.Exists(cache))
            {
                try { made = EventIO.Load(cache); }
                catch (Exception) { made = null; } // written by another version: read the file again
            }
            if (made == null || made.Count == 0)
            {
                List<Physics.Event> read = PodioTools.ReadEntries(file, 0, MostEntries, out problem);
                if (read == null) return null;
                made = new List<Physics.Event>();
                foreach (Physics.Event one in read)
                {
                    Physics.Event collision = InteractionPoint.Collision(one);
                    if (Geant4Tools.Primaries(collision).Count > 0) made.Add(collision);
                }
                if (made.Count == 0)
                {
                    problem = Path.GetFileName(file) + " holds no generated collision (no generator particles in its first entries).";
                    return null;
                }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cache));
                    EventIO.Save(cache, made);
                }
                catch (IOException) { } // kept in memory only
            }
            kept = made;
            keptFor = stamp;
            return kept;
        }

        /// <summary>
        /// Below this pseudorapidity a particle leaves the vertex sideways, into the barrel (45° from
        /// the beam at 0.88, 25° at 1.5): what fans out across the picture instead of along the beams.
        /// </summary>
        public const double WideEta = 1.5;

        /// <summary>GeV: the least transverse momentum of a wide track that counts: enough to cross the tracker before the field curls it.</summary>
        public const double WidePt = 0.3;

        /// <summary>How many wide tracks make a collision that fills the detector.</summary>
        public const int WideTracks = 3;

        /// <summary>The fewest collisions Fire chooses among: when few fill the detector, the best of the others join them, so the same two do not come back every time.</summary>
        public const int LeastChoice = 6;

        /// <summary>
        /// How far a collision fills the detector: its charged primaries leaving at a wide angle
        /// (|η| &lt; <see cref="WideEta"/>, pT at least <see cref="WidePt"/>), and the sum of their pT.
        /// Background merged into the event is none of its primaries.
        /// </summary>
        public static (int Tracks, double Pt) Wide(Physics.Event e)
        {
            ParticleTable p = e.Particles;
            int tracks = 0;
            double sum = 0;
            for (int i = 0; i < p.Count; i++)
            {
                if (p.Stage[i] != Stage.Generator || p.Status[i] != ParticleStatus.Primary || p.IsBackground(i) || p.Charge[i] == 0) continue;
                Vec3 m = p.Momentum[i];
                double pt = Math.Sqrt(m.X * m.X + m.Y * m.Y);
                if (pt < WidePt || Math.Abs(m.Eta) >= WideEta) continue;
                tracks++;
                sum += pt;
            }
            return (tracks, sum);
        }

        /// <summary>A collision that makes a picture: at least <see cref="WideTracks"/> charged tracks fanning out sideways from the vertex.</summary>
        public static bool Lively(Physics.Event e) => Wide(e).Tracks >= WideTracks;

        /// <summary>
        /// The collisions Fire chooses among, the widest first: those that fill the detector
        /// (<see cref="Lively"/>), and when they are fewer than <see cref="LeastChoice"/>, the
        /// best-ranked of the others (most wide tracks, then most wide pT) up to that many, as long as
        /// they have one wide track at least; if none has, all of them.
        /// </summary>
        public static List<Physics.Event> Choice(IReadOnlyList<Physics.Event> all)
        {
            var ranked = new List<(Physics.Event Event, int Tracks, double Pt, int Order)>();
            for (int i = 0; i < all.Count; i++)
            {
                (int tracks, double pt) = Wide(all[i]);
                ranked.Add((all[i], tracks, pt, i));
            }
            ranked.Sort((a, b) => a.Tracks != b.Tracks ? b.Tracks.CompareTo(a.Tracks) : a.Pt != b.Pt ? b.Pt.CompareTo(a.Pt) : a.Order.CompareTo(b.Order));
            var pool = new List<Physics.Event>();
            foreach (var one in ranked)
                if (one.Tracks >= WideTracks || (pool.Count < LeastChoice && one.Tracks > 0)) pool.Add(one.Event);
            // none leaves sideways at all: any of them rather than none
            if (pool.Count == 0) foreach (var one in ranked) pool.Add(one.Event);
            return pool;
        }

        /// <summary>
        /// Some collisions to fire, their paths traced through the field (null and why if there are
        /// none), taken from <see cref="Choice"/>: which of them, and how far each is turned about the
        /// beam axis, follow the simulation's seed — the seed's own collision with a seed, drawn
        /// afresh with 0.
        /// </summary>
        public static List<Physics.Event> Next(int count, out string problem)
        {
            IReadOnlyList<Physics.Event> all = All(out problem);
            if (all == null) return null;
            List<Physics.Event> pool = Choice(all);
            long seed = Geant4Tools.Settings.Seed;
            var random = seed > 0 ? new System.Random((int)(seed % int.MaxValue)) : new System.Random();
            var made = new List<Physics.Event>();
            for (int n = 0; n < Math.Max(1, count); n++)
            {
                // with a seed the chosen collisions in turn as the seed moves on; without, any of them
                int pick = seed > 0 ? (int)((seed + n) % pool.Count) : random.Next(pool.Count);
                Physics.Event collision = InteractionPoint.Collision(pool[pick], random.NextDouble() * 2 * Math.PI);
                EventHeader header = collision.Header;
                header.Source = What;
                Physics.Event renamed = EventMerge.Combine(collision, Physics.Event.Empty, header);
                Paths.BeamLeadCm = EventTools.Gun.Beams.LeadCm;
                made.Add(Paths.Fill(renamed, FieldTools.Current, out _));
            }
            return made;
        }

        private static string Hash(string text)
        {
            unchecked
            {
                ulong h = 1469598103934665603UL;
                foreach (char c in text) { h ^= c; h *= 1099511628211UL; }
                return h.ToString("x16").Substring(0, 10);
            }
        }
    }
}
