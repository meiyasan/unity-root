using System;
using System.Collections.Generic;

namespace RootView.Physics
{
    /// <summary>A quantity kept between two values: one line of a filter.</summary>
    [Serializable]
    public sealed class QuantityRange
    {
        /// <summary>The <see cref="Physics.Quantity"/>'s name: p, pT, eta, ...</summary>
        public string Quantity = "p";
        public bool On;
        public double Min, Max = 1;

        public QuantityRange() { }

        public QuantityRange(string quantity, double min, double max, bool on = false)
        {
            Quantity = quantity;
            Min = min;
            Max = max;
            On = on;
        }
    }

    /// <summary>
    /// Which particles of an event are shown. Everything that draws or counts a particle asks the
    /// same filter, so that what is seen, listed and (later) plotted is the same selection.
    ///
    /// It is made of the simple switches one reaches for first — charge, stage, primaries only,
    /// kinds of particle switched off, a few quantities kept in a range — and a written selection
    /// over the quantities (<see cref="Expression"/>) for anything else. All of them must hold.
    ///
    /// Plain data, so that it can be kept between sessions and edited in place; call
    /// <see cref="NotifyChanged"/> after editing the current one.
    /// </summary>
    [Serializable]
    public sealed class EventFilter
    {
        public bool Positive = true, Negative = true, Neutral = true;
        public bool Generator = true, Simulation = true, Reconstruction = true;
        /// <summary>Only what the generator made: nothing produced in the detector, and nothing merged into the event from another source (background).</summary>
        public bool PrimariesOnly;
        /// <summary>
        /// The generator has the initial interaction — the incoming beams and what leaves the vertex —
        /// and the simulation takes over from there: while the simulation is shown, a generator
        /// particle that was simulated is not drawn again as the generator's ideal path (the two are
        /// the same particle, and lay over one another); Geant4's transport of it is. Off: both, the
        /// theory's path beside Geant4's.
        /// </summary>
        public bool GeneratorOnlyWhereNotSimulated = true;
        /// <summary>PDG codes switched off, signs included.</summary>
        public List<int> HiddenPdg = new List<int>();

        /// <summary>
        /// Collections (as the file names them: one detector's hits, one algorithm's tracks) switched
        /// off: nothing of them is drawn, counted or plotted. Names, not patterns — what a collection
        /// is called is the file's business.
        /// </summary>
        public List<string> HiddenCollections = new List<string>();
        public List<QuantityRange> Ranges = new List<QuantityRange>
        {
            new QuantityRange("p", 0, 20), new QuantityRange("pT", 0, 20), new QuantityRange("eta", -4, 4),
        };
        /// <summary>A written selection, e.g. <c>pT &gt; 0.2 &amp;&amp; abs(eta) &lt; 1</c>. Empty: none.</summary>
        public string Selection = string.Empty;

        /// <summary>
        /// Only what happens within a window of time is shown, and the clock runs over that window
        /// alone: particles born in it, hits and clusters made in it. For a time frame — one collision
        /// among microseconds of background — it keeps the collision.
        /// </summary>
        public bool TimeWindow;
        /// <summary>
        /// The window is about the event's impact (<see cref="ImpactTime"/>), found for each event, and holds
        /// the hits of its collisions (<see cref="WindowFor"/>); off: about <see cref="TimeCentre"/>.
        /// </summary>
        public bool TimeAtImpact = true;
        /// <summary>The window's centre, ns, when it is not the impact.</summary>
        public double TimeCentre;
        /// <summary>The window's half-width, ns: this long before and after its centre.</summary>
        public double TimeHalfWidth = 50;
        /// <summary>
        /// With a collision chosen (<see cref="ChooseCollision"/>), how far about its time the window reaches, ns: a part of
        /// the collision about the moment it happens. 0: the collision whole, as long as what belongs to it.
        /// </summary>
        public double CollisionHalfWidth;

