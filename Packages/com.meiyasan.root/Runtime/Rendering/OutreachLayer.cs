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
    /// its energy-weighted place, pointing away from the vertex, as long as its energy says. Jets:
    /// <see cref="ConeJets"/> on the final state of the stage shown — a picture, not an analysis.
    /// Both follow the stage highlighted (<see cref="StageColours.Highlight"/>) and a segmentation's colours
    /// as the hits do. And a light where the collision happens (<see cref="Light"/>).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class OutreachLayer : MonoBehaviour, IEventSink
    {
        private const string DrawnName = "Outreach (generated)";
        private static readonly int ClockId = Shader.PropertyToID("_RVClock");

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
        /// <summary>A cell with less than this, GeV, is not drawn.</summary>
        public float TowerMinimumGeV = 0.02f;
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
        private float FadeNs
        {
            get
            {
                double span = current.TimeMax - current.TimeMin;
                double perSecond = EventPlayer.SecondsPerMicrosecond > 0 ? System.Math.Abs(EventPlayer.Speed) * 1000.0 / EventPlayer.SecondsPerMicrosecond
                    : span > 0 ? span / System.Math.Max(EventPlayer.Duration, 0.05) : 10.0;
                double fade = FlashSeconds / 2.0 * perSecond; // settled by about twice its fade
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

        /// <summary>What was drawn for the event shown.</summary>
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
            indices.Clear();
            // Towers and cones point from the vertex through the detector as it is assembled: taken
            // apart, they would point at nothing. They stand down until it is put back together.
            DetectorView view = GetComponent<DetectorView>();
            builtExploded = view != null && view.Exploded;
            if (!builtExploded)
            {
                // what the highlight leaves grey first, under the rest: the faint towers, the jets if they are faint, then
                // the quiet towers and the others, then the jets
                List<Cell> cells = ShowTowers ? TowerCells() : new List<Cell>();
                bool faintJets = JetsFaint();
                BuildTowers(cells, faint: true);
                if (ShowJets && faintJets) BuildJets(true);
                BuildTowers(cells, faint: false);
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
            mesh.SetTriangles(indices, 0, true);
            material.SetFloat(ClockId, (float)clock);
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

        private struct Cell
        {
            public double Energy, Time;
            public Vec3 Weighted;
            public int Collection;
            public long Eta, Phi;
            public int Slot;
            public List<int> Hits;
            // how its hits are drawn, which they share: its colour, faint or quiet, and what the legend counts it as
            public Color Colour;
            public bool Faint, Quiet, NotScored, BySegmentation;
            public Segmented Judged;
        }

        /// <summary>A tower as drawn, and what went into it: its cell, its collection, its hits.</summary>
        public sealed class TowerRecord
        {
            /// <summary>Where it starts and the way it points, in the layer's own space; its width and length (m).</summary>
            public Vector3 Start, Axis;
            public float Width, Length;
            public double Energy, Time;
            /// <summary>The cell: η from <see cref="EtaLow"/> to <see cref="EtaHigh"/>, φ (degrees) from <see cref="PhiLow"/> to <see cref="PhiHigh"/>.</summary>
            public double EtaLow, EtaHigh, PhiLow, PhiHigh;
            public int Collection;
            /// <summary>The collision its hits were put in by the event's reconstruction (3 the third and later), 0 rejected; -1 none (no segmentation, or hits it does not hold).</summary>
            public int Slot = -1;
            public List<int> Hits;
            /// <summary>The colour it is drawn in: the towers' own, a segmentation's (<see cref="HitLayer.SegmentedColour"/>), or the highlight's grey.</summary>
            public Color Colour;
            /// <summary>Drawn grey and faint under the highlight (<see cref="StageColours.Faded"/>); or smaller in opacity, what a segmentation rejected.</summary>
            public bool Faint, Quiet;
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

        // The cells of the calorimeters' hits the filter lets through (the stage shown, the collections on: a
        // reconstructed view's towers are the reconstructed hits', not the simulation's), each cell split by the
        // collision its hits were put in and by how they are drawn: as the hits are (HitLayer), in the stage's own
        // colour (the towers'), a segmentation's colours, or grey and faint under the highlight.
        private List<Cell> TowerCells()
        {
            var made = new List<Cell>();
            HitTable hits = current.Hits;
            if (hits.Count == 0) return made;
            towerVertex = InteractionPoint.TryFind(current, out Vec3 found) ? found : default;
            bool[] isCalorimeter = CalorimeterCollections(current);
            EventFilter filter = EventFilter.Current;
            // the collisions the reconstruction separated its hits into, when its file says: a tower for each collision of a cell
            Verdict verdict = Verdict.Of(current);
            if (verdict != null && !verdict.HasSegmentation) verdict = null;
            Stage? lit = StageColours.HighlightOf(current, filter);
            SegmentationColouring? colouring = verdict != null ? StageColours.SegmentationOf(current, lit) : null;
            SegmentationQuality segmented = colouring == SegmentationColouring.RightOrWrong ? SegmentationQuality.Of(current) : null;
            RecoQuality quality = StageColours.On ? RecoQuality.Of(current) : null;
            ParticleTable particles = current.Particles;
            var cells = new Dictionary<long, Cell>();
            for (int i = 0; i < hits.Count; i++)
            {
                int collection = hits.Collection[i];
                if (collection < 0 || collection >= isCalorimeter.Length || !isCalorimeter[collection]) continue;
                if (!filter.PassesHit(current, i)) continue;
                double energy = hits.Energy[i];
                if (!(energy > 0)) continue;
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
                bool notScored = reconstructed && colouring != null && slot < 0;
                // what the segmentation rightly rejected (noise), grey and faint, as the hits
                bool rightlyRejected = judged && colouring == SegmentationColouring.RightOrWrong && slot == 0 && judgement == Segmented.Right;
                bool faint = rightlyRejected || (lit.HasValue && (stage != lit.Value || background || of == Reconstructed.Background || of == Reconstructed.Noise || notScored
                                              || (judged && judgement == Segmented.Unknown)
                                              || (reconstructed && !bySegmentation && quality != null && quality.HitsCompared && of == Reconstructed.Unknown)));
                bool quiet = !faint && bySegmentation && slot <= 0 && colouring != SegmentationColouring.Collisions; // as the hits
                // one number for each way of drawing: the highlight's grey (what was not scored apart, for the legend), the
                // towers' own colour, a collision's, a judgement's (quiet apart), kept, dropped
                int paint = faint ? (notScored ? 1 : 0) : !bySegmentation ? 2
                    : colouring == SegmentationColouring.RightOrWrong ? 7 + 2 * (int)judgement + (quiet ? 1 : 0)
                    : colouring == SegmentationColouring.KeptOrDropped ? (slot >= 1 ? 15 : 16)
                    : 3 + Math.Max(slot, 0);
                Vec3 from = hits.Position[i] - towerVertex;
                long eta = (long)Math.Floor(from.Eta / CellEta);
                long phi = (long)Math.Floor((Math.Atan2(from.Y, from.X) + Math.PI) / (2 * Math.PI) * CellsPhi);
                long key = ((((collection * 100003L) + eta) * 1009L + phi) * 5L + slot + 1) * 32L + paint;
                cells.TryGetValue(key, out Cell cell);
                if (cell.Hits == null)
                {
                    cell.Hits = new List<int>();
                    cell.Collection = collection;
                    cell.Eta = eta;
                    cell.Phi = phi;
                    cell.Slot = slot;
                    cell.Faint = faint;
                    cell.Quiet = quiet;
                    cell.NotScored = notScored;
                    cell.BySegmentation = bySegmentation && !faint;
                    cell.Judged = judgement;
                    if (faint) cell.Colour = StageColours.Faded(TowerColour);
                    else if (!bySegmentation) cell.Colour = TowerColour;
                    else
                    {
                        Color by = HitLayer.SegmentedColour(colouring.Value, slot, judgement);
                        cell.Colour = new Color(by.r, by.g, by.b, quiet ? by.a * HitLayer.NoiseOpacity : TowerColour.a);
                    }
                }
                cell.Hits.Add(i);
                if (cell.Energy == 0) cell.Time = hits.Time[i];
                cell.Energy += energy;
                cell.Time = Math.Min(cell.Time, hits.Time[i]);
                cell.Weighted += hits.Position[i] * energy;
                cells[key] = cell;
            }
            made.AddRange(cells.Values);
            // the quiet before the rest: drawn under them
            made.Sort((a, b) => (a.Quiet ? 0 : 1).CompareTo(b.Quiet ? 0 : 1));
            segmentationOf = colouring;
            return made;
        }

        // what the segmented towers of the event shown are coloured by (TowerCells), for the legend's count
        private SegmentationColouring? segmentationOf;

        // The towers of the cells, the faint ones or the rest: a box for each cell with enough energy, pointing away from the vertex.
        private void BuildTowers(List<Cell> cells, bool faint)
        {
            Vec3 vertex = towerVertex;
            float cellAngle = (float)(2 * Math.PI / Math.Max(8, CellsPhi));
            foreach (Cell cell in cells)
            {
                if (cell.Faint != faint || cell.Energy < TowerMinimumGeV) continue;
                Vec3 at = cell.Weighted * (1.0 / cell.Energy);
                Vector3 start = DetectorFrame.Point(at);
                Vector3 outward = (start - DetectorFrame.Point(vertex)).normalized;
                if (outward.sqrMagnitude < 0.5f) outward = Vector3.up;
                float distance = (start - DetectorFrame.Point(vertex)).magnitude;
                float width = Mathf.Clamp(0.8f * cellAngle * distance, 0.02f, 0.4f);
                float length = Mathf.Clamp((float)cell.Energy * TowerMetresPerGeV, 0.03f, 5f);
                if (TowersInside && CalorimeterAt != null)
                {
                    // Up to where it leaves the calorimeter it starts in (2 cm steps along it).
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
                Box(start, outward, width, length, cell.Colour, (float)cell.Time);
                double phiStep = 360.0 / CellsPhi;
                TowerRecords.Add(new TowerRecord
                {
                    Start = start, Axis = outward, Width = width, Length = length, Energy = cell.Energy, Time = cell.Time,
                    EtaLow = cell.Eta * CellEta, EtaHigh = (cell.Eta + 1) * CellEta, PhiLow = cell.Phi * phiStep - 180, PhiHigh = (cell.Phi + 1) * phiStep - 180,
                    Collection = cell.Collection, Slot = cell.Slot, Hits = cell.Hits, Colour = cell.Colour, Faint = cell.Faint, Quiet = cell.Quiet,
                });
                Towers++;
                TowerGeV += cell.Energy;
                // what the legend and the caption's key may name: the colours drawn
                if (cell.Faint)
                {
                    Drew.Faint += cell.Hits.Count;
                    if (cell.NotScored) Drew.NotScored += cell.Hits.Count;
                }
                else if (cell.BySegmentation && segmentationOf.HasValue) Drew.AddSegmented(segmentationOf.Value, cell.Slot, cell.Judged, cell.Hits.Count);
            }
        }

        // Whether the jets are of a stage other than the one highlighted: drawn grey and faint then. They are the
        // reconstruction's where the filter shows it alone, else the generator's final state, the one the simulation takes
        // over (ConeJets): theirs while the generator or the simulation is highlighted.
        private bool JetsFaint()
        {
            EventFilter filter = EventFilter.Current;
            Stage? lit = StageColours.HighlightOf(current, filter);
            if (!lit.HasValue) return false;
            bool reconstructed = filter.Reconstruction && !filter.Generator && !filter.Simulation;
            return reconstructed ? lit.Value != Stage.Reconstruction : lit.Value == Stage.Reconstruction;
        }

        private void Box(Vector3 start, Vector3 axis, float width, float length, Color colour, float appears)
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
                for (int k = 0; k <= around; k++)
                {
                    float angle = 2f * Mathf.PI * k / around;
                    positions.Add(end + (Mathf.Cos(angle) * u + Mathf.Sin(angle) * v) * radius);
                    normals.Add(axis);
                    colours.Add(colour);
                    when.Add(new Vector2(t0, slant));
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
