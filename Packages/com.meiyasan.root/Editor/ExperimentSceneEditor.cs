using System.Collections.Generic;
using System.IO;
using RootView.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>An experiment's Inspector: its settings as ever, and under them its files, there or not, each to choose.</summary>
    [CustomEditor(typeof(ExperimentScene))]
    internal sealed class ExperimentSceneEditor : Editor
    {
        // The fields under the names the viewer uses, with their units: the Inspector's own names come from the
        // code's (Detail Depth, Radius Cm, Time Window Ns).
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "DetailDepth", "Detail Level" }, { "Tesla", "Tesla (T)" }, { "RadiusCm", "Radius (cm)" }, { "HalfLengthCm", "Half Length (cm)" },
            { "TimeWindowNs", "Time Window (± ns)" },
        };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty property = serializedObject.GetIterator();
            for (bool first = true; property.NextVisible(first); first = false)
            {
                if (property.name == "m_Script")
                {
                    using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(property);
                    continue;
                }
                if (Names.TryGetValue(property.name, out string name)) EditorGUILayout.PropertyField(property, new GUIContent(name, property.tooltip), true);
                else EditorGUILayout.PropertyField(property, true);
            }
            serializedObject.ApplyModifiedProperties();
            if (target != ExperimentScene.OfActiveScene()) return;
            // the rows under a header of this Inspector's, with its space above (the rows' own is a page's first)
            PanelStyle.Header("The scene's files", "What the scene's experiment is made of: its geometry, its field, its events.");
            FileDrop.FilesGUI(false);
        }
    }
}
