using System;
using System.Collections.Generic;
using System.IO;
using RootView.Physics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RootView.Rendering
{
    /// <summary>Where on the picture the caption stands.</summary>
    public enum CaptionCorner
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
    }

    /// <summary>How the outreach display looks: plain data, kept per user by the editor.</summary>
    [Serializable]
    public sealed class OutreachLook
    {
        public bool On;

        [Tooltip("The event as a clean collision: a bright point where it happens, the particles that leave it as clear, wider tracks with their hits, the calorimeters' towers and the beams; what the detector made of them (showers, curling low-momentum tracks), background laid over the collision and the reconstruction left out. An event that holds a reconstruction and nothing simulated (a time frame of the reconstruction read alone) shows what was measured instead: its reconstructed hits and towers, in the colours of the collisions the reconstruction separated them into, what it did not score left out. Its own filter stands in for yours while it is on; off, yours is back as it was.")]
        public bool Majestic = true;

        public Color Background = new Color(0.015f, 0.02f, 0.045f, 1f);

        [Tooltip("How much of the detector shows, as glass: 0 none, 1 solid at its outline.")]
        [Range(0f, 1f)] public float GlassOpacity = 0.35f;
        [Tooltip("The glass' colour; its alpha is how much it replaces each part's own colour.")]
        public Color GlassTint = new Color(0.32f, 0.45f, 0.8f, 0.85f);
        [Tooltip("The glass lit as the solid detector is, so that faces turned differently are told apart. Off: by its silhouette alone.")]
        public bool LitGlass = true;
        [Tooltip("How much a surface seen edge-on glows. Less: fewer dots and streaks where walls are finer than a pixel (crystal gaps, sector plates), and outlines less bright.")]
        [Range(0f, 1f)] public float EdgeGlow = 1f;
        [Tooltip("How much of a face turned toward the viewer shows, against one seen edge-on: lower, the faces go dark and see-through and the outlines carry the shapes.")]
        [Range(0f, 1f)] public float FaceOpacity = 0.25f;

        // The look's own, standing in for the detector's while the look is on (the plain detector keeps its own).
        [Tooltip("How much of the detector shows against what is behind it. 0: none of it, only what happens in it. 0.5: as the glass above makes it. 1: nothing shows through it or through its tracks, hits, towers and jets, the picture otherwise the same; for a picture saved without its background, which then looks the same on any background put behind it.")]
        [Range(0f, 1f)] public float Opacity = DetectorRenderer.OpacityAsMade;
        [Tooltip("How light the glass is: 1 as its colour and its lighting make it, more for a lighter glass, less for a darker one.")]
        [Range(0f, 4f)] public float Luminosity = DetectorRenderer.LuminosityAsMade;
        [Tooltip("How much colour the glass has: 1 as it is, 0 grey, more for stronger colours.")]
        [Range(0f, 2f)] public float Saturation = DetectorRenderer.SaturationAsMade;
        /// <summary>
        /// False in a look kept before the three numbers above were its own, when the detector's own did for
        /// both looks: they are then taken from the detector, once (<see cref="OutreachDisplay.Apply"/>).
        /// </summary>
        [HideInInspector] public bool OwnGrade;

        [Tooltip("The magnetic field as it is drawn in the editor. Off: left out of the picture.")]
        public bool Field;

        public Color TrackColour = new Color(1f, 0.82f, 0.16f, 0.95f);
        [Min(0.5f)] public float TrackWidth = 2f;
        [Tooltip("Neutral particles leave no track in a detector; drawn faint and dashed if on.")]
        public bool Neutrals;
        public Color NeutralColour = new Color(1f, 0.95f, 0.7f, 0.35f);
        public Color BeamColour = new Color(0.75f, 0.9f, 1f, 0.9f);
        [Tooltip("The generated particles' paths, drawn where no simulation has taken them over: solid, in this colour.")]
        public Color GeneratedColour = Color.white;
        public Color HitColour = new Color(0.35f, 1f, 0.4f, 0.95f);

        public bool Towers = true;
        [Tooltip("Each tower ends where it leaves the calorimeter it starts in (when the detector's description says which parts are calorimeters).")]
        public bool TowersInside = true;
        public Color TowerColour = new Color(0.25f, 0.66f, 1f, 0.9f);
        [Tooltip("Metres of tower per GeV in it.")]
        public float TowerMetresPerGeV = 1.5f;
        [Tooltip("GeV: a cell with less is not drawn.")]
        public float TowerMinimumGeV = 0.02f;
        [Tooltip("A hit is a calorimeter's if its collection's name contains one of these, separated by commas.")]
        public string Calorimeters = "cal, zdc";

        public bool Jets = true;
        public Color JetColour = new Color(1f, 0.55f, 0.1f, 0.55f);
        [Tooltip("The cone's size, ΔR in pseudorapidity and azimuth.")]
        public float JetRadius = 0.7f;
        [Tooltip("GeV: a jet with less is not drawn.")]
        public float JetMinimumGeV = 2f;
        [Tooltip("Electrons and muons folded into jets (off: drawn as themselves).")]
        public bool JetsWithLeptons;
        [Tooltip("A cone is drawn only for a jet of at least this many particles: one track is not a jet.")]
        public int JetLeastParticles = 2;
        [Tooltip("Off: every jet gathers within the same ΔR. On: ΔR = ρ / pT, between 0.1 and ΔR — harder jets narrower.")]
        public bool JetVariableRadius;
        [Tooltip("GeV: the ρ of a variable size, ΔR = ρ / pT.")]
        public float JetRho = 30f;

        [Tooltip("The human figure is left out of the picture. Off by default: it gives the detector its scale, and it is what one walks with.")]
        public bool HideFigure;

        public bool Caption = true;
        public string Title = string.Empty;
        [Tooltip("One line each. {process} {reconstructed} {collisions} {kinematics} {beams} {runevent} {run} {event} {file} {date} {time} {particles} {hits} {view}. A line whose every field is unknown is left out. Without {view}, how the detector is cut or taken apart goes under the title; without {reconstructed}, what the reconstruction took the event for goes under the process; without {collisions}, the colours of the collisions it separated the hits into go under that; without {kinematics} or {beams}, the collision's Q², x, y and its beams go under them.")]
        [TextArea(2, 6)] public string Lines = "{process}\n{reconstructed}\n{collisions}\n{kinematics}\n{beams}\n{runevent}\n{date}\n{file}";
        [Tooltip("The process named when the event does not name one.")]
        public string Process = string.Empty;
        public CaptionCorner Corner = CaptionCorner.TopLeft;
        [Tooltip("Points, on a picture 1080 pixels high; larger pictures scale it.")]
        public float TextSize = 20f;
        public bool InSceneView = true;

        public bool Logo = true;
        [Tooltip("A PNG or JPEG file, anywhere: the project's folder or a full path.")]
        public string LogoPath = string.Empty;
        [Tooltip("Pixels, on a picture 1080 pixels high.")]
        public float LogoHeight = 110f;

        public OutreachLook Copy() => (OutreachLook)MemberwiseClone();
    }

    /// <summary>
    /// The detector shown as experiments show their events to the public: on black, the detector
    /// as tinted glass, tracks in one bright colour, hits as green points, calorimeter energy as
    /// blue towers, jets as orange cones — and a caption with the experiment's logo and what the
    /// event is (process, run and event, when, from which file).
    ///
    /// It changes nothing the user has set up: the style table, the hit colours, the stage's
    /// background are stood in for while it is on, and are as they were when it is off. Works the
    /// same in the editor's views and in play mode; the caption is drawn in the Game view by this
    /// component, and in the Scene view by the editor.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class OutreachDisplay : MonoBehaviour, ISerializationCallbackReceiver
    {
        private static readonly int GlassId = Shader.PropertyToID("_RVGlass"), GlassTintId = Shader.PropertyToID("_RVGlassTint"), GlassFaceId = Shader.PropertyToID("_RVGlassFace");

        [SerializeField] private OutreachLook look = new OutreachLook();

        public OutreachLook Look => look;
        public bool On => look.On && isActiveAndEnabled;

        private static readonly List<OutreachDisplay> active = new List<OutreachDisplay>();

        /// <summary>The one in use, if any — the one switched on, else the last enabled: what the Scene view's caption looks at.</summary>
        public static OutreachDisplay Current
        {
            get
            {
                for (int i = active.Count - 1; i >= 0; i--)
                    if (active[i] != null && active[i].look.On) return active[i];
                return active.Count > 0 ? active[active.Count - 1] : null;
            }
        }

        // What was stood in for, serialized so that it is still known after a script reload or a
        // return from play mode: forgotten there, "off" once put back the outreach colours.
        [SerializeField, HideInInspector] private Color stageBackground;
        [SerializeField, HideInInspector] private bool stageTaken, fieldTaken, fieldWasVisible;

        // Read back — from a scene, a prefab, a copy — rather than made here and now: only a look read back can
        // be one kept before it had its own opacity, luminosity and saturation (AdoptGrade).
        [System.NonSerialized] private bool readBack;

        void ISerializationCallbackReceiver.OnBeforeSerialize() { }
        void ISerializationCallbackReceiver.OnAfterDeserialize() => readBack = true;

        private void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            EventQueue.Published += OnPublished;
            Apply();
        }

