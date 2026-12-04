using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The Physics window: making events and looking into them. The event shown in one line at the
    /// top; then tabs — Gun (the events kept, playing them, and where they come from: an event file,
    /// the particle gun, a Geant4 run), Particles and Hits (the tables of what the event holds,
    /// <see cref="EventBrowserWindow"/>), Filter. How events are drawn — stages, tracks and hits,
    /// the particle style — is the Detectors window's (its top, and its Style tab), with the field.
    /// </summary>
    public sealed partial class EventsWindow : EditorWindow
    {
        public const int EventsTab = 0, ParticlesTab = 1, HitsTab = 2, FilterTab = 3;
        /// <summary>The sources (event file, gun, Geant4) are on the Gun tab, under the events kept.</summary>
        public const int SourcesTab = EventsTab;

        private static readonly int[] Common = { 11, -11, 13, -13, 211, -211, 321, -321, 2212, -2212, 2112, 22 };

        // The gun's aim and Fire's settings are the session's (EventTools.FireSettings): kept across reloads and restarts.
        private static EventTools.FireSetup Kept => EventTools.FireSettings;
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
        [SerializeField] private int preset;
        [SerializeField] private bool showScoring, showBeams, showCollections = true;
        private string geant4Config;
        private Vector2 scroll, listScroll;

        // The Physics window is now the ROOT Viewer's Physics section (RootWindow); these open it there.
        public static void ShowWindow() => RootWindow.Open(RootWindow.Section.Physics, RootWindow.SourceTab);

        /// <summary>Opens the ROOT window's Physics section on the page of this tab (<see cref="SourcesTab"/> … <see cref="FilterTab"/>).</summary>
        public static void ShowWindow(int onTab) =>
            RootWindow.Open(RootWindow.Section.Physics, onTab == ParticlesTab ? RootWindow.ParticlesTab : onTab == HitsTab ? RootWindow.HitsTab : onTab == FilterTab ? RootWindow.FilterTab : RootWindow.SourceTab);

        // The tables of the event shown, drawn on the Particles and Hits tabs.
        private EventBrowserWindow browser;
        internal EventBrowserWindow Browser
        {
            get
            {
                if (browser == null) browser = RootWindow.HostedInstance<EventBrowserWindow>();
                return browser;
            }
        }

        private void OnInspectorUpdate() => Repaint();

        private static IField Field => FieldTools.Current;

        private void OnEnable() => wantsMouseMove = true; // the events table lights the row under the pointer
    }
}
