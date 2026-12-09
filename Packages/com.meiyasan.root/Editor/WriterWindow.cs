using System;
using System.Collections.Generic;
using System.IO;
using RootView.Geometry;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The ROOT Writer: everything RootView writes to a file. One of RootView's two windows (the other, the
    /// ROOT Viewer, shows the event and the detector), its own to dock. Its sections:
    ///
    ///   Events     the events fired here, as an EDM4hep file: the one shown, those picked, or all of them
    ///   Picture    the Scene view as a PNG or an SVG (where the Forge Toolkit is in the project)
    ///   Geometry   the detector's geometry through ROOT, with the changes made to it; the changes alone
    ///   Settings   the experiment's setup, the particle style, the plots as a set
    ///   Scenes     a new scene of an experiment, an outreach scene
    ///
    /// One verb, Write…, which asks where; under it, what was written, or why it was not. What each section
    /// said last is kept for the session, so that a script reload keeps it. The shortcuts elsewhere — the
    /// Viewer's Write…, the detector's Inspector, the Cameras menu, the plots' menu — call the same methods
    /// (<see cref="WriteEvents"/>, <see cref="WritePicture"/>, <see cref="WritePlotSet"/>): what they wrote is
    /// said here, and they do not open the window.
    /// </summary>
    public sealed class WriterWindow : RootViewWindow
    {
        public enum Section { Events, Picture, Geometry, Settings, Scenes }

        private static readonly GUIContent[] Names =
        {
            new GUIContent("Events", "Fired events as an EDM4hep file, for an experiment's reconstruction or any EDM4hep reader."),
            new GUIContent("Picture", "The Scene view as a PNG or an SVG, on no background unless asked."),
            new GUIContent("Geometry", "The detector's geometry written out through ROOT, with the changes made here."),
            new GUIContent("Settings", "Settings as files to keep or hand on: the experiment's setup, the particle style, a set of plots."),
            new GUIContent("Scenes", "New scenes: an experiment's, an outreach one."),
        };

        protected override string Title => "ROOT Writer";
        protected override string Purpose => "Everything RootView writes to a file: events, pictures, the geometry, settings, new scenes.";
        protected override GUIContent[] Sections => Names;
        protected override int SectionsVersion => 1;
        protected override bool OpenAtFirst(int section) => section == (int)Section.Events || section == (int)Section.Picture;

        [MenuItem("ROOT/Writer", priority = 1)]
        public static void ShowWindow() => Open<WriterWindow>();

        /// <summary>Opens the ROOT Writer on a section, with the rest of that section's rows shown too if asked.</summary>
        public static WriterWindow Open(Section section, bool expand = false) => Open<WriterWindow>((int)section, true, expand);

        // What a section keeps behind its Expand row, in a few words: the camera a picture is taken through,
        // and the geometry's changes written alone. The other sections are their everyday rows.
        protected override string Details(int section)
        {
            switch ((Section)section)
            {
#if FORGE_TOOLKIT
                case Section.Picture: return "which camera";
#endif
                case Section.Geometry: return "the changes alone";
                default: return null;
            }
        }

        // ---- what was written: kept for the session --------------------------------------------------

        private const string LastKey = "RootView.Writer.Last";

        /// <summary>The file written last this session, from here or from a shortcut elsewhere; null before any.</summary>
        internal static string LastWritten
        {
            get
            {
                string kept = SessionState.GetString(LastKey, string.Empty);
                return kept.Length > 0 ? kept : null;
            }
            set => SessionState.SetString(LastKey, value ?? string.Empty);
        }

        private static string Key(Section section, string what) => "RootView.Writer." + section + "." + what;

        /// <summary>
        /// What a section's last write came to: its line, the file, and whether it failed; empty before any.
        /// (Writer > Events says what <see cref="PodioWriter"/> keeps.)
        /// </summary>
        internal static (string Text, string Path, bool Failed) Result(Section section) =>
            (SessionState.GetString(Key(section, "Text"), string.Empty), SessionState.GetString(Key(section, "Path"), string.Empty), SessionState.GetBool(Key(section, "Failed"), false));

        /// <summary>Says what a section's write came to, for the session; a file written is the last written.</summary>
        internal static void Said(Section section, string text, string path, bool failed)
        {
            SessionState.SetString(Key(section, "Text"), text ?? string.Empty);
            SessionState.SetString(Key(section, "Path"), path ?? string.Empty);
            SessionState.SetBool(Key(section, "Failed"), failed);
            if (!failed && !string.IsNullOrEmpty(path)) LastWritten = path;
            RepaintAll();
        }

        // ---- what the shortcuts elsewhere call ----------------------------------------------------------

        /// <summary>Asks where, then writes those events there as an EDM4hep file; what came of it is said in Writer > Events.</summary>
        public static void WriteEvents(IReadOnlyList<Physics.Event> those)
        {
            if (those == null || those.Count == 0) return;
            PodioWriter.WriteAsked(those);
            RepaintAll();
        }

        private const string NoToolkit = "Pictures need the Forge Toolkit (io.glitchr.toolkit).";

        /// <summary>
        /// Asks where, then writes a picture of a Scene view (the one last used, unless one is given): a PNG
        /// ("png") or an SVG ("svg"), from where the view looks or through a camera of the scene, as large and
        /// on the background set in Writer > Picture. What came of it is said there. The Forge Toolkit takes
        /// the picture: without it, nothing is written.
        /// </summary>
        public static void WritePicture(string extension = "png", Camera through = null, SceneView view = null)
        {
#if FORGE_TOOLKIT
            string said = PictureExport.Write(view != null ? view : PictureExport.View, extension, through, out string path, out bool failed);
            if (said == null) return; // no file chosen
            Said(Section.Picture, said, path, failed);
            // from the Cameras menu or the Inspector, the Console is where a failure is seen
            if (failed) Debug.LogWarning("RootView: " + said);
#else
            Said(Section.Picture, NoToolkit, null, true);
#endif
        }

        /// <summary>
        /// Asks where (the sets' folder at first, whose sets the plots' menu lists under Load), then writes the
        /// plots as a set; what came of it is said in Writer > Settings.
        /// </summary>
        public static void WritePlotSet()
        {
            if (PlotTools.Plots.Count + PlotTools.Spiders.Count == 0) return;
            string path = null;
            try
            {
                Directory.CreateDirectory(PlotTools.SetsDirectory);
                path = EditorUtility.SaveFilePanel("Write the plots as a set", PlotTools.SetsDirectory, "plots", "json");
                if (string.IsNullOrEmpty(path)) return;
                string what = PlotsSaid();
                PlotTools.SaveSet(path, Path.GetFileNameWithoutExtension(path));
                Said(Section.Settings, "Written: " + Path.GetFileName(path) + ", the plots (" + what + ").", path, false);
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                Said(Section.Settings, "The plots could not be written: " + failure.Message, path, true);
                Debug.LogWarning("RootView: The plots could not be written: " + failure.Message); // from the Plots ▾, the Writer is not shown
            }
        }

        // "4 histograms, 1 spider"
        private static string PlotsSaid()
        {
            int histograms = PlotTools.Plots.Count, spiders = PlotTools.Spiders.Count;
            var parts = new List<string>();
            if (histograms > 0) parts.Add(histograms + (histograms == 1 ? " histogram" : " histograms"));
            if (spiders > 0) parts.Add(spiders + (spiders == 1 ? " spider" : " spiders"));
            return parts.Count == 0 ? "none" : string.Join(", ", parts);
        }

        // ---- the top ------------------------------------------------------------------------------------

        // What stays in sight above the sections: the file written last, and the bridge while it is missing.
        protected override bool TopRows()
        {
            bool drew = false;
            string last = LastWritten;
            if (last != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.Status("Last written: " + Path.GetFileName(last), PanelStyle.Grey, last, GUILayout.MinWidth(0));
                    bool there = File.Exists(last) || Directory.Exists(last);
                    using (new EditorGUI.DisabledScope(!there))
                        if (PanelStyle.RowButton("Reveal", there ? "Show it in its folder." : "It is no longer there."))
                        {
                            EditorUtility.RevealInFinder(last);
                            GUIUtility.ExitGUI();
                        }
                }
                drew = true;
            }
            if (BridgeBuild.Running)
            {
                PanelStyle.Note("Building " + BridgeBuild.What + "…", "The editor stays usable while it builds.");
                drew = true;
            }
            else if (!Toolchain.BridgeIsBuilt)
            {
                if (PanelStyle.Callout("Writing events and geometry needs the bridge to ROOT.", "Build bridge",
                        "Events and the geometry are written through ROOT. The bridge is built once and takes a minute or two (" + Where.BuildBridge + ")."))
                    EditorApplication.delayCall += Toolchain.BuildBridgeAsked;
                drew = true;
            }
            return drew;
        }

        // ---- the bars: how each section stands --------------------------------------------------------

        protected override string Summary(int section)
        {
            switch ((Section)section)
            {
                case Section.Events:
                {
                    int fired = PodioWriter.GunEvents().Count, picked = HostedPages.Instance<EventsWindow>().PickedFired().Count;
                    return fired == 0 ? "no fired events" : $"{fired:N0} fired" + (picked > 0 ? $" · {picked} picked" : "");
                }
                case Section.Picture:
#if FORGE_TOOLKIT
                    return (PictureFormat == "svg" ? "SVG" : "PNG") + " · ×" + PictureExport.Scale + (PictureExport.Transparent ? " · no background" : "") + (ThroughCamera != null ? " · through " + through : "");
#else
                    return "needs the Forge Toolkit";
#endif
                case Section.Geometry:
                {
                    DetectorRenderer shown = DetectorImport.Shown;
                    if (shown == null) return "no geometry open";
                    GeometryEdits edits = GeometryEdits.For(shown.Bundle.Source);
                    int changes = edits.Materials.Count + edits.Remove.Count + edits.Moves.Count + edits.Turns.Count;
                    int hidden = WithoutHidden ? GeometryEdits.HiddenParts(shown).Count : 0;
                    return GeometryFormats[GeometryFormat].text + (changes > 0 ? $" · {changes} change" + (changes == 1 ? "" : "s") : "") + (hidden > 0 ? $" · {hidden} hidden left out" : "");
                }
                case Section.Settings:
                    return ExperimentScene.OfActiveScene() != null && EventDisplaySetup.Changed ? "setup changed" : null;
                default:
                    return null;
            }
        }

        // ---- the pages ------------------------------------------------------------------------------------

        protected override void Page(int section)
        {
            switch ((Section)section)
            {
                case Section.Events:
                    EventsPage();
                    break;
                case Section.Picture:
                    PicturePage();
                    break;
                case Section.Geometry:
                    GeometryPage();
                    break;
                case Section.Settings:
                    SettingsPage();
                    break;
                default:
                    ScenesPage();
                    break;
            }
        }

        // The one verb of a section, at the left of its row: Write…, which asks where. True when pressed.
        private static bool WriteButton(string tooltip, bool enabled)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool pressed;
                using (new EditorGUI.DisabledScope(!enabled))
                    pressed = GUILayout.Button(new GUIContent("Write…", tooltip), GUILayout.Width(PanelStyle.ButtonWidth));
                GUILayout.FlexibleSpace();
                return pressed;
            }
        }

        // What a write came to, under its Write…: grey, with Reveal at its right and then the section's own
        // button on the file, when it has one (Read it, Open); amber when it failed. True when that own button
        // is pressed.
        private static bool ResultLine(string text, string path, bool failed, string own = null, string ownTip = null, bool ownEnabled = true)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (failed)
            {
                PanelStyle.Warning(text, string.IsNullOrEmpty(path) ? null : path);
                return false;
            }
            bool there = !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(text, there ? "At " + path : string.Empty), PanelStyle.NoteStyle, GUILayout.MinWidth(0));
                if (!there) return false;
                if (PanelStyle.RowButton("Reveal", "Show it in its folder."))
                {
                    EditorUtility.RevealInFinder(path);
                    GUIUtility.ExitGUI();
                }
                if (own == null) return false;
                using (new EditorGUI.DisabledScope(!ownEnabled))
                    return PanelStyle.RowButton(own, ownTip);
            }
        }

        private static void ResultLine(Section section)
        {
            (string text, string path, bool failed) = Result(section);
            ResultLine(text, path, failed);
        }

        // ---- Events: which, the one button, what came of the last write ---------------------------------

        // Which events Writer > Events writes: the one shown, those picked in Viewer > Events, every one fired.
        internal const int ShownOne = 0, PickedOnes = 1, AllFired = 2;

        [SerializeField] private int which = -1; // the one asked for; -1: none yet

        /// <summary>
        /// Which events are written: the way asked for, when there is something to write that way; else those
        /// picked when one or more are, else every one fired. (Asked: -1 when nothing was asked yet.)
        /// </summary>
        internal static int WhichToWrite(int asked, bool shownIsFired, int picked)
        {
            if (asked == ShownOne && shownIsFired || asked == PickedOnes && picked > 0 || asked == AllFired) return asked;
            return picked > 0 ? PickedOnes : AllFired;
        }

        /// <summary>
        /// The events written that way: the one shown, those picked — one picked row is that one event, whatever
        /// is shown — or every one fired.
        /// </summary>
        internal static List<Physics.Event> EventsToWrite(int way, Physics.Event shown, IReadOnlyList<Physics.Event> picked, IReadOnlyList<Physics.Event> fired)
        {
            var those = new List<Physics.Event>();
            if (way == ShownOne)
            {
                if (shown != null && !shown.IsEmpty) those.Add(shown);
            }
            else if (way == PickedOnes)
            {
                if (picked != null) those.AddRange(picked);
            }
            else if (fired != null) those.AddRange(fired);
            return those;
        }

        private void EventsPage()
        {
            List<Physics.Event> fired = PodioWriter.GunEvents();
            List<Physics.Event> picked = HostedPages.Instance<EventsWindow>().PickedFired();
            Physics.Event current = EventQueue.Current;
            bool shownIsFired = EventPlayer.Index >= 0 && current != null && FireRun.OfTheGun(current);
            int chosen = WhichToWrite(which, shownIsFired, picked.Count);
            // (pills, not one segmented control: one of them is greyed when there is nothing to write that way)
            PanelStyle.Pills(new GUIContent("Which", "Which of the events fired here are written."), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Shown", shownIsFired ? "The event shown." : "The event shown is not a fired one.", chosen == ShownOne, () => which = ShownOne, shownIsFired),
                PanelStyle.Pill.Switch($"Picked ({picked.Count})", picked.Count > 0 ? "The fired events picked in " + Where.ViewerEvents + "." : "None is picked: pick fired events in " + Where.ViewerEvents + ".", chosen == PickedOnes, () => which = PickedOnes, picked.Count > 0),
                PanelStyle.Pill.Switch($"All fired ({fired.Count})", "Every event the gun fired that is kept.", chosen == AllFired, () => which = AllFired),
            });
            List<Physics.Event> those = EventsToWrite(chosen, current, picked, fired);
            string unavailable = PodioWriter.Writing ? "A write is going on." : PodioWriter.Unavailable() ?? (those.Count == 0 ? "No fired events." : null);
            if (WriteButton(unavailable ?? $"Write the {those.Count} event" + (those.Count == 1 ? "" : "s") + " as an EDM4hep file: where is asked.", unavailable == null))
            {
                WriteEvents(those);
                GUIUtility.ExitGUI();
            }
            if (PodioWriter.Writing) PanelStyle.Note(PodioWriter.Status);
            else
            {
                string busy = EventsWindow.BusyWith;
                string cannotRead = busy != null ? "Busy: " + busy : !Toolchain.BridgeIsBuilt ? "The bridge to ROOT is not built yet (" + Where.BuildBridge + ")." : null;
                if (ResultLine(PodioWriter.Status, PodioWriter.LastFailed ? null : PodioWriter.LastFile, PodioWriter.LastFailed, "Read it",
                        cannotRead ?? "Read this file back as any event file is: it becomes the event file (" + Where.ViewerEventFile + ") and is read from its first entry, as Read does. The events written come back among those read.",
                        cannotRead == null))
                {
                    ReadBack(PodioWriter.LastFile);
                    GUIUtility.ExitGUI();
                }
            }
            PanelStyle.Note(PodioWriter.NamesNote + " Not written: the paths (traced again on reading) and the background merged into an event.");
        }

        // The file just written, read back as the Viewer's Read reads: chosen as the event file, from its first
        // entry, then read. Where what it holds cannot be read, Viewer > Event file says why.
        private static void ReadBack(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
            EventsWindow pages = HostedPages.Instance<EventsWindow>();
            pages.ChooseEventFile(file); // which also makes its first entry the next one Read takes
            if (PodioTools.Holds != null) pages.ReadNow();
            else RootWindow.Open(RootWindow.Section.EventFile);
            SceneView.RepaintAll();
            RepaintAll();
        }

        // ---- Picture: how it is taken, the one button; behind Expand, the camera it is taken through -----

