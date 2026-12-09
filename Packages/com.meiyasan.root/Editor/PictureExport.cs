#if FORGE_TOOLKIT
using System.IO;
using Forge.Toolkit;
using RootView.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// A picture of the detector as a Scene view shows it, as a PNG or an SVG, on no background unless asked:
    /// the Forge Toolkit's Scene Picture (Forge.Toolkit.ScenePicture, which takes it and says how), written
    /// from Writer > Picture (<see cref="Where.WriterPicture"/>, whose rows set it), the Cameras menu and the
    /// detector's Inspector, and taken from its line in the Hierarchy. Only where the toolkit is in the project.
    ///
    /// What is the detector's own is set for each picture: the same cuts (a camera tab's own found by the
    /// camera that stands for it), no grid unless asked, tracks and hits as wide as on the screen whatever the
    /// picture's size, and the screen's edge smoothing left off where the picture is averaged instead.
    /// In the Hierarchy the detector's line has the tracks before its name and the picture's camera, and a
    /// double click on one of the detector's cameras puts the view there with that camera's cut.
    /// </summary>
    [InitializeOnLoad]
    public static class PictureExport
    {
        private const string GridPref = "RootView.Picture.Grid", FolderPref = "RootView.Writer.PictureFolder";
        private static readonly int PictureScaleId = Shader.PropertyToID("_RVPictureScale");

        /// <summary>No background behind the detector (else the view's own): the toolkit's setting.</summary>
        public static bool Transparent { get => ScenePicture.Transparent; set => ScenePicture.Transparent = value; }

        /// <summary>How many times larger than the view the picture is, each way: 1, 2 or 4. The toolkit's setting.</summary>
        public static int Scale { get => ScenePicture.Scale; set => ScenePicture.Scale = value; }

        /// <summary>The grid in the picture too.</summary>
        public static bool WithGrid
        {
            get => EditorPrefs.GetBool(GridPref, false);
            set => EditorPrefs.SetBool(GridPref, value);
        }

        /// <summary>The Scene view a picture is of when none is said: the one last used, else the main one.</summary>
        internal static SceneView View => SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView : ExtraViews.Main;
        private static Texture tracks;

        static PictureExport()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            ScenePicture.Taking += Taking;
            ScenePicture.Taken += Taken;
            // The detector's line in the Hierarchy: the tracks of the band's first button before its name, and the picture's camera.
            HierarchyCameras.Icons.Add(line =>
            {
                if (!line.TryGetComponent(out DetectorRenderer _)) return null;
                if (tracks == null) tracks = RootBand.Icon("EventPlayer");
                return tracks;
            });
            HierarchyCameras.Pictured.Add(line => line.TryGetComponent(out DetectorRenderer _));
            // What that picture before the name is, said to the pointer resting on it.
            EditorApplication.hierarchyWindowItemOnGUI -= IconTip;
            EditorApplication.hierarchyWindowItemOnGUI += IconTip;
            // A double click on a camera: the detector's own with its cut, and "Main" in the Cameras menu brings the view back.
            HierarchyCameras.Looks.Add((camera, view) =>
            {
                if (DetectorRenderer.All.Count == 0) return false;
                ExtraViews.LookThrough(camera, view);
                return true;
            });
        }

        private static readonly GUIContent DetectorTip = new GUIContent(string.Empty, "A detector of RootView: its geometry, drawn from a GDML or ROOT file. Its settings are in " + Where.Viewer + ".");

        private static void IconTip(int id, Rect row)
        {
            if (Event.current.type != EventType.Repaint) return;
            var icon = new Rect(row.x, row.y, 16f, row.height);
            if (!icon.Contains(Event.current.mousePosition)) return;
#if UNITY_6000_3_OR_NEWER // InstanceIDToObject is obsolete there
            Object found = EditorUtility.EntityIdToObject(id);
#else
            Object found = EditorUtility.InstanceIDToObject(id);
#endif
            if (found is GameObject line && line.TryGetComponent(out DetectorRenderer _)) GUI.Label(icon, DetectorTip);
        }

        // What a picture changes for its drawing, to put back after.
        private static System.Func<Camera, (int Axis, float Offset)?> ownCut;
        private static bool smoothing;
        private static Camera gridNotFor;

        private static void Taking(ScenePicture.Shot shot)
        {
            ownCut = DetectorView.OwnCutFor;
            smoothing = EdgeSmoothing.On;
            gridNotFor = DetectorGrid.NotFor;
            // Tracks and hits are as wide in the picture as on the screen, whatever its size.
            ViewScale.Picture = shot.Scale;
            Shader.SetGlobalFloat(PictureScaleId, shot.Scale);
            // A camera tab's own cut is found by its view's camera: the picture's stands for it.
            // (Through a camera of the scene it is found by where it stands, as that camera's own.)
            System.Func<Camera, (int Axis, float Offset)?> was = ownCut;
            if (was != null && shot.Through == null) DetectorView.OwnCutFor = asked => was(asked == shot.Camera ? shot.Seen : asked);
            // The Scene view's own smoothing looks at contrast, which differs between the two backgrounds.
            if (shot.Averaged) EdgeSmoothing.On = false;
            if (!WithGrid) DetectorGrid.NotFor = shot.Camera;
        }

        private static void Taken(ScenePicture.Shot shot)
        {
            ViewScale.Picture = 0f;
            Shader.SetGlobalFloat(PictureScaleId, 0f);
            DetectorGrid.NotFor = gridNotFor;
            EdgeSmoothing.On = smoothing;
            DetectorView.OwnCutFor = ownCut;
        }

        /// <summary>
        /// Asks where (the folder last written to; the Desktop at first), then writes a picture of that Scene
        /// view there: a PNG ("png") or an SVG ("svg"), from where the view looks or through a camera of the
        /// scene, as large and on the background set in Writer > Picture. What came of it, in a line — what was
        /// written, or what went wrong — with the file; null when no file was chosen.
        /// </summary>
        public static string Write(SceneView view, string extension, Camera through, out string path, out bool failed)
        {
            path = null;
            failed = false;
            if (view == null)
            {
                failed = true;
                return "No Scene view is open: a picture is of one.";
            }
            string folder = EditorPrefs.GetString(FolderPref, string.Empty);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) folder = System.Environment.GetFolderPath(System.Environment.SpecialFolder.Desktop);
            // named as the toolkit names its own: the scene (or the camera) and when
            string scene = EditorSceneManager.GetActiveScene().name;
            string name = through != null ? through.name : string.IsNullOrEmpty(scene) ? "Scene" : scene;
            string chosen = EditorUtility.SaveFilePanel("Write a picture of the Scene view", folder, name + " " + System.DateTime.Now.ToString("yyyy-MM-dd HHmmss"), extension);
            if (string.IsNullOrEmpty(chosen)) return null;
            EditorPrefs.SetString(FolderPref, Path.GetDirectoryName(chosen));
            path = chosen;
            int width, height;
            string problem;
            bool written;
            try
            {
                // the toolkit's own drawing, which raises Taking and Taken: the detector's cuts and grid are set for it
                written = ScenePicture.Save(view, chosen, Scale, Transparent, out width, out height, out problem, through);
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException)
            {
                written = false;
                width = height = 0;
                problem = e.Message;
            }
            if (!written)
            {
                failed = true;
                return "The picture could not be written: " + problem;
            }
            return $"Written: {Path.GetFileName(chosen)}, {width} × {height}" + (Transparent ? ", no background" : string.Empty) + ".";
        }
    }
}
#endif
