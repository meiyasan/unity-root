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
    /// the experiment's <see cref="EventDisplay"/> declares). Saved beside the experiment's own class
    /// (Assets/EIC/Setups/…), chosen from a menu, and taken to or from another project as that one file.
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
                    changed = !File.Exists(file) || !JToken.DeepEquals(Compared(JObject.Parse(File.ReadAllText(file))), Compared(JObject.Parse(Current())));
                }
                catch (Exception) { changed = true; }
                return changed;
            }
        }

        // The seeds move on with every run: a setup is not changed for that.
        private static JObject Compared(JObject all)
        {
            (all["generation"] as JObject)?.Remove(nameof(EventTools.FireSetup.Seed));
            (all["generation"] as JObject)?.Remove(nameof(EventTools.FireSetup.GenerationEntry));
            (all["simulation"] as JObject)?.Remove("seed");
            return all;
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

        /// <summary>Writes the setup in use to a file anywhere, to take elsewhere.</summary>
        public static bool Export(string file) => Write(file) && Done("Exported to " + file + ".");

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
                JsonUtility.FromJsonOverwrite(sceneSaid.ToString(), scene);
                EditorUtility.SetDirty(scene);
            }
            EventDisplay display = EventDisplay.OfActiveScene();
            if (display != null && all["reconstruction"] is JObject displaySaid)
            {
                string type = all.Value<string>("display");
                if (string.IsNullOrEmpty(type) || type == display.GetType().FullName)
                {
                    Undo.RecordObject(display, "Setup");
                    JsonUtility.FromJsonOverwrite(displaySaid.ToString(), display);
                    EditorUtility.SetDirty(display);
                }
            }
            if (all["generation"] is JObject gunSaid)
            {
                JsonUtility.FromJsonOverwrite(gunSaid.ToString(), EventTools.FireSettings);
                EventTools.SaveSession();
            }
            if (all["simulation"] is JObject geant4Said)
            {
                JsonConvert.PopulateObject(geant4Said.ToString(), Geant4Tools.Settings);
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

        /// <summary>The row that names the setup in use and opens the menu of the others.</summary>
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
                if (EditorGUI.DropdownButton(at, new GUIContent(shown, differs ? "What is in use is no longer what this setup's file says: Save keeps it." : string.Empty), FocusType.Keyboard, EditorStyles.popup))
                    Menu(chosen, differs).DropDown(at);
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(chosen) || !differs))
                    if (GUILayout.Button(new GUIContent("Save", "Writes what is in use into this setup's file."), EditorStyles.miniButton, GUILayout.Width(PanelStyle.ButtonWidth))) Save(chosen);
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
            menu.AddItem(new GUIContent("Save As…"), false, () => Later(() =>
            {
                Directory.CreateDirectory(Folder);
                string file = EditorUtility.SaveFilePanel("Save the setup", Folder, string.IsNullOrEmpty(chosen) ? "setup" : chosen, Ending.Substring(1));
                if (string.IsNullOrEmpty(file)) return;
                string name = Path.GetFileName(file);
                if (name.EndsWith(Ending, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - Ending.Length);
                if (Path.GetFullPath(Path.GetDirectoryName(file)) == Path.GetFullPath(Folder)) Save(name);
                else Export(file);
            }));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Import…"), false, () => Later(() =>
            {
                string file = EditorUtility.OpenFilePanel("Import a setup", string.Empty, "json");
                if (!string.IsNullOrEmpty(file)) Import(file);
            }));
            menu.AddItem(new GUIContent("Export…"), false, () => Later(() =>
            {
                string file = EditorUtility.SaveFilePanel("Export the setup", string.Empty, string.IsNullOrEmpty(chosen) ? "setup" : chosen, Ending.Substring(1));
                if (!string.IsNullOrEmpty(file)) Export(file);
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