#if FORGE_TOOLKIT
        private const string PictureFormatPref = "RootView.Writer.PictureFormat";

        // "png" or "svg", as the Format row is set
        private static string PictureFormat
        {
            get => EditorPrefs.GetString(PictureFormatPref, "png") == "svg" ? "svg" : "png";
            set => EditorPrefs.SetString(PictureFormatPref, value);
        }

        // The detector camera the picture is taken through, by its look ("Side"); empty: from where the Scene view looks.
        [SerializeField] private string through = string.Empty;

        private Camera ThroughCamera
        {
            get
            {
                if (string.IsNullOrEmpty(through)) return null;
                DetectorCamera one = ExtraViews.CameraNamed(through);
                return one != null ? one.Camera : null;
            }
        }
#endif

        private void PicturePage()
        {
#if FORGE_TOOLKIT
            if (RootViewWindow.Everyday)
            {
                string format = PictureFormat;
                PanelStyle.Pills(new GUIContent("Format", "What the picture is written as."), new List<PanelStyle.Pill>
                {
                    PanelStyle.Pill.Switch("PNG", "A PNG file: the picture itself.", format == "png", () => PictureFormat = "png"),
                    PanelStyle.Pill.Switch("SVG", "The same picture inside an SVG file, for drawing and layout programs: an image, not lines and shapes.", format == "svg", () => PictureFormat = "svg"),
                });
                int scale = PictureExport.Scale;
                PanelStyle.Pills(new GUIContent("Size", "How many times larger than the Scene view the picture is, each way. Tracks and hits keep the width they have on the screen."), new List<PanelStyle.Pill>
                {
                    PanelStyle.Pill.Switch("×1", "As large as the view.", scale == 1, () => PictureExport.Scale = 1),
                    PanelStyle.Pill.Switch("×2", "Twice as large as the view, each way.", scale == 2, () => PictureExport.Scale = 2),
                    PanelStyle.Pill.Switch("×4", "Four times as large as the view, each way.", scale == 4, () => PictureExport.Scale = 4),
                });
                bool none = PictureExport.Transparent;
                PanelStyle.Pills(new GUIContent("Background", "What is behind the detector in the picture."), new List<PanelStyle.Pill>
                {
                    PanelStyle.Pill.Switch("None", "No background: what is see-through in the view is see-through in the file, and the picture sits on a slide or a page of any colour.", none, () => PictureExport.Transparent = true),
                    PanelStyle.Pill.Switch("As in the view", "The Scene view's own background behind the detector.", !none, () => PictureExport.Transparent = false),
                });
                bool grid = EditorGUILayout.ToggleLeft(new GUIContent("With the grid", "The detector's grid in the picture too. Off: the grid is left out of the picture, whatever the view shows."), PictureExport.WithGrid);
                if (grid != PictureExport.WithGrid) PictureExport.WithGrid = grid;
                SceneView view = PictureExport.View;
                Camera camera = ThroughCamera;
                string from = camera != null ? ", through the " + through + " camera" : string.Empty;
                if (WriteButton(view == null ? "No Scene view is open: a picture is of one." : "Write a picture of the Scene view" + from + ": where is asked.", view != null))
                {
                    // taken once the window has drawn: a picture draws the scene again with cameras of its own
                    EditorApplication.delayCall += () => WritePicture(format, camera);
                    GUIUtility.ExitGUI();
                }
                ResultLine(Section.Picture);
            }
            if (RootViewWindow.More) ThroughRow();
#else
            PanelStyle.Note(NoToolkit);
#endif
        }

