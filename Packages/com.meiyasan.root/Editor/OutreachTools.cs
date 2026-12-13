using System.Collections.Generic;
using System.IO;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The outreach display in the editor: its look kept per user (UserSettings/RootView-Outreach.json,
    /// never committed), put on the detector whenever one is shown, its caption over the Scene view,
    /// its settings in the Viewer's Outreach section and the Inspector, and a scene made for it (written
    /// from ROOT > Writer > Scenes).
    /// </summary>
    [InitializeOnLoad]
    public static class OutreachTools
    {
        public static string FilePath => Path.Combine(Toolchain.ProjectDirectory, "UserSettings", "RootView-Outreach.json");

        static OutreachTools()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            SceneView.duringSceneGui -= OnSceneGui;
            SceneView.duringSceneGui += OnSceneGui;
            // an outreach scene's camera switches the look on by itself: kept, and its icons put away, as a switch by hand is
            RootView.Player.OutreachCamera.SwitchedLookOn -= Changed;
            RootView.Player.OutreachCamera.SwitchedLookOn += Changed;
        }

        private static OutreachLook saved;

        /// <summary>The look as the user left it.</summary>
        public static OutreachLook Saved
        {
            get
            {
                if (saved != null) return saved;
                saved = new OutreachLook();
                try
                {
                    if (File.Exists(FilePath)) JsonUtility.FromJsonOverwrite(File.ReadAllText(FilePath), saved);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("RootView: the outreach settings could not be read and are back to their defaults: " + e.Message);
                }
                return saved;
            }
        }

        public static void Save(OutreachLook look)
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // see ToolchainSettings.Save
            saved = look;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonUtility.ToJson(look, true));
        }

        /// <summary>The detector's outreach display, added with the user's look if it has none.</summary>
        public static OutreachDisplay On(DetectorRenderer renderer)
        {
            if (renderer == null) return null;
            OutreachDisplay display = renderer.GetComponent<OutreachDisplay>();
            if (display == null)
            {
                display = renderer.gameObject.AddComponent<OutreachDisplay>();
                display.Set(Saved.Copy());
            }
            return display;
        }

        /// <summary>The display of the detector shown; null if none is.</summary>
        public static OutreachDisplay Current
        {
            get
            {
                foreach (DetectorRenderer renderer in DetectorRenderer.All)
                    if (renderer != null) return On(renderer);
                return null;
            }
        }

        /// <summary>Switches the look on or off, and keeps that.</summary>
        public static void Switch(bool on)
        {
            OutreachDisplay display = Current;
            if (display == null) return;
            display.Look.On = on;
            Changed(display);
        }

        /// <summary>After the look was changed in place: shown, kept, redrawn. (What is drawn is what the user's own
        /// filter shows, the stage highlighted in its colours and the others grey under it: the Player's categories.)</summary>
        public static void Changed(OutreachDisplay display)
        {
            display.Apply();
            EditorIcons(display.On);
            Save(display.Look.Copy());
            SceneView.RepaintAll();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        /// <summary>The light's strength set (a slider dragged): the light alone drawn again, and kept.</summary>
        public static void LightChanged(OutreachDisplay display, float light)
        {
            if (display == null) return;
            display.SetLight(light);
            Save(display.Look.Copy());
            SceneView.RepaintAll();
        }

        private static string IconsKey => "RootView.Outreach.IconsPutAway:" + Application.dataPath;

        // The editor's icons of lights and cameras (a bulb, a camera) are drawn over everything in the Scene
        // view, a bulb right on the vertex where a scene's lamp stands at the origin: put away while the look
        // is on, the public's picture, and back as they were when it is off.
        private static void EditorIcons(bool lookOn)
        {
            System.Type[] kinds = { typeof(Light), typeof(Camera) };
            string away = EditorPrefs.GetString(IconsKey, string.Empty);
            if (lookOn && away.Length == 0)
            {
                var put = new System.Collections.Generic.List<string>();
                foreach (System.Type kind in kinds)
                    if (GizmoUtility.TryGetGizmoInfo(kind, out GizmoInfo info) && info.iconEnabled)
                    {
                        GizmoUtility.SetIconEnabled(kind, false);
                        put.Add(kind.Name);
                    }
                EditorPrefs.SetString(IconsKey, put.Count > 0 ? string.Join(",", put) : "none");
            }
            else if (!lookOn && away.Length > 0)
            {
                foreach (System.Type kind in kinds)
                    if (System.Array.IndexOf(away.Split(','), kind.Name) >= 0) GizmoUtility.SetIconEnabled(kind, true);
                EditorPrefs.DeleteKey(IconsKey);
            }
        }

        private static void OnSceneGui(SceneView sceneView)
        {
            OutreachDisplay display = OutreachDisplay.Current;
            if (display == null || !display.On || !display.Look.Caption || !display.Look.InSceneView) return;
            if (UnityEngine.Event.current.type != EventType.Repaint) return;
            if (SceneViewVisibility.HiddenFrom(sceneView.camera, display.gameObject)) return; // the eye hides the detector here: no caption over it
            Handles.BeginGUI();
            Rect area = sceneView.position;
            OutreachDisplay.DrawCaption(new Rect(0, 0, area.width, area.height), Mathf.Max(0.5f, area.height / 1080f), display.Look);
            Handles.EndGUI();
        }

        // ---- the Viewer's section and the Inspector panel -----------------------------------------

        /// <summary>
        /// The Viewer's Outreach section (the eye on its bar puts the look on): every day, what the look shows
        /// (<see cref="GeometryWindow.OutreachRow"/>), its caption and its logo; behind Expand, the rest of its settings.
        /// </summary>
        internal static void ViewerPage()
        {
            OutreachDisplay display = Current;
            if (RootViewWindow.Everyday)
            {
                GeometryWindow.OutreachRow(settingsButton: false);
                if (display == null) EventsWindow.NoDetector("No detector is shown: the outreach look is a detector's.");
                else CaptionRows(display);
            }
            if (RootViewWindow.More && display != null) Draw(display, withSwitch: false);
        }

        // The caption shown or not, the logo in it on or off, and the logo's file: two of the Viewer's everyday
        // rows. (The Inspector has them among the caption's settings.)
        private static void CaptionRows(OutreachDisplay display)
        {
            OutreachLook look = display.Look;
            PanelStyle.Pills(new GUIContent("Caption", "The caption over the picture: a title, lines about the event and a logo, in a corner. What it says is behind Expand."), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Shown", look.Caption ? "The caption is drawn. Click to leave it out." : "The caption is left out. Click to draw it.", look.Caption, () => { look.Caption = !look.Caption; Changed(display); }),
                PanelStyle.Pill.Switch("Logo", look.Logo ? "The logo is in the caption. Click to leave it out." : "The caption has no logo. Click to put it in.", look.Logo, () => { look.Logo = !look.Logo; Changed(display); }, look.Caption),
            });
            EditorGUI.BeginChangeCheck();
            using (new EditorGUI.DisabledScope(!look.Caption))
                LogoFile(display);
            if (EditorGUI.EndChangeCheck()) Changed(display);
        }

        /// <summary>
        /// Every setting of the look, as the Inspector shows it; <paramref name="withSwitch"/> false under the
        /// Viewer's everyday rows, which have its switches (the towers, the jets, the light) and the caption's
        /// (shown, the logo and its file): then only the rest is drawn.
        /// </summary>
        public static void Draw(OutreachDisplay display, bool withSwitch = true)
        {
            if (display == null)
            {
                EventsWindow.NoDetector("No detector is shown: the outreach look is a detector's.");
                return;
            }
            OutreachLook look = display.Look;
            PanelStyle.Note("The public's picture of an event. Your own style is kept: switched off, all is as it was.", "The detector as experiments show their events to the public: on black, as glass, tracks in one colour, hits green, calorimeter energy as towers, jets as cones; a logo and a caption.");
            EditorGUI.BeginChangeCheck();
            // every setting is set while the look is off too: what it shows once it is on
            if (withSwitch)
            {
                look.On = EditorGUILayout.Toggle("On", look.On);
                // the light, dragged, is drawn again alone: not the whole look (the change check about this)
                bool before = GUI.changed;
                EditorGUI.BeginChangeCheck();
                float light = EditorGUILayout.Slider(new GUIContent("Light", GeometryWindow.LightTip), look.Light, 0f, 1f);
                if (EditorGUI.EndChangeCheck())
                {
                    LightChanged(display, light);
                    GUI.changed = before;
                }
            }
            PanelStyle.Header("Picture");
            look.Background = EditorGUILayout.ColorField("Background", look.Background);
            look.GlassOpacity = EditorGUILayout.Slider(new GUIContent("Detector as glass", "How much of the detector shows: 0 none, 1 solid at its outline."), look.GlassOpacity, 0f, 1f);
            look.GlassTint = EditorGUILayout.ColorField(new GUIContent("Glass colour", "Its alpha is how much it replaces each part's own colour."), look.GlassTint);
            look.FaceOpacity = EditorGUILayout.Slider(new GUIContent("Face opacity", "How much of a face turned toward the viewer shows, against one seen edge-on. Lower: the faces go dark and see-through and the outlines carry the shapes."), look.FaceOpacity, 0f, 1f);
            // The look's own: the plain detector keeps its Opacity, Luminosity and Saturation (its Inspector).
            look.Opacity = EditorGUILayout.Slider(new GUIContent("Opacity", "How much of the detector shows against what is behind it. 0: none of it, only what happens in it. 0.5: as the settings above make it. 1: nothing shows through it or through its tracks, hits, towers and jets, the picture otherwise the same; for a picture saved without its background, which then looks the same on any background put behind it. The outreach look's own: the plain detector keeps its own."), look.Opacity, 0f, 1f);
            look.Luminosity = EditorGUILayout.Slider(new GUIContent("Luminosity", "How light the glass is: 1 as its colour and its lighting make it, more for a lighter glass, less for a darker one. The outreach look's own: the plain detector keeps its own."), look.Luminosity, 0f, 4f);
            look.Saturation = EditorGUILayout.Slider(new GUIContent("Saturation", "How much colour the glass has: 1 as it is, 0 grey, more for stronger colours. The outreach look's own: the plain detector keeps its own."), look.Saturation, 0f, 2f);
            look.EdgeGlow = EditorGUILayout.Slider(new GUIContent("Edge glow", "How much a surface seen edge-on glows. Less: fewer dots and streaks where walls are finer than a pixel (crystal gaps, sector plates), and outlines less bright."), look.EdgeGlow, 0f, 1f);
            look.LitGlass = EditorGUILayout.Toggle(new GUIContent("Lit glass", "The glass lit as the solid detector is, so that faces turned differently are told apart. Off: by its silhouette alone."), look.LitGlass);
            EdgeSmoothingPreference.On = EditorGUILayout.Toggle(new GUIContent("Smooth edges", "Anti-aliasing of the Scene view (FXAA on the finished picture). The same switch as Smooth edges in the Scene view's Display panel."), EdgeSmoothingPreference.On);
            look.HideFigure = EditorGUILayout.Toggle(new GUIContent("Hide the figure", "The human figure that gives the detector its scale is left out of the picture."), look.HideFigure);
            look.Field = EditorGUILayout.Toggle(new GUIContent("Magnetic field", "The field as it is drawn in the editor. Off: left out of the picture."), look.Field);

            PanelStyle.Header("Particles");
            look.TrackColour = EditorGUILayout.ColorField("Tracks", look.TrackColour);
            look.TrackWidth = EditorGUILayout.Slider("Track width (px)", look.TrackWidth, 0.5f, 6f);
            look.Neutrals = EditorGUILayout.Toggle(new GUIContent("Neutral particles", "A neutral particle leaves no track; drawn faint and dashed if on."), look.Neutrals);
            if (look.Neutrals)
            {
                EditorGUI.indentLevel++;
                look.NeutralColour = EditorGUILayout.ColorField(new GUIContent("Colour", "Of the neutral particles' dashed paths."), look.NeutralColour);
                EditorGUI.indentLevel--;
            }
            look.BeamColour = EditorGUILayout.ColorField(new GUIContent("Beams", "The incoming beams (the generator's): heavy, solid."), look.BeamColour);
            look.GeneratedColour = EditorGUILayout.ColorField(new GUIContent("Generated tracks", "The generated particles' paths, solid. Where a particle's simulated track is drawn too (One path each off, " + Where.ViewerFilter + "), its generated path is dashed beside it. The simulated tracks are the colour above."), look.GeneratedColour);
            look.HitColour = EditorGUILayout.ColorField("Hits", look.HitColour);

            PanelStyle.Header("Calorimeter towers");
            if (withSwitch) look.Towers = EditorGUILayout.Toggle("Shown", look.Towers);
            look.TowersInside = EditorGUILayout.Toggle(new GUIContent("Inside calorimeter", "Each tower stops where it leaves the calorimeter it starts in, as the detector description says (the magnets file, " + Where.ViewerField + "). Off: as long as its energy says (metres per GeV), however far that reaches."), look.TowersInside);
            using (new EditorGUI.DisabledScope(!look.Towers))
            {
                look.TowerColour = EditorGUILayout.ColorField(new GUIContent("Colour", "The towers' colour with the stages not told apart by colour (Stage colours off, " + Where.ViewerStyle + "). With them, a tower is in the legend's colours, darker: a reconstructed hit's judgement (good, ambiguous, wrong…), a segmentation's colours, the simulation's, the background's; grey and faint under the highlight. Its opacity is every tower's."), look.TowerColour);
                look.TowerMetresPerGeV = EditorGUILayout.FloatField(new GUIContent("Metres per GeV", "How long a tower is for the energy in it."), look.TowerMetresPerGeV);
                look.TowerMinimumGeV = EditorGUILayout.FloatField(new GUIContent("Threshold (GeV)", "The least energy a cell has to be drawn."), look.TowerMinimumGeV);
                look.Calorimeters = EditorGUILayout.TextField(new GUIContent("Calorimeters", "By name. Which collections are a calorimeter's (towers, not green points) is read off the detector's description: a collection whose hits lie in a part it calls a calorimeter. These names, separated by commas, decide only where that cannot — no description, or hits in no part."), look.Calorimeters);
            }
            PanelStyle.Header("Jets");
            if (withSwitch) look.Jets = EditorGUILayout.Toggle("Shown", look.Jets);
            using (new EditorGUI.DisabledScope(!look.Jets))
            {
                look.JetColour = EditorGUILayout.ColorField("Colour", look.JetColour);
                look.JetVariableRadius = EditorGUILayout.Popup(new GUIContent("Size", "Fixed: every jet gathers its particles within the same ΔR. Variable: ΔR = ρ / pT, between 0.1 and the ΔR below — a hard jet narrow, a soft one wide. Either way each cone is drawn as wide as its own particles are spread."), look.JetVariableRadius ? 1 : 0, new[] { "Fixed ΔR", "Variable: ρ / pT" }) == 1;
                look.JetRadius = EditorGUILayout.Slider(new GUIContent(look.JetVariableRadius ? "Largest ΔR" : "ΔR", "How far, in pseudorapidity and azimuth, particles are gathered into one jet."), look.JetRadius, 0.1f, 1.5f);
                if (look.JetVariableRadius) look.JetRho = Mathf.Max(0.1f, EditorGUILayout.FloatField(new GUIContent("ρ (GeV)", "ΔR = ρ / pT: 30 GeV gives 0.3 at 100 GeV, 0.1 from 300 GeV."), look.JetRho));
                look.JetLeastParticles = Mathf.Max(1, EditorGUILayout.IntField(new GUIContent("Least particles", "A cone only for a jet of at least this many particles: one track is not a jet."), look.JetLeastParticles));
                look.JetMinimumGeV = EditorGUILayout.FloatField(new GUIContent("Threshold (GeV)", "The least energy a jet has to be drawn."), look.JetMinimumGeV);
                look.JetsWithLeptons = EditorGUILayout.Toggle(new GUIContent("Leptons in jets", "Electrons and muons folded into jets. Off: they are drawn as themselves (the scattered electron stays an electron)."), look.JetsWithLeptons);
                PanelStyle.Note("A seeded cone finder on the generator's particles: a picture, not an analysis.");
            }

            PanelStyle.Header("Caption");
            if (withSwitch) look.Caption = EditorGUILayout.Toggle("Shown", look.Caption);
            using (new EditorGUI.DisabledScope(!look.Caption))
            {
                look.Title = EditorGUILayout.TextField("Title", look.Title);
                const string Words = "{process} {reconstructed} {collisions} {kinematics} {beams} {runevent} {file} {date} {time} {particles} {hits} {run} {event}";
                PanelStyle.ValueRow("Lines", Words, "The caption's lines below the title. Words in braces are replaced by the event's: " + Words + ". {collisions} says the colours the reconstruction's segmentation into collisions is drawn in (its collisions, right or wrong, or kept and dropped), each beside its name, when something is drawn in them.");
                // as tall as its lines, and one more to type in: none cut at its foot
                float lines = EditorStyles.textArea.CalcHeight(new GUIContent((look.Lines ?? string.Empty) + "\n "), Mathf.Max(60f, PanelStyle.LineWidth - 8f));
                look.Lines = EditorGUILayout.TextArea(look.Lines, GUILayout.MinHeight(Mathf.Max(54f, lines)));
                look.Process = EditorGUILayout.TextField(new GUIContent("Process", "Named in the caption when the event does not name its own, e.g. \"e + p → e' + X  (DIS, Q² > 10 GeV²)\"."), look.Process);
                look.Corner = (CaptionCorner)EditorGUILayout.EnumPopup("Corner", look.Corner);
                look.TextSize = EditorGUILayout.Slider("Text size", look.TextSize, 8f, 48f);
                look.InSceneView = EditorGUILayout.Toggle(new GUIContent("In Scene view", "In the Scene view too. Off: in the Game view (and play mode, recordings) only."), look.InSceneView);
                if (withSwitch)
                {
                    look.Logo = EditorGUILayout.Toggle("Logo", look.Logo);
                    LogoFile(display);
                }
                look.LogoHeight = EditorGUILayout.Slider(new GUIContent("Logo height (px)", "On a picture 1080 pixels high; in proportion on others."), look.LogoHeight, 20f, 400f);
                PanelStyle.Group("As it reads now", "The caption with the event shown.");
                RootView.Physics.Event shown = RootView.Physics.EventQueue.Current;
                string keyLine = OutreachDisplay.SegmentationLine(shown);
                foreach (string line in OutreachDisplay.CaptionLines(look, shown, RootView.Physics.EventQueue.Clock))
                {
                    if (keyLine.Length > 0 && line == keyLine) SegmentationKey(shown);
                    else PanelStyle.Note(line);
                }
            }
            if (EditorGUI.EndChangeCheck()) Changed(display);

            OutreachLayer layer = display.GetComponent<OutreachLayer>();
            if (look.On && layer != null && layer.enabled)
                PanelStyle.ValueRow("This event", $"{layer.Towers} towers ({layer.TowerGeV:F2} GeV), {layer.Jets} jets");
        }

        // The caption's line of the segmentation's colours, as the caption draws it: its words, then each colour's square
        // before its name (how many hits it holds in the name's tooltip).
        private static void SegmentationKey(RootView.Physics.Event shown)
        {
            EditorGUILayout.BeginHorizontal();
            PanelStyle.InlineNote(OutreachDisplay.SegmentationWords(shown), GUILayout.ExpandWidth(false));
            foreach (OutreachDisplay.KeyColour c in OutreachDisplay.SegmentationKey(shown))
            {
                Rect cell = GUILayoutUtility.GetRect(14f, EditorGUIUtility.singleLineHeight, GUILayout.Width(14f));
                EditorGUI.DrawRect(new Rect(cell.x + 4f, cell.center.y - 4.5f, 9f, 9f), new Color(c.Colour.r, c.Colour.g, c.Colour.b, 1f));
                PanelStyle.InlineNote(new GUIContent(c.Name, $"{c.Hits:N0} reconstructed hits"), GUILayout.ExpandWidth(false));
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        // The logo's file, as every file of a panel is: its name, whether it is there, Choose…; and a word when
        // it cannot be read. A file taken away is kept by the caller's change check, as its other fields are; a
        // file chosen is kept here, before the layout the file panel interrupted is left.
        private static void LogoFile(OutreachDisplay display)
        {
            OutreachLook look = display.Look;
            bool logoSet = !string.IsNullOrEmpty(look.LogoPath);
            string logoFull = !logoSet ? string.Empty : Path.IsPathRooted(look.LogoPath) ? look.LogoPath : Path.Combine(Toolchain.ProjectDirectory, look.LogoPath);
            switch (PanelStyle.FileRow(new GUIContent("Logo file", "An image (PNG or JPEG), kept from the project's folder if it is in it."), logoFull, logoSet, logoSet && File.Exists(logoFull), false, true))
            {
                case PanelStyle.FileAsked.Choose:
                    string chosen = EditorUtility.OpenFilePanelWithFilters("Logo", Toolchain.ProjectDirectory, new[] { "Images", "png,jpg,jpeg" });
                    if (!string.IsNullOrEmpty(chosen))
                    {
                        look.LogoPath = ProjectRelative(chosen);
                        Changed(display);
                    }
                    GUIUtility.ExitGUI(); // after a file panel, not on with the layout it interrupted
                    break;
                case PanelStyle.FileAsked.Clear:
                    look.LogoPath = string.Empty;
                    GUI.changed = true;
                    break;
            }
            if (look.Logo && !string.IsNullOrEmpty(look.LogoPath) && OutreachDisplay.LoadLogo(look.LogoPath) == null)
                PanelStyle.Warning("The logo file cannot be read.", look.LogoPath);
            // None chosen: the scene's own, if it names one.
            string scenes = logoSet ? string.Empty : OutreachDisplay.LogoOf(look, ExperimentScene.OfActiveScene());
            if (scenes.Length > 0)
            {
                if (look.Logo && OutreachDisplay.LoadLogo(scenes) == null) PanelStyle.Warning("The scene's logo file cannot be read.", scenes);
                else PanelStyle.Note("The scene's logo: " + Path.GetFileName(scenes), "The experiment's scene names this logo (Experiment Scene > Caption Logo). Choose a file to draw your own in its place.");
            }
        }

        private static string ProjectRelative(string path)
        {
            string root = Toolchain.ProjectDirectory.Replace('\\', '/') + "/";
            path = path.Replace('\\', '/');
            return path.StartsWith(root) ? path.Substring(root.Length) : path;
        }

        // ---- the scene ----------------------------------------------------------------------------

        public const string ScenePath = "Assets/Scenes/Outreach.unity";

        /// <summary>
        /// Makes (or makes again) a scene for showing events to the public: a camera that turns round
        /// the event in play mode and plays one event after another, the outreach look switched on
        /// when it opens. Made beside the scene that is open, saved and closed again: the open scene
        /// is not touched and nothing asks to save it.
        /// </summary>
        public static void MakeScene()
        {
            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Additive);
            var eye = new GameObject("Outreach camera");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(eye, scene);
            eye.tag = "MainCamera";
            var camera = eye.AddComponent<Camera>();
            camera.fieldOfView = 35f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 2000f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Saved.Background;
            eye.AddComponent<Player.OutreachCamera>();
            eye.transform.SetPositionAndRotation(new Vector3(11f, 5f, -12f), Quaternion.LookRotation(new Vector3(-11f, -5f, 12f)));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Toolchain.ProjectDirectory, ScenePath)));
            bool saved = UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, ScenePath);
            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            if (saved) Debug.Log($"RootView: made {ScenePath}. Open it and press Play: the camera turns round the event and plays one after another. Tab shows the debugging panel.");
            else Debug.LogError($"RootView: {ScenePath} could not be saved.");
        }
    }
}
