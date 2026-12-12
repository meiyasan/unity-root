using System.Collections.Generic;
using RootView.Geometry;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// A part of the detector in the Inspector: its object is selected in the Hierarchy or by a
    /// click in the Scene view. Shown or hidden; where it has been moved to; the level picked in it,
    /// if one was clicked (a volume, a solid) — a solid, or a part drawn as one solid, with its
    /// material and a way to change it; what the part is made of.
    /// Everything changed here is a change to the geometry, kept apart from its file and written
    /// into what is exported.
    /// </summary>
    [CustomEditor(typeof(DetectorPart))]
    public sealed class DetectorPartEditor : Editor
    {
        public override bool RequiresConstantRepaint() => false;

        private static readonly Dictionary<string, List<(string material, int solids)>> madeOf = new Dictionary<string, List<(string, int)>>();

        public override void OnInspectorGUI()
        {
            var part = (DetectorPart)target;
            DetectorRenderer renderer = part.Detector;
            DetectorRenderer.Subsystem subsystem = part.Subsystem;
            if (renderer == null || subsystem == null || renderer.Bundle == null)
            {
                PanelStyle.Note("This part's detector has been built again.", "Select the part in the Hierarchy, under Detector.");
                return;
            }
            DetectorBundle bundle = renderer.Bundle;
            GeometryEdits edits = GeometryEdits.For(bundle.Source);

            // ---- shown, moved ----
            bool shown = EditorGUILayout.Toggle(new GUIContent("Shown", "Hidden, it is not drawn, not picked, shows no cut face — and is left out of what is exported or simulated, if that is asked."), !subsystem.Hidden);
            if (shown == subsystem.Hidden)
            {
                renderer.SetSubsystemVisible(part.Index, shown);
                SceneView.RepaintAll();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                Vector3 moved = new Vector3((float)subsystem.Moved.X, (float)subsystem.Moved.Y, (float)subsystem.Moved.Z);
                EditorGUI.BeginChangeCheck();
                Vector3 asked = EditorGUILayout.Vector3Field(new GUIContent("Moved by (cm)", "Where the part is, from where the file puts it, in the detector's frame. The move tool in the Scene view does the same. It is a change to the geometry: kept, exported, simulated."), moved);
                if (EditorGUI.EndChangeCheck())
                {
                    renderer.SetSubsystemMoved(part.Index, new Vec3(asked.x, asked.y, asked.z));
                    SceneView.RepaintAll();
                }
            }
            {
                Vector3 turned = DetectorFrame.Rotation(subsystem.Turned).eulerAngles;
                for (int a = 0; a < 3; a++) if (turned[a] > 180f) turned[a] -= 360f;
                EditorGUI.BeginChangeCheck();
                Vector3 asked = EditorGUILayout.Vector3Field(new GUIContent("Turned by (°)", "How the part is turned about the detector's origin, as the scene's rotation angles. The rotate tool in the Scene view does the same. It is a change to the geometry: kept, exported, simulated. (Stretching is not: ROOT would need another solid, and the scale tool's change is undone.)"), turned);
                if (EditorGUI.EndChangeCheck())
                {
                    renderer.SetSubsystemTurned(part.Index, DetectorFrame.ToDetector(Quaternion.Euler(asked)));
                    SceneView.RepaintAll();
                }
            }
            using (new EditorGUI.DisabledScope(subsystem.Moved.SqrMagnitude == 0 && subsystem.Turned.IsIdentity))
                if (GUILayout.Button(new GUIContent("Back where the file puts it", "Undo the move and the turn."), GUILayout.ExpandWidth(false)))
                {
                    renderer.SetSubsystemTurned(part.Index, Rotation3.Identity, false);
                    renderer.SetSubsystemMoved(part.Index, Vec3.Zero);
                    SceneView.RepaintAll();
                }

            // ---- the level picked in it (a volume, a solid), and the part itself ----
            EditorGUILayout.Space(6);
            int place = renderer.HighlightedPlace;
            if (place >= 0 && renderer.SubsystemOfPlace(place) != part.Index) place = -1;
            // the solid picked in it; or, the part drawn as one solid, that solid, which the part then is
            int solid = DetectorPartPanelEditor.SolidShown(renderer, part.Index, renderer.HighlightedSolid, place);
            DetectorPartPanelEditor.Draw(renderer, part.Index, solid, place);

            // ---- the picked element's material, changed ----
            if (solid >= 0)
            {
                BundleVolume volume = bundle.Volumes[renderer.SolidAt(solid).Volume];
                string volumeName = bundle.Name(volume.Name);
                List<MaterialInfo> all = edits.MaterialList(bundle.Source, out string problem);
                if (all.Count > 0 && volume.Material >= 0 && volume.Material < bundle.Materials.Length)
                {
                    edits.Materials.TryGetValue(volumeName, out string given);
                    var names = new List<string> { "as in the file: " + bundle.Name(bundle.Materials[volume.Material].Name) };
                    foreach (MaterialInfo one in all) names.Add(one.Name);
                    int at = given != null ? Mathf.Max(0, names.IndexOf(given)) : 0;
                    int chosen = EditorGUILayout.Popup(new GUIContent("Material changed to", $"Give every volume called {volumeName} another of the geometry's materials. Kept beside the file, and in what is exported."), at, names.ToArray());
                    if (chosen != at)
                    {
                        if (chosen == 0) edits.Materials.Remove(volumeName);
                        else edits.Materials[volumeName] = names[chosen];
                        edits.Keep(bundle.Source);
                    }
                }
                else if (problem != null) PanelStyle.Warning(problem);
            }

            // ---- what the part is made of ----
            PanelStyle.Header("Made of", "The materials of the part's solids drawn, with how many solids are of each.");
            string key = bundle.Source + "|" + subsystem.Name + "|" + renderer.SolidCount;
            if (!madeOf.TryGetValue(key, out List<(string material, int solids)> materials))
            {
                var counts = new Dictionary<string, int>();
                for (int i = 0; i < renderer.SolidCount; i++)
                {
                    DetectorRenderer.Solid one = renderer.SolidAt(i);
                    if (one.Subsystem != part.Index) continue;
                    int material = bundle.Volumes[one.Volume].Material;
                    string name = material >= 0 && material < bundle.Materials.Length ? bundle.Name(bundle.Materials[material].Name) : "(none)";
                    counts.TryGetValue(name, out int n);
                    counts[name] = n + 1;
                }
                materials = new List<(string, int)>();
                foreach (KeyValuePair<string, int> count in counts) materials.Add((count.Key, count.Value));
                materials.Sort((a, b) => b.Item2.CompareTo(a.Item2));
                madeOf[key] = materials;
            }
            if (materials.Count == 0) PanelStyle.Note("Nothing of it is drawn at this level of detail.");
            foreach ((string material, int solids) in materials) PanelStyle.ValueRow(material, solids.ToString("N0") + (solids == 1 ? " solid" : " solids"));

            // Which system the part is in: as the rules say, or placed by hand (one line of the user's file).
            PanelStyle.Rule();
            {
                string placed = DetectorKinds.ChosenFor(subsystem.Name), now = DetectorKinds.SystemOf(renderer, part.Index);
                var options = new List<string> { placed == null ? $"by the rules: {now}" : "by the rules" };
                foreach (string system in DetectorKinds.Groups) options.Add(system);
                int at = placed == null ? 0 : Mathf.Max(0, options.IndexOf(placed));
                int chosen = EditorGUILayout.Popup(new GUIContent("System", "The system this part is grouped in (" + Where.ViewerGeometry + "). By the rules: what the detector's description says of it, then the rules of UserSettings/RootView-detector-systems.json. Choosing one here places this part by hand, which is one line of that file."), at, options.ToArray());
                if (chosen != at)
                {
                    DetectorKinds.Choose(subsystem.Name, chosen == 0 ? null : options[chosen]);
                    DetectorKinds.Apply(renderer);
                    SceneView.RepaintAll();
                }
            }

            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Geometry…", Where.ViewerGeometry + ": the whole tree, the materials and the changes."), GUILayout.ExpandWidth(false))) RootWindow.Open(RootWindow.Section.Geometry);
                if (GUILayout.Button(new GUIContent("Select the detector", "The detector's own object: its geometry file, its views, its tracks, hits and field."), GUILayout.ExpandWidth(false))) Selection.activeGameObject = renderer.gameObject;
            }
        }
    }

    /// <summary>
    /// What the editor does for every detector that is built: its meshes are not outlined by Unity
    /// when a part is selected (the part is picked out in RootView's own way, and an outline of two
    /// million triangles is slow and says nothing), nor is the drawing of what is picked out in it,
    /// made later at the first pick; and what the user moved is kept with the geometry's other
    /// changes — and put back on a detector built from the same file.
    ///
    /// And a part selected stays selected through a rebuild. A part's object is made at each build and
    /// goes with the next, or with a script reload, or on entering or leaving Play mode; an Inspector left
    /// holding it threw (MissingReferenceException in GameObjectInspector, then
    /// SerializedObjectNotCreatableException in TransformInspector). So before the parts go, a part
    /// selected — and the level picked in it — is remembered by name (in SessionState, which outlives a
    /// script reload), the selection moves to the detector's own object, which stays, and every
    /// Inspector follows it at once. Once the detector is built again — the same object, or a new one
    /// of the same name in its place (a detector the scene's file does not hold is made anew on going
    /// into or out of Play mode) — the selection goes back to the part of that name, and to that level
    /// as deep as it is still drawn; then it is forgotten. A selection made meanwhile is the user's own
    /// and is never overridden.
    /// </summary>
    [InitializeOnLoad]
    internal static class DetectorHierarchy
    {
        static DetectorHierarchy()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            DetectorRenderer.AnyRebuilt -= OnRebuilt;
            DetectorRenderer.AnyRebuilt += OnRebuilt;
            DetectorRenderer.PartMoved -= OnMoved;
            DetectorRenderer.PartMoved += OnMoved;
            DetectorRenderer.PartsGoing -= OnPartsGoing;
            DetectorRenderer.PartsGoing += OnPartsGoing;
            DetectorRenderer.PickedDrawn -= OnPickedDrawn;
            DetectorRenderer.PickedDrawn += OnPickedDrawn;
            AssemblyReloadEvents.beforeAssemblyReload -= BeforePartsGo;
            AssemblyReloadEvents.beforeAssemblyReload += BeforePartsGo;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.delayCall += () =>
            {
                foreach (DetectorRenderer renderer in DetectorRenderer.All)
                    if (renderer != null) OnRebuilt(renderer);
            };
            // A detector built again by the reload before this class was listening: its part selected again at
            // the first update (not by delayCall, which waits for the editor to be focused).
            EditorApplication.update -= SelectAgainLater;
            EditorApplication.update += SelectAgainLater;
        }

        // ---- the selection kept through a rebuild ----

        /// <summary>Where the part selected is remembered while its detector is rebuilt (lines: the detector, its path in the scene, the part, then the levels below it).</summary>
        internal const string KeptKey = "RootView.Detector.SelectionKept";

        private static bool IsPartOf(DetectorRenderer renderer, Object one) =>
            (one is GameObject chosen && renderer.IsGenerated(chosen)) || (one is DetectorPartPanel panel && panel.Renderer == renderer);

        // A script reload, or Play mode entered or left: every detector's parts are about to go (in its
        // OnDisable), and the Inspectors are about to be kept as they are and made again after — an editor of a
        // part made again for a part gone is what threw. So the selection moves to the detector now, and every
        // Inspector follows it at once, before it is kept (a locked one stays on what it is locked on).
        private static void BeforePartsGo()
        {
            bool moved = false;
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
                if (renderer != null) moved |= MoveToDetector(renderer);
            if (moved) InspectorAccess.RebuildInspectors();
        }

        private static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode || change == PlayModeStateChange.ExitingPlayMode) BeforePartsGo();
        }

        // The parts of a detector are about to go (Discard, at a rebuild or in OnDisable).
        private static void OnPartsGoing(DetectorRenderer renderer) => MoveToDetector(renderer);

        // If a part of a detector is selected, the selection moves to the detector's own object, and the part
        // (and the level picked in it) is remembered by name. True if it moved.
        private static bool MoveToDetector(DetectorRenderer renderer)
        {
            if (renderer == null) return false;
            bool ours = false;
            foreach (Object one in Selection.objects) ours |= IsPartOf(renderer, one);
            if (!ours) return false;
            int part = -1;
            if (Selection.activeObject is DetectorPartPanel panel && panel.Renderer == renderer) part = panel.Subsystem;
            else if (Selection.activeObject is GameObject chosen) part = OrbitCamera.PartOf(renderer, chosen); // -1: the holder of the parts
            if (part >= 0 && part < renderer.Subsystems.Count)
            {
                var lines = new List<string> { renderer.gameObject.GetInstanceID().ToString(), PathInScene(renderer.gameObject), renderer.Subsystems[part].Name };
                // the level picked in it, by the names below the part's own
                int place = renderer.HighlightedPlace;
                if (place >= 0 && renderer.SubsystemOfPlace(place) == part)
                {
                    List<string> path = renderer.PlacePath(place);
                    for (int k = 1; k < path.Count; k++) lines.Add(path[k]);
                }
                SessionState.SetString(KeptKey, string.Join("\n", lines));
                EditorApplication.update -= SelectAgainLater;
                EditorApplication.update += SelectAgainLater;
            }
            Selection.activeObject = renderer.gameObject;
            return true;
        }

        private static string PathInScene(GameObject one)
        {
            string path = one.name;
            for (Transform up = one.transform.parent; up != null; up = up.parent) path = up.name + "/" + path;
            return one.scene.name + ":" + path;
        }

        // At the editor's next update, once: if the detector was not built again meanwhile, it is not coming back now.
        // (Not while the editor goes into or out of Play mode: the scene the detector comes back in is not there yet.)
        private static void SelectAgainLater()
        {
            if (EditorApplication.isPlaying != EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= SelectAgainLater;
            SelectAgain(null);
        }

        /// <summary>
        /// The part remembered selected again, if its detector is built (<paramref name="rebuilt"/>: the one
        /// just built; null: whichever it is), and forgotten. Nothing is selected again unless the selection is
        /// still that detector's own object (or empty, the detector being a new object of the same name in the
        /// same place of the scene): what the user chose meanwhile stays.
        /// </summary>
        internal static void SelectAgain(DetectorRenderer rebuilt)
        {
            string kept = SessionState.GetString(KeptKey, string.Empty);
            if (kept.Length == 0) return;
            string[] lines = kept.Split('\n');
            if (lines.Length < 3) { SessionState.EraseString(KeptKey); return; }
            DetectorRenderer renderer = null;
            foreach (DetectorRenderer one in DetectorRenderer.All)
                if (one != null && (one.gameObject.GetInstanceID().ToString() == lines[0] || PathInScene(one.gameObject) == lines[1])) { renderer = one; break; }
            // Another detector built: not the one remembered, which may still come.
            if (rebuilt != null && renderer != rebuilt) return;
            SessionState.EraseString(KeptKey);
            if (renderer == null) return;
            // Still the detector's own object selected; or the detector made anew — one the scene's file does
            // not hold is, going into or out of Play mode — and nothing selected, the old object having gone
            // with the scene it was in: nobody can choose anything in between.
            bool same = Selection.activeObject == renderer.gameObject;
            bool madeAnew = Selection.activeObject == null && renderer.gameObject.GetInstanceID().ToString() != lines[0];
            if (!same && !madeAnew) return;
            int part = -1;
            for (int i = 0; i < renderer.Subsystems.Count && part < 0; i++)
                if (renderer.Subsystems[i].Name == lines[2]) part = i;
            if (part < 0) return; // not drawn at this level of detail, or not in this file: the detector stays selected
            var below = new List<string>();
            for (int k = 3; k < lines.Length; k++) below.Add(lines[k]);
            int place = renderer.PlaceAlong(part, below);
            if (place >= 0) DetectorLabels.PickPlace(renderer, place);
            else DetectorLabels.Pick(renderer, part, -1);
        }

        // Unity is told not to outline the generated meshes when a part is selected.
        private static void HideOutlines(DetectorRenderer renderer)
        {
            if (renderer == null) return;
            foreach (MeshRenderer mesh in renderer.GetComponentsInChildren<MeshRenderer>(true))
                if (mesh.GetComponentInParent<ScaleFigure>() == null) EditorUtility.SetSelectedRenderState(mesh, EditorSelectedRenderState.Hidden);
        }

        // Nor what is picked out, drawn once more under the part's object (made after the build, at the first
        // pick): the part selected, Unity would outline it as a child of the selection at every repaint.
        private static void OnPickedDrawn(DetectorRenderer renderer, MeshRenderer drawing)
        {
            if (drawing != null) EditorUtility.SetSelectedRenderState(drawing, EditorSelectedRenderState.Hidden);
        }

        private static void OnRebuilt(DetectorRenderer renderer)
        {
            HideOutlines(renderer);
            if (renderer == null) return;
            if (renderer.Bundle == null) return;
            GeometryEdits edits = GeometryEdits.For(renderer.Bundle.Source);
            for (int i = 0; i < renderer.Subsystems.Count; i++)
            {
                if (edits.Moves.TryGetValue(renderer.Subsystems[i].Name, out double[] by) && by != null && by.Length == 3)
                    renderer.SetSubsystemMoved(i, new Vec3(by[0], by[1], by[2]), false);
                if (edits.Turns.TryGetValue(renderer.Subsystems[i].Name, out double[] turn) && turn != null && turn.Length == 9)
                    renderer.SetSubsystemTurned(i, Rotation3.FromArray(turn), false);
            }
            // a part selected before the build: selected again, its parts now in place
            SelectAgain(renderer);
        }

        private static void OnMoved(DetectorRenderer renderer, int index)
        {
            if (renderer == null || renderer.Bundle == null || index < 0 || index >= renderer.Subsystems.Count) return;
            DetectorRenderer.Subsystem part = renderer.Subsystems[index];
            GeometryEdits edits = GeometryEdits.For(renderer.Bundle.Source);
            if (part.Moved.SqrMagnitude > 0) edits.Moves[part.Name] = new[] { part.Moved.X, part.Moved.Y, part.Moved.Z };
            else edits.Moves.Remove(part.Name);
            if (!part.Turned.IsIdentity) edits.Turns[part.Name] = part.Turned.ToArray();
            else edits.Turns.Remove(part.Name);
            edits.Keep(renderer.Bundle.Source);
            SceneView.RepaintAll();
        }
    }
}
