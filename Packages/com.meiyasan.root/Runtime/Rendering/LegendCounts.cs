using System;
using System.Collections.Generic;
using RootView.Physics;

namespace RootView.Rendering
{
    /// <summary>
    /// What the legend's colours of the reconstruction's judgement count (<see cref="RecoQuality"/>), hits and tracks
    /// apart: the reconstructed hits and tracks of each judgement, the simulated hits and the particles missed. As the
    /// layers ask the filter (<see cref="EventFilter.PassesHit"/>, <see cref="EventFilter.PassesTrack"/>,
    /// <see cref="EventFilter.PassesParticle"/>), without its switches of what is shown (<see cref="EventFilter.Counting"/>):
    /// a category Off or Grey, or the segmentation's rejected hits hidden, leaves the counts as they are. An item of a
    /// collection switched off, or of a step or a repeat left off at first (<see cref="EventFilter.PassesCollection"/>), is
    /// not counted, nor one the rest of the filter leaves out (outside its time window, of another collision than the one
    /// chosen, cut by what it asks of the particles), which is counted apart (<see cref="LeftOut"/>). Hits as the judgement counts them, where the
    /// reconstructed hits are held against simulated ones (<see cref="RecoQuality.HitsCompared"/>); tracks where the file
    /// links some to particles (<see cref="RecoQuality.TracksLinked"/>): a track a line is drawn for (two points of its own
    /// or more), counted once where several collections draw it (made of the same hits: a track's segments, its projections
    /// to the calorimeters). Worked out once for an event, its judgement and the filter as it is.
    /// </summary>
    public sealed class LegendCounts
    {
        private readonly int[] hits = new int[6], tracks = new int[6], notCounted = new int[6], segmented = new int[6], leftOut = new int[6], segmentedLeftOut = new int[6];

        /// <summary>The reconstructed hits judged this well (<see cref="Reconstructed.Unknown"/>: not judged), of the collections drawn.</summary>
        public int Hits(Reconstructed quality) => (int)quality < hits.Length ? hits[(int)quality] : 0;

        /// <summary>
        /// The reconstructed tracks judged this well (<see cref="Reconstructed.Unknown"/>: not judged), of the collections drawn:
        /// those a line is drawn for, each once (<see cref="Count"/>).
        /// </summary>
        public int Tracks(Reconstructed quality) => (int)quality < tracks.Length ? tracks[(int)quality] : 0;

        /// <summary>
        /// The reconstructed tracks judged this well, of the collections drawn, that <see cref="Tracks"/> leaves out: no line
        /// is drawn for them (fewer than two points of their own), or another collection draws the same track (made of the
        /// same hits). What a tooltip says apart from the collections left out.
        /// </summary>
        public int TracksNotCounted(Reconstructed quality) => (int)quality < notCounted.Length ? notCounted[(int)quality] : 0;

        /// <summary>
        /// Of <see cref="Hits"/>, those a segmentation into collisions holds (<see cref="Verdict.SlotOf"/> 0 or more): what
        /// the legend leaves to the segmentation's own colours while its hits are drawn by whether each was put in the right
        /// collision (<see cref="SegmentationQuality.Holds"/>, of the collections drawn).
        /// </summary>
        public int Segmented(Reconstructed quality) => (int)quality < segmented.Length ? segmented[(int)quality] : 0;

        /// <summary>
        /// The reconstructed hits and tracks judged this well (<see cref="Reconstructed.Unknown"/>: not judged), of the
        /// collections drawn, that the rest of the filter leaves out of the drawing: outside its time window, of another
        /// collision than the one chosen, or cut by what it asks of their particles. What a tooltip
        /// says apart from the collections left out.
        /// </summary>
        public int LeftOut(Reconstructed quality) => (int)quality < leftOut.Length ? leftOut[(int)quality] : 0;

        /// <summary>Of the hits <see cref="LeftOut"/> counts, those a segmentation into collisions holds (as <see cref="Segmented"/> of <see cref="Hits"/>).</summary>
        public int SegmentedLeftOut(Reconstructed quality) => (int)quality < segmentedLeftOut.Length ? segmentedLeftOut[(int)quality] : 0;

        /// <summary>Simulated hits nothing reconstructed stands for (<see cref="RecoQuality.HitMissed"/>), of the collections drawn.</summary>
        public int MissedHits { get; private set; }

        /// <summary>Charged particles that left hits and have no track (<see cref="RecoQuality.ParticleMissed"/>), of the collections drawn.</summary>
        public int MissedParticles { get; private set; }

        /// <summary>The simulated hits and the particles missed, of the collections drawn, that the rest of the filter leaves out (as <see cref="LeftOut"/>).</summary>
        public int MissedLeftOut { get; private set; }

