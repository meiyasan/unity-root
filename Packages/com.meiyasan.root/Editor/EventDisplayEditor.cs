using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The Inspector of an experiment's event display, whatever the experiment: what is to be provided
    /// (each file there or missing, to choose), the experiment's own settings, what the event shown holds
    /// of each stage, and its three moves — show the file as it is, run the reconstruction, show the one made before.
    /// </summary>
    [CustomEditor(typeof(EventDisplay), true)]
    internal sealed class EventDisplayEditor : Editor
    {
        private static bool logOpen;
        private static Vector2 logScroll, lineScroll, commandScroll;

        public override bool RequiresConstantRepaint() => EventDisplayRun.Running || FireRun.Running || PodioTools.Reading;

        public override void OnInspectorGUI()
        {
            var display = (EventDisplay)target;
            serializedObject.Update();
            PanelStyle.Header("Setup", "The same as " + Where.ViewerExperiment + ".", () =>
            {
                if (GUILayout.Button(new GUIContent("Open the window", "The ROOT Viewer, on its Experiment section: " + Where.ViewerExperiment + "."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    RootWindow.Open(RootWindow.Section.Experiment);
            }, true);
            EventDisplaySetup.Row();
            PanelStyle.Header("Files", "The files this experiment's display reads. The geometry and the field are the scene's (" + nameof(ExperimentScene) + ", above).");
            DrawFiles(display, serializedObject);
            serializedObject.ApplyModifiedProperties();
            PanelStyle.Header("Reconstruction", ReconstructionSaid);
            DrawReconstruction(display, serializedObject);
        }

        /// <summary>What the Reconstruction header says of it.</summary>
        internal const string ReconstructionSaid = "The experiment's reconstruction of the event file, as a command line: run here, or in a terminal of yours. Read file reads the file as it is, with each stage it holds.";

        /// <summary>
        /// The reconstruction, whole: the display's settings, the command's variables, its command (the
        /// experiment's or the user's), the line as it runs, the three moves, how the last one went and its log.
        /// </summary>
        internal static void DrawReconstruction(EventDisplay display, SerializedObject serialized)
        {
            serialized.Update();
            string output = display.ReconstructionOutput;
            DrawSettings(display, serialized);
            DrawVariables(display, serialized, output);
            DrawCommand(display, serialized, output);
            serialized.ApplyModifiedProperties();
            DrawMoves(display);
            DrawLog();
        }

        /// <summary>The files the display declares, each there or missing, to choose.</summary>
        internal static void DrawFiles(EventDisplay display, SerializedObject serialized)
        {
            List<EventDisplay.InputFile> inputs = display.Inputs();
            foreach (EventDisplay.InputFile input in inputs) InputRow(input, serialized);
            if (inputs.Count == 0) PanelStyle.Note("This display declares no file.");
        }

        /// <summary>
        /// The display's own settings that are not variables of its command (those are rows of
        /// <see cref="DrawVariables"/>), a row each in the files' columns: named as the experiment names them
        /// (<see cref="EventSettingAttribute"/>), greyed while the file they go with is not set.
        /// </summary>
        internal static void DrawSettings(EventDisplay display, SerializedObject serialized)
        {
            List<EventDisplay.InputFile> inputs = display.Inputs();
            var isInput = new HashSet<string>();
            foreach (EventDisplay.InputFile input in inputs) isInput.Add(input.Field.Name);
            SerializedProperty property = serialized.GetIterator();
            for (bool first = true; property.NextVisible(first); first = false)
            {
                if (property.name == "m_Script" || property.name == EventDisplay.CommandField || property.name == EventDisplay.VariablesField || isInput.Contains(property.name)) continue;
                EventSettingAttribute setting = FieldOf(display.GetType(), property.name)?.GetCustomAttribute<EventSettingAttribute>();
                if (!string.IsNullOrEmpty(setting?.Placeholder)) continue;
                string tip = property.tooltip;
                bool used = true;
                if (!string.IsNullOrEmpty(setting?.UsedWith))
                    foreach (EventDisplay.InputFile input in inputs)
                        if (input.Field.Name == setting.UsedWith)
                        {
                            used = input.Set;
                            tip = (tip + $" Used only with a {input.Is.Label} file.").Trim();
                        }
                using (new EditorGUI.DisabledScope(!used))
                    PanelStyle.FieldRow(new GUIContent(setting?.Label ?? property.displayName, tip), property);
            }
        }

        private static FieldInfo FieldOf(System.Type type, string name)
        {
            for (System.Type at = type; at != null; at = at.BaseType)
            {
                FieldInfo field = at.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        private const string NameSaid = "Write a variable in the command as {name}. First those worked out from the files and the scene (grey), then the experiment's settings, then yours: Add variable adds one, − takes it away.";
        private const string ValueSaid = "How a value goes into the line: a path, a number or a setting as one word, quoted for the shell; a value of yours as you write it (shell text: several words allowed), the {names} in it filled in by the same rules. Written in quotes, \"{name}\", any value goes in as one word.";
        private static readonly Regex UnitOf = new Regex(@"\(([^()]+)\)\s*$");

        /// <summary>
        /// The command's variables, a table of Name and Value in the files' columns: those the display works out
        /// (grey, read; where each comes from in its tooltip), the experiment's settings (set here, greyed
        /// while the file they go with is not set), then the user's own, a name and a value each, with − to
        /// take one away and Add variable to add one. What is wrong with a variable is said under its row. A value
        /// changed changes the line at once.
        /// </summary>
        internal static void DrawVariables(EventDisplay display, SerializedObject serialized, string output)
        {
            List<CommandVariable> all = display.Variables(output);
            SerializedProperty yours = serialized.FindProperty(EventDisplay.VariablesField);
            EditorGUILayout.Space(2);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Name", NameSaid), PanelStyle.ColumnTitle, GUILayout.Width(PanelStyle.NameWidth));
                GUILayout.Label(new GUIContent("Value", ValueSaid), PanelStyle.ColumnTitle, GUILayout.MinWidth(0));
            }
            int own = 0, removed = -1;
            foreach (CommandVariable one in all)
            {
                switch (one.Kind)
                {
                    case CommandVariableKind.Computed:
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            VariableName(one);
                            Color was = GUI.contentColor;
                            GUI.contentColor = PanelStyle.Grey;
                            bool set = one.Value.Length > 0;
                            // a path cut before its end: its file's name shows
                            PanelStyle.ElidedValue(new GUIContent(set ? one.Value : "none", one.From + (set ? "\n" + one.Value : " Not set.")), true);
                            GUI.contentColor = was;
                            PanelStyle.IconSpace();
                        }
                        break;
                    case CommandVariableKind.Setting:
                        SerializedProperty property = one.Field != null ? serialized.FindProperty(one.Field) : null;
                        using (new EditorGUI.DisabledScope(!one.Used))
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            VariableName(one);
                            if (property != null) EditorGUILayout.PropertyField(property, GUIContent.none, GUILayout.MinWidth(0));
                            else PanelStyle.ElidedValue(new GUIContent(one.Value, one.From));
                            // the unit in the column of the rows' buttons: every row's value ends at one place
                            Match unit = UnitOf.Match(one.Label ?? string.Empty);
                            if (unit.Success) PanelStyle.RowUnit(new GUIContent(unit.Groups[1].Value, one.From));
                            else PanelStyle.IconSpace();
                        }
                        if (one.Problem != null) PanelStyle.Warning(one.Problem);
                        break;
                    case CommandVariableKind.Yours:
                        if (yours == null || own >= yours.arraySize) break;
                        SerializedProperty kept = yours.GetArrayElementAtIndex(own);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            SerializedProperty name = kept.FindPropertyRelative(nameof(EventDisplay.Variable.Name));
                            EditorGUI.BeginChangeCheck();
                            string typed = EditorGUILayout.TextField(name.stringValue, PanelStyle.CodeField, GUILayout.Width(PanelStyle.NameWidth));
                            if (EditorGUI.EndChangeCheck()) name.stringValue = typed;
                            EditorGUILayout.PropertyField(kept.FindPropertyRelative(nameof(EventDisplay.Variable.Value)), GUIContent.none, GUILayout.MinWidth(0));
                            if (PanelStyle.IconButton("Toolbar Minus", "−", one.Name.Length > 0 ? $"Takes {{{one.Name}}} away." : "Takes this variable away.")) removed = own;
                        }
                        if (one.Problem != null) PanelStyle.Warning(one.Problem);
                        own++;
                        break;
                }
            }
            bool added;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                added = PanelStyle.AddButton("Add variable", "Adds a variable of yours, a name and a value: write it in the command as {name}. Kept with the setup.");
            }
            if (yours == null) return;
            if (removed >= 0)
            {
                yours.DeleteArrayElementAtIndex(removed);
                GUI.FocusControl(null); // the rows below move up: no field keeps what was being typed in another
            }
            if (added)
            {
                var names = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
                foreach (CommandVariable one in all) names.Add(one.Name);
                string name = "var1";
                for (int n = 2; names.Contains(name); n++) name = "var" + n;
                int at = yours.arraySize;
                yours.InsertArrayElementAtIndex(at);
                SerializedProperty row = yours.GetArrayElementAtIndex(at);
                row.FindPropertyRelative(nameof(EventDisplay.Variable.Name)).stringValue = name;
                row.FindPropertyRelative(nameof(EventDisplay.Variable.Value)).stringValue = string.Empty;
            }
        }

        // A variable's name in the fields' column, bare and monospaced as the user's own are written in their
        // fields, in the colour of the {variables} of the command: cut in its middle when long, whole in its tooltip.
        private static void VariableName(CommandVariable one)
        {
            string shown = PanelStyle.Elided(one.Name, PanelStyle.CodeName, PanelStyle.NameWidth);
            GUILayout.Label(new GUIContent(shown, "{" + one.Name + "} in the command.\n" + one.From), PanelStyle.CodeName, GUILayout.Width(PanelStyle.NameWidth));
        }

        /// <summary>
        /// The reconstruction's command: the experiment's own, which follows the settings, or the user's,
        /// kept with the setup (Reset brings the experiment's back); under it the line as it runs, with its
        /// variables filled in, to copy into a terminal.
        /// </summary>
        internal static void DrawCommand(EventDisplay display, SerializedObject serialized, string output)
        {
            SerializedProperty kept = serialized.FindProperty(EventDisplay.CommandField);
            if (kept == null) return;
            bool own = !display.CommandIsDefault;
            bool hasDefault = !string.IsNullOrWhiteSpace(display.DefaultCommand);
            string state = own ? "Yours" : hasDefault ? display.Experiment + "'s own" : "None: write one";

            EditorGUILayout.Space(4);
            if (PanelStyle.ButtonRow(
                    new GUIContent("Command", "The reconstruction as a line for a terminal, kept with the setup. A variable written {name} is filled in when it runs (Name and Value, above): write it bare, each value is quoted for the shell. A backslash at the end of a line goes on to the next."
                        + (string.IsNullOrEmpty(display.CommandNote) ? string.Empty : " " + display.CommandNote)),
                    new GUIContent(state, own ? "You changed it: it no longer follows the settings above. Reset brings back the experiment's." : hasDefault ? "The experiment's command: it follows the settings above until you change it." : display.NoReconstruction),
                    "Reset", "Back to the experiment's command, which follows the settings.", own && hasDefault))
            {
                kept.stringValue = string.Empty;
                serialized.ApplyModifiedProperties();
                GUI.FocusControl(null); // the field shows the experiment's line, not what was being typed
            }
            EditorGUI.BeginChangeCheck();
            string written = PanelStyle.CodeArea(display.Command, ref commandScroll);
            if (EditorGUI.EndChangeCheck()) kept.stringValue = display.CommandKept(written);

            EventDisplayCommand asked = display.Reconstruction(output);
            string shell = EventDisplayRun.Shell();
            string shellName = shell != null ? Path.GetFileName(shell) : "your shell";
            EditorGUILayout.Space(4);
            if (asked == null) PanelStyle.Note(display.NoReconstruction);
            else if (asked.Line == null) PanelStyle.Warning(asked.Problem);
            else
                PanelStyle.CommandBlock(asked.Line, asked.Filled, new GUIContent("Runs in " + shellName,
                    $"The command with its variables filled in (in colour), as Reconstruct runs it: through your login shell ({shell ?? "none found"}), in the project's folder ({Toolchain.ProjectDirectory}). Selected and copied, it runs as it is."), ref lineScroll);
            PanelStyle.Note("Reconstruct runs it here. Or run it yourself in a terminal, then press Read result."
                + (string.IsNullOrEmpty(display.CommandNote) ? string.Empty : " " + display.CommandNote));
        }

        private static void InputRow(EventDisplay.InputFile input, SerializedObject serialized)
        {
            SerializedProperty property = serialized.FindProperty(input.Field.Name);
            if (property == null) return; // not serialized: nothing to set here
            bool folder = input.Is.Extension == "/";
            string tip = property.tooltip;
            if (!string.IsNullOrEmpty(input.Is.Placeholder)) tip = (tip + " In the command: {" + input.Is.Placeholder + "}.").Trim();
            var name = new GUIContent(input.Is.Label, tip);
            switch (PanelStyle.FileRow(name, input.Set ? input.Full : null, input.Set, input.There, input.Is.Required, !input.Is.Required))
            {
                case PanelStyle.FileAsked.Clear:
                    property.stringValue = string.Empty;
                    break;
                case PanelStyle.FileAsked.Choose:
                    string from = input.Set ? (folder ? input.Full : Path.GetDirectoryName(input.Full)) : Toolchain.ProjectDirectory;
                    string chosen = folder ? EditorUtility.OpenFolderPanel(input.Is.Label, from, string.Empty) : EditorUtility.OpenFilePanel(input.Is.Label, from, input.Is.Extension ?? string.Empty);
                    if (!string.IsNullOrEmpty(chosen)) property.stringValue = Kept(chosen);
                    serialized.ApplyModifiedProperties();
                    GUIUtility.ExitGUI();
                    break;
            }
        }

        // A path inside the project is kept relative to it: the scene then goes with the project.
        private static string Kept(string chosen)
        {
            string project = Toolchain.ProjectDirectory.Replace('\\', '/').TrimEnd('/') + "/";
            chosen = chosen.Replace('\\', '/');
            return chosen.StartsWith(project, System.StringComparison.Ordinal) ? chosen.Substring(project.Length) : chosen;
        }

        /// <summary>The display's moves: show the file as it is, run the reconstruction, show a reconstruction made before; and how the last one went.</summary>
        internal static void DrawMoves(EventDisplay display)
        {
            string missing = display.Missing();
            bool busy = EventDisplayRun.Running || FireRun.Running || PodioTools.Reading || Geant4Tools.Running;
            string output = display.ReconstructionOutput;
            EventDisplayCommand asked = missing == null ? display.Reconstruction(output) : null;
            bool reconstructs = asked?.Line != null;
            bool made = File.Exists(output);
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                // the three share the row's width, however narrow: none asks for more than its share
                using (new EditorGUI.DisabledScope(busy || missing != null))
                {
                    if (GUILayout.Button(new GUIContent("Read file", missing ?? $"Reads {display.Events} events of {Path.GetFileName(display.EventFile ?? string.Empty)} as they are, in place of the events kept."), GUILayout.MinWidth(0)))
                    {
                        TopLine.Clear();
                        EventDisplayRun.Show(display);
                    }
                }
                using (new EditorGUI.DisabledScope(busy || !reconstructs))
                {
                    string tip = missing ?? (reconstructs ? $"Runs the command above in your login shell, then shows what it wrote ({output}) with the generation and the simulation it was made from." : asked?.Problem ?? display.NoReconstruction);
                    if (GUILayout.Button(new GUIContent("Reconstruct", tip), GUILayout.MinWidth(0)))
                    {
                        TopLine.Clear();
                        EventDisplayRun.Reconstruct(display);
                    }
                }
                using (new EditorGUI.DisabledScope(busy || !made))
                {
                    if (GUILayout.Button(new GUIContent("Read result", made ? "Reads the reconstruction made before, with the generation and the simulation it was made from: " + output : "No reconstruction has been made yet."), GUILayout.MinWidth(0)))
                    {
                        TopLine.Clear();
                        EventDisplayRun.ShowReconstruction(display);
                    }
                }
            }
            if (missing != null) PanelStyle.Warning(missing);
            if (EventDisplayRun.Running)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect bar = EditorGUILayout.GetControlRect(false, 18f);
                    EditorGUI.ProgressBar(bar, (float)(EventDisplayRun.RunningFor % 4.0 / 4.0), $"{EventDisplayRun.Status} {EventDisplayRun.RunningFor:F0} s");
                    if (PanelStyle.RowButton("Stop", "Stops the command; the events shown stay as they are.")) EventDisplayRun.Stop();
                }
            }
            else if (!string.IsNullOrEmpty(EventDisplayRun.Status))
            {
                if (EventDisplayRun.LastFailed) PanelStyle.Warning(EventDisplayRun.Status, EventDisplayRun.StatusMore);
                else PanelStyle.Note(EventDisplayRun.Status, EventDisplayRun.StatusMore);
            }
        }

        /// <summary>What the last command wrote, folded.</summary>
        internal static void DrawLog(bool folded = true)
        {
            if (string.IsNullOrEmpty(EventDisplayRun.LastLog))
            {
                return;
            }
            if (folded)
            {
                logOpen = EditorGUILayout.Foldout(logOpen, "Log of the last run", true, PanelStyle.SubFoldout);
                if (!logOpen) return;
            }
            using (var view = new EditorGUILayout.ScrollViewScope(logScroll, GUILayout.MaxHeight(folded ? 180 : 420)))
            {
                logScroll = view.scrollPosition;
                EditorGUILayout.SelectableLabel(EventDisplayRun.LastLog, EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandHeight(true), GUILayout.MinHeight(folded ? 160 : 400));
            }
        }
    }
}
