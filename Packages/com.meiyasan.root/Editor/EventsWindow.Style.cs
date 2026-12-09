using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // How particles are drawn: the style table, its rules and files, the colour bar, and a Geant4 vis.mac read into it.
    public sealed partial class EventsWindow
    {
        /// <summary>
        /// The Viewer's Style section. Every day: that the outreach look is on, while it is; stage colours, the
        /// particle style, what colours the particles, and how hits are drawn. Behind Expand: the tail, tracks
        /// behind parts, the detector's look, widths, markers, the rules, the style's files, and where every hit went.
        /// </summary>
        internal void StylePage()
        {
            Physics.Event current = EventQueue.Current;
            if (RootViewWindow.Everyday)
            {
                OutreachLookNote();
                StageColoursRow(current);
                StyleEveryday();
                HitsSection(current);
            }
            if (RootViewWindow.More)
            {
                TrackLayer layer = EventTools.LayerOnDetector();
                TrackRows(layer);
                DetectorLook();
                StyleMore();
                HitsAccount(current, layer);
            }
        }

        // While the outreach look is on, it draws the event in colours of its own: said first, with the way back.
        private static void OutreachLookNote()
        {
            if (TrackLayer.StyleOverride == null) return;
            if (!NoteWithButton("The outreach look is on: these colours are not drawn.",
                    "The look draws the event in colours of its own (" + Where.ViewerOutreach + "). What is set here is kept, and drawn again once the look is off.",
                    "Outreach off", "The outreach look off: the event drawn in the colours set here.")) return;
            OutreachTools.Switch(false);
            SceneView.RepaintAll();
            GUIUtility.ExitGUI();
        }

        // Which particle style is in use, and what colours the particles, with the palette's bar.
        private void StyleEveryday()
        {
            // the rules' line styles are ROOT's: asked of it once, before anything is drawn with them
            EventTools.EnsureLineStyles();
            PresetRow();
            EditorGUI.BeginChangeCheck();
            ParticleStyleTable table = ParticleStyleTable.Current;
            // Colour by a quantity through the palette, instead of by the rules.
            var byNames = new List<string> { "the rules" };
            foreach (Quantity quantity in Quantities.For(ItemKind.Particle)) byNames.Add(quantity.Name);
            int by = string.IsNullOrEmpty(table.ColourBy) ? 0 : Mathf.Max(0, byNames.IndexOf(table.ColourBy));
            by = EditorGUILayout.Popup(new GUIContent("Colour by", "A quantity colours every particle through the palette (Geant4's drawByAttribute); width, line style and visibility stay the rules'. The rules: each particle in its rule's colour."), by, byNames.ToArray());
            table.ColourBy = by == 0 ? string.Empty : byNames[by];
            if (by != 0)
            {
                table.ColourRange(EventQueue.Current, out Quantity colouring, out double from, out double to);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(new GUIContent("From, to", "The values at the two ends of the palette. Leave both 0 for the smallest and largest in the event shown."));
                    table.ColourLow = EditorGUILayout.DoubleField(table.ColourLow);
                    table.ColourHigh = EditorGUILayout.DoubleField(table.ColourHigh);
                }
                ColourBar((float)from, (float)to, colouring != null ? colouring.Unit : "", $"{RootText(colouring)} from {from:G4} to {to:G4} through {RootView.Rendering.RootPalette.Name}");
            }
            if (EditorGUI.EndChangeCheck())
            {
                ParticleStyleTable.NotifyChanged();
                SceneView.RepaintAll();
            }
        }

        // Behind Expand: every width, the step markers, the rules, and the style kept as an asset or read from a file.
        private void StyleMore()
        {
            EditorGUI.BeginChangeCheck();
            ParticleStyleTable table = ParticleStyleTable.Current;
            table.WidthScale = EditorGUILayout.Slider(new GUIContent("Width scale", "Multiplies every width, as Geant4's globalLineWidthScale."), table.WidthScale, 0.25f, 5f);
            using (new EditorGUILayout.HorizontalScope())
            {
                // the size in pixels and the colour are said in the tooltip, as the rules' widths are in their column's title
                table.StepMarkers = EditorGUILayout.Toggle(new GUIContent("Step markers", "A dot at every point of a track, as Geant4's step points (setDrawStepPts): its size in pixels, its colour."), table.StepMarkers);
                using (new EditorGUI.DisabledScope(!table.StepMarkers))
                {
                    table.StepMarkerSize = EditorGUILayout.Slider(table.StepMarkerSize, 0.5f, 12f, GUILayout.MinWidth(50));
                    table.StepMarkerColour = EditorGUILayout.ColorField(GUIContent.none, table.StepMarkerColour, true, true, false, GUILayout.Width(50));
                }
            }
            RuleEditor(table);
            if (EditorGUI.EndChangeCheck())
            {
                ParticleStyleTable.NotifyChanged();
                SceneView.RepaintAll();
            }
            StyleFiles();
            MacroImport();
        }

        // ---- which style: a preset, or one of the project's assets ------------------------------------

        // The asset the table in use was copied from, while it is still that copy (edited or not): the preset line
        // names it. Any other table put in use is another object, and the line goes back to the table's name.
        [NonSerialized] private ParticleStyleAsset usedAsset;
        [NonSerialized] private ParticleStyleTable usedCopy;

        // The preset line says what is in use: one of the presets as it came, one of the project's assets, or the
        // table's own name. Choosing one replaces the table in use.
        private void PresetRow()
        {
            ParticleStyleTable table = ParticleStyleTable.Current;
            var assets = new List<ParticleStyleAsset>();
            foreach (ParticleStyleAsset asset in StyleAssets)
                if (asset != null) assets.Add(asset);
            var lines = new List<string> { "By charge (Geant4 drawByCharge)", "By particle" };
            foreach (ParticleStyleAsset asset in assets) lines.Add("Asset: " + asset.name);
            int shownAt = usedAsset != null && ReferenceEquals(table, usedCopy) && assets.IndexOf(usedAsset) >= 0 ? 2 + assets.IndexOf(usedAsset)
                : table.Name == ParticleStyleTable.ByCharge().Name ? 0 : table.Name == ParticleStyleTable.ByParticle().Name ? 1 : -1;
            if (shownAt < 0)
            {
                shownAt = lines.Count;
                lines.Add("In use: " + (string.IsNullOrEmpty(table.Name) ? "a table of its own" : table.Name));
            }
            int picked = EditorGUILayout.Popup(new GUIContent("Preset", "Which particle style: one of the two presets, or one kept as an asset of the project (Save as asset, in the File menu). Choosing one replaces the rules in use."), shownAt, lines.ToArray());
            if (picked == shownAt) return;
            if (picked < 2)
            {
                preset = picked;
                ParticleStyleTable.Current = picked == 0 ? ParticleStyleTable.ByCharge() : ParticleStyleTable.ByParticle();
            }
            else if (picked - 2 < assets.Count) UseStyle(assets[picked - 2]);
        }

        // The table in use becomes a copy of an asset's; the preset line names that asset, and Save writes into it.
        private void UseStyle(ParticleStyleAsset asset)
        {
            ParticleStyleTable.Current = asset.Table.Copy();
            usedAsset = styleAsset = asset;
            usedCopy = ParticleStyleTable.Current;
            StyleStatus($"Using {asset.name} ({asset.Table.Rules.Count} rules).", AssetDatabase.GetAssetPath(asset));
        }

        private static List<ParticleStyleAsset> styleAssets;

        // The project's particle styles kept as assets, by name: looked for once, and again whenever the project changes.
        private static List<ParticleStyleAsset> StyleAssets
        {
            get
            {
                if (styleAssets != null) return styleAssets;
                EditorApplication.projectChanged -= ForgetStyleAssets;
                EditorApplication.projectChanged += ForgetStyleAssets;
                styleAssets = new List<ParticleStyleAsset>();
                foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(ParticleStyleAsset)))
                {
                    var asset = AssetDatabase.LoadAssetAtPath<ParticleStyleAsset>(AssetDatabase.GUIDToAssetPath(guid));
                    if (asset != null) styleAssets.Add(asset);
                }
                styleAssets.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
                return styleAssets;
            }
        }

        private static void ForgetStyleAssets() => styleAssets = null;

        private static string RootText(Quantity quantity) => quantity == null ? string.Empty : RootView.Plots.RootText.Plain(quantity.AxisLabel);

        /// <summary>A colour scale from zero to a value, drawn with the palette the scene uses.</summary>
        public static void ColourBar(float top, string unit, string caption) => ColourBar(0f, top, unit, caption);

        /// <summary>The same between two values.</summary>
        public static void ColourBar(float low, float top, string unit, string caption)
        {
            Rect bar = EditorGUILayout.GetControlRect(false, 12f);
            bar.xMin += 2;
            bar.xMax -= 2;
            GUI.DrawTexture(bar, RootView.Rendering.RootPalette.Ramp, ScaleMode.StretchToFill);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{low:G3}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{0.5f * (low + top):G3}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{top:G4} {unit}", EditorStyles.miniLabel);
            }
            PanelStyle.Note(caption);
        }


        // ---- the style table as a file: an asset of the project, or JSON to share outside it ----------
        [SerializeField] private ParticleStyleAsset styleAsset;
        private string styleStatus, styleStatusPlace;
        private bool styleFailed;

        // What the last save, export or import did: the file's name said, its place in the tooltip.
        private void StyleStatus(string text, string place = null, bool failed = false)
        {
            styleStatus = text;
            styleStatusPlace = place;
            styleFailed = failed;
        }

        private void StyleFiles()
        {
            styleAsset = (ParticleStyleAsset)EditorGUILayout.ObjectField(new GUIContent("Asset", "A particle style kept as an asset of the project (Create > ROOT > Particle style, or Save as asset); the Preset list holds every one the project has. Use: the table in use becomes a copy of it. Save: the table in use is written into it."), styleAsset, typeof(ParticleStyleAsset), false);
            // its two buttons on a line of their own, under the field: beside it they ran off a narrow window
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth);
                using (new EditorGUI.DisabledScope(styleAsset == null))
                {
                    if (PanelStyle.RowButton("Use", "The table in use becomes a copy of the asset's.")) UseStyle(styleAsset);
                    if (PanelStyle.RowButton("Save", "Writes the table in use into the asset."))
                    {
                        Undo.RecordObject(styleAsset, "Save particle style");
                        styleAsset.Table = ParticleStyleTable.Current.Copy();
                        EditorUtility.SetDirty(styleAsset);
                        AssetDatabase.SaveAssetIfDirty(styleAsset);
                        usedAsset = styleAsset;
                        usedCopy = ParticleStyleTable.Current;
                        StyleStatus($"Saved into {styleAsset.name}.", AssetDatabase.GetAssetPath(styleAsset));
                    }
                }
                GUILayout.FlexibleSpace();
            }
            // The table as a file, in or out: one line with one menu, where three buttons and a fourth
            // under them were cut short and out of line with the fields above. (Written as JSON from the Writer.)
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("File", "The table in use kept as an asset of the project, or a file read into it: JSON, or a Geant4 vis.mac. To write it as JSON: " + Where.WriterSettings + "."));
                if (EditorGUILayout.DropdownButton(new GUIContent("Save, import…", "Save as asset, Import JSON, Read a Geant4 vis.mac."), FocusType.Keyboard, EditorStyles.popup))
                {
                    var menu = new GenericMenu();
                    menu.AddItem(new GUIContent("Save as asset…"), false, SaveStyleAsAsset);
                    menu.AddSeparator(string.Empty);
                    menu.AddItem(new GUIContent("Import JSON…"), false, ImportStyle);
                    menu.AddItem(new GUIContent("Read a Geant4 vis.mac…"), false, ReadVisMac);
                    menu.ShowAsContext();
                }
            }
            if (string.IsNullOrEmpty(styleStatus)) return;
            if (styleFailed) PanelStyle.Warning(styleStatus, styleStatusPlace);
            else PanelStyle.Note(styleStatus, styleStatusPlace);
        }

        // The table in use as a new asset of the project.
        private void SaveStyleAsAsset()
        {
            string path = EditorUtility.SaveFilePanelInProject("Particle style", ParticleStyleTable.Current.Name, "asset", "Where to keep the particle style");
            if (string.IsNullOrEmpty(path)) return;
            var made = CreateInstance<ParticleStyleAsset>();
            made.Table = ParticleStyleTable.Current.Copy();
            AssetDatabase.CreateAsset(made, path);
            AssetDatabase.SaveAssets();
            styleAsset = usedAsset = made;
            usedCopy = ParticleStyleTable.Current;
            ForgetStyleAssets(); // the preset line lists it at once
            StyleStatus("Saved as " + System.IO.Path.GetFileName(path) + ".", path);
            RootViewWindow.RepaintAll();
        }

        /// <summary>The table in use as a JSON file, to share outside Unity (ROOT > Writer > Settings). Where it was written; null if none.</summary>
        internal string ExportStyle()
        {
            string path = EditorUtility.SaveFilePanel("Particle style as JSON", "", ParticleStyleTable.Current.Name + ".json", "json");
            if (string.IsNullOrEmpty(path)) return null;
            System.IO.File.WriteAllText(path, JsonUtility.ToJson(ParticleStyleTable.Current, true));
            return path; // said in the Writer's Settings, which asked for it
        }

        // A table written as JSON (ROOT > Writer > Settings) becomes the table in use.
        private void ImportStyle()
        {
            string path = EditorUtility.OpenFilePanel("Particle style (JSON)", "", "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var read = JsonUtility.FromJson<ParticleStyleTable>(System.IO.File.ReadAllText(path));
                string file = System.IO.Path.GetFileName(path);
                if (read == null || read.Rules == null) StyleStatus("Not a particle style: " + file + ".", path, failed: true);
                else { ParticleStyleTable.Current = read; StyleStatus($"Read {read.Rules.Count} rules from {file}.", path); }
            }
            catch (System.Exception e) { StyleStatus("Could not be read: " + e.Message, path, failed: true); }
            RootViewWindow.RepaintAll();
        }

        // A Geant4 macro's trajectory models become the particle style, its trajectory filters the filter —
        // read against the commands of the Geant4 in use; every line about trajectories is reported.
        private void ReadVisMac()
        {
            string path = EditorUtility.OpenFilePanel("A Geant4 macro", string.Empty, "mac");
            if (!string.IsNullOrEmpty(path)) macroReport = ReadMacro(path);
            macroOpen = true;
            RootViewWindow.RepaintAll();
        }

        // ---- the rules: the first that matches a particle draws it -------------------------------
        private static readonly HashSet<StyleRule> openRules = new HashSet<StyleRule>();

        private static void RuleEditor(ParticleStyleTable table)
        {
            PanelStyle.Header("Rules", "In order: the first rule that matches a particle draws it; what none matches is drawn by the last line. Open a rule to say what it matches. Each line: shown, colour, width in pixels, ROOT line style.");
            // the row the column titles go in, written once the last line has said where its columns are
            Rect titles = GUILayoutUtility.GetRect(10f, 16f, GUILayout.ExpandWidth(true));
            int move = -1, by = 0, remove = -1, duplicate = -1;
            for (int i = 0; i < table.Rules.Count; i++)
            {
                StyleRule rule = table.Rules[i];
                if (rule == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool open = openRules.Contains(rule);
                    // the arrow alone, in its own width: a layout foldout takes a field's width whatever its words
                    Rect arrow = GUILayoutUtility.GetRect(14f, 14f, 18f, 18f, GUILayout.Width(14f));
                    bool now = EditorGUI.Foldout(arrow, open, GUIContent.none, true, PanelStyle.SubFoldout);
                    if (now != open) { if (now) openRules.Add(rule); else openRules.Remove(rule); }
                    RuleLook(rule, Describe(rule));
                }
                if (!openRules.Contains(rule)) continue;
                // opened: its order and copies first (on the line itself they ran off a narrow window), then what it matches
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(30);
                    using (new EditorGUI.DisabledScope(i == 0))
                        if (GUILayout.Button(new GUIContent("▲ earlier", "Matched before the rules below it."), EditorStyles.miniButtonLeft, GUILayout.ExpandWidth(false))) { move = i; by = -1; }
                    using (new EditorGUI.DisabledScope(i == table.Rules.Count - 1))
                        if (GUILayout.Button(new GUIContent("▼ later"), EditorStyles.miniButtonMid, GUILayout.ExpandWidth(false))) { move = i; by = 1; }
                    if (GUILayout.Button(new GUIContent("Copy", "A copy, just after it."), EditorStyles.miniButtonMid, GUILayout.ExpandWidth(false))) duplicate = i;
                    if (GUILayout.Button(new GUIContent("Remove", "Remove this rule."), EditorStyles.miniButtonRight, GUILayout.ExpandWidth(false))) remove = i;
                }
                RuleMatch(rule);
            }
            RuleLook(table.Default, "everything else", last: true);
            RuleTitles(titles);
            if (GUILayout.Button(new GUIContent("Add a rule", "A new rule at the end (before \"everything else\"): matches every particle until told otherwise."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                var made = new StyleRule { Name = "rule " + (table.Rules.Count + 1), Colour = Color.white, Width = 2f };
                table.Rules.Add(made);
                openRules.Add(made);
                GUI.changed = true;
            }
            if (move >= 0 && move + by >= 0 && move + by < table.Rules.Count)
            {
                StyleRule moving = table.Rules[move];
                table.Rules.RemoveAt(move);
                table.Rules.Insert(move + by, moving);
                GUI.changed = true;
            }
            if (duplicate >= 0)
            {
                StyleRule copy = JsonUtility.FromJson<StyleRule>(JsonUtility.ToJson(table.Rules[duplicate]));
                copy.Name += " (copy)";
                table.Rules.Insert(duplicate + 1, copy);
                GUI.changed = true;
            }
            if (remove >= 0)
            {
                openRules.Remove(table.Rules[remove]);
                table.Rules.RemoveAt(remove);
                GUI.changed = true;
            }
        }

        // Where the last line of the rules drew its switch, name, colour, width and line style: the column titles
        // are written over them, so that they stand over their columns at any width of the window.
        private static readonly Rect[] ruleColumns = new Rect[5];

        // The rules' column titles, in the row kept for them over the rules.
        private static void RuleTitles(Rect row)
        {
            if (UnityEngine.Event.current.type != EventType.Repaint) return;
            Rect Over(Rect column) => new Rect(column.x, row.y, column.width, row.height);
            GUI.Label(new Rect(ruleColumns[0].x, row.y, ruleColumns[1].xMax - ruleColumns[0].x, row.height),
                new GUIContent("Rule", "Each rule: its switch (drawn or left out), its name and what it matches. The first rule that matches a particle draws it; the arrow opens a rule."), PanelStyle.ColumnTitle);
            GUI.Label(Over(ruleColumns[2]), new GUIContent("Colour", "The colour its particles are drawn in, while they are not coloured by a quantity."), PanelStyle.ColumnTitle);
            GUI.Label(Over(ruleColumns[3]), new GUIContent("Width (px)", "How wide its tracks are drawn, in pixels, before the width scale."), PanelStyle.ColumnTitle);
            GUI.Label(Over(ruleColumns[4]), new GUIContent("Line style", "ROOT's line styles 1 to 10, each with its pattern of dashes and gaps (" + RootLineStyles.Source + ")."), PanelStyle.ColumnTitle);
        }

        // What a rule matches, in a few words.
        private static string Describe(StyleRule rule)
        {
            var parts = new List<string>();
            if (rule.Pdg != 0) parts.Add(NameOf(rule.Pdg));
            if (rule.Charge != ChargeSign.Any) parts.Add(rule.Charge.ToString().ToLowerInvariant());
            if (rule.OneStage) parts.Add(rule.Stage.ToString().ToLowerInvariant());
            if (rule.Origin != ParticleOrigin.Any) parts.Add(rule.Origin == ParticleOrigin.Primary ? "primaries" : "secondaries");
            if (rule.MinP > 0 || rule.MaxP > 0) parts.Add(rule.MaxP > 0 ? $"p {rule.MinP:G3}–{rule.MaxP:G3} GeV/c" : $"p ≥ {rule.MinP:G3} GeV/c");
            if (parts.Count == 0) return rule.Name + "  (every particle)";
            // a rule named after what it matches ("positive") is not followed by the same word again
            string matches = string.Join(", ", parts);
            return string.Equals(matches, rule.Name, System.StringComparison.OrdinalIgnoreCase) ? rule.Name : rule.Name + "  (" + matches + ")";
        }

        // What a rule matches, opened under its line.
        private static void RuleMatch(StyleRule rule)
        {
            EditorGUI.indentLevel++;
            rule.Name = EditorGUILayout.TextField("Name", rule.Name);
            using (new EditorGUILayout.HorizontalScope())
            {
                string typed = EditorGUILayout.DelayedTextField(new GUIContent("Particle", "A PDG code (211, −11, 1000020040) or a name as ROOT's particle table has it (pi+, e-, proton, gamma); 0 or empty: any."), rule.Pdg == 0 ? "" : rule.Pdg.ToString());
                int code = rule.Pdg;
                if (string.IsNullOrWhiteSpace(typed)) code = 0;
                else if (!int.TryParse(typed.Trim(), out code))
                {
                    code = rule.Pdg;
                    foreach (ParticleInfo info in EventTools.Particles) if (string.Equals(info.Name, typed.Trim(), System.StringComparison.OrdinalIgnoreCase)) { code = info.Pdg; break; }
                }
                rule.Pdg = code;
                string named = rule.Pdg == 0 ? "any" : NameOf(rule.Pdg);
                GUILayout.Label(new GUIContent(named, named), PanelStyle.Value, GUILayout.MinWidth(0), GUILayout.MaxWidth(90));
            }
            rule.Charge = (ChargeSign)EditorGUILayout.EnumPopup(new GUIContent("Charge"), rule.Charge);
            int stage = rule.OneStage ? 1 + (int)rule.Stage : 0;
            stage = EditorGUILayout.Popup(new GUIContent("Stage"), stage, new[] { "any", "Generator", "Simulation", "Reconstruction" });
            rule.OneStage = stage > 0;
            if (stage > 0) rule.Stage = (Stage)(stage - 1);
            rule.Origin = (ParticleOrigin)EditorGUILayout.EnumPopup(new GUIContent("Origin", "Primaries: no parent in the event (what the generator or the gun made). Secondaries: made by another particle."), rule.Origin);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Momentum (GeV/c)", "At the vertex: from, below; 0 for no limit."));
                rule.MinP = System.Math.Max(0, EditorGUILayout.DoubleField(rule.MinP));
                rule.MaxP = System.Math.Max(0, EditorGUILayout.DoubleField(rule.MaxP));
            }
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(2);
        }

        // One rule's look on one line: shown, what it is, colour, width, ROOT line style. The last line (everything
        // else, always there) says where its columns are, for their titles.
        private static void RuleLook(StyleRule rule, string label, bool last = false)
        {
            bool columns = last && UnityEngine.Event.current.type == EventType.Repaint;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (last) GUILayout.Space(17f); // under the other rules' arrows: every row's switch, name and look in one column
                rule.Visible = EditorGUILayout.Toggle(rule.Visible, GUILayout.Width(16));
                if (columns) ruleColumns[0] = GUILayoutUtility.GetLastRect();
                // the rule's name takes the fields' column, cut at its edge (whole in the tooltip): the looks line up
                GUILayout.Label(new GUIContent(label, label), PanelStyle.Clipped, GUILayout.Width(Mathf.Max(60f, PanelStyle.NameWidth - 40f)));
                if (columns) ruleColumns[1] = GUILayoutUtility.GetLastRect();
                rule.Colour = EditorGUILayout.ColorField(GUIContent.none, rule.Colour, false, false, false, GUILayout.Width(44));
                if (columns) ruleColumns[2] = GUILayoutUtility.GetLastRect();
                // the width in pixels (said in its column's title: a "px" here ran the line off a narrow window);
                // the slider gives way to its number alone, and the line style's name is shortened, before the
                // row runs off a narrow window
                rule.Width = EditorGUILayout.Slider(rule.Width, 0.5f, 8f, GUILayout.MinWidth(40));
                if (columns) ruleColumns[3] = GUILayoutUtility.GetLastRect();
                rule.LineStyle = EditorGUILayout.IntPopup(rule.LineStyle, StyleNames, StyleValues, GUILayout.Width(PanelStyle.LineWidth < 360f ? 56f : 72f));
                if (columns) ruleColumns[4] = GUILayoutUtility.GetLastRect();
            }
        }

        private static readonly int[] StyleValues = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        private static string[] StyleNames
        {
            get
            {
                var names = new string[10];
                for (int i = 0; i < 10; i++)
                {
                    IReadOnlyList<float> pattern = RootLineStyles.Pattern(i + 1);
                    names[i] = pattern.Count == 0 ? $"{i + 1}  solid" : $"{i + 1}  {string.Join(" ", pattern)}";
                }
                return names;
            }
        }


        // ---- a Geant4 vis.mac, read into the style and the filter ----------------------------------

        [SerializeField] private string macroReport = string.Empty;
        [SerializeField] private Vector2 macroScroll;
        [SerializeField] private bool macroOpen;

        private void MacroImport()
        {
            if (macroReport.Length > 0) macroOpen = EditorGUILayout.Foldout(macroOpen, "What was read of the vis.mac", true, PanelStyle.SubFoldout);
            if (macroOpen && macroReport.Length > 0)
            {
                macroScroll = EditorGUILayout.BeginScrollView(macroScroll, GUILayout.MaxHeight(220));
                EditorGUILayout.SelectableLabel(macroReport, PanelStyle.NoteStyle, GUILayout.MinHeight(PanelStyle.NoteStyle.CalcHeight(new GUIContent(macroReport), Mathf.Max(100f, PanelStyle.LineWidth - 16f))));
                EditorGUILayout.EndScrollView();
            }
        }

        /// <summary>Reads a macro into the style and the filter in use; returns the report.</summary>
        public static string ReadMacro(string path)
        {
            Geant4Vocabulary vocabulary = Geant4Vocabulary.Current(out string problem);
            if (vocabulary == null) return problem;
            G4MacroImporter.Result result = G4MacroImporter.Import(System.IO.File.ReadAllText(path), vocabulary);
            if (result.Style != null) ParticleStyleTable.Current = result.Style;
            if (result.Filter != null) EventFilter.Current = result.Filter;
            var report = new System.Text.StringBuilder();
            report.AppendLine(System.IO.Path.GetFileName(path) + ": " + result.Summary + ".");
            report.AppendLine(result.Style != null ? "The style is now " + result.Style.Name + "." : "It makes no trajectory model: the style is as it was.");
            if (result.Filter != null) report.AppendLine("The filter is now the macro's" + (string.IsNullOrEmpty(result.Filter.Selection) ? "." : ": " + result.Filter.Selection));
            foreach (G4MacroImporter.Line line in result.Lines)
                if (line.Outcome != G4MacroImporter.Outcome.Aside) report.AppendLine(line.ToString());
            SceneView.RepaintAll();
            return report.ToString();
        }
    }
}
