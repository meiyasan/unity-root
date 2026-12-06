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
    /// its settings in the Inspector, and a scene made for it.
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
            // For the public one stage at a time, named in the caption: the generator's truth, a
            // simulation and a reconstruction drawn together would be taken for one picture.
            // (a clean collision has its own filter, which shows what happened: the user's is left alone)
            if (on && !display.Look.Majestic && EventFilter.Current.KeepOneStage(EventQueue.Current)) EventFilter.NotifyChanged();
            Changed(display);
        }

        /// <summary>After the look was changed in place: shown, kept, redrawn.</summary>
        public static void Changed(OutreachDisplay display)
        {
            display.Apply();
            EditorIcons(display.On);
            Save(display.Look.Copy());
            SceneView.RepaintAll();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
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
            Handles.BeginGUI();
            Rect area = sceneView.position;
            OutreachDisplay.DrawCaption(new Rect(0, 0, area.width, area.height), Mathf.Max(0.5f, area.height / 1080f), display.Look);
            Handles.EndGUI();
        }

        // ---- the Inspector panel ------------------------------------------------------------------

        /// <summary>
        /// Every setting of the look, as the Inspector shows it; <paramref name="withSwitch"/> false under a
        /// row that already switches it on and off (the Event Display's Outreach section).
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
            if (withSwitch) look.On = EditorGUILayout.Toggle("On", look.On);
            using (new EditorGUI.DisabledScope(!look.On))
            {
                look.Majestic = EditorGUILayout.Toggle(new GUIContent("Majestic", GeometryWindow.MajesticTip), look.Majestic);
                PanelStyle.Header("Picture");
                look.Background = EditorGUILayout.ColorField("Background", look.Background);
                look.GlassOpacity = EditorGUILayout.Slider(new GUIContent("Detector as glass", "How much of the detector shows: 0 none, 1 solid at its outline."), look.GlassOpacity, 0f, 1f);
                look.GlassTint = EditorGUILayout.ColorField(new GUIContent("Glass colour", "Its alpha is how much it replaces each part's own colour."), look.GlassTint);
                look.FaceOpacity = EditorGUILayout.Slider(new GUIContent("Face opacity", "How much of a face turned toward the viewer shows, against one seen edge-on. Lower: the faces go dark and see-through and the outlines carry the shapes."), look.FaceOpacity, 0f, 1f);
                // The detector's own (its Opacity in the Inspector): one number, for the glass here and for the plain look's see-through parts.
                DetectorRenderer shown = display.GetComponent<DetectorRenderer>();
                if (shown != null)
                {
                    float solid = EditorGUILayout.Slider(new GUIContent("Opacity", "How much of the detector shows against what is behind it. 0: none of it, only what happens in it. 0.5: as the settings above make it. 1: nothing shows through it or through its tracks, hits, towers and jets, the picture otherwise the same; for a picture saved without its background, which then looks the same on any background put behind it. The same number as Opacity on the detector's own Inspector."), shown.Opacity, 0f, 1f);
                    if (!Mathf.Approximately(solid, shown.Opacity)) { Undo.RecordObject(shown, "Detector opacity"); shown.Opacity = solid; EditorUtility.SetDirty(shown); }
                    float light = EditorGUILayout.Slider(new GUIContent("Luminosity", "How light the detector is: 1 as its colour and its lighting make it, more for a lighter detector (as on a pale background), less for a darker one. The same number as Luminosity on the detector's own Inspector."), shown.Luminosity, 0f, 4f);
                    if (!Mathf.Approximately(light, shown.Luminosity)) { Undo.RecordObject(shown, "Detector luminosity"); shown.Luminosity = light; EditorUtility.SetDirty(shown); }
                    float coloured = EditorGUILayout.Slider(new GUIContent("Saturation", "How much colour the detector has: 1 as it is, 0 grey, more for stronger colours. The same number as Saturation on the detector's own Inspector."), shown.Saturation, 0f, 2f);
                    if (!Mathf.Approximately(coloured, shown.Saturation)) { Undo.RecordObject(shown, "Detector saturation"); shown.Saturation = coloured; EditorUtility.SetDirty(shown); }
                }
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
                look.GeneratedColour = EditorGUILayout.ColorField(new GUIContent("Generated tracks", "The generated particles' paths, solid. Where a particle's simulated track is drawn too (One path each off, " + Where.EventDisplayFilter + "), its generated path is dashed beside it. The simulated tracks are the colour above."), look.GeneratedColour);
                look.HitColour = EditorGUILayout.ColorField("Hits", look.HitColour);

                PanelStyle.Header("Calorimeter towers");
                look.Towers = EditorGUILayout.Toggle("Shown", look.Towers);
                look.TowersInside = EditorGUILayout.Toggle(new GUIContent("Inside calorimeter", "Each tower stops where it leaves the calorimeter it starts in, as the detector description says (the magnets file, " + Where.ViewerField + "). Off: as long as its energy says (metres per GeV), however far that reaches."), look.TowersInside);
                using (new EditorGUI.DisabledScope(!look.Towers))
                {
                    look.TowerColour = EditorGUILayout.ColorField("Colour", look.TowerColour);
                    look.TowerMetresPerGeV = EditorGUILayout.FloatField(new GUIContent("Metres per GeV", "How long a tower is for the energy in it."), look.TowerMetresPerGeV);
                    look.TowerMinimumGeV = EditorGUILayout.FloatField(new GUIContent("Threshold (GeV)", "The least energy a cell has to be drawn."), look.TowerMinimumGeV);
                    look.Calorimeters = EditorGUILayout.TextField(new GUIContent("Calorimeters", "By name. Which collections are a calorimeter's (towers, not green points) is read off the detector's description: a collection whose hits lie in a part it calls a calorimeter. These names, separated by commas, decide only where that cannot — no description, or hits in no part."), look.Calorimeters);
                }
                PanelStyle.Header("Jets");
                look.Jets = EditorGUILayout.Toggle("Shown", look.Jets);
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
                look.Caption = EditorGUILayout.Toggle("Shown", look.Caption);
                using (new EditorGUI.DisabledScope(!look.Caption))
                {
                    look.Title = EditorGUILayout.TextField("Title", look.Title);
                    const string Words = "{process} {reconstructed} {kinematics} {beams} {runevent} {file} {date} {time} {particles} {hits} {run} {event}";
                    PanelStyle.ValueRow("Lines", Words, "The caption's lines below the title. Words in braces are replaced by the event's: " + Words);
                    // as tall as its lines, and one more to type in: none cut at its foot
                    float lines = EditorStyles.textArea.CalcHeight(new GUIContent((look.Lines ?? string.Empty) + "\n "), Mathf.Max(60f, PanelStyle.LineWidth - 8f));
                    look.Lines = EditorGUILayout.TextArea(look.Lines, GUILayout.MinHeight(Mathf.Max(54f, lines)));
                    look.Process = EditorGUILayout.TextField(new GUIContent("Process", "Named in the caption when the event does not name its own, e.g. \"e + p → e' + X  (DIS, Q² > 10 GeV²)\"."), look.Process);
                    look.Corner = (CaptionCorner)EditorGUILayout.EnumPopup("Corner", look.Corner);
                    look.TextSize = EditorGUILayout.Slider("Text size", look.TextSize, 8f, 48f);
                    look.InSceneView = EditorGUILayout.Toggle(new GUIContent("In Scene view", "In the Scene view too. Off: in the Game view (and play mode, recordings) only."), look.InSceneView);
                    look.Logo = EditorGUILayout.Toggle("Logo", look.Logo);
                    // the logo's file as every file of a panel is: its name, whether it is there, Choose…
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
                    look.LogoHeight = EditorGUILayout.Slider(new GUIContent("Logo height (px)", "On a picture 1080 pixels high; in proportion on others."), look.LogoHeight, 20f, 400f);
                    if (look.Logo && !string.IsNullOrEmpty(look.LogoPath) && OutreachDisplay.LoadLogo(look.LogoPath) == null)
                        PanelStyle.Warning("The logo file cannot be read.", look.LogoPath);
                    PanelStyle.Group("As it reads now", "The caption with the event shown.");
                    foreach (string line in OutreachDisplay.CaptionLines(look, RootView.Physics.EventQueue.Current, RootView.Physics.EventQueue.Clock))
                        PanelStyle.Note(line);
                }
            }
            if (EditorGUI.EndChangeCheck()) Changed(display);

            OutreachLayer layer = display.GetComponent<OutreachLayer>();
            if (look.On && layer != null && layer.enabled)
                PanelStyle.ValueRow("This event", $"{layer.Towers} towers ({layer.TowerGeV:F2} GeV), {layer.Jets} jets");
            PanelStyle.Rule();
            if (GUILayout.Button(new GUIContent("Make outreach scene", "A scene of its own, with a camera that turns slowly round the event and plays one event after another when play begins: for a screen at an open day."), GUILayout.ExpandWidth(false)))
                MakeScene();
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
        [MenuItem("ROOT/Outreach/Make Outreach Scene")]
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