        // the collision chosen among those of an event (FrameCollisions.Collisions: 1, 2, 3…), and the event: a choice for that
        // event alone, as a collision's number says nothing of another's
        [NonSerialized] private int collision;
        [NonSerialized] private WeakReference<Event> collisionIn;

        [NonSerialized] private string compiledFrom;
        [NonSerialized] private Expression forParticles, forTracks;
        [NonSerialized] private string error;

        /// <summary>What is wrong with <see cref="Selection"/>, or null. A selection that cannot be read selects everything.</summary>
        public string SelectionError
        {
            get
            {
                Compile();
                return error;
            }
        }

        /// <summary>True if nothing is filtered out.</summary>
        public bool IsOpen
        {
            get
            {
                if (!Positive || !Negative || !Neutral || !Generator || !Simulation || !Reconstruction || PrimariesOnly) return false;
                if (HiddenPdg.Count > 0 || HiddenCollections.Count > 0 || !string.IsNullOrWhiteSpace(Selection) || TimeWindow || ChosenEvent != null) return false;
                foreach (QuantityRange range in Ranges)
                    if (range != null && range.On) return false;
                return true;
            }
        }

        private void Compile()
        {
            string text = Selection ?? string.Empty;
            if (compiledFrom == text) return;
            compiledFrom = text;
            forParticles = forTracks = null;
            error = null;
            if (text.Trim().Length == 0) return;
            if (!Expression.TryCompile(text, ItemKind.Particle, out forParticles, out error)) return;
            // A reconstructed track has fewer quantities than a particle; a selection that names one
            // it lacks does not apply to it.
            Expression.TryCompile(text, ItemKind.Track, out forTracks, out _);
        }

        /// <summary>One stage alone shown, the other two switched off.</summary>
        public void ShowOnly(Stage stage)
        {
            Generator = stage == Stage.Generator;
            Simulation = stage == Stage.Simulation;
            Reconstruction = stage == Stage.Reconstruction;
        }

        /// <summary>Shows a stage, or hides it; the other two as they are.</summary>
        public void Show(Stage stage, bool on = true)
        {
            if (stage == Stage.Generator) Generator = on;
            else if (stage == Stage.Simulation) Simulation = on;
            else Reconstruction = on;
        }

        /// <summary>How many of the three stages are shown.</summary>
        public int StagesShown => (Generator ? 1 : 0) + (Simulation ? 1 : 0) + (Reconstruction ? 1 : 0);

        /// <summary>The generator's interaction and the simulation's transport together; no reconstruction.</summary>
        public void ShowWhatHappened()
        {
            Generator = Simulation = true;
            Reconstruction = false;
        }

        public bool Passes(Stage stage)
        {
            switch (stage)
            {
                case Stage.Generator: return Generator;
                case Stage.Simulation: return Simulation;
                default: return Reconstruction;
            }
        }

        /// <summary>
        /// When an event's collision happens, ns: when its own primaries start (<see cref="FrameCollisions.IsOwnPrimary"/>) —
        /// the simulation's; in an event with background merged into it, the generator's too, whatever the background's do —
        /// never what a reconstruction made of it, whose particles hold no time of their own. Of a frame of several
        /// collisions, the candidate's: with a segmentation, the start of the true collision matched to the reconstruction's
        /// collision that holds the most hits; else the first that enough of the hits of its collisions follow
        /// (<see cref="CollisionTimes"/>: from 5 ns before to 25 ns after it, at least <see cref="FrameCollisions.LeastHits"/>
        /// and a tenth of the busiest start's); else the first. Without an own primary, where its hits (or, without hits,
        /// its track points) are densest: the start of the 100 ns that hold the most of them; else its first item. Worked
        /// out once for the event (<see cref="FrameCollisions"/>).
        /// </summary>
        public static double ImpactTime(Event e)
        {
            if (e == null || e.IsEmpty) return 0;
            return FrameCollisions.Of(e).Impact;
        }

