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
    /// </summary>
    public sealed class GeometryWindow : EditorWindow
    {
        private const int RowsPerLevel = 150;

        private Vector2 scroll, detailScroll, materialScroll;
        [SerializeField] private int tab;
        [SerializeField] private int materialSort = 3;
        [SerializeField] private bool exportWithoutHidden = true;
        private string selectedMaterial;
        private string lastExport;
        // a failed export or load is said in amber, not as a note; a path goes in the tooltip, not the line
        private bool lastExportFailed;
        private string lastExportTip;
        private string search = string.Empty;
        private readonly HashSet<string> open = new HashSet<string>();
        private string selectedPath;
        private int selectedVolume = -1, selectedNode = -1;
        // rebuilt after every reload: a style kept through one keeps what an older version made of it
        [System.NonSerialized] private GUIStyle row, rowSelected, faint;
        private double lastClick;
        private string lastClicked;

        public const int GeometryTab = 0, FieldsTab = 1, ScoredTab = 2, StyleTab = 3;
        /// <summary>The Fields tab (it was called Magnets).</summary>
        public const int MagnetsTab = FieldsTab;
        // The geometry file chosen at the top of the Geometry tab.
        [SerializeField] private string geometryFile;
        [SerializeField] private int visLevel = -1;

        // These pages are now the ROOT Viewer's tabs (RootWindow); these open them there.
        public static void ShowWindow() => ShowWindow(GeometryTab);

        /// <summary>Opens the ROOT window where this tab's content now is (<see cref="GeometryTab"/>, <see cref="FieldsTab"/>, <see cref="ScoredTab"/>, <see cref="StyleTab"/>).</summary>
        public static void ShowWindow(int onTab)
        {
            if (onTab == StyleTab) EventDisplayWindow.Open(EventDisplayWindow.Tab.Style);
            else RootWindow.Open(onTab == FieldsTab ? RootWindow.Tab.Field : onTab == ScoredTab ? RootWindow.Tab.Maps : RootWindow.Tab.Geometry);
        }

        private void OnEnable() => titleContent = new GUIContent("Geometry", "The detector's geometry: its file, its parts, its materials, the changes made to it.");

        // Never shown as a window of its own any more: its page is the ROOT Viewer's Geometry tab. One
        // brought back by an old layout opens the viewer there and closes.
        private void OnGUI()
        {
            EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                RootWindow.Open(RootWindow.Tab.Geometry);
                Close();
            };
        }

        private void OnInspectorUpdate() => Repaint();

        private static DetectorRenderer Shown => DetectorImport.Shown;


        /// <summary>The window's content; <paramref name="hosted"/> inside the Inspector, where the tree gets a height of its own.</summary>
        public void DrawContent(bool hosted) => DrawContent(hosted, false);

        /// <summary>As <see cref="DrawContent(bool)"/>; <paramref name="withFile"/>: the file line too when hosted (the ROOT Viewer's Geometry tab).</summary>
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
            // Two sections: the file, and what is in it (its parts, its materials, the changes made).
            bool withFileBlock = !hosted || withFile;
            if (withFileBlock)
            {
                PanelStyle.Header("File", "The geometry shown: a GDML file, or a ROOT file holding a TGeoManager.", first: true);
                FileBlock(renderer);
            }
            if (renderer == null)
            {
                PanelStyle.Note("No geometry is open: choose its file above.");
                return;
            }
            DetectorBundle bundle = renderer.Bundle;
            DetectorRenderer.Report report = renderer.LastReport;

            DrawRest(renderer, bundle, report, hosted, !withFileBlock);
        }

        // The file shown, another to open (a recent one, or browsed for), the level of detail, close,
        // export — one line of buttons — and what is shown, in a line of figures.
        private void FileBlock(DetectorRenderer shown)
        {
            ToolchainSettings settings = ToolchainSettings.Load();
            if (shown != null)
            {
                if (string.IsNullOrEmpty(geometryFile)) geometryFile = shown.Bundle.Source;
                if (visLevel < 0) visLevel = shown.VisLevel;
            }
            // the file: a choice among the recent ones, or another browsed for
            var paths = new List<string>();
            if (!string.IsNullOrEmpty(geometryFile)) paths.Add(geometryFile);
            foreach (string recent in settings.RecentGeometry)
                if (!paths.Contains(recent)) paths.Add(recent);
            var names = new List<GUIContent>();
            foreach (string path in paths) names.Add(new GUIContent(System.IO.Path.GetFileName(path) + (shown != null && path == shown.Bundle.Source ? "  (shown)" : ""), path));
            names.Add(new GUIContent("Another file…"));
            bool exists = !string.IsNullOrEmpty(geometryFile) && System.IO.File.Exists(geometryFile);
            bool compact = exists && System.IO.Path.GetExtension(geometryFile).ToLowerInvariant() == ".xml";
            bool same = shown != null && geometryFile == shown.Bundle.Source;
            // the file across the whole row (its name is long more often than not); what to do with it on the next
            int at = paths.Count == 0 ? names.Count - 1 : 0;
            int picked = EditorGUILayout.Popup(at, names.ToArray(), GUILayout.MinWidth(0));
            if (picked != at)
            {
                if (picked == names.Count - 1)
                {
                    string start = exists ? System.IO.Path.GetDirectoryName(geometryFile) : string.Empty;
                    string chosen = EditorUtility.OpenFilePanelWithFilters("Detector geometry", start, new[] { "Detector geometry", "gdml,root,xml", "All files", "*" });
                    if (!string.IsNullOrEmpty(chosen)) geometryFile = chosen;
                    GUIUtility.ExitGUI();
                }
                else geometryFile = paths[picked];
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                bool levelChanged = shown != null && same && visLevel != shown.VisLevel;
                string open = shown == null || !same ? "Open" : levelChanged ? "Apply level" : "Reload";
                string openTip = shown == null ? "Open this file." : !same ? "Open this file in place of the one shown." : "Read the file again at the level of detail set.";
                using (new EditorGUI.DisabledScope(!exists || compact || !Toolchain.BridgeIsBuilt))
                    if (GUILayout.Button(new GUIContent(open, openTip), GUILayout.ExpandWidth(false)))
                    {
                        DetectorImport.OpenWithProgress(geometryFile, visLevel);
                        GUIUtility.ExitGUI();
                    }
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(shown == null))
                {
                    if (PanelStyle.RowButton("Close", "Take the detector out of the scene."))
                    {
                        DetectorImport.Close();
                        GUIUtility.ExitGUI();
                    }
                    if (PanelStyle.RowButton("Export…", "Write the geometry out through ROOT — GDML (what Geant4 reads), a ROOT file, or a ROOT macro — with the changes made here in it.") && shown != null)
                        Export(shown, shown.Bundle, GeometryEdits.For(shown.Bundle.Source));
                }
            }
            visLevel = EditorGUILayout.IntSlider(new GUIContent("Detail level", "How many levels of the volume tree are drawn, as ROOT's SetVisLevel. Applied by Open / Apply level."), Mathf.Max(visLevel, 1), 1, 8);
            if (shown != null)
            {
                DetectorRenderer.Report report = shown.LastReport;
                int hidden = 0;
                foreach (DetectorRenderer.Subsystem part in shown.Subsystems)
                    if (part.Hidden) hidden++;
                PanelStyle.Note($"{shown.Subsystems.Count} parts" + (hidden > 0 ? $" ({hidden} hidden)" : "") + $" · {report.SolidsDrawn:N0} solids · {report.Triangles:N0} triangles",
                    $"Drawn at detail level {report.VisLevel}. Read with ROOT {shown.Bundle.RootVersion}.");
            }
            if (compact)
                PanelStyle.Warning("A DD4hep compact file (.xml) cannot be read.", "ROOT cannot open it without DD4hep. Convert it with DD4hep's own tools and open the TGeo (.root) or GDML export of it.");
            if (!Toolchain.BridgeIsBuilt)
                PanelStyle.Warning("The bridge to ROOT is not built: " + Where.BuildBridge + ".");
            else if (!string.IsNullOrEmpty(geometryFile) && !exists)
                PanelStyle.Warning("No file at that path.", geometryFile);
            if (!string.IsNullOrEmpty(lastExport))
            {
                if (lastExportFailed) PanelStyle.Warning(lastExport, lastExportTip);
                else PanelStyle.Note(lastExport, lastExportTip);
            }
        }

        // The fixed columns of a part's row, kept narrow enough for a docked window.
        private const float FieldMaxWidth = 64f, WhatWidth = 140f;
        // narrower in a narrow window: the parts' names keep the room
        private static float SystemWidth => PanelStyle.LineWidth < 340f ? 76f : 96f;

        private void DrawRest(DetectorRenderer renderer, DetectorBundle bundle, DetectorRenderer.Report report, bool hosted, bool first = false)
        {
            GeometryEdits edits = GeometryEdits.For(bundle.Source);
            int changes = edits.Materials.Count + edits.Remove.Count + edits.Moves.Count + edits.Turns.Count;
            // the section's header carries the search that narrows its lists; the sub-pages under it
            PanelStyle.Header("Detector", "Its parts, its materials, and the changes made to it. The search narrows the list shown.",
                () => search = GUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(60), GUILayout.MaxWidth(150)), first);
            tab = PanelStyle.Segmented(tab, new[]
            {
                new GUIContent("Parts", "The world's daughters, and under each what is placed in it."),
                new GUIContent("Materials", "Every material of the geometry, as ROOT holds it."),
                new GUIContent(changes == 0 ? "Changes" : $"Changes ({changes})", "What has been changed here, kept beside the geometry's file."),
            });
            string wanted = search.Trim();
            if (tab == 1)
            {
                Materials(bundle, edits, wanted, hosted);
                return;
            }
            if (tab == 2)
            {
                Changes(renderer, bundle, edits);
                return;
            }
            // One tab per system, as the rules group the parts (a sub-system under its system); Other
            // holds what no rule places, each with its system's button to put it in one.
            List<string> systemTabs = new List<string> { AllParts };
            foreach (string system in DetectorKinds.Tops)
                if (DetectorKinds.Count(renderer, system) > 0) systemTabs.Add(system);
            int shownTab = Mathf.Max(0, systemTabs.IndexOf(systemTab));
            var tabContents = new List<GUIContent>();
            foreach (string system in systemTabs)
                tabContents.Add(new GUIContent(system == AllParts ? $"All {renderer.Subsystems.Count}" : $"{system} {DetectorKinds.Count(renderer, system)}",
                    system == DetectorKinds.Other ? "Parts no rule places. Each row's system button puts it in one." : null));
            // a choice in a line, not one more row of tabs under the section's, the page's and the list's own
            shownTab = EditorGUILayout.Popup(new GUIContent("System", "The parts listed: all of them, or those of one system."), shownTab, tabContents.ToArray());
            systemTab = systemTabs[shownTab];
            SystemSwitches(renderer, systemTab, systemTabs);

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
                // the field column only in a system's own tab (on All it would be dashes beside every tracker)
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
            scroll = hosted ? EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(RootViewWindow.ListRoom(380f, 330f))) : EditorGUILayout.BeginScrollView(scroll);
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

            Details(renderer, bundle);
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

        // Whether the parts of the tab shown are drawn: the systems' switches, for that system alone.
        private static void SystemSwitches(DetectorRenderer renderer, string system, List<string> systems)
        {
            var pills = new List<PanelStyle.Pill>();
            if (system == AllParts)
            {
                // two plain actions, not a switch whose state has to be guessed
                pills.Add(PanelStyle.Pill.Switch("Show all", "Draw every part.", false, () => { DetectorKinds.ShowEvery(); renderer.ShowAllSubsystems(); DetectorKinds.Apply(renderer); SceneView.RepaintAll(); }));
                pills.Add(PanelStyle.Pill.Switch("Hide all", "Draw no part of the detector.", false, () => { DetectorKinds.Hidden.Clear(); foreach (string other in systems) if (other != AllParts) DetectorKinds.Hidden.Add(other); DetectorKinds.Apply(renderer); SceneView.RepaintAll(); }));
            }
            else
            {
                pills.Add(PanelStyle.Pill.Switch("Shown", DetectorKinds.IsShown(system) ? $"The {system} are drawn. Click to hide them." : $"The {system} are hidden. Click to draw them.", DetectorKinds.IsShown(system), () => DetectorKinds.Toggle(renderer, system)));
                pills.Add(PanelStyle.Pill.Switch("Only these", $"Draw the {system} alone; every other system hidden.", false, () =>
                {
                    DetectorKinds.Hidden.Clear();
                    foreach (string other in systems)
                        if (other != AllParts && other != system) DetectorKinds.Hidden.Add(other);
                    DetectorKinds.Apply(renderer);
                    SceneView.RepaintAll();
                }));
            }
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

        // Where to write the geometry, and writing it: with the changes, and without what is hidden if asked.
        private void Export(DetectorRenderer renderer, DetectorBundle bundle, GeometryEdits edits)
        {
            if (!System.IO.File.Exists(bundle.Source))
            {
                lastExport = "The geometry's own file is no longer where it was.";
                lastExportTip = "Looked for at " + bundle.Source;
                lastExportFailed = true;
                return;
            }
            string name = System.IO.Path.GetFileNameWithoutExtension(bundle.Source) + (edits.IsEmpty ? "" : "-changed");
            string output = EditorUtility.SaveFilePanel("Export the geometry", System.IO.Path.GetDirectoryName(bundle.Source), name, "gdml");
            if (string.IsNullOrEmpty(output)) return;
            List<string> hidden = exportWithoutHidden ? GeometryEdits.HiddenParts(renderer) : null;
            GeometryEdits.ExportResult done = edits.Export(bundle.Source, output, hidden);
            lastExport = "Export — " + done;
            lastExportTip = done.Ok ? "At " + done.Path : null;
            lastExportFailed = !done.Ok;
            if (!done.Ok) Debug.LogWarning("RootView: " + done);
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
            materialScroll = hosted ? EditorGUILayout.BeginScrollView(materialScroll, GUILayout.Height(RootViewWindow.ListRoom(320f, 420f))) : EditorGUILayout.BeginScrollView(materialScroll);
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
            PanelStyle.Note("The geometry's own file is never changed.", "What is changed here is kept beside it, as a small file of its own, and goes into whatever is exported: a GDML file for Geant4, a ROOT file.");
            PanelStyle.Group("Materials", "Volumes given another of the geometry's materials.");
            if (edits.Materials.Count == 0) PanelStyle.Note("None changed.", "Pick a volume in the tree and choose another material for it.");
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
            PanelStyle.Group("Export and keep", "What Export… (under File) leaves out, and the changes as a file of their own.");
            List<string> hidden = GeometryEdits.HiddenParts(renderer);
            exportWithoutHidden = EditorGUILayout.ToggleLeft(new GUIContent($"Export without the hidden parts ({hidden.Count} now)", "What is hidden in the scene is left out of the exported geometry: what you see is what is written."), exportWithoutHidden);
            if (exportWithoutHidden && hidden.Count > 0) PanelStyle.Note(string.Join(", ", hidden));
            // three buttons sharing the row's width: they fit a docked window
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(edits.IsEmpty))
                    if (GUILayout.Button(new GUIContent("Save as…", "The changes as a file of their own, to keep or to hand on."), GUILayout.MinWidth(0)))
                    {
                        string path = EditorUtility.SaveFilePanel("Save the geometry's changes", Toolchain.VarDirectory, System.IO.Path.GetFileNameWithoutExtension(bundle.Source) + ".edits", "json");
                        if (!string.IsNullOrEmpty(path)) edits.Save(path);
                    }
                if (GUILayout.Button(new GUIContent("Load…", "Replace the changes with those in a file."), GUILayout.MinWidth(0)))
                {
                    string path = EditorUtility.OpenFilePanel("Load changes for this geometry", Toolchain.VarDirectory, "json");
                    if (!string.IsNullOrEmpty(path) && !GeometryEdits.Import(bundle.Source, path))
                    {
                        lastExport = "That file holds no changes that could be read.";
                        lastExportTip = path;
                        lastExportFailed = true;
                    }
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
            string kept = GeometryEdits.PathFor(bundle.Source);
            PanelStyle.Note("Kept in " + System.IO.Path.GetFileName(kept), "At " + kept);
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

        // What the selected volume is: its solid, what it is made of, what is placed in it.
        private void Details(DetectorRenderer renderer, DetectorBundle bundle)
        {
            if (selectedVolume < 0 || selectedVolume >= bundle.Volumes.Length) return;
            BundleVolume volume = bundle.Volumes[selectedVolume];
            string name = bundle.Name(volume.Name);
            PanelStyle.Group(name, "The volume picked in the list above: its solid, what it is made of, what is placed in it.");
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll, GUILayout.Height(132));
            // one value to a row: the window is narrow, and a row cuts what it cannot hold
            if (selectedNode >= 0 && selectedNode < bundle.Nodes.Length)
            {
                BundleNode node = bundle.Nodes[selectedNode];
                PanelStyle.ValueRow("Placed as", $"{bundle.Name(node.Name)}, copy {node.CopyNumber}");
                PanelStyle.ValueRow("At", $"({node.Tx:G5}, {node.Ty:G5}, {node.Tz:G5}) cm", "In its mother volume.");
            }
            if (volume.Shape >= 0 && volume.Shape < bundle.Shapes.Length)
            {
                BundleShape shape = bundle.Shapes[volume.Shape];
                string solid = $"{bundle.Name(shape.ClassName)}  “{bundle.Name(shape.Name)}”";
                PanelStyle.ValueRow("Solid", solid);
                PanelStyle.ValueRow("Size", $"{shape.MaxX - shape.MinX:G4} × {shape.MaxY - shape.MinY:G4} × {shape.MaxZ - shape.MinZ:G4} cm, {shape.IndexCount / 3:N0} triangles",
                    "Its box, and the triangles it is drawn with.");
            }
            else PanelStyle.ValueRow("Solid", "none: an assembly", "An assembly: a grouping of what is placed in it.");
            if (volume.Material >= 0 && volume.Material < bundle.Materials.Length)
            {
                BundleMaterial material = bundle.Materials[volume.Material];
                PanelStyle.ValueRow("Material", $"{bundle.Name(material.Name)}: {material.Density:G4} g/cm³");
                PanelStyle.ValueRow("Z, A", $"{material.Z:G4}, {material.A:G4}");
                PanelStyle.ValueRow("X₀, λ", $"{material.RadiationLength:G4} cm, {material.InteractionLength:G4} cm", "Radiation length and nuclear interaction length.");
                // Given another material: a change kept apart from the file, and in whatever is exported.
                GeometryEdits edits = GeometryEdits.For(bundle.Source);
                List<MaterialInfo> all = edits.MaterialList(bundle.Source, out string problem);
                if (all.Count > 0)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        edits.Materials.TryGetValue(name, out string given);
                        var names = new List<string> { "as in the file: " + bundle.Name(material.Name) };
                        foreach (MaterialInfo one in all) names.Add(one.Name);
                        int at = given != null ? Mathf.Max(0, names.IndexOf(given)) : 0;
                        int chosen = EditorGUILayout.Popup(new GUIContent("Changed to", "Give every volume of this name another of the geometry's materials. The file is not touched: the change is kept beside it and goes into what is exported."), at, names.ToArray());
                        if (chosen != at)
                        {
                            if (chosen == 0) edits.Materials.Remove(name);
                            else edits.Materials[name] = names[chosen];
                            edits.Keep(bundle.Source);
                        }
                    }
                else if (problem != null) PanelStyle.Warning(problem);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Colour", GUILayout.Width(PanelStyle.NameWidth)); // the column of the rows about it
                Swatch(volume.Rgba);
                Color colour = ColourOf(volume.Rgba);
                GUILayout.Label($"opacity {colour.a:F2}" + (volume.RootColor != 0 ? $", ROOT colour {volume.RootColor}" : ""), PanelStyle.Value, GUILayout.MinWidth(0));
                GUILayout.FlexibleSpace();
            }
            PanelStyle.ValueRow("Holds", volume.NodeCount == 0 ? "nothing placed in it" : $"{volume.NodeCount:N0} placed in it");
            EditorGUILayout.EndScrollView();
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
                PanelStyle.Pill.Switch("Orbit", "While the detector is selected, hold the Scene view's camera to orbiting it: a drag turns the view round it (the left button with any tool, the right too) and Alt (Option) + drag slides it. It goes round the part selected; clicking that part again, or double clicking the detector, selects the whole detector and goes round the interaction point. Nothing selected, or off: Unity's own camera.",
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
            if (orbit && !OrbitCamera.Orbiting) PanelStyle.Note("Select the detector or a part of it to orbit it; until then the camera is Unity's own.");
            else if (orbit) PanelStyle.Note("Turning round " + OrbitCamera.CentreName + (axis < 0 ? ", freely" : ", about " + "xyz"[axis]) + ". A drag turns the view; Alt (Option) + drag slides it.");
        }

        /// <summary>The parts chosen in the Geometry tab's list let go (a click on nothing in the Scene view).</summary>
        public static void ChooseNone()
        {
            foreach (GeometryWindow window in Resources.FindObjectsOfTypeAll<GeometryWindow>())
                if (window != null && window.chosenParts.Count > 0)
                {
                    window.chosenParts.Clear();
                    window.Repaint();
                }
        }

        // The outreach display: on, towers, cones, its settings.
        /// <summary>What the outreach look's clean collision does, for its switches.</summary>
        public const string MajesticTip = "The event as a clean collision: a bright point where it happens, the particles leaving it as clear, wider tracks with their hits, the towers and the beams; showers, curling low-momentum tracks, background and the reconstruction left out. Its own filter stands in for yours; off, yours is back as it was.";

        public static void OutreachRow(bool settingsButton = true)
        {
            OutreachDisplay display = OutreachTools.Current;
            bool on = display != null && display.On;
            OutreachLook look = display != null ? display.Look : null;
            OutreachLayer drawn = display != null ? display.GetComponent<OutreachLayer>() : null;
            bool towers = look != null && look.Towers, cones = look != null && look.Jets;
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("On", "The events as experiments show them to the public: on black, the detector as glass, tracks in one colour, a logo and a caption. One stage at a time.", on, () => { OutreachTools.Switch(!on); SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Majestic", MajesticTip, on && look.Majestic, () => { look.Majestic = !look.Majestic; OutreachTools.Changed(display); SceneView.RepaintAll(); }, on && look != null),
                PanelStyle.Pill.Switch(on && drawn != null && towers ? $"Towers ({drawn.Towers})" : "Towers", "Calorimeter towers: the calorimeters' hits summed in cells of η and φ, pointing away from the vertex, as long as their energy.", on && towers, () => { look.Towers = !look.Towers; OutreachTools.Changed(display); SceneView.RepaintAll(); }, on && look != null),
                PanelStyle.Pill.Switch(on && drawn != null && cones ? $"Cones ({drawn.Jets})" : "Cones", "Jet cones from a simple cone finder on the stage shown — a picture, not an analysis.", on && cones, () => { look.Jets = !look.Jets; OutreachTools.Changed(display); SceneView.RepaintAll(); }, on && look != null),
                PanelStyle.Pill.Switch("Attract", "Attract mode: the simulated events kept, played one after another in a random order, in the outreach look with towers and cones, each in the time given, then the next. The view is left as it is. A pause, End or a choice of what happens at the end ends it; off, everything is as it was.",
                    AttractMode.On, () => { AttractMode.Switch(!AttractMode.On); SceneView.RepaintAll(); }, RootView.Physics.EventPlayer.Events.Count > 0),
            };
            // the look's settings in the Inspector (the Event Display has them in its Outreach section)
            if (settingsButton)
                pills.Add(PanelStyle.Pill.MenuButton("Settings", "The outreach look: colours, logo, caption, towers and cones, in the Inspector.", () =>
                {
                    foreach (DetectorRenderer renderer in DetectorRenderer.All)
                        if (renderer != null) { DetectorViewPanel.Show(DetectorImport.ViewOf(renderer), ViewPanelKind.Outreach); break; }
                }));
            PanelStyle.Pills(new GUIContent("Outreach", "The public's view: the detector as glass, the event in one colour, towers, cones, a logo and a caption; attract mode plays the events in it by themselves."), pills);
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
        }
    }
}
