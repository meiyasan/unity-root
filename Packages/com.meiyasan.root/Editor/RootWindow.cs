using System;
using System.Collections.Generic;
using System.IO;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The ROOT Viewer: the event shown and how it is drawn, the detector, and where events come from —
    /// read from a file, or fired and simulated here. One of RootView's two windows (the other, the ROOT
    /// Writer, writes everything to files), each its own to dock. Its sections, in four groups:
    ///
    ///   EVENTS    Events (the events kept, read and fired), Particles &amp; hits, Plots
    ///   DISPLAY   Filter, Style, Camera, Outreach
    ///   DETECTOR  Geometry, Field, Maps
    ///   SOURCES   Event file (what Read takes), Gun (what Fire shoots), Geant4, Experiment
    ///
    /// Above them, always in sight: Read and Fire, the one thing still missing, what runs, the event shown
    /// and what is drawn of it, playing it, the legend and what is shown. What a page draws is the code of
    /// pages shared with the Inspector and the Scene view (<see cref="HostedPages"/>).
    /// </summary>
    public sealed class RootWindow : RootViewWindow
    {
        public enum Section { Events, Particles, Plots, Filter, Style, Camera, Outreach, Geometry, Field, Maps, EventFile, Gun, Geant4, Experiment }

        private static readonly GUIContent[] Names =
        {
            new GUIContent("Events", "The events kept: those read from the event file and those the gun fired, each in its own list. A click shows one."),
            new GUIContent("Particles & hits", "What the event shown holds: its particles and its hits."),
            new GUIContent("Plots", "Histograms and spider plots of the event, filling as it plays."),
            new GUIContent("Filter", "What of the event is left out: what lies outside the detector or in passive material, charges, kinds of particle, a time window, ranges, a selection, collections."),
            new GUIContent("Style", "How the event is drawn: stage colours, how particles are coloured, the tail behind them, the detector's look."),
            new GUIContent("Camera", "How the detector is looked at: the camera, a section, a camera cut, the exploded view, grids."),
            new GUIContent("Outreach", "The outreach look: the public's picture of an event, with towers, jets, a caption and a logo."),
            new GUIContent("Geometry", "The detector's geometry: its file, its parts and systems, materials, changes."),
            new GUIContent("Field", "The magnetic field tracks follow: none, uniform or a map, the magnets, and how it is drawn."),
            new GUIContent("Maps", "Dose, fluence and the like scored on a grid over the detector, painted on it."),
            new GUIContent("Event file", "The event file Read takes from: which file, what it holds, which entries."),
            new GUIContent("Gun", "What Fire shoots: one of the experiment's collisions or particles you choose; how many; what simulates them."),
            new GUIContent("Geant4", "How Geant4 simulates what the gun fires: the physics list, the seed, threads; its bridge."),
            new GUIContent("Experiment", "The experiment's setup: its files, the events it reads, its reconstruction; kept as one setup file."),
        };

        private static readonly GUIContent[] Tables = { new GUIContent("Particles", "The particles of the event shown."), new GUIContent("Hits", "The hits of the event shown, by collection.") };

        [SerializeField] private int table;          // Particles & hits: the particles (0) or the hits (1)
        [SerializeField] private bool playingOpen;   // how events play, under the play row's ▾
        private SerializedObject serialized;         // the experiment's display, whose rows the Experiment section draws
        private SerializedObject sceneSerialized;    // the experiment's scene (its events to read), kept as the display's is

        protected override string Title => "ROOT Viewer";
        protected override string Purpose => "The event shown and how it is drawn, the detector, and where events come from: read from a file, or fired and simulated here.";
        protected override GUIContent[] Sections => Names;
        protected override int SectionsVersion => 1;
        protected override bool OpenAtFirst(int section) => section == (int)Section.Events;

        protected override string GroupBefore(int section)
        {
            switch ((Section)section)
            {
                case Section.Events: return "Events";
                case Section.Filter: return "Display";
                case Section.Geometry: return "Detector";
                case Section.EventFile: return "Sources";
                default: return null;
            }
        }

        [MenuItem("ROOT/Viewer", priority = 0)]
        public static void ShowWindow() => Open(NoGeometry ? Section.Geometry : (Section)(-1));

        /// <summary>Opens the ROOT Viewer on a section, with the rest of that section's rows shown too if asked.</summary>
        public static RootWindow Open(Section section, bool expand = false) => Open<RootWindow>((int)section, true, expand);

        /// <summary>Opens the ROOT Viewer on the event's particles or its hits.</summary>
        public static RootWindow OpenTable(bool hits)
        {
            RootWindow window = Open(Section.Particles);
            window.table = hits ? 1 : 0;
            return window;
        }

        /// <summary>The windows RootView's replace, if any is still open: closed.</summary>
        public static void CloseReplacedWindows() => HostedPages.CloseReplacedWindows();

        private static EventsWindow Pages => HostedPages.Instance<EventsWindow>();

        private static DetectorRenderer Shown => DetectorImport.Shown;

        private static DetectorView ShownView => Shown != null ? DetectorImport.ViewOf(Shown) : null;

        // ---- the top -------------------------------------------------------------------------------------

        // Read and Fire, where events come from either way: at the left of the window's bar, always there.
        protected override void BarLeft()
        {
            EventsWindow pages = Pages;
            string readBlocked = pages.Blocked(1), fireBlocked = pages.Blocked(0);
            using (new EditorGUI.DisabledScope(readBlocked != null))
                if (GUILayout.Button(new GUIContent(pages.ReadLabel, readBlocked ?? pages.ReadTip), GUILayout.Width(PanelStyle.ButtonWidth), GUILayout.Height(BarHeight)))
                {
                    if (string.IsNullOrEmpty(PodioTools.File)) pages.ReadAsked();
                    else pages.ReadNow();
                    SceneView.RepaintAll();
                    GUIUtility.ExitGUI();
                }
            using (new EditorGUI.DisabledScope(fireBlocked != null))
                if (GUILayout.Button(new GUIContent(pages.FireGunLabel, fireBlocked ?? "New events from the particle gun: " + EventsWindow.GunSummary() + ", simulated by " + EventsWindow.SimulatedByWord + " (" + Where.ViewerGun + ")."), GUILayout.Width(PanelStyle.ButtonWidth), GUILayout.Height(BarHeight)))
                {
                    pages.FireNowFromGun();
                    SceneView.RepaintAll();
                    GUIUtility.ExitGUI();
                }
        }

        // What stays in sight above the sections: the one thing missing, what Read and Fire take from (or
        // what runs, or what failed), the event shown and what is drawn of it, playing it, its categories
        // (each Off, Grey or On, its legend's colours under each), the Filtering, and what of it is shown.
        protected override bool TopRows()
        {
            NextStep();
            SourceLine();
            Physics.Event current = EventQueue.Current;
            EventsWindow.EventLine(current);
            if (EventPlayer.Index < 0 || current == null || current.IsEmpty) return true;
            EventsWindow.WhatIsDrawn(current);
            EventsWindow.PlayRow(current, ref playingOpen);
            if (playingOpen) EventsWindow.PlayingOptions(current);
            EditorGUILayout.Space(2);
            EventsWindow.CategoryRows(current);
            EventsWindow.ShowSwitches();
            return true;
        }

        protected override void Compacted()
        {
            playingOpen = false;
            RunLogView.Running.Open = false;
            RunLogView.LastRun.Open = false;
        }

        protected override bool MoreToCompact => playingOpen || logShownOpen;

        // Nothing to show and nothing on its way: not the moment after a reload or a scene's opening, when the
        // scene's detector is there but has not come back yet (asking for a geometry then was wrong, and flickered).
        private static bool NoGeometry
        {
            get
            {
                if (Shown != null || DetectorRenderer.All.Count > 0) return false;
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return false;
                ExperimentScene experiment = ExperimentScene.OfActiveScene();
                if (experiment != null && !string.IsNullOrEmpty(experiment.GeometryFile)) return false;
                return UnityEngine.Object.FindAnyObjectByType<DetectorRenderer>(FindObjectsInactive.Include) == null;
            }
        }

        // What is missing before anything can be shown, one thing at a time, with the button that does it:
        // ROOT itself, then the bridge to it, then a geometry. Nothing is drawn once all three are there.
        private static void NextStep()
        {
            string said, does = null, tip = null;
            Action step = null;
            Tool root = Toolchain.Get("root");
            if (root == null || !root.Found)
            {
                said = "ROOT was not found on this computer.";
                does = "Report";
                tip = "RootView reads geometry and events through ROOT. Report writes what was looked for, and where, to the Console (" + Where.ReportToConsole + ").";
                step = Toolchain.ReportToConsole;
            }
            else if (BridgeBuild.Running)
            {
                PanelStyle.Note("Building " + BridgeBuild.What + "…", "The editor stays usable while it builds.");
                return;
            }
            else if (!Toolchain.BridgeIsBuilt)
            {
                said = "First, build the bridge to ROOT.";
                does = "Build bridge";
                tip = "The bridge reads geometry and events through ROOT. It is built once and takes a minute or two (" + Where.BuildBridge + ").";
                step = Toolchain.BuildBridgeAsked;
            }
            else if (NoGeometry)
            {
                said = "Next, open a detector geometry.";
                does = "Open…";
                tip = "A GDML file, or a ROOT file holding one (" + Where.ViewerGeometry + ").";
                step = DetectorImport.OpenAsked;
            }
            else if (Toolchain.BridgeIsStale)
            {
                said = "The bridge to ROOT is older than the package.";
                does = "Rebuild";
                tip = "Builds the bridge again (" + Where.BuildBridge + ").";
                step = Toolchain.BuildBridgeAsked;
            }
            else return;
            if (PanelStyle.Callout(said, does, tip)) EditorApplication.delayCall += () => step();
        }

        // What Read and Fire take from, in a grey line; what runs, as a bar with Stop and the log of the steps running
        // under it; or how the last run failed, in amber, with the way to its log. Once a run of steps is over, its log
        // folded under the line (open on its failed step, once) until the next starts or it is put away.
        private static void SourceLine()
        {
            logShownOpen = false;
            if (!Toolchain.BridgeIsBuilt)
            {
                EventsWindow.StatusLine("Read and Fire need the bridge to ROOT (above).", false, "The bridge reads events and the particle table through ROOT (" + Where.BuildBridge + ").");
                return;
            }
            if (RunningLine()) return;
            LookAtTheLastRun();
            if (TopLine.Problem != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EventsWindow.StatusLine(TopLine.Problem, true, TopLine.Problem + (string.IsNullOrEmpty(TopLine.More) ? "" : "\n\n" + TopLine.More) + "\n\nSaid until the next Read, Fire, Simulate or Reconstruct" + (TopLine.OfAWrite ? ", a write that goes well," : ",") + " or until the scripts are reloaded (after a compile, say).");
                    // a reconstruction's log is the one under this line: unfolded there, on the step that failed
                    bool here = !TopLine.OfAWrite && (TopLine.OfAReconstruction || TopLine.OfAStep) && RunLogView.Ran(PipelineRunner.Last);
                    string where = TopLine.OfAWrite ? "How the write went: " + Where.WriterEvents + "."
                        : here ? (TopLine.OfAStep ? "The failed step's log, under this line." : "How the reconstruction went: its log, under this line.")
                        : TopLine.OfAStep ? "The failed step's log: " + PipelineRunner.PipelineWhere + "."
                        : TopLine.OfAReconstruction ? "How the reconstruction went, and its log: " + Where.ViewerExperiment + ", behind its Expand."
                        : "The last run's steps and their logs: " + Where.ViewerEvents + ", behind its Expand.";
                    if (PanelStyle.RowButton("Log", where))
                    {
                        if (TopLine.OfAWrite) WriterWindow.Open(WriterWindow.Section.Events);
                        else if (here)
                        {
                            RunLogView.LastRun.Open = true;
                            RunLogView.LastRun.Chosen = -1;
                            putAway = null;
                        }
                        else if (TopLine.OfAReconstruction) Open(Section.Experiment, expand: true); // a failed step open on its log there
                        else Open(Section.Events, expand: true);
                        GUIUtility.ExitGUI();
                    }
                }
                LastRunsLog();
                return;
            }
            string idle = IdleLine;
            EventsWindow.StatusLine(idle, false, idle + "\n\nRead takes the next entries of the event file (" + Where.ViewerEventFile + "); Fire makes new events with the particle gun (" + Where.ViewerGun + ").");
            LastRunsLog();
        }

        // The last run of steps looked at, and the one whose log was put away (×); whether a log open was drawn in the rows
        // above the sections, for Compact.
        private static PipelineRunner.Chain lastLookedAt, putAway;
        private static bool logShownOpen;

        // A run of steps just over: its log folded under the line, or open on the step that failed (once).
        private static void LookAtTheLastRun()
        {
            PipelineRunner.Chain last = PipelineRunner.Last;
            if (ReferenceEquals(last, lastLookedAt)) return;
            lastLookedAt = last;
            if (last == null) return;
            RunLogView.LastRun.Open = last.Failed && !last.Stopped && RunLogView.Ran(last);
            RunLogView.LastRun.Chosen = -1;
        }

        // The last run's log, folded as "Log of the last run · Segment · 574 lines", with × to put it away until the next run.
        private static void LastRunsLog()
        {
            PipelineRunner.Chain last = PipelineRunner.Last;
            if (last == null || ReferenceEquals(last, putAway) || !RunLogView.Ran(last)) return;
            logShownOpen |= RunLogView.LastRun.Open;
            if (!RunLogView.LastRun.Draw(last, "Log of the last run", true)) return;
            putAway = last;
            GUIUtility.ExitGUI();
        }

        // "Read: pions.edm4hep.root, entry 3 of 120 · Fire: 10 × pi+ at 1 GeV/c, Geant4"
        private static string IdleLine
        {
            get
            {
                string read;
                if (string.IsNullOrEmpty(PodioTools.File)) read = "Read: no file chosen";
                else
                {
                    long entries = EventsWindow.Entries, next = EventTools.FireSettings.GenerationEntry;
                    read = "Read: " + Path.GetFileName(PodioTools.File) + (entries <= 0 ? string.Empty : next >= entries ? $", all {entries:N0} read" : $", entry {next} of {entries:N0}");
                }
                return read + " · Fire: " + EventsWindow.GunSummary() + ", " + EventsWindow.SimulatedByWord;
            }
        }

        // What runs now, as a bar that moves, and Stop where it can be stopped; under the bar of an experiment's steps, their
        // log. True when something runs.
        private static bool RunningLine()
        {
            string text, stopTip;
            Action stop = null;
            bool steps = false;
            double seconds = EditorApplication.timeSinceStartup;
            if (Geant4Tools.Running)
            {
                string status = Geant4Tools.Status ?? string.Empty;
                int cut = status.IndexOf(';');
                seconds = Geant4Tools.RunningFor;
                text = "Geant4 · " + (cut > 0 ? status.Substring(0, cut) : status) + " · " + Took(seconds);
                if (Geant4Tools.CanStop) stop = Geant4Tools.Stop;
                stopTip = Geant4Tools.CanStop ? "Stop Geant4: what it has not simulated yet is not." : "Geant4 cannot be stopped at this moment.";
            }
            else if (EventDisplayRun.Running)
            {
                // the experiment's step running and its place: "Reconstructing · Reconstruct (2 of 2) · 41 s"
                string step = PipelineRunner.StepSaid;
                seconds = step.Length > 0 ? PipelineRunner.StepRunningFor : EventDisplayRun.RunningFor;
                string doing = PipelineRunner.Current?.Doing;
                text = (string.IsNullOrWhiteSpace(doing) ? "Reconstructing" : doing.Trim()) + " · " + (step.Length > 0 ? step + " · " : string.Empty) + Took(seconds);
                stop = EventDisplayRun.Stop;
                stopTip = step.Length > 0 ? "Stop the step running: the steps after it are not run, and the events shown stay as they are." : "Stop the reconstruction: the events shown stay as they are.";
                steps = true;
            }
            else if (FireRun.Running || PodioTools.Reading)
            {
                string file = string.IsNullOrEmpty(PodioTools.File) ? "the event file" : Path.GetFileName(PodioTools.File);
                int asked = Mathf.Max(1, EventTools.FireSettings.ReadEvents);
                text = FireRun.Running && FireRun.FromFile ? $"Reading {asked} entr" + (asked == 1 ? "y" : "ies") + $" of {file}…"
                    : FireRun.Running ? "Firing…"
                    : $"Reading {file}…";
                stopTip = "A read cannot be stopped: it ends by itself.";
            }
            else if (PodioWriter.Writing)
            {
                text = string.IsNullOrEmpty(PodioWriter.Status) ? "Writing…" : PodioWriter.Status;
                stopTip = "A write cannot be stopped: it ends by itself.";
            }
            else return false;
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect bar = EditorGUILayout.GetControlRect(false, 18f, GUILayout.MinWidth(0));
                EditorGUI.ProgressBar(bar, (float)(seconds % 4.0 / 4.0), PanelStyle.CutAtEnd(text, EditorStyles.label, Mathf.Max(0f, bar.width - 10f)));
                using (new EditorGUI.DisabledScope(stop == null))
                    if (PanelStyle.RowButton("Stop", stopTip) && stop != null)
                    {
                        stop();
                        GUIUtility.ExitGUI();
                    }
            }
            // The bar's clock moves as the editor's updates have the window drawn again while something runs, ten times a
            // second at most (RootViewRepaints); nothing asks for it at every frame. The steps' lines as they come: the runner
            // has the window drawn again as they do (at most four times a second), counted in those ten.
            if (steps)
            {
                PipelineRunner.Chain running = PipelineRunner.Current;
                if (running != null)
                {
                    logShownOpen |= RunLogView.Running.Open;
                    RunLogView.Running.Draw(running, "Log");
                }
            }
            return true;
        }

        // A length of time in a few characters: "12 s", "3 min".
        private static string Took(double seconds) => seconds < 120 ? $"{seconds:0} s" : $"{seconds / 60:0} min";

        // ---- the bars: how each section stands, and its eye ---------------------------------------------

        protected override string Summary(int section)
        {
            switch ((Section)section)
            {
                case Section.Events: return EventsSummary();
                case Section.Particles:
                {
                    Physics.Event current = EventQueue.Current;
                    return EventPlayer.Index < 0 || current == null || current.IsEmpty ? "no event shown" : $"{current.Particles.Count:N0} particles · {current.Hits.Count:N0} hits";
                }
                case Section.Plots:
                {
                    int histograms = PlotTools.Plots.Count, spiders = PlotTools.Spiders.Count;
                    return histograms + spiders == 0 ? "none yet" : $"{histograms} histogram" + (histograms == 1 ? "" : "s") + (spiders > 0 ? $", {spiders} spider" + (spiders == 1 ? "" : "s") : "");
                }
                case Section.Filter: return FilterSummary();
                case Section.Style:
                {
                    if (TrackLayer.StyleOverride != null) return "not drawn: outreach look on";
                    ParticleStyleTable style = ParticleStyleTable.Current;
                    return style.Name + (string.IsNullOrEmpty(style.ColourBy) ? string.Empty : " · by " + style.ColourBy);
                }
                case Section.Camera: return CameraSummary();
                case Section.Outreach:
                {
                    OutreachDisplay display = OutreachTools.Current;
                    if (display == null) return "no detector shown";
                    if (!display.Look.On) return "off";
                    return "on" + (display.Look.Light > 0f ? $" · Light {display.Look.Light:0.##}" : "") + (display.Look.Towers ? " · Towers" : "") + (display.Look.Jets ? " · Jets" : "");
                }
                case Section.Geometry:
                {
                    DetectorRenderer shown = Shown;
                    if (shown == null) return "none: open one";
                    int hidden = 0;
                    foreach (DetectorRenderer.Subsystem part in shown.Subsystems)
                        if (part.Hidden) hidden++;
                    string file = shown.Bundle != null ? Path.GetFileName(shown.Bundle.Source) : shown.name;
                    return $"{file} · {shown.Subsystems.Count} parts" + (hidden > 0 ? $" ({hidden} hidden)" : "");
                }
                case Section.Field: return DetectorOverlay.FieldSaid(FieldTools.Settings);
                case Section.Maps:
                {
                    ScoredField map = ScoredMapsPanel.Current;
                    if (map == null) return "none";
                    string unit = ScoredMapsPanel.Unit;
                    return (string.IsNullOrEmpty(map.Name) ? map.Quantity : map.Name) + (string.IsNullOrEmpty(unit) ? "" : " · " + unit);
                }
                case Section.EventFile:
                {
                    if (string.IsNullOrEmpty(PodioTools.File)) return "none chosen";
                    long entries = EventsWindow.Entries, next = EventTools.FireSettings.GenerationEntry;
                    return Path.GetFileName(PodioTools.File) + (entries > 0 ? $" · {entries:N0} entries" + (next >= entries ? " · all read" : $" · next {next}") : "");
                }
                case Section.Gun: return EventsWindow.GunSummary() + " · " + EventsWindow.SimulatedByWord;
                case Section.Geant4:
                {
                    if (EventsWindow.GunSimulatedBy != EventsWindow.SimulatedBy.Geant4) return "not used: Simulated by is " + EventsWindow.SimulatedByWord;
                    if (Geant4Tools.Unavailable != null)
                    {
                        Tool tool = Geant4Tools.Geant4;
                        return tool == null || !tool.Found ? "not found" : !Geant4Tools.HasGdml ? "built without GDML" : Geant4Tools.BridgeIsBuilt ? "bridge to build again" : "bridge not built";
                    }
                    ToolchainSettings.SavedGeant4 g4 = Geant4Tools.Settings;
                    return g4.PhysicsList + " · " + (g4.Seed == 0 ? "seed random" : "seed " + g4.Seed);
                }
                default:
                {
                    ExperimentScene scene = ExperimentScene.OfActiveScene();
                    if (scene == null) return "not an experiment's scene";
                    string setup = EventDisplaySetup.Chosen;
                    return (string.IsNullOrEmpty(scene.Experiment) ? "experiment" : scene.Experiment) +
                           (string.IsNullOrEmpty(setup) ? " · setup not saved" : " · " + setup + (EventDisplaySetup.Changed ? " (changed)" : ""));
                }
            }
        }

        // "8 read · 35 fired · 3 picked", or "none yet".
        private static string EventsSummary()
        {
            int read = 0, fired = 0;
            foreach (Physics.Event one in EventPlayer.Events)
                if (FireRun.OfTheGun(one)) fired++;
                else read++;
            if (read + fired == 0) return "none yet";
            var parts = new List<string>();
            if (read > 0) parts.Add($"{read:N0} read");
            if (fired > 0) parts.Add($"{fired:N0} fired");
            int picked = Pages.PickedCount;
            if (picked > 0) parts.Add($"{picked} picked");
            return string.Join(" · ", parts);
        }

        // The band's own words: nothing left out, every stage off, or how much of the event is drawn. A step or a repeat
        // of the reconstruction the experiment leaves off at first is not counted as left out (EventFilter.LeavesNothingOut).
        private static string FilterSummary()
        {
            Physics.Event current = EventQueue.Current;
            EventFilter filter = EventFilter.Current;
            if (filter.LeavesNothingOut && !StageColours.AnyHidden) return "nothing left out";
            if (!filter.Generator && !filter.Simulation && !filter.Reconstruction) return "every stage off";
            if (current == null || current.IsEmpty) return "something left out";
            HitLayer hits = EventTools.HitsOnDetector();
            return current.Hits.Count > 0 ? $"{(hits != null ? hits.Hits : 0):N0} of {current.Hits.Count:N0} hits" : $"{EventsWindow.Passing(current):N0} of {current.Particles.Count:N0} particles";
        }

        // "Orbit · section · camera cut", "Free · exploded", "Unity's camera".
        private static string CameraSummary()
        {
            var parts = new List<string> { !OrbitCamera.Locked ? "Unity's camera" : OrbitCamera.Axis < 0 ? "Orbit" : "Orbit about " + "xyz"[OrbitCamera.Axis] };
            DetectorView view = ShownView;
            if (view != null)
            {
                if (view.SectionIsCut) parts.Add("section");
                if (view.CameraCut) parts.Add("camera cut");
                if (view.Exploded) parts.Add("exploded");
            }
            return string.Join(" · ", parts);
        }

        protected override bool? Displayed(int section)
        {
            switch ((Section)section)
            {
                case Section.Outreach:
                    return OutreachTools.Current != null ? OutreachTools.Current.Look.On : (bool?)null;
                case Section.Geometry:
                    return Shown != null ? !DetectorKinds.AllHidden : (bool?)null;
                case Section.Field:
                    return FieldTools.Settings.Source != FieldSource.None ? FieldTools.Settings.Show : (bool?)null;
                case Section.Maps:
                    return ScoredMapsPanel.Current != null ? ScoredMapsPanel.Painted : (bool?)null;
                default:
                    return null;
            }
        }

        protected override void Display(int section, bool on)
        {
            switch ((Section)section)
            {
                case Section.Outreach:
                    OutreachTools.Switch(on);
                    break;
                case Section.Geometry:
                    if (on) DetectorKinds.ShowBack(Shown);
                    else DetectorKinds.HideAll(Shown);
                    break;
                case Section.Field:
                    FieldTools.Settings.Show = on;
                    FieldTools.ApplyLook();
                    break;
                case Section.Maps:
                    ScoredMapsPanel.Painted = on;
                    break;
            }
        }

        protected override string DisplayTip(int section)
        {
            switch ((Section)section)
            {
                case Section.Outreach: return "The outreach look in the Scene view, in place of the plain one.";
                case Section.Geometry: return "The detector in the scene.";
                case Section.Field: return "The magnetic field drawn in the scene.";
                case Section.Maps: return "The map painted on the detector.";
                default: return null;
            }
        }

        // What each section keeps behind its Expand row, in a few words. A section whose page is not yet
        // drawn in two parts (everyday rows, the rest) has none: it is drawn whole.
        protected override string Details(int section)
        {
            switch ((Section)section)
            {
                case Section.Events: return "simulate the rest, the last run's log, list heights";
                case Section.Particles: return table == 1 || EventQueue.Current.IsEmpty ? null : "every column"; // the hits table has no more columns
                case Section.Filter: return "outside detector, passive material, primaries, paths, time, every kind, ranges, selection, collections";
                case Section.Style: return "tail, behind parts, the detector's look, widths, markers, rules, files";
                case Section.Camera: return "each cut's settings, zoom to the pointer, the figure's camera";
                case Section.Outreach: return OutreachTools.Current != null ? "the look's colours, picture, particles, towers, jets, caption" : null;
                case Section.Geometry: return "detail level, reload, close, materials, changes";
                case Section.Field: return "the cylinder, further maps, the probe, how it is drawn";
                case Section.Maps: return "how it is read, scale and bar, per part, slice and profile";
                case Section.EventFile: return "a selection, the collections, unknown types";
                case Section.Gun: return Collisions.On ? "how far back the beams are drawn" : "PDG code, vertex, spread, one of each, beams";
                case Section.Geant4: return Geant4Details();
                case Section.Experiment: return ExperimentScene.OfActiveScene() != null && EventDisplay.OfActiveScene() != null ? "the reconstruction's settings, variables, pipeline, log" : null;
                default: return null;
            }
        }

        // What Geant4's Expand opens: its settings once it can run; before, only where it is found, when one with
        // GDML is (with none, that row is every day's).
        private static string Geant4Details()
        {
            if (Geant4Tools.Unavailable == null) return "threshold, time limit, hidden parts, which Geant4";
            Tool tool = Geant4Tools.Geant4;
            return tool != null && tool.Found && Geant4Tools.HasGdml ? "which Geant4" : null;
        }

        // ---- the pages -------------------------------------------------------------------------------------

        protected override void Page(int section)
        {
            EventsWindow pages = Pages;
            switch ((Section)section)
            {
                case Section.Events:
                    pages.EventsPage();
                    break;
                case Section.Particles:
                {
                    // one table, its everyday columns or (expanded) every one: drawn in the everyday pass alone
                    if (!RootViewWindow.Everyday) break;
                    int shown = PanelStyle.Segmented(Mathf.Clamp(table, 0, 1), Tables);
                    if (shown != table)
                    {
                        // the other table is drawn from its own layout pass
                        table = shown;
                        GUIUtility.ExitGUI();
                    }
                    bool everyColumn = RootViewWindow.More || RootViewWindow.ExpandedNow;
                    pages.Browser.DrawContent(table == 1 ? EventBrowserWindow.Table.Hits : EventBrowserWindow.Table.Particles, ListRoom(300f, 260f), everyColumn);
                    break;
                }
                case Section.Plots:
                    HostedPages.Instance<PlotsPage>().DrawContent(true);
                    break;
                case Section.Filter:
                    pages.FilterPage();
                    break;
                case Section.Style:
                    pages.StylePage();
                    break;
                case Section.Camera:
                    CameraPage();
                    break;
                case Section.Outreach:
                    OutreachTools.ViewerPage();
                    break;
                case Section.Geometry:
                    HostedPages.Instance<GeometryWindow>().DrawContent(true, withFile: true);
                    break;
                case Section.Field:
                    HostedPages.Instance<FieldWindow>().ViewerPage();
                    break;
                case Section.Maps:
                    ScoredMapsPanel.Draw();
                    break;
                case Section.EventFile:
                    pages.EventFilePage();
                    break;
                case Section.Gun:
                    pages.GunPage();
                    break;
                case Section.Geant4:
                    pages.Geant4Page();
                    break;
                default:
                    ExperimentPage();
                    break;
            }
        }

        // How the detector is looked at: the camera, then each way of opening it in a row (its switch and how
        // it stands); behind Expand, each one's settings, zooming to the pointer, the figure's camera.
        private static void CameraPage()
        {
            DetectorView view = ShownView;
            if (RootViewWindow.Everyday)
            {
                GeometryWindow.CameraRow("Scene view");
                if (view == null) EventsWindow.NoDetector("No detector is shown: the cuts and grids are a detector's.");
                else
                {
                    CutRow(view, "Section", "A wedge or a plane removed about an axis, following the camera or fixed.", view.Sectional,
                        view.SectionIsPlane ? "plane " + PlaneName(view.SectionAxes) : $"wedge {view.OpeningDegrees:0}°" + (view.FollowCamera ? ", follows the camera" : ", fixed"),
                        v => v.Sectional = !v.Sectional);
                    CutRow(view, "Camera cut", "Everything nearer than a plane in front of the camera removed.", view.CameraCut, $"at {view.CameraCutDistance:0.0} m",
                        v => v.CameraCut = !v.CameraCut);
                    CutRow(view, "Exploded", "The subsystems moved apart along the beam.", view.Exploded, $"by {view.Separation:0.0}",
                        v => v.SwitchExploded(!v.Exploded));
                    GridRow(view);
                }
            }
            if (RootViewWindow.More)
            {
                if (view != null)
                {
                    PanelStyle.Group("Section");
                    DetectorViewPanelEditor.DrawView(view, ViewPanelKind.Section);
                    PanelStyle.Group("Camera cut");
                    DetectorViewPanelEditor.DrawView(view, ViewPanelKind.CameraCut);
                    PanelStyle.Group("Exploded");
                    DetectorViewPanelEditor.DrawView(view, ViewPanelKind.Exploded);
                    PanelStyle.Group("Grid");
                    DetectorViewPanelEditor.DrawView(view, ViewPanelKind.Grid);
                }
                PanelStyle.Group("Scene view");
                bool zoom = EditorGUILayout.Toggle(new GUIContent("Zoom to the pointer", "The scroll wheel zooms toward what is under the pointer, not toward the middle of the view. Alt (Option) + scroll: Unity's own zoom."), DetectorSceneInput.Enabled);
                if (zoom != DetectorSceneInput.Enabled) DetectorSceneInput.Enabled = zoom;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(new GUIContent("Camera follows the figure", "In Play mode, the scene's main camera follows the figure that walks through the detector. Set up: the figure's camera is put on the main camera for good, an ordinary change of the scene, to undo."));
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                        if (PanelStyle.RowButton("Set up", EditorApplication.isPlaying ? "Not in Play mode." : "Puts the figure's camera on the scene's main camera.")) PlayerCameraMenu.Attach();
                    GUILayout.FlexibleSpace();
                }
            }
        }

        // One way of opening the detector in a row: its switch, and how it stands, grey. Switched, it is kept
        // with the view, as the Scene view's overlay keeps it.
        private static void CutRow(DetectorView view, string name, string tooltip, bool on, string state, System.Action<DetectorView> flip)
        {
            bool pressed;
            using (new EditorGUILayout.HorizontalScope())
            {
                pressed = PanelStyle.Switch(on, new GUIContent(name, tooltip), GUILayout.Width(PanelStyle.NameWidth));
                PanelStyle.InlineNote(new GUIContent(on ? state : "off", on ? state : "Off. Its settings are behind Expand."), GUILayout.MinWidth(0));
            }
            if (!pressed) return;
            flip(view);
            DetectorImport.RememberView(view);
            SceneView.RepaintAll();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews(); // an Inspector showing the same view
        }

        private static string PlaneName(SectionAxes axes) => axes == SectionAxes.XY ? "x-y" : axes == SectionAxes.YZ ? "y-z" : "z-x";

        // The detector's three grids, each shown or not.
        private static void GridRow(DetectorView view)
        {
            DetectorGrid grid = Shown != null ? DetectorImport.GridOf(Shown) : null;
            if (grid == null) return;
            PanelStyle.Pills(new GUIContent("Grid", "The detector's grids: on the floor, across the beam, along it. Their spacing and the background are behind Expand."), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Floor", "A grid on the floor under the detector.", grid.Floor, () => { grid.Floor = !grid.Floor; DetectorImport.RememberView(view); SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Across", "A grid across the beam, through the interaction point.", grid.Across, () => { grid.Across = !grid.Across; DetectorImport.RememberView(view); SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Along", "A grid along the beam, through the interaction point.", grid.Along, () => { grid.Along = !grid.Along; DetectorImport.RememberView(view); SceneView.RepaintAll(); }),
            });
        }

        // The experiment's setup: the one file that holds it all, then what it reads and runs. In a plain
        // scene, one row and the way to make an experiment's scene.
        private void ExperimentPage()
        {
            ExperimentScene scene = ExperimentScene.OfActiveScene();
            if (scene == null)
            {
                if (!RootViewWindow.Everyday) return;
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.InlineNote(new GUIContent("This scene is not an experiment's.", "An experiment's scene keeps its geometry, field and events, and its setup: what its display reads and its reconstruction."), GUILayout.MinWidth(0));
                    if (GUILayout.Button(new GUIContent("New experiment scene…", "A scene of its own for an experiment, saved where you say. Also in " + Where.WriterScenes + "."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        EditorApplication.delayCall += ExperimentScenes.NewScene;
                        GUIUtility.ExitGUI();
                    }
                }
                return;
            }
            EventDisplay display = EventDisplay.OfActiveScene();
            if (display == null) serialized = null;
            else if (serialized == null || serialized.targetObject != display) serialized = new SerializedObject(display);
            if (RootViewWindow.Everyday)
            {
                EventDisplaySetup.Row();
                if (display == null)
                {
                    PanelStyle.Note("This scene's experiment declares no display: a component made from EventDisplay, beside the scene's ExperimentScene, says which files are read and the command of its reconstruction.");
                    return;
                }
                serialized.Update();
                EventDisplayEditor.DrawFiles(display, serialized);
                // the scene's own row: one SerializedObject kept for it, not one made at each pass
                if (sceneSerialized == null || sceneSerialized.targetObject != scene)
                {
                    sceneSerialized?.Dispose();
                    sceneSerialized = new SerializedObject(scene);
                }
                sceneSerialized.Update();
                SerializedProperty toRead = sceneSerialized.FindProperty(nameof(ExperimentScene.EventsToRead));
                if (toRead != null)
                {
                    EditorGUILayout.PropertyField(toRead, new GUIContent("Events to read", "How many of the event file's entries Read file and Read result take."));
                    sceneSerialized.ApplyModifiedProperties();
                }
                serialized.ApplyModifiedProperties();
                EventDisplayEditor.DrawMoves(display);
            }
            if (RootViewWindow.More && display != null)
            {
                serialized.Update();
                string output = display.ReconstructionOutput;
                EventDisplayEditor.DrawSettings(display, serialized);
                EventDisplayEditor.DrawVariables(display, serialized, output);
                EventDisplayEditor.DrawPipeline(display, serialized, output);
                serialized.ApplyModifiedProperties();
                EventDisplayEditor.DrawLog(display);
            }
        }
    }

    /// <summary>
    /// The ROOT Viewer's line of what runs: the last failure of a run — a Fire's step, a read, a Geant4 run, a
    /// reconstruction, a write — said until the next Read, Fire, Simulate or Reconstruct (wherever it is asked for),
    /// a write's also until a write goes well, or until the scripts are reloaded.
    /// </summary>
    [InitializeOnLoad]
    internal static class TopLine
    {
        /// <summary>
        /// The failure, in a line; null until a run fails, and again after the next Read, Fire, Simulate or Reconstruct,
        /// a write that goes well after a write's failure, or a script reload.
        /// </summary>
        internal static string Problem { get; private set; }
        /// <summary>The rest of what it said.</summary>
        internal static string More { get; private set; }
        /// <summary>Whether it was a write's (whose account is the Writer's).</summary>
        internal static bool OfAWrite { get; private set; }
        /// <summary>Whether it was a reconstruction's (whose account and log are the Experiment section's, behind its Expand).</summary>
        internal static bool OfAReconstruction { get; private set; }
        /// <summary>Whether a step of the experiment's failed in that reconstruction: the Pipeline block shows it open on its log.</summary>
        internal static bool OfAStep { get; private set; }

        // The kinds of run, in the order of Counts; the runs of each kind already looked at.
        private const int Fires = 0, Reads = 1, Simulations = 2, Reconstructions = 3, Writes = 4;
        private static readonly int[] seen = new int[5];

        // The last run of each kind a test asked for (-1: none): not the user's, so how it ends is not said.
        private static readonly int[] notTheUsers = { -1, -1, -1, -1, -1 };

        static TopLine()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || Application.isBatchMode) return;
            int[] now = Counts();
            for (int kind = 0; kind < seen.Length; kind++) seen[kind] = now[kind]; // the runs before this reload were said before it
            EditorApplication.update += Watch;
        }

        // A run that has ended failed — or failed as it was asked for, never seen running — said. The last run of steps kept
        // for the session, for its log once the scripts are reloaded.
        private static void Watch()
        {
            RunLogView.Remember(PipelineRunner.Last);
            if (!Geant4Tools.Running && Unseen(Simulations, Geant4Tools.Runs) && Geant4Tools.LastFailed)
                Say("Geant4 failed: " + FirstLine(Geant4Tools.Status), Geant4Tools.Status, false);
            if (!FireRun.Running && Unseen(Fires, FireRun.Runs))
                foreach (FireRun.Step step in FireRun.Steps)
                    if (step.State == FireRun.State.Failed)
                    {
                        Say(step.Name + " failed: " + FirstLine(string.IsNullOrEmpty(step.Summary) ? step.Log : step.Summary), step.Summary, false);
                        break;
                    }
            if (!PodioTools.Reading && Unseen(Reads, PodioTools.Reads) && PodioTools.LastFailed)
                Say(FirstLine(PodioTools.Status), PodioTools.Status, false);
            if (!EventDisplayRun.Running && Unseen(Reconstructions, EventDisplayRun.Runs) && EventDisplayRun.LastFailed)
            {
                // a step of the experiment's failed: the run that ended last is the one said (not one kept from starting)
                PipelineRunner.Chain last = PipelineRunner.Last;
                bool ofAStep = last != null && last.Failed && !last.Stopped && !last.OfACommand && last.Said == EventDisplayRun.Status;
                Say("The reconstruction failed: " + FirstLine(EventDisplayRun.Status), EventDisplayRun.StatusMore, false);
                OfAReconstruction = true;
                OfAStep = ofAStep;
            }
            if (!PodioWriter.Writing && Unseen(Writes, PodioWriter.Writes))
            {
                if (PodioWriter.LastFailed) Say("The write failed: " + FirstLine(PodioWriter.Status), PodioWriter.Status, true);
                else if (OfAWrite) Clear(); // a write that went well: the one that failed before is no longer said
            }
        }

        // Whether a run of the user's was started since the last look (none runs now, the caller has seen): looked
        // at, once. The last run being a test's, there is nothing of the user's to say.
        private static bool Unseen(int kind, int runs)
        {
            if (seen[kind] == runs) return false;
            seen[kind] = runs;
            return runs != notTheUsers[kind];
        }

        /// <summary>How many runs of each kind were asked for so far: Fires and Reads, reads of a file, simulations, reconstructions, writes.</summary>
        internal static int[] Counts() => new[] { FireRun.Runs, PodioTools.Reads, Geant4Tools.Runs, EventDisplayRun.Runs, PodioWriter.Writes };

        /// <summary>
        /// The runs asked for since <paramref name="before"/> (what <see cref="Counts"/> said just before them) are a
        /// test's, not the user's: how they end is not said. (Told as they start: before the line looks at them.)
        /// </summary>
        internal static void NotTheUsers(int[] before)
        {
            int[] now = Counts();
            for (int kind = 0; kind < now.Length; kind++)
                if (now[kind] != before[kind]) notTheUsers[kind] = now[kind];
        }

        private static void Say(string problem, string more, bool ofAWrite)
        {
            Problem = problem;
            More = more;
            OfAWrite = ofAWrite;
            OfAReconstruction = false;
            OfAStep = false;
            RootViewWindow.RepaintAll();
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "no reason given.";
            int cut = text.IndexOf('\n');
            return (cut > 0 ? text.Substring(0, cut) : text).Trim();
        }

        /// <summary>
        /// A Read, a Fire, a Simulate or a Reconstruct asked for — in the Viewer, the Scene view's Events panel, the Writer,
        /// a file dropped, an experiment's scene opened — or a write that went well after a write's failure: what failed
        /// before is no longer said.
        /// </summary>
        internal static void Clear()
        {
            Problem = null;
            More = null;
            OfAWrite = false;
            OfAReconstruction = false;
            OfAStep = false;
        }
    }

    /// <summary>
    /// A layout saved with the windows RootView's replace brings them back: once the editor is up, the
    /// window that has their pages takes their place and they close. (A static class of its own: a window
    /// class's static constructor runs while Unity reads windows back.)
    /// </summary>
    [InitializeOnLoad]
    internal static class RootWindowTakeover
    {
        static RootWindowTakeover()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update += TakeOverOnce;
        }

        private static void TakeOverOnce()
        {
            EditorApplication.update -= TakeOverOnce;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            TakeOver();
        }

        /// <summary>Every replaced window docked in the layout: the Viewer in its place, on the section that holds its pages.</summary>
        internal static void TakeOver()
        {
            var parent = RootViewWindow.ParentField;
            if (parent == null) return;
            foreach (EditorWindow one in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (one == null || parent.GetValue(one) == null) continue;
                int section;
                if (one is EventDisplayWindow display) section = (int)display.Replacement;
                else if (one is Geant4Window geant4) section = (int)geant4.Replacement;
                else continue;
                RootViewWindow.OpenInPlaceOf<RootWindow>(one, section);
                one.Close();
            }
        }
    }
}
