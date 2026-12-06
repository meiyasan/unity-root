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

        [Tooltip("The event as a clean collision: a bright point where it happens, the particles that leave it as clear, wider tracks with their hits, the calorimeters' towers and the beams; what the detector made of them (showers, curling low-momentum tracks), background laid over the collision and the reconstruction left out. Its own filter stands in for yours while it is on; off, yours is back as it was.")]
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
        [Tooltip("One line each. {process} {reconstructed} {kinematics} {beams} {runevent} {run} {event} {file} {date} {time} {particles} {hits} {view}. A line whose every field is unknown is left out. Without {view}, how the detector is cut or taken apart goes under the title; without {reconstructed}, what the reconstruction took the event for goes under the process; without {kinematics} or {beams}, the collision's Q², x, y and its beams go under them.")]
        [TextArea(2, 6)] public string Lines = "{process}\n{reconstructed}\n{kinematics}\n{beams}\n{runevent}\n{date}\n{file}";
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
    public sealed class OutreachDisplay : MonoBehaviour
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
            look = next ?? new OutreachLook();
            Apply();
        }

        /// <summary>Brings what is drawn in line with the look. Call after changing <see cref="Look"/> in place.</summary>
        public void Apply()
        {
            if (!isActiveAndEnabled) return;
            if (!look.On)
            {
                Undo();
                return;
            }
            var detector = GetComponent<DetectorRenderer>();
            if (detector != null) detector.Glass = true;
            Shader.SetGlobalVector(GlassId, new Vector4(1f, look.GlassOpacity, look.LitGlass ? 1f : 0f, look.EdgeGlow));
            Shader.SetGlobalVector(GlassTintId, look.GlassTint);
            Shader.SetGlobalFloat(GlassFaceId, look.FaceOpacity);

            // the clean collision's filter in place of the user's (kept as it was, back when this is off)
            if (look.Majestic)
            {
                // made once while it stands: what is changed in it meanwhile (the Filter page edits it) stays
                if (clean == null || EventFilter.StandIn == null) EventFilter.StandIn = clean = CleanCollision();
            }
            else TakeFilterBack();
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
            layer.TowersOfEveryParticle = look.Majestic;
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

        // Everything back as the user had it.
        private void Undo()
        {
            var detector = GetComponent<DetectorRenderer>();
            if (detector != null) detector.Glass = false;
            Shader.SetGlobalVector(GlassId, Vector4.zero);
            bool was = TrackLayer.StyleOverride != null;
            TrackLayer.StyleOverride = null;
            TrackLayer.Glow = false;
            TrackLayer.BeamColour = Color.clear;
            HitLayer.ColourOverride = Color.clear;
            HitLayer.SkipCollections = new string[0];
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

        private static void TakeFilterBack()
        {
            // (what stands in may have been replaced meanwhile, "Show all" say: it goes all the same; nothing
            // but this look stands a filter in)
            EventFilter.StandIn = null;
            clean = null;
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
        public static ParticleStyleTable Style(OutreachLook look)
        {
            // a clean collision's few tracks drawn wider, so that each reads on its own
            float width = look.Majestic ? Mathf.Max(5f, 2.5f * look.TrackWidth) : look.TrackWidth;
            return new ParticleStyleTable
            {
                Name = "Outreach",
                Rules = new List<StyleRule>
                {
                    new StyleRule { Name = "neutral", Charge = ChargeSign.Neutral, Colour = look.NeutralColour, Width = Mathf.Max(0.5f, 0.7f * width), LineStyle = 2, Visible = look.Neutrals },
                    // The generated particles' paths: solid, in a colour of their own (white), so that they read as tracks and are told from the simulated ones.
                    new StyleRule { Name = "generator", OneStage = true, Stage = Stage.Generator, Colour = look.GeneratedColour.a > 0 ? look.GeneratedColour : look.TrackColour, Width = width },
                },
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
                { "{view}", view }, { "{reconstructed}", reconstructed },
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

        /// <summary>
        /// What is being looked at, in words that always say something: the stages that are switched on and that
        /// the event holds ("Generated + simulated + reconstructed"), or why there is nothing.
        /// </summary>
        public static string Observed(Physics.Event shown)
        {
            EventFilter f = EventFilter.Current;
            if (shown == null || shown.IsEmpty) return "No event";
            bool Has(Stage s) => shown.Count(ItemKind.Particle, s) > 0 || shown.Count(ItemKind.Hit, s) > 0 || shown.Count(ItemKind.Track, s) > 0 || shown.Count(ItemKind.Cluster, s) > 0;
            var parts = new List<string>();
            if (f.Generator && Has(Stage.Generator)) parts.Add("generated");
            if (f.Simulation && Has(Stage.Simulation)) parts.Add("simulated");
            if (f.Reconstruction && Has(Stage.Reconstruction)) parts.Add("reconstructed");
            if (parts.Count == 0) return f.StagesShown == 0 ? "Nothing: every stage is switched off" : "Nothing: the event holds none of the stages switched on";
            string said = string.Join(" + ", parts);
            return char.ToUpperInvariant(said[0]) + said.Substring(1);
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

            var rows = new List<(string text, GUIStyle style, Color colour)>();
            // a scene of one experiment names it, whatever the user's look says elsewhere
            ExperimentScene experiment = ExperimentScene.OfActiveScene();
            string title = experiment != null && !string.IsNullOrEmpty(experiment.CaptionTitle) ? experiment.CaptionTitle : look.Title;
            if (!string.IsNullOrEmpty(title)) rows.Add((title, titleStyle, Color.white));
            foreach (string line in CaptionLines(look, EventQueue.Current, EventQueue.Clock)) rows.Add((line, lineStyle, new Color(0.86f, 0.89f, 0.95f)));

            Texture2D picture = look.Logo ? LoadLogo(look.LogoPath) : null;
            float margin = 24f * scale, gap = 6f * scale;
            float logoHeight = picture != null ? look.LogoHeight * scale : 0f;
            float logoWidth = picture != null ? logoHeight * picture.width / Mathf.Max(1, picture.height) : 0f;
            float height = logoHeight + (picture != null && rows.Count > 0 ? 2f * gap : 0f);
            float width = logoWidth;
            foreach (var row in rows)
            {
                Vector2 size = row.style.CalcSize(new GUIContent(row.text));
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
                var content = new GUIContent(row.text);
                float rowHeight = row.style.CalcSize(content).y;
                var rect = new Rect(x, y, width, rowHeight);
                // A soft shadow keeps white text legible over a bright track.
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.Label(new Rect(rect.x + 1.5f * scale, rect.y + 1.5f * scale, rect.width, rect.height), content, row.style);
                GUI.color = row.colour;
                GUI.Label(rect, content, row.style);
                y += rowHeight;
            }
            GUI.color = before;
        }
    }
}