#if UNITY_EDITOR
        // A setting changed in the detector's Inspector (its Look, there with all its numbers) is shown at
        // once, as one changed in the outreach panel is: at the editor's next turn, since what Apply does to
        // other objects is not allowed while the Inspector validates.
        private bool applyAsked;

        private void OnValidate()
        {
            if (applyAsked) return;
            applyAsked = true;
            UnityEditor.EditorApplication.update += ApplyOnce;
        }

        private void ApplyOnce()
        {
            UnityEditor.EditorApplication.update -= ApplyOnce;
            applyAsked = false;
            if (this != null && isActiveAndEnabled) { Apply(); UnityEditor.SceneView.RepaintAll(); }
        }
#endif

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            EventQueue.Published -= OnPublished;
            Undo();
            active.Remove(this);
        }

        // The style this display stands in for the user's (TrackLayer.StyleOverride), while it does: only that one is
        // made again for each event shown, never one something else stands in.
        [System.NonSerialized] private ParticleStyleTable styleStood;

        // A new event is shown, before the layers are told of it: a clean collision's stages follow it (CleanStages),
        // and so does its style (Style), so that each event is drawn by what it holds. The user's own filter is not
        // touched: only the clean collision's, while it stands in.
        private void OnPublished(Physics.Event shown)
        {
            if (!look.On || !look.Majestic || !isActiveAndEnabled) return;
            if (clean != null && ReferenceEquals(EventFilter.StandIn, clean)) CleanStages(clean, shown);
            if (styleStood != null && ReferenceEquals(TrackLayer.StyleOverride, styleStood)) TrackLayer.StyleOverride = styleStood = Style(look, shown);
        }

        /// <summary>Takes another look and shows it.</summary>
        public void Set(OutreachLook next)
        {
            next = next ?? new OutreachLook();
            // one kept before a look had its own opacity, luminosity and saturation, in place of one that has
            // them: the picture's stay (the detector's are no longer the glass's to take)
            if (!next.OwnGrade && look != null && look.OwnGrade)
            {
                next.Opacity = look.Opacity;
                next.Luminosity = look.Luminosity;
                next.Saturation = look.Saturation;
                next.OwnGrade = true;
            }
            look = next;
            Apply();
        }

#if UNITY_EDITOR
        // A display newly put on a detector, or one whose numbers were all put back (Reset, in its menu): its
        // look's opacity, luminosity and saturation are its own. (Unity calls this after OnEnable for one newly
        // put on, so AdoptGrade knows a new one by itself; this is for the one put on a detector switched off.)
        private void Reset() => look.OwnGrade = true;
