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

        // (A look kept before had a "Majestic" switch here: read back, it is left out and the light takes its default.)
        [Tooltip("A light where the collision happens: 0 none, 1 the strongest, brighter and larger. It flashes when the clock reaches the collision and stays lit after, as a steady glow.")]
        [Range(0f, 1f)] public float Light = OutreachLayer.DefaultLight;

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
        [Tooltip("One line each. {process} {reconstructed} {collisions} {kinematics} {beams} {runevent} {run} {event} {file} {date} {time} {particles} {hits} {view}. A line whose every field is unknown is left out. Without {view}, how the detector is cut or taken apart goes under the title; without {reconstructed}, what the reconstruction took the event for goes under the process; without {collisions}, the key of the colours its segmentation into collisions is drawn in goes under that; without {kinematics} or {beams}, the collision's Q², x, y and its beams go under them.")]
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
    /// blue towers, jets as orange cones, a light where the collision happens — and a caption saying
    /// what the event is (process, run and event, when, from which file), the experiment's logo under it.
    /// What is drawn is what the user's own filter shows, the stage highlighted in its colours
    /// (<see cref="StageColours.Highlight"/>).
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
            Undo();
            active.Remove(this);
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

        /// <summary>
        /// Sets the light's strength (<see cref="OutreachLook.Light"/>) and draws the light again, alone: what a slider
        /// dragged calls, without building the rest of the picture again.
        /// </summary>
        public void SetLight(float light)
        {
            look.Light = Mathf.Clamp01(light);
            if (!On) return;
            OutreachLayer layer = GetComponent<OutreachLayer>();
            if (layer == null || !layer.enabled) return;
            layer.Light = look.Light;
            layer.RebuildLight();
        }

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

            // what is drawn is what the user's own filter shows; the look stands in for the style alone
            TrackLayer.StyleOverride = Style(look);
            TrackLayer.Glow = true;
            TrackLayer.BeamColour = look.BeamColour;
            HitLayer.ColourOverride = look.HitColour;
            HitLayer.SkipCollections = look.Towers ? Names(look.Calorimeters) : new string[0];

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
            layer.Light = Mathf.Clamp01(look.Light);
            layer.LightColour = Color.Lerp(look.TrackColour, Color.white, 0.35f);
            layer.TowersInside = look.TowersInside;
            layer.TowerColour = look.TowerColour;
            layer.TowerMetresPerGeV = look.TowerMetresPerGeV;
            layer.TowerMinimumGeV = look.TowerMinimumGeV;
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
            TrackLayer.Glow = false;
            TrackLayer.BeamColour = Color.clear;
            HitLayer.ColourOverride = Color.clear;
            HitLayer.SkipCollections = new string[0];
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
        public static ParticleStyleTable Style(OutreachLook look)
        {
            float width = look.TrackWidth;
            var rules = new List<StyleRule>
            {
                new StyleRule { Name = "neutral", Charge = ChargeSign.Neutral, Colour = look.NeutralColour, Width = Mathf.Max(0.5f, 0.7f * width), LineStyle = 2, Visible = look.Neutrals },
                // The generated particles' paths: solid, in a colour of their own (white), so that they read as tracks and are told from the simulated ones.
                new StyleRule { Name = "generator", OneStage = true, Stage = Stage.Generator, Colour = look.GeneratedColour.a > 0 ? look.GeneratedColour : look.TrackColour, Width = width },
            };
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
            // (the eye in the Hierarchy hiding the detector leaves the Scene view its own background)
            if (!look.On || camera.cameraType != CameraType.SceneView || SceneViewVisibility.HiddenFrom(camera, gameObject)) return;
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

        /// <summary>
        /// The logo file the caption draws: the user's own if they chose one, else the one the scene of an
        /// experiment names (<see cref="ExperimentScene.CaptionLogo"/>); empty if neither.
        /// </summary>
        public static string LogoOf(OutreachLook look, ExperimentScene experiment)
        {
            if (look != null && !string.IsNullOrEmpty(look.LogoPath)) return look.LogoPath;
            return experiment != null && !string.IsNullOrEmpty(experiment.CaptionLogo) ? experiment.CaptionLogo : string.Empty;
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
            // With its mipmaps: a logo file many times the height it is drawn at is drawn smooth, not grainy.
            if (logo == null) logo = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, name = "Outreach logo" };
            if (!logo.LoadImage(File.ReadAllBytes(full))) return null;
            logo.filterMode = FilterMode.Trilinear;
            logo.wrapMode = TextureWrapMode.Clamp;
            logoFrom = full;
            logoWritten = written;
            return logo;
        }

        // A run number a file says: neither 0 nor a 32-bit field left at -1 (4294967295 read unsigned).
        private static bool RunSaid(long run) => run > 0 && run != uint.MaxValue;

        // A time stamp that is a date: in seconds since 1970, from 2000 to 2100; files that leave it unset or fill it
        // with a counter (a date in January 1970) say none.
        private static bool DateSaid(long seconds) => seconds >= 946684800L && seconds < 4102444800L;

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
            string run = any && RunSaid(header.Run) ? "Run " + header.Run : string.Empty;
            string eventNumber = any && number >= 0 ? number.ToString() : string.Empty;
            string runEvent = eventNumber.Length == 0 ? run : (run.Length > 0 ? run + "  ·  " : string.Empty) + "Event " + eventNumber;
            // a time frame's candidates laid over one another (FrameOverlay): the frame, and how many it shows or the one lit
            FrameOverlay overlay = any ? FrameOverlay.Of(shown) : null;
            if (overlay != null)
            {
                int lit = FrameOverlay.CandidateLitIn(shown);
                runEvent = (run.Length > 0 ? run + "  ·  " : string.Empty) + "Frame " + overlay.Frame + "  ·  "
                           + (lit >= 0 ? "candidate " + overlay.CandidateNumber(lit) : overlay.Visible.Count + " candidates");
            }
            string date = any && DateSaid(header.Timestamp) ? DateTimeOffset.FromUnixTimeSeconds(header.Timestamp).UtcDateTime.ToString("yyyy-MM-dd  HH:mm:ss") + " UTC" : string.Empty;
            string time = any && shown.TimeMax > shown.TimeMin ? $"t = {clock - shown.TimeMin:F1} ns" : string.Empty;
            string view = ViewDescription(), stage = StageDescription(shown);
            if (stage.Length > 0) view = view.Length > 0 ? stage + "  ·  " + view : stage;
            var fields = new Dictionary<string, string>
            {
                { "{process}", process }, { "{runevent}", runEvent }, { "{run}", any && RunSaid(header.Run) ? header.Run.ToString() : string.Empty },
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

        /// <summary>
        /// Which stage of the event is shown, in words for the public ("Reconstructed event", "Simulated event (Geant4)");
        /// with a stage highlighted over others (<see cref="StageColours.Highlight"/>), which they are ("Reconstructed
        /// event, the generated in grey"); with the background highlighted (<see cref="StageColours.HighlightBackground"/>),
        /// that ("Background merged from other sources, the event's own in grey"); empty if none, or several drawn alike.
        /// </summary>
        public static string StageDescription(Physics.Event shown)
        {
            // The background highlighted, the rest grey and faint under it: said, so that nobody takes it for the collision.
            if (StageColours.BackgroundHighlightedIn(shown)) return BackgroundHighlighted;
            EventFilter f = EventFilter.Current;
            // The stages lit, and the others drawn grey and faint under them: said, so that nobody takes the one for the other.
            LitStages lit = StageColours.LitIn(shown, f);
            if (lit.Any)
            {
                var grey = new List<string>();
                var coloured = new List<string>();
                foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                {
                    if (!f.Passes(stage) || !StageColours.Holds(shown, stage)) continue;
                    string word = stage == Stage.Generator ? "generated" : stage == Stage.Simulation ? "simulated" : "reconstructed";
                    (lit.Has(stage) ? coloured : grey).Add(word);
                }
                if (grey.Count > 0)
                    return (lit.Single.HasValue ? StageName(lit.Single.Value, shown) : char.ToUpperInvariant(coloured[0][0]) + string.Join(" + ", coloured).Substring(1) + " event")
                           + ", the " + string.Join(" and ", grey) + " in grey";
            }
            // The generator's interaction with the simulation's transport is one picture: the simulated event.
            if (f.Generator && f.Simulation && !f.Reconstruction) return StageName(Stage.Simulation, shown);
            if (f.StagesShown == 0) return string.Empty;
            // Several stages over one another: said, so that nobody takes the one for the other.
            // (Only when a reconstruction really is drawn over something else of the event.)
            if (f.StagesShown != 1)
            {
                if (shown == null || shown.IsEmpty || !f.Reconstruction) return string.Empty;
                string observed = Observed(shown);
                return observed.Contains(" + ") && observed.EndsWith("reconstructed", StringComparison.Ordinal) ? observed + ", overlaid" : string.Empty;
            }
            if (f.Reconstruction) return StageName(Stage.Reconstruction, shown);
            if (f.Simulation) return StageName(Stage.Simulation, shown);
            return StageName(Stage.Generator, shown);
        }

        /// <summary>What the caption says of the picture while the background is highlighted in it.</summary>
        public const string BackgroundHighlighted = "Background merged from other sources, the event's own in grey";

        // A stage in words for the public: "Reconstructed event", "Simulated event (Geant4)", "Generated event (before the detector)".
        private static string StageName(Stage stage, Physics.Event shown) =>
            stage == Stage.Reconstruction ? "Reconstructed event"
            : stage == Stage.Simulation ? "Simulated event" + (shown != null && !string.IsNullOrEmpty(shown.Header.Source) && shown.Header.Source.StartsWith("Geant4") ? " (Geant4)" : "")
            : "Generated event (before the detector)";

        /// <summary>
        /// What is being looked at, in words that always say something: the stages that are switched on and that
        /// the event holds ("Generated + simulated + reconstructed"), or why there is nothing.
        /// </summary>
        public static string Observed(Physics.Event shown)
        {
            EventFilter f = EventFilter.Current;
            if (shown == null || shown.IsEmpty) return "No event";
            bool Has(Stage s) => StageColours.Holds(shown, s);
            var parts = new List<string>();
            if (f.Generator && Has(Stage.Generator)) parts.Add("generated");
            if (f.Simulation && Has(Stage.Simulation)) parts.Add("simulated");
            if (f.Reconstruction && Has(Stage.Reconstruction)) parts.Add("reconstructed");
            if (parts.Count == 0) return f.StagesShown == 0 ? "Nothing: every stage is switched off" : "Nothing: the event holds none of the stages switched on";
            string said = string.Join(" + ", parts);
            return char.ToUpperInvariant(said[0]) + said.Substring(1);
        }

        /// <summary>A colour of the caption's key of a segmentation: what it stands for, and how many of the event's hits it holds.</summary>
        public readonly struct KeyColour
        {
            /// <summary>
            /// What it stands for, as said: a collision's number ("1", "2", "3"; "3+" when later ones share its colour) or
            /// "rejected"; "right", "shared", "wrong" or "not judged"; "kept" or "dropped".
            /// </summary>
            public readonly string Name;
            /// <summary>The collision it is the colour of (3 for the third and later), 0 for what was rejected; -1 for a colour of the judgement or of the filtering.</summary>
            public readonly int Slot;
            public readonly Color Colour;
            /// <summary>How many of the event's reconstructed hits it holds.</summary>
            public readonly int Hits;

            /// <summary>A colour of the key: what it stands for, its collision (or -1), the colour, how many hits it holds.</summary>
            public KeyColour(string name, int slot, Color colour, int hits)
            {
                Name = name;
                Slot = slot;
                Colour = colour;
                Hits = hits;
            }
        }

        /// <summary>
        /// The colours an event's segmented hits and towers are drawn in (<see cref="StageColours.SegmentationOf"/>) and
        /// that something is drawn in (<see cref="StageColours.Drawn"/>), in order, with how many hits each holds: the
        /// collisions' (the first, the second, the third and later, what was rejected); right, shared, wrong (and not
        /// judged, where it is not drawn grey); or kept and dropped. Empty when none is drawn so: no segmentation, its
        /// colours off, another stage highlighted, or nothing of it drawn. <paramref name="whateverIsDrawn"/>: the legend's,
        /// which counts the same whatever is switched off: the colours as every category On would draw them
        /// (<see cref="StageColours.SegmentationCounted"/>), each where the event holds hits of it.
        /// </summary>
        public static List<KeyColour> SegmentationKey(Physics.Event shown, bool whateverIsDrawn = false)
        {
            var key = new List<KeyColour>();
            if (shown == null || shown.IsEmpty) return key;
            EventFilter filter = EventFilter.Current;
            if (!whateverIsDrawn && !filter.Reconstruction) return key;
            SegmentationColouring? colouring = whateverIsDrawn ? StageColours.SegmentationCounted(shown) : StageColours.SegmentationOf(shown, StageColours.LitIn(shown, filter));
            int[] held = SlotCounts(shown);
            if (colouring == null || held == null) return key;
            ColoursDrawn drawn = StageColours.Drawn(shown);
            // named where something is drawn in it; for the legend, where the event holds hits of it
            bool Named(int drawnIn, int holds) => whateverIsDrawn ? holds > 0 : drawnIn > 0;
            switch (colouring.Value)
            {
                case SegmentationColouring.RightOrWrong:
                {
                    SegmentationQuality s = SegmentationQuality.Of(shown);
                    if (s == null) break;
                    int notJudged = s.NotJudged + (s.NotScoredNotJudged ? s.NotScored : 0);
                    if (Named(drawn.Judged[(int)Segmented.Right], s.Right)) key.Add(new KeyColour("right", -1, StageColours.Good, s.Right));
                    if (Named(drawn.Judged[(int)Segmented.Shared], s.Shared)) key.Add(new KeyColour("shared", -1, StageColours.Ambiguous, s.Shared));
                    if (Named(drawn.Judged[(int)Segmented.Wrong], s.Wrong)) key.Add(new KeyColour("wrong", -1, StageColours.Wrong, s.Wrong));
                    if (Named(drawn.Judged[(int)Segmented.Unknown], notJudged)) key.Add(new KeyColour("not judged", -1, StageColours.NotJudged, notJudged));
                    break;
                }
                case SegmentationColouring.KeptOrDropped:
                {
                    int kept = held[1] + held[2] + held[3] + held[4];
                    if (Named(drawn.Kept, kept)) key.Add(new KeyColour("kept", -1, StageColours.Kept, kept));
                    if (Named(drawn.Dropped, held[0])) key.Add(new KeyColour("dropped", -1, StageColours.Dropped, held[0]));
                    break;
                }
                default:
                    for (int slot = 1; slot <= 3; slot++)
                    {
                        int hits = slot < 3 ? held[slot] : held[3] + held[4];
                        if (hits > 0 && Named(drawn.Collisions[slot], hits)) key.Add(new KeyColour(slot < 3 || held[4] == 0 ? slot.ToString() : "3+", slot, HitLayer.SlotColour(slot), hits));
                    }
                    if (held[0] > 0 && Named(drawn.Collisions[0], held[0])) key.Add(new KeyColour("rejected", 0, HitLayer.SlotColour(0), held[0]));
                    break;
            }
            return key;
        }

        /// <summary>How many of an event's reconstructed hits its segmentation did not score (in none of its collisions, nor rejected); 0 without a segmentation.</summary>
        public static int NotScored(Physics.Event e) => SlotCounts(e)?[5] ?? 0;

        /// <summary>
        /// "The GNN's collisions: 1 · 2 · rejected": the colours of <see cref="SegmentationKey"/> in words, after what made
        /// the segmentation as the experiment's layout names it ("The reconstruction's collisions: …" when it names
        /// nothing); "The GNN's collisions against the truth: right · wrong"; "The GNN's filtering: kept · dropped".
        /// Empty when nothing is drawn so. The caption draws it with each colour beside its name.
        /// </summary>
        public static string SegmentationLine(Physics.Event shown)
        {
            List<KeyColour> colours = SegmentationKey(shown);
            if (colours.Count == 0) return string.Empty;
            var names = new List<string>();
            foreach (KeyColour c in colours) names.Add(c.Name);
            return SegmentationWords(shown) + " " + string.Join("  ·  ", names);
        }

        // The segmentation's line of a look's caption: said while the look is on, whose picture it describes (a look that
        // is off draws no caption).
        private static string CaptionCollisions(OutreachLook look, Physics.Event shown) => look.On ? SegmentationLine(shown) : string.Empty;

        /// <summary>"The GNN's collisions:", the words before the colours of <see cref="SegmentationLine"/>: what made the segmentation as the layout names it, and what its colours show.</summary>
        public static string SegmentationWords(Physics.Event shown)
        {
            string by = Verdict.Of(shown)?.By ?? string.Empty;
            string whose = "The " + (by.Length > 0 ? by : "reconstruction") + "'s";
            SegmentationColouring? colouring = shown == null ? null : StageColours.SegmentationOf(shown, StageColours.LitIn(shown));
            return colouring == SegmentationColouring.KeptOrDropped ? whose + " filtering:"
                : colouring == SegmentationColouring.RightOrWrong ? whose + " collisions against the truth:"
                : whose + " collisions:";
        }

        // How many of an event's reconstructed hits its segmentation rejected (0), put in the first, second, third and a
        // later collision (1 to 4), and did not score (5); null without a segmentation. Kept for the event and the layout last asked about:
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
            var held = new int[6];
            HitTable hits = e.Hits;
            for (int i = 0; i < hits.Count; i++)
            {
                if (hits.Stage[i] != Stage.Reconstruction) continue;
                int slot = verdict.SlotOf(e, i);
                held[slot >= 0 ? Math.Min(slot, 4) : 5]++;
            }
            return counted = held;
        }

        /// <summary>Draws the caption in a corner of an area of the screen, the logo under its lines (IMGUI, points).</summary>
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
            List<KeyColour> key = keyLine.Length > 0 ? SegmentationKey(shown) : null;
            string keyWords = key != null ? SegmentationWords(shown) : string.Empty;
            foreach (string line in CaptionLines(look, shown, EventQueue.Clock)) rows.Add((line, lineStyle, new Color(0.86f, 0.89f, 0.95f), key != null && line == keyLine));

            Texture2D picture = look.Logo ? LoadLogo(LogoOf(look, experiment)) : null;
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
            // The logo last, under the lines: the title and what the event is are read first.
            if (picture != null)
            {
                if (rows.Count > 0) y += 2f * gap;
                GUI.DrawTexture(new Rect(right ? x + width - logoWidth : x, y, logoWidth, logoHeight), picture, ScaleMode.ScaleToFit, true);
            }
        }

        // Of the collisions' line's height: the room before each colour, its square, and the room between the square and its name.
        private const float KeyGap = 0.6f, KeySquare = 0.5f, KeyNameGap = 0.25f;

        // The collisions' line of the caption: its words, then each colour's square and name, side by side.
        private static Vector2 KeySize(string words, List<KeyColour> key, GUIStyle style)
        {
            Vector2 size = style.CalcSize(new GUIContent(words));
            foreach (KeyColour c in key)
                size.x += (KeyGap + KeySquare + KeyNameGap) * size.y + style.CalcSize(new GUIContent(c.Name)).x;
            return size;
        }

        // Draws the collisions' line from the top of a rect, at its right end for a caption on the right; its height.
        private static float DrawKey(Rect rect, bool right, string words, List<KeyColour> key, GUIStyle style, Color colour, float scale)
        {
            Vector2 size = KeySize(words, key, style);
            float line = size.y, side = KeySquare * line;
            float x = right ? rect.xMax - size.x : rect.x;
            var said = new GUIContent(words);
            float wordsWidth = style.CalcSize(said).x;
            Shadowed(new Rect(x, rect.y, wordsWidth, line), said, style, colour, scale);
            x += wordsWidth;
            foreach (KeyColour c in key)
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
