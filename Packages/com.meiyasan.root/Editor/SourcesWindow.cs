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
        private GeometryWindow hosted;

        /// <summary>The Detectors window, on its Geometry tab.</summary>
        public static void ShowWindow() => GeometryWindow.ShowWindow(GeometryWindow.GeometryTab);

        private void OnEnable() => titleContent = new GUIContent("Detectors", "The detector: its geometry, its fields, the maps scored on it.");

        private void OnDisable()
        {
            if (hosted != null) DestroyImmediate(hosted);
        }

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            if (hosted == null)
            {
                hosted = CreateInstance<GeometryWindow>();
                hosted.hideFlags = HideFlags.HideAndDontSave;
            }
            hosted.DrawWindow(this);
        }
    }
}
