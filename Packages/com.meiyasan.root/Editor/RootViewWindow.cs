using System;
using System.Collections.Generic;
using RootView.Physics;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What every window of RootView is: a window of its own, to dock where it suits, made of sections
    /// one under the other, each folded or open by a click on its title (several at once, so a tall
    /// window is used whole; Alt click: that one alone). Above them, at most a row or two of what is used
    /// all the time or of the one thing still missing (<see cref="TopRows"/>), which stay in sight while
    /// the sections scroll.
    /// </summary>
    public abstract class RootViewWindow : EditorWindow
    {
        [SerializeField] private int tab;
        [SerializeField] private Vector2 scroll;

        /// <summary>The window's name on its tab.</summary>
        protected abstract string Title { get; }
        /// <summary>What the window is for, in a line (its tab's tooltip).</summary>
        protected abstract string Purpose { get; }
        /// <summary>The sections, at most five, a word or two each.</summary>
        protected abstract GUIContent[] TabNames { get; }
        /// <summary>Draws a section's page.</summary>
        protected abstract void Page(int tab);
        /// <summary>What stays above the sections, whatever is open; nothing by default. True when it drew something.</summary>
        protected virtual bool TopRows() => false;

        // Which sections are open: the first one, until the user opens or folds others. Kept with the window.
        [SerializeField] private List<bool> open = new List<bool>();
        [System.NonSerialized] private int goTo = -1;

        private bool IsOpen(int section)
        {
            while (open.Count < TabNames.Length) open.Add(open.Count == 0);
            return section >= 0 && section < open.Count && open[section];
        }

        /// <summary>
        /// The section last asked for. Set, that section is opened (the others stay as they are) and the
        /// window scrolls to it.
        /// </summary>
        public int TabShown
        {
            get => Mathf.Clamp(tab, 0, Mathf.Max(0, TabNames.Length - 1));
            set
            {
                tab = Mathf.Clamp(value, 0, Mathf.Max(0, TabNames.Length - 1));
                IsOpen(tab);
                open[tab] = true;
                goTo = tab;
                Repaint();
            }
        }

        /// <summary>Opens one section and folds the others (what an Alt click on its title does).</summary>
        public void ShowOnly(int section)
        {
            IsOpen(0);
            for (int i = 0; i < open.Count; i++) open[i] = i == section;
            tab = Mathf.Clamp(section, 0, Mathf.Max(0, TabNames.Length - 1));
            scroll = Vector2.zero;
            Repaint();
        }

        private static readonly List<RootViewWindow> shown = new List<RootViewWindow>();
        private static GUIStyle top;

        protected virtual void OnEnable()
        {
            titleContent = new GUIContent(Title, Purpose);
            if (!shown.Contains(this)) shown.Add(this);
            wantsMouseMove = true; // a table lights the row under the pointer
        }

        protected virtual void OnDisable() => shown.Remove(this);

        private static float pageHeight;

        /// <summary>
        /// The height a list on a page may take so that the page fills its window and no more: the window's
        /// height less what the page draws besides the list (<paramref name="besides"/>). Drawn anywhere
        /// else (the Inspector), <paramref name="elsewhere"/>.
        /// </summary>
        public static float ListRoom(float elsewhere, float besides) =>
            pageHeight > 0f ? Mathf.Max(160f, pageHeight - besides) : elsewhere;

        // what the pages show moves with the clock and with work done elsewhere
        private void OnInspectorUpdate() => Repaint();

        /// <summary>
        /// Asks every window of RootView that is open to draw itself again: their pages are drawn by
        /// windows that are never shown themselves, whose own Repaint does nothing.
        /// </summary>
        public static void RepaintAll()
        {
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                if (shown[i] == null) shown.RemoveAt(i);
                else shown[i].Repaint();
            }
        }

        private void OnGUI()
        {
            // the scrollbar's strip is always there: the sections reach it, and the rows above stop where theirs do
            float bar = GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.horizontal;
            if (top == null)
            {
                top = new GUIStyle { padding = new RectOffset(PanelStyle.BodyStyle.padding.left, PanelStyle.BodyStyle.padding.right + Mathf.RoundToInt(bar), 6, 2) };
            }
            if (titleContent.text != Title) titleContent = new GUIContent(Title, Purpose);
            if (EventPlayer.Playing || FireRun.Running || PodioTools.Reading || EventDisplayRun.Running) Repaint();
            float room = Mathf.Max(100f, position.width - bar);
            (float labelWas, bool wideWas) = PanelStyle.FitLabels(room);
            float lineWas = PanelStyle.lineWidth;
            PanelStyle.lineWidth = room - PanelStyle.BodyStyle.padding.horizontal;
            try
            {
                EditorGUILayout.BeginVertical(top);
                bool above = TopRows();
                EditorGUILayout.EndVertical();
                // what scrolls passes under a line, not flush under the rows that stay
                if (above) PanelStyle.Rule();
                GUIContent[] names = TabNames;
                int opened = 0;
                for (int i = 0; i < names.Length; i++) if (IsOpen(i)) opened++;
                scroll = EditorGUILayout.BeginScrollView(scroll, false, true, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
                scroll.x = 0f; // up and down only
                EditorGUILayout.BeginVertical(GUILayout.Width(room));
                try
                {
                    for (int i = 0; i < names.Length; i++)
                    {
                        bool was = IsOpen(i);
                        bool alone = false, now = true;
                        Rect title = default;
                        if (names.Length > 1) now = PanelStyle.Section(was, names[i], out alone, out title);
                        if (goTo == i && UnityEngine.Event.current.type == EventType.Repaint)
                        {
                            // the section asked for, brought to the top of what is seen
                            scroll.y = Mathf.Max(0f, title.y - 2f);
                            goTo = -1;
                            Repaint();
                        }
                        if (alone)
                        {
                            ShowOnly(i);
                            GUIUtility.ExitGUI();
                        }
                        if (now != was)
                        {
                            // opened or folded: drawn from its own layout pass, not against this one's
                            open[i] = now;
                            if (now) tab = i;
                            GUIUtility.ExitGUI();
                        }
                        if (!now) continue;
                        // a list fills the window only when its section is the one open
                        pageHeight = opened == 1 ? position.height : 0f;
                        EditorGUILayout.BeginVertical(PanelStyle.BodyStyle);
                        Page(i);
                        EditorGUILayout.EndVertical();
                    }
                }
                finally
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndVertical();
                    EditorGUILayout.EndScrollView();
                    pageHeight = 0f;
                }
            }
            finally
            {
                EditorGUIUtility.labelWidth = labelWas;
                EditorGUIUtility.wideMode = wideWas;
                PanelStyle.lineWidth = lineWas;
            }
        }

        // ---- opening, beside the others -----------------------------------------------------------

        internal static readonly System.Reflection.FieldInfo ParentField = typeof(EditorWindow).GetField("m_Parent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        /// <summary>
        /// Opens a window of RootView on a section (the one it was on, if none is given). The first time it is
        /// put beside another window of RootView that is shown, else beside the Inspector; from then on it
        /// stays where the user docks it.
        /// </summary>
        public static T Open<T>(int onTab = -1, bool focus = true) where T : RootViewWindow
        {
            bool existed = HasOpenInstances<T>();
            object dock = existed ? null : DockToJoin(typeof(T));
            T window = GetWindow<T>(null, focus);
            if (!existed) Join(window, dock);
            if (onTab >= 0) window.TabShown = onTab;
            window.Show();
            window.Repaint();
            HostedPages.CloseReplacedWindows();
            return window;
        }

        // (GetWindow's "dock next to" can find one of the hidden hosted windows and leave the new one floating.)
        private static object DockToJoin(Type opening)
        {
            if (ParentField == null) return null;
            object inspectorDock = null, ownDock = null;
            foreach (EditorWindow one in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (one == null) continue;
                object dock = ParentField.GetValue(one);
                if (dock == null) continue;
                if (one is RootViewWindow && one.GetType() != opening && ownDock == null) ownDock = dock;
                if (inspectorDock == null && one.GetType().Name == "InspectorWindow") inspectorDock = dock;
            }
            return ownDock ?? inspectorDock;
        }

        private static void Join(EditorWindow window, object dock)
        {
            if (dock == null || ParentField == null) return;
            try
            {
                object mine = ParentField.GetValue(window);
                if (mine == null || ReferenceEquals(mine, dock)) return;
                var remove = mine.GetType().GetMethod("RemoveTab", new[] { typeof(EditorWindow), typeof(bool), typeof(bool) });
                var add = dock.GetType().GetMethod("AddTab", new[] { typeof(EditorWindow), typeof(bool) });
                if (remove == null || add == null) return;
                remove.Invoke(mine, new object[] { window, true, false });
                add.Invoke(dock, new object[] { window, true });
            }
            catch (Exception e)
            {
                Debug.LogWarning("RootView: the window could not join a dock and stays where it is: " + e.Message);
            }
        }
    }

    /// <summary>
    /// The pages the windows of RootView draw are the code of windows that are never shown themselves
    /// (events, geometry, field, the event's tables): one hidden instance of each, shared by every window,
    /// the Inspector's panels and the Scene view's.
    /// </summary>
    public static class HostedPages
    {
        /// <summary>
        /// The one hidden instance of a window whose pages are drawn elsewhere: the one already made, or a
        /// new one. Hidden instances outlive a script reload while the references to them do not; making
        /// one each time had them pile up.
        /// </summary>
        public static T Instance<T>() where T : EditorWindow
        {
            T found = null;
            var parent = RootViewWindow.ParentField;
            foreach (T one in Resources.FindObjectsOfTypeAll<T>())
            {
                if (one == null || (one.hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave) continue;
                if (parent != null && parent.GetValue(one) != null) continue; // shown: not one of the hidden ones
                if (found == null) found = one;
                else UnityEngine.Object.DestroyImmediate(one); // a duplicate left by an earlier reload
            }
            if (found == null)
            {
                found = ScriptableObject.CreateInstance<T>();
                found.hideFlags = HideFlags.HideAndDontSave;
            }
            return found;
        }

        /// <summary>The windows RootView's replace, if any is still open (docked in a saved layout): closed.</summary>
        public static void CloseReplacedWindows()
        {
            var parent = RootViewWindow.ParentField;
            foreach (EditorWindow one in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (one == null) continue;
                if (!(one is EventsWindow || one is GeometryWindow || one is FieldWindow || one is EventBrowserWindow || one is SourcesWindow)) continue;
                // only those shown: the hidden ones are the pages hosted in the windows and in the Inspector
                if (parent == null || parent.GetValue(one) == null) continue;
                one.Close();
            }
        }
    }
}
