#if FORGE_TOOLKIT
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The detector's Inspector (its object chosen in the Hierarchy): a picture of it written from there, then
    /// its settings as ever. The picture is the Writer's (<see cref="WriterWindow.WritePicture"/>): what was
    /// written is said in Writer > Picture.
    /// </summary>
    [CustomEditor(typeof(DetectorRenderer))]
    internal sealed class DetectorRendererEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Picture", "The Scene view as it is now, written as a picture: on no background unless " + Where.WriterPicture + " says otherwise, and as large as chosen there."), GUILayout.Width(EditorGUIUtility.labelWidth - 4f));
                SceneView view = PictureExport.View;
                using (new EditorGUI.DisabledScope(view == null))
                {
                    // taken once the Inspector has drawn: a picture draws the scene again with cameras of its own
                    if (GUILayout.Button(new GUIContent("Write PNG…", "A PNG of the Scene view: where is asked. What was written is said in " + Where.WriterPicture + "."), EditorStyles.miniButtonLeft)) { EditorApplication.delayCall += () => WriterWindow.WritePicture("png"); }
                    if (GUILayout.Button(new GUIContent("Write SVG…", "The same picture inside an SVG file, for drawing and layout programs: an image, not lines and shapes."), EditorStyles.miniButtonRight)) { EditorApplication.delayCall += () => WriterWindow.WritePicture("svg"); }
                }
            }
            EditorGUILayout.Space(2);
            DrawDefaultInspector();
        }
    }
}
#endif
