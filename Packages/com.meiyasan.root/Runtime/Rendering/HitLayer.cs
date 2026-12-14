using System.Collections.Generic;
using RootView.Physics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RootView.Rendering
{
    /// <summary>What decides a hit's colour.</summary>
    public enum HitColour
    {
        /// <summary>The colour its particle is drawn in, by the current style.</summary>
        Particle = 0,
        /// <summary>One colour for each collection (each layer, each detector), from the palette.</summary>
        Collection = 1,
        /// <summary>Its energy deposit through the palette, from none to the event's largest.</summary>
        Energy = 2,
    }

    /// <summary>
    /// Draws the hits of the current event: a mark at each, appearing as the clock reaches its time.
    ///
    /// A sink of the <see cref="EventQueue"/>, on the detector's object like the track layer, and
    /// asking the same <see cref="EventFilter"/>: a hit whose particle is filtered out is not drawn.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class HitLayer : MonoBehaviour, IEventSink
    {
        private const string DrawnName = "Hits (generated)";

        /// <summary>One colour for every hit while set (the outreach display's); clear: as <see cref="ColourBy"/> says.</summary>
        public static Color ColourOverride = Color.clear;

        /// <summary>The colour of hits whose collection lies in no part of the detector shown (its alpha scales theirs).</summary>
        public static Color NoPartGrey = new Color(0.55f, 0.55f, 0.55f, 0.8f);
        /// <summary>The colours of the collisions a reconstruction separated the hits into (<see cref="Verdict"/>): the first, the second, the third and later.</summary>
        public static readonly Color[] SlotColours =
        {
            new Color(0.25f, 0.85f, 1f, 1f), new Color(1f, 0.6f, 0.15f, 1f), new Color(0.85f, 0.4f, 1f, 1f),
        };

        /// <summary>The colour of a hit the segmentation rejected.</summary>
        public static Color UnsegmentedGrey = new Color(0.5f, 0.5f, 0.5f, 0.6f);

        /// <summary>
        /// The detector's own noise among the reconstructed hits, a step of the reconstruction switched on, and what a
        /// segmentation rejected while it is judged, in both looks: their marks this much of the size of the others, and
        /// this much of their opacity, and drawn under them. Thousands of them, as large and as solid as the hits that are
        /// judged, were one blob over those.
        /// </summary>
        public static float NoiseSize = 0.6f, NoiseOpacity = 0.4f;

        /// <summary>
        /// About how long a hit's flare lasts as the event plays, in seconds of play at the pace set
        /// (<see cref="EventPlayer.NsPerSecondOf"/>), as the vertex's light is timed: a shower is seen arriving at any
        /// pace, and settles in a moment. Within a fiftieth of the event; none while it does not play (<see cref="FlareNs"/>).
        /// </summary>
        public static float FlareSeconds = 0.3f;

        /// <summary>How much larger a mark is as its hit arrives, at most: 0.6, 1.6 times its size, settling to its own.</summary>
        public static float FlareGrow = 0.6f;

        /// <summary>How much larger the mark of a hit of the particle picked out is (<see cref="EventSelection.Particle"/>).</summary>
        public const float PickedSize = 1.7f;

        /// <summary>
        /// How long a hit's flare lasts on an event's clock, ns: <see cref="FlareSeconds"/> of play at the pace set, within a
        /// fiftieth of the event (a 29 ns gun event flares over half a nanosecond; a 7 µs time frame over 3 ns at the first
        /// slow-down, not 140: that was 14 s of play, and a frame paused after its collision kept every hit of it flared);
        /// 0, no flare, while the event does not play — paused, stepped, scrubbed, at its end: what stands still is drawn
        /// as it is.
        /// </summary>
        public static float FlareNs(Physics.Event e, bool playing)
        {
            if (!playing || e == null) return 0f;
            double flare = FlareSeconds * EventPlayer.NsPerSecondOf(e);
            double span = e.TimeMax - e.TimeMin;
            if (span > 0) flare = System.Math.Min(flare, span / 50.0);
            return (float)System.Math.Max(0.0, flare);
        }

        /// <summary>A hit's colour by its collision: 1, 2, 3 and later in their colours; 0 (rejected) grey (-1, not segmented, is not drawn by it).</summary>
        public static Color SlotColour(int slot) => slot >= 1 ? SlotColours[Mathf.Min(slot, SlotColours.Length) - 1] : UnsegmentedGrey;

        /// <summary>
        /// A segmented hit's colour by what the segmentation's colours show (<see cref="StageColours.Segmentation"/>): its
        /// collision's (rejected grey); how it was judged; or kept and dropped. <paramref name="slot"/> is its collision
        /// (0 rejected), <paramref name="judged"/> how it was judged.
        /// </summary>
        public static Color SegmentedColour(SegmentationColouring colouring, int slot, Segmented judged) =>
            colouring == SegmentationColouring.RightOrWrong ? StageColours.Of(judged)
            : colouring == SegmentationColouring.KeptOrDropped ? (slot >= 1 ? StageColours.Kept : StageColours.Dropped)
            : SlotColour(slot);

        /// <summary>What this layer drew of the event shown, by colour: what the legend and the caption's key name.</summary>
        public ColoursDrawn Drew { get; } = new ColoursDrawn();

        /// <summary>The largest energy among the hits last built, GeV: the top of the palette where they are coloured by energy (0: none).</summary>
        public double EnergyHigh { get; private set; }
        /// <summary>How many hits lie in no part of the detector: left out, or drawn grey if what is outside is asked for (EventDrawing).</summary>
        public int InNoPart { get; private set; }
        /// <summary>How many hits lie in a part of the detector that holds no sensitive detector: passive material (drawn or not, as <see cref="EventDrawing.PassiveMaterial"/> says).</summary>
        public int InPassive { get; private set; }
        // Whether the detector's geometry was there to place the hits in when they were last built.
        private bool placedWithDetector;
        /// <summary>
        /// Collections whose name contains any of these are not drawn as hits (the outreach display draws calorimeters as
        /// towers); but a step of the reconstruction or a repeat of another collection (<see cref="CollectionRoles"/>), which
        /// makes no tower, is, once switched on. Empty: all are.
        /// </summary>
        public static string[] SkipCollections = new string[0];
        private static readonly int TimeId = Shader.PropertyToID("_RVHitTime"), FlareId = Shader.PropertyToID("_RVHitFlare");
        private static readonly int FlareGrowId = Shader.PropertyToID("_RVHitFlareGrow");
        private static readonly int WorldId = Shader.PropertyToID("_RVHitWorld"), AskedId = Shader.PropertyToID("_RVHitAsked");
        private static readonly int LeastId = Shader.PropertyToID("_RVHitLeast"), MostId = Shader.PropertyToID("_RVHitMost");
        private static readonly int HiddenOpacityId = Shader.PropertyToID("_RVHiddenOpacity");
        internal static readonly int DecodeId = Shader.PropertyToID("_RVDecodeSRGB");
        // Whether the marks last built carry the plain look's colours — the style's, the stages', the palette's:
        // sRGB numbers, as their chips show them, which the shader decodes. The outreach look's are used as they
        // are. Noted as the marks are built, so that what the shader is told is always of the mesh it draws.
        private bool plainColours;
        // Whether the marks last built could carry the segmented hits' judgement (SegmentationQuality), and whether
        // they do: what the legend's colours of it stand for.
        private bool segmentationJudgeable, segmentationJudged;
        private static readonly List<HitLayer> active = new List<HitLayer>();

        public static IReadOnlyList<HitLayer> All => active;

        /// <summary>
        /// Whether a hit layer last drew an event's segmented hits green, orange or red by whether each was put in the
        /// right collision (<see cref="SegmentationQuality"/>). With <paramref name="orCould"/>, also where it would
        /// have with <see cref="StageColours.JudgeSegmentation"/> on: with the stages told apart, the hits coloured by
        /// their particle (or in the outreach look's colour), and a segmentation the truth can judge. The legend names
        /// these colours only then.
        /// </summary>
        public static bool JudgesSegmentation(Physics.Event e, bool orCould = false)
        {
            foreach (HitLayer layer in active)
                if (layer != null && ReferenceEquals(layer.current, e) && (layer.segmentationJudged || (orCould && layer.segmentationJudgeable))) return true;
            return false;
        }

        /// <summary>Whether any hit layer last drew its event's segmented hits by whether each was put in the right collision.</summary>
        public static bool AnyJudgesSegmentation
        {
            get
            {
                foreach (HitLayer layer in active)
                    if (layer != null && layer.segmentationJudged) return true;
                return false;
            }
        }

        [Tooltip("Diameter of a hit's mark, in pixels, where it keeps one size on screen (Scale with zoom off, or no world size).")]
        [SerializeField, Range(2f, 24f)] private float size = 7f;
        [Tooltip("Diameter of a hit's mark in the detector, cm, where it scales with the zoom: larger as the view comes closer, smaller as it draws back, within Least and Most pixels. 0: Size pixels whatever the zoom.")]
        [SerializeField, Range(0f, MostWorldSize)] private float worldSize = DefaultWorldSize;
        [Tooltip("A hit's mark grows and shrinks with the zoom, World size in the detector within Least and Most pixels, the same rule for every hit. Off: Size pixels whatever the zoom (a picture whose marks keep one size).")]
        [SerializeField] private bool scaleWithZoom = true;
        [Tooltip("The least a mark's diameter is on screen as it scales with the zoom, pixels: seen however far the view draws back.")]
        [SerializeField, Range(0.5f, 24f)] private float leastPixels = 2f;
        [Tooltip("The most a mark's diameter is on screen as it scales with the zoom, pixels: never a blot however near the view comes.")]
        [SerializeField, Range(2f, 64f)] private float mostPixels = 24f;
        [SerializeField] private HitColour colourBy = HitColour.Particle;
        [Tooltip("How strongly a hit shows where the detector is in front of it. 0: not at all.")]
        [SerializeField, Range(0f, 1f)] private float hiddenOpacity = 0.5f;
        [Tooltip("Show every hit, whatever the clock says.")]
        [SerializeField, HideInInspector] private bool allHits; // off while the player shows the hits as its clock reaches them (the whole event is its end, EventPlayer.End)

        /// <summary>
        /// The diameter of a hit's mark, pixels, where marks keep one size on screen; where they scale with the zoom
        /// (<see cref="ScalesWithZoom"/>), what the smaller and larger marks are measured against (a quiet hit 0.6 of it, one
        /// picked out 1.7: the same shares of the mark at any zoom).
        /// </summary>
        public float Size { get => size; set { size = Mathf.Clamp(value, 2f, 24f); Rebuild(); } }

        /// <summary>A world size unless one is chosen, cm: about the 7 pixels of old at the outreach camera's framing of a whole detector.</summary>
        public const float DefaultWorldSize = 7f;
        /// <summary>The largest world size offered, cm.</summary>
        public const float MostWorldSize = 50f;

        /// <summary>
        /// The diameter of a hit's mark in the detector, cm, where marks scale with the zoom (<see cref="ScaleWithZoom"/>),
        /// within <see cref="LeastPixels"/> and <see cref="MostPixels"/> on screen; 0: <see cref="Size"/> pixels whatever the zoom.
        /// </summary>
        public float WorldSize { get => worldSize; set { worldSize = Mathf.Clamp(value, 0f, MostWorldSize); Refit(); } }

        /// <summary>
        /// Whether a hit's mark grows and shrinks with the zoom (<see cref="WorldSize"/> in the detector, within
        /// <see cref="LeastPixels"/> and <see cref="MostPixels"/>), the same rule for every hit; off, <see cref="Size"/>
        /// pixels whatever the zoom, as a picture whose marks keep one size wants.
        /// </summary>
        public bool ScaleWithZoom { get => scaleWithZoom; set { scaleWithZoom = value; Refit(); } }

        /// <summary>The least a mark's diameter is on screen as it scales with the zoom, the view's pixels: seen however far the view draws back.</summary>
        public float LeastPixels { get => leastPixels; set { leastPixels = Mathf.Clamp(value, 0.5f, 24f); ApplyClock(); } }

        /// <summary>The most a mark's diameter is on screen as it scales with the zoom, the view's pixels (never below <see cref="LeastPixels"/>): never a blot however near.</summary>
        public float MostPixels { get => mostPixels; set { mostPixels = Mathf.Clamp(value, 2f, 64f); ApplyClock(); } }

        /// <summary>Whether the marks scale with the zoom now: asked (<see cref="ScaleWithZoom"/>) and given a world size.</summary>
        public bool ScalesWithZoom => scaleWithZoom && worldSize > 0f;

        /// <summary>
        /// The diameter of a mark in the scene, metres, that the shader is given: <see cref="WorldSize"/> with the detector's
        /// own scale (the hits are placed in its frame, in metres); 0 while the marks keep one size on screen.
        /// </summary>
        public float WorldDiameter => ScalesWithZoom ? worldSize * (float)DetectorFrame.MetresPerCentimetre * Mathf.Abs(transform.lossyScale.x) : 0f;

        public HitColour ColourBy { get => colourBy; set { colourBy = value; Rebuild(); } }
        public float HiddenOpacity { get => hiddenOpacity; set { hiddenOpacity = Mathf.Clamp01(value); ApplyClock(); } }
        public bool AllHits { get => allHits; set { allHits = value; ApplyClock(); } }

        /// <summary>What was drawn of the current event, and what the filter left out.</summary>
        public int Hits { get; private set; }
        public int Filtered { get; private set; }
        /// <summary>How many of the drawn hits the clock has reached.</summary>
        public int Reached { get; private set; }

        private Physics.Event current = Physics.Event.Empty;
        private double clock;
        private GameObject drawn;
        private Mesh mesh;
        private Material material;
        private readonly List<double> times = new List<double>();
        // The marks' places as built, before the room left round them for their size (FitBounds); and the detector's
        // scale the shader was last given the marks' world size with.
        private Bounds placed;
        private float appliedScale = float.NaN;
        // The size the marks last built were measured against (Size then): what the shader is told their sizes are shares
        // of. The size field changed without a rebuild (in the Inspector) would else shrink every mark as it grew.
        private float builtSize = 7f;

        // Changed in the Inspector: the shader told, and the room round the marks left for their size. (A new Size reaches
        // the marks at their next build: they keep the shares they were built with until then.)
        private void OnValidate()
        {
            if (material != null) Refit();
        }

        private void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
            EventQueue.Register(this);
            DetectorRenderer.AnyRebuilt += OnDetectorRebuilt;
            EventPlayer.PlayingChanged += OnPlayingChanged;
        }

        // Played, paused, stepped: the flare is drawn only while the event plays, and pausing does not move the clock that
        // would otherwise tell this layer. A paused view settles at once.
        private void OnPlayingChanged()
        {
            if (this != null) ApplyClock();
        }

        // The detector's geometry has (again) been read and drawn — after a script reload it is read
        // after this layer was built, when nothing could yet be placed in it or ended at its box:
        // what is drawn is built again with it. (In the editor no frame comes round to notice.)
        private void OnDetectorRebuilt(DetectorRenderer rebuilt)
        {
            if (this != null && rebuilt == GetComponent<DetectorRenderer>()) Rebuild();
        }

        private void OnDisable()
        {
            active.Remove(this);
            DetectorRenderer.AnyRebuilt -= OnDetectorRebuilt;
            EventPlayer.PlayingChanged -= OnPlayingChanged;
            EventQueue.Unregister(this);
            EventPlayer.Forget(this);
            Discard();
        }

        public void OnEvent(Physics.Event next)
        {
            current = next ?? Physics.Event.Empty;
            Rebuild();
        }

        public void OnClock(double timeNs)
        {
            clock = timeNs;
            ApplyClock();
        }

        public void OnStyleChanged() => Rebuild();

        // How the detector's parts were placed when the hits were: taken apart further (or put back,
        // or a part moved), the hits follow their parts.
        private long placedFor;

        private void Update()
        {
            DetectorRenderer detector = GetComponent<DetectorRenderer>();
            // Built before the detector's geometry was read (straight after a script reload): no hit
            // could be placed, so none was left out — outside hits came back until something else
            // rebuilt the layer. Built again as soon as the geometry is there.
            if (current.Hits.Count > 0 && (detector != null && detector.Bundle != null) != placedWithDetector)
            {
                Rebuild();
                return;
            }
            if (Hits == 0 && Filtered == 0) return;
            if (ExplodedPlaces.Version(detector) != placedFor) Rebuild();
            // the detector scaled: its marks' size in the world with it
            else if (material != null && Mathf.Abs(transform.lossyScale.x) != appliedScale) ApplyClock();
        }

        private void ApplyClock()
        {
            // Counted from the sorted times: the same number however the clock got here.
            int reached = 0;
            if (allHits) reached = times.Count;
            else
            {
                int low = 0, high = times.Count;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    if (times[middle] <= clock) low = middle + 1;
                    else high = middle;
                }
                reached = low;
            }
            Reached = reached;
            if (material == null) return;
            material.SetFloat(TimeId, allHits ? 1e30f : (float)clock);
            material.SetFloat(HiddenOpacityId, hiddenOpacity);
            material.SetFloat(DecodeId, plainColours ? 1f : 0f);
            // The flare lasts a moment of play at the pace set, and only while the event plays (FlareNs).
            material.SetFloat(FlareId, allHits ? 0f : FlareNs(current, EventPlayer.Playing));
            material.SetFloat(FlareGrowId, Mathf.Max(0f, FlareGrow));
            // The marks' size: in the detector, within bounds on screen, as the view is zoomed; or pixels whatever the zoom.
            // The world size, quiet and picked marks keep their share of it: their size over the Size they were built with.
            appliedScale = Mathf.Abs(transform.lossyScale.x);
            material.SetFloat(WorldId, WorldDiameter);
            material.SetFloat(AskedId, builtSize);
            material.SetFloat(LeastId, leastPixels);
            material.SetFloat(MostId, Mathf.Max(leastPixels, mostPixels));
        }

        // The world size changed, or whether it is used: the room left round the marks for it, and the shader told.
        private void Refit()
        {
            FitBounds();
            ApplyClock();
        }

        // A mark has no size until the shader gives it one: room round the marks' places for the largest one at the edge of
        // the view — half a metre, or a mark of the world size picked out and at the height of its flare.
        private void FitBounds()
        {
            if (mesh == null) return;
            Bounds local = placed;
            local.Expand(Mathf.Max(0.5f, (ScalesWithZoom ? worldSize * (float)DetectorFrame.MetresPerCentimetre : 0f) * PickedSize * (1f + Mathf.Max(0f, FlareGrow))));
            mesh.bounds = local;
        }

        private void Discard()
        {
            if (mesh != null) DestroyGenerated(mesh);
            if (material != null) DestroyGenerated(material);
            mesh = null;
            material = null;
            if (drawn != null) DestroyGenerated(drawn);
            drawn = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
                if (transform.GetChild(i).name == DrawnName) DestroyGenerated(transform.GetChild(i).gameObject);
            Hits = Filtered = Reached = 0;
            segmentationJudgeable = segmentationJudged = false;
            Drew.Clear(null);
            times.Clear();
        }

        private static void DestroyGenerated(Object target)
        {
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        /// <summary>The colour of one collection among several: spread along the palette.</summary>
        public static Color CollectionColour(int index, int count) =>
            RootPalette.Sample(count <= 1 ? 0.6f : 0.12f + 0.8f * index / (count - 1f));

        /// <summary>Builds the marks for the current event with the current style and filter.</summary>
        public void Rebuild()
        {
            Hits = Filtered = 0;
            times.Clear();
            segmentationJudgeable = segmentationJudged = false;
            Drew.Clear(current);
            HitTable table = current.Hits;
            if (table.Count == 0 || !EventDrawing.ShowHits)
            {
                if (drawn != null) drawn.SetActive(false);
                Reached = 0;
                EventPlayer.Drawn(this, current, times); // none
                return;
            }
            Shader shader = Resources.Load<Shader>("RootView/Hit");
            if (shader == null) return;
            if (drawn == null)
            {
                drawn = new GameObject(DrawnName) { hideFlags = HideFlags.DontSave | HideFlags.HideInHierarchy };
                drawn.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Hits", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                material = new Material(shader) { name = "Hits", hideFlags = HideFlags.DontSave };
                drawn.AddComponent<MeshFilter>().sharedMesh = mesh;
                var meshRenderer = drawn.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }
            drawn.SetActive(true);

            var positions = new List<Vector3>();
            var corners = new List<Vector2>();
            var when = new List<Vector2>();
            var colours = new List<Color>();
            var indices = new List<int>();
            var quietIndices = new List<int>(); // the noise's marks, and what a segmentation rejected: under the others
            var faintIndices = new List<int>(); // what the highlight leaves grey: first of all, under everything
            ParticleStyleTable look = TrackLayer.StyleOverride ?? ParticleStyleTable.Current;
            bool lookOn = TrackLayer.StyleOverride != null; // the outreach look stands in: its picture is drawn as it was
            plainColours = !lookOn && ColourOverride.a <= 0f;
            // The hits' colour chosen for them — their collection, their energy — is theirs in the plain look:
            // not overruled by the stage's or the collision's.
            bool ownColour = colourBy != HitColour.Particle && !lookOn;
            EventFilter filter = EventFilter.Current;
            // The collections the outreach look draws as towers left to them (SkipCollections); but a step of the
            // reconstruction or a repeat of another collection (CollectionRoles), which makes no tower, drawn here once
            // switched on: else it would be drawn nowhere.
            IReadOnlyList<CollectionRole> roles = CollectionRoles.In(current);
            var skipped = new bool[current.Collections.Count];
            for (int c = 0; c < skipped.Length; c++)
            {
                if (c < roles.Count && roles[c] != CollectionRole.Own) continue;
                foreach (string part in SkipCollections)
                    if (!string.IsNullOrEmpty(part) && current.Collections[c] != null && current.Collections[c].IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0) skipped[c] = true;
            }
            bool filtering = !filter.IsOpenFor(current);
            DetectorRenderer detector = GetComponent<DetectorRenderer>();
            placedFor = ExplodedPlaces.Version(detector);
            // A hit lying in no part of the detector (a simulation's deposit in the air of the world,
            // or a hit of a geometry other than the one shown) is drawn grey: real, but no detector's.
            // Decided for each hit, from the part it lies in (found once per event, ExplodedPlaces).
            bool placing = detector != null && detector.Bundle != null;
            InNoPart = InPassive = 0;
            placedWithDetector = placing;
            ParticleTable particles = current.Particles;
            int picked = EventSelection.Particle < particles.Count ? EventSelection.Particle : -1;
            // whether each part measures, asked once per part rather than once per hit (each asking
            // classified the detector afresh: 640 ms for 11,555 hits)
            int partCount = placing ? detector.Subsystems.Count : 0;
            var measures = new bool[partCount];
            for (int part = 0; part < partCount; part++) measures[part] = EventDrawing.PartMeasures == null || EventDrawing.PartMeasures(part);
            bool displaced = placedFor != 0;
            look.ColourRange(current, out Quantity byQuantity, out double colourLow, out double colourHigh);
            // (the largest energy among the hits that can be drawn: one left out by its collection or by the
            // filter does not set the scale of those that are seen)
            double most = 0;
            if (colourBy == HitColour.Energy)
                for (int i = 0; i < table.Count; i++)
                {
                    int of = table.Collection[i];
                    if (of >= 0 && of < skipped.Length && skipped[of]) continue;
                    if (filtering && !filter.PassesHit(current, i)) continue;
                    most = System.Math.Max(most, table.Energy[i]);
                }
            EnergyHigh = most;

            // The stages told apart (StageColours): the reconstruction held against the simulation once per event.
            RecoQuality quality = StageColours.On ? RecoQuality.Of(current) : null;
            // The reconstruction's own segmentation into collisions, when the file holds one: a colour
            // per collision of the reconstructed hits, grey for what it rejected.
            Verdict verdict = Verdict.Of(current);
            if (verdict != null && !verdict.HasSegmentation) verdict = null;
            // The ground truth's collisions, when the particles' statuses say their process (Truth): the
            // simulated hits in the colour of their collision, the background's grey, as the reconstructed
            // ones are by the reconstruction's segmentation.
            Truth truth = Truth.Of(current);
            if (truth != null && !truth.HasProcess) truth = null;
            // In the plain look the ground truth's collisions colour the simulated hits only where they tell
            // something apart: an event of several collisions. (One collision: every hit the one colour, over
            // the style's and the stage's, saying nothing.)
            bool truthSlots = truth != null && (lookOn || truth.Processes.Count >= 2);
            // The stages lit in this event (StageColours.LitIn), adding up: the others grey and faint, under them.
            LitStages lit = StageColours.LitIn(current, filter);
            // Or the background (StageColours.BackgroundHighlightedIn): in its colour, everything else grey and faint.
            bool litBackground = StageColours.BackgroundHighlightedIn(current);
            // The reconstructed hits that stand for the background alone, known wherever it is left out or highlighted, the
            // stages told apart by colour or not.
            RecoQuality known = quality ?? (StageColours.HasBackground(current) && (litBackground || !StageColours.ShowBackground) ? RecoQuality.Of(current) : null);
            // The segmented hits in the segmentation's colours, as chosen (StageColours.Segmentation): their collision's,
            // whether each was put in the right one (held against the true collisions), or kept and dropped; what was
            // rejected grey by collision, else smaller and fainter, under the rest. In both looks; a colour chosen for the
            // hits stays theirs.
            // Green, orange and red are then the judgement's own: the simulated hits keep the stage's colour, not their
            // collision's.
            SegmentationColouring? colouring = verdict != null && !ownColour ? StageColours.SegmentationOf(current, lit) : null;
            SegmentationQuality segmented = colouring == SegmentationColouring.RightOrWrong ? SegmentationQuality.Of(current) : null;
            segmentationJudgeable = verdict != null && !ownColour && StageColours.CanJudgeSegmentation(current);
            segmentationJudged = segmented != null;
            // What was simulated in the one colour of its stage: in the plain look where the reconstruction is held against
            // it; and while the segmentation's judgement is drawn (in the outreach look a quiet grey, below). Green, orange and red are then the
            // judgement's alone: the outreach look's own hit colour, a green, was read as the right collision's (1,827
            // simulated hits of a frame, its barrel calorimeter's steps among them, taken for hits judged right).
            bool keySimulation = byQuantity == null && ((StageColours.KeySimulation(quality) && plainColours && colourBy == HitColour.Particle) || segmented != null);
            // In the outreach look, whose own hit colour is a green, what was simulated is a quiet grey wherever something is
            // judged (the reconstruction held against the simulation, or a segmentation's judgement drawn): the look's green
            // read as the reconstruction's good one, and only what is judged is in green, orange or red.
            bool greySimulation = !plainColours && byQuantity == null && (segmented != null || (quality != null && quality.Compared));
            // The Filtering's cursors (FrameOverlay): another candidate's hits, or what is not of the collision lit, grey; in a
            // frame overlay with no candidate lit, each candidate's reconstructed hits in its colour.
            CandidateLight light = CandidateLight.For(current);
            // The collections the experiment says are steps of the reconstruction on its way (roles, above): neither the
            // simulation nor what was made of it, grey and faint under any highlight, never lit as its stage; quiet
            // otherwise, under the rest.
            for (int i = 0; i < table.Count; i++)
            {
                int particle = table.Particle[i];
                bool owned = particle >= 0 && particle < particles.Count;
                int collection = table.Collection[i];
                if (collection >= 0 && collection < skipped.Length && skipped[collection]) continue;
                if (filtering && !filter.PassesHit(current, i))
                {
                    Filtered++;
                    continue;
                }
                Color colour;
                switch (colourBy)
                {
                    case HitColour.Collection:
                        colour = CollectionColour(table.Collection[i], current.Collections.Count);
                        break;
                    case HitColour.Energy:
                        colour = RootPalette.Sample(most > 0 ? (float)(table.Energy[i] / most) : 0f);
                        break;
                    default:
                        colour = owned ? look.ColourOf(current, particle, look.Resolve(current, particle), byQuantity, colourLow, colourHigh) : look.Default.Colour;
                        break;
                }
                if (ColourOverride.a > 0) colour = ColourOverride;
                Stage stage = table.Stage[i];
                bool reconstructed = stage == Stage.Reconstruction;
                // the collision a reconstructed hit was put in (rejected: 0), or a simulated one's in the ground truth; -1 none
                int slot = reconstructed ? (verdict != null ? verdict.SlotOf(current, i) : -1)
                    : truth != null ? truth.SlotOfHit(current, i) : -1;
                // Drawn in the segmentation's colours: a reconstructed hit it holds; and, held against the truth, one it does
                // not hold where nothing else judges it (no simulated hits to hold it against): not judged, rather than in the
                // reconstruction's plain colour, which is the right collision's green.
                bool bySegmentation = colouring != null && reconstructed && (slot >= 0 || (segmented != null && segmented.NotScoredNotJudged));
                Segmented judgement = segmented != null && bySegmentation ? segmented.OfHit(i) : Segmented.Unknown;
                bool judged = segmented != null && bySegmentation;
                bool missed = false, background = false;
                Reconstructed made = Reconstructed.Unknown;
                if (quality != null)
                {
                    made = quality.OfHit(i);
                    // a colour of the legend switched off: what was reconstructed that well, or what was missed
                    // (a hit drawn by its collision's judgement: by the colour it is drawn in, that judgement's)
                    if (judged && !StageColours.Shows(judgement)) continue;
                    if (!judged && reconstructed && quality.HitsCompared && !StageColours.Shows(made)) continue;
                    if (!StageColours.ShowMissed && quality.HitMissed(i)) continue;
                    // a simulated hit of what was merged into the event from another source (background)
                    background = owned && !reconstructed && particles.IsBackground(particle);
                    if (background && !StageColours.ShowBackground) continue;
                    if (!ownColour) colour = StageColours.Over(colour, stage, made, quality.HasSimulation && byQuantity == null, quality.HitsCompared, background, keySimulation);
                    // (the simulation's blue as its chip shows it in the outreach look too, whose marks' colours the shader
                    // takes as they are)
                    if (keySimulation && !plainColours && !ownColour && stage == Stage.Simulation && !background) colour = StageColours.FromSRGB(colour);
                    if (greySimulation && !ownColour && stage == Stage.Simulation && !background)
                    {
                        Color grey = StageColours.FromSRGB(StageColours.SimulatedJudged);
                        colour = new Color(grey.r, grey.g, grey.b, colour.a);
                    }
                    missed = quality.HitMissed(i); // simulated, and nothing reconstructed stands for it: a ring
                }
                else
                {
                    background = owned && !reconstructed && particles.IsBackground(particle);
                    // the background left out with the stages not told apart too: a simulated hit of it, a reconstructed one of it
                    // alone (one drawn by its collision's judgement goes with that, as above)
                    if (!StageColours.ShowBackground && (background || (!judged && reconstructed && known != null && known.OfHit(i) == Reconstructed.Background))) continue;
                }
                // of the background: a simulated hit of what was merged into the event, a reconstructed one that stands for it alone
                bool ofBackground = background || (reconstructed && known != null && known.OfHit(i) == Reconstructed.Background);
                // The collision before how well the hit was reconstructed. Of the ground truth's, for a simulated hit: in the
                // outreach look each; in the plain look only a hit of a collision (what is of none — the background, the
                // unknown — keeps its sand or its stage's colour), only in an event of several. Not while the segmentation
                // is judged, in either look: a collision's orange is the shared hits' too.
                if (bySegmentation) colour = SegmentedColour(colouring.Value, slot, judgement);
                else if (!reconstructed && slot >= 0 && !ownColour && segmented == null && (lookOn || (slot > 0 && truthSlots)))
                    colour = SlotColour(slot);
                // What the reconstruction missed: a ring in its own magenta, in either look (the outreach look's marks take
                // their colour as it is given, so it is decoded there as its chip shows it), its opacity kept; the user's own
                // colour for hits kept. Not the wrong's red: the opposite fault.
                if (missed && !ownColour)
                {
                    Color magenta = plainColours ? StageColours.Missed : StageColours.FromSRGB(StageColours.Missed);
                    colour = new Color(magenta.r, magenta.g, magenta.b, colour.a);
                }
                // What the segmentation rightly rejected (noise: of no collision, judged right): grey and faint, highlight or
                // none, never in the right collision's green, which is the reconstruction's colour too.
                bool rightlyRejected = judged && colouring == SegmentationColouring.RightOrWrong && slot == 0 && judgement == Segmented.Right;
                // Under the highlight, grey and faint: another stage, the background, the detector's noise, what is
                // neither scored nor judged — what the segmentation did not score, what nothing could judge — and a step of
                // the reconstruction switched on.
                bool step = collection >= 0 && collection < roles.Count && roles[collection] == CollectionRole.Step;
                bool faint = rightlyRejected || (lit.Any && (lit.Greys(stage) || background || step
                    || (reconstructed && quality != null && (made == Reconstructed.Background || made == Reconstructed.Noise))
                    || (reconstructed && colouring != null && slot < 0)
                    || (judged && judgement == Segmented.Unknown)
                    || (reconstructed && !bySegmentation && quality != null && quality.HitsCompared && made == Reconstructed.Unknown)))
                    || (litBackground && (!ofBackground || step)) // the background highlighted: all that is not of it
                    || (light.Active && light.Greys(ItemKind.Hit, i)); // another candidate's, or not of the collision lit
                // a frame overlay's reconstructed hit in its candidate's colour, over the segmentation's and the quality's
                Color own = default;
                bool painted = !faint && !ownColour && light.Active && light.Paints(ItemKind.Hit, i, stage, out own);
                if (painted) colour = new Color(own.r, own.g, own.b, colour.a);
                // the detector's own noise, a step of the reconstruction switched on, and what the segmentation rejected (or
                // did not score, where it is judged) while its judgement or its filtering is drawn: there, and out of the way of
                // what it kept (by collision, what it rejected is plain grey). In both looks: one size rule for every hit.
                bool quiet = !faint && !painted
                             && (step || (reconstructed
                                 && (bySegmentation ? slot <= 0 && colouring != SegmentationColouring.Collisions
                                     : quality != null && slot < 0 && made == Reconstructed.Noise)));
                if (faint) colour = StageColours.Faded(colour);
                // the background highlighted, what is of it in its colour (a colour chosen for the hits stays theirs)
                else if (litBackground && !ownColour) colour = StageColours.AsBackground(colour);
                int inPart = placing ? ExplodedPlaces.PartOfHit(current, detector, i) : -1;
                bool inNoPart = placing && inPart < 0;
                if (placing && inPart >= 0 && inPart < partCount && !measures[inPart])
                {
                    InPassive++;
                    if (!EventDrawing.PassiveMaterial) continue; // counted, not drawn
                }
                if (inNoPart && !EventDrawing.OutsideDetector)
                {
                    InNoPart++; // counted, not drawn
                    continue;
                }
                if (inNoPart)
                {
                    colour = new Color(NoPartGrey.r, NoPartGrey.g, NoPartGrey.b, colour.a * NoPartGrey.a);
                    InNoPart++;
                }
                // what the legend and the caption's key may name: the colours drawn
                if (faint)
                {
                    Drew.Faint++;
                    if (reconstructed && colouring != null && slot < 0) Drew.NotScored++;
                }
                else if (bySegmentation && !painted) Drew.AddSegmented(colouring.Value, slot, judgement);
                float mark = size;
                if (quiet)
                {
                    mark *= NoiseSize;
                    colour.a *= NoiseOpacity;
                }
                else if (faint) mark *= NoiseSize; // (its opacity is the faint grey's already)
                if (picked >= 0)
                {
                    if (particle == picked) mark = size * PickedSize;
                    else colour.a *= 0.3f;
                }
                // With the part it lies in, if the detector is taken apart (ExplodedPlaces).
                Vector3 p = DetectorFrame.Point(displaced ? ExplodedPlaces.Hit(current, detector, i) : table.Position[i]);
                int first = positions.Count;
                for (int corner = 0; corner < 4; corner++)
                {
                    positions.Add(p);
                    corners.Add(new Vector2((corner & 1) == 0 ? -1f : 1f, corner < 2 ? -1f : 1f));
                    when.Add(new Vector2((float)table.Time[i], missed ? -mark : mark)); // a size below zero: drawn open
                    colours.Add(colour);
                }
                List<int> into = faint ? faintIndices : quiet ? quietIndices : indices;
                into.Add(first); into.Add(first + 1); into.Add(first + 2);
                into.Add(first + 1); into.Add(first + 3); into.Add(first + 2);
                times.Add(table.Time[i]);
                Hits++;
            }
            times.Sort();
            EventPlayer.Drawn(this, current, times); // what is drawn paces the skipping of quiet time

            mesh.Clear();
            builtSize = size; // the size the marks' sizes (uv1.y) are multiples of
            mesh.SetVertices(positions);
            mesh.SetUVs(0, corners);
            mesh.SetUVs(1, when);
            mesh.SetColors(colours);
            // the faint first, then the quiet, then the rest: each drawn over what is less
            if (faintIndices.Count > 0 || quietIndices.Count > 0)
            {
                faintIndices.AddRange(quietIndices);
                faintIndices.AddRange(indices);
                indices = faintIndices;
            }
            mesh.SetTriangles(indices, 0, true);
            // A mark has no size until the shader gives it one: room for one at the edge of the view (FitBounds).
            placed = mesh.bounds;
            FitBounds();
            ApplyClock();
        }
    }
}
