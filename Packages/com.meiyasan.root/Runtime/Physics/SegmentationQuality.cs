using System;
using System.Collections.Generic;

namespace RootView.Physics
{
    /// <summary>Whether a reconstructed hit was put in the right collision (<see cref="SegmentationQuality"/>).</summary>
    public enum Segmented : byte
    {
        /// <summary>
        /// Nothing to judge it by: its collection holds nothing to compare with, it stands for a particle the truth
        /// gives neither a collision nor the background (which could be any collision's), or, as the file gives it,
        /// nothing is said of the hit.
        /// </summary>
        Unknown = 0,
        /// <summary>Put in the collision it stands for; or rejected, standing for no collision (noise, a ghost, background).</summary>
        Right = 1,
        /// <summary>It stands for several collisions at once (or a collision and the background): no one collision is right.</summary>
        Shared = 2,
        /// <summary>Put in another collision than its own, in a collision while it stands for none, or rejected while it is a collision's.</summary>
        Wrong = 3,
    }

    /// <summary>
    /// A reconstruction's segmentation of the hits into collisions laid over one another (<see cref="Verdict"/>)
    /// held against the true collisions: which collision each reconstructed hit should have been put in. When the
    /// reconstruction's file says it of each hit (<see cref="Verdict.TrueSlots"/>), that; else through the simulated
    /// hits it stands for (<see cref="RecoQuality.ParticlesOf"/>) and their particles' collisions in the ground truth
    /// (<see cref="Truth"/>), as the truth has them now.
    ///
    /// The reconstruction numbers its collisions its own way: each of its numbers is matched to the true
    /// collision it shares the most hits with, each to one at most (<see cref="CollisionOfSlot"/>). Only the hits
    /// of one collision count in this: a number is matched by the collision's hits it holds, however many of none
    /// it holds besides (the background, a collision the candidate does not list), which are judged on their own: kept while
    /// they are none's. A hit is then right when it was put in its
    /// own collision's number, or rejected while it stands for no collision (nothing simulated, only background,
    /// or no collision of the event, as the file says it); wrong when it was put elsewhere, rejected while it is a
    /// collision's, or put in a collision while it is none's; shared when it stands for several collisions at
    /// once (known through the simulated hits only). A hit that stands for a particle the truth gives neither a
    /// collision nor the background is not judged: that particle could be any collision's. Nothing of any one
    /// experiment here.
    /// </summary>
    public sealed class SegmentationQuality
    {
        private Segmented[] hit = Array.Empty<Segmented>();
        // the true collision each number of the reconstruction was matched to; a number not in it, none
        private Dictionary<int, int> collisionOf = new Dictionary<int, int>();
        private readonly List<int> slots = new List<int>();
        private readonly HashSet<int> numbered = new HashSet<int>(); // the same, to find each once
        // of the hits it holds, how many the comparison with the simulation found each way (by the quality's number)
        private readonly int[] held = new int[6];
        private Truth truth;

        /// <summary>Segmented hits put in the collision they stand for, or rejected rightly.</summary>
        public int Right { get; private set; }
        /// <summary>Segmented hits that stand for several collisions at once.</summary>
        public int Shared { get; private set; }
        /// <summary>Segmented hits put in another collision, in a collision while they stand for none, or rejected while they are a collision's.</summary>
        public int Wrong { get; private set; }
        /// <summary>Segmented hits with nothing to judge them by.</summary>
        public int NotJudged { get; private set; }
        /// <summary>Of the right: hits rejected that stand for no collision (nothing simulated, only background, or none of the event's as the file says it).</summary>
        public int RejectedRightly { get; private set; }
        /// <summary>Of the wrong: hits rejected that are a collision's.</summary>
        public int RejectedWrongly { get; private set; }
        /// <summary>Of the wrong: hits put in a collision that stand for none (nothing simulated, only background, or none of the event's as the file says it).</summary>
        public int KeptWrongly { get; private set; }

        /// <summary>Whether it was held against the true collisions the reconstruction's file gives each hit (<see cref="Verdict.TrueSlots"/>), rather than through the simulated hits.</summary>
        public bool FromTrueSlots { get; private set; }

