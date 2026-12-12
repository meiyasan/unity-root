using System.Collections.Generic;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    public enum ViewPanelKind
    {
        Section,
        CameraCut,
        Exploded,
        /// <summary>The outreach display: the public's picture of an event, with a logo and a caption.</summary>
        Outreach,
        /// <summary>The detector's grids (floor, across and along the beam) and the background.</summary>
        Grid,
    }

    /// <summary>
    /// Shows an object's settings where they can actually be read.
    ///
    /// The object is selected, so the Inspector shows it. But an Inspector can be closed, hidden
    /// behind another tab, or squeezed by the layout into a strip too narrow to show a slider —
    /// docked windows are not held to their minimum size — and then a click that "opens the
    /// settings" appears to do nothing. In that case the same settings are also shown in a small
    /// window of RootView's own, floating over the editor.
    /// (Unity's Properties window was tried for this first: it opens for a view's panel and then
    /// closes itself, the panel not being an object saved anywhere.)
    /// </summary>
    public static class InspectorAccess
    {
        private const float NarrowestUsable = 250f;

        private static System.Type InspectorType => typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow");

        /// <summary>The widest Inspector that is open, or null.</summary>
        public static EditorWindow Inspector
        {
            get
            {
                EditorWindow best = null;
                System.Type type = InspectorType;
                if (type == null) return null;
                foreach (Object candidate in Resources.FindObjectsOfTypeAll(type))
                    if (candidate is EditorWindow window && (best == null || window.position.width > best.position.width)) best = window;
                return best;
            }
        }

        /// <summary>True if there is an Inspector wide enough to show settings in.</summary>
        public static bool InspectorIsUsable
        {
            get
            {
                EditorWindow inspector = Inspector;
                return inspector != null && inspector.position.width >= NarrowestUsable && inspector.position.height >= 120f;
            }
        }

        /// <summary>
        /// Selects an object and nothing more: an Inspector that is open shows it; none is opened, and no
        /// window of its own stands in for one. What a click in the Scene view does — a click picks, it
        /// does not open windows.
        /// </summary>
        public static void Select(Object target)
        {
            if (target == null) return;
            Selection.activeObject = target;
            EditorWindow inspector = Inspector;
            if (inspector != null) inspector.Repaint();
        }

        /// <summary>
        /// Every Inspector made again at once for what is selected now, not at its next update — none comes
        /// before a script reload, after which an Inspector still showing an object gone throws. Each Inspector
        /// has a tracker of its own (the first one's is <see cref="ActiveEditorTracker.sharedTracker"/>); a
        /// locked one is left showing what it is locked on.
        /// </summary>
        public static void RebuildInspectors()
        {
            bool any = false;
            System.Type type = InspectorType;
            System.Reflection.PropertyInfo trackerOf = type?.GetProperty("tracker", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            if (trackerOf != null)
                foreach (Object candidate in Resources.FindObjectsOfTypeAll(type))
                {
                    if (!(candidate is EditorWindow)) continue;
                    ActiveEditorTracker tracker;
                    try { tracker = trackerOf.GetValue(candidate) as ActiveEditorTracker; }
                    catch (System.Reflection.TargetInvocationException) { continue; } // a window going away: nothing of it to rebuild
                    if (tracker == null) continue;
                    any = true;
                    if (!tracker.isLocked) tracker.ForceRebuild();
                }
            if (!any) ActiveEditorTracker.sharedTracker.ForceRebuild();
        }

        /// <summary>Selects an object and makes sure its settings are on screen. Returns the window they are shown in.</summary>
        public static EditorWindow Show(Object target, bool focus = true)
        {
            if (target == null) return null;
            Selection.activeObject = target;
            if (InspectorIsUsable)
            {
                EditorWindow inspector = Inspector;
                inspector.ShowTab(); // in front of whatever shares its dock
                inspector.Repaint();
                // The floating window was only ever a stand-in for this.
                if (EditorWindow.HasOpenInstances<DetectorSettingsWindow>()) EditorWindow.GetWindow<DetectorSettingsWindow>(true, null, false).Close();
                return inspector;
            }
            return DetectorSettingsWindow.Show(target, focus);
        }
    }

    [CustomEditor(typeof(DetectorPartPanel))]
    public sealed class DetectorPartPanelEditor : Editor
    {
        public override bool RequiresConstantRepaint() => false;

        private static void Line(string label, string value) => PanelStyle.ValueRow(label, value);
        private static string Cm(double x) => x.ToString(System.Math.Abs(x) >= 100 ? "F1" : "F2", System.Globalization.CultureInfo.InvariantCulture);
        private static string Three(Physics.Vec3 v) => Cm(v.X) + ",  " + Cm(v.Y) + ",  " + Cm(v.Z);

        public override void OnInspectorGUI()
        {
            var panel = (DetectorPartPanel)target;
            Draw(panel.Renderer, panel.Subsystem, panel.Solid, panel.Place);
        }

        // The places on the way down to a level, by name, its part's first.
        private static string PathOf(DetectorRenderer renderer, int place) => string.Join(" / ", renderer.PlacePath(place));

        // What the solids of a level are made of, the commonest first: found once for each level shown, in the
        // build it was found in (a tree is made anew at every build).
        private static PlacementTree madeOfTree;
        private static readonly Dictionary<int, string> madeOf = new Dictionary<int, string>();

        private static string MadeOf(DetectorRenderer renderer, int place)
        {
            Geometry.DetectorBundle bundle = renderer.Bundle;
            PlacementTree tree = renderer.Tree;
            if (madeOfTree != tree)
            {
                madeOf.Clear();
                madeOfTree = tree;
            }
            if (madeOf.TryGetValue(place, out string said)) return said;
            var counts = new Dictionary<string, int>();
            for (int i = tree.FirstSolid(place), end = i + tree.SolidCount(place); i < end; i++)
            {
                int material = bundle.Volumes[renderer.SolidAt(i).Volume].Material;
                string name = material >= 0 && material < bundle.Materials.Length ? bundle.Name(bundle.Materials[material].Name) : "(none)";
                counts.TryGetValue(name, out int n);
                counts[name] = n + 1;
            }
            var sorted = new List<KeyValuePair<string, int>>(counts);
            sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
            var words = new List<string>();
            for (int k = 0; k < sorted.Count && k < 3; k++) words.Add(sorted[k].Key + (counts.Count > 1 ? $" ({sorted[k].Value:N0})" : ""));
            said = string.Join(", ", words) + (sorted.Count > 3 ? $", and {sorted.Count - 3} more" : "");
            if (madeOf.Count > 64) madeOf.Clear();
            madeOf[place] = said;
            return said;
        }

        /// <summary>
        /// The solid the Inspector shows for a part: the one picked in it, if one is; else, with nothing below
        /// the part picked (<paramref name="placeIndex"/> -1, or the part's own place), the part's own solid if
        /// the part is drawn as one solid — nothing it holds drawn at this level of detail — which the part then
        /// is: the deepest level a click reaches in it, shown and its material changed as a deeper solid's are.
        /// Else -1.
        /// </summary>
        public static int SolidShown(DetectorRenderer renderer, int subsystemIndex, int solidIndex, int placeIndex)
        {
            if (renderer == null || subsystemIndex < 0 || subsystemIndex >= renderer.Subsystems.Count) return -1;
            if (solidIndex >= 0 && solidIndex < renderer.SolidCount && renderer.SolidAt(solidIndex).Subsystem == subsystemIndex) return solidIndex;
            int own = renderer.Subsystems[subsystemIndex].Place;
            if (placeIndex >= 0 && placeIndex != own && renderer.SubsystemOfPlace(placeIndex) == subsystemIndex) return -1; // a volume within it is picked
            return renderer.Tree.SolidOf(own);
        }

        /// <summary>
        /// What a part of the detector is: the solid picked in it, if one is (-1: none), or else the volume
        /// picked in it — a level of what the part is made of, a place of the detector's placement tree
        /// (<see cref="DetectorRenderer.Tree"/>; -1 or the part's own: none) — and the subsystem. A part drawn
        /// as one solid is shown as that solid (<see cref="SolidShown"/>). Drawn in the Inspector for the
        /// part's own object (<see cref="DetectorPart"/>).
        /// </summary>
        public static void Draw(DetectorRenderer renderer, int subsystemIndex, int solidIndex, int placeIndex = -1)
        {
            solidIndex = SolidShown(renderer, subsystemIndex, solidIndex, placeIndex);
            var panel = new { Renderer = renderer, Subsystem = subsystemIndex, Solid = solidIndex, Place = placeIndex };
            if (renderer == null || renderer.Bundle == null || panel.Subsystem < 0 || panel.Subsystem >= renderer.Subsystems.Count)
            {
                PanelStyle.Note("That part is no longer shown.", "Click a part of the detector, or its name, in the Scene view.");
                return;
            }
            Geometry.DetectorBundle bundle = renderer.Bundle;
            DetectorRenderer.Subsystem part = renderer.Subsystems[panel.Subsystem];
            SceneView sceneView = SceneView.lastActiveSceneView;
            PlacementTree tree = renderer.Tree;
            // a volume between the part and its solids: one within the part, and not the part itself
            bool level = panel.Solid < 0 && panel.Place >= 0 && panel.Place < tree.Count && panel.Place != part.Place && renderer.SubsystemOfPlace(panel.Place) == panel.Subsystem;
            // the part drawn as one solid, which it then is: the solid shown is the part itself
            bool whole = panel.Solid >= 0 && panel.Solid < renderer.SolidCount && renderer.SolidAt(panel.Solid).Place == part.Place;
            int up = -1; // the level above what is shown, for "One level up"

            if (panel.Solid >= 0 && panel.Solid < renderer.SolidCount)
            {
                DetectorRenderer.Solid solid = renderer.SolidAt(panel.Solid);
                Geometry.BundleVolume volume = bundle.Volumes[solid.Volume];
                Geometry.BundleShape shape = bundle.Shapes[solid.Shape];
                PanelStyle.Header("Solid", whole
                    ? "The part is drawn as this one solid: nothing it holds is drawn at this level of detail (more detail draws it). It is the deepest level, where a further click stays."
                    : "The solid picked in the part: the deepest level, where a further click stays.", null, true);
                Line("Volume", bundle.Name(volume.Name));
                if (solid.Place >= 0 && solid.Place < tree.Count)
                {
                    PanelStyle.ValueRow("Path", PathOf(renderer, solid.Place), "Where it is placed: the part, then each volume placed in the one before, down to this solid's own placement (as the file names them). " + PathOf(renderer, solid.Place));
                    up = tree.Parent(solid.Place);
                }
                Line("Solid", bundle.Name(shape.ClassName) + "   " + bundle.Name(shape.Name));
                if (volume.Material >= 0 && volume.Material < bundle.Materials.Length)
                {
                    Geometry.BundleMaterial material = bundle.Materials[volume.Material];
                    Line("Material", bundle.Name(material.Name));
                    Line(" ", $"{material.Density:G4} g/cm³   Z {material.Z:G4}   A {material.A:G4}");
                    Line(" ", $"X₀ {material.RadiationLength:G4} cm   λ {material.InteractionLength:G4} cm");
                }
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ColorField(new GUIContent("Colour", "As ROOT draws it" + (volume.RootColor >= 0 ? $": colour {volume.RootColor}." : ".")),
                        new Color32((byte)(solid.Rgba & 0xff), (byte)((solid.Rgba >> 8) & 0xff), (byte)((solid.Rgba >> 16) & 0xff), (byte)(solid.Rgba >> 24)));
                Line("Size (cm)", Three(solid.Max - solid.Min));
                Line("Centre (cm)", Three(part.ToDrawn((solid.Min + solid.Max) * 0.5)));
                Line("Triangles", solid.Triangles.ToString("N0"));
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (sceneView != null && GUILayout.Button("Go to it", GUILayout.ExpandWidth(false))) sceneView.Frame(renderer.WorldBoundsOfSolid(panel.Solid), false);
                    UpALevel(renderer, up, part);
                }
                PanelStyle.Header(whole ? "Part" : "Part of");
            }
            else if (level)
            {
                int place = panel.Place;
                Geometry.BundleVolume volume = bundle.Volumes[renderer.VolumeOfPlace(place)];
                int solids = tree.SolidCount(place);
                PanelStyle.Header("Volume", "The volume picked in the part: one level of what it is made of, picked out with every solid drawn within it. A click within it goes one level deeper; a click on a solid of another volume of the part picks the level just below what the two share.", null, true);
                Line("Volume", bundle.Name(volume.Name));
                PanelStyle.ValueRow("Path", PathOf(renderer, place), "Where it is placed: the part, then each volume placed in the one before, down to this one (as the file names them). " + PathOf(renderer, place));
                Line("Level", $"{tree.Depth(place)}   (the part is 1)");
                Line("Solids", solids.ToString("N0") + "   (" + renderer.TrianglesOf(place).ToString("N0") + " triangles)");
                if (renderer.HighlightedPlace == place && renderer.PickedSolidsDrawn < solids)
                    PanelStyle.ValueRow("Picked out", $"{renderer.PickedSolidsDrawn:N0} of them, spread over it",
                        $"Too large to draw it all picked out: at most {DetectorRenderer.PickedTrianglesAtMost:N0} triangles are, of solids spread evenly over the volume, enough to show where it is and its shape. The volume itself is drawn whole, as ever.");
                PanelStyle.ValueRow("Made of", MadeOf(renderer, place), "The materials of the solids drawn within it, the commonest first, with how many solids are of each.");
                if (renderer.BoxOfPlace(place, out Physics.Vec3 min, out Physics.Vec3 max))
                {
                    Line("Size (cm)", Three(max - min));
                    Line("Centre (cm)", Three(part.ToDrawn((min + max) * 0.5)));
                }
                up = tree.Parent(place);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (sceneView != null && GUILayout.Button("Go to it", GUILayout.ExpandWidth(false))) sceneView.Frame(renderer.WorldBoundsOfPlace(place), false);
                    UpALevel(renderer, up, part);
                }
                PanelStyle.Header("Part of");
            }
            else PanelStyle.Header("Part", null, null, true);

            Line("Part", part.Name);
            Line("Solids", part.Solids.ToString("N0") + "   (" + part.Triangles.ToString("N0") + " triangles)");
            Line("Size (cm)", Three(part.Max - part.Min));
            Line("Centre (cm)", Three(part.ToDrawn((part.Min + part.Max) * 0.5)));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (sceneView != null && GUILayout.Button("Go to the part", GUILayout.ExpandWidth(false))) sceneView.Frame(renderer.WorldBoundsOf(panel.Subsystem), false);
                if (((panel.Solid >= 0 && !whole) || level) && GUILayout.Button("Pick the whole part", GUILayout.ExpandWidth(false))) DetectorLabels.Pick(renderer, panel.Subsystem, -1);
            }
        }

        // The level above the one shown, picked: a button beside "Go to it" (none above the part's own).
        private static void UpALevel(DetectorRenderer renderer, int up, DetectorRenderer.Subsystem part)
        {
            if (up < 0 || up == part.Place) return;
            if (GUILayout.Button(new GUIContent("One level up", "Pick the volume this one is placed in: " + renderer.PlaceName(up) + "."), GUILayout.ExpandWidth(false)))
                DetectorLabels.PickPlace(renderer, up);
        }
    }

    [CustomEditor(typeof(DetectorViewPanel))]
    public sealed class DetectorViewPanelEditor : Editor
    {
        // Redrawn when a setting changes (the overlay asks for it), not all the time: a panel that
        // repaints constantly has the whole editor updating some two hundred times a second.
        // (While an event plays, its panel and the plots follow it.)
        // What a window shows, shown here: the same code and the same settings, in the Inspector (the one
        // page of each kind, HostedPages, shared with the ROOT Viewer).
        private static T Hosted<T>() where T : HostedPage => HostedPages.Instance<T>();

        public override void OnInspectorGUI()
        {
            var panel = (DetectorViewPanel)target;
            switch (panel.Kind)
            {
                case ViewPanelKind.Outreach:
                    OutreachTools.Draw(OutreachTools.Current);
                    return;
            }
            DrawView(panel.View, panel.Kind);
        }

        /// <summary>One of a detector's views — section, camera cut, exploded, grid and background — with all its settings (the Inspector panel's, and <see cref="Where.ViewerCamera"/>'s).</summary>
        public static void DrawView(DetectorView view, ViewPanelKind kind)
        {
            if (view == null)
            {
                PanelStyle.Warning("No detector is shown.", "Open one from " + Where.ViewerGeometry + ".");
                return;
            }
            if (kind == ViewPanelKind.Grid)
            {
                GridPanel(view);
                return;
            }
            EditorGUI.BeginChangeCheck();
            switch (kind)
            {
                case ViewPanelKind.Section: Section(view); break;
                case ViewPanelKind.CameraCut: CameraCut(view); break;
                default: Exploded(view); break;
            }
            if (EditorGUI.EndChangeCheck())
            {
                DetectorImport.RememberView(view);
                SceneView.RepaintAll();
            }
        }

        /// <summary>
        /// Puts the floor grid at the lowest point of the parts drawn and stands the figure on it.
        /// Returns that height (m), or NaN when no part is drawn.
        /// </summary>
        public static float FloorUnderDetector(DetectorView view)
        {
            DetectorRenderer renderer = view.GetComponent<DetectorRenderer>();
            DetectorGrid grid = DetectorImport.GridOf(renderer);
            if (renderer == null || grid == null) return float.NaN;
            float lowest = float.PositiveInfinity;
            foreach (DetectorPart part in renderer.GetComponentsInChildren<DetectorPart>(false))
                foreach (MeshRenderer mesh in part.GetComponentsInChildren<MeshRenderer>(false))
                    if (mesh.enabled) lowest = Mathf.Min(lowest, mesh.bounds.min.y);
            if (float.IsInfinity(lowest)) return float.NaN;
            grid.FloorHeight = lowest;
            ScaleFigure figure = renderer.GetComponentInChildren<ScaleFigure>(true);
            if (figure != null)
            {
                // by its drawn feet, wherever its pivot is
                float feet = float.PositiveInfinity;
                foreach (Renderer drawn in figure.GetComponentsInChildren<Renderer>(true)) feet = Mathf.Min(feet, drawn.bounds.min.y);
                if (!float.IsInfinity(feet)) figure.transform.position += new Vector3(0f, lowest - feet, 0f);
            }
            DetectorImport.RememberView(view);
            SceneView.RepaintAll();
            return lowest;
        }

        // The grids of the detector's own, on fixed planes, and what is behind everything.
        private static void GridPanel(DetectorView view)
        {
            DetectorGrid grid = DetectorImport.GridOf(view.GetComponent<DetectorRenderer>());
            DetectorStage stage = view.GetComponent<DetectorStage>();
            if (grid == null) return;
            EditorGUI.BeginChangeCheck();
            PanelStyle.Header("Grids", "The detector's own grids, on fixed planes.", null, true);
            bool floor = EditorGUILayout.Toggle(new GUIContent("Floor (across Y)", "A grid across Y at the height below: it stays the floor however the view turns."), grid.Floor);
            float height;
            using (new EditorGUI.DisabledScope(!floor))
            using (new EditorGUILayout.HorizontalScope())
            {
                height = EditorGUILayout.FloatField(new GUIContent("  at height (m)", "Where the floor grid is, up the world's Y. 0: level with the beam, through the middle of the detector."), grid.FloorHeight);
                if (GUILayout.Button(new GUIContent("Under it", "The floor at the detector's lowest point, as a hall's floor would be, and the figure stood on it. At beam height the grid passes through the detector and is drawn across it."), EditorStyles.miniButton, GUILayout.Width(PanelStyle.ButtonWidth)))
                {
                    FloorUnderDetector(view);
                    height = grid.FloorHeight;
                    GUI.changed = true;
                }
            }
            bool across = EditorGUILayout.Toggle(new GUIContent("Across the beam (Z)", "A grid across the beam through the detector's origin: what one sees looking along the beam."), grid.Across);
            bool along = EditorGUILayout.Toggle(new GUIContent("Along the beam (X)", "An upright grid along the beam through the detector's origin."), grid.Along);
            bool facing = EditorGUILayout.Toggle(new GUIContent("Only the one facing the view", "One grid at a time, the floor (at its height) whenever the view looks down or up by more than 15°; nearly level, the upright plane it faces more (Z across the beam, X along it). Each Scene view its own. Off: the planes above."), grid.FacingView);
            float opacity = EditorGUILayout.Slider(new GUIContent("Opacity", "How strongly the grids are drawn: 0 not at all, 1 fully."), grid.Opacity, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
            {
                grid.Floor = floor;
                grid.FloorHeight = height;
                grid.Across = across;
                grid.Along = along;
                grid.FacingView = facing;
                grid.Opacity = opacity;
                DetectorImport.RememberView(view);
                SceneView.RepaintAll();
            }
            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView != null)
            {
                bool unity = EditorGUILayout.Toggle(new GUIContent("Unity's own grid", "The Scene view's grid: one plane at a time, following the view. Switched off when these are switched on."), sceneView.showGrid);
                if (unity != sceneView.showGrid) { sceneView.showGrid = unity; sceneView.Repaint(); }
            }
            PanelStyle.Header("Cameras", "End, Side, Top, Far forward and Far backward: Scene views of their own.");
            bool cut = EditorGUILayout.Toggle(new GUIContent("Each cuts its own half", "End, Side, Top, Far forward and Far backward each cut away the half of the detector on their side of a plane across their axis (through the origin; the far ones through the middle of what they frame). Off: they show the main view's cuts."), ExtraViews.Cut);
            if (cut != ExtraViews.Cut) ExtraViews.Cut = cut;
            bool horizontal = EditorGUILayout.Toggle(new GUIContent("Beam across Top and Bottom", "Unity's Top and Bottom views (the orientation gizmo's) put the beam up the screen; on, they are turned so that it runs across, +z to the right, as in RootView's own Top camera."), HorizontalBeam.On);
            if (horizontal != HorizontalBeam.On) HorizontalBeam.On = horizontal;
            // Where the far views begin: the user's, or worked out from the detector (0).
            DetectorRenderer far = view != null ? view.GetComponent<DetectorRenderer>() : null;
            if (far != null)
            {
                ToolchainSettings settings = ToolchainSettings.Load();
                EditorGUI.BeginChangeCheck();
                using (new EditorGUILayout.HorizontalScope())
                {
                    double forward = EditorGUILayout.DoubleField(new GUIContent("Far +z from (m)", "“Far forward” frames the parts lying wholly beyond this distance along +z. 0: twice the half-length of the widest part about the collision point."), settings.FarForwardFromCm / 100);
                    PanelStyle.InlineNote($"now {ExtraViews.FarFrom(far, +1) / 100:F1} m", GUILayout.Width(70));
                    settings.FarForwardFromCm = forward * 100;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    double backward = EditorGUILayout.DoubleField(new GUIContent("Far −z from (m)", "“Far backward” frames the parts lying wholly before this distance along −z (a negative number). 0: from the detector, as above."), settings.FarBackwardFromCm / 100);
                    PanelStyle.InlineNote($"now {ExtraViews.FarFrom(far, -1) / 100:F1} m", GUILayout.Width(70));
                    settings.FarBackwardFromCm = backward * 100;
                }
                if (EditorGUI.EndChangeCheck())
                {
                    settings.Save();
                    ExtraViews.EnsureCameras();
                }
            }
            if (GUILayout.Button("Open the cameras as tabs", GUILayout.ExpandWidth(false))) ExtraViews.OpenAll();
            if (stage == null) return;
            PanelStyle.Header("Background");
            EditorGUI.BeginChangeCheck();
            bool dark = EditorGUILayout.Toggle(new GUIContent("Scene view too", "The Scene view drawn on this background rather than Unity's sky or the editor's grey."), stage.SceneView);
            Color background = EditorGUILayout.ColorField(new GUIContent("Colour", "Behind the detector. The outreach look has its own while it is on."), stage.Background);
            if (EditorGUI.EndChangeCheck())
            {
                stage.SceneView = dark;
                stage.Background = background;
                SceneView.RepaintAll();
            }
        }

        private static void Section(DetectorView view)
        {
            PanelStyle.Note(view.SectionIsPlane ? "One side of a plane is removed." : "A wedge is removed about an axis.", "Solids the cut passes through show their cross-sections.");
            view.Sectional = EditorGUILayout.Toggle("On", view.Sectional);
            using (new EditorGUI.DisabledScope(!view.Sectional))
            {
                SectionAxesField(view);
                if (view.SectionIsPlane)
                {
                    view.PlaneRange(out float low, out float high);
                    char normal = "xyz"[view.SectionAxis];
                    view.PlaneOffset = EditorGUILayout.Slider(new GUIContent($"Offset: {normal} (m)", $"Where the plane is along {normal}, in the detector's own frame."), view.PlaneOffset, low, high);
                    view.FollowCamera = EditorGUILayout.Toggle(new GUIContent("Follow camera", "On: the side toward whoever looks is removed. Off: the side further along the axis."), view.FollowCamera);
                    view.PlaneFlip = EditorGUILayout.Toggle(new GUIContent("Other side", "Remove the other side instead."), view.PlaneFlip);
                }
                else
                {
                    view.FollowCamera = EditorGUILayout.Toggle(new GUIContent("Follow camera", "On: the wedge turns to face whoever looks, opening evenly about the rotation from there. Off: one edge is fixed in the detector (the reference) and the wedge opens from it."), view.FollowCamera);
                    if (view.FollowCamera)
                    {
                        view.OpeningDegrees = EditorGUILayout.Slider(new GUIContent("Opening (°)", "Angle of the wedge removed, evenly about its middle. 180 cuts the detector in half through its axis."), view.OpeningDegrees, 0f, 360f);
                        view.RotationDegrees = EditorGUILayout.Slider(new GUIContent("Rotation (°)", "Turns the wedge about the axis from the camera's side, without moving the camera."), view.RotationDegrees, -180f, 180f);
                    }
                    else
                    {
                        view.RotationDegrees = EditorGUILayout.Slider(new GUIContent("Reference (°)", "Where the fixed edge is, as an azimuth about the axis in the detector. It stays there as the wedge opens."), view.RotationDegrees, -180f, 180f);
                        float signed = view.OpeningSide * view.OpeningDegrees;
                        float asked = EditorGUILayout.Slider(new GUIContent("Opening (± °)", "How far the wedge opens from the reference, and which way round: + the way azimuth grows, − the other. In the Scene view, drag the white handle; past the reference it opens the other way."), signed, -360f, 360f);
                        if (!Mathf.Approximately(asked, signed))
                        {
                            view.OpeningSide = asked < 0 ? -1 : 1;
                            view.OpeningDegrees = Mathf.Abs(asked);
                        }
                    }
                }
            }
            view.OutlineRemoved = EditorGUILayout.Toggle(new GUIContent("Outline cuts", "Outline what is removed: dashed lines where the cut-away part of the detector had its edges: one still sees where it was. For every cut — the section, the camera's, the cut objects'."), view.OutlineRemoved);
            using (new EditorGUI.DisabledScope(!view.OutlineRemoved))
            {
                view.OutlineInner = EditorGUILayout.Toggle(new GUIContent("Inner lines", "Each subsystem inside what was cut away outlined too, darker — also those behind others that were cut away — not only the outside of the whole."), view.OutlineInner);
                view.OutlineColour = EditorGUILayout.ColorField(new GUIContent("Outline colour"), view.OutlineColour, true, false, false);
                view.OutlineDash = EditorGUILayout.Slider(new GUIContent("Dash length (px)", "One dash and its gap together, in pixels on screen."), view.OutlineDash, 3f, 60f);
                view.OutlineOpacity = EditorGUILayout.Slider(new GUIContent("Outline strength"), view.OutlineOpacity, 0f, 1f);
            }
            Axis(view);
        }

        // The axes the section cuts along, as three switches: one is a wedge about that axis, two
        // are the plane they span.
        private static void SectionAxesField(DetectorView view)
        {
            SectionAxes now = view.SectionAxes;
            var pills = new System.Collections.Generic.List<PanelStyle.Pill>();
            foreach (SectionAxes one in new[] { SectionAxes.X, SectionAxes.Y, SectionAxes.Z })
            {
                SectionAxes axis = one;
                pills.Add(PanelStyle.Pill.Switch(axis.ToString(), $"Cut along {axis}.", (now & axis) != 0, () => view.SectionAxes = Toggled(now, axis)));
            }
            PanelStyle.Pills(new GUIContent("Cut along", "One axis: a wedge about it, with an opening and a rotation. Two axes: the plane they span, with an offset. None: a wedge about the view's axis."), pills);
            string said = Describe(view);
            PanelStyle.Note(char.ToUpperInvariant(said[0]) + said.Substring(1) + ".");
        }

        /// <summary>The choice of axes after one of them is clicked: see <see cref="DetectorView.ToggledAxes"/>.</summary>
        public static SectionAxes Toggled(SectionAxes now, SectionAxes clicked) => DetectorView.ToggledAxes(now, clicked);

        /// <summary>What the chosen axes make the section, in a few words.</summary>
        public static string Describe(DetectorView view)
        {
            char axis = "xyz"[view.SectionAxis];
            if (view.SectionIsPlane) return $"the {view.SectionAxes.ToString().ToLowerInvariant()} plane, moved along {axis}";
            return view.SectionAxes == SectionAxes.Auto ? $"a wedge about the view's axis ({axis})" : $"a wedge about {axis}";
        }

        private static void CameraCut(DetectorView view)
        {
            PanelStyle.Note("What is nearer than a plane before the camera is removed.", "Move in, and the detector opens where you look.");
            view.CameraCut = EditorGUILayout.Toggle("On", view.CameraCut);
            using (new EditorGUI.DisabledScope(!view.CameraCut))
            {
                float reach = Mathf.Max(1f, Mathf.Ceil(view.GetComponent<DetectorRenderer>().LastReport.WorldBounds.size.magnitude));
                Camera looking = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
                if (looking != null && looking.orthographic)
                {
                    view.CameraCutRange(looking, out _, out float deep);
                    view.CameraCutDistance = EditorGUILayout.Slider(new GUIContent("Depth (m)", "How deep into the detector the plane is, from the detector's nearest point along the view."), view.CameraCutDistance, 0f, Mathf.Ceil(deep * 10f) / 10f);
                    PanelStyle.Note("Measured from the detector: the Scene view has no perspective.");
                }
                else
                {
                    if (looking != null)
                    {
                        view.CameraCutRange(looking, out _, out float farSide);
                        reach = Mathf.Max(1f, Mathf.Ceil(farSide)); // as far as the detector's far side from where the view is now
                    }
                    view.CameraCutDistance = EditorGUILayout.Slider(new GUIContent("Distance (m)", "How far in front of the camera the plane is. Never nearer than the camera's own near plane."), view.CameraCutDistance, 0f, reach);
                }
                view.CameraCutDistance = EditorGUILayout.FloatField(new GUIContent("Exactly", "The same distance, typed."), view.CameraCutDistance);
            }
        }

        private static void Exploded(DetectorView view)
        {
            PanelStyle.Note("The parts move apart along an axis.", "Parts beside the centre move outward; nested layers telescope.");
            bool exploded = EditorGUILayout.Toggle("On", view.Exploded);
            if (exploded != view.Exploded) view.SwitchExploded(exploded);
            using (new EditorGUI.DisabledScope(!view.Exploded))
                view.Separation = EditorGUILayout.Slider(new GUIContent("Separation (%)", "0 is the assembled detector, 100 the widest."), view.Separation, 0f, DetectorView.MaxSeparation);
            view.ExplosionSeconds = EditorGUILayout.Slider(new GUIContent("Seconds", "How long the parts take to come apart, or back together. 0: at once."), view.ExplosionSeconds, 0f, DetectorView.MaxExplosionSeconds);
            using (new EditorGUI.DisabledScope(!view.Exploded))
            {
                view.ExplodeAxis = (ViewAxis)EditorGUILayout.EnumPopup(new GUIContent("Along", "The axis the parts move apart along. Auto takes the detector's longest extent: the beam line. It is the exploded view's own: what a section is cut about does not change it."), view.ExplodeAxis);
                if (view.ExplodeAxis == ViewAxis.Auto) PanelStyle.ValueRow(" ", "Auto: " + "xyz"[view.ExplodeAxisResolved], "The detector's longest extent.");
                else if (view.ExplodeAxisResolved != view.LongestAxis)
                    PanelStyle.Note("Nested parts slide across each other along this axis.", "The detector is longest along " + "xyz"[view.LongestAxis] + ". Taken apart along " + "xyz"[view.ExplodeAxisResolved] + ", parts that sit one inside another slide across each other instead of coming out of each other.");
            }
            DetectorLabels.Enabled = EditorGUILayout.Toggle(new GUIContent("Labels", "The name of each part of the detector written on it."), DetectorLabels.Enabled);
        }

        private static void Axis(DetectorView view)
        {
            EditorGUILayout.Space(4);
            view.Axis = (ViewAxis)EditorGUILayout.EnumPopup(new GUIContent("View axis", "The axis a section is cut about when it is given none of its own (no X, Y or Z chosen). Auto takes the detector's longest extent: the beam line."), view.Axis);
            if (view.Axis == ViewAxis.Auto) PanelStyle.ValueRow(" ", "Auto: " + "xyz"[view.ResolvedAxis]);
        }
    }

    /// <summary>The detector's own component, when its object is selected: everything, and remembered.</summary>
    [CustomEditor(typeof(DetectorView))]
    public sealed class DetectorViewEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (!EditorGUI.EndChangeCheck()) return;
            // The component brings itself in line when its values change; this only writes them down.
            EditorApplication.delayCall += () => DetectorImport.RememberView((DetectorView)target);
            SceneView.RepaintAll();
        }
    }

    /// <summary>A cut carried by an object: shape, size and centre, acting as they are changed.</summary>
    [CustomEditor(typeof(DetectorCut))]
    public sealed class DetectorCutEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var cut = (DetectorCut)target;
            PanelStyle.Note("The detector is opened around this object and follows it.", "Switch the component off to stop cutting; move the object to move the cut.");
            if (cut.enabled && !cut.IsActing)
                PanelStyle.Warning("Not acting: too many cut objects.", $"Only {DetectorCut.Limit} cut objects act at once, and {DetectorCut.Limit} came before this one.");
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
        }
    }
}
