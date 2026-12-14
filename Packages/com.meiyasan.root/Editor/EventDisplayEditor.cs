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
    /// of each stage, and its three moves — show the file as it is, run the reconstruction, show the one made before;
    /// its steps under them, and the Pipeline block (EventDisplayEditor.Pipeline.cs).
    /// </summary>
    [CustomEditor(typeof(EventDisplay), true)]
    internal sealed partial class EventDisplayEditor : Editor
    {
        private static Vector2 lineScroll, commandScroll;

        // The Inspectors of a display shown now: the runner has them drawn again as the steps' lines come (RepaintShown).
        private static readonly List<EventDisplayEditor> shown = new List<EventDisplayEditor>();

        // Not at every frame while the experiment's steps run: the runner has the Inspector drawn again as their lines come
        // (at most four times a second) and once a second for the clock.
        public override bool RequiresConstantRepaint() => FireRun.Running || PodioTools.Reading;

        private void OnEnable()
        {
            if (!shown.Contains(this)) shown.Add(this);
        }

        private void OnDisable() => shown.Remove(this);

        /// <summary>Has every Inspector of a display shown now drawn again: what the runner asks as the steps' lines come.</summary>
        internal static void RepaintShown()
        {
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                if (shown[i] == null) shown.RemoveAt(i);
                else shown[i].Repaint();
            }
        }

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
        internal const string ReconstructionSaid = "The experiment's reconstruction of the event file, as command lines: run here, or in a terminal of yours. Read file reads the file as it is, with each stage it holds.";

        /// <summary>
        /// The reconstruction, whole: the display's settings, the variables, its pipeline (each step's line, the
        /// experiment's or the user's, as it runs; for a display without steps its command), the three moves with its
        /// steps under them, how the last one went and its log.
        /// </summary>
        internal static void DrawReconstruction(EventDisplay display, SerializedObject serialized)
        {
            serialized.Update();
            string output = display.ReconstructionOutput;
            DrawSettings(display, serialized);
            DrawVariables(display, serialized, output);
            DrawPipeline(display, serialized, output);
            serialized.ApplyModifiedProperties();
            DrawMoves(display);
            DrawLog(display);
        }

        /// <summary>
        /// The files the display declares, each there or missing, to choose; a file a step makes while it is on, greyed:
        /// "made by 1 Simulate from the Generation file" (the file chosen is read while that step is off).
        /// </summary>
        internal static void DrawFiles(EventDisplay display, SerializedObject serialized)
        {
            List<EventDisplay.InputFile> inputs = display.Inputs();
            Pipeline plan = PlanOf(display, out _);
            foreach (EventDisplay.InputFile input in inputs) InputRow(input, serialized, MadeSaid(plan, input, inputs));
            if (inputs.Count == 0) PanelStyle.Note("This display declares no file.");
        }

        // What a file row says of a file a step that runs here makes while it is on ("made by 1 Simulate from the Generation
        // file"); null: no step makes it now.
        private static GUIContent MadeSaid(Pipeline plan, EventDisplay.InputFile input, List<EventDisplay.InputFile> inputs)
        {
            string variable = input.Is.Placeholder;
            if (plan == null || string.IsNullOrEmpty(variable)) return null;
            foreach (PlannedStep step in plan.Steps)
            {
                if (!step.On || !step.Here || !step.Writes.TryGetValue(variable, out string path)) continue;
                string from = null;
                if (step.Step.Reads.Count > 0)
                    foreach (EventDisplay.InputFile other in inputs)
                        if (string.Equals(other.Is.Placeholder, step.Step.Reads[0], System.StringComparison.OrdinalIgnoreCase)) from = other.Is.Label;
                string said = $"made by {step.Number} {step.Step.Title}" + (from != null ? $" from the {from} file" : string.Empty);
                string tip = $"{step.Step.Title} makes it while it is on" + (string.IsNullOrEmpty(path) ? "." : ": " + path + ".")
                             + (input.Set ? $" The file chosen ({Path.GetFileName(input.Full)}) is read while {step.Step.Title} is off." : string.Empty);
                return new GUIContent(said, tip);
            }
            return null;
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
                EventSettingAttribute setting = SettingOf(display.GetType(), property.name);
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

        // What each field of a display's type says it is (null: nothing), found once a type and a field: the settings are
        // drawn at each pass of the window, and looking through the type's fields and attributes each time made garbage.
        private static readonly Dictionary<(System.Type, string), EventSettingAttribute> settingOf = new Dictionary<(System.Type, string), EventSettingAttribute>();

        private static EventSettingAttribute SettingOf(System.Type type, string name)
        {
            if (settingOf.TryGetValue((type, name), out EventSettingAttribute known)) return known;
            EventSettingAttribute found = FieldOf(type, name)?.GetCustomAttribute<EventSettingAttribute>();
            settingOf[(type, name)] = found;
            return found;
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
            // with steps, a column of the steps that use each variable and the one that makes it
            Pipeline plan = PlanOf(display, out _);
            EditorGUILayout.Space(2);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Name", NameSaid), PanelStyle.ColumnTitle, GUILayout.Width(PanelStyle.NameWidth));
                GUILayout.Label(new GUIContent("Value", ValueSaid), PanelStyle.ColumnTitle, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                if (plan != null) GUILayout.Label(new GUIContent("Used by", UsedBySaid), PanelStyle.ColumnTitle, GUILayout.Width(UsedByWidth));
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
                            if (plan != null) UsedByCell(plan, one);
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
                            if (plan != null) UsedByCell(plan, one);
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
                            // where the steps run, in the value's tooltip: a relative path written in it is read from there
                            if (plan != null) GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent(string.Empty, plan.WorkingFolderSaid + " A relative path written here is read from there."));
                            if (PanelStyle.IconButton("Toolbar Minus", "−", one.Name.Length > 0 ? $"Takes {{{one.Name}}} away." : "Takes this variable away.")) removed = own;
                            if (plan != null) UsedByCell(plan, one);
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
        /// The reconstruction's command: now the Pipeline block (<see cref="DrawPipeline"/>), which shows a display without
        /// steps its command as before.
        /// </summary>
        internal static void DrawCommand(EventDisplay display, SerializedObject serialized, string output) => DrawPipeline(display, serialized, output);

        private static void InputRow(EventDisplay.InputFile input, SerializedObject serialized, GUIContent made = null)
        {
            SerializedProperty property = serialized.FindProperty(input.Field.Name);
            if (property == null) return; // not serialized: nothing to set here
            bool folder = input.Is.Extension == "/";
            string tip = property.tooltip;
            if (!string.IsNullOrEmpty(input.Is.Placeholder)) tip = (tip + " In the command: {" + input.Is.Placeholder + "}.").Trim();
            var name = new GUIContent(input.Is.Label, tip);
            PanelStyle.FileAsked asked = made != null ? MadeRow(name, made, input) : PanelStyle.FileRow(name, input.Set ? input.Full : null, input.Set, input.There, input.Is.Required, !input.Is.Required);
            switch (asked)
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

        // A file a step makes while it is on, as a row of the files: its name and what makes it greyed; the file chosen kept,
        // to choose or take away, for when that step is off.
        private static PanelStyle.FileAsked MadeRow(GUIContent name, GUIContent made, EventDisplay.InputFile input)
        {
            PanelStyle.FileAsked asked = PanelStyle.FileAsked.Nothing;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(true))
                    GUILayout.Label(name, GUILayout.Width(PanelStyle.NameWidth));
                Color was = GUI.contentColor;
                GUI.contentColor = PanelStyle.Grey;
                PanelStyle.ElidedValue(made);
                GUI.contentColor = was;
                if (!input.Is.Required && input.Set && PanelStyle.IconButton(null, "×", "Without it.")) asked = PanelStyle.FileAsked.Clear;
                if (PanelStyle.RowButton("Choose…", "The file read while the step that makes it is off.")) asked = PanelStyle.FileAsked.Choose;
            }
            return asked;
        }

        // A path inside the project is kept relative to it: the scene then goes with the project.
        private static string Kept(string chosen)
        {
            string project = Toolchain.ProjectDirectory.Replace('\\', '/').TrimEnd('/') + "/";
            chosen = chosen.Replace('\\', '/');
            return chosen.StartsWith(project, System.StringComparison.Ordinal) ? chosen.Substring(project.Length) : chosen;
        }

        /// <summary>
        /// The display's moves: show the file as it is, run the reconstruction (its steps, or its command), show a
        /// reconstruction made before; under them the experiment's steps, a row each (<see cref="DrawStepList(EventDisplay)"/>);
        /// then what runs, with Stop, or how the last one went.
        /// </summary>
        internal static void DrawMoves(EventDisplay display)
        {
            string missing = display.Missing();
            string busy = EventDisplayRun.BusyWith();
            Pipeline plan = PlanOf(display, out string planProblem);
            bool steps = display.Steps != null;
            string output = display.ReconstructionOutput;
            EventDisplayCommand asked = !steps && missing == null ? display.Reconstruction(output) : null;
            bool reconstructs = steps ? plan != null && plan.Cannot == null && plan.Running.Count > 0 : asked?.Line != null;
            // what Read file reads: for a display with steps, the file they read first, which a step may make
            string show = steps ? plan?.Value("input") ?? string.Empty : display.EventFile ?? string.Empty;
            // looked at every second and a half at most (FileLooks): the moves are drawn at each pass of the window
            bool showThere = !steps || (show.Length > 0 && FileLooks.Of(ExperimentScene.Absolute(show)).IsFile);
            bool made = FileLooks.Of(output).IsFile;
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                // the three share the row's width, however narrow: none asks for more than its share
                using (new EditorGUI.DisabledScope(busy != null || missing != null || !showThere))
                {
                    string tip = busy ?? missing ?? (showThere ? $"Reads {display.Events} events of {Path.GetFileName(show)} as they are, in place of the events kept." : MadeFirst(plan, show));
                    if (GUILayout.Button(new GUIContent("Read file", tip), GUILayout.MinWidth(0)))
                    {
                        TopLine.Clear();
                        EventDisplayRun.Show(display);
                    }
                }
                using (new EditorGUI.DisabledScope(busy != null || missing != null || !reconstructs))
                {
                    string tip = busy ?? missing ?? (steps
                        ? planProblem ?? plan?.Cannot ?? (reconstructs ? ReconstructSaid(plan) : "Nothing runs here.")
                        : reconstructs ? $"Runs the command above in your login shell, then shows what it wrote ({output}) with the generation and the simulation it was made from." : asked?.Problem ?? display.NoReconstruction);
                    if (GUILayout.Button(new GUIContent("Reconstruct", tip), GUILayout.MinWidth(0)))
                    {
                        TopLine.Clear();
                        EventDisplayRun.Reconstruct(display);
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(busy != null || !made))
                {
                    string tip = busy ?? (made ? "Reads the reconstruction made before, with the generation and the simulation it was made from: " + output
                        : steps ? $"Nothing reconstructed yet: Reconstruct writes {Path.GetFileName(output)}." : "No reconstruction has been made yet.");
                    if (GUILayout.Button(new GUIContent("Read result", tip), GUILayout.MinWidth(0)))
                    {
                        TopLine.Clear();
                        EventDisplayRun.ShowReconstruction(display);
                    }
                }
            }
            if (missing != null) PanelStyle.Warning(missing);
            if (plan != null && plan.Steps.Count > 0) DrawStepList(display, plan);
            if (EventDisplayRun.Running)
            {
                bool step = EventDisplayRun.RunningStep != null;
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect bar = EditorGUILayout.GetControlRect(false, 18f);
                    string now = step ? EventDisplayRun.RunningSaid : $"{EventDisplayRun.Status} {EventDisplayRun.RunningFor:F0} s";
                    EditorGUI.ProgressBar(bar, (float)(EventDisplayRun.RunningFor % 4.0 / 4.0), PanelStyle.CutAtEnd(now, EditorStyles.label, Mathf.Max(0f, bar.width - 10f)));
                    if (PanelStyle.RowButton("Stop", step ? "Stops the step running: the steps after it are not run, and the events shown stay as they are." : "Stops the command; the events shown stay as they are."))
                    {
                        EventDisplayRun.Stop();
                        GUIUtility.ExitGUI();
                    }
                }
            }
            else if (!string.IsNullOrEmpty(EventDisplayRun.Status))
            {
                if (EventDisplayRun.LastFailed) PanelStyle.Warning(EventDisplayRun.Status, EventDisplayRun.StatusMore);
                else PanelStyle.Note(EventDisplayRun.Status, EventDisplayRun.StatusMore);
            }
        }

        // Why Read file waits: the step that makes the file it reads, run first ("Simulate makes it first: Reconstruct, or ▸ on
        // Simulate."), or the file not there.
        private static string MadeFirst(Pipeline plan, string show)
        {
            if (plan != null)
                foreach (PlannedStep step in plan.Steps)
                    if (step.On && step.Here && step.Writes.ContainsKey("input"))
                        return $"{step.Step.Title} makes it first: Reconstruct, or ▸ on {step.Step.Title}.";
            return show.Length > 0 ? $"{Path.GetFileName(show)} is not there." : "No file of events to read.";
        }

        // What Reconstruct does with a display's steps: "Runs Merge then Reconstruct in your login shell, then reads
        // pions.reconstructed.root. Segment runs on the cluster."
        private static string ReconstructSaid(Pipeline plan)
        {
            var titles = new List<string>();
            bool reads = false;
            foreach (PlannedStep step in plan.Running)
            {
                titles.Add(step.Step.Title);
                reads |= step.Writes.ContainsKey("output");
            }
            string said = $"Runs {string.Join(" then ", titles)} " + (plan.RunIn.Length > 0 ? "through Run in" : "in your login shell")
                          + (reads ? $", then reads {Path.GetFileName(plan.Value("output"))}." : ".");
            foreach (PlannedStep step in plan.Steps)
                if (step.Step.Place == StepPlace.Elsewhere) said += $" {step.Step.Title} runs {step.Step.Elsewhere ?? "elsewhere"}.";
            return said;
        }

        /// <summary>
        /// The log of the steps running, or of the last run, folded at first (<see cref="RunLogView"/>): a button for each step,
        /// its last lines in the code's look, each in the colour of what it is (<paramref name="display"/>'s word on them, with
        /// RootView's). Once the scripts were reloaded since the last run, the end of each of its steps' log files.
        /// </summary>
        internal static void DrawLog(EventDisplay display)
        {
            PipelineRunner.Chain chain = PipelineRunner.Current ?? PipelineRunner.Last;
            if (chain != null)
            {
                if (RunLogView.Ran(chain)) RunLogView.Reconstruction.Draw(chain, PipelineRunner.Running ? "Log" : "Log of the last run");
                return;
            }
            RunLogView.Reconstruction.DrawKept("Log of the last run", display != null ? display.KindOfLogLine : (System.Func<PlannedStep, string, LogLineKind?>)null);
        }
    }
}