        // The first and last time of an event's hits of its collisions, with the layout they were read with.
        private sealed class CollisionSpan
        {
            public VerdictLayout Layout;
            public double First, Last;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Event, CollisionSpan> collisionSpans = new System.Runtime.CompilerServices.ConditionalWeakTable<Event, CollisionSpan>();

        /// <summary>
        /// When the hits of an event's collisions were made, ns: the first's time and the last's, of the hits
        /// its reconstruction put in one of its collisions and of those its file says truly belong to one, as
        /// its <see cref="Verdict"/> (the scene's layout) has them; NaN and NaN when it says neither. A hit the
        /// reconstruction left out of a collision that was one of it counts: it is what its verdict is judged by.
        /// </summary>
        public static (double First, double Last) CollisionTimes(Event e)
        {
            if (e == null || e.IsEmpty) return (double.NaN, double.NaN);
            VerdictLayout layout = Verdict.Layout;
            if (collisionSpans.TryGetValue(e, out CollisionSpan known))
            {
                if (ReferenceEquals(known.Layout, layout)) return (known.First, known.Last);
                collisionSpans.Remove(e);
            }
            double first = double.NaN, last = double.NaN;
            Verdict verdict = layout != null ? Verdict.Of(e, layout) : null;
            if (verdict != null && (verdict.HasSegmentation || verdict.HasTrueSlots))
                for (int i = 0; i < e.Hits.Count; i++)
                {
                    double t = e.Hits.Time[i];
                    if (double.IsNaN(t) || (verdict.SlotOf(e, i) < 1 && verdict.TrueSlotOf(e, i) < 1)) continue;
                    if (!(t >= first)) first = t;
                    if (!(t <= last)) last = t;
                }
            collisionSpans.Add(e, new CollisionSpan { Layout = layout, First = first, Last = last });
            return (first, last);
        }

        // ---- a collision chosen ----

        /// <summary>
        /// Chooses one of an event's collisions (<see cref="FrameCollisions.Collisions"/>, from 1), or all of them (0): what
        /// belongs to another collision is left out, and the time window is the collision's (<see cref="CollisionHalfWidth"/>
        /// about its time), whether or not <see cref="TimeWindow"/> is on. All of a frame of a reconstruction's collisions is
        /// the frame whole (<see cref="IsWholeFrame"/>). For that event alone: another event shown has all
        /// its collisions (<see cref="EventQueue.Push"/> lets the choice go). Call <see cref="NotifyChanged"/> after.
        /// </summary>
        public void ChooseCollision(Event e, int number)
        {
            bool one = e != null && !e.IsEmpty && number >= 1 && number <= FrameCollisions.Of(e).Collisions.Count;
            collision = one ? number : 0;
            collisionIn = one ? new WeakReference<Event>(e) : null;
        }

        /// <summary>The collision chosen for an event (from 1, <see cref="FrameCollisions.Collisions"/>); 0: all of them.</summary>
        public int CollisionOf(Event e) => e != null && ReferenceEquals(ChosenEvent, e) ? collision : 0;

        /// <summary>The collision chosen for an event; null: all of them.</summary>
        public FrameCollisions.Collision ChosenCollision(Event e)
        {
            int number = CollisionOf(e);
            if (number < 1) return null;
            IReadOnlyList<FrameCollisions.Collision> all = FrameCollisions.Of(e).Collisions;
            return number <= all.Count ? all[number - 1] : null;
        }

        /// <summary>Lets the collision chosen go unless it is of this event: each event is shown with all its collisions first.</summary>
        public void KeepCollisionOnlyFor(Event e)
        {
            if (collisionIn != null && !ReferenceEquals(ChosenEvent, e)) ChooseCollision(null, 0);
        }

        // the event a collision is chosen for, or null
        private Event ChosenEvent => collisionIn != null && collisionIn.TryGetTarget(out Event e) ? e : null;