        /// <summary>Reconstructed hits the segmentation does not hold: it did not score them. Not counted in the four above.</summary>
        public int NotScored { get; private set; }

        /// <summary>
        /// Whether nothing else judges the reconstructed hits the segmentation does not hold: they are not held against
        /// simulated ones (<see cref="RecoQuality.HitsCompared"/>). Drawn beside the segmented hits, they then go with
        /// those whose collision is not judged (<see cref="Segmented.Unknown"/>), not in the reconstruction's plain
        /// colour, which is the right collision's.
        /// </summary>
        public bool NotScoredNotJudged { get; private set; }

        /// <summary>
        /// Of the hits the segmentation holds, how many the comparison with the simulation found this well
        /// (<see cref="RecoQuality.OfHit"/>): what the quality's own count holds of them. None where the reconstructed
        /// hits are not held against simulated ones.
        /// </summary>
        public int Holds(Reconstructed quality) => (int)quality < held.Length ? held[(int)quality] : 0;

        /// <summary>The reconstruction's collision numbers (1, 2, 3…) that hold a reconstructed hit, in order.</summary>
        public IReadOnlyList<int> Slots => slots;

        /// <summary>How each segmented reconstructed hit stands; <see cref="Segmented.Unknown"/> for a hit the segmentation does not hold.</summary>
        public Segmented OfHit(int i) => i >= 0 && i < hit.Length ? hit[i] : Segmented.Unknown;

        /// <summary>The true collision (1, 2, 3…) a number of the reconstruction was matched to; 0: none.</summary>
        public int CollisionOfSlot(int slot) => slot >= 1 && collisionOf.TryGetValue(slot, out int collision) ? collision : 0;

        /// <summary>The truth's name of the process of the collision a number of the reconstruction was matched to; empty if none (or if the truth names none: the file's own truth gives numbers only).</summary>
        public string ProcessOfSlot(int slot)
        {
            int c = CollisionOfSlot(slot);
            return truth != null && c >= 1 && c <= truth.Processes.Count ? truth.Processes[c - 1] ?? string.Empty : string.Empty;
        }

        /// <summary>How many segmented hits are judged so: <see cref="Right"/>, <see cref="Shared"/>, <see cref="Wrong"/> or <see cref="NotJudged"/>.</summary>
        public int Count(Segmented judged) =>
            judged == Segmented.Right ? Right : judged == Segmented.Shared ? Shared : judged == Segmented.Wrong ? Wrong : NotJudged;

        // One event at a time is drawn, by several layers: the last worked out is kept, with what it was
        // worked out from (each kept for its event by its own setting: the layout, the scheme, the distances, the noise).
        private static Event keptFor;
        private static Verdict keptVerdict;
        private static Truth keptTruth;
        private static RecoQuality keptQuality;
        private static SegmentationQuality kept;

        /// <summary>
        /// The segmentation of an event held against its truth, worked out once; null when the event has no
        /// segmentation, or, without the true collisions in the reconstruction's file, no truth that names a
        /// collision or no reconstructed hits held against simulated ones.
        /// </summary>
        public static SegmentationQuality Of(Event e)
        {
            if (FrameOverlay.IsOverlay(e)) return null; // a frame's candidates laid over one another are not judged
            if (e == null) e = Event.Empty;
            Verdict verdict = Verdict.Of(e);
            Truth truth = Truth.Of(e); // first: it says which particles are background
            RecoQuality quality = RecoQuality.Of(e);
            if (ReferenceEquals(keptFor, e) && ReferenceEquals(keptVerdict, verdict) && ReferenceEquals(keptTruth, truth) && ReferenceEquals(keptQuality, quality)) return kept;
            keptFor = e;
            keptVerdict = verdict;
            keptTruth = truth;
            keptQuality = quality;
            return kept = Judge(e, verdict, truth, quality);
        }

        // What a reconstructed hit stands for, by the truth: nothing of a collision (none simulated, or background
        // only), one collision, several, or nothing known.
        private enum Stands : byte { Unknown, NoCollision, One, Several }