#if FORGE_TOOLKIT
        // Where the picture is taken from: the Scene view, or one of the detector's cameras, listed as the
        // Cameras menu lists them (a camera not made yet is greyed).
        private void ThroughRow()
        {
            const string Tip = "Where the picture is taken from: where the Scene view looks from, or one of the detector's cameras, from its place, as large as the view.";
            Camera camera = ThroughCamera;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Through", Tip), GUILayout.Width(PanelStyle.NameWidth));
                string shown = camera != null ? through : "Scene view";
                Rect at = GUILayoutUtility.GetRect(new GUIContent(shown), EditorStyles.popup, GUILayout.MinWidth(60));
                if (EditorGUI.DropdownButton(at, new GUIContent(shown, Tip), FocusType.Keyboard, EditorStyles.popup))
                {
                    var menu = new GenericMenu();
                    menu.AddItem(new GUIContent("Scene view"), camera == null, () => TakeThrough(string.Empty));
                    menu.AddSeparator(string.Empty);
                    foreach (ExtraViews.Look look in ExtraViews.Looks)
                    {
                        string name = look.Name;
                        if (ExtraViews.CameraNamed(name) == null) menu.AddDisabledItem(new GUIContent(name));
                        else menu.AddItem(new GUIContent(name), camera != null && through == name, () => TakeThrough(name));
                    }
                    menu.DropDown(at);
                }
            }
        }

        private void TakeThrough(string look)
        {
            through = look;
            RepaintAll();
        }
