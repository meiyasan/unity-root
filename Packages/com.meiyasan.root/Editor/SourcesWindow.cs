using System.IO;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What used to be the "RootView" (Sources) window: now the Detectors window, wherever a tab of it
    /// was docked — the same content (<see cref="GeometryWindow"/>) under the same name. Also holds the
    /// choice of the geometry file, which the Detectors window's Geometry tab shows at its top.
    /// </summary>
    public sealed class SourcesWindow : EditorWindow
    {
        /// <summary>The ROOT Viewer's Detector section, on its Geometry page.</summary>
        public static void ShowWindow() => GeometryWindow.ShowWindow(GeometryWindow.GeometryTab);

        private void OnEnable() => titleContent = new GUIContent("Detectors", "The detector: its geometry, its fields, the maps scored on it.");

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