        private static Stands StandsFor(Event e, Truth truth, RecoQuality quality, int i, out int collision)
        {
            collision = 0;
            Reconstructed q = quality.OfHit(i);
            if (q == Reconstructed.Unknown) return Stands.Unknown;
            // nothing simulated where it is: the detector's noise, a ghost
            if (q == Reconstructed.Noise || q == Reconstructed.Wrong) return Stands.NoCollision;
            // Else by the particles it was matched to, as the truth has them now: the comparison may have been worked
            // out before the truth said which particles are background, or for another scheme. A particle the truth
            // gives neither a collision nor the background could be any collision's: the hit's own is not known.
            ParticleTable particles = e.Particles;
            bool background = false, several = false, unknown = false;
            foreach (int p in quality.ParticlesOf(i))
            {
                int of = p >= 0 && p < truth.Slots.Length ? truth.Slots[p] : 0;
                if (of >= 1)
                {
                    if (collision == 0) collision = of;
                    else if (collision != of) several = true;
                }
                else if (particles.IsBackground(p) || (p >= 0 && p < truth.Origins.Length && truth.Origins[p].IsBackground)) background = true;
                else unknown = true;
            }
            if (several || (background && collision > 0)) return Stands.Several;
            if (unknown) return Stands.Unknown;
            if (collision > 0) return Stands.One;
            return background ? Stands.NoCollision : Stands.Unknown;
        }

        /// <summary>Works the judgement out afresh; null as <see cref="Of"/> says. The true collisions in the reconstruction's file first, when it has them.</summary>
        public static SegmentationQuality Judge(Event e, Verdict verdict, Truth truth, RecoQuality quality)
        {
            if (e == null || verdict == null || !verdict.HasSegmentation) return null;
            if (verdict.HasTrueSlots) return ByTrueSlots(e, verdict, quality);
            // through the simulated hits: a truth that names no collision (the background alone, say) has none to hold the numbers against
            if (truth == null || !truth.HasProcess || quality == null || !quality.HitsCompared) return null;
            HitTable hits = e.Hits;
            var judged = new SegmentationQuality { truth = truth, hit = new Segmented[hits.Count] };
            var slotOf = new int[hits.Count];
            var stands = new Stands[hits.Count];
            var collisionOfHit = new int[hits.Count];

            // the hits in common between each number of the reconstruction and each collision of the truth
            var common = new Dictionary<(int Slot, int Collision), int>();
            for (int i = 0; i < hits.Count; i++)
            {
                slotOf[i] = -1;
                if (hits.Stage[i] != Stage.Reconstruction) continue;
                int slot = slotOf[i] = judged.Held(e, verdict, quality, i);
                if (slot < 0) continue;
                stands[i] = StandsFor(e, truth, quality, i, out collisionOfHit[i]);
                if (slot >= 1 && stands[i] == Stands.One)
                {
                    common.TryGetValue((slot, collisionOfHit[i]), out int n);
                    common[(slot, collisionOfHit[i])] = n + 1;
                }
            }
            judged.slots.Sort();

            judged.collisionOf = Match(common);

            for (int i = 0; i < hits.Count; i++)
            {
                int slot = slotOf[i];
                if (slot < 0) continue;
                Segmented j;
                switch (stands[i])
                {
                    case Stands.NoCollision:
                        j = slot == 0 ? Segmented.Right : Segmented.Wrong;
                        if (slot == 0) judged.RejectedRightly++;
                        else judged.KeptWrongly++;
                        break;
                    case Stands.Several:
                        j = Segmented.Shared;
                        break;
                    case Stands.One:
                        j = slot >= 1 && judged.CollisionOfSlot(slot) == collisionOfHit[i] ? Segmented.Right : Segmented.Wrong;
                        if (slot == 0) judged.RejectedWrongly++;
                        break;
                    default:
                        j = Segmented.Unknown;
                        break;
                }
                judged.Set(i, j);
            }
            return judged;
        }

        private void Set(int i, Segmented j)
        {
            hit[i] = j;
            if (j == Segmented.Right) Right++;
            else if (j == Segmented.Shared) Shared++;
            else if (j == Segmented.Wrong) Wrong++;
            else NotJudged++;
        }

