using System.Collections.Generic;
using RootView.Geometry;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The detector's geometry as a tree, as ROOT's browser and Geant4's scene tree show it: the
    /// world's daughters — the subsystems — and under each its volumes, as deep as the file goes.
    ///
    /// A subsystem can be hidden and shown, picked out (one click: it is highlighted in the scene
    /// and described in the Inspector) and gone to (two clicks). Any volume, however deep, shows
    /// what it is made of and how it is shaped. The search finds subsystems and volumes by name.
    ///
    /// The tree is read from the bundle as it is opened, one level at a time: a calorimeter's
    /// hundred thousand cells cost nothing until their parent is opened, and then only the first
    /// few hundred are listed.
    ///
    /// The ROOT Viewer's Geometry section (and the Inspector's) draws it: a <see cref="HostedPage"/>, not a
    /// window, whatever its name says.
    /// </summary>
    public sealed class GeometryWindow : HostedPage
    {
        private const int RowsPerLevel = 150;

        private Vector2 scroll, detailScroll, materialScroll;
        // the page behind Expand: 2 the changes, else the materials
        [SerializeField] private int tab;
        [SerializeField] private int materialSort = 3;
        private string selectedMaterial;
        // what stood in the way of the last file picked, or of the last changes loaded: said in amber, not as a
        // note, until the next try or until another file is shown; a path goes in the tooltip, not the line
        private string pickProblem, pickProblemTip, pickProblemShown, loadProblem, loadProblemTip, loadProblemShown;
        private string search = string.Empty;
        private readonly HashSet<string> open = new HashSet<string>();
        private string selectedPath;
        private int selectedVolume = -1, selectedNode = -1;
        // rebuilt after every reload: a style kept through one keeps what an older version made of it
        [System.NonSerialized] private GUIStyle row, rowSelected, faint;
        private double lastClick;
        private string lastClicked;

        public const int GeometryTab = 0, FieldsTab = 1, ScoredTab = 2, StyleTab = 3;
        /// <summary>The old Fields page (it was called Magnets): the Viewer's Field section.</summary>
        public const int MagnetsTab = FieldsTab;
        // The detail level set behind Expand: -1 until it is set, and a file then opens at its own.
        [SerializeField] private int visLevel = -1;
        // the level a detector opened with none set is drawn at: DetectorRenderer's own detail depth
        private const int NewDetectorLevel = 3;

        // These pages are now sections of the ROOT Viewer (RootWindow); these open them there.
        public static void ShowWindow() => ShowWindow(GeometryTab);

        /// <summary>Opens the ROOT Viewer on the section that holds what this old page showed (<see cref="GeometryTab"/>, <see cref="FieldsTab"/>, <see cref="ScoredTab"/>, <see cref="StyleTab"/>).</summary>
        public static void ShowWindow(int onTab)
        {
            RootWindow.Open(onTab == StyleTab ? RootWindow.Section.Style : onTab == FieldsTab ? RootWindow.Section.Field : onTab == ScoredTab ? RootWindow.Section.Maps : RootWindow.Section.Geometry);
        }

        private static DetectorRenderer Shown => DetectorImport.Shown;


        /// <summary>The window's content; <paramref name="hosted"/> inside the Viewer or the Inspector, where the lists get a height of their own.</summary>
        public void DrawContent(bool hosted) => DrawContent(hosted, false);

        /// <summary>
        /// As <see cref="DrawContent(bool)"/>; <paramref name="withFile"/>: the file's rows too when hosted (the
        /// ROOT Viewer's Geometry section). In a window's section, the everyday rows — the file, the parts —
        /// then, behind Expand, the rest: the detail level, reload and close, the materials and the changes.
        /// </summary>
        public void DrawContent(bool hosted, bool withFile)
        {
            if (row == null)
            {
                // a long name is cut at its own space, never written over what stands beside it
                row = new GUIStyle(EditorStyles.label) { richText = false, padding = new RectOffset(2, 2, 1, 1), clipping = TextClipping.Clip };
                rowSelected = new GUIStyle(row) { fontStyle = FontStyle.Bold };
                faint = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, fixedHeight = 0 };
            }
            DetectorRenderer renderer = Shown;
            // Two parts: the file, and what is in it. With no geometry, the section's bar says so and the
            // file's row is where one is opened.
            bool withFileBlock = !hosted || withFile;
            if (RootViewWindow.Everyday)
            {
                if (withFileBlock)
                {
                    PanelStyle.Header("File", "The geometry shown: a GDML file, or a ROOT file holding a TGeoManager. A file picked is opened at once; in an experiment's scene, it becomes the scene's own geometry file.", first: true);
                    FileRow(renderer);
                }
                if (renderer != null) PartsPage(renderer, renderer.Bundle, hosted, !withFileBlock);
            }
            if (RootViewWindow.More)
            {
                if (withFileBlock) FileSettings(renderer);
                if (renderer != null)
                {
                    if (withFileBlock) PanelStyle.Rule();
                    MaterialsAndChanges(renderer, renderer.Bundle, hosted);
                }
            }
        }

        // The file shown, or another to open — a recent one, or one browsed for — opened as soon as it is
        // picked; what is shown, in a line of figures; and what stands in the way of reading one.
        private void FileRow(DetectorRenderer shown)
        {
            string current = shown != null ? shown.Bundle.Source : null;
            if (shown != null && visLevel < 0) visLevel = shown.VisLevel;
            if (pickProblem != null && pickProblemShown != current) pickProblem = null;
            // read, not changed: the settings as kept (parsing the file at each pass of the window cost 0.15 to 0.3 ms)
            ToolchainSettings settings = ToolchainSettings.Shared;
            var paths = new List<string>();
            if (!string.IsNullOrEmpty(current)) paths.Add(current);
            foreach (string recent in settings.RecentGeometry)
                if (!string.IsNullOrEmpty(recent) && !paths.Contains(recent)) paths.Add(recent);
            // The popup shows the file shown; with none shown, "none", so that every file listed can be
            // picked (a popup takes no pick of the entry it shows).
            int first = string.IsNullOrEmpty(current) ? 1 : 0;
            var names = new List<GUIContent>();
            if (first == 1) names.Add(new GUIContent("none", "No geometry is shown: pick a file to open it."));
            foreach (string path in paths) names.Add(new GUIContent(System.IO.Path.GetFileName(path) + (path == current ? "  (shown)" : ""), path));
            names.Add(new GUIContent("Another file…", "Browse for a geometry file and open it."));
            string chosen = null;
            bool browsed = false;
            // the file across the row (its name is long more often than not), Open… at its right
            using (new EditorGUILayout.HorizontalScope())
            {
                int picked = EditorGUILayout.Popup(0, names.ToArray(), GUILayout.MinWidth(0));
                if (picked == names.Count - 1)
                {
                    chosen = Browse(current);
                    browsed = true;
                }
                else if (picked > 0) chosen = paths[picked - first];
                if (PanelStyle.RowButton("Open…", "Browse for a geometry file — a GDML file, or a ROOT file holding one — and open it."))
                {
                    chosen = Browse(current);
                    browsed = true;
                }
            }
            if (chosen != null || browsed)
            {
                if (chosen != null) Take(chosen, current);
                GUIUtility.ExitGUI(); // after a file panel or a file read, not on with the layout they interrupted
            }
            if (shown != null)
            {
                DetectorRenderer.Report report = shown.LastReport;
                int hidden = 0;
                foreach (DetectorRenderer.Subsystem part in shown.Subsystems)
                    if (part.Hidden) hidden++;
                PanelStyle.Note($"{shown.Subsystems.Count} parts" + (hidden > 0 ? $" ({hidden} hidden)" : "") + $" · {report.SolidsDrawn:N0} solids · {Count(report.Triangles)} triangles",
                    $"Drawn at detail level {report.VisLevel}: {report.Triangles:N0} triangles. Read with ROOT {shown.Bundle.RootVersion}.");
            }
            if (!Toolchain.BridgeIsBuilt)
                PanelStyle.Warning("The bridge to ROOT is not built: " + Where.BuildBridge + ".");
            if (pickProblem != null) PanelStyle.Warning(pickProblem, pickProblemTip);
        }

        // A count in a line of figures: "12,340", or "1.2 M" from a million on.
        private static string Count(long n) => n >= 1000000 ? $"{n / 1e6:0.#} M" : $"{n:N0}";

        // The file panel for a geometry, in the folder of the file shown, else of the last one opened. Null: none chosen.
        private static string Browse(string current)
        {
            List<string> recent = ToolchainSettings.Load().RecentGeometry;
            string near = !string.IsNullOrEmpty(current) ? current : recent.Count > 0 ? recent[0] : null;
            string start = !string.IsNullOrEmpty(near) && System.IO.File.Exists(near) ? System.IO.Path.GetDirectoryName(near) : string.Empty;
            string chosen = EditorUtility.OpenFilePanelWithFilters("Open detector geometry", start, new[] { "Detector geometry", "gdml,root", "All files", "*" });
            return string.IsNullOrEmpty(chosen) ? null : chosen;
        }

        // A file picked or browsed for, opened at once at the detail level set. In an experiment's scene it
        // becomes the scene's own geometry file, as a file dropped on the scene does: the file the scene reads
        // and the one shown never differ. Without the bridge, a plain scene's file waits (the row says why).
        private void Take(string path, string current)
        {
            pickProblem = pickProblemTip = null;
            pickProblemShown = current;
            if (!System.IO.File.Exists(path))
            {
                pickProblem = System.IO.Path.GetFileName(path) + " is no longer where it was.";
                pickProblemTip = "Looked for at " + path;
            }
            else if (System.IO.Path.GetExtension(path).ToLowerInvariant() == ".xml")
            {
                pickProblem = System.IO.Path.GetFileName(path) + " is a DD4hep compact file (.xml): it cannot be read.";
                pickProblemTip = "ROOT cannot open it without DD4hep. Convert it with DD4hep's own tools and open the TGeo (.root) or GDML export of it.";
            }
            else if (ExperimentScene.OfActiveScene() != null) FileDrop.Take(path, FileDrop.Role.Geometry);
            else if (Toolchain.BridgeIsBuilt) DetectorImport.OpenWithProgress(path, visLevel);
        }

        // Behind Expand: how the file is read — its level of detail, and reading it again at it — closing it,
        // and the way to where it is written out.
        private void FileSettings(DetectorRenderer shown)
        {
            int level = Mathf.Clamp(visLevel >= 1 ? visLevel : shown != null ? shown.VisLevel : NewDetectorLevel, 1, 8);
            int set = EditorGUILayout.IntSlider(new GUIContent("Detail level", "How many levels of the volume tree are drawn, as ROOT's SetVisLevel. Applied by Apply level, and to the next file opened here."), level, 1, 8);
            // kept only when moved: a slider showing a level it was never given would otherwise set it
            if (set != level) visLevel = set;
            using (new EditorGUILayout.HorizontalScope())
            {
                bool there = shown != null && System.IO.File.Exists(shown.Bundle.Source);
                bool levelChanged = shown != null && visLevel >= 1 && visLevel != shown.VisLevel;
                string readTip = shown == null ? "No geometry is open."
                    : !Toolchain.BridgeIsBuilt ? "The bridge to ROOT is not built: " + Where.BuildBridge + "."
                    : !there ? "Its file is no longer where it was: " + shown.Bundle.Source
                    : levelChanged ? "Read the file again at the level of detail set." : "Read the file again.";
                using (new EditorGUI.DisabledScope(!there || !Toolchain.BridgeIsBuilt))
                    if (GUILayout.Button(new GUIContent(levelChanged ? "Apply level" : "Reload", readTip), GUILayout.ExpandWidth(false)))
                    {
                        DetectorImport.OpenWithProgress(shown.Bundle.Source, visLevel);
                        GUIUtility.ExitGUI();
                    }
                GUILayout.FlexibleSpace();
                // writing the geometry out, with the changes or the changes alone, is the Writer's
                if (PanelStyle.RowButton("Writer…", "Write the geometry out through ROOT — GDML, a ROOT file or a ROOT macro — with the changes made here, or the changes alone: " + Where.WriterGeometry + "."))
                    WriterWindow.Open(WriterWindow.Section.Geometry);
                using (new EditorGUI.DisabledScope(shown == null))
                    if (PanelStyle.RowButton("Close", "Take the detector out of the scene."))
                    {
                        DetectorImport.Close();
                        GUIUtility.ExitGUI();
                    }
            }
        }

        // The fixed columns of a part's row, kept narrow enough for a docked window.
        private const float FieldMaxWidth = 64f, WhatWidth = 140f;
        // narrower in a narrow window: the parts' names keep the room
        private static float SystemWidth => PanelStyle.LineWidth < 340f ? 76f : 96f;

        // Every day: the parts — by system, with the systems' switches and the parts' names in the scene — the
        // list (each part shown or hidden, picked out, gone to, put in a system), the volumes the search finds,
        // and the volume picked, in three lines.

        // What the page draws besides its two lists, the parts and the materials, when both are shown: the
        // everyday rows with the Expand row, then the rows behind it.
        private const float BothListsBesides = 420f;

        // How tall a list of the page is: in the Viewer, in the room its section leaves it (the window, when it is
        // the one section open); once expanded, the parts and the materials share that room, each half of it.
        private static float ListHeight(float elsewhere, float besides) => RootViewWindow.ExpandedNow
            ? Mathf.Max(160f, RootViewWindow.ListRoom(2f * elsewhere, BothListsBesides) / 2f)
            : RootViewWindow.ListRoom(elsewhere, besides);
        private void PartsPage(DetectorRenderer renderer, DetectorBundle bundle, bool hosted, bool first)
        {
            // the header carries the search that narrows the list (and the materials, behind Expand)
            PanelStyle.Header("Parts", "The world's daughters, and under each what is placed in it. The search narrows the list shown, and the materials behind Expand.",
                () => search = GUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(60), GUILayout.MaxWidth(150)), first);
            string wanted = search.Trim();
            // One entry per system, as the rules group the parts (a sub-system under its system); Other
            // holds what no rule places, each with its system's button to put it in one.
            List<string> systemTabs = new List<string> { AllParts };
            foreach (string system in DetectorKinds.Tops)
                if (DetectorKinds.Count(renderer, system) > 0) systemTabs.Add(system);
            int shownTab = Mathf.Max(0, systemTabs.IndexOf(systemTab));
            var tabContents = new List<GUIContent>();
            foreach (string system in systemTabs)
                tabContents.Add(new GUIContent(system == AllParts ? $"All {renderer.Subsystems.Count}" : $"{system} {DetectorKinds.Count(renderer, system)}",
                    system == DetectorKinds.Other ? "Parts no rule places. Each row's system button puts it in one." : null));
            // a choice in one line, not one more row of segments over the list
            shownTab = EditorGUILayout.Popup(new GUIContent("System", "The parts listed: all of them, or those of one system."), shownTab, tabContents.ToArray());
            systemTab = systemTabs[shownTab];
            SystemSwitches(renderer, systemTab);

            if (chosenParts.Count > 1)
            {
                int count = chosenParts.Count;
                PanelStyle.Pills(new GUIContent("Chosen", "The parts chosen together: ⌘ (Ctrl) + click adds one, Shift + click a run of them."), new List<PanelStyle.Pill>
                {
                    PanelStyle.Pill.MenuButton($"Put the {count} in", "The system or sub-system the chosen parts belong to. The same as a right-click on one of them.",
                        () => SystemMenu(renderer, new List<int>(chosenParts)).ShowAsContext()),
                    PanelStyle.Pill.Switch("Choose none", "Let go of the parts chosen.", false, () => chosenParts.Clear()),
                });
            }

            var rows = new List<int>();
            float fieldWidth = 0; // the field column: as wide as its widest entry, none if no part here has a field
            for (int i = 0; i < renderer.Subsystems.Count; i++)
            {
                DetectorRenderer.Subsystem part = renderer.Subsystems[i];
                if (wanted.Length > 0 && part.Name.IndexOf(wanted, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (systemTab != AllParts && DetectorKinds.Top(DetectorKinds.SystemOf(renderer, i)) != systemTab) continue;
                rows.Add(i);
                string brief = DetectorKinds.FieldBrief(renderer, i, out _);
                // the field column only in a system's own list (on All it would be dashes beside every tracker)
                if (brief != null && systemTab != AllParts) fieldWidth = Mathf.Max(fieldWidth, Mathf.Min(FieldMaxWidth, faint.CalcSize(new GUIContent(brief)).x + 6f));
            }
            // titles over the columns of the rows below
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(38);
                GUILayout.Label("Part", PanelStyle.ColumnTitle, GUILayout.MinWidth(30));
                GUILayout.FlexibleSpace();
                if (fieldWidth > 0) GUILayout.Label("Field", PanelStyle.ColumnTitle, GUILayout.Width(fieldWidth));
                GUILayout.Label("System", PanelStyle.ColumnTitle, GUILayout.Width(SystemWidth));
                GUILayout.Space(14); // the scrollbar
            }
            // besides the list: the file's rows, the header, the system's rows, the volume picked, the Expand row
            scroll = hosted ? EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(ListHeight(380f, 270f))) : EditorGUILayout.BeginScrollView(scroll);
            foreach (int i in rows) SubsystemRow(renderer, bundle, i, renderer.Subsystems[i], fieldWidth);
            // fields the description defines that stand round no part: listed with the parts that have fields
            if (fieldWidth > 0 && wanted.Length == 0)
                foreach (Physics.MultipoleField m in DetectorKinds.FieldsWithoutPart(renderer))
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(38);
                        GUILayout.Label(new GUIContent("(no part)", "A field of the description whose region no part of the geometry stands round: " + m.Description), faint, GUILayout.MinWidth(30));
                        GUILayout.FlexibleSpace();
                        GUILayout.Label(new GUIContent(m.Brief, m.Brief + "\n\n" + m.Description), faint, GUILayout.Width(fieldWidth));
                        GUILayout.Space(SystemWidth + 4); // under the field column, beside where the system button would be
                    }
            if (rows.Count == 0) PanelStyle.Note(wanted.Length > 0 ? "No part of this system matches the search." : "No part here.");
            if (wanted.Length >= 3) Matches(bundle, wanted);
            EditorGUILayout.EndScrollView();
            // a click in the list that no row took lets go of the parts chosen, and of the one picked out
            Rect list = GUILayoutUtility.GetLastRect();
            UnityEngine.Event pressed = UnityEngine.Event.current;
            if (pressed.type == EventType.MouseDown && pressed.button == 0 && list.Contains(pressed.mousePosition) && (chosenParts.Count > 0 || renderer.Highlighted >= 0))
            {
                chosenParts.Clear();
                DetectorLabels.LetGo();
                pressed.Use();
                Repaint();
            }

            Picked(bundle);
        }

        // Behind Expand: every material of the geometry, or the changes made to it.
        private void MaterialsAndChanges(DetectorRenderer renderer, DetectorBundle bundle, bool hosted)
        {
            GeometryEdits edits = GeometryEdits.For(bundle.Source);
            int changes = edits.Materials.Count + edits.Remove.Count + edits.Moves.Count + edits.Turns.Count;
            int page = tab == 2 ? 1 : 0;
            int now = PanelStyle.Segmented(page, new[]
            {
                new GUIContent("Materials", "Every material of the geometry, as ROOT holds it."),
                new GUIContent(changes == 0 ? "Changes" : $"Changes ({changes})", "What has been changed here, kept beside the geometry's file."),
            });
            if (now != page)
            {
                // the other page is drawn from its own layout pass
                tab = now + 1;
                GUIUtility.ExitGUI();
            }
            if (page == 0) Materials(bundle, edits, search.Trim(), hosted);
            else Changes(renderer, bundle, edits);
        }

        // One of the world's daughters: shown or hidden, picked out by a click, gone to by two.
        private void SubsystemRow(DetectorRenderer renderer, DetectorBundle bundle, int index, DetectorRenderer.Subsystem part, float fieldWidth)
        {
            string path = index.ToString();
            BundleVolume volume = bundle.Volumes[part.Volume];
            bool isOpen = open.Contains(path);
            using (var line = new EditorGUILayout.HorizontalScope())
            {
                // a part chosen with others: the list's selected row, under the row's own words
                if (UnityEngine.Event.current.type == EventType.Repaint && chosenParts.Count > 1 && chosenParts.Contains(index))
                    EditorGUI.DrawRect(line.rect, PanelStyle.SelectedRow);
                bool visible = GUILayout.Toggle(!part.Hidden, new GUIContent(string.Empty, "Shown in the scene"), GUILayout.Width(16));
                if (visible == part.Hidden)
                {
                    renderer.SetSubsystemVisible(index, visible);
                    SceneView.RepaintAll();
                }
                bool nowOpen = volume.NodeCount > 0 ? GUILayout.Toggle(isOpen, GUIContent.none, EditorStyles.foldout, GUILayout.Width(14)) : isOpen;
                // without daughters, the arrow's room as the arrow takes it (its margins too): every row as tall
                if (volume.NodeCount == 0) GUILayoutUtility.GetRect(GUIContent.none, EditorStyles.foldout, GUILayout.Width(14));
                if (nowOpen != isOpen)
                {
                    if (nowOpen) open.Add(path);
                    else open.Remove(path);
                }
                bool picked = renderer.Highlighted == index;
                using (new EditorGUI.DisabledScope(part.Hidden))
                    if (GUILayout.Button(new GUIContent(part.Name, part.Name + (part.Solids > 0 ? $" — {part.Solids:N0} solid" + (part.Solids == 1 ? "" : "s") : " — nothing drawn") + "\n\nClick: pick it out in the scene. Twice: go to it. ⌘ (Ctrl) + click adds it to those chosen, Shift + click a run of them."), picked || chosenParts.Contains(index) ? rowSelected : row, GUILayout.MinWidth(40)))
                    {
                        UnityEngine.Event click = UnityEngine.Event.current;
                        if (click.shift && anchorPart >= 0)
                        {
                            for (int k = Mathf.Min(anchorPart, index); k <= Mathf.Max(anchorPart, index); k++) chosenParts.Add(k);
                        }
                        else if (click.command || click.control)
                        {
                            if (!chosenParts.Remove(index)) chosenParts.Add(index);
                            anchorPart = index;
                        }
                        else
                        {
                            chosenParts.Clear();
                            chosenParts.Add(index);
                            anchorPart = index;
                        }
                        bool twice = lastClicked == path && EditorApplication.timeSinceStartup - lastClick < 0.4;
                        lastClicked = path;
                        lastClick = EditorApplication.timeSinceStartup;
                        Select(path, part.Volume, -1);
                        if (!part.Hidden)
                        {
                            DetectorLabels.Pick(renderer, index, -1);
                            if (twice && SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Frame(renderer.WorldBoundsOf(index), false);
                            SceneView.RepaintAll();
                        }
                    }
                GUILayout.FlexibleSpace();
                if (fieldWidth > 0)
                {
                    string brief = DetectorKinds.FieldBrief(renderer, index, out string whose);
                    string fieldTip = brief == null ? "No field attached: the description gives this part none at this setting, and the map is not strongest here."
                        : string.IsNullOrEmpty(whose) ? brief : brief + "\n\n" + whose; // the brief in full too: the column cuts it
                    PanelStyle.Status(brief ?? "—", brief == null ? PanelStyle.Grey : GUI.contentColor, fieldTip, GUILayout.Width(fieldWidth));
                }
                // The system it is in, as a button: choosing another puts it there (one line of the user's file)
                string system = DetectorKinds.SystemOf(renderer, index);
                string sub = system.Contains("/") && system.StartsWith(systemTab + "/") ? system.Substring(systemTab.Length + 1) : system;
                if (GUILayout.Button(new GUIContent(sub, system + "\n\nThe system this part is in. Click to put it in another."), EditorStyles.miniPullDown, GUILayout.Width(SystemWidth)))
                {
                    if (chosenParts.Count > 1 && chosenParts.Contains(index)) SystemMenu(renderer, new List<int>(chosenParts)).ShowAsContext();
                    else SystemMenu(renderer, part.Name, index).ShowAsContext();
                }
            }
            // Right-click: the system the part belongs to, chosen by hand (one line of the user's file)
            // — for every part chosen, if this is one of several.
            Rect whole = GUILayoutUtility.GetLastRect();
            UnityEngine.Event e = UnityEngine.Event.current;
            if (e.type == EventType.ContextClick && whole.Contains(e.mousePosition))
            {
                if (chosenParts.Count > 1 && chosenParts.Contains(index)) SystemMenu(renderer, new List<int>(chosenParts)).ShowAsContext();
                else SystemMenu(renderer, part.Name, index).ShowAsContext();
                e.Use();
            }
            if (isOpen) Daughters(bundle, part.Volume, path, 1);
        }

        // The system whose parts are listed (by name: the rules decide which there are); All: every part.
        private const string AllParts = "";
        [SerializeField] private string systemTab = AllParts;

        // Whether the parts of the system listed are drawn: the systems' switches, for that system alone; and
        // whether the parts' names are written on them in the scene.
        private static void SystemSwitches(DetectorRenderer renderer, string system)
        {
            var pills = new List<PanelStyle.Pill>();
            if (system == AllParts)
            {
                // two plain actions, not a switch whose state has to be guessed
                pills.Add(PanelStyle.Pill.Switch("Show all", "Draw every part.", false, () => { DetectorKinds.ShowEvery(); renderer.ShowAllSubsystems(); DetectorKinds.Apply(renderer); SceneView.RepaintAll(); }));
                pills.Add(PanelStyle.Pill.Switch("Hide all", "Draw no part of the detector. The Geometry bar's eye brings back the systems that were drawn.", false, () => { DetectorKinds.HideAll(renderer); SceneView.RepaintAll(); }));
            }
            else
            {
                pills.Add(PanelStyle.Pill.Switch("Shown", DetectorKinds.IsShown(system) ? $"The {system} are drawn. Click to hide them." : $"The {system} are hidden. Click to draw them.", DetectorKinds.IsShown(system), () => DetectorKinds.Toggle(renderer, system)));
                pills.Add(PanelStyle.Pill.Switch("Only these", $"Draw the {system} alone; every other system hidden.", false, () =>
                {
                    DetectorKinds.ShowOnly(renderer, system);
                    SceneView.RepaintAll();
                }));
            }
            pills.Add(PanelStyle.Pill.Switch("Labels", "The name of each part of the detector written on it: faint, solid for the part under the pointer.", DetectorLabels.Enabled, () => { DetectorLabels.Enabled = !DetectorLabels.Enabled; SceneView.RepaintAll(); }));
            if (DetectorKinds.Problem != null) PanelStyle.Warning(DetectorKinds.Problem);
            PanelStyle.Pills(new GUIContent("Show"), pills);
        }

        // The parts chosen in the tree (⌘/Ctrl + click, Shift + click): what a right-click acts on.
        private readonly HashSet<int> chosenParts = new HashSet<int>();
        private int anchorPart = -1;

        /// <summary>
        /// The menu that puts a part in a system: every system and sub-system there is, a new one by
        /// name, or back to what the rules say. What is chosen is one line of the user's systems file.
        /// </summary>
        public static GenericMenu SystemMenu(DetectorRenderer renderer, string partName, int index) => SystemMenu(renderer, new List<int> { index });

        /// <summary>The same for several parts at once: what is chosen is chosen for each.</summary>
        public static GenericMenu SystemMenu(DetectorRenderer renderer, IReadOnlyList<int> parts)
        {
            var menu = new GenericMenu();
            var names = new List<string>();
            foreach (int index in parts)
                if (index >= 0 && index < renderer.Subsystems.Count) names.Add(renderer.Subsystems[index].Name);
            if (names.Count == 0) return menu;
            bool one = names.Count == 1;
            string now = one ? DetectorKinds.SystemOf(renderer, parts[0]) : null;
            bool anyByHand = false;
            foreach (string name in names) anyByHand |= DetectorKinds.ChosenFor(name) != null;
            menu.AddDisabledItem(new GUIContent(one ? names[0] + ":  " + now + (anyByHand ? "  (placed by hand)" : "  (by the rules)") : names.Count + " parts selected"));
            menu.AddSeparator(string.Empty);
            var those = new HashSet<int>(parts);
            menu.AddItem(new GUIContent(one ? "Show only this part" : "Show only these parts"), false, () =>
            {
                for (int i = 0; i < renderer.Subsystems.Count; i++) renderer.SetSubsystemVisible(i, those.Contains(i));
                SceneView.RepaintAll();
            });
            menu.AddItem(new GUIContent("Show every part"), false, () =>
            {
                DetectorKinds.ShowEvery();
                renderer.ShowAllSubsystems();
                SceneView.RepaintAll();
            });
            menu.AddSeparator(string.Empty);
            void Place(string system)
            {
                foreach (string name in names) DetectorKinds.Choose(name, system);
                DetectorKinds.Apply(renderer);
                SceneView.RepaintAll();
            }
            foreach (string system in DetectorKinds.Groups)
            {
                string mine = system;
                // A sub-system is listed under its system; the system itself as "(itself)" beside its sub-systems.
                bool hasSubs = false;
                foreach (string other in DetectorKinds.Groups) hasSubs |= other != system && DetectorKinds.Top(other) == system;
                string label = hasSubs ? system + "/(" + system + " itself)" : system;
                menu.AddItem(new GUIContent("Put in/" + label), now == system, () => Place(mine));
            }
            menu.AddSeparator("Put in/");
            menu.AddItem(new GUIContent("Put in/A new system or sub-system…"), false, () => NameSystemWindow.Ask(one ? names[0] : names.Count + " parts", now, Place));
            if (anyByHand) menu.AddItem(new GUIContent("Back to what the rules say"), false, () => Place(null));
            else menu.AddDisabledItem(new GUIContent("Back to what the rules say"));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Open my systems file"), false, () =>
            {
                if (!System.IO.File.Exists(DetectorKinds.UserPath)) DetectorKinds.Choose(names[0], DetectorKinds.ChosenFor(names[0])); // makes the file
                EditorUtility.OpenWithDefaultApp(DetectorKinds.UserPath);
            });
            return menu;
        }

        // The volumes placed in a volume, each a row that opens onto its own.
        private void Daughters(DetectorBundle bundle, int volumeIndex, string path, int depth)
        {
            BundleVolume volume = bundle.Volumes[volumeIndex];
            int listed = Mathf.Min((int)volume.NodeCount, RowsPerLevel);
            for (int k = 0; k < listed; k++)
            {
                int nodeIndex = (int)volume.FirstNode + k;
                BundleNode node = bundle.Nodes[nodeIndex];
                BundleVolume daughter = bundle.Volumes[node.Volume];
                string here = path + "/" + k;
                bool isOpen = open.Contains(here);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(20 + 14 * depth);
                    if (daughter.NodeCount > 0)
                    {
                        bool nowOpen = GUILayout.Toggle(isOpen, GUIContent.none, EditorStyles.foldout, GUILayout.Width(14));
                        if (nowOpen != isOpen)
                        {
                            if (nowOpen) open.Add(here);
                            else open.Remove(here);
                        }
                    }
                    else GUILayoutUtility.GetRect(GUIContent.none, EditorStyles.foldout, GUILayout.Width(14)); // the arrow's room: every row as tall
                    Swatch(daughter.Rgba);
                    string nodeName = bundle.Name(node.Name);
                    if (GUILayout.Button(new GUIContent(nodeName, nodeName), selectedPath == here ? rowSelected : row, GUILayout.MinWidth(40))) Select(here, (int)node.Volume, nodeIndex);
                    GUILayout.FlexibleSpace();
                    string what = What(bundle, daughter);
                    GUILayout.Label(new GUIContent(what, what), faint, GUILayout.MinWidth(0), GUILayout.MaxWidth(WhatWidth));
                }
                if (isOpen) Daughters(bundle, (int)node.Volume, here, depth + 1);
            }
            if (volume.NodeCount > listed)
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(38 + 14 * depth);
                    PanelStyle.InlineNote($"… and {volume.NodeCount - listed:N0} more of the {volume.NodeCount:N0} placed here", GUILayout.MinWidth(0));
                }
        }

        // Volumes anywhere in the file whose name has the searched text.
        private void Matches(DetectorBundle bundle, string wanted)
        {
            int found = 0;
            var lines = new List<int>();
            for (int v = 0; v < bundle.Volumes.Length; v++)
            {
                if (bundle.Name(bundle.Volumes[v].Name).IndexOf(wanted, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                found++;
                if (lines.Count < 60) lines.Add(v);
            }
            if (found == 0)
            {
                PanelStyle.Note($"No volume is named like '{wanted}'.");
                return;
            }
            PanelStyle.Group($"Volumes named like '{wanted}': {found:N0}" + (found > lines.Count ? $" (the first {lines.Count})" : ""), "Volumes anywhere in the file, however deep. Click one to see what it is.");
            foreach (int v in lines)
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(20);
                    Swatch(bundle.Volumes[v].Rgba);
                    string key = "volume:" + v;
                    string volumeName = bundle.Name(bundle.Volumes[v].Name);
                    if (GUILayout.Button(new GUIContent(volumeName, volumeName), selectedPath == key ? rowSelected : row, GUILayout.MinWidth(40))) Select(key, v, -1);
                    GUILayout.FlexibleSpace();
                    string what = What(bundle, bundle.Volumes[v]);
                    GUILayout.Label(new GUIContent(what, what), faint, GUILayout.MinWidth(0), GUILayout.MaxWidth(WhatWidth));
                }
        }

        private void Select(string path, int volume, int node)
        {
            selectedPath = path;
            selectedVolume = volume;
            selectedNode = node;
        }

        // Every material of the geometry, as ROOT holds it: what it is made of, how dense, how
        // many volumes are of it. A click shows the rest; the headings sort.
        private void Materials(DetectorBundle bundle, GeometryEdits edits, string wanted, bool hosted)
        {
            List<MaterialInfo> all = edits.MaterialList(bundle.Source, out string problem);
            if (problem != null)
            {
                PanelStyle.Warning(problem);
                return;
            }
            // narrow enough for a docked window: the name is cut (in full in its tooltip), the composition takes what is left
            string[] headings = { "Material", "g/cm³", "X₀ cm", "Volumes", "Made of" };
            string[] headingTips = { "Sort by name.", "Density. Sort by it, densest first.", "Radiation length. Sort by it, shortest first.", "How many volumes are of it. Sort by it, most first.", "What it is made of, by mass." };
            float room = EditorGUIUtility.currentViewWidth - 46f; // the page's padding and the list's scrollbar
            float[] widths = { Mathf.Clamp(room - 160f - 50f, 60f, 110f), 52, 56, 52, 0 };
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                for (int c = 0; c < headings.Length; c++)
                {
                    bool pressed = widths[c] > 0
                        ? GUILayout.Button(new GUIContent(headings[c] + (materialSort == c ? " ▼" : ""), headingTips[c]), EditorStyles.toolbarButton, GUILayout.Width(widths[c]))
                        : GUILayout.Button(new GUIContent(headings[c], headingTips[c]), EditorStyles.toolbarButton, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                    if (pressed && c < 4) materialSort = c;
                }
            var shown = new List<MaterialInfo>();
            int unused = 0;
            foreach (MaterialInfo one in all)
            {
                if (one.Volumes == 0) unused++;
                if (wanted.Length == 0 || one.Name.IndexOf(wanted, System.StringComparison.OrdinalIgnoreCase) >= 0 || one.Composition.IndexOf(wanted, System.StringComparison.OrdinalIgnoreCase) >= 0) shown.Add(one);
            }
            int by = materialSort;
            shown.Sort((a, b) => by == 0 ? string.CompareOrdinal(a.Name, b.Name) : by == 1 ? b.Density.CompareTo(a.Density) : by == 2 ? a.RadiationLengthCm.CompareTo(b.RadiationLengthCm) : b.Volumes != a.Volumes ? b.Volumes.CompareTo(a.Volumes) : string.CompareOrdinal(a.Name, b.Name));
            materialScroll = hosted ? EditorGUILayout.BeginScrollView(materialScroll, GUILayout.Height(ListHeight(320f, BothListsBesides))) : EditorGUILayout.BeginScrollView(materialScroll);
            foreach (MaterialInfo one in shown)
            {
                Rect line = EditorGUILayout.GetControlRect(false, 17f);
                if (selectedMaterial == one.Name) EditorGUI.DrawRect(line, PanelStyle.SelectedRow);
                // a material no volume is of matters less: grey
                Color was = GUI.contentColor;
                if (one.Volumes == 0) GUI.contentColor = PanelStyle.Grey;
                float x = line.x;
                string[] cells = { one.Name, one.Density.ToString("G4"), one.RadiationLengthCm.ToString("G4"), one.Volumes.ToString(), one.Composition };
                for (int c = 0; c < cells.Length; c++)
                {
                    float width = widths[c] > 0 ? widths[c] : Mathf.Max(40f, line.xMax - x);
                    bool text = c == 0 || c == 4;
                    GUI.Label(new Rect(x + 2, line.y, width - 4, line.height), text ? new GUIContent(cells[c], cells[c]) : new GUIContent(cells[c]), text ? PanelStyle.Clipped : faint);
                    x += width;
                }
                GUI.contentColor = was;
                if (Event.current.type == EventType.MouseDown && line.Contains(Event.current.mousePosition))
                {
                    selectedMaterial = selectedMaterial == one.Name ? null : one.Name;
                    Event.current.Use();
                    Repaint();
                }
            }
            EditorGUILayout.EndScrollView();
            PanelStyle.Note($"{all.Count} materials, {all.Count - unused} used by a volume" + (wanted.Length > 0 ? $"; {shown.Count} match '{wanted}'" : "") + ".",
                "Asked of ROOT. Lengths in cm. A grey row is a material no volume is of. Click a row to see the rest of it.");

            MaterialInfo picked = all.Find(m => m.Name == selectedMaterial);
            if (picked == null) return;
            PanelStyle.Group(picked.Name, "The material picked in the list above.");
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll, GUILayout.Height(132));
            PanelStyle.ValueRow("Density, state", $"{picked.Density:G5} g/cm³, {picked.State}" + (picked.TemperatureK > 0 ? $", {picked.TemperatureK:G4} K" : ""));
            PanelStyle.ValueRow("Effective Z, A", $"{picked.Z:G4}, {picked.A:G4}");
            PanelStyle.ValueRow("X₀", $"{picked.RadiationLengthCm:G4} cm ({picked.RadiationLengthCm * picked.Density:G4} g/cm²)", "Radiation length.");
            PanelStyle.ValueRow("λ", $"{picked.InteractionLengthCm:G4} cm", "Nuclear interaction length.");
            var elements = new List<string>();
            foreach ((string element, double z, double a, double fraction) in picked.Elements) elements.Add($"{element} (Z {z:G3}, A {a:G5}) {100 * fraction:0.###} %");
            PanelStyle.Note("Made of, by mass: " + string.Join(";  ", elements));
            // The volumes made of it, from what is loaded.
            var of = new List<string>();
            int more = 0;
            foreach (BundleVolume volume in bundle.Volumes)
            {
                if (volume.Material < 0 || volume.Material >= bundle.Materials.Length || bundle.Name(bundle.Materials[volume.Material].Name) != picked.Name) continue;
                if (of.Count < 30) of.Add(bundle.Name(volume.Name));
                else more++;
            }
            PanelStyle.Note($"Volumes ({picked.Volumes}): " + (of.Count == 0 ? "none" : string.Join(", ", of) + (more > 0 ? $", … and {more} more" : "")));
            EditorGUILayout.EndScrollView();
        }

        // What has been changed, and keeping it: the changes are a file of their own.
        private void Changes(DetectorRenderer renderer, DetectorBundle bundle, GeometryEdits edits)
        {
            PanelStyle.Note("The geometry's own file is never changed.", "What is changed here is kept beside it, as a small file of its own, and goes into the geometry written from " + Where.WriterGeometry + ": a GDML file for Geant4, a ROOT file.");
            PanelStyle.Group("Materials", "Volumes given another of the geometry's materials.");
            PickedMaterial(bundle, edits);
            if (edits.Materials.Count == 0) PanelStyle.Note("None changed.", "Pick a volume in the list above, and choose another material for it here.");
            string revert = null;
            foreach (KeyValuePair<string, string> change in edits.Materials)
                using (new EditorGUILayout.HorizontalScope())
                {
                    string said = $"{change.Key}  →  {change.Value}";
                    GUILayout.Label(new GUIContent(said, said), PanelStyle.Clipped, GUILayout.MinWidth(0));
                    GUILayout.FlexibleSpace();
                    if (PanelStyle.RowButton("Revert", "As in the file again.")) revert = change.Key;
                }
            if (revert != null)
            {
                edits.Materials.Remove(revert);
                edits.Keep(bundle.Source);
            }
            PanelStyle.Group("Moved and turned", "Parts moved or turned from where the file puts them.");
            if (edits.Moves.Count == 0 && edits.Turns.Count == 0) PanelStyle.Note("Nothing moved or turned.", "Select a part (click it, or in the Hierarchy) and use the move or rotate tool.");
            string back = null;
            foreach (KeyValuePair<string, double[]> move in edits.Moves)
                using (new EditorGUILayout.HorizontalScope())
                {
                    string said = $"{move.Key}  moved by ({move.Value[0]:F2}, {move.Value[1]:F2}, {move.Value[2]:F2}) cm";
                    GUILayout.Label(new GUIContent(said, said), PanelStyle.Clipped, GUILayout.MinWidth(0));
                    GUILayout.FlexibleSpace();
                    if (PanelStyle.RowButton("Revert", "Back where the file puts it.")) back = move.Key;
                }
            foreach (KeyValuePair<string, double[]> turn in edits.Turns)
                using (new EditorGUILayout.HorizontalScope())
                {
                    Vector3 angles = DetectorFrame.Rotation(RootView.Physics.Rotation3.FromArray(turn.Value)).eulerAngles;
                    string said = $"{turn.Key}  turned ({angles.x:F1}°, {angles.y:F1}°, {angles.z:F1}°)";
                    GUILayout.Label(new GUIContent(said, said), PanelStyle.Clipped, GUILayout.MinWidth(0));
                    GUILayout.FlexibleSpace();
                    if (PanelStyle.RowButton("Revert", "Back where the file puts it.")) back = turn.Key;
                }
            if (back != null)
                for (int i = 0; i < renderer.Subsystems.Count; i++)
                    if (renderer.Subsystems[i].Name == back)
                    {
                        renderer.SetSubsystemTurned(i, RootView.Physics.Rotation3.Identity, false);
                        renderer.SetSubsystemMoved(i, RootView.Physics.Vec3.Zero);
                    }
            // two buttons sharing the row's width: they fit a docked window (the changes written as a file of
            // their own are the Writer's, with the geometry)
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Load…", "Replace the changes with those in a file."), GUILayout.MinWidth(0)))
                {
                    string path = EditorUtility.OpenFilePanel("Load changes for this geometry", Toolchain.VarDirectory, "json");
                    loadProblem = loadProblemTip = null;
                    loadProblemShown = bundle.Source;
                    if (!string.IsNullOrEmpty(path) && !GeometryEdits.Import(bundle.Source, path))
                    {
                        loadProblem = "That file holds no changes that could be read.";
                        loadProblemTip = path;
                    }
                    GUIUtility.ExitGUI(); // after a file panel, not on with the layout it interrupted
                }
                using (new EditorGUI.DisabledScope(edits.IsEmpty))
                    if (GUILayout.Button(new GUIContent("Revert all", "The geometry as in its file."), GUILayout.MinWidth(0)))
                    {
                        edits.Materials.Clear();
                        edits.Remove.Clear();
                        for (int i = 0; i < renderer.Subsystems.Count; i++)
                        {
                            if (!renderer.Subsystems[i].Turned.IsIdentity) renderer.SetSubsystemTurned(i, RootView.Physics.Rotation3.Identity, false);
                            if (renderer.Subsystems[i].Moved.SqrMagnitude > 0) renderer.SetSubsystemMoved(i, RootView.Physics.Vec3.Zero, false);
                        }
                        edits.Moves.Clear();
                        edits.Turns.Clear();
                        edits.Keep(bundle.Source);
                    }
            }
            if (loadProblem != null && loadProblemShown == bundle.Source) PanelStyle.Warning(loadProblem, loadProblemTip);
            string kept = GeometryEdits.PathFor(bundle.Source);
            PanelStyle.Note("Kept in " + System.IO.Path.GetFileName(kept), "At " + kept);
        }

        // The volume picked in the list, given another of the geometry's materials: every volume of its name
        // (a change kept apart from the file, and in the geometry written out).
        private void PickedMaterial(DetectorBundle bundle, GeometryEdits edits)
        {
            if (selectedVolume < 0 || selectedVolume >= bundle.Volumes.Length) return;
            BundleVolume volume = bundle.Volumes[selectedVolume];
            if (volume.Material < 0 || volume.Material >= bundle.Materials.Length) return;
            string name = bundle.Name(volume.Name);
            List<MaterialInfo> all = edits.MaterialList(bundle.Source, out string problem);
            if (all.Count > 0)
                using (new EditorGUILayout.HorizontalScope())
                {
                    edits.Materials.TryGetValue(name, out string given);
                    var names = new List<string> { "as in the file: " + bundle.Name(bundle.Materials[volume.Material].Name) };
                    foreach (MaterialInfo one in all) names.Add(one.Name);
                    int at = given != null ? Mathf.Max(0, names.IndexOf(given)) : 0;
                    int chosen = EditorGUILayout.Popup(new GUIContent(name, "The volume picked in the list above. Give every volume of this name another of the geometry's materials. The file is not touched: the change is kept beside it and goes into the geometry written from " + Where.WriterGeometry + "."), at, names.ToArray());
                    if (chosen != at)
                    {
                        if (chosen == 0) edits.Materials.Remove(name);
                        else edits.Materials[name] = names[chosen];
                        edits.Keep(bundle.Source);
                    }
                }
            else if (problem != null) PanelStyle.Warning(problem);
        }

        private static string What(DetectorBundle bundle, BundleVolume volume)
        {
            string shape = volume.Shape >= 0 && volume.Shape < bundle.Shapes.Length ? bundle.Name(bundle.Shapes[volume.Shape].ClassName).Replace("TGeo", string.Empty) : "assembly";
            string material = volume.Material >= 0 && volume.Material < bundle.Materials.Length ? bundle.Name(bundle.Materials[volume.Material].Name) : string.Empty;
            return material.Length > 0 ? $"{shape} · {material}" : shape;
        }

        private static Color ColourOf(uint rgba) =>
            new Color32((byte)(rgba & 0xFF), (byte)((rgba >> 8) & 0xFF), (byte)((rgba >> 16) & 0xFF), (byte)((rgba >> 24) & 0xFF));

        private static void Swatch(uint rgba)
        {
            Rect area = GUILayoutUtility.GetRect(10, 10, GUILayout.Width(10), GUILayout.Height(10));
            area.y += 4;
            Color colour = ColourOf(rgba);
            EditorGUI.DrawRect(area, new Color(colour.r, colour.g, colour.b, 1f));
        }

        // What the picked volume is, in three lines: its solid, what it is made of, where it is placed and what
        // is placed in it. One value to a line, cut at its edge and whole in its tooltip: the window is narrow.
        // (Its material is changed behind Expand, on the Changes page.)
        private void Picked(DetectorBundle bundle)
        {
            if (selectedVolume < 0 || selectedVolume >= bundle.Volumes.Length) return;
            BundleVolume volume = bundle.Volumes[selectedVolume];
            string name = bundle.Name(volume.Name);
            Color colour = ColourOf(volume.Rgba);
            PanelStyle.Group(name, "The volume picked in the list above: its solid, what it is made of, where it is placed. Its colour: opacity " + colour.a.ToString("F2") + (volume.RootColor != 0 ? $", ROOT colour {volume.RootColor}" : "") + ".");
            if (volume.Shape >= 0 && volume.Shape < bundle.Shapes.Length)
            {
                BundleShape shape = bundle.Shapes[volume.Shape];
                string solid = $"{bundle.Name(shape.ClassName)}  “{bundle.Name(shape.Name)}”, {shape.MaxX - shape.MinX:G4} × {shape.MaxY - shape.MinY:G4} × {shape.MaxZ - shape.MinZ:G4} cm";
                PanelStyle.ValueRow("Solid", solid, solid + $", {shape.IndexCount / 3:N0} triangles: its box, and the triangles it is drawn with.");
            }
            else PanelStyle.ValueRow("Solid", "none: an assembly", "An assembly: a grouping of what is placed in it.");
            if (volume.Material >= 0 && volume.Material < bundle.Materials.Length)
            {
                BundleMaterial material = bundle.Materials[volume.Material];
                GeometryEdits.For(bundle.Source).Materials.TryGetValue(name, out string given);
                string made = $"{bundle.Name(material.Name)}: {material.Density:G4} g/cm³, X₀ {material.RadiationLength:G4} cm, λ {material.InteractionLength:G4} cm" + (given != null ? $"; changed to {given}" : "");
                PanelStyle.ValueRow("Material", made, made + $". Z {material.Z:G4}, A {material.A:G4}. X₀ is its radiation length, λ its nuclear interaction length.");
            }
            string holds = volume.NodeCount == 0 ? "nothing placed in it" : $"{volume.NodeCount:N0} placed in it";
            if (selectedNode >= 0 && selectedNode < bundle.Nodes.Length)
            {
                BundleNode node = bundle.Nodes[selectedNode];
                string placed = $"{bundle.Name(node.Name)}, copy {node.CopyNumber}, at ({node.Tx:G5}, {node.Ty:G5}, {node.Tz:G5}) cm; {holds}";
                PanelStyle.ValueRow("Placed as", placed, placed + ". Where it is in its mother volume, and what is placed in it.");
            }
            else PanelStyle.ValueRow("Holds", holds);
        }

        // The Scene view's camera: held to orbiting the detector or Unity's own, about which axis, and
        // which of the detector's cameras it looks through. (The same as the overlay's Orbit line and
        // the Scene view toolbar's camera menu.)
        public static void CameraRow(string label = "Camera")
        {
            bool orbit = OrbitCamera.Locked;
            int axis = OrbitCamera.Axis;
            SceneView view = SceneView.lastActiveSceneView;
            string looking = ExtraViews.Showing(view);
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Orbit", "While something of the detector or its event is selected, hold the Scene view's camera to orbiting it: a drag turns the view round it (the left button with any tool, the right too) and Alt (Option) + drag slides it. It goes round what is selected: the detector (round the interaction point of the event shown, else its origin), a part, or the level picked in it (each click on the part goes one level deeper); or a tower piece or a jet cone picked in the Scene view (round its middle). A double click flies to what is under the pointer. Nothing selected, or off: Unity's own camera.",
                    orbit, () => { OrbitCamera.Locked = !orbit; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Free", "Orbit freely about the point it goes round.", orbit && axis < 0, () => { OrbitCamera.Axis = -1; SceneView.RepaintAll(); }, orbit),
            };
            for (int a = 0; a < 3; a++)
            {
                int mine = a;
                pills.Add(PanelStyle.Pill.Switch("XYZ".Substring(a, 1), $"Orbit about the detector's {"xyz"[a]} axis only, through the point it goes round.", orbit && axis == mine, () => { OrbitCamera.Axis = axis == mine ? -1 : mine; SceneView.RepaintAll(); }, orbit));
            }
            pills.Add(PanelStyle.Pill.Switch("Centre", "Look at the point the orbit goes round again: " + OrbitCamera.CentreName + ".", false, () => OrbitCamera.CentreOnInteractionPoint(SceneView.lastActiveSceneView))); // a button: never lit
            pills.Add(PanelStyle.Pill.MenuButton("View: " + looking, "Look through one of the detector's cameras (End, Side, Top, far forward and backward, each cutting its own half away), or back to the view as it was (Main).", ()
                => ExtraViews.CamerasMenu(SceneView.lastActiveSceneView).ShowAsContext()));
            PanelStyle.Pills(new GUIContent(label, "The Scene view's camera: orbiting the detector or Unity's own, and which of the detector's cameras it looks through."), pills);
            if (orbit && !OrbitCamera.Orbiting) PanelStyle.Note("Select the detector, a part of it, or a tower piece or a jet cone of its event to orbit it; until then the camera is Unity's own.");
            else if (orbit) PanelStyle.Note("Turning round " + OrbitCamera.CentreName + (axis < 0 ? ", freely" : ", about " + "xyz"[axis]) + ". A drag turns the view; Alt (Option) + drag slides it.");
        }

        /// <summary>The parts chosen in the Geometry section's list let go (a click on nothing in the Scene view).</summary>
        public static void ChooseNone()
        {
            foreach (GeometryWindow window in Resources.FindObjectsOfTypeAll<GeometryWindow>())
                if (window != null && window.chosenParts.Count > 0)
                {
                    window.chosenParts.Clear();
                    window.Repaint();
                }
        }

        // The outreach look's row: what it shows — towers, jets — attract mode, and its settings in the Inspector;
        // under it, the light at the collision. The look is put on elsewhere (the eye on the Viewer's Outreach bar, the
        // Inspector's switch); these are set while it is off too, for when it is on.
        /// <summary>What the outreach look's light does, for its sliders.</summary>
        public const string LightTip = "A light where the collision happens, in the outreach look: 0 none, 1 the strongest, brighter and larger as it goes up. It flashes when the clock reaches the collision, then stays lit as a steady glow. Not a lamp of the scene: a glow drawn over the picture.";

        public static void OutreachRow(bool settingsButton = true)
        {
            OutreachDisplay display = OutreachTools.Current;
            bool on = display != null && display.On;
            OutreachLook look = display != null ? display.Look : null;
            OutreachLayer drawn = display != null ? display.GetComponent<OutreachLayer>() : null;
            bool towers = look != null && look.Towers, jets = look != null && look.Jets;
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch(on && drawn != null && towers ? $"Towers ({drawn.Towers})" : "Towers", "Calorimeter towers: the calorimeters' hits summed in cells of η and φ, pointing away from the vertex, as long as their energy.", towers, () => { look.Towers = !look.Towers; OutreachTools.Changed(display); SceneView.RepaintAll(); }, look != null),
                PanelStyle.Pill.Switch(on && drawn != null && jets ? $"Jets ({drawn.Jets})" : "Jets", "Jet cones from a simple cone finder on the stage shown — a picture, not an analysis.", jets, () => { look.Jets = !look.Jets; OutreachTools.Changed(display); SceneView.RepaintAll(); }, look != null),
                PanelStyle.Pill.Switch("Attract", "Attract mode: the simulated events kept, played one after another in a random order, in the outreach look with towers and jets, each in the time given, then the next. The view is left as it is. A pause, End or a choice of what happens at the end ends it; off, everything is as it was.",
                    AttractMode.On, () => { AttractMode.Switch(!AttractMode.On); SceneView.RepaintAll(); }, RootView.Physics.EventPlayer.Events.Count > 0),
            };
            // the look's settings in the Inspector (the Viewer has them in its Outreach section, behind Expand)
            if (settingsButton)
                pills.Add(PanelStyle.Pill.MenuButton("Settings", "The outreach look: colours, logo, caption, towers and jets, in the Inspector.", () =>
                {
                    foreach (DetectorRenderer renderer in DetectorRenderer.All)
                        if (renderer != null) { DetectorViewPanel.Show(DetectorImport.ViewOf(renderer), ViewPanelKind.Outreach); break; }
                }));
            PanelStyle.Pills(new GUIContent("Outreach", "The public's view: the detector as glass, the event in one colour, towers, jets, a light at the collision, a logo and a caption; attract mode plays the events in it by themselves. Set while the look is off too: it shows them once it is on."), pills);
            if (AttractMode.On)
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.PillIndent(); // under the first of the switches above
                    GUILayout.Label(new GUIContent("each event", "How long attract mode shows each event, in seconds."), GUILayout.ExpandWidth(false));
                    double seconds = EditorGUILayout.DoubleField(AttractMode.SecondsPerEvent, GUILayout.Width(44));
                    if (System.Math.Abs(seconds - AttractMode.SecondsPerEvent) > 1e-6 && seconds > 0) AttractMode.SecondsPerEvent = seconds;
                    GUILayout.Label("s", GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                }
            LightRow(display);
        }

        /// <summary>The outreach look's light, a slider in the switches' column: dragged, the light alone is drawn again.</summary>
        public static void LightRow(OutreachDisplay display)
        {
            OutreachLook look = display != null ? display.Look : null;
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(look == null))
            {
                GUILayout.Label(new GUIContent("Light", LightTip), GUILayout.Width(PanelStyle.NameWidth));
                EditorGUI.BeginChangeCheck();
                float light = EditorGUILayout.Slider(look != null ? look.Light : OutreachLayer.DefaultLight, 0f, 1f);
                if (EditorGUI.EndChangeCheck() && look != null) OutreachTools.LightChanged(display, light);
            }
        }
    }
}
