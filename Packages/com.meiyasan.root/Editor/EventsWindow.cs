using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// Never shown itself: the one hidden host of the pages about events that RootView's windows draw —
    /// the event lists and the event file (ROOT Viewer > Events), the gun, scoring and Geant4 (Geant4
    /// Viewer), the player, the legend, the filter and the style (Event Display). The tables of what an
    /// event holds are <see cref="EventBrowserWindow"/>'s.
    /// </summary>
    public sealed partial class EventsWindow : EditorWindow
    {
        public const int EventsTab = 0, ParticlesTab = 1, HitsTab = 2, FilterTab = 3;
        /// <summary>The sources: an event file (the ROOT Viewer's Events tab) and the particle gun (the Geant4 Viewer).</summary>
        public const int SourcesTab = EventsTab;

        private static readonly int[] Common = { 11, -11, 13, -13, 211, -211, 321, -321, 2212, -2212, 2112, 22 };

        // The gun's aim and Fire's settings are the session's (EventTools.FireSettings): kept across reloads and restarts.
        private static EventTools.FireSetup Kept => EventTools.FireSettings;
        /// <summary>What the gun is set to shoot, in a few words ("1 pi- at 1 GeV/c").</summary>
        internal static string GunSummary()
        {
            EventTools.FireSetup set = EventTools.FireSettings;
            string name = EventTools.Particle(set.Pdg)?.Name ?? ("PDG " + set.Pdg);
            return $"{Mathf.Max(1, set.Count)} {name} at {set.Momentum:0.###} GeV/c";
        }

        /// <summary>How the gun's events are simulated, in a few words ("FTFP_BERT", or "not simulated").</summary>
        internal static string Geant4Summary() =>
            (FireRun.SimulationFrom)Mathf.Clamp(EventTools.FireSettings.Simulate, 0, 2) == FireRun.SimulationFrom.None ? "not simulated" : Geant4Tools.Settings.PhysicsList;

        private int pdg { get => Kept.Pdg; set => Kept.Pdg = value; }
        private float momentum { get => Kept.Momentum; set => Kept.Momentum = value; }
        private float theta { get => Kept.Theta; set => Kept.Theta = value; }
        private float phi { get => Kept.Phi; set => Kept.Phi = value; }
        private Vector3 vertexCm { get => Kept.VertexCm; set => Kept.VertexCm = value; }
        private int count { get => Kept.Count; set => Kept.Count = value; }
        private float spread { get => Kept.Spread; set => Kept.Spread = value; }
        private int seed { get => Kept.Seed; set => Kept.Seed = value; }
        private int events { get => Kept.Events; set => Kept.Events = value; }
        private int generateFrom { get => Kept.GenerateFrom; set => Kept.GenerateFrom = value; }
        private long generationEntry { get => Kept.GenerationEntry; set => Kept.GenerationEntry = value; }
        private bool replaceOnFire { get => Kept.Replace; set => Kept.Replace = value; }
        private int readEvents { get => Mathf.Max(1, Kept.ReadEvents); set => Kept.ReadEvents = value; }
        private bool replaceOnRead { get => Kept.ReadReplace; set => Kept.ReadReplace = value; }
        [SerializeField] private int preset;
        [SerializeField] private bool showScoring, showBeams, showCollections = true;
        private string geant4Config;
        private Vector2 scroll;

        // Old ways in: they open the window that now holds the page.
        public static void ShowWindow() => RootWindow.Open(RootWindow.Tab.Events);

        /// <summary>Opens the window and the tab that now hold this tab's page (<see cref="SourcesTab"/> … <see cref="FilterTab"/>).</summary>
        public static void ShowWindow(int onTab)
        {
            if (onTab == FilterTab) EventDisplayWindow.Open(EventDisplayWindow.Tab.Filter);
            else if (onTab == ParticlesTab || onTab == HitsTab) EventDisplayWindow.OpenTable(onTab == HitsTab);
            else RootWindow.Open(RootWindow.Tab.Events);
        }

        // The tables of the event shown, drawn on the Particles and Hits tabs.
        private EventBrowserWindow browser;
        internal EventBrowserWindow Browser
        {
            get
            {
                if (browser == null) browser = HostedPages.Instance<EventBrowserWindow>();
                return browser;
            }
        }

        private void OnInspectorUpdate() => Repaint();

        private static IField Field => FieldTools.Current;

        private void OnEnable() => wantsMouseMove = true; // the events table lights the row under the pointer
    }
}