        // A reconstructed hit's collision number (below 0: not held), counted: not scored, or one more of its number
        // and of how it stands against the simulation.
        private int Held(Event e, Verdict verdict, RecoQuality quality, int i)
        {
            int slot = verdict.SlotOf(e, i);
            if (slot < 0)
            {
                NotScored++;
                return slot;
            }
            if (slot >= 1 && numbered.Add(slot)) slots.Add(slot);
            if (quality != null && quality.HitsCompared) held[(int)quality.OfHit(i)]++;
            return slot;
        }

        // Each number of the reconstruction to the true collision it shares the most hits with, the largest share
        // first (then the lower number, then the lower collision); a number and a collision matched once each at
        // most. Only a collision's hits count (1, 2, 3…): hits of none, however many, neither match a number nor keep
        // it from its collision. The collision of each number matched, by the number: a table as large as the numbers
        // used, whatever they are.
        private static Dictionary<int, int> Match(Dictionary<(int Slot, int Collision), int> common)
        {
            var pairs = new List<KeyValuePair<(int Slot, int Collision), int>>();
            foreach (KeyValuePair<(int Slot, int Collision), int> pair in common)
                if (pair.Key.Slot >= 1 && pair.Key.Collision >= 1) pairs.Add(pair);
            pairs.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Key.Slot != b.Key.Slot ? a.Key.Slot.CompareTo(b.Key.Slot) : a.Key.Collision.CompareTo(b.Key.Collision));
            var collisionOf = new Dictionary<int, int>();
            var taken = new HashSet<int>();
            foreach (KeyValuePair<(int Slot, int Collision), int> pair in pairs)
            {
                int slot = pair.Key.Slot, collision = pair.Key.Collision;
                if (collisionOf.ContainsKey(slot) || taken.Contains(collision)) continue;
                collisionOf[slot] = collision;
                taken.Add(collision);
            }
            return collisionOf;
        }

        // Held against the true collision of each hit the reconstruction's file gives (Verdict.TrueSlots), in numbers
        // of its own: 0 none of the candidate's (the background, or a collision the candidate does not list), 1, 2, 3…
        private static SegmentationQuality ByTrueSlots(Event e, Verdict verdict, RecoQuality quality)
        {
            HitTable hits = e.Hits;
            var judged = new SegmentationQuality { hit = new Segmented[hits.Count], FromTrueSlots = true, NotScoredNotJudged = quality == null || !quality.HitsCompared };
            var slotOf = new int[hits.Count];
            var trueOf = new int[hits.Count];
            var common = new Dictionary<(int Slot, int Collision), int>();
            for (int i = 0; i < hits.Count; i++)
            {
                slotOf[i] = -1;
                if (hits.Stage[i] != Stage.Reconstruction) continue;
                int slot = slotOf[i] = judged.Held(e, verdict, quality, i);
                if (slot < 0) continue;
                int truly = trueOf[i] = verdict.TrueSlotOf(e, i);
                if (slot >= 1 && truly >= 1)
                {
                    common.TryGetValue((slot, truly), out int n);
                    common[(slot, truly)] = n + 1;
                }
            }
            judged.slots.Sort();
            judged.collisionOf = Match(common);

            for (int i = 0; i < hits.Count; i++)
            {
                int slot = slotOf[i], truly = trueOf[i];
                if (slot < 0) continue;
                Segmented j;
                if (truly < 0) j = Segmented.Unknown; // the file says nothing of it
                else if (slot == 0)
                {
                    j = truly == 0 ? Segmented.Right : Segmented.Wrong;
                    if (truly == 0) judged.RejectedRightly++;
                    else judged.RejectedWrongly++;
                }
                else if (truly == 0)
                {
                    j = Segmented.Wrong;
                    judged.KeptWrongly++;
                }
                else j = judged.CollisionOfSlot(slot) == truly ? Segmented.Right : Segmented.Wrong;
                judged.Set(i, j);
            }
            return judged;
        }
    }
}
