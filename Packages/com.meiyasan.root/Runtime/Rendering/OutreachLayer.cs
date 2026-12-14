using System;
using System.Collections.Generic;
using RootView.Physics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RootView.Rendering
{
    /// <summary>
    /// Energy, drawn as public event displays draw it: what the calorimeters measured as towers
    /// standing out of them, and the jets as cones from the vertex. Part of the outreach look
    /// (<see cref="OutreachDisplay"/>); a sink of the queue like the track and hit layers, and timed
    /// like them — a tower appears when its first deposit is made, a cone grows out at the speed of
    /// light.
    ///
    /// Towers: the hits of the calorimeters (collections whose name contains one of
    /// <see cref="Calorimeters"/>) summed in cells of pseudorapidity and azimuth, each cell a box at
    /// its energy-weighted place, pointing away from the vertex, as long as its energy says — a simulated
    /// hit's energy over its collection's sampling fraction (<see cref="CollectionRoles.SamplingFraction"/>),
    /// so that a shower's simulated and reconstructed towers compare; never of a step of the
    /// reconstruction or of a repeat of another collection. A simulated hit read out in a cell coarser than itself
    /// (<see cref="CollectionRoles.ReadoutMask"/>: a fibre read at its two ends, which do not say where along it the light
    /// was made) stands where the reconstruction placed its readout cell's hit, where it made one, so that the two towers
    /// of a shower share their cells. With the stages told apart by colour, a tower
    /// is in the legend's colours, darker (<see cref="StageColours.TowerShade"/>): its hits split by how
    /// they are drawn (a reconstructed hit's judgement, a segmentation's colours, the simulation's), the
    /// pieces end to end in the legend's order, each as long as its share; where a lit tower stands in a reference (the
    /// other stage's tower of its cell, drawn under it: grey, or the simulation's with nothing highlighted), the reference a
    /// little wider and the lit one's colour see-through enough over a solid detector to show where the reference ends
    /// (<see cref="SeeThroughOpacity"/>). Jets:
    /// <see cref="ConeJets"/> on the final state of the stage shown — a picture, not an analysis.
    /// Both follow the stage highlighted (<see cref="StageColours.Highlight"/>) and a segmentation's colours
    /// as the hits do. And a light where the collision happens (<see cref="Light"/>).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class OutreachLayer : MonoBehaviour, IEventSink
    {
        private const string DrawnName = "Outreach (generated)";
        private static readonly int ClockId = Shader.PropertyToID("_RVClock"), SeeThroughId = Shader.PropertyToID("_RVSeeThroughOpacity");

        /// <summary>
        /// The towers' colour while the stages are not told apart by colour (<see cref="StageColours.On"/> off); with them, a
        /// tower is in the legend's colours. Its opacity is every tower's.
        /// </summary>
        public Color TowerColour = new Color(0.25f, 0.66f, 1f, 0.9f);
        public Color JetColour = new Color(1f, 0.55f, 0.1f, 0.55f);
        /// <summary>Metres of tower per GeV in it.</summary>
        public float TowerMetresPerGeV = 1.5f;

        /// <summary>
        /// Whether a point (detector frame, cm) lies in a calorimeter, as the detector's description
        /// classifies its parts; null when nothing classifies them. Set by the editor. With it, a tower
        /// ends where it leaves the calorimeter it starts in, so that none stands where there is no
        /// calorimeter (a 3 GeV tower at 1.5 m/GeV otherwise runs 4.5 m along the beamline).
        /// </summary>
        public static System.Func<Vec3, int> CalorimeterAt;

        /// <summary>Towers kept inside their calorimeter (when <see cref="CalorimeterAt"/> can say where that is).</summary>
        public bool TowersInside = true;
        /// <summary>A cell with less than this, GeV, is not drawn (a simulated hit counted over its sampling fraction).</summary>
        public float TowerMinimumGeV = 0.02f;

        /// <summary>
        /// How much wider than a tower a reference is drawn where a lit tower stands in it (1.25: as wide as its cell, where a
        /// tower is 0.8 of it). A reference: a tower of one stage drawn under the rest (grey and faint under the highlight; with
        /// nothing highlighted and the stages told apart by colour, the simulation's), and a lit one of the other stage at the
        /// same place, in the same cell of pseudorapidity and azimuth and along the same stretch out from the vertex: the
        /// simulation's tower of a shower and the reconstruction's. The lit one stands inside it, drawn over it, and both are
        /// seen. A reference with nothing standing in it, and a grey tower of the lit one's own stage (another collection's
        /// background, say), are as wide as any tower.
        /// </summary>
        public const float UnderWidth = 1.25f;

        /// <summary>
        /// How opaque a piece of a tower in a judgement's colour (the reconstruction's good, ambiguous, wrong, not judged,
        /// noise, background, where its hits are held against the simulation; a segmentation's right or wrong collision), or,
        /// with the stages told apart by colour, any lit piece of a tower standing in a reference (<see cref="UnderWidth"/>:
        /// the other stage's tower of its cell, grey, or with nothing highlighted the simulation's), stays while the detector is
        /// drawn solid (its Opacity above its half; fully at 1), where every other tower is drawn solid, in the colour it has
        /// seen over black. Below 1, what is behind such a piece shows through it — the reference's end among it, where the
        /// reference was meant to stop — while its colour stays as strong as the rest's (the legend's, darker:
        /// <see cref="StageColours.TowerShade"/>): the same over black, with the rest of what is behind it laid under. 0.7:
        /// about the opacity a tower facing the viewer has anyway with the detector see-through (<see cref="TowerColour"/>'s
        /// 0.9 at three quarters), so such a piece looks alike whatever the detector's opacity; 30 % of what is behind it
        /// shows, enough to see the reference's end through green, orange or red. 1: as solid as the rest. The Outreach shader
        /// reads it (_RVSeeThroughOpacity) as the towers are drawn: changed in the Inspector, they take it at once. The grey,
        /// the references themselves, the reconstruction's plain colour where nothing judges it, the look's own colour (the
        /// stages not told apart) and the jets stay as solid as the detector.
        /// </summary>
        [Tooltip("How opaque a tower piece in a judgement's colour (green, orange, red…), or a lit one standing in a reference (the other stage's tower of its cell: grey, or with nothing highlighted the simulation's), stays with the detector solid: below 1, what is behind it (the reference's end) shows through, its colour as strong as the rest's. 0.7: about what a tower has with the detector see-through. 1: solid. The grey, the look's own colour and the jets stay solid.")]
        [Range(0f, 1f)]
        public float SeeThroughOpacity = 0.7f;
        /// <summary>Cells in pseudorapidity and azimuth.</summary>
        public float CellEta = 0.1f;
        public int CellsPhi = 64;
        /// <summary>
        /// Which collections are a calorimeter's is read off the detector where it can be: a collection
        /// whose hits lie in a part the detector's description calls a calorimeter (<see cref="CalorimeterAt"/>).
        /// Without a description, or for a collection whose hits lie in no part, a collection is a
        /// calorimeter's if its name contains one of these (case ignored) — the user's own list.
        /// </summary>
        public string[] Calorimeters = { "cal", "zdc" };

        private static readonly List<OutreachLayer> active = new List<OutreachLayer>();

        /// <summary>The layers enabled now.</summary>
        public static IReadOnlyList<OutreachLayer> All => active;

        /// <summary>How each collection of the event shown was decided, for a panel: "place", "name" or "no".</summary>
        public IReadOnlyList<string> CalorimeterDecisions => calorimeterDecisions;
        private string[] calorimeterDecisions = new string[0];

        public bool ShowTowers = true, ShowJets = true;

        /// <summary>
        /// The light where the collision happens: 0 none, 1 the strongest — brighter and larger with it. It lights when
        /// the clock reaches the collision, with a flash that settles in about <see cref="FlashSeconds"/>, and stays lit
        /// after, as a steady glow of this strength. Placed by <see cref="LightAt"/>, at the interaction point by default.
        /// </summary>
        public float Light = DefaultLight;

        /// <summary>The light's strength unless one is chosen: clearly seen, with room above it.</summary>
        public const float DefaultLight = 0.6f;

        /// <summary>The light's colour about its white core.</summary>
        public Color LightColour = new Color(1f, 0.9f, 0.6f, 1f);

        /// <summary>About how long the flash over the steady glow lasts as the event plays, seconds (at the pace it is played).</summary>
        public float FlashSeconds = 0.5f;

        /// <summary>The light's diameter on screen at the least strength and at the most, pixels (its white core an eighth of it).</summary>
        public const float LeastLightPixels = 40f, MostLightPixels = 280f;

        /// <summary>The light's diameter on screen for a strength, pixels: from <see cref="LeastLightPixels"/> to <see cref="MostLightPixels"/>.</summary>
        public static float LightPixels(float light) => Mathf.Lerp(LeastLightPixels, MostLightPixels, Mathf.Clamp01(light));

        /// <summary>Where the light stands and when it lights: a point (detector frame, cm) and a time (ns).</summary>
        public readonly struct LightPlace
        {
            /// <summary>Where it stands: a point of the detector's frame, cm.</summary>
            public readonly Vec3 Point;
            /// <summary>When it lights, ns of the event.</summary>
            public readonly double Time;

            /// <summary>A light at a point (cm), lit at a time (ns).</summary>
            public LightPlace(Vec3 point, double time)
            {
                Point = point;
                Time = time;
            }
        }

        /// <summary>
        /// Where the light of an event stands, and when it lights, when something chooses (a collision picked among the
        /// several of a time frame, say); null, or null for an event: <see cref="DefaultLightPlace"/>. Call
        /// <see cref="RebuildLights"/> after changing what it says (the light alone is drawn again).
        /// </summary>
        public static Func<Physics.Event, LightPlace?> LightAt;

        /// <summary>Every enabled layer's light drawn again, alone: after what <see cref="LightAt"/> says has changed.</summary>
        public static void RebuildLights()
        {
            foreach (OutreachLayer layer in active)
                if (layer != null) layer.RebuildLight();
        }

        /// <summary>The light drawn again, alone, the towers and cones as they are: after <see cref="Light"/> or its place changed.</summary>
        public void RebuildLight() => BuildVertex();

        /// <summary>
        /// The light's place unless <see cref="LightAt"/> says otherwise: with one of a frame's collisions chosen
        /// (<see cref="EventFilter.ChosenCollision"/>), its vertex at its time; else the interaction point
        /// (<see cref="InteractionPoint.TryFind"/>, the candidate's collision of a frame of several) at the collision's time
        /// (<see cref="EventFilter.ImpactTime"/>). A collision chosen whose vertex is not known lights at the interaction
        /// point at its own time. False if there is none.
        /// </summary>
        public static bool DefaultLightPlace(Physics.Event e, out LightPlace place)
        {
            place = default;
            if (e == null) return false;
            FrameCollisions.Collision chosen = EventFilter.Current.ChosenCollision(e);
            if (chosen != null && chosen.HasVertex)
            {
                place = new LightPlace(chosen.Vertex, chosen.Time);
                return true;
            }
            if (!InteractionPoint.TryFind(e, out Vec3 point)) return false;
            place = new LightPlace(point, chosen != null ? chosen.Time : EventFilter.ImpactTime(e));
            return true;
        }

        /// <summary>The light's place for an event: what <see cref="LightAt"/> says, else <see cref="DefaultLightPlace"/>. False if there is none.</summary>
        public static bool LightPlaceOf(Physics.Event e, out LightPlace place)
        {
            LightPlace? chosen = LightAt != null && e != null ? LightAt(e) : null;
            if (chosen.HasValue)
            {
                place = chosen.Value;
                return true;
            }
            return DefaultLightPlace(e, out place);
        }

        /// <summary>Whether the light is drawn for the event shown.</summary>
        public bool LightShown { get; private set; }
        /// <summary>Where and when the light of the event shown stands (meaningful while <see cref="LightShown"/>).</summary>
        public LightPlace LightShownAt { get; private set; }

        private static readonly int GlowFadeId = Shader.PropertyToID("_RVGlowFade"), GlowLightId = Shader.PropertyToID("_RVGlowLight");

        // The flash's fading in nanoseconds of the event: the seconds asked for at the pace the event is
        // played (a nanosecond is a tenth of a second at the slow-down set first), within a quarter of it.
        // (The hits' flare is timed the same way: EventPlayer.NsPerSecondOf.)
        private float FadeNs
        {
            get
            {
                double span = current.TimeMax - current.TimeMin;
                double fade = FlashSeconds / 2.0 * EventPlayer.NsPerSecondOf(current); // settled by about twice its fade
                if (span > 0) fade = System.Math.Min(fade, 0.25 * span);
                return (float)System.Math.Max(0.05, fade);
            }
        }
        public float JetRadius = 0.7f, JetMinimumGeV = 2f;
        /// <summary>The narrowest cone drawn (radians, about 1°): a jet of one particle would be a line.</summary>
        public const float NarrowestJet = 0.02f;
        public bool JetsWithLeptons;
        /// <summary>The fewest particles a jet is drawn for.</summary>
        public int JetLeastParticles = 2;
        /// <summary>GeV; above 0 a jet's size is ρ / pT (between 0.1 and <see cref="JetRadius"/>), else <see cref="JetRadius"/> for all.</summary>
        public float JetRho;
        /// <summary>Metres of cone per GeV of jet, and the shortest and longest cone.</summary>
        public float JetMetresPerGeV = 0.35f, JetShortest = 0.8f, JetLongest = 6f;

        /// <summary>What was drawn for the event shown: towers (one for each cell, of one or more colours, <see cref="TowerRecords"/>) and cones.</summary>
        public int Towers { get; private set; }
        public int Jets { get; private set; }

        /// <summary>The towers of the event shown by colour: what the legend and the caption's key name.</summary>
        public ColoursDrawn Drew { get; } = new ColoursDrawn();

        // Whether the detector was taken apart when the towers and cones were built; when that changes they are built again.
        private bool builtExploded;

        private void Update()
        {
            DetectorView view = GetComponent<DetectorView>();
            if ((view != null && view.Exploded) != builtExploded) Rebuild();
        }
        public double TowerGeV { get; private set; }

        private Physics.Event current = Physics.Event.Empty;
        private double clock;
        private GameObject drawn;
        private Mesh mesh;
        private Material material;
        private GameObject vertexDrawn;
        private Mesh vertexMesh;
        private Material vertexMaterial;
        private const string VertexName = "Vertex point (generated)";

        private void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
            EventQueue.Register(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
            Drew.Clear(null);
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
            if (material != null) material.SetFloat(ClockId, (float)clock);
            if (vertexMaterial != null)
            {
                vertexMaterial.SetFloat(ClockId, (float)clock);
                vertexMaterial.SetFloat(GlowFadeId, FadeNs);
                vertexMaterial.SetFloat(GlowLightId, Mathf.Clamp01(Light));
            }
        }

        public void OnStyleChanged() => Rebuild();

        // A value changed in the Inspector: the see-through kept over a solid detector, which the material holds, taken at once.
        private void OnValidate()
        {
            if (material != null) material.SetFloat(SeeThroughId, Mathf.Clamp01(SeeThroughOpacity));
        }

        public void Clear()
        {
            current = Physics.Event.Empty;
            Rebuild();
        }

        private void Discard()
        {
            if (mesh != null) DestroyGenerated(mesh);
            if (material != null) DestroyGenerated(material);
            if (drawn != null) DestroyGenerated(drawn);
            mesh = null;
            material = null;
            drawn = null;
            if (vertexMesh != null) DestroyGenerated(vertexMesh);
            if (vertexMaterial != null) DestroyGenerated(vertexMaterial);
            if (vertexDrawn != null) DestroyGenerated(vertexDrawn);
            vertexMesh = null;
            vertexMaterial = null;
            vertexDrawn = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
                if (transform.GetChild(i).name == DrawnName || transform.GetChild(i).name == VertexName) DestroyGenerated(transform.GetChild(i).gameObject);
        }

        private static void DestroyGenerated(UnityEngine.Object target)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else DestroyImmediate(target);
        }

        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Color> colours = new List<Color>();
        private readonly List<Vector2> when = new List<Vector2>();
        // whether each corner keeps some see-through while the detector is solid (Outreach.shader's uv2.x: 1, as much as
        // SeeThroughOpacity leaves; 0, as solid as the detector)
        private readonly List<Vector2> seeThrough = new List<Vector2>();
        private readonly List<int> indices = new List<int>();

        /// <summary>Builds the towers and cones of the event shown.</summary>
        public void Rebuild()
        {
            Towers = Jets = 0;
            TowerGeV = 0;
            Drew.Clear(current);
            TowerRecords.Clear();
            ConeRecords.Clear();
            positions.Clear();
            normals.Clear();
            colours.Clear();
            when.Clear();
            seeThrough.Clear();
            indices.Clear();
            // Towers and cones point from the vertex through the detector as it is assembled: taken
            // apart, they would point at nothing. They stand down until it is put back together.
            DetectorView view = GetComponent<DetectorView>();
            builtExploded = view != null && view.Exploded;
            if (!builtExploded)
            {
                // what the highlight leaves grey first, under the rest: the jets if they are faint, then the towers drawn under
                // (and the grey of the others), then the quiet pieces and the others, then the jets. The order is what sets
                // what is over what: the shader writes no depth (ZWrite Off), so a box drawn later is laid over one drawn
                // before wherever both are, whichever stands in front. Drawn before the lit tower standing in it, a reference
                // stays under it, seen where it sticks out and, through the lit one's colour (SeeThroughOpacity), where it
                // ends; drawn after the faint cones, it is not hidden by one (a jet's cone lies over its own towers, and over
                // a solid detector a faint cone is as solid as the rest).
                List<Stack> stacks = ShowTowers ? TowerCells() : new List<Stack>();
                PlaceTowers(stacks);
                bool faintJets = JetsFaint();
                if (ShowJets && faintJets) BuildJets(true);
                BuildTowers(stacks, under: true);
                BuildTowers(stacks, under: false);
                if (ShowJets && !faintJets) BuildJets(false);
            }
            // when towers and cones appear paces the skipping of quiet time, as the hits and tracks do
            var appear = new List<double>(TowerRecords.Count + ConeRecords.Count);
            foreach (TowerRecord tower in TowerRecords) appear.Add(tower.Time);
            foreach (ConeRecord cone in ConeRecords) appear.Add(cone.Jet.Time);
            EventPlayer.Drawn(this, current, appear);
            BuildVertex();
            if (positions.Count == 0)
            {
                if (drawn != null) drawn.SetActive(false);
                return;
            }
            Shader shader = Resources.Load<Shader>("RootView/Outreach");
            if (shader == null) return;
            if (drawn == null)
            {
                drawn = new GameObject(DrawnName) { hideFlags = HideFlags.DontSave | HideFlags.HideInHierarchy };
                drawn.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Outreach", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                material = new Material(shader) { name = "Outreach", hideFlags = HideFlags.DontSave };
                drawn.AddComponent<MeshFilter>().sharedMesh = mesh;
                var meshRenderer = drawn.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }
            drawn.SetActive(true);
            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetUVs(1, when);
            mesh.SetUVs(2, seeThrough);
            mesh.SetTriangles(indices, 0, true);
            material.SetFloat(ClockId, (float)clock);
            material.SetFloat(SeeThroughId, Mathf.Clamp01(SeeThroughOpacity));
        }

        // The light where the collision happens: one quad the shader turns to face the view and sizes in pixels. Not a
        // Unity light and nothing with an icon: a light would draw its bulb over the point in the Scene view.
        private void BuildVertex()
        {
            LightShown = false;
            LightShownAt = default;
            float light = Mathf.Clamp01(Light);
            if (light <= 0f || builtExploded || !LightPlaceOf(current, out LightPlace place))
            {
                if (vertexDrawn != null) vertexDrawn.SetActive(false);
                return;
            }
            LightShown = true;
            LightShownAt = place;
            Shader shader = Resources.Load<Shader>("RootView/VertexGlow");
            if (shader == null) return;
            if (vertexDrawn == null)
            {
                vertexDrawn = new GameObject(VertexName) { hideFlags = HideFlags.DontSave | HideFlags.HideInHierarchy };
                vertexDrawn.transform.SetParent(transform, false);
                vertexMesh = new Mesh { name = "Vertex point", hideFlags = HideFlags.DontSave };
                vertexMaterial = new Material(shader) { name = "Vertex point", hideFlags = HideFlags.DontSave };
                vertexDrawn.AddComponent<MeshFilter>().sharedMesh = vertexMesh;
                var meshRenderer = vertexDrawn.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = vertexMaterial;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }
            vertexDrawn.SetActive(true);
            Vector3 at = DetectorFrame.Point(place.Point);
            float time = (float)place.Time;
            // its size on screen with its strength; how bright it is, the shader's (_RVGlowLight)
            float pixels = LightPixels(light);
            vertexMesh.Clear();
            vertexMesh.SetVertices(new List<Vector3> { at, at, at, at });
            vertexMesh.SetUVs(0, new List<Vector2> { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) });
            vertexMesh.SetUVs(1, new List<Vector2> { new Vector2(time, pixels), new Vector2(time, pixels), new Vector2(time, pixels), new Vector2(time, pixels) });
            vertexMesh.SetColors(new List<Color> { LightColour, LightColour, LightColour, LightColour });
            vertexMesh.SetTriangles(new[] { 0, 1, 2, 1, 3, 2 }, 0, true);
            // the quad has no size until the shader gives it one: a box with some room, so that it is not culled
            Bounds local = vertexMesh.bounds;
            local.Expand(0.5f);
            vertexMesh.bounds = local;
            vertexMaterial.SetFloat(ClockId, (float)clock);
            vertexMaterial.SetFloat(GlowFadeId, FadeNs);
            vertexMaterial.SetFloat(GlowLightId, light);
        }

        private bool NamedCalorimeter(string collection)
        {
            if (string.IsNullOrEmpty(collection)) return false;
            foreach (string part in Calorimeters)
                if (!string.IsNullOrEmpty(part) && collection.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // Which of the event's collections are a calorimeter's: by where their hits lie when the
        // description can say (up to 64 hits of each, evenly spaced: a calorimeter's if at least half
        // of those in any part are in a calorimeter), by name otherwise.
        // The decision kept with the event (with what it was decided by: the detector's lookups and the
        // names), so that showing an event again, or one prepared ahead of time, costs nothing. Each hit
        // asked is a walk down the detector's volumes (some 30 µs in the editor; 2,800 of them, 90 ms, for
        // an event of 36,000 hits in 44 collections): prepared ahead of time, a few at each editor tick, the
        // decision is made in slices, where it was left off, and comes out the same.
        private sealed class CalorimeterChoice
        {
            public bool[] Result;
            public string[] Decisions;
            public object By;
            // While it is being decided: each collection's hits, the collection and the hit asked next, and the
            // counts of the collection asked so far.
            public bool Done;
            public List<int>[] ByCollection;
            public int Collection, Next, InPart, InCalorimeter;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, CalorimeterChoice> calorimeterChoices = new System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, CalorimeterChoice>();

        // What a kept decision depends on: the lookups and the names.
        private object ChoiceKey() => (CalorimeterAt, PartAt, string.Join(",", Calorimeters ?? new string[0]));

        /// <summary>True if which of an event's collections are a calorimeter's is already known (showing its towers will not wait for that).</summary>
        public bool IsPrepared(Physics.Event e) => e != null && calorimeterChoices.TryGetValue(e, out CalorimeterChoice c) && c.Done && Equals(c.By, ChoiceKey());

        /// <summary>Works out ahead of time which of an event's collections are a calorimeter's.</summary>
        public void Prepare(Physics.Event e) => Prepare(e, double.MaxValue);

        /// <summary>
        /// Works out ahead of time which of an event's collections are a calorimeter's, for at most
        /// <paramref name="budgetMs"/> milliseconds; call again to go on from there. True once it is known.
        /// </summary>
        public bool Prepare(Physics.Event e, double budgetMs)
        {
            if (e == null) return true;
            CalorimeterChoice choice = ChoiceFor(e);
            return choice.Done || Decide(e, choice, budgetMs);
        }

        private bool[] CalorimeterCollections(Physics.Event e)
        {
            CalorimeterChoice choice = ChoiceFor(e);
            if (!choice.Done) Decide(e, choice, double.MaxValue);
            calorimeterDecisions = choice.Decisions;
            return choice.Result;
        }

        // The event's decision, made or begun with what decides it now; begun afresh if that has changed.
        private CalorimeterChoice ChoiceFor(Physics.Event e)
        {
            object key = ChoiceKey();
            if (calorimeterChoices.TryGetValue(e, out CalorimeterChoice kept))
            {
                if (Equals(kept.By, key)) return kept;
                calorimeterChoices.Remove(e);
            }
            int n = e.Collections.Count;
            var choice = new CalorimeterChoice { Result = new bool[n], Decisions = new string[n], By = key };
            calorimeterChoices.Add(e, choice);
            return choice;
        }

        // Goes on deciding where it was left off, collection by collection and hit by hit, until all are decided
        // (true) or the time is up (false).
        private bool Decide(Physics.Event e, CalorimeterChoice choice, double budgetMs)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool timed = budgetMs < double.MaxValue;
            int n = choice.Result.Length;
            HitTable hits = e.Hits;
            if (choice.ByCollection == null)
            {
                var byCollection = new List<int>[n];
                for (int i = 0; i < hits.Count; i++)
                {
                    int c = hits.Collection[i];
                    if (c < 0 || c >= n) continue;
                    (byCollection[c] ?? (byCollection[c] = new List<int>())).Add(i);
                }
                choice.ByCollection = byCollection;
            }
            Func<Vec3, int> calorimeterAt = CalorimeterAt, partAt = PartAt;
            const int sample = 64;
            for (; choice.Collection < n; choice.Collection++)
            {
                int c = choice.Collection;
                List<int> of = choice.ByCollection[c];
                bool decided = false;
                if (calorimeterAt != null && of != null && of.Count > 0)
                {
                    int step = Math.Max(1, of.Count / sample);
                    while (choice.Next < of.Count)
                    {
                        Vec3 at = hits.Position[of[choice.Next]];
                        if (calorimeterAt(at) >= 0) { choice.InCalorimeter++; choice.InPart++; }
                        else if (partAt == null || partAt(at) >= 0) choice.InPart++;
                        choice.Next += step;
                        if (timed && clock.Elapsed.TotalMilliseconds > budgetMs) return false; // on from the next hit at the next call
                    }
                    if (choice.InPart > 0)
                    {
                        choice.Result[c] = 2 * choice.InCalorimeter >= choice.InPart;
                        choice.Decisions[c] = choice.Result[c] ? "place" : "no";
                        decided = true;
                    }
                }
                if (!decided)
                {
                    choice.Result[c] = NamedCalorimeter(e.Collections[c]);
                    choice.Decisions[c] = choice.Result[c] ? "name" : "no";
                }
                choice.Next = choice.InPart = choice.InCalorimeter = 0;
            }
            choice.Done = true;
            choice.ByCollection = null; // not needed once decided
            return true;
        }

        /// <summary>Which part of the detector a point is in (or −1), when a detector can say; the editor sets it beside <see cref="CalorimeterAt"/>.</summary>
        public static Func<Vec3, int> PartAt;

        // One colour of a tower: the hits of one collection in one cell of pseudorapidity and azimuth that are drawn alike
        // (and were put in one collision), with their energy — a simulated hit's over its sampling fraction — and what they
        // deposited.
        private sealed class Piece
        {
            public double Energy, Deposited, Time;
            public int Slot, Paint;
            // how many of its hits stand where the reconstruction placed their readout cell (TowerCells)
            public int AtReadout;
            public readonly List<int> Hits = new List<int>();
            // how its hits are drawn, which they share: its colour, faint or quiet, what the legend counts it as, what it is called
            public Color Colour;
            public bool Faint, Quiet, NotScored, BySegmentation;
            // in a judgement's colour (OfAJudgement; the reconstruction's plain colour, where nothing judges its hits, is none)
            public bool Judgement;
            public Segmented Judged;
            public string Says;
        }

        // A cell of one collection — its η and φ — whose pieces stand end to end along one tower, in the legend's order: the
        // tower as long as the cell's energy, each colour as long as its share of it.
        private sealed class Stack
        {
            public int Collection;
            public long Eta, Phi;
            public bool Reconstructed;
            public double Energy, Fraction = 1;
            public Vec3 Weighted;
            public readonly List<Piece> Pieces = new List<Piece>();
            // drawn under the rest: grey under the highlight, or, with nothing highlighted, the simulation's in its colour
            public bool Under;
            // a reference a lit tower of the other stage stands in (drawn a little wider, UnderWidth), and a lit tower standing
            // in a reference (its lit pieces see-through over a solid detector with the stages told apart, SeeThroughOpacity):
            // found by PlaceTowers
            public bool Widened, InReference;
            // where it is drawn (PlaceTowers): from where, which way, how far out from the vertex (m), how wide and how long;
            // not placed, under the threshold
            public bool Placed;
            public Vector3 Start, Axis;
            public float Distance, Width, Length;
        }

        /// <summary>
        /// A tower as drawn, and what went into it: its cell, its collection, its hits. One colour of a tower: a cell's hits
        /// drawn in several colours make a tower of several pieces, end to end (<see cref="Pieces"/>), each a record of its own.
        /// </summary>
        public sealed class TowerRecord
        {
            /// <summary>Where it starts and the way it points, in the layer's own space; its width and length (m).</summary>
            public Vector3 Start, Axis;
            public float Width, Length;
            /// <summary>
            /// The energy it stands for, GeV: what its hits hold, a simulated hit's over its collection's sampling fraction
            /// (<see cref="SamplingFraction"/>); what sets its length, as its share of the tower's.
            /// </summary>
            public double Energy;
            /// <summary>
            /// When it appears, ns: the first deposit of its own hits. A piece appears with its hits, whether or not the pieces
            /// under it in its tower have (a time frame's noise, or another collision, in the same cell): the time is the hits'.
            /// </summary>
            public double Time;
            /// <summary>The energy its hits deposited, GeV: of simulated hits, what the calorimeter's sensitive share took of the shower.</summary>
            public double Deposited;
            /// <summary>The sampling fraction its energy is taken at (<see cref="Energy"/> is <see cref="Deposited"/> over it): 1 but for simulated hits of a collection the experiment gives one.</summary>
            public double SamplingFraction = 1;
            /// <summary>The cell: η from <see cref="EtaLow"/> to <see cref="EtaHigh"/>, φ (degrees) from <see cref="PhiLow"/> to <see cref="PhiHigh"/>.</summary>
            public double EtaLow, EtaHigh, PhiLow, PhiHigh;
            public int Collection;
            /// <summary>The collision its hits were put in by the event's reconstruction (3 the third and later), 0 rejected; -1 none (no segmentation, or hits it does not hold).</summary>
            public int Slot = -1;
            public List<int> Hits;
            /// <summary>
            /// The colour it is drawn in: the legend's, darker (<see cref="StageColours.Shaded"/>) — a reconstructed hit's
            /// judgement, a segmentation's (<see cref="HitLayer.SegmentedColour"/>), the simulation's, the background's — the
            /// towers' own with the stages not told apart by colour, or the highlight's grey.
            /// </summary>
            public Color Colour;
            /// <summary>Drawn grey and faint under the highlight (<see cref="StageColours.Faded"/>); or smaller in opacity, what a segmentation rejected.</summary>
            public bool Faint, Quiet;
            /// <summary>What its colour stands for, as the legend names it: "good", "ambiguous", "collision 1", "kept", "simulated", "grey"…</summary>
            public string Says = string.Empty;
            /// <summary>The energy of the whole tower it is a piece of: the cell's, GeV.</summary>
            public double TowerEnergy;
            /// <summary>How many pieces the tower it is one of has: 1, a tower of one colour. (Two pieces may share a colour: of two collisions, say.)</summary>
            public int Pieces = 1;
            /// <summary>
            /// Kept see-through while the detector is drawn solid (<see cref="SeeThroughOpacity"/>): a lit piece in a judgement's
            /// colour (not the reconstruction's plain colour, where nothing judges its hits), or, with the stages told apart by
            /// colour, a lit piece of a tower standing in a reference.
            /// </summary>
            public bool SeeThrough;
            /// <summary>
            /// How many of its hits stand where the reconstruction placed their readout cell, not where they were made: simulated
            /// hits read out in a cell coarser than themselves (<see cref="CollectionRoles.ReadoutMask"/>), placed at the
            /// reconstructed hit of that cell. 0 for the rest.
            /// </summary>
            public int AtReadout;
        }

        /// <summary>A cone as drawn, and the jet it stands for.</summary>
        public sealed class ConeRecord
        {
            public Vector3 Apex, Axis;
            public float Length, HalfAngle;
            public Jet Jet;
            /// <summary>Drawn grey and faint under the highlight: its jet is of another stage.</summary>
            public bool Faint;
        }

        /// <summary>The towers and cones of the event shown, as drawn (for picking and saying what is in them).</summary>
        public readonly List<TowerRecord> TowerRecords = new List<TowerRecord>();
        public readonly List<ConeRecord> ConeRecords = new List<ConeRecord>();
        /// <summary>The event the towers and cones were made from.</summary>
        public Physics.Event Shown => current;

        // where the towers of the event shown point from
        private Vec3 towerVertex;

        // The pieces' colours, by how their hits are drawn (a piece of each). The grey of the highlight (what was not scored
        // apart, for the legend), the towers' own colour (the stages not told apart), a collision's (rejected, 1, 2, 3 and
        // later), a judgement of the segmentation's (quiet apart), kept and dropped, a reconstructed hit's judgement (by
        // its Reconstructed), the simulation's, the background's, the generator's.
        private const int FaintPaint = 0, NotScoredPaint = 1, OwnPaint = 2, CollisionPaint = 3, JudgedPaint = 7, KeptPaint = 15, DroppedPaint = 16,
            QualityPaint = 17, SimulatedPaint = 23, BackgroundPaint = 24, GeneratedPaint = 25, MissedPaint = 26;

        // Where a piece of each paint stands in its tower, from the tower's foot: in the legend's order. A segmentation's
        // colours first (by collision 1, 2, 3, then rejected; right, shared, wrong, not judged, what it rejected after what
        // it kept; kept, dropped), then a judgement's or a stage's (good, ambiguous, wrong, not judged, noise, background),
        // then the grey, what was not scored last.
        private static int Rank(int paint)
        {
            if (paint == FaintPaint) return 40;
            if (paint == NotScoredPaint) return 41;
            if (paint >= CollisionPaint && paint < JudgedPaint) return paint == CollisionPaint ? 3 : paint - CollisionPaint - 1;
            if (paint >= JudgedPaint && paint < KeptPaint)
            {
                int judged = (paint - JudgedPaint) / 2, quiet = (paint - JudgedPaint) % 2;
                return 2 * (judged == (int)Segmented.Unknown ? 3 : judged - 1) + quiet;
            }
            if (paint == KeptPaint) return 0;
            if (paint == DroppedPaint) return 1;
            if (paint >= QualityPaint && paint < SimulatedPaint)
            {
                switch ((Reconstructed)(paint - QualityPaint))
                {
                    case Reconstructed.Good: return 20;
                    case Reconstructed.Ambiguous: return 21;
                    case Reconstructed.Wrong: return 22;
                    case Reconstructed.Noise: return 24;
                    case Reconstructed.Background: return 25;
                    default: return 23;
                }
            }
            if (paint == MissedPaint) return 26; // what the reconstruction missed, on top of what it found
            return paint == BackgroundPaint ? 25 : 20; // the simulation's, the generator's, the towers' own
        }

        // What a piece of a paint is called, as the legend names its colour; compared: the reconstruction's hits held against
        // simulated ones (what is not judged is said so, else it is the reconstruction's plain colour).
        private static string Says(int paint, bool compared)
        {
            if (paint == FaintPaint) return "grey";
            if (paint == NotScoredPaint) return "not scored";
            if (paint == OwnPaint) return "the towers' colour";
            if (paint >= CollisionPaint && paint < JudgedPaint) return paint == CollisionPaint ? "rejected" : "collision " + (paint - CollisionPaint);
            if (paint >= JudgedPaint && paint < KeptPaint)
            {
                var judged = (Segmented)((paint - JudgedPaint) / 2);
                string said = judged == Segmented.Right ? "right collision" : judged == Segmented.Shared ? "shared" : judged == Segmented.Wrong ? "wrong collision" : "collision not judged";
                return (paint - JudgedPaint) % 2 == 1 ? said + ", rejected" : said;
            }
            if (paint == KeptPaint) return "kept";
            if (paint == DroppedPaint) return "dropped";
            if (paint >= QualityPaint && paint < SimulatedPaint)
            {
                var quality = (Reconstructed)(paint - QualityPaint);
                return quality == Reconstructed.Unknown ? (compared ? "not judged" : "reconstructed") : quality.ToString().ToLowerInvariant();
            }
            return paint == BackgroundPaint ? "background" : paint == GeneratedPaint ? "generated" : paint == MissedPaint ? "missed" : "simulated";
        }

        // Whether a paint is a judgement's colour: a reconstructed hit's (good, ambiguous, wrong, not judged, noise,
        // background), or a segmentation's, of whether each hit was put in the right collision; compared: the reconstruction's
        // hits held against simulated ones (else what is not judged is the reconstruction's plain colour, no judgement's).
        private static bool OfAJudgement(int paint, bool compared) =>
            (paint >= QualityPaint && paint < SimulatedPaint && (compared || paint != QualityPaint + (int)Reconstructed.Unknown)) || (paint >= JudgedPaint && paint < KeptPaint);

        // A colour of the legend at the towers' opacity, darker (StageColours.Shaded).
        private Color TowerShaded(Color legend) => StageColours.Shaded(new Color(legend.r, legend.g, legend.b, TowerColour.a));

        // The cells of the calorimeters' hits the filter lets through (the stage shown, the collections on: a reconstructed
        // view's towers are the reconstructed hits', not the simulation's), each cell's hits split into the pieces of its
        // tower by how they are drawn, as the hit layer draws them (HitLayer.Rebuild): with the stages told apart, a
        // reconstructed hit by its judgement (RecoQuality), a simulated one in the simulation's colour, the background in its
        // own; else in the towers' own colour; a segmentation's colours, by the collision its hits were put in; grey and faint
        // under the highlight. A colour of the legend switched off leaves its hits out here too. A step of the reconstruction
        // or a repeat of another collection (CollectionRoles) makes no tower: none of photo-electrons counted, none drawn
        // twice. A simulated hit counts as its energy over its collection's sampling fraction, as the reconstruction
        // calibrates its own hits to the whole shower; one read out in a cell coarser than itself stands where the
        // reconstruction placed that cell's hit, where there is one (ReadoutPlaces).
        private List<Stack> TowerCells()
        {
            var made = new List<Stack>();
            HitTable hits = current.Hits;
            stagesToldApart = StageColours.On;
            if (hits.Count == 0) return made;
            towerVertex = InteractionPoint.TryFind(current, out Vec3 found) ? found : default;
            bool[] isCalorimeter = CalorimeterCollections(current);
            IReadOnlyList<CollectionRole> roles = CollectionRoles.In(current);
            var fractions = new double[isCalorimeter.Length]; // each collection's sampling fraction, asked once (0: not yet)
            var masks = new ulong[isCalorimeter.Length]; // each collection's readout cell's bits (every bit: its hits' own cells)
            Dictionary<ulong, int> readoutPlaces = ReadoutPlaces(current, isCalorimeter, roles, masks);
            ReadOnlySpan<ulong> cellIds = hits.CellId;
            EventFilter filter = EventFilter.Current;
            // the collisions the reconstruction separated its hits into, when its file says: a piece for each collision of a cell
            Verdict verdict = Verdict.Of(current);
            if (verdict != null && !verdict.HasSegmentation) verdict = null;
            LitStages lit = StageColours.LitIn(current, filter); // the stages lit, adding up: the others grey and faint
            SegmentationColouring? colouring = verdict != null ? StageColours.SegmentationOf(current, lit) : null;
            SegmentationQuality segmented = colouring == SegmentationColouring.RightOrWrong ? SegmentationQuality.Of(current) : null;
            RecoQuality quality = StageColours.On ? RecoQuality.Of(current) : null;
            bool compared = quality != null && quality.HitsCompared;
            // what was simulated, while something is judged (the reconstruction held against it, or a segmentation's judgement):
            // the quiet grey of the hits and of the legend's chip, not the simulation's blue
            bool greySimulated = segmented != null || (quality != null && quality.Compared);
            // the background highlighted (StageColours.BackgroundHighlightedIn): its towers in its colour, the rest grey and faint
            bool litBackground = StageColours.BackgroundHighlightedIn(current);
            // the reconstructed hits that stand for the background alone, known wherever it is left out or highlighted
            RecoQuality known = quality ?? (StageColours.HasBackground(current) && (litBackground || !StageColours.ShowBackground) ? RecoQuality.Of(current) : null);
            ParticleTable particles = current.Particles;
            var stacks = new Dictionary<long, Stack>();
            var pieces = new Dictionary<long, Piece>();
            // the Filtering's cursors (FrameOverlay): another candidate's hits, or what is not of the collision lit, grey
            CandidateLight light = CandidateLight.For(current);
            for (int i = 0; i < hits.Count; i++)
            {
                int collection = hits.Collection[i];
                if (collection < 0 || collection >= isCalorimeter.Length || !isCalorimeter[collection]) continue;
                if (collection < roles.Count && roles[collection] != CollectionRole.Own) continue;
                if (!filter.PassesHit(current, i)) continue;
                double deposited = hits.Energy[i];
                if (!(deposited > 0)) continue;
                Stage stage = hits.Stage[i];
                bool reconstructed = stage == Stage.Reconstruction;
                int slot = reconstructed && verdict != null ? Math.Min(verdict.SlotOf(current, i), 3) : -1;
                // drawn as the hit layer draws the hit (HitLayer.Rebuild)
                bool bySegmentation = colouring != null && reconstructed && (slot >= 0 || (segmented != null && segmented.NotScoredNotJudged));
                bool judged = segmented != null && bySegmentation;
                Segmented judgement = judged ? segmented.OfHit(i) : Segmented.Unknown;
                int particle = hits.Particle[i];
                bool background = !reconstructed && particle >= 0 && particle < particles.Count && particles.IsBackground(particle);
                Reconstructed of = quality != null && reconstructed ? quality.OfHit(i) : Reconstructed.Good;
                // of the background, as the hit layer has it: a simulated hit of it, a reconstructed one that stands for it alone;
                // left out with it (the Background row, the legend's chip), but for what a segmentation's judgement draws
                bool ofBackground = background || (reconstructed && known != null && known.OfHit(i) == Reconstructed.Background);
                if (ofBackground && !judged && !StageColours.ShowBackground) continue;
                // a colour of the legend switched off: what was reconstructed that well (a hit drawn by its collision's
                // judgement, that judgement's), what was missed — left out of the towers as of the hits
                if (quality != null)
                {
                    if (judged && !StageColours.Shows(judgement)) continue;
                    if (!judged && reconstructed && quality.HitsCompared && !StageColours.Shows(of)) continue;
                    if (!StageColours.ShowMissed && quality.HitMissed(i)) continue;
                }
                bool notScored = reconstructed && colouring != null && slot < 0;
                // what the segmentation rightly rejected (noise), grey and faint, as the hits
                bool rightlyRejected = judged && colouring == SegmentationColouring.RightOrWrong && slot == 0 && judgement == Segmented.Right;
                bool faint = rightlyRejected || (lit.Any && (lit.Greys(stage) || background || of == Reconstructed.Background || of == Reconstructed.Noise || notScored
                                              || (judged && judgement == Segmented.Unknown)
                                              || (reconstructed && !bySegmentation && quality != null && quality.HitsCompared && of == Reconstructed.Unknown)))
                             || (litBackground && !ofBackground) // the background highlighted: all that is not of it
                             || (light.Active && light.Greys(ItemKind.Hit, i)); // another candidate's, or not of the collision lit
                bool quiet = !faint && bySegmentation && slot <= 0 && colouring != SegmentationColouring.Collisions; // as the hits
                int paint = faint ? (notScored ? NotScoredPaint : FaintPaint)
                    : litBackground ? BackgroundPaint // (all else is faint then)
                    : bySegmentation ? (colouring == SegmentationColouring.RightOrWrong ? JudgedPaint + 2 * (int)judgement + (quiet ? 1 : 0)
                        : colouring == SegmentationColouring.KeptOrDropped ? (slot >= 1 ? KeptPaint : DroppedPaint)
                        : CollisionPaint + Math.Max(slot, 0))
                    : quality == null ? OwnPaint
                    : reconstructed ? QualityPaint + (int)of
                    : background ? BackgroundPaint : stage == Stage.Generator ? GeneratedPaint
                    // a simulated cell with nothing reconstructed in it: the missed magenta, as the hits' rings
                    : quality != null && quality.HitMissed(i) ? MissedPaint : SimulatedPaint;
                // a simulated hit holds what the calorimeter's sensitive share took of the shower: over the sampling fraction,
                // the shower's energy, as the reconstruction has it
                double fraction = 1;
                if (stage == Stage.Simulation)
                {
                    if (fractions[collection] == 0) fractions[collection] = CollectionRoles.SamplingFraction(current.Collections[collection]);
                    fraction = fractions[collection];
                }
                double energy = deposited / fraction, time = hits.Time[i];
                // where it stands: where it was made; a simulated hit read out in a cell coarser than itself, where the
                // reconstruction placed that cell's hit (the readout does not say where in the cell the energy was made: along
                // a fibre read at its two ends, the reconstruction works it out), so that both stages' towers share the cell
                Vec3 at = hits.Position[i];
                bool atReadout = false;
                if (readoutPlaces != null && stage == Stage.Simulation && masks[collection] != ulong.MaxValue
                    && readoutPlaces.TryGetValue(cellIds[i] & masks[collection], out int placed))
                {
                    at = hits.Position[placed];
                    atReadout = true;
                }
                Vec3 from = at - towerVertex;
                long eta = (long)Math.Floor(from.Eta / CellEta);
                long phi = (long)Math.Floor((Math.Atan2(from.Y, from.X) + Math.PI) / (2 * Math.PI) * CellsPhi);
                long cell = ((collection * 100003L) + eta) * 1009L + phi;
                if (!stacks.TryGetValue(cell, out Stack stack))
                {
                    stacks[cell] = stack = new Stack { Collection = collection, Eta = eta, Phi = phi, Reconstructed = reconstructed, Fraction = fraction };
                    made.Add(stack);
                }
                long key = (cell * 5L + slot + 1) * 32L + paint;
                if (!pieces.TryGetValue(key, out Piece piece))
                {
                    pieces[key] = piece = new Piece
                    {
                        Slot = slot, Paint = paint, Faint = faint, Quiet = quiet, NotScored = notScored, BySegmentation = bySegmentation && !faint, Judged = judgement,
                        Judgement = OfAJudgement(paint, compared), Time = time, Says = Says(paint, compared),
                    };
                    if (faint) piece.Colour = StageColours.Faded(TowerColour);
                    else if (litBackground) piece.Colour = TowerShaded(StageColours.Background);
                    else if (bySegmentation)
                    {
                        Color by = HitLayer.SegmentedColour(colouring.Value, slot, judgement);
                        piece.Colour = StageColours.Shaded(new Color(by.r, by.g, by.b, quiet ? by.a * HitLayer.NoiseOpacity : TowerColour.a));
                    }
                    else if (quality == null) piece.Colour = TowerColour;
                    else if (reconstructed) piece.Colour = TowerShaded(StageColours.Of(of, quality.HitsCompared));
                    else if (paint == MissedPaint) piece.Colour = TowerShaded(StageColours.Missed);
                    // what was simulated: in the quiet grey while something is judged, as the hits and the legend's chip have it
                    else piece.Colour = TowerShaded(background ? StageColours.Background : greySimulated && stage == Stage.Simulation ? StageColours.SimulatedJudged : StageColours.Key(stage));
                    stack.Pieces.Add(piece);
                }
                piece.Hits.Add(i);
                piece.Energy += energy;
                piece.Deposited += deposited;
                piece.Time = Math.Min(piece.Time, time);
                if (atReadout) piece.AtReadout++;
                stack.Energy += energy;
                stack.Weighted += at * energy;
            }
            foreach (Stack stack in made)
            {
                // from the tower's foot in the legend's order; what is of one colour, by its collision (1, 2, 3, rejected, none)
                stack.Pieces.Sort((a, b) =>
                {
                    int by = Rank(a.Paint).CompareTo(Rank(b.Paint));
                    if (by != 0) return by;
                    by = SlotOrder(a.Slot).CompareTo(SlotOrder(b.Slot));
                    return by != 0 ? by : a.Paint.CompareTo(b.Paint);
                });
                // grey all of it, or, with the simulation and the reconstruction both in their colours (nothing highlighted, or
                // both lit) and the stages told apart by colour, the simulation's: drawn under the rest (a little wider where a
                // lit tower stands in it, PlaceTowers)
                bool bothLit = !lit.Any || (lit.Has(Stage.Simulation) && lit.Has(Stage.Reconstruction));
                stack.Under = stack.Pieces.TrueForAll(p => p.Faint) || (StageColours.On && bothLit && !litBackground && !stack.Reconstructed);
            }
            segmentationOf = colouring;
            return made;
        }

        // A collision's place among the pieces of one colour: the first, the second, the third and later, then rejected, then none.
        private static int SlotOrder(int slot) => slot >= 1 ? slot : slot == 0 ? 10 : 11;

        // Where the reconstruction placed each readout cell's hit, where a calorimeter's collection of its own says its hits
        // are finer than the cell they are read out in (CollectionRoles.ReadoutMask: a fibre and the place along it, read
        // out at the fibres' ends): the first reconstructed hit of a calorimeter's collection of its own in each readout cell
        // (a hit's cell id and its collection's bits), by that cell; null where no collection says so. masks: filled with
        // each collection's bits (every bit for one that says nothing, or that makes no tower).
        private static Dictionary<ulong, int> ReadoutPlaces(Physics.Event e, bool[] isCalorimeter, IReadOnlyList<CollectionRole> roles, ulong[] masks)
        {
            bool coarser = false;
            for (int c = 0; c < masks.Length; c++)
            {
                masks[c] = ulong.MaxValue;
                if (!isCalorimeter[c] || (c < roles.Count && roles[c] != CollectionRole.Own)) continue;
                masks[c] = CollectionRoles.ReadoutMask(e.Collections[c]);
                coarser |= masks[c] != ulong.MaxValue;
            }
            if (!coarser) return null;
            HitTable hits = e.Hits;
            ReadOnlySpan<ulong> cellIds = hits.CellId;
            var places = new Dictionary<ulong, int>();
            for (int i = 0; i < hits.Count; i++)
            {
                int c = hits.Collection[i];
                if (c < 0 || c >= masks.Length || !isCalorimeter[c] || (c < roles.Count && roles[c] != CollectionRole.Own) || hits.Stage[i] != Stage.Reconstruction) continue;
                ulong cell = cellIds[i] & masks[c];
                if (cell != 0 && !places.ContainsKey(cell)) places[cell] = i;
            }
            return places;
        }

        // what the segmented towers of the event shown are coloured by (TowerCells), for the legend's count
        private SegmentationColouring? segmentationOf;

        // whether the towers of the event shown were made with the stages told apart by colour (TowerCells)
        private bool stagesToldApart;

        // Where each tower stands: from the energy-weighted place of its cell, pointing away from the vertex, as long as the
        // cell's energy says (and no further than the calorimeter it starts in, TowersInside), as wide as its cell — a
        // reference a lit tower of the other stage stands in a little wider (UnderWidth). A cell with less than the threshold
        // is not drawn.
        private void PlaceTowers(List<Stack> stacks)
        {
            Vec3 vertex = towerVertex;
            float cellAngle = (float)(2 * Math.PI / Math.Max(8, CellsPhi));
            foreach (Stack stack in stacks)
            {
                stack.Placed = stack.Energy >= TowerMinimumGeV;
                if (!stack.Placed) continue;
                Vec3 at = stack.Weighted * (1.0 / stack.Energy);
                Vector3 start = DetectorFrame.Point(at);
                Vector3 outward = (start - DetectorFrame.Point(vertex)).normalized;
                if (outward.sqrMagnitude < 0.5f) outward = Vector3.up;
                float distance = (start - DetectorFrame.Point(vertex)).magnitude;
                float width = Mathf.Clamp(0.8f * cellAngle * distance, 0.02f, 0.4f);
                float length = Mathf.Clamp((float)stack.Energy * TowerMetresPerGeV, 0.03f, 5f);
                if (TowersInside && CalorimeterAt != null)
                {
                    // Up to where it leaves the calorimeter it starts in (2 cm steps along it): the whole tower, its pieces with it.
                    int calorimeter = CalorimeterAt(at);
                    if (calorimeter >= 0)
                    {
                        Vec3 along = at - vertex;
                        along = along * (1.0 / Math.Max(1e-9, along.Magnitude));
                        double inside = 0;
                        for (double t = 2; t <= length * 100; t += 2)
                        {
                            if (CalorimeterAt(at + along * t) != calorimeter) break;
                            inside = t;
                        }
                        length = Mathf.Max(0.03f, (float)(inside / 100));
                    }
                }
                stack.Start = start;
                stack.Axis = outward;
                stack.Distance = distance;
                stack.Width = width;
                stack.Length = length;
                Towers++;
                TowerGeV += stack.Energy;
            }
            // A reference and a lit tower at the same place: a tower of one stage drawn under the rest and a lit one of the other
            // (the simulation's tower of a shower and the reconstruction's), in the same cell of η and φ, along the same stretch
            // out from the vertex (a calorimeter's further out stands elsewhere). The reference a little wider, so that both are
            // seen; the lit one's pieces see-through over a solid detector. A grey tower of the lit one's own stage (another
            // collection's background, say) is none: it stands for something else.
            var references = new Dictionary<(long, long), List<Stack>>();
            foreach (Stack stack in stacks)
            {
                if (!stack.Placed || !stack.Under) continue;
                if (!references.TryGetValue((stack.Eta, stack.Phi), out List<Stack> there)) references[(stack.Eta, stack.Phi)] = there = new List<Stack>();
                there.Add(stack);
            }
            if (references.Count == 0) return;
            foreach (Stack stack in stacks)
            {
                if (!stack.Placed || stack.Under || !references.TryGetValue((stack.Eta, stack.Phi), out List<Stack> there)) continue;
                foreach (Stack reference in there)
                    if (reference.Reconstructed != stack.Reconstructed
                        && reference.Distance < stack.Distance + stack.Length && stack.Distance < reference.Distance + reference.Length)
                    {
                        reference.Widened = true;
                        stack.InReference = true;
                    }
            }
            foreach (Stack stack in stacks)
                if (stack.Widened) stack.Width *= UnderWidth;
        }

        // The pieces of the towers drawn under the rest (the towers drawn under, and the grey of the others), or the rest:
        // each a box from where the pieces before it in its tower end, as long as its share of the tower's energy, appearing
        // with its own first deposit; the quiet (what a segmentation rejected) before the others, under them. A lit piece in a
        // judgement's colour, or, with the stages told apart by colour, of a tower standing in a reference, kept see-through
        // over a solid detector (SeeThroughOpacity); the look's own colour, the stages not told apart, stays solid.
        private void BuildTowers(List<Stack> stacks, bool under)
        {
            double phiStep = 360.0 / CellsPhi;
            for (int pass = 0; pass < 2; pass++)
                foreach (Stack stack in stacks)
                {
                    if (!stack.Placed) continue;
                    float from = 0f;
                    foreach (Piece piece in stack.Pieces)
                    {
                        float length = (float)(stack.Length * (piece.Energy / stack.Energy));
                        Vector3 start = stack.Start + stack.Axis * from;
                        from += length;
                        if ((stack.Under || piece.Faint) != under || (under || piece.Quiet ? 0 : 1) != pass) continue;
                        bool kept = !stack.Under && !piece.Faint && (piece.Judgement || (stack.InReference && stagesToldApart));
                        Box(start, stack.Axis, stack.Width, length, piece.Colour, (float)piece.Time, kept);
                        TowerRecords.Add(new TowerRecord
                        {
                            Start = start, Axis = stack.Axis, Width = stack.Width, Length = length, Energy = piece.Energy, Time = piece.Time,
                            Deposited = piece.Deposited, SamplingFraction = stack.Fraction,
                            EtaLow = stack.Eta * CellEta, EtaHigh = (stack.Eta + 1) * CellEta, PhiLow = stack.Phi * phiStep - 180, PhiHigh = (stack.Phi + 1) * phiStep - 180,
                            Collection = stack.Collection, Slot = piece.Slot, Hits = piece.Hits, Colour = piece.Colour, Faint = piece.Faint, Quiet = piece.Quiet,
                            Says = piece.Says, TowerEnergy = stack.Energy, Pieces = stack.Pieces.Count, SeeThrough = kept, AtReadout = piece.AtReadout,
                        });
                        // what the legend and the caption's key may name: the colours drawn
                        if (piece.Faint)
                        {
                            Drew.Faint += piece.Hits.Count;
                            if (piece.NotScored) Drew.NotScored += piece.Hits.Count;
                        }
                        else if (piece.BySegmentation && segmentationOf.HasValue) Drew.AddSegmented(segmentationOf.Value, piece.Slot, piece.Judged, piece.Hits.Count);
                    }
                }
        }
        // Whether the jets are of no stage lit: drawn grey and faint then. They are the reconstruction's where the filter
        // shows it alone, else the generator's final state, the one the simulation takes over (ConeJets): theirs while the
        // generator or the simulation is lit. The event's own, never the
        // background's: faint while the background is highlighted.
        private bool JetsFaint()
        {
            if (StageColours.BackgroundHighlightedIn(current)) return true;
            EventFilter filter = EventFilter.Current;
            LitStages lit = StageColours.LitIn(current, filter);
            if (!lit.Any) return false;
            bool reconstructed = filter.Reconstruction && !filter.Generator && !filter.Simulation;
            return reconstructed ? !lit.Has(Stage.Reconstruction) : !lit.Has(Stage.Generator) && !lit.Has(Stage.Simulation);
        }

        // A box, each face flat; keepsSeeThrough: some of what is behind it still shows while the detector is solid (SeeThroughOpacity).
        private void Box(Vector3 start, Vector3 axis, float width, float length, Color colour, float appears, bool keepsSeeThrough)
        {
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized * (0.5f * width);
            Vector3 up = Vector3.Cross(side, axis).normalized * (0.5f * width);
            Vector3 end = start + axis * length;
            Vector3[] corner =
            {
                start - side - up, start + side - up, start + side + up, start - side + up,
                end - side - up, end + side - up, end + side + up, end - side + up,
            };
            // Each face its own four corners, so that it is shaded flat.
            int[,] faces = { { 0, 3, 2, 1 }, { 4, 5, 6, 7 }, { 0, 1, 5, 4 }, { 1, 2, 6, 5 }, { 2, 3, 7, 6 }, { 3, 0, 4, 7 } };
            for (int f = 0; f < 6; f++)
            {
                Vector3 a = corner[faces[f, 0]], b = corner[faces[f, 1]], c = corner[faces[f, 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                Vector3 centre = (corner[faces[f, 0]] + corner[faces[f, 2]]) * 0.5f;
                if (Vector3.Dot(normal, centre - (start + end) * 0.5f) < 0) normal = -normal;
                int first = positions.Count;
                for (int k = 0; k < 4; k++)
                {
                    positions.Add(corner[faces[f, k]]);
                    normals.Add(normal);
                    colours.Add(colour);
                    when.Add(new Vector2(appears, 0f));
                    seeThrough.Add(new Vector2(keepsSeeThrough ? 1f : 0f, 0f));
                }
                // Wound to face out, whichever way the corners were listed.
                bool outward = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) > 0;
                if (outward) { indices.Add(first); indices.Add(first + 1); indices.Add(first + 2); indices.Add(first); indices.Add(first + 2); indices.Add(first + 3); }
                else { indices.Add(first); indices.Add(first + 2); indices.Add(first + 1); indices.Add(first); indices.Add(first + 3); indices.Add(first + 2); }
            }
        }

        /// <summary>The jets of the event shown, as the cones are drawn from.</summary>
        public List<Jet> FindJets() => ConeJets.Find(current, JetRadius, JetMinimumGeV, JetsWithLeptons, EventFilter.Current, JetLeastParticles, JetRho);

        private void BuildJets(bool faint)
        {
            const int around = 32;
            Color colour = faint ? StageColours.Faded(JetColour) : JetColour;
            foreach (Jet jet in FindJets())
            {
                Vector3 apex = DetectorFrame.Point(jet.Vertex);
                Vector3 axis = DetectorFrame.Direction(jet.Momentum.X, jet.Momentum.Y, jet.Momentum.Z).normalized;
                if (axis.sqrMagnitude < 0.5f) continue;
                float length = Mathf.Clamp((float)jet.Energy * JetMetresPerGeV, JetShortest, JetLongest);
                // as wide as the jet's own particles are spread (90 % of its energy inside), not one width
                // for every jet: ΔR is not an angle, and the same ΔR is a few degrees wide forward
                float halfAngle = Mathf.Clamp((float)jet.Opening, NarrowestJet, 0.7f);
                float radius = length * Mathf.Tan(halfAngle);
                ConeRecords.Add(new ConeRecord { Apex = apex, Axis = axis, Length = length, HalfAngle = halfAngle, Jet = jet, Faint = faint });
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 v = Vector3.Cross(axis, u);
                Vector3 end = apex + axis * length;
                float slant = Mathf.Sqrt(length * length + radius * radius);
                float t0 = (float)jet.Time;
                // The side: a ring of quads from the apex out, so that it grows from the apex as the clock runs.
                const int rings = 8;
                int first = positions.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float f = (float)r / rings;
                    for (int k = 0; k <= around; k++)
                    {
                        float angle = 2f * Mathf.PI * k / around;
                        Vector3 radial = Mathf.Cos(angle) * u + Mathf.Sin(angle) * v;
                        positions.Add(apex + axis * (length * f) + radial * (radius * f));
                        normals.Add((radial * length - axis * radius).normalized);
                        colours.Add(colour);
                        when.Add(new Vector2(t0, slant * f));
                        seeThrough.Add(Vector2.zero);
                    }
                }
                for (int r = 0; r < rings; r++)
                    for (int k = 0; k < around; k++)
                    {
                        int a = first + r * (around + 1) + k, b = a + 1, c = a + around + 1, d = c + 1;
                        // Unity's front face: Cross(second - first, third - first) points out.
                        indices.Add(a); indices.Add(b); indices.Add(c);
                        indices.Add(b); indices.Add(d); indices.Add(c);
                    }
                // The far end, a disc, reached last.
                int centre = positions.Count;
                positions.Add(end);
                normals.Add(axis);
                colours.Add(colour);
                when.Add(new Vector2(t0, length));
                seeThrough.Add(Vector2.zero);
                for (int k = 0; k <= around; k++)
                {
                    float angle = 2f * Mathf.PI * k / around;
                    positions.Add(end + (Mathf.Cos(angle) * u + Mathf.Sin(angle) * v) * radius);
                    normals.Add(axis);
                    colours.Add(colour);
                    when.Add(new Vector2(t0, slant));
                    seeThrough.Add(Vector2.zero);
                }
                for (int k = 0; k < around; k++)
                {
                    indices.Add(centre); indices.Add(centre + 1 + k); indices.Add(centre + 2 + k);
                }
                Jets++;
            }
        }
    }
}
