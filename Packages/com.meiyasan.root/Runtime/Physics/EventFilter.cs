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
        /// <summary>Filtering: the event builder's candidates its classifier rejected (<see cref="VerdictLayout.AcceptedField"/> 0) left out of a frame overlay, its cursor, the list and the player's stepping.</summary>
        public bool HideRejectedCandidates;
        /// <summary>Filtering: the reconstructed hits the segmentation rejected (slot 0) left out: hits and towers, the legend still counting them (<see cref="Counting"/>). Hits it did not score (-1) stay.</summary>
        public bool HideGnnRejected;

        /// <summary>
        /// The stage the display highlights (the rendering's highlight, kept here for the filter; null: none). Where it is
        /// the generator, the generator's own paths are what is asked to be seen: they are drawn whatever
        /// <see cref="GeneratorOnlyWhereNotSimulated"/> says.
        /// </summary>
        public static Stage? StageHighlighted = Stage.Reconstruction;
        /// <summary>PDG codes switched off, signs included.</summary>
        public List<int> HiddenPdg = new List<int>();

        /// <summary>
        /// Collections (as the file names them: one detector's hits, one algorithm's tracks) switched
        /// off: nothing of them is drawn, counted or plotted. Names, not patterns — what a collection
        /// is called is the file's business.
        /// </summary>
        public List<string> HiddenCollections = new List<string>();
        /// <summary>
        /// Collections of a step of the reconstruction or that repeat what another holds, as the experiment declares them
        /// (<see cref="CollectionRoles"/>), switched on: such a collection is off at first, and stays on once switched on
        /// (unless switched off again, <see cref="HiddenCollections"/>). Names, as there.
        /// </summary>
        public List<string> ShownCollections = new List<string>();
        /// <summary>
        /// Every collection of a step or a repeat switched on at once (the lists' "All on"), in every event, those of an
        /// event shown later too, which no list held then; one switched off afterwards by its name stays off
        /// (<see cref="HiddenCollections"/>). "All off" puts them back off at first.
        /// </summary>
        public bool StepsAndRepeatsOn;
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
        /// <summary>
        /// For an event with nothing to say when its collision happens (a list of its collisions that names none; without a
        /// list, no own primary: a gun's, a file without its truth; or several collisions the file prefers none of): the span
        /// of time, ns, whose start is taken for its impact where its hits (with none, the points of its paths) are densest
        /// (<see cref="ImpactTime"/>). Where to look first, a choice of the display: it says nothing of which collision
        /// anything belongs to. What was placed at the impact moves with it.
        /// </summary>
        public double ImpactSpanNs = FrameCollisions.BusiestSpanNs;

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

        /// <summary>
        /// True if nothing is filtered out, of any event: while the experiment declares roles (<see cref="CollectionRoles"/>),
        /// a collection of a step or a repeat may be off at first, which only an event says (<see cref="IsOpenFor"/>).
        /// </summary>
        public bool IsOpen => IsOpenFor(null);

        /// <summary>
        /// True if nothing of an event is filtered out: as <see cref="IsOpen"/>, its collections of a step or a repeat
        /// switched on, and none of its generator's primaries drawn by its simulation alone (<see cref="TakesOverIn"/>).
        /// Never while the segmentation's rejected hits are hidden (<see cref="HideGnnRejected"/>), nor for a frame's
        /// candidates laid over one another (<see cref="FrameOverlay"/>: each copy is drawn once). Null: of any event.
        /// </summary>
        public bool IsOpenFor(Event e)
        {
            if (HideGnnRejected || FrameOverlay.IsOverlay(e)) return false; // an overlay draws each copy once
            if (!Positive || !Negative || !Neutral || !Generator || !Simulation || !Reconstruction || PrimariesOnly) return false;
            if (HiddenPdg.Count > 0 || !CollectionsOpenFor(e) || !string.IsNullOrWhiteSpace(Selection) || TimeWindow || ChosenEvent != null) return false;
            foreach (QuantityRange range in Ranges)
                if (range != null && range.On) return false;
            return !TakesOverIn(e);
        }

        /// <summary>
        /// This filter without its switches of what is shown: every stage on (<see cref="Generator"/>, <see cref="Simulation"/>,
        /// <see cref="Reconstruction"/>: a category's Off and Grey), the segmentation's rejected hits not hidden
        /// (<see cref="HideGnnRejected"/>). What the legend counts by: switching a category, or a colour, off hides what it
        /// holds and leaves the counts as they were. The rest is asked as it is: collections, charges and kinds, cuts, the
        /// collision chosen, the time window. Itself where none of those switches is off, else a copy sharing its lists.
        /// </summary>
        public EventFilter Counting()
        {
            if (Generator && Simulation && Reconstruction && !HideGnnRejected) return this;
            var copy = (EventFilter)MemberwiseClone();
            copy.Generator = copy.Simulation = copy.Reconstruction = true;
            copy.HideGnnRejected = false;
            return copy;
        }

        /// <summary>
        /// True if the simulation takes over from the generator in an event (<see cref="GeneratorOnlyWhereNotSimulated"/>,
        /// the generator not highlighted): a primary of its generator was simulated, and is drawn only as the simulation
        /// transported it. A filter that leaves nothing else out still leaves that path out, so what draws or counts the
        /// event filters it (<see cref="IsOpenFor"/>); whether anything is left out (<see cref="IsOpen"/>,
        /// <see cref="LeavesNothingOut"/>) is not changed by it: one path each is how an event is shown, not a cut.
        /// </summary>
        public bool TakesOverIn(Event e)
        {
            if (e == null || !GeneratorOnlyWhereNotSimulated || !Simulation || StageHighlighted == Stage.Generator) return false;
            // an event without particles (LeavesNothingOut asks of the empty one, between two questions of the event shown's)
            // has nothing simulated, and the event known stays known
            if (e.Particles.Count == 0) return false;
            KnowSimulated(e);
            return anySimulated;
        }

        /// <summary>
        /// True if nothing is left out but what the experiment leaves off at first: a collection of a step or a repeat
        /// (<see cref="CollectionRoles"/>) not switched on is not counted, one switched off by its name is
        /// (<see cref="HiddenCollections"/>). What says whether anything is left out (the band, Show all) asks this; what
        /// draws or counts asks <see cref="IsOpenFor"/>.
        /// </summary>
        public bool LeavesNothingOut => IsOpenFor(Event.Empty);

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
        /// When an event's collision happens, ns, as its file says it (<see cref="FrameCollisions.Impact"/>). Of a frame whose
        /// file lists its collisions (<see cref="VerdictLayout.CollisionsCollection"/>), the time it lists for the candidate's:
        /// with a segmentation, the true collision matched to the reconstruction's collision that holds the most hits; else
        /// the true collision the file names the most hits of (none on a tie); else the only one listed. Without a list, when
        /// its own primaries start (<see cref="FrameCollisions.IsOwnPrimary"/>) — the simulation's; in an event with
        /// background merged into it, the generator's too, whatever the background's do — never what a reconstruction made of
        /// it, whose particles hold no time of their own; of a frame of several collisions, chosen as above. With nothing to
        /// say it (a list that names none, several collisions the file prefers none of: no rule of time picks one), where its
        /// hits (with none, the points of its paths) are densest: the start of the span of <see cref="ImpactSpanNs"/> (the
        /// filter in use's) that holds the most of them; else its first item. Worked out once for the event.
        /// </summary>
        public static double ImpactTime(Event e)
        {
            if (e == null || e.IsEmpty) return 0;
            FrameOverlay overlay = FrameOverlay.Of(e);
            return overlay != null ? overlay.Impact : FrameCollisions.Of(e).Impact;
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
            // (not of a frame's candidates laid over one another: the Filtering's collision cursor lights a candidate's)
            bool one = e != null && !e.IsEmpty && !FrameOverlay.IsOverlay(e) && number >= 1 && number <= FrameCollisions.Of(e).Collisions.Count;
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
        /// left out (<see cref="FrameCollisions.LeftOutUnder"/>). False with no collision chosen, for what belongs to none that
        /// can be said (the background, the detector's noise, what the reconstruction rejected or did not score, what nothing
        /// links to a collision, what the file ties to several), and for what belongs to a true collision the chosen one is
        /// matched to with another.
        /// </summary>
        public bool OfAnotherCollision(Event source, ItemKind kind, int index)
        {
            int chosen = CollisionOf(source);
            if (chosen < 1) return false;
            return FrameCollisions.Of(source).LeftOutUnder(chosen, kind, index);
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
            if (FrameOverlay.IsOverlay(e)) return true;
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

        /// <summary>
        /// True unless the item's collection is switched off: by its name (<see cref="HiddenCollections"/>), or, a step of
        /// the reconstruction or a repeat of what another collection holds (<see cref="CollectionRoles"/>), off at first
        /// and not switched on (<see cref="ShownCollections"/>, <see cref="StepsAndRepeatsOn"/>).
        /// </summary>
        public bool PassesCollection(Event source, ItemKind kind, int index)
        {
            if (HiddenCollections.Count > 0 && HiddenCollections.Contains(source.CollectionName(kind, index))) return false;
            if (!CollectionRoles.Declared || StepsAndRepeatsOn) return true;
            int of = source.Table(kind).Collection[index];
            return CollectionRoles.In(source)[of] == CollectionRole.Own || (ShownCollections != null && ShownCollections.Contains(source.Collections[of]));
        }

        /// <summary>
        /// True unless a collection, by its name, is switched off: hidden (<see cref="HiddenCollections"/>), or of a step or a
        /// repeat (<see cref="CollectionRoles"/>) and not switched on (<see cref="ShownCollections"/>, <see cref="StepsAndRepeatsOn"/>).
        /// </summary>
        public bool ShowsCollection(string collection) =>
            !HiddenCollections.Contains(collection)
            && (StepsAndRepeatsOn || !CollectionRoles.OffAtFirst(collection) || (ShownCollections != null && ShownCollections.Contains(collection)));

        // Whether no collection is switched off: none by its name, none of a step or a repeat left off — of the event given;
        // of any event (null), none then while the experiment declares roles, unless every one of them is switched on.
        private bool CollectionsOpenFor(Event e)
        {
            if (HiddenCollections.Count > 0) return false;
            if (!CollectionRoles.Declared || StepsAndRepeatsOn) return true;
            if (e == null) return false;
            IReadOnlyList<CollectionRole> roles = CollectionRoles.In(e);
            for (int c = 0; c < roles.Count; c++)
                if (roles[c] != CollectionRole.Own && (ShownCollections == null || !ShownCollections.Contains(e.Collections[c]))) return false;
            return true;
        }

        // Whether an item of a frame's candidates laid over one another is drawn (FrameOverlay.Shows); true for any other event.
        private static bool PassesFiltering(Event source, ItemKind kind, int index) => FrameOverlay.Of(source)?.Shows(kind, index) ?? true;

        /// <summary>True if a particle of an event is to be shown.</summary>
        public bool PassesParticle(Event source, int index) => PassesParticle(source, index, true);

        // A particle shown; of a hit (copies: false), whatever copy of it an overlay draws: the hit is a copy itself or none.
        private bool PassesParticle(Event source, int index, bool copies)
        {
            ParticleTable particles = source.Particles;
            if (index < 0 || index >= particles.Count) return true;
            if (!Passes(particles.Stage[index]) || !PassesCharge(particles.Charge[index])) return false;
            if (PrimariesOnly && (particles.Status[index] != ParticleStatus.Primary || particles.IsBackground(index))) return false;
            if (HiddenPdg.Count > 0 && HiddenPdg.Contains(particles.Pdg[index])) return false;
            if (!PassesCollection(source, ItemKind.Particle, index) || (copies && !PassesFiltering(source, ItemKind.Particle, index))) return false;
            if (!PassesTime(source, particles.Time[index]) || OfAnotherCollision(source, ItemKind.Particle, index)) return false;
            if (!PassesRanges(source, ItemKind.Particle, index)) return false;
            if (GeneratorOnlyWhereNotSimulated && Simulation && StageHighlighted != Stage.Generator && particles.Stage[index] == Stage.Generator && particles.Status[index] == ParticleStatus.Primary && WasSimulated(source, index)) return false;
            Compile();
            return forParticles == null || forParticles.Passes(source, index);
        }

        [NonSerialized] private Event simulatedIn;
        [NonSerialized] private bool[] simulated;
        [NonSerialized] private bool anySimulated;

        /// <summary>
        /// Whether a generator primary has a simulated copy in the event. A simulation's primaries
        /// are the generator's primaries sent to it in order (EventMerge, Geant4Tools.Primaries), so
        /// the first n generator primaries, for n simulated primaries, are the ones simulated.
        /// </summary>
        public bool WasSimulated(Event source, int index)
        {
            KnowSimulated(source);
            return index >= 0 && index < simulated.Length && simulated[index];
        }

        // Which of an event's generator primaries were simulated (WasSimulated), and whether any was: worked out once for the event.
        private void KnowSimulated(Event source)
        {
            if (ReferenceEquals(source, simulatedIn) && simulated != null && simulated.Length == source.Particles.Count) return;

            simulatedIn = source;
            ParticleTable p = source.Particles;
            simulated = new bool[p.Count];
            anySimulated = false;
            int simulatedPrimaries = 0;
            for (int i = 0; i < p.Count; i++)
                if (p.Stage[i] == Stage.Simulation && p.Status[i] == ParticleStatus.Primary) simulatedPrimaries++;
            for (int i = 0; i < p.Count && simulatedPrimaries > 0; i++)
                if (p.Stage[i] == Stage.Generator && p.Status[i] == ParticleStatus.Primary && !p.IsBackground(i))
                {
                    simulated[i] = true;
                    anySimulated = true;
                    simulatedPrimaries--;
                }
        }

        /// <summary>True if a reconstructed track of an event is to be shown.</summary>
        public bool PassesTrack(Event source, int index)
        {
            TrackTable tracks = source.Tracks;
            if (index < 0 || index >= tracks.Count) return true;
            if (!Passes(tracks.Stage[index]) || !PassesCharge(Math.Sign(tracks.QOverP[index]))) return false;
            if (!PassesCollection(source, ItemKind.Track, index) || !PassesFiltering(source, ItemKind.Track, index) || OfAnotherCollision(source, ItemKind.Track, index)) return false;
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
            if (HideGnnRejected && hits.Stage[index] == Stage.Reconstruction && (Verdict.Of(source)?.SlotOf(source, index) ?? -1) == 0) return false;
            if (!PassesFiltering(source, ItemKind.Hit, index)) return false;
            if (!PassesTime(source, hits.Time[index]) || OfAnotherCollision(source, ItemKind.Hit, index)) return false;
            int particle = hits.Particle[index];
            return particle < 0 || particle >= source.Particles.Count || PassesParticle(source, particle, false);
        }

        /// <summary>True if a cluster of an event is to be shown.</summary>
        public bool PassesCluster(Event source, int index)
        {
            if (index < 0 || index >= source.Clusters.Count) return true;
            return Passes(source.Clusters.Stage[index]) && PassesCollection(source, ItemKind.Cluster, index) && PassesFiltering(source, ItemKind.Cluster, index) && PassesTime(source, source.Clusters.Time[index])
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
                    && PassesFiltering(source, ItemKind.Particle, owner.Index) && (HiddenPdg.Count == 0 || !HiddenPdg.Contains(source.Particles.Pdg[owner.Index]));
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
                Changes++;
                EventQueue.Reframe();
                EventQueue.NotifyStyleChanged();
            }
        }

        /// <summary>
        /// How many times the filter in use was said to change: another put in its place (<see cref="Own"/>), or one edited in
        /// place and <see cref="NotifyChanged"/> called. A cheap way for what is drawn of it to notice; a field set without
        /// either is not counted, so what must be exact compares the filter itself.
        /// </summary>
        public static long Changes { get; private set; }

        /// <summary>Call after editing the current filter in place: what is shown changed, the data did not.</summary>
        public static void NotifyChanged()
        {
            Changes++;
            EventQueue.Reframe(); // a time window holds the clock too
            EventQueue.NotifyStyleChanged();
        }
    }
}