        // The counts kept for each event, as last asked about (going back to one just seen counts nothing again), with what
        // they were counted with: its judgement, its segmentation, which of its collections were on, and the rest of the
        // filter as it was.
        private sealed class Kept
        {
            public RecoQuality Quality;
            public Verdict Verdict;
            public bool[] On;
            public string Rest;
            public LegendCounts Counts;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Event, Kept> kept = new System.Runtime.CompilerServices.ConditionalWeakTable<Event, Kept>();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Event, Kept>.CreateValueCallback NewKept = e => new Kept();

        /// <summary>
        /// The counts of an event under a filter (null: the one in use): worked out again only when the event's judgement,
        /// its segmentation, the collections the filter lets through or the rest of what it asks are others (its charges
        /// and kinds, its cuts, the collision chosen, its time window); not when a category or a colour is switched off
        /// (<see cref="EventFilter.Counting"/>). Kept for each event.
        /// </summary>
        public static LegendCounts Of(Event e, EventFilter filter = null)
        {
            if (e == null) e = Event.Empty;
            filter = (filter ?? EventFilter.Current).Counting();
            RecoQuality quality = RecoQuality.Of(e);
            Verdict verdict = Verdict.Of(e);
            if (verdict != null && !verdict.HasSegmentation) verdict = null;
            bool[] on = CollectionsOn(e, filter);
            string rest = Rest(e, filter);
            Kept one = kept.GetValue(e, NewKept);
            lock (one)
            {
                if (one.Counts != null && ReferenceEquals(one.Quality, quality) && ReferenceEquals(one.Verdict, verdict) && Same(one.On, on) && one.Rest == rest) return one.Counts;
                LegendCounts counts = Count(e, filter, quality, verdict);
                one.Quality = quality;
                one.Verdict = verdict;
                one.On = on;
                one.Rest = rest;
                one.Counts = counts;
                return counts;
            }
        }

        /// <summary>The counts worked out afresh, of what <paramref name="quality"/> judged of an event, the hits <paramref name="verdict"/> segmented apart (null: none).</summary>
        public static LegendCounts Count(Event e, EventFilter filter, RecoQuality quality, Verdict verdict)
        {
            var counts = new LegendCounts();
            if (e == null || quality == null) return counts;
            filter = (filter ?? EventFilter.Current).Counting();
            // as the layers ask: while the filter leaves nothing of the event out, everything is drawn
            bool filtering = !filter.IsOpenFor(e);
            HitTable hitTable = e.Hits;
            if (quality.HitsCompared)
                for (int i = 0; i < hitTable.Count; i++)
                {
                    Stage stage = hitTable.Stage[i];
                    if (stage == Stage.Reconstruction)
                    {
                        if (!filter.PassesCollection(e, ItemKind.Hit, i)) continue;
                        int q = (int)quality.OfHit(i);
                        bool held = verdict != null && verdict.SlotOf(e, i) >= 0;
                        if (filtering && !filter.PassesHit(e, i))
                        {
                            counts.leftOut[q]++;
                            if (held) counts.segmentedLeftOut[q]++;
                            continue;
                        }
                        counts.hits[q]++;
                        if (held) counts.segmented[q]++;
                    }
                    else if (quality.HitMissed(i) && filter.PassesCollection(e, ItemKind.Hit, i))
                    {
                        if (filtering && !filter.PassesHit(e, i)) counts.MissedLeftOut++;
                        else counts.MissedHits++;
                    }
                }
            if (quality.TracksLinked)
            {
                TrackTable trackTable = e.Tracks;
                string[] drawn = DrawnTracks(e);
                var counted = new HashSet<(int, string)>();
                for (int t = 0; t < trackTable.Count; t++)
                {
                    if (!filter.PassesCollection(e, ItemKind.Track, t)) continue;
                    int q = (int)quality.OfTrack(t);
                    if (filtering && !filter.PassesTrack(e, t))
                    {
                        counts.leftOut[q]++;
                        continue;
                    }
                    // no line of its own, or the same track as one counted, drawn again by another collection
                    if (drawn[t] == null || (drawn[t].Length > 0 && !counted.Add((q, drawn[t])))) counts.notCounted[q]++;
                    else counts.tracks[q]++;
                }
                ParticleTable particles = e.Particles;
                for (int p = 0; p < particles.Count; p++)
                {
                    if (!quality.ParticleMissed(p) || !filter.PassesCollection(e, ItemKind.Particle, p)) continue;
                    if (filtering && !filter.PassesParticle(e, p)) counts.MissedLeftOut++;
                    else counts.MissedParticles++;
                }
            }
            return counts;
        }