        /// <summary>
        /// Whether an item of an event belongs to another collision than the one chosen (<see cref="ChooseCollision"/>): it is
        /// left out. False with no collision chosen, and for what belongs to none that can be said (the background, the
        /// detector's noise, what the reconstruction rejected or did not score, what nothing links to a collision).
        /// </summary>
        public bool OfAnotherCollision(Event source, ItemKind kind, int index)
        {
            int chosen = CollisionOf(source);
            if (chosen < 1) return false;
            int of = FrameCollisions.Of(source).CollisionOf(kind, index);
            return of != 0 && of != chosen;
        }

        /// <summary>The centre of the time window for an event, ns: the collision chosen's time, the impact, or the time given.</summary>
        public double TimeCentreFor(Event e)
        {
            FrameCollisions.Collision chosen = ChosenCollision(e);
            return chosen != null ? chosen.Time : TimeAtImpact ? ImpactTime(e) : TimeCentre;
        }

        /// <summary>
        /// Whether an event is shown within a window of time: one of its collisions chosen, or <see cref="TimeWindow"/> on for
        /// an event that is not a whole frame of collisions to choose among (<see cref="IsWholeFrame"/>): with all of those,
        /// the frame is shown whole, its clock free.
        /// </summary>
        public bool HasWindow(Event e) => CollisionOf(e) > 0 || (TimeWindow && !IsWholeFrame(e));

        // whether the last event asked about is a whole frame, with the layout and scheme it was found with: asked for every
        // item drawn, and from several threads (one reference, written whole)
        private sealed class WholeFrame
        {
            public Event Of;
            public VerdictLayout Layout;
            public GeneratorStatusCode Code;
            public bool Whole;
        }

        [NonSerialized] private WholeFrame wholeFrame;

        /// <summary>
        /// Whether an event is a frame of collisions to choose among: two or more that a reconstruction separated its hits
        /// into (<see cref="FrameCollisions.Collisions"/>). With all of them chosen (no one collision), it is shown whole —
        /// no time window and a free clock, whatever <see cref="TimeWindow"/> says; an event of one collision, or one whose
        /// file has no segmentation, keeps the switch.
        /// </summary>
        public bool IsWholeFrame(Event e)
        {
            if (e == null || e.IsEmpty) return false;
            VerdictLayout layout = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            WholeFrame known = wholeFrame;
            if (known != null && ReferenceEquals(known.Of, e) && ReferenceEquals(known.Layout, layout) && ReferenceEquals(known.Code, code)) return known.Whole;
            IReadOnlyList<FrameCollisions.Collision> all = FrameCollisions.Of(e).Collisions;
            bool whole = all.Count >= 2 && all[0].OfSegmentation;
            wholeFrame = new WholeFrame { Of = e, Layout = layout, Code = code, Whole = whole };
            return whole;
        }

        /// <summary>
        /// The time window for an event, ns. With one of its collisions chosen, the collision's: <see cref="CollisionHalfWidth"/>
        /// about its time, within the first and last time of what belongs to it (all of it at 0). Else
        /// <see cref="TimeHalfWidth"/> before and after its centre. About the impact, it reaches further where it must to hold
        /// every hit of the event's collisions, those its reconstruction put in one and those its file says belong to one
        /// (<see cref="CollisionTimes"/>): a detector far down the beam sees a collision late (light takes 100 ns to fly 30 m),
        /// a slow readout tens of ns after it, and a frame of time can hold several collisions. An event whose file says
        /// nothing of its collisions (a simulation of one's own, a gun's, noise merged into a collision) has the window about
        /// its impact alone.
        /// </summary>
        public (double From, double To) WindowFor(Event e)
        {
            FrameCollisions.Collision chosen = ChosenCollision(e);
            if (chosen != null) return chosen.Window(CollisionHalfWidth);
            double half = Math.Max(0, TimeHalfWidth);
            if (!TimeAtImpact) return (TimeCentre - half, TimeCentre + half);
            double impact = ImpactTime(e), from = impact - half, to = impact + half;
            (double first, double last) = CollisionTimes(e);
            if (first < from) from = first;
            if (last > to) to = last;
            return (from, to);
        }