#endif

        // ---- Geometry: format, what is left out, the changes, the one button; behind Expand, the changes alone

        private const string GeometryFormatPref = "RootView.Writer.GeometryFormat", WithoutHiddenPref = "RootView.Writer.WithoutHidden";

        // the bridge writes what the file's extension names
        private static readonly string[] GeometryExtensions = { "gdml", "root", "C" };
        private static readonly GUIContent[] GeometryFormats =
        {
            new GUIContent("GDML", "GDML: what Geant4 reads."),
            new GUIContent("ROOT file", "A ROOT file holding the geometry, which ROOT opens as it is."),
            new GUIContent("ROOT macro", "A ROOT macro (.C) that builds the geometry when run."),
        };

        private static int GeometryFormat
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(GeometryFormatPref, 0), 0, GeometryExtensions.Length - 1);
            set => EditorPrefs.SetInt(GeometryFormatPref, value);
        }

        /// <summary>Whether the parts hidden in the scene are left out of the geometry written: what you see is what is written.</summary>
        internal static bool WithoutHidden
        {
            get => EditorPrefs.GetBool(WithoutHiddenPref, true);
            set => EditorPrefs.SetBool(WithoutHiddenPref, value);
        }

        private static void GeometryPage()
        {
            DetectorRenderer shown = DetectorImport.Shown;
            DetectorBundle bundle = shown != null ? shown.Bundle : null;
            GeometryEdits edits = bundle != null ? GeometryEdits.For(bundle.Source) : null;
            bool none = edits == null || edits.IsEmpty;
            if (RootViewWindow.Everyday)
            {
                if (shown == null) PanelStyle.Note("No geometry is open.", "A detector's geometry is opened in " + Where.ViewerGeometry + ".");
                using (new EditorGUI.DisabledScope(shown == null))
                {
                    int format = GeometryFormat;
                    var pills = new List<PanelStyle.Pill>();
                    for (int i = 0; i < GeometryFormats.Length; i++)
                    {
                        int one = i;
                        pills.Add(PanelStyle.Pill.Switch(GeometryFormats[i].text, GeometryFormats[i].tooltip, format == i, () => GeometryFormat = one));
                    }
                    PanelStyle.Pills(new GUIContent("Format", "What the geometry is written as: the file's extension says it (.gdml, .root, .C)."), pills);
                    List<string> hidden = shown != null ? GeometryEdits.HiddenParts(shown) : new List<string>();
                    bool without = WithoutHidden;
                    if (EditorGUILayout.ToggleLeft(new GUIContent($"Without the hidden parts ({hidden.Count})", "What is hidden in the scene is left out of the geometry written: what you see is what is written."), without) != without)
                    {
                        // the hidden parts' names come and go with it: drawn from its own layout pass
                        WithoutHidden = !without;
                        GUIUtility.ExitGUI();
                    }
                    if (without && hidden.Count > 0) PanelStyle.Note(string.Join(", ", hidden));
                    PanelStyle.ValueRow("Changes", none ? "none" : edits.Summary(), "The changes made to the geometry in " + Where.ViewerGeometry + ": materials, parts left out, moved or turned. They are in what is written.");
                    string cannot = shown == null ? "No geometry is open." : !Toolchain.BridgeIsBuilt ? "The bridge to ROOT is not built yet (" + Where.BuildBridge + ")." : null;
                    if (WriteButton(cannot ?? "Write the geometry out through ROOT as " + GeometryFormats[format].text + ", with the changes in it" + (without && hidden.Count > 0 ? " and without the hidden parts" : "") + ": where is asked.", cannot == null))
                    {
                        WriteGeometry(shown, GeometryExtensions[format], without);
                        GUIUtility.ExitGUI();
                    }
                }
                ResultLine(Section.Geometry);
            }
            if (RootViewWindow.More)
            {
                string tip = shown == null ? "No geometry is open." : none ? "Nothing is changed: there are no changes to write."
                    : "The changes alone, as a file of their own, to keep or to hand on with the geometry's own file. Load… in " + Where.ViewerGeometry + " takes them in again.";
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("The changes alone, as a file", tip), PanelStyle.Clipped, GUILayout.MinWidth(0));
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(none))
                        if (PanelStyle.RowButton("Write…", tip))
                        {
                            WriteChanges(bundle, edits);
                            GUIUtility.ExitGUI();
                        }
                }
            }
        }

        // Where to write the geometry, and writing it: with the changes, and without what is hidden if asked.
        // (What Geometry's own Export… did, in the Viewer, before it was the Writer's.)
        private static void WriteGeometry(DetectorRenderer renderer, string extension, bool withoutHidden)
        {
            DetectorBundle bundle = renderer.Bundle;
            GeometryEdits edits = GeometryEdits.For(bundle.Source);
            if (!File.Exists(bundle.Source))
            {
                Said(Section.Geometry, "The geometry's own file is no longer where it was.", bundle.Source, true);
                return;
            }
            string name = Path.GetFileNameWithoutExtension(bundle.Source) + (edits.IsEmpty ? "" : "-changed");
            string output = EditorUtility.SaveFilePanel("Write the geometry", Path.GetDirectoryName(bundle.Source), name, extension);
            if (string.IsNullOrEmpty(output)) return;
            // the bridge knows a ROOT macro by ".C" alone
            if (!output.EndsWith("." + extension, StringComparison.Ordinal) && output.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase))
                output = output.Substring(0, output.Length - extension.Length) + extension;
            List<string> hidden = withoutHidden ? GeometryEdits.HiddenParts(renderer) : null;
            GeometryEdits.ExportResult done;
            EditorUtility.DisplayProgressBar("RootView", "Writing the geometry through ROOT…", 0.5f);
            try { done = edits.Export(bundle.Source, output, hidden); }
            finally { EditorUtility.ClearProgressBar(); }
            if (!done.Ok)
            {
                Said(Section.Geometry, done.Problem, output, true);
                Debug.LogWarning("RootView: " + done);
                return;
            }
            Said(Section.Geometry, $"Written: {Path.GetFileName(done.Path)}, {done.Bytes / 1048576.0:F1} MB in {done.Seconds:F1} s; {done.Parts} parts" +
                (done.Removed.Count > 0 ? $", {done.Removed.Count} left out" : "") + (done.MaterialsChanged > 0 ? $", {done.MaterialsChanged} volumes given another material" : "") +
                (done.Moved > 0 ? $", {done.Moved} moved" : "") + (done.Turned > 0 ? $", {done.Turned} turned" : "") +
                (done.NotFound.Count > 0 ? $"; not found: {string.Join(", ", done.NotFound)}" : "") + ".", done.Path, false);
        }

        // The changes alone, as a file of their own (what Geometry's "Save as…" did, in the Viewer).
        private static void WriteChanges(DetectorBundle bundle, GeometryEdits edits)
        {
            if (bundle == null || edits == null || edits.IsEmpty) return;
            string path = EditorUtility.SaveFilePanel("Write the geometry's changes", Toolchain.VarDirectory, Path.GetFileNameWithoutExtension(bundle.Source) + ".edits", "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                edits.Save(path);
                Said(Section.Geometry, "Written: " + Path.GetFileName(path) + ", the changes alone (" + edits.Summary() + ").", path, false);
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                Said(Section.Geometry, "The changes could not be written: " + failure.Message, path, true);
            }
        }

        // ---- Settings: the setup, the particle style, the plots — each a row with its Write… -----------

        private static void SettingsPage()
        {
            bool experiment = ExperimentScene.OfActiveScene() != null;
            string chosen = EventDisplaySetup.Chosen;
            string setup = !experiment ? "not an experiment's scene" : string.IsNullOrEmpty(chosen) ? "not saved" : chosen + (EventDisplaySetup.Changed ? " (changed)" : string.Empty);
            if (PanelStyle.ButtonRow(new GUIContent("Setup", "The experiment's whole setup in one file: the scene's files, the gun, Geant4's settings and the reconstruction (" + Where.ViewerExperiment + ")."), new GUIContent(setup),
                    "Write…", experiment ? "Write the setup in use to a file anywhere, to take to another project, where Import… beside the setup's name (" + Where.ViewerExperiment + ") takes it in." : "This scene is not an experiment's: it has no setup.", experiment))
            {
                WriteSetup(chosen);
                GUIUtility.ExitGUI();
            }
            if (PanelStyle.ButtonRow(new GUIContent("Particle style", "How particles are coloured and drawn: the rules of " + Where.ViewerStyle + "."), new GUIContent(ParticleStyleTable.Current.Name),
                    "Write…", "Write the particle style in use as a JSON file, to share outside Unity."))
            {
                WriteStyle();
                GUIUtility.ExitGUI();
            }
            bool plots = PlotTools.Plots.Count + PlotTools.Spiders.Count > 0;
            if (PanelStyle.ButtonRow(new GUIContent("Plots", "The plots of " + Where.ViewerPlots + ", as a set: what each plots, not what it has filled."), new GUIContent(PlotsSaid()),
                    "Write…", plots ? "Write the plots as a set. Kept in the sets' folder, where the dialog opens, it is listed under Load in the plots' menu." : "No plots to write.", plots))
            {
                WritePlotSet();
                GUIUtility.ExitGUI();
            }
            ResultLine(Section.Settings);
        }

        // The setup in use, to a file anywhere (what the setup's own menu once did as Export…).
        private static void WriteSetup(string chosen)
        {
            string file = EditorUtility.SaveFilePanel("Write the setup", string.Empty, string.IsNullOrEmpty(chosen) ? "setup" : chosen, EventDisplaySetup.Ending.Substring(1));
            if (string.IsNullOrEmpty(file)) return;
            if (EventDisplaySetup.Export(file)) Said(Section.Settings, "Written: " + Path.GetFileName(file) + ", the setup in use.", file, false);
            else Said(Section.Settings, EventDisplaySetup.Status, file, true);
        }

        private static void WriteStyle()
        {
            try
            {
                string path = HostedPages.Instance<EventsWindow>().ExportStyle();
                if (path != null) Said(Section.Settings, "Written: " + Path.GetFileName(path) + ", the particle style \"" + ParticleStyleTable.Current.Name + "\".", path, false);
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                Said(Section.Settings, "The particle style could not be written: " + failure.Message, null, true);
            }
        }

        // ---- Scenes: an experiment's, an outreach one ---------------------------------------------------

        private static void ScenesPage()
        {
            // a scene is made, saved and opened between two drawings of the window, not in the middle of one
            if (GUILayout.Button(new GUIContent("New experiment scene…", "A scene of its own for an experiment, saved where you say, and opened. Its setup is then in " + Where.ViewerExperiment + "."), GUILayout.ExpandWidth(false)))
            {
                EditorApplication.delayCall += NewExperimentScene;
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button(new GUIContent("New outreach scene…", "A scene for showing events to the public, written to " + OutreachTools.ScenePath + ": a camera turns slowly round the event and plays one event after another when play begins, for a screen at an open day. The scene open now stays open."), GUILayout.ExpandWidth(false)))
            {
                EditorApplication.delayCall += NewOutreachScene;
                GUIUtility.ExitGUI();
            }
            (string text, string path, bool failed) = Result(Section.Scenes);
            string scene = SceneToOpen(path);
            if (ResultLine(text, path, failed, scene != null ? "Open" : null, "Open the scene in place of the one open now; changes to that one are asked about first."))
            {
                EditorApplication.delayCall += () =>
                {
                    if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(scene);
                };
                GUIUtility.ExitGUI();
            }
        }

        // A scene file of the project that is not the one open, as the scene manager names it ("Assets/…"); else null.
        private static string SceneToOpen(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
            string project = Toolchain.ProjectDirectory.Replace('\\', '/').TrimEnd('/') + "/";
            string full = Path.GetFullPath(path).Replace('\\', '/');
            if (!full.StartsWith(project, StringComparison.Ordinal)) return null;
            string relative = full.Substring(project.Length);
            return relative == EditorSceneManager.GetActiveScene().path ? null : relative;
        }

        private static void NewExperimentScene()
        {
            UnityEngine.SceneManagement.Scene was = EditorSceneManager.GetActiveScene();
            ExperimentScenes.NewScene();
            UnityEngine.SceneManagement.Scene now = EditorSceneManager.GetActiveScene();
            if (now.handle == was.handle || string.IsNullOrEmpty(now.path)) return; // not made: nothing chosen
            Said(Section.Scenes, "Written: " + now.path + ", and opened. Its setup is in " + Where.ViewerExperiment + ".", Path.GetFullPath(Path.Combine(Toolchain.ProjectDirectory, now.path)), false);
        }

        private static void NewOutreachScene()
        {
            string full = Path.GetFullPath(Path.Combine(Toolchain.ProjectDirectory, OutreachTools.ScenePath));
            bool there = File.Exists(full);
            if (there && !EditorUtility.DisplayDialog("Outreach scene", OutreachTools.ScenePath + " is there already. Write it again?", "Write", "Cancel")) return;
            DateTime before = there ? File.GetLastWriteTimeUtc(full) : DateTime.MinValue;
            OutreachTools.MakeScene();
            // made when its file is new: the scene says nothing back, and the Console says why it could not be saved
            if (File.Exists(full) && File.GetLastWriteTimeUtc(full) > before)
                Said(Section.Scenes, "Written: " + OutreachTools.ScenePath + ". Open it and press Play: the camera turns round the event and plays one after another.", full, false);
            else Said(Section.Scenes, OutreachTools.ScenePath + " could not be written: the Console says why.", full, true);
        }
    }
}
