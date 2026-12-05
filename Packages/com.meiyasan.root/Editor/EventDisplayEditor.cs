using System.Collections.Generic;
using System.IO;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The Inspector of an experiment's event display, whatever the experiment: what is to be provided
    /// (each file there or missing, to choose), the experiment's own settings, what the event shown holds
    /// of each stage, and the chain's two moves — show the file as it is, run the reconstruction.
    /// </summary>
    [CustomEditor(typeof(EventDisplay), true)]
    internal sealed class EventDisplayEditor : Editor
    {
        private static bool logOpen;
        private static Vector2 logScroll;

        public override bool RequiresConstantRepaint() => EventDisplayRun.Running || FireRun.Running || PodioTools.Reading;

        public override void OnInspectorGUI()
        {
            var display = (EventDisplay)target;
            serializedObject.Update();
            PanelStyle.Header("Setup", "The same as " + Where.EventDisplaySetup + ".", () =>
            {
                if (GUILayout.Button(new GUIContent("Open the window", "The Event Display, on its Setup section: " + Where.EventDisplaySetup + "."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    EventDisplayWindow.Open(EventDisplayWindow.Tab.Setup);
            }, true);
            EventDisplaySetup.Row();
            PanelStyle.Header("Files", "The files this experiment's display reads. The geometry and the field are the scene's (" + nameof(ExperimentScene) + ", above).");
            DrawFiles(display, serializedObject);
            PanelStyle.Header("Reconstruction", "The experiment's own, run on the simulation file. A file is shown as it is: what it holds of each stage, never a new simulation over it.");
            DrawSettings(display, serializedObject);
            serializedObject.ApplyModifiedProperties();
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

        /// <summary>The display's own settings: its other fields.</summary>
        internal static void DrawSettings(EventDisplay display, SerializedObject serialized)
        {
            var isInput = new HashSet<string>();
            foreach (EventDisplay.InputFile input in display.Inputs()) isInput.Add(input.Field.Name);
            bool any = false;
            SerializedProperty property = serialized.GetIterator();
            for (bool first = true; property.NextVisible(first); first = false)
            {
                if (property.name == "m_Script" || isInput.Contains(property.name)) continue;
                any = true;
                EditorGUILayout.PropertyField(property, true);
            }
            if (!any) PanelStyle.Note("This display has no setting of its own.");
        }

        private static void InputRow(EventDisplay.InputFile input, SerializedObject serialized)
        {
            SerializedProperty property = serialized.FindProperty(input.Field.Name);
            if (property == null) return; // not serialized: nothing to set here
            bool folder = input.Is.Extension == "/";
            var name = new GUIContent(input.Is.Label, property.tooltip);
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

        /// <summary>The chain's moves: show the file as it is, run the reconstruction, show a reconstruction made before; and how the last one went.</summary>
        internal static void DrawMoves(EventDisplay display)
        {
            string missing = display.Missing();
            bool busy = EventDisplayRun.Running || FireRun.Running || PodioTools.Reading || Geant4Tools.Running;
            bool reconstructs = missing == null && display.Reconstruction(display.ReconstructionOutput) != null;
            string output = display.ReconstructionOutput;
            bool made = File.Exists(output);
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(1); // the three share the row's width, however narrow
                using (new EditorGUI.DisabledScope(busy || missing != null))
                {
                    if (GUILayout.Button(new GUIContent("Show file", missing ?? $"Reads {display.Events} events of {Path.GetFileName(display.EventFile ?? string.Empty)} as they are, in place of the events kept.")))
                        EventDisplayRun.Show(display);
                }
                using (new EditorGUI.DisabledScope(busy || !reconstructs))
                {
                    string tip = missing ?? (reconstructs ? $"Runs the experiment's reconstruction on the file, then shows what it wrote ({output}) with the generation and the simulation it was made from." : display.NoReconstruction);
                    if (GUILayout.Button(new GUIContent("Reconstruct", tip))) EventDisplayRun.Reconstruct(display);
                }
                using (new EditorGUI.DisabledScope(busy || !made))
                {
                    if (GUILayout.Button(new GUIContent("Show reconstruction", made ? "Reads the reconstruction made before: " + output : "None has been made yet.")))
                        EventDisplayRun.ShowReconstruction(display);
                }
            }
            if (missing != null) PanelStyle.Warning(missing);
            if (EventDisplayRun.Running)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect bar = EditorGUILayout.GetControlRect(false, 18f);
                    EditorGUI.ProgressBar(bar, (float)(EventDisplayRun.RunningFor % 4.0 / 4.0), $"{EventDisplayRun.Status} {EventDisplayRun.RunningFor:F0} s");
                    if (PanelStyle.RowButton("Stop", "Stops the program; the events shown stay as they are.")) EventDisplayRun.Stop();
                }
            }
            else if (!string.IsNullOrEmpty(EventDisplayRun.Status))
            {
                if (EventDisplayRun.LastFailed) PanelStyle.Warning(EventDisplayRun.Status);
                else PanelStyle.Note(EventDisplayRun.Status);
            }
        }

        /// <summary>What the last program wrote, folded.</summary>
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