        // The tracks a line is drawn for (TrackLayer: a track with two points of its own or more), by their index: null for
        // one that draws none (a track of one point, at its reference, or of none, whose segments draw it); else what it is
        // made of, the hits the file links it to (its measurements), as a key. Tracks of several collections made of the same
        // hits are one track drawn again (a track's segments and its projections to the calorimeters, which a reconstruction
        // keeps beside it with its links): counted once. Empty for one linked to no hit: counted alone.
        private static string[] DrawnTracks(Event e)
        {
            TrackTable tracks = e.Tracks;
            var keys = new string[tracks.Count];
            var points = new int[tracks.Count];
            ReadOnlySpan<ItemRef> owners = e.TrackPoints.Owner;
            foreach (ItemRef owner in owners)
                if (owner.Kind == ItemKind.Track && owner.Index >= 0 && owner.Index < points.Length) points[owner.Index]++;
            var made = new List<int>[tracks.Count];
            LinkTable links = e.Links;
            ReadOnlySpan<ItemRef> from = links.From, to = links.To;
            for (int l = 0; l < links.Count; l++)
            {
                ItemRef track = from[l], hit = to[l];
                if (track.Kind == ItemKind.Hit && hit.Kind == ItemKind.Track) (track, hit) = (hit, track);
                if (track.Kind != ItemKind.Track || hit.Kind != ItemKind.Hit || track.Index < 0 || track.Index >= points.Length || points[track.Index] < 2 || hit.Index < 0) continue;
                (made[track.Index] ?? (made[track.Index] = new List<int>())).Add(hit.Index);
            }
            for (int t = 0; t < keys.Length; t++)
            {
                if (points[t] < 2) continue;
                if (made[t] == null)
                {
                    keys[t] = string.Empty;
                    continue;
                }
                made[t].Sort();
                keys[t] = string.Join(",", made[t]);
            }
            return keys;
        }

        // What else of a filter the counts of an event depend on, beside the collections on (the layers' PassesHit,
        // PassesTrack, PassesParticle): nothing while it leaves nothing of the event out; else its charges and kinds, its
        // cuts, the collision chosen for the event and its time window for it, and the frame overlay's cursors (which copy
        // of a hit its candidates share is drawn). Asked of the filter as it counts (Counting): its stages all on, the
        // segmentation's rejected hits shown.
        private static string Rest(Event e, EventFilter filter)
        {
            if (filter.IsOpenFor(e)) return string.Empty;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var key = new System.Text.StringBuilder();
            foreach (bool on in new[] { filter.Generator, filter.Simulation, filter.Reconstruction, filter.Positive, filter.Negative, filter.Neutral, filter.PrimariesOnly, filter.GeneratorOnlyWhereNotSimulated, filter.HideGnnRejected, filter.HideRejectedCandidates })
                key.Append(on ? '1' : '0');
            key.Append(EventFilter.StageHighlighted.HasValue ? (int)EventFilter.StageHighlighted.Value : -1).Append(':').Append(StageColours.LitPickedFor(e)).Append('|');
            foreach (int pdg in filter.HiddenPdg) key.Append(pdg).Append(',');
            key.Append('|').Append(filter.Selection).Append('|');
            foreach (QuantityRange range in filter.Ranges)
                if (range != null && range.On) key.Append(range.Quantity).Append(':').Append(range.Min.ToString("R", invariant)).Append(':').Append(range.Max.ToString("R", invariant)).Append(',');
            key.Append('|').Append(filter.CollisionOf(e)).Append('|');
            if (filter.HasWindow(e))
            {
                (double from, double to) = filter.WindowFor(e);
                key.Append(from.ToString("R", invariant)).Append(':').Append(to.ToString("R", invariant));
            }
            key.Append('|').Append(FrameOverlay.StateKey(e));
            return key.ToString();
        }

        // Which of an event's collections a filter lets through, by their index: what the counts kept depend on.
        private static bool[] CollectionsOn(Event e, EventFilter filter)
        {
            IReadOnlyList<string> names = e.Collections;
            var on = new bool[names.Count];
            for (int c = 0; c < on.Length; c++) on[c] = filter.ShowsCollection(names[c]);
            return on;
        }

        private static bool Same(bool[] a, bool[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int k = 0; k < a.Length; k++)
                if (a[k] != b[k]) return false;
            return true;
        }

        /// <summary>
        /// A colour's count, short, as the legend says it: "44 hits", "382 hits · 44 tracks", "3 tracks"; "0" with none.
        /// <paramref name="others"/> names what <paramref name="more"/> counts (tracks, particles).
        /// </summary>
        public static string Said(int hits, int more, string others = "tracks")
        {
            string Of(int n, string plural) => n == 1 ? "1 " + plural.Substring(0, plural.Length - 1) : n.ToString("N0") + " " + plural;
            if (hits == 0 && more == 0) return "0";
            if (more == 0) return Of(hits, "hits");
            if (hits == 0) return Of(more, others);
            return Of(hits, "hits") + " · " + Of(more, others);
        }
    }
}
