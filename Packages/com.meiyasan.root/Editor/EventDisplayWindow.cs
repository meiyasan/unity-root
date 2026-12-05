using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The Event Display: the event shown, whichever list it comes from — playing it, and what of it is
    /// drawn and in which colours. The player and the colours' legend stay in sight above the sections; a
    /// click on a colour draws it or leaves it out. The same for every experiment.
    /// </summary>
    public sealed class EventDisplayWindow : RootViewWindow
    {
        public enum Tab { Setup, Event, Filter, Style, Outreach }

        private static readonly GUIContent[] Names =
        {
            new GUIContent("Setup", "What the experiment's display reads and runs: its files, its reconstruction, and the whole setup saved or taken as one file."),
            new GUIContent("Event", "What the event shown holds: its particles and its hits."),
            new GUIContent("Filter", "What of the event is left out: charges, particles, ranges, a selection, collections."),
            new GUIContent("Style", "How the event plays and is drawn: its end and pace, stage colours, the tail behind particles, hits, and how particles are coloured."),
            new GUIContent("Outreach", "The outreach look: colours, logo, caption, towers and cones."),
        };

        private static readonly GUIContent[] Tables = { new GUIContent("Particles", "The particles of the event shown."), new GUIContent("Hits", "The hits of the event shown, by collection.") };

        [SerializeField] private int table;

        // the experiment's own display names the window: "EIC Event Display"
        protected override string Title => EventDisplay.OfActiveScene() is EventDisplay display ? display.Title : "Event Display";
        protected override string Purpose => "The event shown: playing it, what of it is drawn and in which colours; and the experiment's setup, its files and its reconstruction.";

        private SerializedObject serialized;
        protected override GUIContent[] TabNames => Names;

        [MenuItem("ROOT/Event Display", priority = 1)]
        public static void ShowWindow() => Open<EventDisplayWindow>();

        /// <summary>Opens the Event Display on a tab.</summary>
        public static EventDisplayWindow Open(Tab tab) => Open<EventDisplayWindow>((int)tab);

        private const string ShownOnceKey = "RootView.EventDisplayShownOnce";

        /// <summary>
        /// After the first Read or Fire of a session, the Event Display is brought beside the window that
        /// made the event, without taking the focus: that is where the event is played and filtered.
        /// Once: closed again, it stays closed.
        /// </summary>
        public static void ShowOnce()
        {
            if (SessionState.GetBool(ShownOnceKey, false)) return;
            SessionState.SetBool(ShownOnceKey, true);
            if (HasOpenInstances<EventDisplayWindow>()) return;
            // not in the middle of the drawing of the window whose button was pressed
            EditorApplication.delayCall += () =>
            {
                if (!HasOpenInstances<EventDisplayWindow>()) Open<EventDisplayWindow>((int)Tab.Event, false);
            };
        }

        /// <summary>Opens the Event Display on the event's particles or its hits.</summary>
        public static EventDisplayWindow OpenTable(bool hits)
        {
            EventDisplayWindow window = Open(Tab.Event);
            window.table = hits ? 1 : 0;
            return window;
        }

        protected override void TopRows()
        {
            Physics.Event current = EventQueue.Current;
            EventsWindow.PlayControls(current);
            if (EventPlayer.Events.Count == 0) return;
            PanelStyle.Rule();
            EventsWindow.StageSwitches(current);
        }

        protected override void Page(int tab)
        {
            EventsWindow events = HostedPages.Instance<EventsWindow>();
            switch ((Tab)tab)
            {
                case Tab.Setup:
                    SetupPage();
                    break;
                case Tab.Event:
                    int shown = PanelStyle.Segmented(Mathf.Clamp(table, 0, 1), Tables);
                    if (shown != table)
                    {
                        // the other table is drawn from its own layout pass
                        table = shown;
                        GUIUtility.ExitGUI();
                    }
                    events.Browser.DrawContent(table == 1 ? EventBrowserWindow.Table.Hits : EventBrowserWindow.Table.Particles, ListRoom(300f, 260f));
                    break;
                case Tab.Filter:
                    EventsWindow.ShowSwitches();
                    PanelStyle.Rule();
                    events.Filter(EventQueue.Current, EventTools.LayerOnDetector());
                    break;
                case Tab.Style:
                    PanelStyle.Header("Playing", "What happens at the end of an event, and how fast it plays.", null, true);
                    EventsWindow.PlayingOptions(EventQueue.Current);
                    EventsWindow.DrawingMore();
                    events.StyleContent();
                    break;
                default:
                    GeometryWindow.OutreachRow(settingsButton: false);
                    PanelStyle.Rule();
                    if (OutreachTools.Current == null) EventsWindow.NoDetector("No detector is shown: the outreach look is a detector's.");
                    else OutreachTools.Draw(OutreachTools.Current);
                    break;
            }
        }

        // The experiment's setup: the one file that holds it all, then what it is made of — the files,
        // where generation and simulation are set, the experiment's reconstruction.
        private void SetupPage()
        {
            ExperimentScene scene = ExperimentScene.OfActiveScene();
            if (scene == null)
            {
                PanelStyle.Note("This scene is not an experiment's: it has no setup. " + Where.NewExperimentScene + " makes one.");
                return;
            }
            EventDisplaySetup.Row();

            EventDisplay display = EventDisplay.OfActiveScene();
            if (display == null) serialized = null;
            else if (serialized == null || serialized.targetObject != display) serialized = new SerializedObject(display);

            PanelStyle.Header("Files", "What is read: the scene's geometry, field and events, and the files the experiment's display declares.");
            if (display != null)
            {
                serialized.Update();
                EventDisplayEditor.DrawFiles(display, serialized);
                serialized.ApplyModifiedProperties();
            }
            FileDrop.FilesGUI(false);

            PanelStyle.Header("Generation and simulation", "The particle gun and Geant4, set in the Geant4 Viewer and kept in the setup.");
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Particle gun", "What Fire shoots: " + Where.Geant4Gun + "."), GUILayout.Width(PanelStyle.NameWidth));
                GUILayout.Label(EventsWindow.GunSummary(), PanelStyle.Value, GUILayout.MinWidth(30), GUILayout.ExpandWidth(true));
                if (PanelStyle.RowButton("Set…", Where.Geant4Gun)) Geant4Window.Open(Geant4Window.Tab.Gun);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Geant4", "How what the gun fires is simulated: " + Where.Geant4Settings + "."), GUILayout.Width(PanelStyle.NameWidth));
                GUILayout.Label(new GUIContent(EventsWindow.Geant4Summary(), "Whether the gun's events are simulated, and with which of Geant4's physics lists."), PanelStyle.Value, GUILayout.MinWidth(30), GUILayout.ExpandWidth(true));
                if (PanelStyle.RowButton("Set…", Where.Geant4Settings)) Geant4Window.Open(Geant4Window.Tab.Geant4);
            }

            PanelStyle.Header("Reconstruction", "The experiment's own, run on the simulation file. A file is shown as it is: what it holds of each stage, never a new simulation over it.");
            if (display == null)
            {
                PanelStyle.Note("This scene's experiment declares none: a component made from EventDisplay, beside the scene's ExperimentScene, says which files are read and how the reconstruction is run.");
                return;
            }
            serialized.Update();
            EventDisplayEditor.DrawSettings(display, serialized);
            serialized.ApplyModifiedProperties();
            EventDisplayEditor.DrawMoves(display);
            EventDisplayEditor.DrawLog();
        }
    }
}
