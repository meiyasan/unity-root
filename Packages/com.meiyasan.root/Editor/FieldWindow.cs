using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The magnetic field: which one is in use, how it is drawn, and what it is at any place — the
    /// ROOT Viewer's Field tab. Here it has room: the colour scale's range, the strength below which
    /// nothing is drawn, and a probe that reads the field at a point of the detector's frame or where
    /// the Scene view is looking.
    /// </summary>
    public sealed class FieldWindow : EditorWindow
    {
        [SerializeField] private Vector3 probeCm;
        [SerializeField] private bool probeFollowsView = true;
        private Vector2 scroll;

        /// <summary>The ROOT Viewer, on its Field tab: the field is a part of it.</summary>
        public static void ShowWindow() => GeometryWindow.ShowWindow(GeometryWindow.MagnetsTab);

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI() => DrawContent(false);

        // Maps added to the field, each where its magnet stands and turned with it.
        private static void FurtherMapsSection()
        {
            ToolchainSettings.SavedField s = FieldTools.Settings;
            if (s.FurtherMaps == null) s.FurtherMaps = new System.Collections.Generic.List<ToolchainSettings.FurtherMap>();
            PanelStyle.Header("Further maps", "A magnet's own map added to the field — a dipole's, a spectrometer's — standing where the magnet stands and turned with it. Tracks follow the sum; field lines show it.");
            int remove = -1;
            EditorGUI.BeginChangeCheck();
            for (int i = 0; i < s.FurtherMaps.Count; i++)
            {
                ToolchainSettings.FurtherMap m = s.FurtherMaps[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    m.On = EditorGUILayout.Toggle(m.On, GUILayout.Width(16));
                    // a long file name is cut at the row's end, its place in the tooltip
                    GUILayout.Label(new GUIContent(System.IO.Path.GetFileName(m.Path), m.Path), PanelStyle.Clipped, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                    if (PanelStyle.IconButton(null, "×", "Remove this map from the field.")) remove = i;
                }
                EditorGUI.indentLevel++;
                Vector3 at = EditorGUILayout.Vector3Field(new GUIContent("Origin (cm)", "Where the map's own origin stands, in the detector's frame."), new Vector3((float)m.OriginCm[0], (float)m.OriginCm[1], (float)m.OriginCm[2]));
                Vector3 turn = EditorGUILayout.Vector3Field(new GUIContent("Turned (°)", "About the detector's x, then y, then z: a magnet along a beamline crossing at 25 mrad is turned 1.43° about y."), new Vector3((float)m.TurnDegrees[0], (float)m.TurnDegrees[1], (float)m.TurnDegrees[2]));
                m.Scale = EditorGUILayout.DoubleField(new GUIContent("Scale (×)", "The map's values are multiplied by this: 1 as the file has them, −1 the field reversed."), m.Scale);
                m.OriginCm = new double[] { at.x, at.y, at.z };
                m.TurnDegrees = new double[] { turn.x, turn.y, turn.z };
                EditorGUI.indentLevel--;
            }
            if (remove >= 0) { s.FurtherMaps.RemoveAt(remove); GUI.changed = true; }
            if (GUILayout.Button(new GUIContent("Add a map…", "A field map file (the same layouts as the main map: r–z or x–y–z tables)."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                string path = EditorUtility.OpenFilePanel("A field map", "", "");
                if (!string.IsNullOrEmpty(path)) { s.FurtherMaps.Add(new ToolchainSettings.FurtherMap { Path = path }); GUI.changed = true; }
                GUIUtility.ExitGUI();
            }
            if (EditorGUI.EndChangeCheck()) FieldTools.Apply();
            foreach (GridField read in FieldTools.Further) PanelStyle.Note(read.Description + $"; at ({read.Origin.X:G4}, {read.Origin.Y:G4}, {read.Origin.Z:G4}) cm");
            foreach (string problem in FieldTools.FurtherProblems) PanelStyle.Warning(problem);
            if (s.FurtherMaps.Count > 0) PanelStyle.Note("The haze and isolines draw the main field; further maps are in what tracks follow and in the field lines.");
        }

        /// <summary>The window's content; <paramref name="hosted"/> inside the Inspector, which scrolls by itself.</summary>
        public void DrawContent(bool hosted, bool switchesDrawn = false)
        {
            if (!hosted) scroll = EditorGUILayout.BeginScrollView(scroll);
            // What of the field is drawn, at the top: the same switches as everywhere else
            if (!switchesDrawn)
            {
                FieldRow();
                PanelStyle.Rule();
            }
            FieldSection();
            // with no detector drawn there is no volume to tune: no header over an empty section
            if (FieldTools.Settings.Source != FieldSource.None && FieldTools.Settings.Show && FieldTools.VolumeOnDetector() != null)
            {
                PanelStyle.Header("How it is drawn", "Isolines, wash, slice, opacity, field lines, palette, range.");
                DrawLook();
            }
            FurtherMapsSection();
            Probe();
            if (!hosted) EditorGUILayout.EndScrollView();
        }

        /// <summary>Which field: none, uniform or a map, further maps placed and turned, and a probe of it (the ROOT Viewer's Field tab).</summary>
        public void DrawField()
        {
            FieldSection();
            FurtherMapsSection();
            Probe();
        }

        /// <summary>How the field drawn looks: isoline width, wash, slice, opacity, field lines, palette, range. Under a header of the caller's.</summary>
        public void DrawLook()
        {
            FieldVolume volume = FieldTools.Settings.Source != FieldSource.None ? FieldTools.VolumeOnDetector() : null;
            if (!FieldTools.Settings.Show) volume = null; // nothing to tune while it is not drawn
            if (volume != null)
            {
                ToolchainSettings.SavedField look = FieldTools.Settings;
                // What is drawn — isolines, their values, haze, how often — is the Field row's; here how it looks
                EditorGUI.BeginChangeCheck();
                if (look.Isolines && look.Look != (int)FieldLook.Haze)
                {
                    look.IsoWidth = EditorGUILayout.Slider(new GUIContent("Isoline width (px)"), look.IsoWidth, 0.5f, 6f);
                    look.SliceWash = EditorGUILayout.Slider(new GUIContent("Wash", "Between the isolines: how strongly the slice is coloured by the field's strength between the lines. 0: lines only."), look.SliceWash, 0f, 1f);
                    look.SlicePlane = EditorGUILayout.Popup(new GUIContent("On the slice", "Facing the viewer: through the axis and turned toward whoever looks, which is where a section through the axis cuts."), look.SlicePlane,
                        new[] { "through the axis, facing the viewer", "horizontal: the plane of x and z", "vertical: the plane of y and z", "on the section's cut faces" });
                }
                look.Opacity = EditorGUILayout.Slider(new GUIContent("Opacity", "Of the haze, and of the wash between isolines."), look.Opacity, 0f, 1f);
                look.FieldLines = EditorGUILayout.Toggle(new GUIContent("Field lines", "Lines along B, through the field tracks follow (the map, the magnets, further maps), coloured by |B|. They show direction; the colour shows strength."), look.FieldLines);
                using (new EditorGUI.DisabledScope(!look.FieldLines))
                    look.FieldLineCount = EditorGUILayout.IntSlider(new GUIContent("How many lines", "How many field lines are drawn."), look.FieldLineCount, 2, 60);
                {
                    var all = FieldTools.Palettes;
                    if (all.Count > 1)
                    {
                        var names = new string[all.Count];
                        for (int i = 0; i < all.Count; i++) names[i] = all[i].Name + (i == 0 ? "  (ROOT's default)" : "");
                        int now = Mathf.Max(0, all.FindIndex(p => p.Name == (string.IsNullOrEmpty(look.Palette) ? all[0].Name : look.Palette)));
                        int chosen = EditorGUILayout.Popup(new GUIContent("Palette", "ROOT's palettes, as the installed ROOT has them: everything coloured by a value is drawn through it — the field, the magnets, field lines, scored maps, two-dimensional plots."), now, names);
                        if (chosen != now) { string name = all[chosen].Name; EditorApplication.delayCall += () => FieldTools.UsePalette(name); }
                    }
                }
                if (EditorGUI.EndChangeCheck()) FieldTools.ApplyLook();
                EditorGUI.BeginChangeCheck();
                float floor = EditorGUILayout.Slider(new GUIContent("Floor (fraction)", "Not drawn below: field weaker than this fraction of the top of the scale is left out. 0.03 is 3 %."), volume.Floor, 0f, 0.5f);
                float top = EditorGUILayout.FloatField(new GUIContent("Scale top (T)", "The top of the colour scale. 0: the field's own largest value."), volume.FullScale);
                if (EditorGUI.EndChangeCheck())
                {
                    volume.Floor = floor;
                    volume.FullScale = top;
                    // What is left out decides how large the drawn box is: made anew.
                    FieldTools.Redraw();
                    SceneView.RepaintAll();
                }
            }
        }

        private void Probe()
        {
            PanelStyle.Header("Probe", "The field at one point: where the Scene view looks, or a point given in the detector's frame.");
            probeFollowsView = EditorGUILayout.ToggleLeft(new GUIContent("Where the Scene view looks", "Read the field at the point the Scene view turns about."), probeFollowsView);
            DetectorRenderer shown = null;
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
                if (renderer != null && renderer.LastReport != null && renderer.LastReport.Loaded) shown = renderer;
            if (probeFollowsView && shown != null && SceneView.lastActiveSceneView != null)
            {
                DetectorView view = shown.GetComponent<DetectorView>();
                if (view != null)
                {
                    Vector3 p = view.WorldToDetector.MultiplyPoint3x4(SceneView.lastActiveSceneView.pivot);
                    probeCm = p;
                }
            }
            using (new EditorGUI.DisabledScope(probeFollowsView))
                probeCm = EditorGUILayout.Vector3Field("At (cm, detector frame)", probeCm);
            IField field = FieldTools.Current;
            Vec3 b = field.At(new Vec3(probeCm.x, probeCm.y, probeCm.z));
            double r = Mathf.Sqrt(probeCm.x * probeCm.x + probeCm.y * probeCm.y);
            double radial = r > 1e-9 ? (b.X * probeCm.x + b.Y * probeCm.y) / r : 0;
            string place = $"At r = {r:F1} cm, z = {probeCm.z:F1} cm.";
            PanelStyle.ValueRow("B", $"({b.X:F4}, {b.Y:F4}, {b.Z:F4}) T", "Bx, By, Bz. " + place);
            PanelStyle.ValueRow("|B|, Br, Bz", $"{b.Magnitude:F4},  {radial:F4},  {b.Z:F4} T", "Its strength, and its parts across and along the axis. " + place);
            if (b.Magnitude > 1e-6)
                PanelStyle.ValueRow("Bending radius", $"{LorentzStepper.Radius(1.0, b.Magnitude, 1) / 100:F2} m at 1 GeV/c", "Of a 1 GeV/c particle moving across the field here.");
        }

        // The magnetic field: shown, and how — isolines (lines of equal |B|) with or without their values,
        // field lines (along B), a haze — and the description's magnets. Which field it is: the Field tab.
        public static void FieldRow()
        {
            ToolchainSettings.SavedField f = FieldTools.Settings;
            bool any = f.Source != FieldSource.None;
            bool hasMagnets = !string.IsNullOrEmpty(f.MagnetsPath) && FieldTools.Magnets != null && FieldTools.Magnets.Magnets.Count > 0;
            bool on = any && f.Show;
            bool haze = f.Look != (int)FieldLook.Isolines;
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Shown", any ? "Draw the magnetic field in the scene." : "No field is chosen: " + Where.ViewerField + ".", on, () => { f.Show = !f.Show; FieldTools.ApplyLook(); }, any),
                PanelStyle.Pill.Switch("Isolines", "Lines of equal |B| on the slice through the axis: closed contours, coloured by their value.", on && f.Isolines, () => { f.Isolines = !f.Isolines; FieldTools.ApplyLook(); }, on),
                PanelStyle.Pill.Switch("Values", "Each isoline's value (\"0.75 T\") written beside it.", on && f.Isolines && f.IsoLabels, () => { f.IsoLabels = !f.IsoLabels; FieldTools.ApplyLook(); }, on && f.Isolines),
                PanelStyle.Pill.Switch("Haze", "A faint volume, brighter where the field is stronger.", on && haze, () => { f.Look = haze ? (int)FieldLook.Isolines : (int)FieldLook.Both; FieldTools.ApplyLook(); }, on),
                PanelStyle.Pill.Switch("Magnets", hasMagnets ? "The beamline magnets of the detector description: in the field tracks follow, their regions drawn with their field in colour." : "No magnets file is chosen (" + Where.ViewerField + ").", hasMagnets && f.Magnets && f.ShowMagnets, () => { bool now = !(f.Magnets && f.ShowMagnets); f.Magnets = now; f.ShowMagnets = now; FieldTools.Apply(); }, hasMagnets),
            };
            // drawn in the Field section itself: what it points to is below it, not another place
            PanelStyle.Pills(new GUIContent("Drawn", "What of the magnetic field is drawn in the scene. Which field it is, its palette and the rest: below."), pills);
            if (on && f.Isolines)
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.PillIndent();
                    GUILayout.Label("isolines every", GUILayout.ExpandWidth(false));
                    float step = EditorGUILayout.FloatField(f.IsoStep, GUILayout.Width(44)); // the row fits a narrow window
                    GUILayout.Label("T", GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    if (!Mathf.Approximately(step, f.IsoStep) && step > 0) { f.IsoStep = step; FieldTools.ApplyLook(); }
                }
        }


        // Which field the gun fires through: none, a uniform one, or a map file. It is the user's,
        // and kept with their settings.
        public static void FieldSection()
        {
            ToolchainSettings.SavedField field = FieldTools.Settings;
            // first on its page: the Field row and its rule are above it
            PanelStyle.Header("Magnetic field", "Which field tracks follow: none, a uniform one, or a map file.", first: true);
            EditorGUI.BeginChangeCheck();
            field.Source = (FieldSource)EditorGUILayout.Popup(new GUIContent("Source", "Which field: none, a uniform one, or a map file. A geometry file carries no field: it is chosen here."), (int)field.Source, new[] { "None", "Uniform", "Map file" });
            if (field.Source == FieldSource.Uniform)
            {
                field.Tesla = EditorGUILayout.Slider(new GUIContent("Along +z (T)", "Negative: along −z (a solenoid wound the other way)."), (float)field.Tesla, -5f, 5f);
                field.Limited = EditorGUILayout.Toggle(new GUIContent("Only inside a cylinder", "Off: the same field everywhere — far beyond any real magnet."), field.Limited);
                using (new EditorGUI.DisabledScope(!field.Limited))
                {
                    field.RadiusCm = EditorGUILayout.DoubleField("Radius (cm)", field.RadiusCm);
                    field.HalfLengthCm = EditorGUILayout.DoubleField("Half length (cm)", field.HalfLengthCm);
                }
            }
            else if (field.Source == FieldSource.Map)
            {
                bool mapSet = !string.IsNullOrEmpty(field.MapPath);
                if (PanelStyle.FileRow(new GUIContent("File", "A table of r, z, Br, Bz or of x, y, z, Bx, By, Bz, one grid point a line."), field.MapPath ?? string.Empty, mapSet, mapSet && System.IO.File.Exists(field.MapPath), required: true) == PanelStyle.FileAsked.Choose)
                {
                    string start = string.IsNullOrEmpty(field.MapPath) ? Toolchain.VarDirectory : System.IO.Path.GetDirectoryName(field.MapPath);
                    string chosen = EditorUtility.OpenFilePanel("Field map", start, "");
                    if (!string.IsNullOrEmpty(chosen)) field.MapPath = chosen;
                }
                field.Scale = EditorGUILayout.Slider(new GUIContent("Scale", "Multiplies the whole map: −1 is the other polarity."), (float)field.Scale, -2f, 2f);
            }
            if (EditorGUI.EndChangeCheck()) FieldTools.Apply();
            if (field.Source == FieldSource.Map && FieldTools.Recent.Count > 0 && string.IsNullOrEmpty(field.MapPath))
            {
                PanelStyle.Group("Recent maps", "Maps used before: a click uses it again.");
                // a long name is cut rather than widening the window; the whole place is in the tooltip
                foreach (string recent in FieldTools.Recent)
                    if (GUILayout.Button(new GUIContent(System.IO.Path.GetFileName(recent), recent), EditorStyles.miniButton, GUILayout.MinWidth(0), GUILayout.ExpandWidth(false))) FieldTools.UseMap(recent, field.Scale);
            }
            if (FieldTools.Problem != null) PanelStyle.Warning(FieldTools.Problem);
            else if (field.Source != FieldSource.None)
            {
                // one short line; the file's full account and the field at telling places on pointing at it
                string description = FieldTools.Base.Description ?? string.Empty;
                string file = field.Source == FieldSource.Map && !string.IsNullOrEmpty(field.MapPath) ? System.IO.Path.GetFileName(field.MapPath) : null;
                string brief = file != null && description.StartsWith(file + ":") ? description.Substring(file.Length + 1).Trim() : description;
                int cut = brief.IndexOf(';');
                if (cut > 0) brief = brief.Substring(0, cut);
                PanelStyle.Note(brief, description + "\n\n" + FieldTools.Summary());
                if (field.Show)
                {
                    RootView.Rendering.FieldVolume volume = FieldTools.VolumeOnDetector();
                    if (volume != null) EventsWindow.ColourBar(volume.ScaleTop, "T", $"|B|, {RootView.Rendering.RootPalette.Name}");
                }
            }
            if (field.Source == FieldSource.Uniform && !field.Limited)
                PanelStyle.Note("This field has no end: limit it to a cylinder, or use a field map.", "A uniform field everywhere bends tracks the whole length of a beamline. A real solenoid's field ends with the magnet.");
            MagnetsSection(field);
        }

        // The magnets a detector description defines (a beamline's dipoles and quadrupoles), as DD4hep
        // evaluated them: added to the field above, each drawn as the region its field fills.
        private static void MagnetsSection(ToolchainSettings.SavedField field)
        {
            PanelStyle.Header("Magnets of the description",
                "The fields a DD4hep compact description defines — a beamline's dipoles and quadrupoles, each in its region, placed and tilted — evaluated by DD4hep itself " +
                "(Native~/share/dd4hep_fields.C, run where the experiment's software is: its header says how), so the numbers are those the experiment's simulation uses. " +
                "They are added to the field above for everything that follows tracks, and each is drawn as the region its field fills.");
            bool magnetsSet = !string.IsNullOrEmpty(field.MagnetsPath);
            PanelStyle.FileAsked asked = PanelStyle.FileRow(new GUIContent("File", "The fields file dd4hep_fields.C writes (JSON)."), field.MagnetsPath ?? string.Empty, magnetsSet, magnetsSet && System.IO.File.Exists(field.MagnetsPath), required: false, clearable: true);
            if (asked == PanelStyle.FileAsked.Choose)
            {
                string start = string.IsNullOrEmpty(field.MagnetsPath) ? System.IO.Path.Combine(Toolchain.VarDirectory, "data", "fields") : System.IO.Path.GetDirectoryName(field.MagnetsPath);
                string chosen = EditorUtility.OpenFilePanel("Fields of a detector description (dd4hep_fields.C)", start, "json");
                if (!string.IsNullOrEmpty(chosen)) FieldTools.UseMagnets(chosen, true);
            }
            else if (asked == PanelStyle.FileAsked.Clear) FieldTools.UseMagnets(null, false);
            if (string.IsNullOrEmpty(field.MagnetsPath)) return;
            if (FieldTools.MagnetsProblem != null)
            {
                PanelStyle.Warning(FieldTools.MagnetsProblem);
                return;
            }
            MagnetFields magnets = FieldTools.Magnets;
            if (magnets == null) return;
            EditorGUI.BeginChangeCheck();
            // a switch pressed changes GUI.changed, so the check below applies it as the toggles did
            PanelStyle.Pills(new GUIContent($"{magnets.Magnets.Count} magnets", "The magnets the file defines."), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("In the field", "Added to the field above: tracks followed, the probe, the plots of B.", field.Magnets, () => field.Magnets = !field.Magnets),
                PanelStyle.Pill.Switch("Regions shown", "Each magnet drawn in the scene as the region its field fills, coloured by what it is, with its name and strength.", field.ShowMagnets, () => field.ShowMagnets = !field.ShowMagnets),
            });
            if (EditorGUI.EndChangeCheck())
            {
                FieldTools.Apply();
                SceneView.RepaintAll();
            }
            double worst = magnets.Check(out int compared);
            string notDescribed = magnets.NotDescribed.Count > 0 ? $" · {magnets.NotDescribed.Count} not evaluated" : "";
            PanelStyle.Note((compared > 0 ? $"Agrees with DD4hep to {worst:G2} T" : "No DD4hep points to check against") + notDescribed,
                (compared > 0 ? $"Checked against DD4hep's own field at {compared} points inside the magnets (DD4hep's solenoid map at those points counted in its value, not in this one)." : "") +
                (magnets.NotDescribed.Count > 0 ? "\n\nNot evaluated — fields of a class of the experiment's own (a map), which RootView cannot compute from the file: " + string.Join(", ", magnets.NotDescribed) + ". A solenoid's map is chosen above instead." : ""));
        }
    }
}
