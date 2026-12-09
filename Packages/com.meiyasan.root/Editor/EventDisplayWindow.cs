using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What a layout saved with the Event Display brings back: the ROOT Viewer, which now has its pages,
    /// takes its place, on the section that holds what it showed, and it closes. (Kept under its name so
    /// that such layouts still find it.)
    /// </summary>
    public sealed class EventDisplayWindow : EditorWindow
    {
        // the Event Display's section, as the layout saved it (Setup, Event, Filter, Style, Outreach)
        [SerializeField] private int tab;

        private static readonly RootWindow.Section[] Sections =
        {
            RootWindow.Section.Experiment, RootWindow.Section.Particles, RootWindow.Section.Filter, RootWindow.Section.Style, RootWindow.Section.Outreach,
        };

        /// <summary>The Viewer's section that holds what this window showed.</summary>
        internal RootWindow.Section Replacement => Sections[Mathf.Clamp(tab, 0, Sections.Length - 1)];

        /// <summary>For a test: the section the layout saved.</summary>
        internal int Tab { get => tab; set => tab = value; }

        private bool asked;

        private void OnEnable() => titleContent = new GUIContent("ROOT Viewer", "The Event Display is now part of the ROOT Viewer.");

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
