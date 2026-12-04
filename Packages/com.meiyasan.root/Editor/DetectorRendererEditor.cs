#if FORGE_TOOLKIT
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The detector's Inspector (its object chosen in the Hierarchy): a picture of it saved from there, then its
    /// settings as ever.
    /// </summary>
    [CustomEditor(typeof(DetectorRenderer))]
    internal sealed class DetectorRendererEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Picture", "The Scene view as it is now, saved as a picture: on no background unless ROOT > View > Picture says otherwise, and as large as chosen there."), GUILayout.Width(EditorGUIUtility.labelWidth - 4f));
                SceneView view = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView : ExtraViews.Main;
                using (new EditorGUI.DisabledScope(view == null))
                {
                    if (GUILayout.Button(new GUIContent("Save PNG…", "A PNG of the Scene view."), EditorStyles.miniButtonLeft)) { EditorApplication.delayCall += () => PictureExport.SaveAs(view, "png"); }
                    if (GUILayout.Button(new GUIContent("Save SVG…", "The same picture inside an SVG file, for drawing and layout programs: an image, not lines and shapes."), EditorStyles.miniButtonRight)) { EditorApplication.delayCall += () => PictureExport.SaveAs(view, "svg"); }
                }
            }
            EditorGUILayout.Space(2);
            DrawDefaultInspector();
        }
    }
}
#endif
