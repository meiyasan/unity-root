using System.IO;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What used to be the "RootView" (Sources) window. Kept so that a layout saved with it still loads:
    /// it opens the ROOT Viewer on its Geometry tab, where its content now is, and closes.
    /// </summary>
    public sealed class SourcesWindow : EditorWindow
    {
        /// <summary>Opens the ROOT Viewer on its Geometry section.</summary>
        public static void ShowWindow() => GeometryWindow.ShowWindow(GeometryWindow.GeometryTab);

        private void OnEnable() => titleContent = new GUIContent("ROOT Viewer", "Opens the ROOT Viewer on its Geometry section.");

        // One brought back by an old layout opens the viewer on the detector and closes.
        private void OnGUI()
        {
            EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                ShowWindow();
                Close();
            };
        }
    }
}