        /// <summary>True if a time is within the window (or there is none, or the time is not known).</summary>
        public bool PassesTime(Event source, double time)
        {
            if (double.IsNaN(time) || !HasWindow(source)) return true;
            (double from, double to) = WindowFor(source);
            return time >= from && time <= to;
        }

        /// <summary>Holds an event's clock to the time window, or frees it if there is none.</summary>
        public void HoldClockOf(Event e)
        {
            if (e == null || e.IsEmpty) return;
            if (!HasWindow(e)) { e.FreeClock(); return; }
            (double from, double to) = WindowFor(e);
            e.HoldClock(from, to);
        }

        private bool PassesCharge(double charge) => charge > 0 ? Positive : charge < 0 ? Negative : Neutral;

        /// <summary>True unless the item's collection is switched off.</summary>
        public bool PassesCollection(Event source, ItemKind kind, int index) =>
            HiddenCollections.Count == 0 || !HiddenCollections.Contains(source.CollectionName(kind, index));

        /// <summary>True if a particle of an event is to be shown.</summary>
        public bool PassesParticle(Event source, int index)
        {
            ParticleTable particles = source.Particles;
            if (index < 0 || index >= particles.Count) return true;
            if (!Passes(particles.Stage[index]) || !PassesCharge(particles.Charge[index])) return false;
            if (PrimariesOnly && (particles.Status[index] != ParticleStatus.Primary || particles.IsBackground(index))) return false;
            if (HiddenPdg.Count > 0 && HiddenPdg.Contains(particles.Pdg[index])) return false;
            if (!PassesCollection(source, ItemKind.Particle, index)) return false;
            if (!PassesTime(source, particles.Time[index]) || OfAnotherCollision(source, ItemKind.Particle, index)) return false;
            if (!PassesRanges(source, ItemKind.Particle, index)) return false;
            if (GeneratorOnlyWhereNotSimulated && Simulation && particles.Stage[index] == Stage.Generator && particles.Status[index] == ParticleStatus.Primary && WasSimulated(source, index)) return false;
            Compile();
            return forParticles == null || forParticles.Passes(source, index);
        }

        [NonSerialized] private Event simulatedIn;
        [NonSerialized] private bool[] simulated;

        /// <summary>
        /// Whether a generator primary has a simulated copy in the event. A simulation's primaries
        /// are the generator's primaries sent to it in order (EventMerge, Geant4Tools.Primaries), so
        /// the first n generator primaries, for n simulated primaries, are the ones simulated.
        /// </summary>
        public bool WasSimulated(Event source, int index)
        {
            if (!ReferenceEquals(source, simulatedIn) || simulated == null || simulated.Length != source.Particles.Count)
            {
                simulatedIn = source;
                ParticleTable p = source.Particles;
                simulated = new bool[p.Count];
                int simulatedPrimaries = 0;
                for (int i = 0; i < p.Count; i++)
                    if (p.Stage[i] == Stage.Simulation && p.Status[i] == ParticleStatus.Primary) simulatedPrimaries++;
                for (int i = 0; i < p.Count && simulatedPrimaries > 0; i++)
                    if (p.Stage[i] == Stage.Generator && p.Status[i] == ParticleStatus.Primary && !p.IsBackground(i))
                    {
                        simulated[i] = true;
                        simulatedPrimaries--;
                    }
            }
            return index >= 0 && index < simulated.Length && simulated[index];
        }

        /// <summary>True if a reconstructed track of an event is to be shown.</summary>
        public bool PassesTrack(Event source, int index)
        {
            TrackTable tracks = source.Tracks;
            if (index < 0 || index >= tracks.Count) return true;
            if (!Passes(tracks.Stage[index]) || !PassesCharge(Math.Sign(tracks.QOverP[index]))) return false;
            if (!PassesCollection(source, ItemKind.Track, index) || OfAnotherCollision(source, ItemKind.Track, index)) return false;
            if (!PassesRanges(source, ItemKind.Track, index)) return false;
            Compile();
            return forTracks == null || forTracks.Passes(source, index);
        }

