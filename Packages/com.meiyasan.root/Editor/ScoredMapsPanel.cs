using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using RootView.Bridge;
using RootView.Physics;
using RootView.Plots;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The ROOT Viewer's Maps section: a map of dose, fluence or the like, read from FLUKA's
    /// USRBIN (its binary output or its text), Geant4's command-based scoring (its CSV dump) or a ROOT
    /// histogram (TH2 / TH3, through the bridge), painted on the detector's surfaces and cut faces through
    /// a colour bar, with the value under the Scene view's pointer read out. What the quantity is and its
    /// unit are as the file says; the normalisation (a scale and what it is per) is the user's.
    /// </summary>
    [InitializeOnLoad]
    public static class ScoredMapsPanel
    {
        [Serializable]
        private sealed class Saved
        {
            public string File = string.Empty;
            public string Format = string.Empty;   // "fluka" | "geant4" | "root"
            public int Which;                       // which binning / histogram of the file
            public string RootObject = string.Empty;
            public int RootAxes;                    // a TH2: 0 x→z, y→r (an r–z map); 1 x→r, y→z; 2 x, y (a z = 0 slice)
            public bool Shown = true;
            public double Scale = 1;
            public string Normalisation = string.Empty;
            public string Unit = string.Empty;
            public double OriginX, OriginY, OriginZ;
            public bool MeshCylinder;
            public double HalfX = 100, HalfY = 100, HalfZ = 100;
            public ScoredLook Look = new ScoredLook();
        }

        private static string SettingsPath => Path.Combine(Toolchain.ProjectDirectory, "UserSettings", "RootView-scored.json");
        private static Saved saved;
        private static List<ScoredField> fields = new List<ScoredField>();
        private static List<string> rootList = new List<string>();
        private static string problem, readFile;

        /// <summary>The map shown now, if any (for checking over MCP).</summary>
        public static ScoredField Current => fields.Count > 0 && saved != null ? fields[Mathf.Clamp(saved.Which, 0, fields.Count - 1)] : null;
        /// <summary>The file the maps were read from, or empty.</summary>
        public static string MapFile { get { Load(); return saved.File; } }

        /// <summary>Whether the map shown is painted on the detector (it stays read either way).</summary>
        public static bool Painted
        {
            get { Load(); return saved.Shown; }
            set { Load(); if (saved.Shown == value) return; saved.Shown = value; Save(); Paint(false); }
        }

        /// <summary>The maps of the file read, by name (and quantity), in the file's order.</summary>
        public static List<string> MapNames
        {
            get
            {
                Load();
                var names = new List<string>();
                if (saved.Format == "root") names.AddRange(rootList);
                else foreach (ScoredField f in fields) names.Add(f.Name + (f.Quantity.Length > 0 ? "   (" + f.Quantity + ")" : ""));
                return names;
            }
        }

        /// <summary>Which of <see cref="MapNames"/> is shown; set to show another.</summary>
        public static int Which
        {
            get { Load(); return saved.Which; }
            set
            {
                Load();
                if (value == saved.Which) return;
                saved.Which = value;
                saved.Look.Low = 0;
                Save();
                if (saved.Format == "root") Read(); else Paint(true);
            }
        }

        /// <summary>The unit the map is shown in: the one given, else the file's.</summary>
        public static string Unit { get { Load(); return !string.IsNullOrEmpty(saved.Unit) ? saved.Unit : Current?.Unit ?? string.Empty; } }

        /// <summary>The value under the Scene view's pointer, and where (detector frame, cm), as last read.</summary>
        public static double ProbeValue { get; private set; } = double.NaN;
        public static double ProbeError { get; private set; } = double.NaN;
        public static Vec3 ProbePoint { get; private set; }
        public static string ProbePart { get; private set; }

        static ScoredMapsPanel()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // see ToolchainSettings.Save
            SceneView.duringSceneGui -= Probe;
            SceneView.duringSceneGui += Probe;
            // painted again after a reload, as it was
            // (not in batch mode — a build, a test run from the command line: nothing is looked at there)
            if (!Application.isBatchMode) EditorApplication.delayCall += () => { Load(); if (!string.IsNullOrEmpty(saved.File) && File.Exists(saved.File)) ReadSoon(); };
        }

        private static void Load()
        {
            if (saved != null) return;
            try { saved = File.Exists(SettingsPath) ? JsonUtility.FromJson<Saved>(File.ReadAllText(SettingsPath)) : null; }
            catch (Exception) { saved = null; }
            if (saved == null) saved = new Saved();
            if (saved.Look == null) saved.Look = new ScoredLook();
        }

        private static void Save()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            try { File.WriteAllText(SettingsPath, JsonUtility.ToJson(saved, true)); }
            catch (Exception e) { Debug.LogWarning("RootView: the scored map's settings were not saved: " + e.Message); }
        }

        private static string Guess(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".root") return "root";
            string head;
            try { using (var reader = new StreamReader(path)) { var buffer = new char[4096]; head = new string(buffer, 0, reader.Read(buffer, 0, buffer.Length)); } }
            catch (Exception) { return ext == ".csv" ? "geant4" : "fluka"; }
            if (head.Contains("# mesh name") || head.Contains("total(value)")) return "geant4";
            return "fluka";
        }

        // What a reading gathers, from a copy of the settings as they were when it began: nothing here is the
        // panel's own until Take, so the same reading runs on the main thread (Read) or beside it (ReadSoon).
        private sealed class Gathered
        {
            public Saved From;
            public int Which;
            public List<ScoredField> Fields = new List<ScoredField>();
            public List<string> RootList;
            public string Problem;
        }

        private static int reading; // which reading is the latest asked for: an older one that ends later is dropped

        /// <summary>Reads the chosen file (all its maps), paints the chosen one.</summary>
        public static void Read()
        {
            Load();
            reading++;
            Take(Gather(JsonUtility.FromJson<Saved>(JsonUtility.ToJson(saved)), RootAsker()));
        }

        /// <summary>
        /// The same without holding the editor: the file is read (and ROOT asked) beside the main thread, and
        /// the map painted when that is done. After a reload, when nobody asked and nobody should wait.
        /// </summary>
        public static void ReadSoon()
        {
            Load();
            int mine = ++reading;
            Saved from = JsonUtility.FromJson<Saved>(JsonUtility.ToJson(saved));
            Func<string[], BridgeResult> ask = RootAsker();
            System.Threading.Tasks.Task<Gathered> task = System.Threading.Tasks.Task.Run(() => Gather(from, ask));
            void Wait()
            {
                if (!task.IsCompleted) return;
                EditorApplication.update -= Wait;
                if (mine != reading || task.IsFaulted) return;
                Take(task.Result);
            }
            EditorApplication.update += Wait;
        }

        // How ROOT is asked, found here on the main thread; null where the bridge cannot read maps.
        private static Func<string[], BridgeResult> RootAsker()
        {
            if (saved.Format != "root" || !Toolchain.BridgeHas("scoredHist")) return null;
            string bridge = Toolchain.BridgePath;
            return arguments => BridgeClient.Run(bridge, arguments);
        }

        private static Gathered Gather(Saved from, Func<string[], BridgeResult> ask)
        {
            var g = new Gathered { From = from, Which = from.Which };
            try
            {
                if (from.Format == "root") ReadRoot(g, ask);
                else if (from.Format == "geant4")
                {
                    var mesh = new Geant4Scoring.Mesh { Cylinder = from.MeshCylinder, Half = new Vec3(from.HalfX, from.HalfY, from.HalfZ), Centre = new Vec3(from.OriginX, from.OriginY, from.OriginZ) };
                    ScoredField one = Geant4Scoring.Read(File.ReadAllText(from.File), mesh, Path.GetFileName(from.File), out g.Problem);
                    if (one != null) g.Fields.Add(one);
                }
                else
                {
                    // FLUKA's own (binary) output begins with a record of 116 to 128 bytes; its text conversion with letters
                    byte[] bytes = File.ReadAllBytes(from.File);
                    int first = bytes.Length >= 4 ? BitConverter.ToInt32(bytes, 0) : 0;
                    g.Fields = (first >= 116 && first <= 128
                        ? FlukaUsrbin.ReadBinary(bytes, Path.GetFileName(from.File), out g.Problem)
                        : FlukaUsrbin.Read(System.Text.Encoding.ASCII.GetString(bytes), Path.GetFileName(from.File), out g.Problem)) ?? new List<ScoredField>();
                }
            }
            catch (Exception e) { g.Problem = "could not be read: " + e.Message; }
            foreach (ScoredField f in g.Fields)
                if (from.Format != "geant4") f.Origin = new Vec3(from.OriginX, from.OriginY, from.OriginZ);
            return g;
        }

        // What was gathered becomes what the panel shows.
        private static void Take(Gathered g)
        {
            fields = g.Fields;
            problem = g.Problem;
            readFile = g.From.File;
            if (g.RootList != null) rootList = g.RootList;
            if (g.From.Format == "root" && g.RootList != null && g.RootList.Count > 0) saved.Which = g.Which;
            Paint(true);
        }

        // The file put away (the × on its row): what was read from it goes too, a ROOT file's list of maps and
        // what went wrong included, so that neither the page nor the band still offers its maps; a reading
        // still under way is dropped when it ends.
        private static void Close()
        {
            reading++;
            fields.Clear();
            rootList.Clear();
            problem = null;
            readFile = null;
            saved.File = string.Empty;
            Save();
            Paint(false);
        }

        private static void ReadRoot(Gathered g, Func<string[], BridgeResult> ask)
        {
            if (ask == null) { g.Problem = "the bridge to ROOT is not built, does not answer, or was built before it could read maps: " + Where.BuildBridge; return; }
            g.RootList = new List<string>();
            BridgeResult listed = ask(new[] { "scored", g.From.File });
                        if (listed.Json?["histograms"] is JArray all)
                foreach (JToken h in all) g.RootList.Add(h.Value<string>("path") + "   " + h.Value<string>("class") + "  \"" + h.Value<string>("title") + "\"");
            if (g.RootList.Count == 0) { g.Problem = listed.Error ?? "this file holds no TH2 or TH3"; return; }
            g.Which = Math.Max(0, Math.Min(g.From.Which, g.RootList.Count - 1));
            string path = ((JArray)listed.Json["histograms"])[g.Which].Value<string>("path");
            BridgeResult dumped = ask(new[] { "scored", g.From.File, "--object", path });
            JObject h2 = dumped.Json;
            if (h2 == null || h2["contents"] == null) { g.Problem = dumped.Error ?? "ROOT gave no bins for " + path; return; }
            double[] Edges(string axis) => h2[axis]?["edges"]?.ToObject<double[]>() ?? new[] { 0.0, 1.0 };
            float[] contents = h2["contents"].ToObject<float[]>(), errors = h2["errors"].ToObject<float[]>();
            int dims = h2.Value<int>("dimensions");
            var field = new ScoredField { Name = h2.Value<string>("title"), Quantity = h2.Value<string>("title"), Source = Path.GetFileName(g.From.File) + " (ROOT " + h2.Value<string>("class") + " " + path + ")" };
            if (field.Name.Length == 0) field.Name = path;
            if (dims == 3)
            {
                field.Grid = ScoredGrid.Cartesian;
                field.Edges0 = Edges("x"); field.Edges1 = Edges("y"); field.Edges2 = Edges("z");
                field.Values = contents;
            }
            else
            {
                double[] ex = Edges("x"), ey = Edges("y");
                int nx = ex.Length - 1, ny = ey.Length - 1;
                if (g.From.RootAxes == 2)
                {
                    // x and y, one slab through z = 0 a centimetre thick each way
                    field.Grid = ScoredGrid.Cartesian;
                    field.Edges0 = ex; field.Edges1 = ey; field.Edges2 = new[] { -1.0, 1.0 };
                    field.Values = contents;
                }
                else
                {
                    // an r–z map: the same at every φ; r along the histogram's y (0) or x (1)
                    bool rOnX = g.From.RootAxes == 1;
                    field.Grid = ScoredGrid.Cylindrical;
                    field.Edges0 = rOnX ? ex : ey;
                    field.Edges1 = ScoredField.Uniform(-Math.PI, Math.PI, 1);
                    field.Edges2 = rOnX ? ey : ex;
                    field.Values = new float[contents.Length];
                    var rel = new float[contents.Length];
                    for (int j = 0; j < ny; j++)
                        for (int i = 0; i < nx; i++)
                        {
                            int from = i + nx * j, r = rOnX ? i : j, z = rOnX ? j : i;
                            int to = field.Index(r, 0, z);
                            field.Values[to] = contents[from];
                            rel[to] = contents[from] != 0 ? Math.Abs(errors[from] / contents[from]) : float.NaN;
                        }
                    field.Errors = rel;
                }
            }
            if (field.Errors == null && errors.Length == field.Cells)
            {
                field.Errors = new float[errors.Length];
                for (int i = 0; i < errors.Length; i++) field.Errors[i] = field.Values[i] != 0 ? Math.Abs(errors[i] / field.Values[i]) : float.NaN;
            }
            g.Problem = field.Check();
            if (g.Problem == null) g.Fields.Add(field);
        }

        private static void Paint(bool newMap)
        {
            ScoredField f = Current;
            if (f != null)
            {
                f.Scale = saved.Scale != 0 ? saved.Scale : 1;
                f.Normalisation = saved.Normalisation;
                if (!string.IsNullOrEmpty(saved.Unit)) f.Unit = saved.Unit;
                if (newMap && saved.Look.Low <= 0 || newMap && !(saved.Look.High > saved.Look.Low))
                {
                    f.Range(out double low, out double high);
                    saved.Look.Low = double.IsInfinity(low) ? 1e-6 : low;
                    saved.Look.High = double.IsInfinity(high) || high <= low ? saved.Look.Low * 10 : high;
                }
            }
            if (f != null && saved.Shown) ScoredMaps.Show(f, saved.Look);
            else ScoredMaps.Hide();
            SceneView.RepaintAll();
        }

        /// <summary>
        /// The Viewer's Maps section. Its everyday rows: the file, which of its maps, the colour bar and the
        /// value under the pointer. Behind Expand: how the file is read, the scale and the bar's settings, the
        /// map per part, a slice and a profile. Whether the map is painted is the eye on the section's bar
        /// (<see cref="Painted"/>). Drawn anywhere but a window's section, all of it.
        /// </summary>
        public static void Draw()
        {
            Load();
            bool fileSet = !string.IsNullOrEmpty(saved.File), fileThere = fileSet && File.Exists(saved.File);
            if (RootViewWindow.Everyday)
            {
                switch (PanelStyle.FileRow(new GUIContent("File", "FLUKA USRBIN, its binary output or its text (usbrea or flair), a Geant4 scoring dump (/score/dumpQuantityToFile), or a ROOT file of TH2/TH3 maps."), saved.File, fileSet, fileThere, required: false, clearable: true))
                {
                    case PanelStyle.FileAsked.Choose:
                    {
                        string picked = EditorUtility.OpenFilePanelWithFilters("A scored map", fileSet ? Path.GetDirectoryName(saved.File) : "",
                            new[] { "Scored maps", "txt,lis,dat,csv,root,bnn,usrbin", "All files", "*" });
                        if (!string.IsNullOrEmpty(picked)) { saved.File = picked; saved.Format = Guess(picked); saved.Which = 0; saved.Look.Low = 0; Save(); Read(); }
                        GUIUtility.ExitGUI();
                        break;
                    }
                    case PanelStyle.FileAsked.Clear:
                        Close();
                        GUIUtility.ExitGUI();
                        break;
                }
            }
            if (RootViewWindow.More)
            {
                // how the file is read: kept as it is changed, and used by the next reading
                EditorGUI.BeginChangeCheck();
                string[] formats = { "fluka", "geant4", "root" };
                string[] formatNames = { "FLUKA USRBIN (binary, or its text)", "Geant4 scoring (CSV)", "ROOT histogram (TH2, TH3)" };
                int format = Mathf.Max(0, Array.IndexOf(formats, saved.Format));
                format = EditorGUILayout.Popup(new GUIContent("Read as", "Found from the file; change it if it was taken for the wrong kind."), format, formatNames);
                saved.Format = formats[format];
                if (saved.Format == "geant4")
                {
                    PanelStyle.Note("Give the mesh as it was given to /score/create.", "A Geant4 dump does not say where its mesh is or how large.");
                    saved.MeshCylinder = EditorGUILayout.Popup(new GUIContent("Mesh", "The scoring mesh's shape: a box (/score/create/boxMesh) or a cylinder along z (/score/create/cylinderMesh)."), saved.MeshCylinder ? 1 : 0, new[] { "box (boxMesh)", "cylinder (cylinderMesh)" }) == 1;
                    if (saved.MeshCylinder)
                    {
                        saved.HalfX = EditorGUILayout.DoubleField(new GUIContent("Radius (cm)", "The cylinder's radius, as given to /score/mesh/cylinderSize."), saved.HalfX);
                        saved.HalfZ = EditorGUILayout.DoubleField(new GUIContent("Half-length along z (cm)", "Half the cylinder's length, as given to /score/mesh/cylinderSize."), saved.HalfZ);
                    }
                    else
                    {
                        Vector3 half = EditorGUILayout.Vector3Field(new GUIContent("Half-lengths (cm)", "Half the box's size along x, y and z, as given to /score/mesh/boxSize."), new Vector3((float)saved.HalfX, (float)saved.HalfY, (float)saved.HalfZ));
                        saved.HalfX = half.x; saved.HalfY = half.y; saved.HalfZ = half.z;
                    }
                }
                Vector3 origin = EditorGUILayout.Vector3Field(new GUIContent(saved.Format == "geant4" ? "Mesh centre (cm)" : "Grid origin (cm)", "Where the map's own origin is in the detector's frame. A map scored in another frame shows as dose lying beside the part: this puts it right."),
                    new Vector3((float)saved.OriginX, (float)saved.OriginY, (float)saved.OriginZ));
                saved.OriginX = origin.x; saved.OriginY = origin.y; saved.OriginZ = origin.z;
                if (saved.Format == "root")
                    saved.RootAxes = EditorGUILayout.Popup(new GUIContent("A TH2's axes", "What a two-dimensional histogram's axes are; read from its axis titles if in doubt. A TH3's are x, y, z."), saved.RootAxes, new[] { "x is z, y is r (an r–z map)", "x is r, y is z (an r–z map)", "x and y (a slice at z = 0)" });
                if (EditorGUI.EndChangeCheck()) Save();
                using (new EditorGUI.DisabledScope(!fileThere))
                    if (GUILayout.Button(new GUIContent(fields.Count > 0 && readFile == saved.File ? "Read again" : "Read", "Reads the file as set above: after a change to how it is read, or to the file itself."), GUILayout.ExpandWidth(false)))
                    {
                        Save();
                        Read();
                        GUIUtility.ExitGUI();
                    }
            }
            if (RootViewWindow.Everyday && problem != null)
            {
                // with maps read, what is left is a remark on them; with none, the reason there are none
                if (fields.Count > 0) PanelStyle.Note(problem);
                else PanelStyle.Warning(problem, "How the file is read, and Read again, are behind Expand.");
            }

            if (RootViewWindow.Everyday)
            {
                // which map of the file: another one is drawn from its own layout pass
                List<string> names = MapNames;
                if (names.Count > 1)
                {
                    int was = saved.Which;
                    Which = EditorGUILayout.Popup(new GUIContent("Map", "Which of the file's maps is shown."), Mathf.Clamp(saved.Which, 0, names.Count - 1), names.ToArray());
                    if (saved.Which != was) GUIUtility.ExitGUI();
                }
            }
            ScoredField shown = Current;
            if (shown == null)
            {
                if (RootViewWindow.Everyday && !fileSet) PanelStyle.Note("No map read.", "A map read here is painted on the detector, and its cells are read out under the Scene view's pointer.");
                return;
            }

            if (RootViewWindow.More)
            {
                // what it is: one line, the rest on pointing at it
                string grid = shown.Grid == ScoredGrid.Cartesian
                    ? $"x {shown.Edges0[0]:G4} … {shown.Edges0[shown.N0]:G4}, y {shown.Edges1[0]:G4} … {shown.Edges1[shown.N1]:G4}, z {shown.Edges2[0]:G4} … {shown.Edges2[shown.N2]:G4} cm"
                    : $"r {shown.Edges0[0]:G4} … {shown.Edges0[shown.N0]:G4} cm, φ {shown.N1} bin{(shown.N1 == 1 ? "" : "s")}, z {shown.Edges2[0]:G4} … {shown.Edges2[shown.N2]:G4} cm";
                PanelStyle.Note($"{shown.Name}: {shown.N0} × {shown.N1} × {shown.N2} cells ({(shown.Grid == ScoredGrid.Cartesian ? "x y z" : "r φ z")}).",
                                $"{grid}. {shown.Source}." +
                                (shown.Errors != null ? " Statistical errors: in the file." : " Statistical errors: unknown (the file has none).") +
                                (ScoredMaps.Resampled ? " Its bins are not uniform: laid on a finer uniform grid for drawing, nearest cell." : ""));

                EditorGUI.BeginChangeCheck();
                using (new EditorGUILayout.HorizontalScope())
                {
                    saved.Scale = EditorGUILayout.DoubleField(new GUIContent("Scale", "What a stored value is multiplied by: to go from per primary to per fb⁻¹, per year … Beside it, what the value is then per (\"per year\"), written after the unit."), saved.Scale);
                    saved.Normalisation = EditorGUILayout.TextField(saved.Normalisation, GUILayout.MinWidth(60));
                }
                // only a unit typed here is kept: the file's is shown, not copied into the settings, so that the
                // everyday rows read the same whether or not these were drawn, and each map keeps its own
                string unit = Unit;
                string typed = EditorGUILayout.TextField(new GUIContent("Unit", "As the file states it, or as you know it (FLUKA's text output does not state one)."), unit);
                if (typed != unit) saved.Unit = typed;
                saved.Look.Log = EditorGUILayout.Popup(new GUIContent("Colour bar", "How values are spread along the bar: logarithmic, for values that span decades as dose and fluence do, or linear."), saved.Look.Log ? 0 : 1, new[] { "logarithmic", "linear" }) == 0;
                using (new EditorGUILayout.HorizontalScope())
                {
                    saved.Look.Low = EditorGUILayout.DoubleField(new GUIContent("From", "The colour bar's two ends, in the unit shown. Below the first, a surface keeps its own colour."), saved.Look.Low);
                    saved.Look.High = EditorGUILayout.DoubleField(saved.Look.High, GUILayout.MinWidth(60));
                    if (PanelStyle.RowButton("Data", "The bar's ends from the map's own smallest value above zero and largest."))
                    {
                        shown.Range(out double low, out double high);
                        saved.Look.Low = low; saved.Look.High = high;
                        GUI.changed = true;
                    }
                }
                saved.Look.Opacity = EditorGUILayout.Slider(new GUIContent("Paint", "How much of a surface's own colour the map replaces."), saved.Look.Opacity, 0f, 1f);
                saved.Look.Contours = EditorGUILayout.IntSlider(new GUIContent(saved.Look.Log ? "Contours per decade" : "Contours", "Lines of equal value on the surfaces and cut faces — the 1 kGy line and its like: so many per decade on a logarithmic bar, across the bar on a linear one. 0: none."), saved.Look.Contours, 0, 10);
                if (EditorGUI.EndChangeCheck()) { Save(); Paint(false); }
            }
            if (RootViewWindow.Everyday)
            {
                ColourBar(shown);
                // the value under the pointer, with the map it reads: read only while the map is painted, which
                // the eye on the section's bar switches (no row of the page does)
                string unit = Unit;
                if (!saved.Shown) PanelStyle.Note("The map is not painted: the eye on this bar paints it.", "While it is painted, pointing at the detector in the Scene view reads a cell out here and beside the pointer.");
                else if (double.IsNaN(ProbeValue)) PanelStyle.Note("Point at the detector in the Scene view to read a cell.", "The value of the cell there is read out here and beside the pointer.");
                else PanelStyle.Note($"Under the pointer: {ProbeValue:G4}" + (unit.Length > 0 ? " " + unit : "") + (double.IsNaN(ProbeError) ? ", error unknown" : $" ± {100 * ProbeError:0.#} %"),
                                     $"{ProbePart ?? "The detector"}, at x {ProbePoint.X:0.#}, y {ProbePoint.Y:0.#}, z {ProbePoint.Z:0.#} cm.");
            }
            if (RootViewWindow.More)
            {
                PanelStyle.Note("A cell across two materials holds their average.", "A grid knows nothing of materials: a cell straddling steel and air holds their average. The map is placed by the frame it declares (and the origin above); dose beside a part means the frames differ. On an exploded view the map is painted where the parts are drawn, not where they belong.");
                PerPart(shown);
                SliceAndProfile(shown);
            }
        }

        // ---- per part ------------------------------------------------------------------------------
        private static List<ScoredParts.Row> parts;
        private static ScoredField partsOf;
        private static int partsStep, partsOutside;
        private static double partsMs;
        private static Vector2 partsScroll;
        private const float PartColumn = 58f; // "1.23E+04" in the small font, three abreast in a docked window

        private static void PerPart(ScoredField shown)
        {
            PanelStyle.Header("Per part", "The map over each part of the detector: the mean (by volume), the largest value, and the integral (value × volume). A cell counts for the part whose smallest volume's box holds its middle.");
            DetectorRenderer detector = null;
            foreach (DetectorRenderer r in DetectorRenderer.All) if (r != null && r.Bundle != null) { detector = r; break; }
            if (detector == null) { EventsWindow.NoDetector("No detector is shown: the map is worked out over its parts."); return; }
            if (GUILayout.Button(new GUIContent(partsOf == shown ? "Work it out again" : "Work it out for each part", "Works the map out over each part of the detector shown: its mean, its largest value and its integral."), GUILayout.ExpandWidth(false)))
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                parts = ScoredParts.Of(shown, detector, 200000, out partsStep, out partsOutside);
                partsMs = watch.Elapsed.TotalMilliseconds;
                partsOf = shown;
            }
            if (partsOf != shown || parts == null) return;
            PanelStyle.Note($"{parts.Count} parts, in {partsMs:0} ms.", (partsStep > 1 ? $"Every {partsStep}th cell along each axis sampled" : "Every cell sampled") +
                            (partsOutside > 0 ? $"; {partsOutside:N0} samples in no part (outside the detector or in the world's air)" : "") + ".");
            // the part's name takes what is left and is cut at its end; the numbers keep one narrow column each
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Part", PanelStyle.ColumnTitle, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                GUILayout.Label("Mean", PanelStyle.ColumnTitleRight, GUILayout.Width(PartColumn));
                GUILayout.Label("Largest", PanelStyle.ColumnTitleRight, GUILayout.Width(PartColumn));
                GUILayout.Label("Integral", PanelStyle.ColumnTitleRight, GUILayout.Width(PartColumn));
            }
            partsScroll = EditorGUILayout.BeginScrollView(partsScroll, GUILayout.Height(Mathf.Min(220f, 18f * parts.Count + 6f)));
            foreach (ScoredParts.Row row in parts)
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent(row.Name, $"{row.Name}: {row.Cells:N0} cells sampled, {row.Volume / 1e6:G3} m³. Click: pick the part out."), PanelStyle.Clipped, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true)))
                        DetectorLabels.Pick(detector, row.Subsystem, -1);
                    GUILayout.Label(row.Mean.ToString("G3"), PanelStyle.MiniRight, GUILayout.Width(PartColumn));
                    GUILayout.Label(row.Max.ToString("G3"), PanelStyle.MiniRight, GUILayout.Width(PartColumn));
                    GUILayout.Label(row.Integral.ToString("G3"), PanelStyle.MiniRight, GUILayout.Width(PartColumn));
                }
            EditorGUILayout.EndScrollView();
            PanelStyle.Note($"In {(string.IsNullOrEmpty(Unit) ? "the map's unit" : Unit)} {saved.Normalisation}; the integral times cm³.");
        }

        // ---- a slice and a profile, as plots -------------------------------------------------------
        private static readonly PlotPainter slicePainter = new PlotPainter { Statistics = false, LogZ = true };
        private static readonly PlotPainter profilePainter = new PlotPainter { Statistics = false, LogY = true };
        private static int slicePlane; // Cartesian: 0 x–y at z, 1 z–x at y, 2 z–y at x; cylindrical: 0 z–r (at φ)
        private static float slicePosition = 0.5f, profileAt = 0.5f;

        private static void SliceAndProfile(ScoredField f)
        {
            PanelStyle.Header("Slice and profile", "The map's cells on a plane through the grid, as a TH2 (COLZ), and along a line, as a TH1 — the plots ROOT would draw of it.");
            bool cyl = f.Grid == ScoredGrid.Cylindrical;
            string[] planes = cyl ? new[] { "z–r" } : new[] { "x–y (across the beam)", "z–x (along it, seen from above)", "z–y (along it, from the side)" };
            using (new EditorGUILayout.HorizontalScope())
            {
                slicePlane = Mathf.Clamp(EditorGUILayout.Popup(slicePlane, planes, GUILayout.MinWidth(0)), 0, planes.Length - 1);
                if (!cyl || f.N1 > 1) slicePosition = EditorGUILayout.Slider(slicePosition, 0f, 1f);
            }
            // the axes of the plane (a, b) and the one across it (c), as axis numbers 0, 1, 2
            int a = cyl ? 2 : slicePlane == 0 ? 0 : 2, b = cyl ? 0 : slicePlane == 0 ? 1 : slicePlane == 1 ? 0 : 1, c = 3 - a - b;
            double[][] edges = { f.Edges0, f.Edges1, f.Edges2 };
            int[] n = { f.N0, f.N1, f.N2 };
            int across = Mathf.Clamp((int)(slicePosition * n[c]), 0, n[c] - 1);
            string[] names = cyl ? new[] { "r", "φ", "z" } : new[] { "x", "y", "z" };
            string[] units = cyl ? new[] { "cm", "rad", "cm" } : new[] { "cm", "cm", "cm" };
            var slice = new Hist2D("slice", new Binning(n[a], edges[a][0], edges[a][n[a]]), new Binning(n[b], edges[b][0], edges[b][n[b]]))
            {
                Title = $"{f.Name} at {names[c]} = {0.5 * (edges[c][across] + edges[c][across + 1]):G4} {units[c]}",
                XLabel = $"{names[a]} [{units[a]}]", YLabel = $"{names[b]} [{units[b]}]",
            };
            int[] index = new int[3];
            index[c] = across;
            for (int i = 0; i < n[a]; i++)
                for (int j = 0; j < n[b]; j++)
                {
                    index[a] = i; index[b] = j;
                    float v = f.Values[f.Index(index[0], index[1], index[2])];
                    if (v > 0) slice.Fill(0.5 * (edges[a][i] + edges[a][i + 1]), 0.5 * (edges[b][j] + edges[b][j + 1]), v * f.Scale);
                }
            slicePainter.Draw(GUILayoutUtility.GetRect(100f, 230f, GUILayout.ExpandWidth(true)), slice);
            if (Mathf.Abs(f.N0 * f.N1 * f.N2) > 0 && !UniformAll(f)) PanelStyle.Note("The grid's bins are not uniform: drawn on uniform bins, each value at its cell's middle.");
            // the profile: along the plane's first axis, at a place along its second
            profileAt = EditorGUILayout.Slider(new GUIContent($"Profile along {names[a]}, at {names[b]}", $"Where along {names[b]} the profile is taken, from one end of the grid (0) to the other (1)."), profileAt, 0f, 1f);
            int at = Mathf.Clamp((int)(profileAt * n[b]), 0, n[b] - 1);
            var profile = new Hist1D("profile", new Binning(n[a], edges[a][0], edges[a][n[a]]))
            {
                Title = $"{f.Name} along {names[a]}, at {names[b]} = {0.5 * (edges[b][at] + edges[b][at + 1]):G4} {units[b]}, {names[c]} = {0.5 * (edges[c][across] + edges[c][across + 1]):G4} {units[c]}",
                XLabel = $"{names[a]} [{units[a]}]", YLabel = string.IsNullOrEmpty(Unit) ? "value" : Unit,
            };
            index[b] = at;
            for (int i = 0; i < n[a]; i++) { index[a] = i; profile.Fill(0.5 * (edges[a][i] + edges[a][i + 1]), f.Values[f.Index(index[0], index[1], index[2])] * f.Scale); }
            profilePainter.Draw(GUILayoutUtility.GetRect(100f, 190f, GUILayout.ExpandWidth(true)), profile);
            PanelStyle.Pills(new GUIContent("Log scale", "Which plots are drawn on a logarithmic scale."), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Slice", "The slice's colours (z) on a logarithmic scale.", slicePainter.LogZ, () => slicePainter.LogZ = !slicePainter.LogZ),
                PanelStyle.Pill.Switch("Profile", "The profile's values (y) on a logarithmic scale.", profilePainter.LogY, () => profilePainter.LogY = !profilePainter.LogY),
            });
        }

        private static bool UniformAll(ScoredField f)
        {
            foreach (double[] e in new[] { f.Edges0, f.Edges1, f.Edges2 })
            {
                double step = (e[e.Length - 1] - e[0]) / (e.Length - 1);
                for (int i = 1; i < e.Length; i++) if (Math.Abs(e[i] - e[0] - i * step) > 1e-6 * Math.Abs(step)) return false;
            }
            return true;
        }

        private static void ColourBar(ScoredField shown)
        {
            Rect bar = GUILayoutUtility.GetRect(100f, 14f, GUILayout.ExpandWidth(true));
            bar.xMin += 4; bar.xMax -= 4;
            if (UnityEngine.Event.current.type == EventType.Repaint) GUI.DrawTexture(bar, RootPalette.Ramp, ScaleMode.StretchToFill);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{saved.Look.Low:G3}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label((saved.Look.Log ? "log  " : "") + (string.IsNullOrEmpty(Unit) ? "" : Unit + " ") + saved.Normalisation, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{saved.Look.High:G3}", EditorStyles.miniLabel);
            }
        }

        // The cell under the Scene view's pointer: the detector picked there (through the cuts), its point
        // looked up in the map. Also written beside the pointer.
        private static void Probe(SceneView view)
        {
            ScoredField f = ScoredMaps.Shown;
            if (f == null) { ProbeValue = double.NaN; return; }
            UnityEngine.Event e = UnityEngine.Event.current;
            if (e.type == EventType.MouseMove)
            {
                Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                if (DetectorSceneInput.TryPick(view.camera, ray, out Vector3 _, out DetectorRenderer met, out DetectorRenderer.Hit hit))
                {
                    ProbePoint = hit.Point;
                    ProbeValue = f.ValueAt(hit.Point);
                    ProbeError = f.ErrorAt(hit.Point);
                    ProbePart = met != null && hit.Subsystem >= 0 && hit.Subsystem < met.Subsystems.Count ? met.Subsystems[hit.Subsystem].Name : null;
                }
                else ProbeValue = double.NaN;
                view.Repaint();
            }
            if (e.type == EventType.Repaint && !double.IsNaN(ProbeValue))
            {
                Handles.BeginGUI();
                // a map is painted, so the settings are loaded: the unit given, else the file's
                string unit = Unit;
                var text = new GUIContent($"{ProbeValue:G4}" + (unit.Length > 0 ? " " + unit : "") + (double.IsNaN(ProbeError) ? "" : $" ± {100 * ProbeError:0.#} %"));
                Vector2 size = EditorStyles.helpBox.CalcSize(text);
                GUI.Label(new Rect(e.mousePosition.x + 16, e.mousePosition.y + 12, size.x + 4, size.y), text, EditorStyles.helpBox);
                Handles.EndGUI();
            }
        }
    }
}
