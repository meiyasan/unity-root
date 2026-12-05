using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The Geant4 Viewer: the particle gun and the simulation run here, in the geometry and field shown,
    /// with their own events — never mixed with what is read from a file. Fire stays in sight above the sections.
    /// </summary>
    public sealed class Geant4Window : RootViewWindow
    {
        public enum Tab { Events, Gun, Scoring, Simulation }

        private static readonly GUIContent[] Names =
        {
            new GUIContent("Events", "The events the gun fired; simulating one again; what the last Fire did."),
            new GUIContent("Gun", "What the gun fires: the particle, its momentum and direction, how many; the beams."),
            new GUIContent("Scoring", "Surfaces that score hits where particles cross them, without a simulation."),
            new GUIContent("Simulation", "Whether the gun's events are simulated here by Geant4, and how: the physics list, thresholds, seed, threads."),
        };

        protected override string Title => "Geant4 Viewer";
        protected override string Purpose => "The particle gun and the simulation run here (Geant4), with their own events.";
        protected override GUIContent[] TabNames => Names;

        [MenuItem("ROOT/Geant4 Viewer", priority = 2)]
        public static void ShowWindow() => Open<Geant4Window>();

        /// <summary>Opens the Geant4 Viewer on a section.</summary>
        public static Geant4Window Open(Tab tab) => Open<Geant4Window>((int)tab);

        protected override bool TopRows()
        {
            if (DetectorImport.Shown == null
                && PanelStyle.Callout("No geometry: the gun fires through the field alone, and nothing is simulated.", "Geometry…",
                    "Open a geometry in " + Where.ViewerGeometry + "."))
                RootWindow.Open(RootWindow.Tab.Geometry);
            HostedPages.Instance<EventsWindow>().GunHead();
            return true;
        }

        protected override void Page(int tab)
        {
            EventsWindow events = HostedPages.Instance<EventsWindow>();
            switch ((Tab)tab)
            {
                case Tab.Events:
                    events.GunEventsPage();
                    break;
                case Tab.Gun:
                    events.GunPage();
                    break;
                case Tab.Scoring:
                    events.ScoringPage();
                    break;
                default:
                    events.SimulationPage();
                    break;
            }
        }
    }
}