#endif

        /// <summary>Brings what is drawn in line with the look. Call after changing <see cref="Look"/> in place.</summary>
        public void Apply()
        {
            if (!isActiveAndEnabled) return;
            var detector = GetComponent<DetectorRenderer>();
            AdoptGrade(detector);
            if (!look.On)
            {
                Undo();
                return;
            }
            if (detector != null)
            {
                detector.Glass = true;
                detector.StandInLook(look.Opacity, look.Luminosity, look.Saturation);
            }
            Shader.SetGlobalVector(GlassId, new Vector4(1f, look.GlassOpacity, look.LitGlass ? 1f : 0f, look.EdgeGlow));
            Shader.SetGlobalVector(GlassTintId, look.GlassTint);
            Shader.SetGlobalFloat(GlassFaceId, look.FaceOpacity);

            // the clean collision's filter in place of the user's (kept as it was, back when this is off)
            if (look.Majestic)
            {
                // made once while it stands: what is changed in it meanwhile (the Filter page edits it) stays; its
                // stages follow each event shown (OnPublished)
                if (clean == null || EventFilter.StandIn == null || oneStageStands)
                {
                    oneStageStands = false;
                    EventFilter.StandIn = clean = CleanCollision(EventQueue.Current);
                }
            }
            else if (!oneStageStands) TakeFilterBack(); // (the user's own kept to one stage stays: KeepOneStage)
            TrackLayer.StyleOverride = styleStood = Style(look, EventQueue.Current);
            TrackLayer.Glow = true;
            TrackLayer.BeamColour = look.BeamColour;
            HitLayer.ColourOverride = look.HitColour;
            HitLayer.SkipCollections = look.Towers ? Names(look.Calorimeters) : new string[0];
            HitLayer.CleanSegmentation = look.Majestic;

            var stage = GetComponent<DetectorStage>();
            if (stage != null)
            {
                if (!stageTaken)
                {
                    stageBackground = stage.Background;
                    stageTaken = true;
                }
                stage.Background = look.Background;
            }

            OutreachLayer layer = GetComponent<OutreachLayer>();
            if (layer == null)
            {
                layer = gameObject.AddComponent<OutreachLayer>();
                layer.hideFlags = HideFlags.DontSave;
            }
            layer.ShowTowers = look.Towers;
            layer.TowersOfEveryParticle = look.Majestic;
            layer.CleanSegmentation = look.Majestic;
            layer.ShowVertex = look.Majestic;
            layer.VertexPixels = MajesticVertexPixels;
            layer.VertexColour = Color.Lerp(look.TrackColour, Color.white, 0.35f);
            layer.TowersInside = look.TowersInside;
            layer.TowerColour = look.TowerColour;
            layer.TowerMetresPerGeV = look.TowerMetresPerGeV;
            // a clean collision's towers hold every particle of its showers: only the cells with real energy in them, not a cloud of crumbs
            layer.TowerMinimumGeV = look.Majestic ? Mathf.Max(look.TowerMinimumGeV, MajesticLeastTowerGeV) : look.TowerMinimumGeV;
            layer.Calorimeters = Names(look.Calorimeters);
            layer.ShowJets = look.Jets;
            layer.JetColour = look.JetColour;
            layer.JetRadius = look.JetRadius;
            layer.JetMinimumGeV = look.JetMinimumGeV;
            layer.JetsWithLeptons = look.JetsWithLeptons;
            layer.JetLeastParticles = look.JetLeastParticles;
            layer.JetRho = look.JetVariableRadius ? look.JetRho : 0f;
            layer.enabled = true;
            layer.Rebuild();

            ShowFigure(!look.HideFigure);
            FieldVolume field = GetComponent<FieldVolume>();
            if (field != null)
            {
                if (!fieldTaken)
                {
                    fieldWasVisible = field.Visible;
                    fieldTaken = true;
                }
                field.Visible = look.Field && fieldWasVisible;
            }
            ParticleStyleTable.NotifyChanged();
        }

        // A look kept while the detector's opacity, luminosity and saturation did for both looks takes them as
        // its own, once: the picture it gives stays the one it gave. They had been set for its glass (much
        // lighter, stronger colours, nearly solid) — the rows that set them were the outreach look's, and
        // worked only while it was on — and left the plain detector garish: the detector's own are as it is
        // made again, whether the look is on now or off. Said once in the Console, with the numbers.
        // (A display made here and now takes nothing: its look's numbers are its own from the start, and a
        // detector whose opacity was set for the plain look keeps it.)
        private void AdoptGrade(DetectorRenderer detector)
        {
            if (look.OwnGrade) return;
            if (!readBack)
            {
                look.OwnGrade = true;
                return;
            }
            if (detector == null) return;
            look.Opacity = detector.Opacity;
            look.Luminosity = detector.Luminosity;
            look.Saturation = detector.Saturation;
            look.OwnGrade = true;
            if (detector.GradeIsAsMade) return;
            detector.GradeAsMade();
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "RootView: the outreach look of '{0}' now keeps its own opacity, luminosity and saturation ({1:0.###} / {2:0.###} / {3:0.###}, as they were set for it), and the detector without the look is as it is made again ({4} / {5} / {6}). Nothing changes in the outreach picture; save the scene to keep it so.",
                name, look.Opacity, look.Luminosity, look.Saturation, DetectorRenderer.OpacityAsMade, DetectorRenderer.LuminosityAsMade, DetectorRenderer.SaturationAsMade), this);
        }

        // Everything back as the user had it.
        private void Undo()
        {
            var detector = GetComponent<DetectorRenderer>();
            if (detector != null)
            {
                detector.Glass = false;
                detector.TakeLookBack();
            }
            Shader.SetGlobalVector(GlassId, Vector4.zero);
            bool was = TrackLayer.StyleOverride != null;
            TrackLayer.StyleOverride = null;
            styleStood = null;
            TrackLayer.Glow = false;
            TrackLayer.BeamColour = Color.clear;
            HitLayer.ColourOverride = Color.clear;
            HitLayer.SkipCollections = new string[0];
            HitLayer.CleanSegmentation = false;
            TakeFilterBack();
            var stage = GetComponent<DetectorStage>();
            if (stage != null && stageTaken) stage.Background = stageBackground;
            stageTaken = false;
            OutreachLayer layer = GetComponent<OutreachLayer>();
            if (layer != null) layer.enabled = false;
            ShowFigure(true);
            FieldVolume field = GetComponent<FieldVolume>();
            if (field != null && fieldTaken) field.Visible = fieldWasVisible;
            fieldTaken = false;
            if (was) ParticleStyleTable.NotifyChanged();
        }

        // The filter the clean collision stands in with, while it does.
        private static EventFilter clean;
        // Whether what stands in is a copy of the user's own filter kept to one stage (KeepOneStage), not the clean collision's.
        private static bool oneStageStands;

        private static void TakeFilterBack()
        {
            // (what stands in may have been replaced meanwhile, "Show all" say: it goes all the same; nothing
            // but this look stands a filter in)
            EventFilter.StandIn = null;
            clean = null;
            oneStageStands = false;
        }

        /// <summary>
        /// One stage at a time under the look, for the public (named in its caption: the generator's truth, a
        /// simulation and a reconstruction drawn together would be taken for one picture) — in a copy of the
        /// user's filter, which stands in for it while the look is on: the user's own keeps its stages, and is
        /// back as it was when the look goes. Where a filter stands in already (the clean collision's, or that
        /// copy), that one is kept to one stage; but the clean collision's picture of what was measured is one picture
        /// already (<see cref="CleanStages"/>), and with all three stages it is brought back to that picture. True if what
        /// is drawn changed (the layers are told).
        /// </summary>
        public static bool KeepOneStage(Physics.Event e)
        {
            if (EventFilter.StandIn != null)
            {
                EventFilter standing = EventFilter.StandIn;
                if (ReferenceEquals(standing, clean) && MeasuredOnly(e))
                {
                    // the generator's collision with the hits its reconstruction measured: what a clean collision shows of a
                    // frame; with the simulation switched on too (it holds nothing here), brought back to that picture rather
                    // than to the reconstruction alone, whose tracks it leaves out (Style)
                    if (standing.Generator && !standing.Simulation && standing.Reconstruction) return false;
                    if (standing.StagesShown == 3)
                    {
                        CleanStages(standing, e);
                        EventFilter.NotifyChanged();
                        return true;
                    }
                }
                if (!standing.KeepOneStage(e)) return false;
                EventFilter.NotifyChanged();
                return true;
            }
            EventFilter own = EventFilter.Own;
            if (own.StagesShown <= 1 || (!own.Reconstruction && own.StagesShown == 2)) return false; // one picture already: nothing to stand in for
            EventFilter copy = JsonUtility.FromJson<EventFilter>(JsonUtility.ToJson(own));
            if (copy == null || !copy.KeepOneStage(e)) return false;
            oneStageStands = true;
            EventFilter.StandIn = copy; // (tells the layers)
            return true;
        }

        /// <summary>
        /// The filter of a clean collision: the particles from the vertex alone — no shower, no particle
        /// the detector made — above a transverse momentum that keeps them from curling up in the field;
        /// the generation and its simulation, not the reconstruction; and only what happens about the
        /// collision's time, which leaves out the background a time frame lays over it. The beams stay.
        /// </summary>
        public static EventFilter CleanCollision()
        {
            var filter = new EventFilter { PrimariesOnly = true, TimeWindow = true, TimeAtImpact = true, TimeHalfWidth = 50 };
            filter.ShowWhatHappened();
            foreach (QuantityRange range in filter.Ranges)
                if (range.Quantity == "pT")
                {
                    range.On = true;
                    range.Min = MajesticLeastPt;
                    range.Max = 1e6;
                }
            return filter;
        }

        /// <summary>The filter of a clean collision with its stages for an event (<see cref="CleanStages"/>).</summary>
        public static EventFilter CleanCollision(Physics.Event shown)
        {
            EventFilter filter = CleanCollision();
            CleanStages(filter, shown);
            return filter;
        }

        /// <summary>
        /// Sets a clean collision's stages for the event shown, and nothing else of its filter: the generator's
        /// interaction and the simulation's transport (<see cref="EventFilter.ShowWhatHappened"/>); or, for an event
        /// shown by what was measured (<see cref="MeasuredOnly"/>), the generator's interaction and the reconstruction:
        /// its hits are the collision measured, the generator's primaries its tracks from the vertex. (Its simulation
        /// holds nothing a clean collision draws then: no hits, and particles made in the detector.) True if a stage changed.
        /// </summary>
        public static bool CleanStages(EventFilter filter, Physics.Event shown)
        {
            if (filter == null) return false;
            bool measured = MeasuredOnly(shown);
            bool changed = !filter.Generator || filter.Simulation == measured || filter.Reconstruction != measured;
            if (measured)
            {
                filter.Generator = filter.Reconstruction = true;
                filter.Simulation = false;
            }
            else filter.ShowWhatHappened();
            return changed;
        }

        // Whether the event last asked about is shown by what was measured: asked for every event shown, and by the caption.
        private static Physics.Event measuredOf;
        private static bool measuredOnly;

        /// <summary>
        /// Whether a clean collision shows an event by what was measured: it holds a reconstruction's hits and no simulated
        /// hit — a time frame of an experiment's reconstruction read alone, whose simulation is not in its file.
        /// </summary>
        public static bool MeasuredOnly(Physics.Event e)
        {
            if (e == null || e.IsEmpty) return false;
            if (ReferenceEquals(e, measuredOf)) return measuredOnly;
            bool reconstructed = false, simulated = false;
            HitTable hits = e.Hits;
            for (int i = 0; i < hits.Count && !simulated; i++)
            {
                if (hits.Stage[i] == Stage.Reconstruction) reconstructed = true;
                else if (hits.Stage[i] == Stage.Simulation) simulated = true;
            }
            measuredOf = e;
            return measuredOnly = reconstructed && !simulated;
        }

        // Whether an event holds primaries of its own collision from the generator (not background merged into it):
        // the tracks a clean collision draws the collision with, from its vertex.
        private static bool HoldsOwnPrimaries(Physics.Event e)
        {
            if (e == null) return false;
            ParticleTable p = e.Particles;
            for (int i = 0; i < p.Count; i++)
                if (p.Stage[i] == Stage.Generator && p.Status[i] == ParticleStatus.Primary && !p.IsBackground(i)) return true;
            return false;
        }

        /// <summary>GeV: a particle from the vertex with less transverse momentum curls up in a solenoid's field instead of reaching out; left out of a clean collision.</summary>
        public const double MajesticLeastPt = 0.1;

        /// <summary>The vertex point's glow across, in the view's pixels; its white core is an eighth of it.</summary>
        public const float MajesticVertexPixels = 80f;

        /// <summary>GeV: the least a tower of a clean collision holds.</summary>
        public const float MajesticLeastTowerGeV = 0.3f;

        private void ShowFigure(bool show)
        {
            ScaleFigure figure = GetComponentInChildren<ScaleFigure>(true);
            if (figure == null) return;
            foreach (Renderer part in figure.GetComponentsInChildren<Renderer>(true))
                if (part != null) part.enabled = show;
        }

        private static string[] Names(string list)
        {
            var names = new List<string>();
            foreach (string one in (list ?? string.Empty).Split(','))
                if (one.Trim().Length > 0) names.Add(one.Trim());
            return names.ToArray();
        }

        /// <summary>The style tracks are drawn with in the outreach look: one colour for charged particles; neutral ones faint and dashed, or not at all.</summary>
        public static ParticleStyleTable Style(OutreachLook look) => Style(look, null);

        /// <summary>
        /// The style tracks are drawn with in the outreach look, for the event shown (<see cref="Style(OutreachLook)"/>).
        /// A clean collision of what was measured (<see cref="MeasuredOnly"/>) draws the collision's tracks with the
        /// generator's primaries, from its vertex and at its time: the reconstruction's tracks and particles, which
        /// would draw it a second time, are left out (its hits stay). Without such primaries they are drawn.
        /// </summary>
        public static ParticleStyleTable Style(OutreachLook look, Physics.Event shown)
        {
            // a clean collision's few tracks drawn wider, so that each reads on its own
            float width = look.Majestic ? Mathf.Max(5f, 2.5f * look.TrackWidth) : look.TrackWidth;
            var rules = new List<StyleRule>
            {
                new StyleRule { Name = "neutral", Charge = ChargeSign.Neutral, Colour = look.NeutralColour, Width = Mathf.Max(0.5f, 0.7f * width), LineStyle = 2, Visible = look.Neutrals },
                // The generated particles' paths: solid, in a colour of their own (white), so that they read as tracks and are told from the simulated ones.
                new StyleRule { Name = "generator", OneStage = true, Stage = Stage.Generator, Colour = look.GeneratedColour.a > 0 ? look.GeneratedColour : look.TrackColour, Width = width },
            };
            if (look.Majestic && MeasuredOnly(shown) && HoldsOwnPrimaries(shown))
                rules.Insert(0, new StyleRule { Name = "reconstructed", OneStage = true, Stage = Stage.Reconstruction, Colour = look.TrackColour, Width = width, Visible = false });
            return new ParticleStyleTable
            {
                Name = "Outreach",
                Rules = rules,
                Default = new StyleRule { Name = "charged", Colour = look.TrackColour, Width = width },
            };
        }

        // The Scene view's camera is cleared to the editor's own background colour; for this look it is the look's.
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (!look.On || camera.cameraType != CameraType.SceneView) return;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = look.Background;
        }

        // ---- the caption -------------------------------------------------------------------------

        /// <summary>
        /// Where something else is drawn over the game (the play panel), in screen pixels from the top
        /// left: the caption keeps to the side of it rather than writing over it. Empty: nothing there.
        /// </summary>
        public static Rect KeepClearOf;

        private void OnGUI()
        {
            if (!look.On || !look.Caption) return;
            // Game view only: the Scene view's caption is the editor's.
            var area = new Rect(0, 0, Screen.width, Screen.height);
            if (KeepClearOf.width > 0f)
            {
                // the caption's corner beside the panel: its left corners move to the panel's right
                bool left = look.Corner == CaptionCorner.TopLeft || look.Corner == CaptionCorner.BottomLeft;
                if (left) area.xMin = Mathf.Min(KeepClearOf.xMax, Screen.width * 0.6f);
            }
            DrawCaption(area, Mathf.Max(0.5f, Screen.height / 1080f), look);
        }

        private static Texture2D logo;
        private static string logoFrom, logoAsked;
        private static float logoLooked;
        private static DateTime logoWritten;
        private static GUIStyle titleStyle, lineStyle;

        internal static void Release()
        {
            if (logo != null) DestroyImmediate(logo);
            logo = null;
            logoFrom = logoAsked = null;
        }

        /// <summary>The logo file as a texture; null if there is none or it cannot be read. Read again when the file changes.</summary>
        public static Texture2D LoadLogo(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            // Drawn with at every pass of the caption, several a frame: the file is looked at again once a second, not each time.
            float now = Time.realtimeSinceStartup;
            if (logo != null && logoAsked == path && now - logoLooked < 1f && now >= logoLooked) return logo;
            string full = Path.IsPathRooted(path) ? path : Path.Combine(Directory.GetCurrentDirectory(), path);
            if (!File.Exists(full)) return null;
            logoAsked = path;
            logoLooked = now;
            DateTime written = File.GetLastWriteTimeUtc(full);
            if (logo != null && logoFrom == full && logoWritten == written) return logo;
            if (logo == null) logo = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, name = "Outreach logo" };
            if (!logo.LoadImage(File.ReadAllBytes(full))) return null;
            logo.filterMode = FilterMode.Bilinear;
            logoFrom = full;
            logoWritten = written;
            return logo;
        }

        /// <summary>What the caption says about an event, line by line.</summary>
        public static List<string> CaptionLines(OutreachLook look, Physics.Event shown, double clock)
        {
            var lines = new List<string>();
            EventHeader header = shown != null ? shown.Header : default;
            bool any = shown != null && !shown.IsEmpty;
            // what the event's file names, else what its particles' statuses say (Truth), else the look's own
            string process = any ? Truth.ProcessLine(shown) : string.Empty;
            if (process.Length == 0 && !string.IsNullOrEmpty(look.Process)) process = "Process: " + look.Process;
            // what the experiment's reconstruction took it for, when its file says (a classifier's verdict)
            string reconstructed = any ? Verdict.Of(shown)?.Line ?? string.Empty : string.Empty;
            // the colours of the collisions it separated the hits into, when the look draws them so
            string collisions = any ? CaptionCollisions(look, shown) : string.Empty;
            // the collision's true kinematics and beams, from the generator's record (none for a particle gun)
            Kinematics kinematics = any ? Kinematics.Of(shown) : null;
            string file = any ? SourceInShort(header.Source) : string.Empty;
            long number = header.Number != 0 ? header.Number : header.Entry;
            string run = any && header.Run != 0 ? "Run " + header.Run : string.Empty;
            string eventNumber = any && number >= 0 ? number.ToString() : string.Empty;
            string runEvent = eventNumber.Length == 0 ? run : (run.Length > 0 ? run + "  ·  " : string.Empty) + "Event " + eventNumber;
            string date = any && header.Timestamp > 0 ? DateTimeOffset.FromUnixTimeSeconds(header.Timestamp).UtcDateTime.ToString("yyyy-MM-dd  HH:mm:ss") + " UTC" : string.Empty;
            string time = any && shown.TimeMax > shown.TimeMin ? $"t = {clock - shown.TimeMin:F1} ns" : string.Empty;
            string view = ViewDescription(), stage = StageDescription(shown);
            if (stage.Length > 0) view = view.Length > 0 ? stage + "  ·  " + view : stage;
            var fields = new Dictionary<string, string>
            {
                { "{process}", process }, { "{runevent}", runEvent }, { "{run}", any && header.Run != 0 ? header.Run.ToString() : string.Empty },
                { "{event}", eventNumber }, { "{file}", file }, { "{date}", date }, { "{time}", time },
                { "{particles}", any ? shown.Particles.Count + " particles" : string.Empty }, { "{hits}", any && shown.Hits.Count > 0 ? shown.Hits.Count + " hits" : string.Empty },
                { "{view}", view }, { "{reconstructed}", reconstructed }, { "{collisions}", collisions },
                { "{kinematics}", kinematics?.Line ?? string.Empty }, { "{beams}", kinematics?.Beams ?? string.Empty },
            };
            string text = look.Lines ?? string.Empty;
            // How the detector is shown is said under the title unless the lines place it themselves:
            // a cut or taken-apart detector is never shown to the public as if it were whole.
            if (text.IndexOf("{view}", StringComparison.Ordinal) < 0 && view.Length > 0) lines.Add(view);
            // Lines written before there was a verdict to say: it goes under the process.
            if (text.IndexOf("{reconstructed}", StringComparison.Ordinal) < 0 && reconstructed.Length > 0)
            {
                int at = text.IndexOf("{process}", StringComparison.Ordinal);
                int end = at < 0 ? -1 : text.IndexOf('\n', at);
                text = at < 0 ? "{reconstructed}\n" + text : end < 0 ? text + "\n{reconstructed}" : text.Insert(end + 1, "{reconstructed}\n");
            }
            // Lines written before the kinematics were worked out: they go under the process and the verdict.
            if (text.IndexOf("{kinematics}", StringComparison.Ordinal) < 0 && text.IndexOf("{beams}", StringComparison.Ordinal) < 0 && kinematics != null)
            {
                int at = Math.Max(text.IndexOf("{process}", StringComparison.Ordinal), text.IndexOf("{reconstructed}", StringComparison.Ordinal));
                int end = at < 0 ? -1 : text.IndexOf('\n', at);
                const string Block = "{kinematics}\n{beams}";
                text = at < 0 ? Block + "\n" + text : end < 0 ? text + "\n" + Block : text.Insert(end + 1, Block + "\n");
            }
            // Lines written before the collisions' colours were said: they go under what the reconstruction took the
            // event for (else under the process), where they are read with it.
            if (text.IndexOf("{collisions}", StringComparison.Ordinal) < 0 && collisions.Length > 0)
            {
                int at = text.IndexOf("{reconstructed}", StringComparison.Ordinal);
                if (at < 0) at = text.IndexOf("{process}", StringComparison.Ordinal);
                int end = at < 0 ? -1 : text.IndexOf('\n', at);
                text = at < 0 ? "{collisions}\n" + text : end < 0 ? text + "\n{collisions}" : text.Insert(end + 1, "{collisions}\n");
            }
            foreach (string raw in text.Replace("\r", string.Empty).Split('\n'))
            {
                string line = raw;
                bool hadField = false, anyKnown = false;
                foreach (KeyValuePair<string, string> field in fields)
                {
                    if (line.IndexOf(field.Key, StringComparison.Ordinal) < 0) continue;
                    hadField = true;
                    anyKnown |= field.Value.Length > 0;
                    line = line.Replace(field.Key, field.Value);
                }
                line = line.Trim();
                if (line.Length == 0 || (hadField && !anyKnown)) continue;
                lines.Add(line);
            }
            return lines;
        }

        /// <summary>
        /// Where an event comes from, as the public is told it: each of its steps by its name alone, "plain.root
        /// · Geant4" for "Collision from /data/plain.root + Geant4 11.4.3 FTFP_BERT". A file is said by its name
        /// without its folders nor what was taken from it; Geant4 without its version and physics list (the
        /// Events list's tooltip has them).
        /// </summary>
        public static string SourceInShort(string source)
        {
            if (string.IsNullOrEmpty(source)) return string.Empty;
            var parts = new List<string>();
            foreach (string step in source.Split(new[] { " + " }, StringSplitOptions.RemoveEmptyEntries))
            {
                string part = System.Text.RegularExpressions.Regex.Replace(step.Trim(), @"^Geant4 \d[\d.]*( \S+)?$", "Geant4");
                int from = part.IndexOf(" from ", StringComparison.Ordinal);
                if (from >= 0) part = part.Substring(from + " from ".Length).Trim();
                if (part.IndexOf('/') >= 0 || part.IndexOf('\\') >= 0) part = Path.GetFileName(part);
                if (part.Length > 0) parts.Add(part);
            }
            return string.Join("  ·  ", parts);
        }

        /// <summary>How the detector shown is cut or taken apart, in words ("Sectional view, 111° open · Exploded view"); empty when it is whole.</summary>
        public static string ViewDescription()
        {
            DetectorView view = null;
            foreach (DetectorRenderer one in DetectorRenderer.All)
                if (one != null && one.GetComponent<DetectorView>() is DetectorView v) view = v;
            if (view == null) return string.Empty;
            var parts = new List<string>();
            if (view.Sectional)
                parts.Add(view.SectionIsPlane ? "Sectional view, half cut away" : $"Sectional view, {view.OpeningDegrees:F0}° open");
            if (view.CameraCut) parts.Add("Cut in front of the camera");
            if (view.Exploded) parts.Add("Exploded view");
            return string.Join("  ·  ", parts);
        }

        /// <summary>Which stage of the event is shown, in words for the public ("Reconstructed event", "Simulated event (Geant4)"); empty if none or several.</summary>
        public static string StageDescription(Physics.Event shown)
        {
            EventFilter f = EventFilter.Current;
            // The generator's interaction with the simulation's transport is one picture: the simulated event.
            if (f.Generator && f.Simulation && !f.Reconstruction)
                return "Simulated event" + (shown != null && !string.IsNullOrEmpty(shown.Header.Source) && shown.Header.Source.StartsWith("Geant4") ? " (Geant4)" : "");
            if (f.StagesShown == 0) return string.Empty;
            // Several stages over one another: said, so that nobody takes the one for the other.
            // (Only when a reconstruction really is drawn over something else of the event.)
            if (f.StagesShown != 1)
            {
                if (shown == null || shown.IsEmpty || !f.Reconstruction) return string.Empty;
                string observed = Observed(shown);
                return observed.Contains(" + ") && observed.EndsWith("reconstructed", StringComparison.Ordinal) ? observed + ", overlaid" : string.Empty;
            }
            if (f.Reconstruction) return "Reconstructed event";
            if (f.Simulation) return "Simulated event" + (shown != null && !string.IsNullOrEmpty(shown.Header.Source) && shown.Header.Source.StartsWith("Geant4") ? " (Geant4)" : "");
            return "Generated event (before the detector)";
        }

        // Which stages the event last asked about holds: an event's items do not change once it is made, and the
        // caption asks on every frame.
        private static Physics.Event heldBy;
        private static readonly bool[] held = new bool[3];

        private static bool Holds(Physics.Event shown, Stage stage)
        {
            if (!ReferenceEquals(shown, heldBy))
            {
                for (int k = 0; k < held.Length; k++)
                {
                    var s = (Stage)k;
                    held[k] = shown.Count(ItemKind.Particle, s) > 0 || shown.Count(ItemKind.Hit, s) > 0 || shown.Count(ItemKind.Track, s) > 0 || shown.Count(ItemKind.Cluster, s) > 0;
                }
                heldBy = shown;
            }
            return held[(int)stage];
        }

        /// <summary>
        /// What is being looked at, in words that always say something: the stages that are switched on and that
        /// the event holds ("Generated + simulated + reconstructed"), or why there is nothing.
        /// </summary>
        public static string Observed(Physics.Event shown)
        {
            EventFilter f = EventFilter.Current;
            if (shown == null || shown.IsEmpty) return "No event";
            bool Has(Stage s) => Holds(shown, s);
            var parts = new List<string>();
            if (f.Generator && Has(Stage.Generator)) parts.Add("generated");
            if (f.Simulation && Has(Stage.Simulation)) parts.Add("simulated");
            if (f.Reconstruction && Has(Stage.Reconstruction)) parts.Add("reconstructed");
            if (parts.Count == 0) return f.StagesShown == 0 ? "Nothing: every stage is switched off" : "Nothing: the event holds none of the stages switched on";
            string said = string.Join(" + ", parts);
            return char.ToUpperInvariant(said[0]) + said.Substring(1);
        }

        /// <summary>A colour the outreach look draws reconstructed hits in by the collision their reconstruction put them in.</summary>
        public readonly struct CollisionColour
        {
            /// <summary>The collision's number as said: "1", "2", "3" ("3+" when later ones share its colour); or "rejected".</summary>
            public readonly string Name;
            /// <summary>The collision's number, 3 for the third and later; 0 for what was rejected.</summary>
            public readonly int Slot;
            public readonly Color Colour;
            /// <summary>How many of the event's reconstructed hits it holds.</summary>
            public readonly int Hits;

            public CollisionColour(string name, int slot, Color colour, int hits)
            {
                Name = name;
                Slot = slot;
                Colour = colour;
                Hits = hits;
            }
        }

        /// <summary>
        /// The colours the outreach look draws an event's reconstructed hits and towers in by the collision its
        /// reconstruction separated them into (<see cref="Verdict"/>, <see cref="HitLayer.SlotColour"/>): the first, the
        /// second, the third and later, and what it rejected — those the event has, in that order, with how many hits
        /// each holds. Empty when they are not drawn so: no segmentation, or the reconstruction not shown.
        /// </summary>
        public static List<CollisionColour> CollisionColours(Physics.Event shown)
        {
            var colours = new List<CollisionColour>();
            if (shown == null || shown.IsEmpty || !EventFilter.Current.Reconstruction) return colours;
            int[] held = SlotCounts(shown);
            if (held == null) return colours;
            for (int slot = 1; slot <= 3; slot++)
            {
                int hits = slot < 3 ? held[slot] : held[3] + held[4];
                if (hits > 0) colours.Add(new CollisionColour(slot < 3 || held[4] == 0 ? slot.ToString() : "3+", slot, HitLayer.SlotColour(slot), hits));
            }
            if (held[0] > 0) colours.Add(new CollisionColour("rejected", 0, HitLayer.SlotColour(0), held[0]));
            return colours;
        }

        /// <summary>
        /// "The GNN's collisions: 1 · 2 · rejected": the colours of <see cref="CollisionColours"/> in words, with what made
        /// them as the experiment's layout names it ("The reconstruction's collisions: …" when it names nothing); empty
        /// when the event's hits are not drawn by their collision. The caption draws it with each colour beside its name.
        /// </summary>
        public static string CollisionsLine(Physics.Event shown)
        {
            List<CollisionColour> colours = CollisionColours(shown);
            if (colours.Count == 0) return string.Empty;
            var names = new List<string>();
            foreach (CollisionColour c in colours) names.Add(c.Name);
            return CollisionsWords(shown) + " " + string.Join("  ·  ", names);
        }

        // The collisions' line of a look's caption: said while the look is on, whose picture it describes (the plain look
        // draws the hits otherwise, and a look that is off draws no caption).
        private static string CaptionCollisions(OutreachLook look, Physics.Event shown) => look.On ? CollisionsLine(shown) : string.Empty;

        /// <summary>"The GNN's collisions:", the words before the colours of <see cref="CollisionsLine"/>: what made the segmentation as the layout names it.</summary>
        public static string CollisionsWords(Physics.Event shown)
        {
            string by = Verdict.Of(shown)?.By ?? string.Empty;
            return "The " + (by.Length > 0 ? by : "reconstruction") + "'s collisions:";
        }

        // How many of an event's reconstructed hits its segmentation rejected (0) and put in the first, second, third and
        // a later collision (1 to 4); null without a segmentation. Kept for the event and the layout last asked about:
        // the caption asks on every frame.
        private static Physics.Event countedOf;
        private static VerdictLayout countedWith;
        private static int[] counted;

        private static int[] SlotCounts(Physics.Event e)
        {
            if (ReferenceEquals(e, countedOf) && ReferenceEquals(Verdict.Layout, countedWith)) return counted;
            countedOf = e;
            countedWith = Verdict.Layout;
            counted = null;
            Verdict verdict = Verdict.Of(e);
            if (verdict == null || !verdict.HasSegmentation) return null;
            var held = new int[5];
            HitTable hits = e.Hits;
            for (int i = 0; i < hits.Count; i++)
            {
                if (hits.Stage[i] != Stage.Reconstruction) continue;
                int slot = verdict.SlotOf(e, i);
                if (slot >= 0) held[Math.Min(slot, 4)]++;
            }
            return counted = held;
        }

        /// <summary>Draws the logo and the caption in a corner of an area of the screen (IMGUI, points).</summary>
        public static void DrawCaption(Rect area, float scale, OutreachLook look)
        {
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, richText = false, wordWrap = false, clipping = TextClipping.Overflow };
                lineStyle = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = false, clipping = TextClipping.Overflow };
                // White, so that GUI.color says the colour.
                titleStyle.normal.textColor = lineStyle.normal.textColor = Color.white;
            }
            titleStyle.fontSize = Mathf.RoundToInt(look.TextSize * 1.3f * scale);
            lineStyle.fontSize = Mathf.RoundToInt(look.TextSize * scale);
            bool right = look.Corner == CaptionCorner.TopRight || look.Corner == CaptionCorner.BottomRight;
            bool bottom = look.Corner == CaptionCorner.BottomLeft || look.Corner == CaptionCorner.BottomRight;
            titleStyle.alignment = lineStyle.alignment = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;

            var rows = new List<(string text, GUIStyle style, Color colour, bool key)>();
            // a scene of one experiment names it, whatever the user's look says elsewhere
            ExperimentScene experiment = ExperimentScene.OfActiveScene();
            string title = experiment != null && !string.IsNullOrEmpty(experiment.CaptionTitle) ? experiment.CaptionTitle : look.Title;
            if (!string.IsNullOrEmpty(title)) rows.Add((title, titleStyle, Color.white, false));
            // the collisions' line is drawn with a square of each colour before its name
            Physics.Event shown = EventQueue.Current;
            string keyLine = CaptionCollisions(look, shown);
            List<CollisionColour> key = keyLine.Length > 0 ? CollisionColours(shown) : null;
            string keyWords = key != null ? CollisionsWords(shown) : string.Empty;
            foreach (string line in CaptionLines(look, shown, EventQueue.Clock)) rows.Add((line, lineStyle, new Color(0.86f, 0.89f, 0.95f), key != null && line == keyLine));

            Texture2D picture = look.Logo ? LoadLogo(look.LogoPath) : null;
            float margin = 24f * scale, gap = 6f * scale;
            float logoHeight = picture != null ? look.LogoHeight * scale : 0f;
            float logoWidth = picture != null ? logoHeight * picture.width / Mathf.Max(1, picture.height) : 0f;
            float height = logoHeight + (picture != null && rows.Count > 0 ? 2f * gap : 0f);
            float width = logoWidth;
            foreach (var row in rows)
            {
                Vector2 size = row.key ? KeySize(keyWords, key, row.style) : row.style.CalcSize(new GUIContent(row.text));
                height += size.y;
                width = Mathf.Max(width, size.x);
            }
            float x = right ? area.xMax - margin - width : area.x + margin;
            float y = bottom ? area.yMax - margin - height : area.y + margin;

            if (picture != null)
            {
                GUI.DrawTexture(new Rect(right ? x + width - logoWidth : x, y, logoWidth, logoHeight), picture, ScaleMode.ScaleToFit, true);
                y += logoHeight + 2f * gap;
            }
            Color before = GUI.color;
            foreach (var row in rows)
            {
                if (row.key)
                {
                    y += DrawKey(new Rect(x, y, width, 0f), right, keyWords, key, row.style, row.colour, scale);
                    continue;
                }
                var content = new GUIContent(row.text);
                float rowHeight = row.style.CalcSize(content).y;
                Shadowed(new Rect(x, y, width, rowHeight), content, row.style, row.colour, scale);
                y += rowHeight;
            }
            GUI.color = before;
        }

        // Of the collisions' line's height: the room before each colour, its square, and the room between the square and its name.
        private const float KeyGap = 0.6f, KeySquare = 0.5f, KeyNameGap = 0.25f;

        // The collisions' line of the caption: its words, then each colour's square and name, side by side.
        private static Vector2 KeySize(string words, List<CollisionColour> key, GUIStyle style)
        {
            Vector2 size = style.CalcSize(new GUIContent(words));
            foreach (CollisionColour c in key)
                size.x += (KeyGap + KeySquare + KeyNameGap) * size.y + style.CalcSize(new GUIContent(c.Name)).x;
            return size;
        }

        // Draws the collisions' line from the top of a rect, at its right end for a caption on the right; its height.
        private static float DrawKey(Rect rect, bool right, string words, List<CollisionColour> key, GUIStyle style, Color colour, float scale)
        {
            Vector2 size = KeySize(words, key, style);
            float line = size.y, side = KeySquare * line;
            float x = right ? rect.xMax - size.x : rect.x;
            var said = new GUIContent(words);
            float wordsWidth = style.CalcSize(said).x;
            Shadowed(new Rect(x, rect.y, wordsWidth, line), said, style, colour, scale);
            x += wordsWidth;
            foreach (CollisionColour c in key)
            {
                x += KeyGap * line;
                var square = new Rect(x, rect.y + 0.5f * (line - side), side, side);
                var opaque = new Color(c.Colour.r, c.Colour.g, c.Colour.b, 1f);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(new Rect(square.x + 1.5f * scale, square.y + 1.5f * scale, side, side), Texture2D.whiteTexture);
                GUI.color = opaque;
                GUI.DrawTexture(square, Texture2D.whiteTexture);
                x += side + KeyNameGap * line;
                var name = new GUIContent(c.Name);
                float nameWidth = style.CalcSize(name).x;
                Shadowed(new Rect(x, rect.y, nameWidth, line), name, style, opaque, scale);
                x += nameWidth;
            }
            return line;
        }

        // A line of the caption in its colour, over a soft shadow that keeps it legible over a bright track.
        private static void Shadowed(Rect rect, GUIContent content, GUIStyle style, Color colour, float scale)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.Label(new Rect(rect.x + 1.5f * scale, rect.y + 1.5f * scale, rect.width, rect.height), content, style);
            GUI.color = colour;
            GUI.Label(rect, content, style);
        }
    }
}
