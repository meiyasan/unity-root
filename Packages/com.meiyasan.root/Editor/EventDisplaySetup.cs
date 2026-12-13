using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// An experiment's setup, whole, in one file: the scene's files (geometry, field, events), the
    /// generation (the particle gun), the simulation (Geant4's settings) and the reconstruction (what
    /// the experiment's <see cref="EventDisplay"/> declares). Saved in a Setups folder beside the
    /// experiment's own class, chosen from a menu, and taken to or from another project as that one file
    /// (written from Writer > Settings, taken in by Import…).
    /// </summary>
    public static class EventDisplaySetup
    {
        public const string Ending = ".setup.json";
        private const int Format = 1;

        /// <summary>How the last move went, in a line.</summary>
        public static string Status { get; private set; } = string.Empty;
        public static bool LastFailed { get; private set; }

        private static string ChosenKey => "RootView.Setup:" + Application.dataPath + ":" + (ExperimentScene.OfActiveScene()?.Experiment ?? string.Empty);

        /// <summary>The name of the setup last chosen or saved in this scene's experiment; empty: none.</summary>
        public static string Chosen
        {
            get => EditorPrefs.GetString(ChosenKey, string.Empty);
            private set => EditorPrefs.SetString(ChosenKey, value ?? string.Empty);
        }

        /// <summary>Where the experiment's setups are kept: beside its display's class, else under Assets/&lt;experiment&gt;/.</summary>
        public static string Folder
        {
            get
            {
                ExperimentScene scene = ExperimentScene.OfActiveScene();
                if (scene == null) return null;
                string home = null;
                EventDisplay display = EventDisplay.OfActiveScene();
                if (display != null)
                {
                    string script = AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(display));
                    if (!string.IsNullOrEmpty(script) && script.StartsWith("Assets/", StringComparison.Ordinal)) home = Path.GetDirectoryName(script);
                }
                if (home == null) home = Path.Combine("Assets", Safe(scene.Experiment));
                return Path.Combine(Toolchain.ProjectDirectory, home, "Setups");
            }
        }

        private static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
            return string.IsNullOrWhiteSpace(name) ? "Experiment" : name.Trim();
        }

        private static string FileOf(string name) => Path.Combine(Folder, Safe(name) + Ending);

        /// <summary>The names of the setups saved for this scene's experiment.</summary>
        public static List<string> Saved()
        {
            var names = new List<string>();
            string folder = Folder;
            if (folder == null || !Directory.Exists(folder)) return names;
            foreach (string file in Directory.GetFiles(folder, "*" + Ending))
            {
                string name = Path.GetFileName(file);
                names.Add(name.Substring(0, name.Length - Ending.Length));
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        /// <summary>The setup in use, as it would be written.</summary>
        public static string Current()
        {
            ExperimentScene scene = ExperimentScene.OfActiveScene();
            if (scene == null) return null;
            var all = new JObject
            {
                ["rootViewSetup"] = Format,
                ["experiment"] = scene.Experiment,
                ["scene"] = JObject.Parse(JsonUtility.ToJson(scene)),
                ["generation"] = JObject.Parse(JsonUtility.ToJson(EventTools.FireSettings)),
                ["simulation"] = JObject.FromObject(Geant4Tools.Settings),
            };
            // where a Read has got to in the file is the session's, not the setup's
            (all["generation"] as JObject)?.Remove(nameof(EventTools.FireSetup.GenerationEntry));
            EventDisplay display = EventDisplay.OfActiveScene();
            if (display != null)
            {
                all["display"] = display.GetType().FullName;
                all["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display));
            }
            return all.ToString(Formatting.Indented);
        }

        /// <summary>Whether what is in use is no longer what the chosen setup's file says.</summary>
        public static bool Changed
        {
            get
            {
                string name = Chosen;
                if (string.IsNullOrEmpty(name)) return false;
                double now = EditorApplication.timeSinceStartup;
                if (now - comparedAt < 1.0) return changed;
                comparedAt = now;
                try
                {
                    string file = FileOf(name);
                    EventDisplay display = EventDisplay.OfActiveScene();
                    changed = !File.Exists(file) || Differs(JObject.Parse(File.ReadAllText(file)), JObject.Parse(Current()),
                        ExperimentScene.OfActiveScene()?.GetType(), display?.GetType(), display?.DefaultCommand, display?.FormerDefaultCommands, display?.Steps);
                }
                catch (Exception) { changed = true; }
                return changed;
            }
        }

        /// <summary>
        /// Whether what is in use (<paramref name="now"/>) is no longer what a setup's file says
        /// (<paramref name="saved"/>). The seeds move on with every run: a setup is not changed for that,
        /// nor for a setting saved under the name it had then, nor for one taken away since; a setup saved
        /// before commands were kept has the experiment's own, and one saved before variables were kept has
        /// none of the user's. A command that is the experiment's own (<paramref name="defaultCommand"/>, as
        /// the settings in use make it, or one of before, <paramref name="formerCommands"/>) but for its layout is the experiment's.
        /// A setup saved before steps were kept has the experiment's steps; what is kept of a step that keeps nothing
        /// (not switched off, and no line or the step's own of <paramref name="steps"/>, but for its layout) is not a change.
        /// Nor is a setting added since the setup was saved, while it holds what it is made with (<paramref name="defaults"/>,
        /// by part; null: <see cref="Defaults"/>) or, where that is not known, nothing (an empty file or text, 0, false, an
        /// empty list): the setup says nothing of it, and nothing is set; given another value, it is a change, to save.
        /// </summary>
        public static bool Differs(JObject saved, JObject now, Type sceneType, Type displayType, string defaultCommand = null, IEnumerable<string> formerCommands = null, IReadOnlyList<PipelineStep> steps = null, JObject defaults = null)
        {
            saved = Compared((JObject)saved.DeepClone(), sceneType, displayType, defaultCommand, formerCommands, steps);
            now = Compared((JObject)now.DeepClone(), sceneType, displayType, defaultCommand, formerCommands, steps);
            defaults = defaults ?? Defaults();
            foreach (JProperty part in now.Properties())
                if (part.Value is JObject inUse && saved[part.Name] is JObject said)
                {
                    // taken away since
                    foreach (JProperty setting in new List<JProperty>(said.Properties()))
                        if (inUse[setting.Name] == null) setting.Remove();
                    // added since, holding what it is made with (else, where that is not known, nothing)
                    JObject fresh = defaults[part.Name] as JObject;
                    foreach (JProperty setting in new List<JProperty>(inUse.Properties()))
                    {
                        if (said[setting.Name] != null) continue;
                        JToken made = fresh?[setting.Name];
                        if (made != null ? JToken.DeepEquals(made, setting.Value) : HoldsNothing(setting.Value)) setting.Remove();
                    }
                }
            return !JToken.DeepEquals(saved, now);
        }

        /// <summary>
        /// The settings of the generation and the simulation as they are made fresh, as <see cref="Current"/> writes them (a
        /// new <see cref="EventTools.FireSetup"/>, a new <see cref="ToolchainSettings.SavedGeant4"/>): what a setting added
        /// since a setup was saved holds until it is set, which is no change of the setup (<see cref="Differs"/>). A part that
        /// cannot be made here is left out (the generation needs Unity's engine).
        /// </summary>
        public static JObject Defaults()
        {
            var made = new JObject();
            try
            {
                made["generation"] = FreshGeneration();
            }
            catch (Exception)
            {
                // outside Unity's engine: JsonUtility cannot run
            }
            made["simulation"] = JObject.FromObject(new ToolchainSettings.SavedGeant4());
            return made;
        }

        // A new FireSetup as Current() writes it (on its own, so that a JsonUtility that cannot run fails within the try).
        private static JObject FreshGeneration() => JObject.Parse(JsonUtility.ToJson(new EventTools.FireSetup()));

        // Whether a setting's value holds nothing: null, an empty text, 0, false, an empty list or object.
        private static bool HoldsNothing(JToken value)
        {
            switch (value?.Type)
            {
                case null:
                case JTokenType.Null:
                case JTokenType.Undefined:
                    return true;
                case JTokenType.String:
                    return string.IsNullOrEmpty(value.Value<string>());
                case JTokenType.Integer:
                    return value.ToString(Formatting.None) == "0";
                case JTokenType.Float:
                    return value.Value<double>() == 0;
                case JTokenType.Boolean:
                    return !value.Value<bool>();
                case JTokenType.Array:
                case JTokenType.Object:
                    return !value.HasValues;
                default:
                    return false;
            }
        }

        private static JObject Compared(JObject all, Type sceneType, Type displayType, string defaultCommand, IEnumerable<string> formerCommands, IReadOnlyList<PipelineStep> steps)
        {
            if (all["scene"] is JObject sceneSaid && sceneType != null)
                all["scene"] = UnderNamesOfNow(sceneSaid, sceneType);
            if (all["reconstruction"] is JObject displaySaid && displayType != null)
            {
                JObject said = ForDisplay(displaySaid, displayType);
                // the settings being the same, so is the experiment's command: one saved laid out otherwise is it
                string command = said[EventDisplay.CommandField]?.Type == JTokenType.String ? said.Value<string>(EventDisplay.CommandField) : null;
                if (command != null && (string.IsNullOrWhiteSpace(command) || EventDisplay.IsDefault(command, defaultCommand, formerCommands)))
                    said[EventDisplay.CommandField] = string.Empty;
                if (said[EventDisplay.StepsField] is JArray kept) KeptSteps(kept, steps);
                all["reconstruction"] = said;
            }
            (all["generation"] as JObject)?.Remove(nameof(EventTools.FireSetup.Seed));
            (all["generation"] as JObject)?.Remove(nameof(EventTools.FireSetup.GenerationEntry));
            (all["simulation"] as JObject)?.Remove("seed");
            return all;
        }

        // What is kept of the steps, as it is compared: each entry as EachKept leaves it, in the steps' order whatever order
        // they were kept in (entries of steps not given after them, by their ids).
        private static void KeptSteps(JArray kept, IReadOnlyList<PipelineStep> steps)
        {
            EachKept(kept, steps);
            var entries = new List<(JToken Entry, int Place, string Id, int At)>();
            for (int i = 0; i < kept.Count; i++)
            {
                string id = kept[i][nameof(StepKept.Id)]?.Type == JTokenType.String ? kept[i].Value<string>(nameof(StepKept.Id)) : string.Empty;
                int place = int.MaxValue;
                if (steps != null)
                    for (int s = 0; s < steps.Count; s++)
                        if (steps[s] != null && steps[s].Id == id)
                        {
                            place = s;
                            break;
                        }
                entries.Add((kept[i], place, id, i));
            }
            entries.Sort((a, b) => a.Place != b.Place ? a.Place.CompareTo(b.Place) : string.CompareOrdinal(a.Id, b.Id) != 0 ? string.CompareOrdinal(a.Id, b.Id) : a.At.CompareTo(b.At));
            kept.RemoveAll();
            foreach ((JToken Entry, int Place, string Id, int At) one in entries) kept.Add(one.Entry);
        }

        // Each entry kept of a step: a line that is the step's own (but for its layout) is none, a switch of a step that cannot
        // be switched is none, and what then keeps nothing is not there. A step not among those given (none given, or one no
        // longer declared) keeps what it says.
        private static void EachKept(JArray kept, IReadOnlyList<PipelineStep> steps)
        {
            for (int i = kept.Count - 1; i >= 0; i--)
            {
                if (!(kept[i] is JObject entry))
                {
                    kept.RemoveAt(i);
                    continue;
                }
                string id = entry[nameof(StepKept.Id)]?.Type == JTokenType.String ? entry.Value<string>(nameof(StepKept.Id)) : null;
                PipelineStep step = null;
                if (steps != null && id != null)
                    foreach (PipelineStep one in steps)
                        if (one != null && one.Id == id) step = one;
                var said = new StepKept
                {
                    Id = id ?? string.Empty,
                    Off = entry[nameof(StepKept.Off)]?.Type == JTokenType.Boolean && entry.Value<bool>(nameof(StepKept.Off)),
                    Line = entry[nameof(StepKept.Line)]?.Type == JTokenType.String ? entry.Value<string>(nameof(StepKept.Line)) : string.Empty,
                };
                if (said.KeepsNothing(step))
                {
                    kept.RemoveAt(i);
                    continue;
                }
                if (step != null)
                {
                    if (string.IsNullOrWhiteSpace(said.Line) || step.IsOwn(said.Line)) entry[nameof(StepKept.Line)] = string.Empty;
                    if (!step.CanSwitch) entry[nameof(StepKept.Off)] = false;
                }
            }
        }

        /// <summary>
        /// What a setup says of a display, as it is taken in: its settings under their names of now
        /// (<see cref="UnderNamesOfNow"/>), its command (none saved: the experiment's own), its variables
        /// (none saved: none of the user's), what is kept of its steps (none saved: the experiment's steps).
        /// </summary>
        public static JObject ForDisplay(JObject said, Type displayType)
        {
            JObject taken = UnderNamesOfNow(said, displayType);
            if (taken[EventDisplay.CommandField] == null) taken[EventDisplay.CommandField] = string.Empty;
            if (taken[EventDisplay.VariablesField] == null) taken[EventDisplay.VariablesField] = new JArray();
            if (taken[EventDisplay.StepsField] == null) taken[EventDisplay.StepsField] = new JArray();
            return taken;
        }

        /// <summary>
        /// A setup's reconstruction put into a display (<see cref="ForDisplay"/>); a command, or a step's line, that is the
        /// experiment's own but for its layout is forgotten, so that it follows the settings again.
        /// </summary>
        public static void ApplyTo(EventDisplay display, JObject said)
        {
            JsonUtility.FromJsonOverwrite(ForDisplay(said, display.GetType()).ToString(), display);
            display.ForgetCommandIfDefault();
            display.ForgetStepsIfDefault();
            display.ForgetPlan();
        }

        private static double comparedAt = -10;
        private static bool changed;

        /// <summary>Writes the setup in use under a name, among the experiment's setups.</summary>
        public static bool Save(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return Fail("A setup needs a name.");
            if (!Write(FileOf(name))) return false;
            Chosen = Safe(name);
            AssetDatabase.Refresh();
            return Done($"Saved the setup \"{Chosen}\".");
        }

        /// <summary>Writes the setup in use to a file anywhere, to take elsewhere: what Writer > Settings does with it.</summary>
        public static bool Export(string file) => Write(file) && Done("Written to " + file + ".");

        private static bool Write(string file)
        {
            string text = Current();
            if (text == null) return Fail("This scene is not an experiment's: it has no setup.");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, text + "\n");
                comparedAt = -10;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return Fail("The setup could not be written: " + e.Message);
            }
        }

        /// <summary>Takes a saved setup into use.</summary>
        public static bool Choose(string name)
        {
            if (!Apply(FileOf(name))) return false;
            Chosen = Safe(name);
            return Done($"Setup \"{Chosen}\" in use.");
        }

        /// <summary>Takes a setup from a file anywhere: kept among the experiment's setups, and put in use.</summary>
        public static bool Import(string file)
        {
            string name = Path.GetFileName(file);
            if (name.EndsWith(Ending, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - Ending.Length);
            else name = Path.GetFileNameWithoutExtension(name);
            if (!Apply(file)) return false;
            try
            {
                string kept = FileOf(name);
                if (Path.GetFullPath(kept) != Path.GetFullPath(file))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(kept));
                    File.Copy(file, kept, true);
                    AssetDatabase.Refresh();
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return Fail("The setup is in use, but could not be kept in the project: " + e.Message);
            }
            Chosen = Safe(name);
            return Done($"Imported the setup \"{Chosen}\".");
        }

        /// <summary>Removes a saved setup's file; what is in use stays as it is.</summary>
        public static void Forget(string name)
        {
            string file = FileOf(name);
            string asset = "Assets" + file.Substring(Application.dataPath.Length).Replace('\\', '/');
            if (File.Exists(file) && !AssetDatabase.DeleteAsset(asset)) File.Delete(file);
            if (Chosen == Safe(name)) Chosen = string.Empty;
            Done($"Removed the setup \"{name}\".");
        }

        private static bool Apply(string file)
        {
            ExperimentScene scene = ExperimentScene.OfActiveScene();
            if (scene == null) return Fail("This scene is not an experiment's: a setup has nowhere to go.");
            JObject all;
            try { all = JObject.Parse(File.ReadAllText(file)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
            {
                return Fail("Not a setup that can be read: " + e.Message);
            }
            if (all["rootViewSetup"] == null) return Fail(Path.GetFileName(file) + " is not a RootView setup.");
            string of = all.Value<string>("experiment");
            if (!string.IsNullOrEmpty(of) && of != scene.Experiment) return Fail($"This setup is {of}'s; the scene is {scene.Experiment}'s.");

            string geometryWas = scene.GeometryFile;
            if (all["scene"] is JObject sceneSaid)
            {
                Undo.RecordObject(scene, "Setup");
                JsonUtility.FromJsonOverwrite(UnderNamesOfNow(sceneSaid, scene.GetType()).ToString(), scene);
                EditorUtility.SetDirty(scene);
            }
            EventDisplay display = EventDisplay.OfActiveScene();
            if (display != null && all["reconstruction"] is JObject displaySaid)
            {
                string type = all.Value<string>("display");
                if (string.IsNullOrEmpty(type) || type == display.GetType().FullName)
                {
                    Undo.RecordObject(display, "Setup");
                    ApplyTo(display, displaySaid);
                    EditorUtility.SetDirty(display);
                }
            }
            if (all["generation"] is JObject gunSaid)
            {
                TakeIn(gunSaid, EventTools.FireSettings);
                EventTools.SaveSession();
            }
            if (all["simulation"] is JObject geant4Said)
            {
                TakeIn(geant4Said, Geant4Tools.Settings);
                Geant4Tools.KeepSettings();
            }
            // what the scene's files say is shown: its geometry if it is another, its field, its events' time window
            if (scene.GeometryFile != geometryWas) ExperimentScenes.EnsureGeometry(() => false);
            ExperimentScenes.ApplyField();
            scene.ApplyTimeWindow();
            comparedAt = -10;
            RootViewWindow.RepaintAll();
            return true;
        }

        /// <summary>
        /// A setup's generation taken into the gun's settings as <see cref="Choose"/> takes it: from the settings as made fresh,
        /// then the file's, so that a setting the file does not hold (one added since it was saved) takes its default, as
        /// <see cref="Differs"/> reads it, not what the settings held before (a setup of the user's chosen first). The seed
        /// and where a Read has got to stay the session's, as <see cref="Current"/> leaves them out.
        /// </summary>
        public static void TakeIn(JObject generation, EventTools.FireSetup gun)
        {
            int seed = gun.Seed;
            long entry = gun.GenerationEntry;
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new EventTools.FireSetup()), gun);
            gun.Seed = seed;
            gun.GenerationEntry = entry;
            JsonUtility.FromJsonOverwrite(generation.ToString(), gun);
        }

        /// <summary>A setup's simulation taken into Geant4's settings, as <see cref="TakeIn(JObject, EventTools.FireSetup)"/> does the generation: the seed stays the session's.</summary>
        public static void TakeIn(JObject simulation, ToolchainSettings.SavedGeant4 geant4)
        {
            JsonConvert.PopulateObject(JsonConvert.SerializeObject(new ToolchainSettings.SavedGeant4 { Seed = geant4.Seed }), geant4);
            JsonConvert.PopulateObject(simulation.ToString(), geant4);
        }

        private static bool Done(string what)
        {
            LastFailed = false;
            Status = what;
            return true;
        }

        private static bool Fail(string why)
        {
            LastFailed = true;
            Status = why;
            return false;
        }

        // ---- the menu ----------------------------------------------------------------------------

        /// <summary>
        /// What a setup says of an object, its settings renamed since it was saved under their names of
        /// now: a field's <see cref="UnityEngine.Serialization.FormerlySerializedAsAttribute"/> holds its
        /// old name, which JsonUtility, unlike a scene, does not look for.
        /// </summary>
        public static JObject UnderNamesOfNow(JObject said, Type type)
        {
            var renamed = (JObject)said.DeepClone();
            for (Type at = type; at != null && at != typeof(object); at = at.BaseType)
                foreach (System.Reflection.FieldInfo field in at.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                    foreach (var was in (UnityEngine.Serialization.FormerlySerializedAsAttribute[])field.GetCustomAttributes(typeof(UnityEngine.Serialization.FormerlySerializedAsAttribute), false))
                    {
                        if (renamed[field.Name] != null || renamed[was.oldName] == null) continue;
                        renamed[field.Name] = renamed[was.oldName];
                        renamed.Remove(was.oldName);
                    }
            return renamed;
        }

        /// <summary>
        /// The row that names the setup in use and opens the menu of the others, with Save beside it ("● Save"
        /// while what is in use is no longer what the setup's file says). Writing it anywhere else is the
        /// Writer's (Writer > Settings).
        /// </summary>
        public static void Row()
        {
            if (ExperimentScene.OfActiveScene() == null) return;
            string chosen = Chosen;
            bool differs = Changed;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Setup", "The whole setup in one file: the scene's files, the generation (gun), the simulation (Geant4) and the reconstruction. Kept in " + Shown(Folder) + "."));
                string shown = string.IsNullOrEmpty(chosen) ? "Not saved" : chosen + (differs ? " (changed)" : string.Empty);
                Rect at = GUILayoutUtility.GetRect(new GUIContent(shown), EditorStyles.popup, GUILayout.MinWidth(60));
                // a long name cut with "…" in its middle, whole in the tooltip
                string fits = UnityEngine.Event.current.type == EventType.Layout ? shown : PanelStyle.Elided(shown, EditorStyles.popup, at.width);
                string tip = differs ? "What is in use is no longer what this setup's file says: Save keeps it." : fits == shown ? string.Empty : shown;
                if (EditorGUI.DropdownButton(at, new GUIContent(fits, tip), FocusType.Keyboard, EditorStyles.popup))
                    Menu(chosen, differs).DropDown(at);
                // marked while there is something to save: what is in use is no longer what the file says
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(chosen) || !differs))
                    if (GUILayout.Button(new GUIContent(differs ? "● Save" : "Save", differs ? "What is in use is no longer what this setup's file says: writes it into the file." : "Writes what is in use into this setup's file."), EditorStyles.miniButton, GUILayout.Width(PanelStyle.ButtonWidth))) Save(chosen);
            }
            if (!string.IsNullOrEmpty(Status))
            {
                if (LastFailed) PanelStyle.Warning(Status);
                else PanelStyle.Note(Status);
            }
        }

        private static string Shown(string folder)
        {
            string project = Toolchain.ProjectDirectory.TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
            return folder != null && folder.StartsWith(project, StringComparison.Ordinal) ? folder.Substring(project.Length) : folder;
        }

        private static GenericMenu Menu(string chosen, bool differs)
        {
            var menu = new GenericMenu();
            List<string> saved = Saved();
            foreach (string name in saved)
            {
                string one = name;
                menu.AddItem(new GUIContent(one), one == chosen, () => Later(() => Choose(one)));
            }
            if (saved.Count > 0) menu.AddSeparator(string.Empty);
            // Save As… keeps a setup among the experiment's own, under another name; a setup written anywhere
            // else, to take to another project, is the Writer's (Writer > Settings).
            menu.AddItem(new GUIContent("Save As…"), false, () => Later(() =>
            {
                Directory.CreateDirectory(Folder);
                string file = EditorUtility.SaveFilePanel("Save the setup as", Folder, string.IsNullOrEmpty(chosen) ? "setup" : chosen, Ending.Substring(1));
                if (string.IsNullOrEmpty(file)) return;
                string name = Path.GetFileName(file);
                if (name.EndsWith(Ending, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - Ending.Length);
                if (Path.GetFullPath(Path.GetDirectoryName(file)) == Path.GetFullPath(Folder)) Save(name);
                else Fail("Save As keeps a setup among the experiment's setups, in " + Shown(Folder) + ". To write it anywhere else: " + Where.WriterSettings + ".");
            }));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Import…"), false, () => Later(() =>
            {
                string file = EditorUtility.OpenFilePanel("Import a setup", string.Empty, "json");
                if (!string.IsNullOrEmpty(file)) Import(file);
            }));
            if (!string.IsNullOrEmpty(chosen) && saved.Contains(chosen))
            {
                menu.AddSeparator(string.Empty);
                menu.AddItem(new GUIContent($"Remove \"{chosen}\""), false, () => Later(() =>
                {
                    if (EditorUtility.DisplayDialog("Remove the setup", $"Remove the setup \"{chosen}\"? What is in use stays as it is.", "Remove", "Cancel")) Forget(chosen);
                }));
                menu.AddItem(new GUIContent("Show In Project"), false, () =>
                {
                    string file = FileOf(chosen);
                    var asset = AssetDatabase.LoadMainAssetAtPath("Assets" + file.Substring(Application.dataPath.Length).Replace('\\', '/'));
                    if (asset != null) EditorGUIUtility.PingObject(asset);
                });
            }
            return menu;
        }

        // a file panel or a change of the scene's files is not for the middle of a window's drawing
        private static void Later(Action what) => EditorApplication.delayCall += () => { what(); RootViewWindow.RepaintAll(); };
    }
}
