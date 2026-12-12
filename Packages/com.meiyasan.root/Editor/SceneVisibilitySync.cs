using System.Collections.Generic;
using System.Reflection;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RootView.EditorTools
{
    /// <summary>
    /// The Hierarchy's eye and hand held to by everything RootView draws and picks in the Scene view.
    ///
    /// Unity hides an object's own renderers and keeps them from its picking. RootView draws through objects it
    /// generates — kept out of the Hierarchy, which Unity's eye passes over, or listed there but made again at each reload
    /// or rebuild, long after the click, when Unity shows them whatever was said of the ones before — and through passes
    /// of its own before a camera renders, and it picks by its own means. So the eye and the hand are put where RootView's
    /// runtime code can ask them (<see cref="SceneViewVisibility"/>), taken again whenever they change or a detector is
    /// rebuilt, and kept through reloads; while a Scene view's camera renders, the generated renderers of what the eye
    /// hides are switched off, and on again before any other camera renders; and the Scene view's clicks ask before they
    /// pick (DetectorLabels, DetectorSceneInput). Shown again, everything comes back at once.
    /// </summary>
    [InitializeOnLoad]
    public static class SceneVisibilitySync
    {
        // What is remembered of the places of the detectors' parts, kept through script reloads (SessionState).
        private const string RememberedKey = "RootView.SceneVisibility.Places";

        static SceneVisibilitySync()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            SceneViewVisibility.OwnHidden = target => target != null && SceneVisibilityManager.instance.IsHidden(target);
            SceneViewVisibility.OwnPickingOff = target => target != null && SceneVisibilityManager.instance.IsPickingDisabled(target);
            SceneViewVisibility.Applied = AppliedTest();
            SceneVisibilityManager.visibilityChanged -= Refresh;
            SceneVisibilityManager.visibilityChanged += Refresh;
            SceneVisibilityManager.pickingChanged -= Refresh;
            SceneVisibilityManager.pickingChanged += Refresh;
            // objects made, gone or moved (a scene opened, an object moved under a hidden one): asked again
            EditorApplication.hierarchyChanged -= HierarchyChanged;
            EditorApplication.hierarchyChanged += HierarchyChanged;
            DetectorRenderer.AnyRebuilt -= Rebuilt;
            DetectorRenderer.AnyRebuilt += Rebuilt;
            DetectorRenderer.PickedDrawn -= PickedDrawn;
            DetectorRenderer.PickedDrawn += PickedDrawn;
            RenderPipelineManager.beginCameraRendering -= Before;
            RenderPipelineManager.beginCameraRendering += Before;
            RenderPipelineManager.endCameraRendering -= After;
            RenderPipelineManager.endCameraRendering += After;
            AssemblyReloadEvents.beforeAssemblyReload -= SwitchBackOn;
            AssemblyReloadEvents.beforeAssemblyReload += SwitchBackOn;
            // at once, not at the editor's next turn: what the eye hides stays hidden through every reload
            try
            {
                SceneViewVisibility.Remember(SessionState.GetString(RememberedKey, ""));
                wasIsolated = SceneVisibilityManager.instance.IsCurrentStageIsolated();
                Taken(false); // the parts made again already, if they are: as their places were (nothing else forgotten yet)
                Quietly();
            }
            catch (System.Exception) { EditorApplication.delayCall += Refresh; }
        }

        // The Scene view's own switch for the eye (scene visibility, in its toolbar), which Unity sets for each view before
        // the view draws or handles the pointer. Internal to Unity: read through reflection, and taken as on if that fails.
        private static System.Func<bool> AppliedTest()
        {
            try
            {
                System.Type state = typeof(SceneVisibilityManager).Assembly.GetType("UnityEditor.SceneVisibilityState");
                MethodInfo getter = state?.GetProperty("visibilityActive", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetGetMethod(true);
                if (getter == null || getter.ReturnType != typeof(bool) || getter.GetParameters().Length != 0) return null;
                var read = (System.Func<bool>)System.Delegate.CreateDelegate(typeof(System.Func<bool>), getter);
                return () =>
                {
                    try { return read(); }
                    catch (System.Exception) { return true; }
                };
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        /// <summary>How many times the generated renderers were switched off for a Scene view (for checking).</summary>
        public static int SwitchedOffTimes { get; private set; }

        /// <summary>How many times the scenes were walked for the generated renderers to switch off (for checking that it is not every frame).</summary>
        public static int Walks { get; private set; }

        /// <summary>The generated renderers switched off while a Scene view's camera renders, as last found (for checking).</summary>
        public static IReadOnlyList<Renderer> HiddenRenderers => hiddenRenderers;

        /// <summary>What the eye and the hand say now: taken again for every object, and the Scene views drawn again.</summary>
        public static void Refresh()
        {
            Taken(true);
            Quietly();
            SceneView.RepaintAll();
        }

        // The same without the taking or the repaint (a rebuild draws itself again), the renderers to switch off to be found again.
        private static void Quietly()
        {
            Ask();
            listMade = false;
        }

        // The hierarchy changed: what is said of each object is asked again, but the renderers to switch off are found
        // again only if the counts of objects say so (HierarchyGrew) or the eye now hides something it did not: the
        // hierarchy changes often, and a walk over the scenes is not made for each change.
        private static void HierarchyChanged()
        {
            bool before = SceneViewVisibility.AnyHidden;
            Ask();
            if (SceneViewVisibility.AnyHidden != before) listMade = false;
        }

        // Whether anything is hidden, or has its picking off, in the scenes open; every answer kept forgotten.
        private static void Ask()
        {
            bool anyHidden = false, anyPickingOff = false;
            SceneVisibilityManager manager = SceneVisibilityManager.instance;
            if (manager != null)
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (!scene.IsValid() || !scene.isLoaded) continue;
                    anyHidden |= manager.AreAnyDescendantsHidden(scene);
                    anyPickingOff |= manager.IsPickingDisabledOnAnyDescendant(scene);
                }
                // isolating (Shift+H) hides all the rest
                anyHidden |= manager.IsCurrentStageIsolated();
            }
            SceneViewVisibility.Changed(anyHidden, anyPickingOff);
        }

        private static bool wasIsolated;
        private static readonly List<GameObject> listed = new List<GameObject>();
        private static readonly List<Transform> under = new List<Transform>();

        // What the Hierarchy says of every object of the detectors that RootView made and the Hierarchy lists, taken for its
        // place (SceneViewVisibility.Take), and kept through reloads. Whole: these are all of them (a place gone is forgotten).
        private static void Taken(bool whole)
        {
            // Asking Unity whether an object is hidden may first bring its own state up to date after a change of the
            // hierarchy (a rebuild), and that says the visibility changed: Refresh, so this, within itself, which
            // emptied the list being gone through ("Collection was modified": no detector could be built, and no click
            // went down its levels). Asked within, it is only noted, and taken again once this one is over.
            if (taking)
            {
                takeAgain = true;
                takeWhole |= whole;
                return;
            }
            taking = true;
            try
            {
                for (int round = 0; round < 3; round++)
                {
                    takeAgain = false;
                    takeWhole = false;
                    TakenOnce(whole);
                    if (!takeAgain) break;
                    whole = takeWhole;
                }
            }
            finally
            {
                taking = false;
                takeAgain = false;
                takeWhole = false;
            }
        }

        private static bool taking, takeAgain, takeWhole;

        private static void TakenOnce(bool whole)
        {
            bool isolated = false;
            SceneVisibilityManager manager = SceneVisibilityManager.instance;
            if (manager != null)
            {
                bool now = manager.IsCurrentStageIsolated();
                isolated = now && !wasIsolated; // an isolation begun: Unity has just set every object's eye
                wasIsolated = now;
            }
            listed.Clear();
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
            {
                if (renderer == null) continue;
                renderer.GetComponentsInChildren(true, under); // each object before what hangs under it
                foreach (Transform each in under)
                {
                    HideFlags flags = each.gameObject.hideFlags;
                    if ((flags & HideFlags.DontSaveInEditor) != 0 && (flags & HideFlags.HideInHierarchy) == 0) listed.Add(each.gameObject);
                }
            }
            under.Clear();
            SceneViewVisibility.Take(listed, isolated, whole);
            listed.Clear();
            SessionState.SetString(RememberedKey, SceneViewVisibility.Remembered);
        }

        // A detector made its parts again: taken as their places were, or as the Hierarchy is sure of them.
        private static void Rebuilt(DetectorRenderer renderer)
        {
            Taken(true);
            Quietly();
        }

        // what is picked out, drawn under the part's object (made at the first pick, moved to the part picked)
        private static void PickedDrawn(DetectorRenderer renderer, MeshRenderer drawing) => Quietly();

        // ---- the generated renderers, switched off for the Scene view -----------------------------------------------

        private static readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        private static readonly List<Renderer> switchedOff = new List<Renderer>();
        private static readonly List<Renderer> found = new List<Renderer>();
        private static readonly List<GameObject> rootObjects = new List<GameObject>();
        // The scenes' roots and how many objects each held when the renderers were found, and how many roots there were:
        // an object made or gone since changes a count, which is seen without a walk.
        private static readonly List<KeyValuePair<Transform, int>> roots = new List<KeyValuePair<Transform, int>>();
        private static int rootsFound;
        private static bool listMade;

        // Before a camera renders: a Scene view's leaves out the generated renderers the eye hides there. Unity's culling
        // comes after this, so what is switched off here is simply not drawn by this camera.
        private static void Before(ScriptableRenderContext context, Camera camera)
        {
            SwitchBackOn(); // whatever a camera before left off: every other camera draws them
            if (!SceneViewVisibility.AnyHidden || camera == null || camera.cameraType != CameraType.SceneView) return;
            if (SceneViewVisibility.Applied != null && !SceneViewVisibility.Applied()) return; // the view draws hidden objects too
            // found again if objects were made or have gone since (a count changed), or one found has gone: made anew one
            // for one (a field drawn again), its new one is to be left out by this very camera
            if (!listMade || HierarchyGrew() || AnyGone()) FindHidden();
            for (int i = 0; i < hiddenRenderers.Count; i++)
            {
                Renderer drawing = hiddenRenderers[i];
                if (drawing == null || drawing.forceRenderingOff) continue; // off already, by its owner: left as it is
                drawing.forceRenderingOff = true;
                switchedOff.Add(drawing);
            }
            if (switchedOff.Count > 0) SwitchedOffTimes++;
        }

        private static void After(ScriptableRenderContext context, Camera camera) => SwitchBackOn();

        /// <summary>Every renderer switched off for a Scene view switched on again.</summary>
        public static void SwitchBackOn()
        {
            for (int i = 0; i < switchedOff.Count; i++)
                if (switchedOff[i] != null) switchedOff[i].forceRenderingOff = false;
            switchedOff.Clear();
        }

        // The generated renderers of the scenes that the eye hides: those of objects RootView made (unsaved), under an
        // object hidden itself or hidden through what it hangs under. A walk over the scenes, made only when something
        // changed: the eye, the hand, the hierarchy, a rebuild.
        private static void FindHidden()
        {
            Walks++;
            hiddenRenderers.Clear();
            roots.Clear();
            rootsFound = 0;
            listMade = true;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded) continue;
                scene.GetRootGameObjects(rootObjects);
                rootsFound += rootObjects.Count;
                foreach (GameObject root in rootObjects)
                {
                    if (root == null) continue;
                    roots.Add(new KeyValuePair<Transform, int>(root.transform, root.transform.hierarchyCount));
                    root.GetComponentsInChildren(true, found);
                    foreach (Renderer drawing in found)
                        if (drawing != null && (drawing.gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0 && SceneViewVisibility.Hidden(drawing.gameObject))
                            hiddenRenderers.Add(drawing);
                }
            }
            found.Clear();
            rootObjects.Clear();
        }

        // Whether an object was made or has gone since the renderers were found (a layer's drawing, made when an event is
        // shown; a detector added): a count for each scene and each root, no walk.
        private static bool HierarchyGrew()
        {
            int count = 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded) count += scene.rootCount;
            }
            if (count != rootsFound) return true;
            for (int i = 0; i < roots.Count; i++)
                if (roots[i].Key == null || roots[i].Key.hierarchyCount != roots[i].Value) return true;
            return false;
        }

        // Whether a renderer found has gone since (destroyed, perhaps to be made again in its place: the counts say nothing then).
        private static bool AnyGone()
        {
            for (int i = 0; i < hiddenRenderers.Count; i++)
                if (hiddenRenderers[i] == null) return true;
            return false;
        }

        /// <summary>
        /// What a camera would leave out now, as it renders: switched off for a Scene view's camera, then on again. For
        /// checking without a Scene view: <paramref name="camera"/> any camera, of the Scene view's type or not;
        /// <paramref name="afresh"/>, the renderers found again first (what a test has just made and hidden included),
        /// else found again only as a Scene view's camera would find them (see <see cref="Walks"/>).
        /// </summary>
        public static int SwitchOffFor(Camera camera, bool afresh = true)
        {
            if (afresh) listMade = false;
            Before(default, camera);
            return switchedOff.Count;
        }
    }
}
