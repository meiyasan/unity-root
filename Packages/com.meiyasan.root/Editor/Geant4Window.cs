using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What a layout saved with the Geant4 Viewer brings back: the ROOT Viewer, which now has its pages,
    /// takes its place, on the section that holds what it showed, and it closes. (Kept under its name so
    /// that such layouts still find it.)
    /// </summary>
    public sealed class Geant4Window : EditorWindow
    {
        // the Geant4 Viewer's section, as the layout saved it (Events, Gun, Scoring, Simulation)
        [SerializeField] private int tab;

        private static readonly RootWindow.Section[] Sections =
        {
            RootWindow.Section.Events, RootWindow.Section.Gun, RootWindow.Section.Gun, RootWindow.Section.Geant4,
        };

        /// <summary>The Viewer's section that holds what this window showed.</summary>
        internal RootWindow.Section Replacement => Sections[Mathf.Clamp(tab, 0, Sections.Length - 1)];

        /// <summary>For a test: the section the layout saved.</summary>
        internal int Tab { get => tab; set => tab = value; }

        private bool asked;

        private void OnEnable() => titleContent = new GUIContent("ROOT Viewer", "The Geant4 Viewer is now part of the ROOT Viewer.");

        private void OnGUI()
        {
            if (asked || EditorApplication.isPlayingOrWillChangePlaymode) return;
            asked = true;
            EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                RootViewWindow.OpenInPlaceOf<RootWindow>(this, (int)Replacement);
                Close();
            };
        }
    }
}
