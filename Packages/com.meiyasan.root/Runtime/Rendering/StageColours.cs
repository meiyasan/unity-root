using System.Runtime.CompilerServices;
using RootView.Physics;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>What the colours of a reconstruction's segmentation into collisions show (<see cref="StageColours.Segmentation"/>).</summary>
    public enum SegmentationColouring
    {
        /// <summary>Each segmented hit in the colour of the collision it was put in (<see cref="HitLayer.SlotColour"/>); what was rejected grey.</summary>
        Collisions = 0,
        /// <summary>Each by whether it was put in the right collision, held against the truth (<see cref="SegmentationQuality"/>): right green, shared orange, wrong red.</summary>
        RightOrWrong = 1,
        /// <summary>The segmentation's filtering: what it kept in a collision bright (<see cref="StageColours.Kept"/>), what it rejected in a quiet colour of its own (<see cref="StageColours.Dropped"/>).</summary>
        KeptOrDropped = 2,
    }

    /// <summary>How a category (a stage) is shown (<see cref="StageColours.LookOf"/>): left out, grey under the others, or in its colours.</summary>
    public enum StageLook : byte
    {
        /// <summary>Not drawn: the filter leaves the stage out.</summary>
        Off,
        /// <summary>Drawn grey and faint under the stages in colour.</summary>
        Grey,
        /// <summary>Drawn in its colours (lit).</summary>
        On,
    }

    /// <summary>How the background is shown (<see cref="StageColours.BackgroundLookNow"/>): left out, drawn, or highlighted (everything else grey).</summary>
    public enum BackgroundLook : byte
    {
        /// <summary>Not drawn (<see cref="StageColours.ShowBackground"/> off).</summary>
        Off,
        /// <summary>Drawn in its colour, beside the rest.</summary>
        Shown,
        /// <summary>Highlighted: everything else grey (<see cref="StageColours.HighlightBackground"/>).</summary>
        Highlight,
    }

    /// <summary>
    /// The stages drawn in their colours in an event (<see cref="StageColours.LitIn(Event, EventFilter)"/>), adding up: the
    /// others grey and faint under them. None (<see cref="Any"/> false): nothing highlighted, every stage in its colours.
    /// </summary>
    public readonly struct LitStages
    {
        private readonly int mask;

        public LitStages(int mask) { this.mask = mask & 7; }

        /// <summary>Whether a highlight is on: what is not lit (another stage, the background, the noise…) is grey and faint.</summary>
        public bool Any => mask != 0;

        /// <summary>Whether a stage is lit, a highlight being on (false with none: <see cref="Any"/>).</summary>
        public bool Has(Stage stage) => (mask & (1 << (int)stage)) != 0;

        /// <summary>Whether what is of a stage is drawn grey and faint: a highlight on, and the stage not lit.</summary>
        public bool Greys(Stage stage) => mask != 0 && (mask & (1 << (int)stage)) == 0;

        /// <summary>The one stage lit, if only one is; null with none or several.</summary>
        public Stage? Single => mask == 1 ? Stage.Generator : mask == 2 ? Stage.Simulation : mask == 4 ? Stage.Reconstruction : (Stage?)null;

        /// <summary>The generator lit without the simulation: its paths are what is looked at, in the colours of their kinds.</summary>
        public bool GeneratorWithoutSimulation => (mask & 1) != 0 && (mask & 2) == 0;

        /// <summary>The stages lit, one bit each.</summary>
        public int Mask => mask;
    }

    /// <summary>
    /// What a layer drew of the event shown, by colour (<see cref="HitLayer.Drew"/>, <see cref="OutreachLayer.Drew"/>), in
    /// hits (a tower counts the hits it holds): what a legend or a caption's key names, so that it never names a colour
    /// nothing is drawn in.
    /// </summary>
    public sealed class ColoursDrawn
    {
        /// <summary>The event these were drawn of.</summary>
        public Physics.Event Of { get; private set; }
        /// <summary>Drawn in the colour of the collision a segmentation put them in: [0] rejected, [1] the first, [2] the second, [3] the third and later.</summary>
        public readonly int[] Collisions = new int[4];
        /// <summary>Drawn by whether each was put in the right collision, by <see cref="Segmented"/> (what is drawn grey under the highlight counts with <see cref="Faint"/>).</summary>
        public readonly int[] Judged = new int[4];
        /// <summary>Drawn as kept in a collision, and as rejected (<see cref="SegmentationColouring.KeptOrDropped"/>).</summary>
        public int Kept, Dropped;
        /// <summary>Drawn grey and faint under the highlight; <see cref="NotScored"/> of them reconstructed hits a segmentation did not score.</summary>
        public int Faint, NotScored;

        /// <summary>Nothing drawn yet of an event.</summary>
        public void Clear(Physics.Event e)
        {
            Of = e;
            System.Array.Clear(Collisions, 0, Collisions.Length);
            System.Array.Clear(Judged, 0, Judged.Length);
            Kept = Dropped = Faint = NotScored = 0;
        }

        /// <summary>Adds what another layer drew of the same event.</summary>
        public void Add(ColoursDrawn other)
        {
            if (other == null) return;
            for (int k = 0; k < Collisions.Length; k++) Collisions[k] += other.Collisions[k];
            for (int k = 0; k < Judged.Length; k++) Judged[k] += other.Judged[k];
            Kept += other.Kept;
            Dropped += other.Dropped;
            Faint += other.Faint;
            NotScored += other.NotScored;
        }

        /// <summary>
        /// Counts what was drawn in a segmentation's colours: a hit's mark, or a tower of <paramref name="hits"/> hits; its
        /// collision (0 rejected), how it was judged.
        /// </summary>
        public void AddSegmented(SegmentationColouring colouring, int slot, Segmented judged, int hits = 1)
        {
            if (colouring == SegmentationColouring.RightOrWrong) Judged[(int)judged] += hits;
            else if (colouring == SegmentationColouring.KeptOrDropped)
            {
                if (slot >= 1) Kept += hits;
                else Dropped += hits;
            }
            else Collisions[Mathf.Clamp(slot, 0, 3)] += hits;
        }
    }

    /// <summary>
    /// The three stages of an event told apart at a glance, whatever the particle style in use:
    /// what was generated in white; what was simulated in the style's own colours (the outreach look's
    /// too); what was reconstructed in a colour that says how it stands against the simulation —
    /// green when it stands for one thing of it, orange when that is ambiguous, red when nothing of the
    /// simulation is there (<see cref="RecoQuality"/>), hits and tracks alike. What the reconstruction
    /// missed is drawn open, in a magenta of its own (<see cref="Missed"/>): a hit as a ring, a particle's path dotted.
    /// What was merged into the event from other sources (background) is drawn in a colour of its own
    /// at every stage: its particles, their simulated hits, and what was reconstructed of it alone.
    ///
    /// In an event whose reconstruction is held against its simulation, the plain look draws what was
    /// simulated in the one colour that stands for the stage (<see cref="KeySimulation"/>): a style's red,
    /// green and blue would say two things beside the reconstruction's red and green.
    ///
    /// The stages lit (<see cref="Lit"/>, the reconstruction by default, the latest an event holds where it holds none of
    /// them) are drawn in their colours, adding up, with the other stages grey and faint under them, in both looks; all
    /// three lit, nothing is greyed (nothing highlighted). Or, in an event that holds it, the
    /// background (<see cref="HighlightBackground"/>): in its colour, everything else grey and faint. The segmented hits of a
    /// reconstruction are drawn in the colours of its segmentation, as chosen (<see cref="Segmentation"/>).
    /// </summary>
    public static class StageColours
    {
        private static bool on = true;

        /// <summary>Tell the stages apart by colour. Off: every stage in the particle style's colours.</summary>
        public static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                EventQueue.NotifyStyleChanged(); // the layers build again
            }
        }

        // ---- the highlight ----------------------------------------------------------------------

        // the stages lit, one bit each (1 << stage); 0: nothing highlighted, every stage in its colours (all three lit)
        private static int lit = 1 << (int)Stage.Reconstruction;
        private const int AllStages = 7;

        /// <summary>
        /// The stages lit, one bit each (1 &lt;&lt; stage): drawn in their own colours, adding up, and under them, grey and
        /// faint (<see cref="Faint"/>), the stages not lit that the filter shows, the background, the detector's noise and
        /// what a segmentation did not score or nothing could judge (<see cref="Highlight"/> says the rest). 0, or all three:
        /// nothing highlighted, every stage in its colours, the background and the noise in theirs. Set, the background's
        /// highlight is let go (<see cref="HighlightBackground"/>).
        /// </summary>
        public static int Lit
        {
            get => lit;
            set
            {
                value &= AllStages;
                if (value == AllStages) value = 0; // all three lit: nothing greyed
                if (lit == value && !highlightBackground) return;
                lit = value;
                highlightBackground = false; // stages chosen: the background is no longer what is highlighted
                EventFilter.StageHighlighted = ForTheFilter(value);
                EventQueue.NotifyStyleChanged();
            }
        }

        /// <summary>Whether a stage is lit (<see cref="Lit"/>): with nothing highlighted, every stage is; with the background highlighted, none.</summary>
        public static bool IsLit(Stage stage) => !highlightBackground && (lit == 0 || (lit & (1 << (int)stage)) != 0);

        /// <summary>
        /// A stage lit, or no longer (<see cref="Lit"/>): the colours add up. The last stage lit stays lit (false: nothing
        /// changed); a stage lit from the background's highlight is lit alone.
        /// </summary>
        public static bool SwitchLit(Stage stage)
        {
            int bit = 1 << (int)stage;
            if (highlightBackground) { Lit = bit; return true; }
            int now = lit == 0 ? AllStages : lit;
            now ^= bit;
            if (now == 0) return false;
            Lit = now;
            return true;
        }

        // What the filter is told of the highlight (EventFilter.StageHighlighted): the generator where its paths are lit
        // without the simulation's, so that they are drawn though simulated; else the stage lit alone, if one is.
        private static Stage? ForTheFilter(int mask) =>
            (mask & 1) != 0 && (mask & 2) == 0 ? Stage.Generator : Single(mask);

        private static Stage? Single(int mask) => mask == 1 ? Stage.Generator : mask == 2 ? Stage.Simulation : mask == 4 ? Stage.Reconstruction : (Stage?)null;

        // ---- the looks: each category Off, Grey or On, over the filter's stages and the stages lit ----

        /// <summary>
        /// How a stage is shown: Off where the filter leaves it out; else On where it is lit (with nothing highlighted, every
        /// stage is), Grey where it is not. The look picked: the background's highlight is not asked.
        /// </summary>
        public static StageLook LookOf(Stage s, EventFilter f = null)
        {
            if (!(f ?? EventFilter.Current).Passes(s)) return StageLook.Off;
            return lit == 0 || (lit & (1 << (int)s)) != 0 ? StageLook.On : StageLook.Grey;
        }

        /// <summary>Whether a stage can be given a look: false only for Grey on the last stage shown in colour (another must be put On first).</summary>
        public static bool CanSetLook(Stage s, StageLook look, EventFilter f = null)
        {
            if (look != StageLook.Grey) return true;
            int bit = 1 << (int)s, picked = lit == 0 ? AllStages : lit, shown = ShownMask(f ?? EventFilter.Current);
            return (shown & bit) == 0 || (picked & bit) == 0 || (picked & shown & ~bit) != 0;
        }

        /// <summary>Why a stage cannot be greyed (<see cref="CanSetLook"/>), for a tooltip.</summary>
        public const string LastInColourTip = "The last category in colour stays in colour: put another On first.";

        /// <summary>
        /// Gives a stage a look, through the filter (Off: left out) and the stages lit (Grey, On). Whenever a stage is shown,
        /// one shown is in colour: switching off the last in colour puts the latest other shown On (the reconstruction, the
        /// simulation, the generator), and showing a stage Grey while none shown is in colour shows it On. Every stage shown
        /// in colour is nothing highlighted (<see cref="Lit"/> 0). The background's highlight is let go. False, and nothing
        /// changed: Grey on the last stage shown in colour. <paramref name="filterChanged"/>: whether the filter's stages
        /// changed (to say with <see cref="EventFilter.NotifyChanged"/>).
        /// </summary>
        public static bool SetLook(Stage s, StageLook look, EventFilter f, out bool filterChanged)
        {
            filterChanged = false;
            if (f == null) f = EventFilter.Current;
            if (!CanSetLook(s, look, f)) return false;
            int bit = 1 << (int)s, picked = lit == 0 ? AllStages : lit, shown = ShownMask(f);
            int shownNow = look != StageLook.Off ? shown | bit : shown & ~bit;
            int pickedNow = look == StageLook.On ? picked | bit : look == StageLook.Grey ? picked & ~bit : picked;
            if (shownNow != 0 && (pickedNow & shownNow) == 0)
            {
                if (look == StageLook.Grey) pickedNow |= bit;
                else
                    foreach (Stage latest in Latest)
                        if ((shownNow & (1 << (int)latest)) != 0) { pickedNow |= 1 << (int)latest; break; }
            }
            int litNow = (pickedNow & shownNow) == shownNow ? 0 : pickedNow;
            f.Show(s, look != StageLook.Off);
            filterChanged = ShownMask(f) != shown;
            Lit = litNow;
            return true;
        }

        /// <summary>Every stage shown in its colours, the background and the noise in theirs: nothing greyed. Stages left out stay out.</summary>
        public static void AllInColour() => Lit = 0;

        /// <summary>How the background is shown: Off where it is left out, Highlight where it is highlighted, else Shown.</summary>
        public static BackgroundLook BackgroundLookNow =>
            !ShowBackground ? BackgroundLook.Off : highlightBackground ? BackgroundLook.Highlight : BackgroundLook.Shown;

        /// <summary>Shows the background so: Off and Shown let its highlight go (the stages lit as they were).</summary>
        public static void SetBackgroundLook(BackgroundLook look)
        {
            if (look == BackgroundLook.Highlight)
            {
                HighlightBackground = true;
                return;
            }
            if (highlightBackground) Lit = lit; // lets the highlight go
            ShowBackground = look == BackgroundLook.Shown;
        }

        // The stages the filter shows, one bit each.
        private static int ShownMask(EventFilter f) =>
            (f.Generator ? 1 << (int)Stage.Generator : 0) | (f.Simulation ? 1 << (int)Stage.Simulation : 0) | (f.Reconstruction ? 1 << (int)Stage.Reconstruction : 0);

        /// <summary>
        /// The colours a frame overlay's candidates are drawn in with none lit (<see cref="CandidateLight"/>), by their place:
        /// Tableau's ten, without its grey and brown.
        /// </summary>
        public static readonly Color[] CandidateColours =
        {
            new Color32(0x4E, 0x79, 0xA7, 0xFF), new Color32(0xF2, 0x8E, 0x2B, 0xFF), new Color32(0xE1, 0x57, 0x59, 0xFF), new Color32(0x76, 0xB7, 0xB2, 0xFF),
            new Color32(0x59, 0xA1, 0x4F, 0xFF), new Color32(0xED, 0xC9, 0x48, 0xFF), new Color32(0xB0, 0x7A, 0xA1, 0xFF), new Color32(0xFF, 0x9D, 0xA7, 0xFF),
        };

        /// <summary>A candidate's colour by its place in its overlay; past the last, they come round again.</summary>
        public static Color CandidateColour(int place) => CandidateColours[(place % CandidateColours.Length + CandidateColours.Length) % CandidateColours.Length];

        /// <summary>
        /// The stage highlighted: drawn in its own colours, and under it, grey and faint (<see cref="Faint"/>), the
        /// other stages the filter shows, what was merged into the event from other sources (background), the
        /// detector's noise, and what a segmentation did not score or nothing could judge — tracks, hits, towers and
        /// jets, in both looks. A stage the event shown does not hold, or the filter does not show, gives way to the
        /// latest one shown that it holds (<see cref="HighlightOf"/>); and the reconstruction, the default, is the latest
        /// there is: each event is shown by its latest stage until another is picked. Null: nothing highlighted, every
        /// stage in its own colours. Set (a stage, or none), the background's highlight is let go (<see cref="HighlightBackground"/>).
        /// Read with several stages lit (<see cref="Lit"/>): null.
        /// </summary>
        public static Stage? Highlight
        {
            get => highlightBackground ? null : Single(lit);
            set => Lit = value.HasValue ? 1 << (int)value.Value : 0;
        }

        private static bool highlightBackground;

        /// <summary>
        /// What was merged into the event from other sources (the background, <see cref="Particle.Source"/>) highlighted:
        /// drawn in its colour (<see cref="Background"/>) whatever its stage — its particles, their simulated hits, what
        /// was reconstructed of it alone, the towers of those hits — and everything else grey and faint under it
        /// (<see cref="Faint"/>), the jets too, in both looks, as a stage's highlight draws the rest. Its own state beside
        /// the stage highlighted: set, no stage is (<see cref="Highlight"/> null), and the background is drawn if it was
        /// left out (<see cref="ShowBackground"/>); a stage chosen, or none, lets it go. An event that holds no known
        /// background (<see cref="HasBackground"/>), or the background left out afterwards, is shown meanwhile as by
        /// default, by its latest stage (<see cref="HighlightOf(Physics.Event, EventFilter)"/>).
        /// </summary>
        public static bool HighlightBackground
        {
            get => highlightBackground;
            set
            {
                if (highlightBackground == value && (!value || Shows(Reconstructed.Background))) return;
                highlightBackground = value;
                if (value)
                {
                    EventFilter.StageHighlighted = null;
                    hidden &= ~(1 << (int)Reconstructed.Background); // what is highlighted is drawn
                }
                EventQueue.NotifyStyleChanged(); // the layers build again, once
            }
        }

        /// <summary>
        /// Whether an event holds known background: particles its file marks as merged into it from other sources
        /// (<see cref="ParticleTable.IsBackground"/>, never guessed). Only then are the background's switch and highlight offered.
        /// </summary>
        public static bool HasBackground(Physics.Event e) => e != null && !e.IsEmpty && e.HasBackground;

        /// <summary>Why the background's switch and highlight are not offered for an event that holds none, for a tooltip.</summary>
        public const string NoBackgroundTip = "Nothing in the event shown is known to be background: its file marks nothing as merged into it from other sources (beam gas, synchrotron radiation, other collisions). A fired Geant4 event, for one, holds none.";

        /// <summary>Whether the background is highlighted in an event (<see cref="HighlightBackground"/>): the event holds known background, and it is drawn.</summary>
        public static bool BackgroundHighlightedIn(Physics.Event e) => highlightBackground && Shows(Reconstructed.Background) && HasBackground(e);

        /// <summary>A colour as the background's highlight draws what is of the background: <see cref="Background"/>, with the colour's opacity.</summary>
        public static Color AsBackground(Color colour) => new Color(Background.r, Background.g, Background.b, colour.a);

        // the stages from the latest: what the highlight falls back to
        private static readonly Stage[] Latest = { Stage.Reconstruction, Stage.Simulation, Stage.Generator };

        /// <summary>
        /// The stage highlighted in an event: <see cref="Highlight"/> where the event holds it and the filter shows it;
        /// else the latest stage it holds that the filter shows (the reconstruction, the simulation, the generator).
        /// Null when nothing is highlighted, or nothing of the event is shown; null too while the background is
        /// highlighted in it (<see cref="BackgroundHighlightedIn"/>), and, the background highlighted in an event that
        /// holds none, the latest stage, as by default.
        /// </summary>
        public static Stage? HighlightOf(Physics.Event e, EventFilter filter = null) => LitIn(e, filter).Single;

        /// <summary>
        /// The stages drawn in their colours in an event (<see cref="Lit"/>): those lit that the event holds and the filter
        /// shows; where it holds none of them, the latest stage it holds that the filter shows (the reconstruction, the
        /// simulation, the generator). None (nothing greyed) when nothing is highlighted, or nothing of the event is shown;
        /// none too while the background is highlighted in it (<see cref="BackgroundHighlightedIn"/>), and, the background
        /// highlighted in an event that holds none, the latest stage, as by default.
        /// </summary>
        public static LitStages LitIn(Physics.Event e, EventFilter filter = null)
        {
            return LitIn(e, filter ?? EventFilter.Current, LitPickedFor(e));
        }

        /// <summary>
        /// The stages picked to light an event by, one bit each, before they give way to the latest stage the event holds and
        /// the filter shows (<see cref="LitIn(Physics.Event, EventFilter)"/>): <see cref="Lit"/>; 0 with nothing highlighted,
        /// or the background highlighted in the event; the background highlighted in an event that holds none, the
        /// reconstruction, as by default.
        /// </summary>
        public static int LitPickedFor(Physics.Event e) => highlightBackground ? (BackgroundHighlightedIn(e) ? 0 : 1 << (int)Stage.Reconstruction) : lit;

        /// <summary>The stages drawn in their colours in an event with these stages <paramref name="picked"/> (one bit each; 0: none), under a filter: as <see cref="LitIn(Physics.Event, EventFilter)"/>.</summary>
        public static LitStages LitIn(Physics.Event e, EventFilter filter, int picked)
        {
            if (picked == 0 || e == null || e.IsEmpty || filter == null) return default;
            int shown = 0;
            for (int s = 0; s < 3; s++)
                if ((picked & (1 << s)) != 0 && filter.Passes((Stage)s) && Holds(e, (Stage)s)) shown |= 1 << s;
            if (shown == 0)
                foreach (Stage stage in Latest)
                    if (filter.Passes(stage) && Holds(e, stage)) { shown = 1 << (int)stage; break; }
            return new LitStages(shown);
        }

        /// <summary>
        /// The stage picked to highlight an event by, before it gives way to the latest stage the event holds and the
        /// filter shows (<see cref="HighlightOf(Physics.Event, EventFilter)"/>): <see cref="Highlight"/>; null with nothing
        /// highlighted, or the background highlighted in the event; the background highlighted in an event that holds none
        /// (<see cref="HighlightBackground"/>), the reconstruction, as by default. What is asked of a stage picked (shown
        /// where the event holds it) is asked of this: <see cref="Highlight"/> null says nothing of an event while the
        /// background is highlighted.
        /// </summary>
        public static Stage? HighlightPickedFor(Physics.Event e) => Single(LitPickedFor(e));

        /// <summary>The stage highlighted in an event with a stage <paramref name="picked"/> (null: none), under a filter: as <see cref="HighlightOf(Physics.Event, EventFilter)"/>.</summary>
        public static Stage? HighlightOf(Physics.Event e, EventFilter filter, Stage? picked) =>
            LitIn(e, filter, picked.HasValue ? 1 << (int)picked.Value : 0).Single;

        // Which stages an event holds, worked out once for it: its items do not change once it is made, and the
        // highlight is asked for every layer built and every caption drawn.
        private static readonly ConditionalWeakTable<Physics.Event, bool[]> held = new ConditionalWeakTable<Physics.Event, bool[]>();

        /// <summary>Whether an event holds anything of a stage: particles, hits, tracks or clusters.</summary>
        public static bool Holds(Physics.Event e, Stage stage) => e != null && !e.IsEmpty && held.GetValue(e, StagesHeld)[(int)stage];

        private static bool[] StagesHeld(Physics.Event e)
        {
            var by = new bool[3];
            for (int s = 0; s < by.Length; s++)
            {
                var stage = (Stage)s;
                by[s] = e.Count(ItemKind.Particle, stage) > 0 || e.Count(ItemKind.Hit, stage) > 0 || e.Count(ItemKind.Track, stage) > 0 || e.Count(ItemKind.Cluster, stage) > 0;
            }
            return by;
        }

        /// <summary>What is drawn under the highlight: grey (its opacity a share of what it would have, <see cref="FaintOpacity"/>; a hit's mark smaller too, <see cref="HitLayer.NoiseSize"/>).</summary>
        public static Color Faint = new Color(0.55f, 0.55f, 0.55f, 1f);

        /// <summary>The share of its opacity what is drawn faint keeps.</summary>
        public static float FaintOpacity = 0.35f;

        /// <summary>A colour as drawn under the highlight: <see cref="Faint"/>, with a share of its opacity.</summary>
        public static Color Faded(Color colour) => new Color(Faint.r, Faint.g, Faint.b, colour.a * FaintOpacity);

        /// <summary>
        /// The share of its brightness a colour of the legend keeps on a calorimeter tower, its opacity kept: a tower is
        /// drawn darker than the hits and tracks of its colour, so that what is drawn over it stands out. (The faint grey
        /// and the outreach look's own tower colour stay as they are.)
        /// </summary>
        public static float TowerShade = 0.6f;

        /// <summary>A colour of the legend as a tower is drawn in it: <see cref="TowerShade"/> of its brightness, its opacity kept.</summary>
        public static Color Shaded(Color colour) => new Color(colour.r * TowerShade, colour.g * TowerShade, colour.b * TowerShade, colour.a);

        // ---- the segmentation's colours -----------------------------------------------------------

        private static bool segmentationOn = true;
        private static SegmentationColouring segmentation = SegmentationColouring.RightOrWrong;

        /// <summary>
        /// The reconstructed hits a reconstruction segmented into collisions (<see cref="Verdict"/>) drawn in the colours of
        /// its segmentation, as <see cref="Segmentation"/> chooses, in both looks; towers alike. Off: in their stage's own
        /// colours. Only while the reconstruction is highlighted, or nothing is (<see cref="SegmentationOf"/>).
        /// </summary>
        public static bool SegmentationOn
        {
            get => segmentationOn;
            set
            {
                if (segmentationOn == value) return;
                segmentationOn = value;
                EventQueue.NotifyStyleChanged();
            }
        }

        /// <summary>
        /// What the segmentation's colours show: each hit's collision (what it rejected grey); whether it was put in the
        /// right one, held against the truth (where the event holds none, its collision instead); or what the segmentation
        /// kept and dropped. Judged or filtered, what it rejected is drawn smaller and fainter, under the rest; what it did
        /// not score, grey and faint under the highlight.
        /// </summary>
        public static SegmentationColouring Segmentation
        {
            get => segmentation;
            set
            {
                if (segmentation == value) return;
                segmentation = value;
                EventQueue.NotifyStyleChanged();
            }
        }

        /// <summary>
        /// Whether the segmented hits are drawn by whether each was put in the right collision
        /// (<see cref="SegmentationColouring.RightOrWrong"/>, the segmentation's colours on): the plain look's switch of
        /// old, now one of the <see cref="Segmentation"/> choices. Set on, it switches the colours on too; set off, it
        /// chooses the collisions' colours.
        /// </summary>
        public static bool JudgeSegmentation
        {
            get => segmentationOn && segmentation == SegmentationColouring.RightOrWrong;
            set
            {
                if (value)
                {
                    SegmentationOn = true;
                    Segmentation = SegmentationColouring.RightOrWrong;
                }
                else if (segmentation == SegmentationColouring.RightOrWrong) Segmentation = SegmentationColouring.Collisions;
            }
        }

        /// <summary>Whether an event's segmentation can be held against a truth: the stages told apart (<see cref="On"/>) and a truth that judges it (<see cref="SegmentationQuality.Of"/>).</summary>
        public static bool CanJudgeSegmentation(Physics.Event e) => on && e != null && SegmentationQuality.Of(e) != null;

        /// <summary>
        /// What an event's segmented hits are drawn by, with the stage <paramref name="highlighted"/> in it
        /// (<see cref="HighlightOf"/>): <see cref="Segmentation"/>, the collisions' colours in place of the judgement
        /// where nothing can judge it. Null where they are not drawn so: the colours off, no segmentation, another
        /// stage highlighted or the background (the reconstruction is drawn faint then).
        /// </summary>
        public static SegmentationColouring? SegmentationOf(Physics.Event e, Stage? highlighted) =>
            SegmentationOf(e, highlighted.HasValue ? new LitStages(1 << (int)highlighted.Value) : default);

        /// <summary>What an event's segmented hits are drawn by with these stages lit in it (<see cref="LitIn(Physics.Event, EventFilter)"/>): only with the reconstruction lit, or nothing highlighted.</summary>
        public static SegmentationColouring? SegmentationOf(Physics.Event e, LitStages lit) =>
            BackgroundHighlightedIn(e) ? null : SegmentationOf(e, lit, segmentationOn ? segmentation : (SegmentationColouring?)null);

        /// <summary>What an event's segmented hits are drawn by with <paramref name="chosen"/> (null: the colours off): as <see cref="SegmentationOf(Physics.Event, Stage?)"/>.</summary>
        public static SegmentationColouring? SegmentationOf(Physics.Event e, Stage? highlighted, SegmentationColouring? chosen) =>
            SegmentationOf(e, highlighted.HasValue ? new LitStages(1 << (int)highlighted.Value) : default, chosen);

        /// <summary>What an event's segmented hits are drawn by with these stages lit and <paramref name="chosen"/> (null: the colours off).</summary>
        public static SegmentationColouring? SegmentationOf(Physics.Event e, LitStages lit, SegmentationColouring? chosen)
        {
            if (!chosen.HasValue || e == null || e.IsEmpty) return null;
            if (lit.Any && !lit.Has(Stage.Reconstruction)) return null;
            Verdict verdict = Verdict.Of(e);
            if (verdict == null || !verdict.HasSegmentation) return null;
            if (chosen.Value == SegmentationColouring.RightOrWrong && !CanJudgeSegmentation(e)) return SegmentationColouring.Collisions;
            return chosen;
        }

        /// <summary>
        /// What an event's segmented hits are drawn by with every category On and the background not highlighted (nothing
        /// lit): what the legend counts and names them by, so that a category's Off or Grey, or the background's look, which
        /// only change what is drawn, leave its colours and counts as they are. Null: the segmentation's colours off, or none.
        /// </summary>
        public static SegmentationColouring? SegmentationCounted(Physics.Event e) =>
            SegmentationOf(e, default(LitStages), segmentationOn ? segmentation : (SegmentationColouring?)null);

        /// <summary>A segmented hit the segmentation kept in a collision, while its filtering is shown (<see cref="SegmentationColouring.KeptOrDropped"/>).</summary>
        public static Color Kept = new Color(1.00f, 0.88f, 0.30f, 1f);

        /// <summary>One it rejected: a quiet colour of its own, drawn smaller and fainter, under the rest.</summary>
        public static Color Dropped = new Color(0.85f, 0.32f, 0.62f, 1f);

        /// <summary>What every layer drew of an event, by colour: hits and towers together; nothing where none drew it.</summary>
        public static ColoursDrawn Drawn(Physics.Event e)
        {
            var all = new ColoursDrawn();
            all.Clear(e);
            if (e == null) return all;
            foreach (HitLayer layer in HitLayer.All)
                if (layer != null && ReferenceEquals(layer.Drew.Of, e)) all.Add(layer.Drew);
            foreach (OutreachLayer layer in OutreachLayer.All)
                if (layer != null && ReferenceEquals(layer.Drew.Of, e)) all.Add(layer.Drew);
            return all;
        }

        public static Color Generated = new Color(0.97f, 0.97f, 0.97f, 1f);
        /// <summary>
        /// The simulation's colour where one colour must stand for the stage: a badge, the legend, and, in the
        /// scene, an event held against its reconstruction (<see cref="KeySimulation"/>), and the simulated hits
        /// beside a segmentation's judgement, in both looks (<see cref="HitLayer"/>: green, orange and red are
        /// the judgement's then). Elsewhere in the scene, what was simulated keeps the particle style's own colours.
        /// </summary>
        public static Color Simulated = new Color(0.35f, 0.65f, 1.00f, 1f);

        /// <summary>
        /// What was simulated, in the outreach look, wherever something is judged (the reconstruction held against the
        /// simulation, or a segmentation's judgement drawn): a quiet mid grey, so that green, orange and red are the
        /// judgement's alone (the look's own hit colour is a green, which was read as the good one). Not lighter: drawn as
        /// the look draws its colours, a light grey came out nearly white, and was taken for the generated white.
        /// </summary>
        public static Color SimulatedJudged = new Color(0.56f, 0.57f, 0.60f, 1f);
        /// <summary>
        /// What the reconstruction missed (simulated, and nothing reconstructed stands for it), in a colour of its own: a
        /// magenta, drawn open (a hit as a ring, a particle's path dotted), in both looks and whatever the particle style. Not
        /// the wrong's red, whose fault is the opposite one (reconstructed, and nothing simulated is there): the two read
        /// apart at a glance. Apart from the noise's violet and the segmentation's dropped pink too.
        /// </summary>
        public static Color Missed = new Color(1.00f, 0.30f, 1.00f, 1f);

        /// <summary>
        /// Whether what was simulated is drawn in the one colour that stands for the simulation
        /// (<see cref="Simulated"/>) and not in the particle style's: in an event whose reconstruction is held
        /// against its simulation, in the plain look, with the stages told apart. There the style's own
        /// colours — red, green and blue by charge — say two things beside the reconstruction's red, green
        /// and orange, and the legend's "simulated" names a colour the picture does not hold. An event with
        /// nothing to hold against keeps the style's colours; so does the outreach look. (A layer whose items
        /// are coloured by a quantity, or by the user's own choice for hits, keeps those.)
        /// </summary>
        public static bool KeySimulation(RecoQuality quality) => on && quality != null && quality.Compared && TrackLayer.StyleOverride == null;

        /// <summary>
        /// A colour given as sRGB numbers, as its chip in the windows shows it, as the light it stands for: what the shaders
        /// make of the plain look's colours. For a mark drawn with its colour as it is given (the outreach look's) that must
        /// still look as its chip does: the simulation's blue beside a segmentation's judgement (<see cref="HitLayer"/>).
        /// Its opacity kept; in a project whose pictures are kept in sRGB numbers, as it is.
        /// </summary>
        public static Color FromSRGB(Color colour) => QualitySettings.activeColorSpace == ColorSpace.Linear ? colour.linear : colour;

        /// <summary>The one colour that stands for a stage wherever a stage is named: generated white, simulated blue, reconstructed green.</summary>
        public static Color Key(Stage stage) => stage == Stage.Generator ? Generated : stage == Stage.Simulation ? Simulated : Good;

        public static Color Good = new Color(0.15f, 1.00f, 0.30f, 1f);
        public static Color Ambiguous = new Color(1.00f, 0.60f, 0.05f, 1f);
        public static Color Wrong = new Color(1.00f, 0.13f, 0.13f, 1f);

        /// <summary>
        /// What is reconstructed and not judged, in an event held against its simulation: hits and tracks of a
        /// collection the event holds nothing to compare with (no simulation of its detector, no links). A quiet grey teal, apart from the judged colours, the
        /// generated white and the simulated blue in both looks (the plain look draws these numbers as their
        /// chips show them; the outreach look as they are, lighter).
        /// </summary>
        public static Color NotJudged = new Color(0.50f, 0.70f, 0.66f, 1f);

        /// <summary>The detector's own noise among the reconstructed hits: there, and out of the way.</summary>
        public static Color Noise = new Color(0.55f, 0.45f, 0.85f, 1f);

        /// <summary>
        /// What was merged into the event from other sources (<see cref="Particle.Source"/>: beam gas,
        /// synchrotron radiation, another collision), whatever its stage: a muted sand, apart from the judged
        /// colours, the noise and the not judged.
        /// </summary>
        public static Color Background = new Color(0.85f, 0.72f, 0.45f, 1f);

        // What of the reconstruction is drawn, by how it stands against the simulation: one bit a quality.
        private static int hidden;
        // the same, of the segmented hits, by whether they were put in the right collision
        private static int hiddenSegmented;
        private static bool showMissed = true;

        /// <summary>Whether what was reconstructed this well is drawn (a click on its colour in the legend).</summary>
        public static bool Shows(Reconstructed quality) => (hidden & (1 << (int)quality)) == 0;


        /// <summary>Draws, or leaves out, what was reconstructed this well.</summary>
        public static void Show(Reconstructed quality, bool show)
        {
            int now = show ? hidden & ~(1 << (int)quality) : hidden | (1 << (int)quality);
            if (now == hidden) return;
            hidden = now;
            EventQueue.NotifyStyleChanged();
        }

        /// <summary>Whether the segmented hits judged so are drawn (a click on their colour in the legend).</summary>
        public static bool Shows(Segmented judged) => (hiddenSegmented & (1 << (int)judged)) == 0;

        /// <summary>Draws, or leaves out, the segmented hits judged so.</summary>
        public static void Show(Segmented judged, bool show)
        {
            int now = show ? hiddenSegmented & ~(1 << (int)judged) : hiddenSegmented | (1 << (int)judged);
            if (now == hiddenSegmented) return;
            hiddenSegmented = now;
            EventQueue.NotifyStyleChanged();
        }

        /// <summary>Draw what the reconstruction missed (rings, dotted paths); off, those simulated hits and paths are left out.</summary>
        public static bool ShowMissed
        {
            get => showMissed;
            set
            {
                if (showMissed == value) return;
                showMissed = value;
                EventQueue.NotifyStyleChanged();
            }
        }

        /// <summary>
        /// Whether any colour of the legend is switched off. A colour of the segmented hits' judgement counts only
        /// while a hit layer draws them by it (<see cref="HitLayer.AnyJudgesSegmentation"/>): the legend shows those
        /// colours only then, and nothing is left out by them elsewhere.
        /// </summary>
        public static bool AnyHidden => hidden != 0 || (hiddenSegmented != 0 && HitLayer.AnyJudgesSegmentation) || !showMissed;

        /// <summary>Everything of the legend drawn again, the judgement's colours too, shown or not.</summary>
        public static void ShowAll()
        {
            if (hidden == 0 && hiddenSegmented == 0 && showMissed) return;
            hidden = 0;
            hiddenSegmented = 0;
            showMissed = true;
            EventQueue.NotifyStyleChanged();
        }

        /// <summary>Draw the reconstructed hits that are the detector's noise (<see cref="Reconstructed.Noise"/>).</summary>
        public static bool ShowNoise
        {
            get => Shows(Reconstructed.Noise);
            set => Show(Reconstructed.Noise, value);
        }

        /// <summary>
        /// Draw what was merged into the event from other sources: its particles and their simulated hits, and
        /// what was reconstructed of it alone (<see cref="Reconstructed.Background"/>), the towers of those hits too;
        /// with the stages told apart by colour or not. One switch for all of it: the Background row and the legend's
        /// background chip are this one.
        /// </summary>
        public static bool ShowBackground
        {
            get => Shows(Reconstructed.Background);
            set => Show(Reconstructed.Background, value);
        }

        /// <summary>
        /// The line style a missed particle's path is drawn with: ROOT's 3, dotted, in every look. A neutral's path is
        /// dashed by its rule; a missed one drawn dashed too was taken for a neutral, curling in the field as no neutral can.
        /// </summary>
        public const int MissedLineStyle = 3;

        /// <summary>The same where every simulated path is the one colour (<see cref="KeySimulation"/>): dotted as well.</summary>
        public const int MissedKeyLineStyle = MissedLineStyle;

        /// <summary>The line style a generated particle's path is drawn with beside its simulated track (ROOT's 2: dashed).</summary>
        public const int BesideSimulationLineStyle = 2;

        /// <summary>
        /// The line style of a particle's path: its rule's, except for a generated particle whose simulated
        /// track is drawn too (the generator's path and Geant4's of the same particle, both shown): dashed,
        /// so that the two are told apart where they lie over one another. A generated particle with no
        /// simulated copy drawn keeps its rule's style (solid, for a charged one): its path is its only line.
        /// A rule with a style of its own keeps it.
        /// </summary>
        public static int LineStyleOf(Physics.Event e, int particle, int ruleStyle, EventFilter filter)
        {
            if (ruleStyle > 1 || e == null || filter == null || particle < 0 || particle >= e.Particles.Count) return ruleStyle;
            ParticleTable p = e.Particles;
            if (p.Stage[particle] != Stage.Generator || p.Status[particle] != ParticleStatus.Primary) return ruleStyle;
            return filter.Simulation && filter.WasSimulated(e, particle) ? BesideSimulationLineStyle : ruleStyle;
        }

        /// <summary>
        /// The colour of something reconstructed. Not judged (<see cref="Reconstructed.Unknown"/>): in an event
        /// held against its simulation, the quiet colour of its own (<see cref="NotJudged"/>); in an event with
        /// nothing to hold it against, the reconstruction's plain colour (the good one's, as the legend's "reconstructed").
        /// </summary>
        public static Color Of(Reconstructed quality, bool compared = false) =>
            quality == Reconstructed.Wrong ? Wrong : quality == Reconstructed.Noise ? Noise : quality == Reconstructed.Ambiguous ? Ambiguous
            : quality == Reconstructed.Background ? Background : quality == Reconstructed.Unknown && compared ? NotJudged : Good;

        /// <summary>
        /// The colour of a segmented hit by whether it was put in the right collision: right green, shared orange,
        /// wrong red, not judged the quiet colour of what is not (<see cref="NotJudged"/>).
        /// </summary>
        public static Color Of(Segmented judged) =>
            judged == Segmented.Right ? Good : judged == Segmented.Shared ? Ambiguous : judged == Segmented.Wrong ? Wrong : NotJudged;

        /// <summary>A stage's colour over a style's own, keeping the style's opacity; the simulation's is the style's.</summary>
        /// <remarks>
        /// <paramref name="greyGenerated"/> is false where white would take away what the picture is of: an
        /// event that is its generation alone (the gun, with no simulation), or a style that colours
        /// every particle by a quantity. <paramref name="background"/>: the item is of what was merged into the
        /// event from another source, drawn in <see cref="Background"/> whatever its stage.
        /// <paramref name="keySimulation"/>: what was simulated in the one colour of its stage, not the style's
        /// (<see cref="KeySimulation"/>).
        /// </remarks>
        public static Color Over(Color style, Stage stage, Reconstructed quality = Reconstructed.Unknown, bool greyGenerated = true, bool compared = false, bool background = false, bool keySimulation = false)
        {
            if (!on) return style;
            if (background)
            {
                Color b = Background;
                b.a = style.a;
                return b;
            }
            if (stage == Stage.Simulation)
            {
                if (!keySimulation) return style;
                Color s = Simulated;
                s.a = style.a;
                return s;
            }
            if (stage == Stage.Generator && !greyGenerated) return style;
            Color c = stage == Stage.Generator ? Generated : Of(quality, compared);
            c.a = style.a;
            return c;
        }

        /// <summary>
        /// The colours a particle style draws a stage in, for a legend's mark: those of its visible rules that
        /// can be of that stage, each once, <paramref name="most"/> at most; where it colours by a quantity,
        /// the palette's low end, middle and high end; with no such rule, the colour of everything else.
        /// </summary>
        public static Color[] BandsOf(ParticleStyleTable style, Stage stage, int most = 4)
        {
            if (style == null) return new Color[0];
            if (!string.IsNullOrEmpty(style.ColourBy) && Quantities.TryGet(ItemKind.Particle, style.ColourBy, out _))
                return new[] { RootPalette.Sample(0f), RootPalette.Sample(0.5f), RootPalette.Sample(1f) };
            var bands = new System.Collections.Generic.List<Color>();
            foreach (StyleRule rule in style.Rules)
            {
                if (rule == null || !rule.Visible || (rule.OneStage && rule.Stage != stage)) continue;
                Color colour = rule.Colour;
                colour.a = 1f;
                if (bands.Contains(colour)) continue;
                bands.Add(colour);
                if (bands.Count >= most) break;
            }
            if (bands.Count == 0 && style.Default != null)
            {
                Color colour = style.Default.Colour;
                colour.a = 1f;
                bands.Add(colour);
            }
            return bands.ToArray();
        }
    }
}
