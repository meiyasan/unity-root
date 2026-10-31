using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace RootView.EditorTools
{
    /// <summary>
    /// RootView's one gizmo in the Scene view: a band of buttons, one for each of the ROOT Viewer's
    /// sections — Player, Camera, Display, Physics, Detector — each with an icon of its own. A button
    /// opens that section's panel under it, as a dropdown that goes when the pointer clicks elsewhere.
    /// The panels are the ones the sections' overlays drew (<see cref="EventPlayerOverlay"/>,
    /// <see cref="DetectorViewOverlay"/>, <see cref="DisplayOverlay"/>, <see cref="PhysicsOverlay"/>,
    /// <see cref="DetectorOverlay"/>); those are no longer overlays of their own, so the Scene view
    /// shows one ROOT gizmo, not six. Everything else is in the ROOT window's sidebar.
    ///
    /// Camera and Detector are two things: Camera is how the detector is looked at (orbit, views,
    /// the detector's cameras, section and camera cuts, exploded view, grids); Detector is what is
    /// looked at (the geometry, its parts and systems).
    ///
    /// The band is always there: it is not in Unity's Overlay Menu, where it showed as a duplicate of
    /// the Detector button's icon. It sits inside the view, as the Overlay Menu does (a dark frame,
    /// buttons lit while what they open is open), not in the toolbar strip along the view's edge.
    /// </summary>
    [Overlay(typeof(SceneView), Id, "ROOT", defaultDisplay = true, defaultDockZone = DockZone.LeftColumn, defaultDockPosition = DockPosition.Bottom, defaultLayout = Layout.HorizontalToolbar)]
    [Icon(IconFolder + "d_DetectorView.png")]
    internal sealed class RootBand : ToolbarOverlay, ITransientOverlay
    {
        // A new id: Unity keeps where an overlay was docked under its id, and "RootView/Band" was kept
        // in the toolbar strip at the bottom of the view.
        public const string Id = "RootView/ROOT";
        public const string IconFolder = "Packages/io.glitchr.rootview/Editor/Icons/";

        public RootBand() : base(PlayerButton.Id, CameraButton.Id, DisplayButton.Id, PhysicsButton.Id, DetectorButton.Id) { }

        public override void OnCreated() => collapsedIcon = Icon("DetectorView");

        // Always shown, and so not listed in Unity's Overlay Menu: listed there it was a second rings
        // icon beside the band's own Detector button (a transient overlay has no menu entry).
        public bool visible => true;

        /// <summary>A RootView icon for the editor's skin.</summary>
        public static Texture2D Icon(string name) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(IconFolder + (EditorGUIUtility.isProSkin ? "d_" : "") + name + ".png");
    }

    /// <summary>A button of the band: its section's icon, lit while its panel is open, which it opens under it.</summary>
    internal abstract class SectionButton : EditorToolbarToggle
    {
        protected SectionButton(string iconName, string tip)
        {
            icon = RootBand.Icon(iconName);
            tooltip = tip;
            this.RegisterValueChangedCallback(_ => Press());
            schedule.Execute(() => SetValueWithoutNotify(SectionPopup.IsOpen(GetType()))).Every(100);
        }

        /// <summary>As a click on the button does: its panel opened under it, or closed (also for checking over MCP).</summary>
        public void Press() => SectionPopup.Toggle(GetType(), worldBound, this, MakePanel, Widest);

        protected abstract float Widest { get; }
        protected abstract VisualElement MakePanel();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class PlayerButton : SectionButton
    {
        public const string Id = "RootView/Band/Player";
        public PlayerButton() : base("EventPlayer", "Player: the event shown — back, step, play, the clock, how fast, the trail kept behind each particle.") { }
        protected override float Widest => EventPlayerOverlay.WidestPx;
        protected override VisualElement MakePanel() => new EventPlayerOverlay().CreatePanelContent();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class CameraButton : SectionButton
    {
        public const string Id = "RootView/Band/Camera";
        public CameraButton() : base("CameraSection", "Camera: how the detector is looked at — the orbit, standard views and the detector's cameras; the section, camera cut and cut objects; the exploded view; the grids.") { }
        protected override float Widest => DetectorViewOverlay.WidestPx;
        protected override VisualElement MakePanel() => new DetectorViewOverlay().CreatePanelContent();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class DisplayButton : SectionButton
    {
        public const string Id = "RootView/Band/Display";
        public DisplayButton() : base("DisplaySection", "Display: what is drawn — the event's stages, tracks and hits, the magnetic field, the outreach look and attract mode.") { }
        protected override float Widest => DisplayOverlay.WidestPx;
        protected override VisualElement MakePanel() => new DisplayOverlay().CreatePanelContent();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class PhysicsButton : SectionButton
    {
        public const string Id = "RootView/Band/Physics";
        public PhysicsButton() : base("PhysicsSection", "Physics: making events (Fire), what the filter leaves out, the plots.") { }
        protected override float Widest => PhysicsOverlay.WidestPx;
        protected override VisualElement MakePanel() => new PhysicsOverlay().CreatePanelContent();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class DetectorButton : SectionButton
    {
        public const string Id = "RootView/Band/Detector";
        public DetectorButton() : base("DetectorView", "Detector: what is looked at — the geometry shown, its parts and its systems.") { }
        protected override float Widest => DetectorOverlay.WidestPx;
        protected override VisualElement MakePanel() => new DetectorOverlay().CreatePanelContent();
    }

    /// <summary>
    /// A section's panel, opened at its button inside the Scene view itself — as Unity's own overlay
    /// panels open — below the button or above it, on the side with more room, and scrolled past it.
    /// Not a window of its own: one placed on screen from the button sat over the band it came from
    /// (a guess at the view's tab height), and went whenever the editor lost focus. Gone at a click
    /// elsewhere in the view, at Escape, or when its button is pressed again.
    /// </summary>
    internal static class SectionPopup
    {
        private static VisualElement open;
        private static System.Type openFor;
        private static EventCallback<PointerDownEvent> outside;
        private static EventCallback<KeyDownEvent> escape;
        private const float Gap = 4f, Margin = 8f;
        private const string PanelName = "rootview-section-panel";

        /// <summary>True while the panel of that section is open.</summary>
        public static bool IsOpen(System.Type section) => open != null && open.panel != null && openFor == section;

        /// <summary>The section's panel opened at its button, or closed if it was open.</summary>
        public static void Toggle(System.Type section, Rect button, VisualElement from, System.Func<VisualElement> make, float widest)
        {
            bool same = IsOpen(section);
            Close();
            if (same || from.panel == null) return;

            // Last in the view's overlay canvas, so over every overlay (in the view's root it was under
            // the floating Tools strip), and within the editor's styles (at the top of the window's
            // tree its words had no size and the rows folded to nothing); placed in that canvas's frame.
            VisualElement top = HostRoot(from);
            // one left from before a script reload, which no longer knows it
            top.Query<VisualElement>(PanelName).ToList().ForEach(stale => stale.RemoveFromHierarchy());
            Rect room = new Rect(0f, 0f, top.layout.width, top.layout.height);
            button = new Rect(top.WorldToLocal(button.position), button.size);
            float width = Mathf.Clamp(widest, 280f, Mathf.Max(280f, room.width - 2f * Margin));
            float below = room.height - button.yMax - Gap - Margin, above = button.yMin - Gap - Margin;
            bool down = below >= above;

            var frame = new VisualElement { name = PanelName };
            frame.style.position = Position.Absolute;
            frame.style.width = width;
            frame.style.left = Mathf.Clamp(button.x, Margin, Mathf.Max(Margin, room.width - width - Margin));
            if (down) frame.style.top = button.yMax + Gap;
            else frame.style.bottom = room.height - button.yMin + Gap;
            float tallest = Mathf.Max(80f, down ? below : above);
            frame.style.backgroundColor = EditorGUIUtility.isProSkin ? new Color(0.20f, 0.20f, 0.20f, 0.98f) : new Color(0.80f, 0.80f, 0.80f, 0.98f);
            Color edge = EditorGUIUtility.isProSkin ? new Color(0.09f, 0.09f, 0.09f) : new Color(0.55f, 0.55f, 0.55f);
            frame.style.borderTopColor = frame.style.borderBottomColor = frame.style.borderLeftColor = frame.style.borderRightColor = edge;
            frame.style.borderTopWidth = frame.style.borderBottomWidth = frame.style.borderLeftWidth = frame.style.borderRightWidth = 1;
            frame.style.borderTopLeftRadius = frame.style.borderTopRightRadius = frame.style.borderBottomLeftRadius = frame.style.borderBottomRightRadius = 6;
            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.style.flexGrow = 1;
            // The panel at its own height, never squeezed: a scroll view sizes its content to itself,
            // and the rows were pressed into 20 points. The frame is made as tall as the panel, up to
            // the room there is, and scrolls beyond.
            VisualElement content = make();
            content.style.flexShrink = 0;
            scroll.Add(content);
            frame.Add(scroll);
            frame.style.height = 40f;
            content.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                float wanted = Mathf.Min(tallest, content.layout.height + 4f); // its border, and a point of room: at exactly the content's height the scroll bar came
                if (Mathf.Abs(frame.resolvedStyle.height - wanted) > 0.5f) frame.style.height = wanted;
            });
            top.Add(frame);

            // A click elsewhere in the view closes it (the band's own buttons answer for themselves).
            outside = e =>
            {
                if (!(e.target is VisualElement hit)) return;
                if (frame.Contains(hit) || hit.GetFirstOfType<SectionButton>() != null || hit is SectionButton) return;
                Close();
            };
            escape = e => { if (e.keyCode == KeyCode.Escape) Close(); };
            from.panel.visualTree.RegisterCallback(outside, TrickleDown.TrickleDown);
            from.panel.visualTree.RegisterCallback(escape, TrickleDown.TrickleDown);
            open = frame;
            openFor = section;
        }

        private static VisualElement HostRoot(VisualElement from)
        {
            for (VisualElement up = from; up != null; up = up.hierarchy.parent)
                if (up.ClassListContains("unity-overlay-canvas")) return up;
            foreach (SceneView view in SceneView.sceneViews)
                if (view != null && view.rootVisualElement != null && view.rootVisualElement.panel == from.panel) return view.rootVisualElement;
            return from.panel.visualTree;
        }

        /// <summary>Closes the panel that is open, if one is.</summary>
        public static void Close()
        {
            if (open == null) return;
            VisualElement top = open.panel?.visualTree;
            if (top != null)
            {
                if (outside != null) top.UnregisterCallback(outside, TrickleDown.TrickleDown);
                if (escape != null) top.UnregisterCallback(escape, TrickleDown.TrickleDown);
            }
            open.RemoveFromHierarchy();
            open = null;
            openFor = null;
            outside = null;
            escape = null;
        }
    }
}