        /// <summary>True if a hit of an event is to be shown: its stage and collection, and its particle where it has one.</summary>
        public bool PassesHit(Event source, int index)
        {
            HitTable hits = source.Hits;
            if (index < 0 || index >= hits.Count) return true;
            if (!Passes(hits.Stage[index]) || !PassesCollection(source, ItemKind.Hit, index)) return false;
            if (!PassesTime(source, hits.Time[index]) || OfAnotherCollision(source, ItemKind.Hit, index)) return false;
            int particle = hits.Particle[index];
            return particle < 0 || particle >= source.Particles.Count || PassesParticle(source, particle);
        }

        /// <summary>True if a cluster of an event is to be shown.</summary>
        public bool PassesCluster(Event source, int index)
        {
            if (index < 0 || index >= source.Clusters.Count) return true;
            return Passes(source.Clusters.Stage[index]) && PassesCollection(source, ItemKind.Cluster, index) && PassesTime(source, source.Clusters.Time[index])
                   && !OfAnotherCollision(source, ItemKind.Cluster, index);
        }

        /// <summary>True if what a trajectory belongs to — a particle or a reconstructed track — is to be shown.</summary>
        public bool Passes(Event source, ItemRef owner, Stage stage)
        {
            // The incoming beams are the generator's: the initial interaction is its to show, and the
            // simulation's part begins where the particles leave it. So they are drawn with the
            // generator and not with the simulation alone. (They are not final state, which is why
            // "primaries only" is not asked of them.)
            if (owner.Kind == ItemKind.Particle && Paths.IsBeam(source, owner.Index))
                return Generator && PassesCharge(source.Particles.Charge[owner.Index]) && PassesCollection(source, ItemKind.Particle, owner.Index)
                    && (HiddenPdg.Count == 0 || !HiddenPdg.Contains(source.Particles.Pdg[owner.Index]));
            if (!Passes(stage)) return false;
            switch (owner.Kind)
            {
                case ItemKind.Particle: return PassesParticle(source, owner.Index);
                case ItemKind.Track: return PassesTrack(source, owner.Index);
                default: return true;
            }
        }

        private bool PassesRanges(Event source, ItemKind kind, int index)
        {
            foreach (QuantityRange range in Ranges)
            {
                if (range == null || !range.On) continue;
                if (!Quantities.TryGet(kind, range.Quantity, out Quantity quantity)) continue;
                double value = quantity.Evaluate(source, index);
                if (!(value >= range.Min && value <= range.Max)) return false;
            }
            return true;
        }

        /// <summary>How many particles of an event pass.</summary>
        public int CountPassing(Event source)
        {
            int n = 0;
            for (int i = 0; i < source.Particles.Count; i++)
                if (PassesParticle(source, i)) n++;
            return n;
        }

        private static EventFilter current;

        /// <summary>The filter in use: the user's own (<see cref="Own"/>), whatever the look. Never null.</summary>
        public static EventFilter Current
        {
            get => Own;
            set => Own = value;
        }

        /// <summary>The user's own filter: what is drawn, counted and edited, and kept between sessions. Never null.</summary>
        public static EventFilter Own
        {
            get => current ?? (current = new EventFilter());
            set
            {
                current = value ?? new EventFilter();
                EventQueue.Reframe();
                EventQueue.NotifyStyleChanged();
            }
        }

        /// <summary>Call after editing the current filter in place: what is shown changed, the data did not.</summary>
        public static void NotifyChanged()
        {
            EventQueue.Reframe(); // a time window holds the clock too
            EventQueue.NotifyStyleChanged();
        }
    }
}
