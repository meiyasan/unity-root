using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The ROOT Viewer: what ROOT reads, shown as it is. One of RootView's windows, each its own to dock:
    ///
    ///   ROOT Viewer    — the detector's geometry, the magnetic field, an event file and the events read
    ///                    from it, scored maps, and how the detector is looked at and cut (this window)
    ///   Event Display  — the event shown: playing it, what of it is drawn and in which colours
    ///   Geant4 Viewer  — the particle gun and the simulation run here, with their own events
    ///   ROOT Plot      — the plots
    ///
    /// What each page draws is the code of windows that are never shown themselves (<see cref="HostedPages"/>).
    /// </summary>
    public sealed class RootWindow : RootViewWindow
    {
        public enum Tab { Geometry, Field, Events, Maps, View }

        public const int CameraSectionTab = 0, CameraCutTab = 1, ExplodedTab = 2, GridTab = 3;

        private static readonly GUIContent[] Names =
        {
            new GUIContent("Geometry", "The geometry file, its parts and systems, the volume tree, materials, changes and export."),
            new GUIContent("Field", "Which magnetic field — none, uniform or a map — and how it is drawn."),
            new GUIContent("Events", "An event file, what it holds, and the events read from it as they are."),
            new GUIContent("Maps", "Dose, fluence and the like scored on a grid over the detector."),
            new GUIContent("View", "How the detector is looked at: the camera, the section, the camera's cut, the exploded view, grids."),
        };

        private static readonly GUIContent[] ViewKinds =
        {
            new GUIContent("Section", "A wedge or a plane removed about an axis, following the camera or fixed."),
            new GUIContent("Camera cut", "Everything nearer than a plane in front of the camera removed."),
            new GUIContent("Exploded", "The subsystems moved apart along the beam."),
            new GUIContent("Grid", "The detector's grids, its cameras and the background."),
        };

        [SerializeField] private int viewKind;

        protected override string Title => "ROOT Viewer";
        protected override string Purpose => "What ROOT reads, as it is: the detector's geometry, the field, an event file, scored maps, and how the detector is looked at.";
        protected override GUIContent[] TabNames => Names;

        [MenuItem("ROOT/Viewer", priority = 0)]
        public static void ShowWindow() => Open(NoGeometry ? Tab.Geometry : (Tab)(-1));

        /// <summary>Opens the ROOT Viewer on a section.</summary>
        public static RootWindow Open(Tab tab) => Open<RootWindow>((int)tab);

        /// <summary>The windows RootView's replace, if any is still open: closed.</summary>
        public static void CloseReplacedWindows() => HostedPages.CloseReplacedWindows();

        protected override bool TopRows() => NextStep();

        protected override void Page(int tab)
        {
            switch ((Tab)tab)
            {
                case Tab.Geometry:
                    HostedPages.Instance<GeometryWindow>().DrawContent(true, withFile: true);
                    break;
                case Tab.Field:
                {
                    FieldWindow field = HostedPages.Instance<FieldWindow>();
                    FieldWindow.FieldRow();
                    PanelStyle.Rule();
                    field.DrawField();
                    // no detector shown, nothing is drawn: no header over an empty section
                    if (FieldTools.Settings.Source != FieldSource.None && FieldTools.Settings.Show && FieldTools.VolumeOnDetector() != null)
                    {
                        PanelStyle.Header("How it is drawn", "Isolines, wash, slice, opacity, field lines, palette, range.");
                        field.DrawLook();
                    }
                    break;
                }
                case Tab.Events:
                    HostedPages.Instance<EventsWindow>().EventFilePage();
                    break;
                case Tab.Maps:
                    ScoredMapsPanel.Draw();
                    break;
                default:
                    GeometryWindow.CameraRow("Scene view");
                    PanelStyle.Rule();
                    viewKind = PanelStyle.Segmented(Mathf.Clamp(viewKind, 0, ViewKinds.Length - 1), ViewKinds);
                    DetectorViewPanelEditor.DrawView(ShownView, viewKind == CameraSectionTab ? ViewPanelKind.Section : viewKind == CameraCutTab ? ViewPanelKind.CameraCut : viewKind == ExplodedTab ? ViewPanelKind.Exploded : ViewPanelKind.Grid);
                    break;
            }
        }

        private static DetectorRenderer Shown => DetectorImport.Shown;

        private static DetectorView ShownView => Shown != null ? DetectorImport.ViewOf(Shown) : null;

        // Nothing to show and nothing on its way: not the moment after a reload or a scene's opening, when the
        // scene's detector is there but has not come back yet (asking for a geometry then was wrong, and flickered).
        private static bool NoGeometry
        {
            get
            {
                if (Shown != null || DetectorRenderer.All.Count > 0) return false;
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return false;
                ExperimentScene experiment = ExperimentScene.OfActiveScene();
                if (experiment != null && !string.IsNullOrEmpty(experiment.GeometryFile)) return false;
                return UnityEngine.Object.FindAnyObjectByType<DetectorRenderer>(FindObjectsInactive.Include) == null;
            }
        }

        // What is missing before anything can be shown, one thing at a time, with the button that does it:
        // ROOT itself, then the bridge to it, then a geometry. Nothing is drawn once all three are there
        // (false then).
        private static bool NextStep()
        {
            string said, does = null, tip = null;
            Action step = null;
            Tool root = Toolchain.Get("root");
            if (root == null || !root.Found)
            {
                said = "ROOT was not found on this computer.";
                does = "Report";
                tip = "RootView reads geometry and events through ROOT. Report writes what was looked for, and where, to the Console.";
                step = () => EditorApplication.ExecuteMenuItem("ROOT/Toolchain/Report To Console");
            }
            else if (BridgeBuild.Running)
            {
                PanelStyle.Note("Building " + BridgeBuild.What + "…", "The editor stays usable while it builds.");
                return true;
            }
            else if (!Toolchain.BridgeIsBuilt)
            {
                said = "First, build the bridge to ROOT.";
                does = "Build bridge";
                tip = "The bridge reads geometry and events through ROOT. It is built once and takes a minute or two (" + Where.BuildBridge + ").";
                step = () => EditorApplication.ExecuteMenuItem("ROOT/Toolchain/Build Bridge");
            }
            else if (NoGeometry)
            {
                said = "Next, open a detector geometry.";
                does = "Open…";
                tip = "A GDML file, or a ROOT file holding one.";
                step = () => EditorApplication.ExecuteMenuItem("ROOT/Geometry/Open GDML Or ROOT File…");
            }
            else if (Toolchain.BridgeIsStale && !BridgeBuild.Running)
            {
                said = "The bridge to ROOT is older than the package.";
                does = "Rebuild";
                tip = "Builds the bridge again (" + Where.BuildBridge + ").";
                step = () => EditorApplication.ExecuteMenuItem("ROOT/Toolchain/Build Bridge");
            }
            else return false;
            if (PanelStyle.Callout(said, does, tip)) EditorApplication.delayCall += () => step();
            return true;
        }

    }

    /// <summary>
    /// A layout saved with the windows RootView's replace brings them back: once the editor is up, the
    /// window that has their pages takes their place and they close. (A static class of its own: a window
    /// class's static constructor runs while Unity reads windows back.)
    /// </summary>
    [InitializeOnLoad]
    internal static class RootWindowTakeover
    {
        static RootWindowTakeover()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update += TakeOverOnce;
        }

        private static void TakeOverOnce()
        {
            EditorApplication.update -= TakeOverOnce;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var parent = RootViewWindow.ParentField;
            foreach (EditorWindow one in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if ((one is EventsWindow || one is GeometryWindow) && parent != null && parent.GetValue(one) != null)
                {
                    if (one is EventsWindow) EventDisplayWindow.Open(EventDisplayWindow.Tab.Event);
                    else RootWindow.Open(RootWindow.Tab.Geometry);
                    return;
                }
        }
    }
}
