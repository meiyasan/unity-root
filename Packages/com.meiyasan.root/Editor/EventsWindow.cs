using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// Never shown itself: the one hidden host of the pages about events that the ROOT Viewer draws — the
    /// rows at its top (the event shown, what is drawn of it, playing it, the legend), its Events, Filter
    /// and Style sections, and the sources: the event file, the gun and Geant4. The tables of what an
    /// event holds are <see cref="EventBrowserWindow"/>'s.
    /// </summary>
    public sealed partial class EventsWindow : EditorWindow
    {
        public const int EventsTab = 0, ParticlesTab = 1, HitsTab = 2, FilterTab = 3;
        /// <summary>Where events come from: the Viewer's Events (Read and Fire are at its top).</summary>
        public const int SourcesTab = EventsTab;

        private static readonly int[] Common = { 11, -11, 13, -13, 211, -211, 321, -321, 2212, -2212, 2112, 22 };

        // The gun's aim and Fire's settings are the session's (EventTools.FireSettings): kept across reloads and restarts.
        private static EventTools.FireSetup Kept => EventTools.FireSettings;
        /// <summary>What the gun is set to shoot, in a few words: "pi- at 1 GeV/c", "10 × pi+ at 2 GeV/c", "collisions of dis.hepmc3.tree.root".</summary>
        internal static string GunSummary()
        {
            if (Collisions.On) return "collisions of " + System.IO.Path.GetFileName(Collisions.File ?? string.Empty);
            EventTools.FireSetup set = EventTools.FireSettings;
            string name = EventTools.Particle(set.Pdg)?.Name ?? ("PDG " + set.Pdg);
            int count = Mathf.Max(1, set.Count);
            return (count > 1 ? count + " × " : "") + $"{name} at {set.Momentum:0.###} GeV/c";
        }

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
        [SerializeField] private bool showBeams, showCollections = true;
        private string geant4Config;
        private Vector2 scroll;

        // Old ways in: they open the section of the ROOT Viewer that now holds the page.
        public static void ShowWindow() => RootWindow.Open(RootWindow.Section.Events);

        /// <summary>Opens the section of the ROOT Viewer that now holds this page (<see cref="SourcesTab"/> … <see cref="FilterTab"/>).</summary>
        public static void ShowWindow(int onTab)
        {
            if (onTab == FilterTab) RootWindow.Open(RootWindow.Section.Filter);
            else if (onTab == ParticlesTab || onTab == HitsTab) RootWindow.OpenTable(onTab == HitsTab);
            else RootWindow.Open(RootWindow.Section.Events);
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
