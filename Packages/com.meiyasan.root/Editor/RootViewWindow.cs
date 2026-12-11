using System;
using System.Collections.Generic;
using RootView.Physics;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What every window of RootView is: a window of its own, to dock where it suits, made of sections
    /// one under the other, in groups. A section is a bar across the window — a fold arrow, its title, a
    /// line saying how it stands, and a display button (an eye) where it stands for something drawn in the
    /// scene — and under the bar, when it is open, its page. Three things are done to a section, each with
    /// its own button:
    ///
    ///   display   the eye on its bar: what it stands for is drawn in the scene, or left out
    ///   open      a click on its bar opens or folds it (several at once; Alt click: that one alone)
    ///   expand    a page shows its everyday rows; the row at its foot, "Expand: …", shows the rest of
    ///             them under it, and reads "Compact" while they are shown
    ///
    /// The window's own two buttons do the same to all of it: Compact folds every section and shows only
    /// everyday rows, leaving the bars as a summary of everything; Expand opens every section. Above the
    /// sections, the rows used all the time or the one thing still missing (<see cref="TopRows"/>), which
    /// stay in sight while the sections scroll.
    /// </summary>
    public abstract class RootViewWindow : EditorWindow
    {
        [SerializeField] private int tab; // the section last asked for (named as saved layouts have it)
        [SerializeField] private Vector2 scroll;

        /// <summary>The window's name on its tab.</summary>
        protected abstract string Title { get; }
        /// <summary>What the window is for, in a line (its tab's tooltip).</summary>
        protected abstract string Purpose { get; }
        /// <summary>The sections: a word or two each, and what each is for as its tooltip.</summary>
        protected abstract GUIContent[] Sections { get; }
        /// <summary>
        /// Draws a section's page. Where the section has more than its everyday rows (<see cref="Details"/>),
        /// it is drawn twice: its everyday rows (<see cref="Everyday"/>), then, once expanded, the rest
        /// (<see cref="More"/>) under its Expand row.
        /// </summary>
        protected abstract void Page(int section);
        /// <summary>What stays above the sections, whatever is open; nothing by default. True when it drew something.</summary>
        protected virtual bool TopRows() => false;
        /// <summary>How a section stands, in a line at the right of its title, read folded or open ("73 parts", "none yet"); null for none.</summary>
        protected virtual string Summary(int tab) => null;
        /// <summary>Whether what a section stands for is drawn in the scene; null where a section has no such switch (its bar then has no display button).</summary>
        protected virtual bool? Displayed(int tab) => null;
        /// <summary>Draws what a section stands for, or leaves it out: what its bar's display button does.</summary>
        protected virtual void Display(int tab, bool on) { }
        /// <summary>What a section's display button draws or leaves out, in a few words, for its tooltip.</summary>
        protected virtual string DisplayTip(int tab) => null;
        /// <summary>The name of the group of sections that begins with this one, written small over its bar; null where none begins.</summary>
        protected virtual string GroupBefore(int tab) => null;
        /// <summary>Whether a section is open in a window opened for the first time.</summary>
        protected virtual bool OpenAtFirst(int tab) => tab == 0;
        /// <summary>A number that changes when the window's sections do: which were open is then forgotten, not read as the new ones'.</summary>
        protected virtual int SectionsVersion => 0;
        /// <summary>What a window puts at the left of its bar of buttons (Compact and Expand are at its right); nothing by default.</summary>
        protected virtual void BarLeft() { }
        /// <summary>
        /// What a section holds besides its everyday rows, in a few words ("tail, widths, rules"): what its
        /// Expand row says. Null: the section is its everyday rows, and has no such row.
        /// </summary>
        protected virtual string Details(int section) => null;
        /// <summary>What Compact puts away besides the sections: a window's own. Nothing by default.</summary>
        protected virtual void Compacted() { }
        /// <summary>Whether a window has something of its own for Compact to put away (see <see cref="Compacted"/>).</summary>
        protected virtual bool MoreToCompact => false;

        /// <summary>
        /// Which of a page's rows are drawn: all of them (anywhere but in a window's section — the Inspector,
        /// the Scene view's panels — and in a section that has no more than its everyday rows), a section's
        /// everyday rows, or the rest of them.
        /// </summary>
        public enum RowsDrawn { All, Everyday, More }

        /// <summary>Which rows the page being drawn is asked for. All, outside the drawing of a window's section.</summary>
        public static RowsDrawn Drawing { get; private set; } = RowsDrawn.All;
        /// <summary>Whether a page draws its everyday rows now.</summary>
        public static bool Everyday => Drawing != RowsDrawn.More;
        /// <summary>Whether a page draws the rows it keeps behind Expand now.</summary>
        public static bool More => Drawing != RowsDrawn.Everyday;

        /// <summary>
        /// While a window's section is drawn: whether its rest is shown under its everyday rows (so an everyday
        /// row need not offer the way to it). False anywhere else.
        /// </summary>
        public static bool ExpandedNow { get; private set; }

        // Which sections are open: at first those the window says, until the user opens or folds others; and
        // which show more than their everyday rows: none at first. Kept with the window.
        [SerializeField] private List<bool> open = new List<bool>();
        [SerializeField] private List<bool> expanded = new List<bool>();
        [SerializeField] private int openVersion;
        [System.NonSerialized] private int goTo = -1;

        private bool IsOpen(int section)
        {
            if (openVersion != SectionsVersion)
            {
                open.Clear();
                expanded.Clear();
                openVersion = SectionsVersion;
            }
            int sections = Sections.Length;
            while (open.Count < sections) open.Add(OpenAtFirst(open.Count));
            while (expanded.Count < sections) expanded.Add(false);
            return section >= 0 && section < open.Count && open[section];
        }

        /// <summary>Whether a section is open.</summary>
        public bool SectionOpen(int section) => IsOpen(section);

        /// <summary>Whether a section shows more than its everyday rows.</summary>
        public bool SectionExpanded(int section)
        {
            IsOpen(0);
            return section >= 0 && section < expanded.Count && expanded[section];
        }

        /// <summary>Shows the rest of a section's rows under its everyday ones, or the everyday ones alone.</summary>
        public void SetExpanded(int section, bool on)
        {
            IsOpen(0);
            if (section < 0 || section >= expanded.Count) return;
            expanded[section] = on;
            Repaint();
        }

        /// <summary>
        /// Folds every section and puts every section back to its everyday rows: the bars alone, each with
        /// how it stands — the whole window at a glance.
        /// </summary>
        public void Compact()
        {
            IsOpen(0);
            for (int i = 0; i < open.Count; i++) open[i] = false;
            for (int i = 0; i < expanded.Count; i++) expanded[i] = false;
            Compacted();
            scroll = Vector2.zero;
            Repaint();
        }

        /// <summary>Opens every section, each as it was left: at its everyday rows unless it was expanded.</summary>
        public void Expand()
        {
            IsOpen(0);
            for (int i = 0; i < open.Count; i++) open[i] = true;
            Repaint();
        }

        /// <summary>How many sections show more than their everyday rows.</summary>
        public int ExpandedCount
        {
            get
            {
                IsOpen(0);
                int n = 0;
                foreach (bool one in expanded) if (one) n++;
                return n;
            }
        }

        /// <summary>How many sections are open.</summary>
        public int OpenCount
        {
            get
            {
                IsOpen(0);
                int n = 0;
                foreach (bool one in open) if (one) n++;
                return n;
            }
        }

        /// <summary>
        /// The section last asked for. Set, that section is opened (the others stay as they are) and the
        /// window scrolls to it.
        /// </summary>
        public int SectionShown
        {
            get => Mathf.Clamp(tab, 0, Mathf.Max(0, Sections.Length - 1));
            set
            {
                tab = Mathf.Clamp(value, 0, Mathf.Max(0, Sections.Length - 1));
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
            tab = Mathf.Clamp(section, 0, Mathf.Max(0, Sections.Length - 1));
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
        // how tall the rows above the sections were when last drawn
        [System.NonSerialized] private float topHeight;

        /// <summary>
        /// The height a list on a page may take so that its section fills the window and no more, when it is
        /// the one section open: what the window has under its top rows and its bars, less what the page
        /// draws besides the list (<paramref name="besides"/>). With several sections open, or drawn anywhere
        /// else (the Inspector), <paramref name="elsewhere"/>.
        /// </summary>
        public static float ListRoom(float elsewhere, float besides) =>
            pageHeight > 0f ? Mathf.Max(160f, pageHeight - besides) : elsewhere;

        // what the pages show moves with the clock and with work done elsewhere
        private void OnInspectorUpdate() => Repaint();

        /// <summary>
        /// Asks every window of RootView that is open to draw itself again: what their pages ask for when they
        /// change (<see cref="HostedPage.Repaint"/>).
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
                GUIContent[] names = Sections;
                int opened = 0;
                for (int i = 0; i < names.Length; i++) if (IsOpen(i)) opened++;
                EditorGUILayout.BeginVertical(top);
                if (names.Length > 1) ButtonBar(names.Length, opened);
                bool above = TopRows();
                EditorGUILayout.EndVertical();
                // what scrolls passes under a line, not flush under the rows that stay
                if (above) PanelStyle.Rule();
                if (UnityEngine.Event.current.type == EventType.Repaint) topHeight = GUILayoutUtility.GetLastRect().yMax;
                // the bars and the groups' names, which a lone open section shares the window with
                float barsHeight = 0f;
                if (names.Length > 1)
                    for (int i = 0; i < names.Length; i++) barsHeight += 24f + (string.IsNullOrEmpty(GroupBefore(i)) ? 0f : 20f);
                scroll = EditorGUILayout.BeginScrollView(scroll, false, true, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
                scroll.x = 0f; // up and down only
                EditorGUILayout.BeginVertical(GUILayout.Width(room));
                try
                {
                    for (int i = 0; i < names.Length; i++)
                    {
                        bool was = IsOpen(i);
                        bool now = names.Length > 1 ? was : true; // a window of one section has no bar to fold it
                        Rect title = default;
                        if (names.Length > 1)
                        {
                            string group = GroupBefore(i);
                            if (!string.IsNullOrEmpty(group)) PanelStyle.SectionGroup(group);
                            bool? displayed = Displayed(i);
                            switch (PanelStyle.SectionBar(was, names[i], Summary(i), displayed, DisplayTip(i), out title))
                            {
                                case PanelStyle.BarAsked.Display:
                                    Display(i, !(displayed ?? false));
                                    SceneView.RepaintAll();
                                    RepaintAll();
                                    GUIUtility.ExitGUI();
                                    break;
                                case PanelStyle.BarAsked.Alone:
                                    ShowOnly(i);
                                    GUIUtility.ExitGUI();
                                    break;
                                case PanelStyle.BarAsked.Fold:
                                    now = !was;
                                    break;
                            }
                        }
                        if (goTo == i && UnityEngine.Event.current.type == EventType.Repaint)
                        {
                            // the section asked for, brought to the top of what is seen
                            scroll.y = Mathf.Max(0f, title.y - 2f);
                            goTo = -1;
                            Repaint();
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
                        pageHeight = opened == 1 ? Mathf.Max(1f, position.height - topHeight - barsHeight - PanelStyle.BodyStyle.padding.vertical) : 0f;
                        EditorGUILayout.BeginVertical(PanelStyle.BodyStyle);
                        try
                        {
                            string what = Details(i);
                            if (what == null) Page(i);
                            else
                            {
                                Drawing = RowsDrawn.Everyday;
                                ExpandedNow = expanded[i];
                                Page(i);
                                Drawing = RowsDrawn.All;
                                if (PanelStyle.ExpandRow(expanded[i], what))
                                {
                                    // the rest shown or put away: drawn from its own layout pass
                                    expanded[i] = !expanded[i];
                                    GUIUtility.ExitGUI();
                                }
                                if (expanded[i])
                                {
                                    Drawing = RowsDrawn.More;
                                    Page(i);
                                }
                            }
                        }
                        finally
                        {
                            Drawing = RowsDrawn.All; // whatever a page threw: the Inspector's hosts draw every row
                            ExpandedNow = false;
                        }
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

        // The window's own bar of buttons, above everything: at its left what the window puts there, at its
        // right Compact (every section folded and at its everyday rows: the bars, each with how it stands)
        // and Expand (every one open). Each is greyed when it would change nothing.
        private void ButtonBar(int sections, int opened)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                BarLeft();
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(opened == 0 && ExpandedCount == 0 && !MoreToCompact))
                    if (GUILayout.Button(new GUIContent("Compact", "Fold every section and show only the everyday rows: the window is then its bars alone, each saying how its section stands — everything at a glance. A click on a bar opens it again."), EditorStyles.miniButtonLeft, GUILayout.ExpandWidth(false), GUILayout.Height(BarHeight)))
                    {
                        Compact();
                        GUIUtility.ExitGUI();
                    }
                using (new EditorGUI.DisabledScope(opened == sections))
                    if (GUILayout.Button(new GUIContent("Expand", "Open every section, at its everyday rows: the row at a section's foot shows the rest of it. (A click on a bar opens or folds one; an Alt click opens it alone.)"), EditorStyles.miniButtonRight, GUILayout.ExpandWidth(false), GUILayout.Height(BarHeight)))
                    {
                        Expand();
                        GUIUtility.ExitGUI();
                    }
            }
            EditorGUILayout.Space(2);
        }

        /// <summary>How tall the buttons of a window's bar are: those a window puts at its left (<see cref="BarLeft"/>) take the same.</summary>
        public const float BarHeight = 20f;

        // ---- opening, beside the others -----------------------------------------------------------

        internal static readonly System.Reflection.FieldInfo ParentField = typeof(EditorWindow).GetField("m_Parent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        /// <summary>
        /// Opens a window of RootView on a section (the one it was on, if none is given), with the rest of
        /// that section's rows shown too if asked (<paramref name="expand"/>). The first time it is put
        /// beside another window of RootView that is shown, else beside the Inspector; from then on it stays
        /// where the user docks it.
        /// </summary>
        public static T Open<T>(int onSection = -1, bool focus = true, bool expand = false) where T : RootViewWindow
        {
            bool existed = HasOpenInstances<T>();
            object dock = existed ? null : DockToJoin(typeof(T));
            T window = GetWindow<T>(null, focus);
            if (!existed) Join(window, dock);
            if (onSection >= 0)
            {
                window.SectionShown = onSection;
                if (expand) window.SetExpanded(window.SectionShown, true);
            }
            window.Show();
            window.Repaint();
            HostedPages.CloseReplacedWindows();
            return window;
        }

        /// <summary>
        /// Puts a window of RootView in the place of one it replaces (a window a saved layout brought back):
        /// in that one's dock if none is open yet, and on the section that holds what the old one showed.
        /// The old window is the caller's to close.
        /// </summary>
        internal static T OpenInPlaceOf<T>(EditorWindow old, int section) where T : RootViewWindow
        {
            bool existed = HasOpenInstances<T>();
            object dock = existed || old == null || ParentField == null ? null : ParentField.GetValue(old);
            T window = GetWindow<T>(null, false);
            if (!existed) Join(window, dock ?? DockToJoin(typeof(T)));
            if (section >= 0) window.SectionShown = section;
            window.Show();
            window.Repaint();
            return window;
        }

        /// <summary>Puts a window that is not one of RootView's (the plots' canvas) beside RootView's windows, else beside the Inspector.</summary>
        internal static void DockBeside(EditorWindow window) => Join(window, DockToJoin(window.GetType()));

        // (GetWindow's "dock next to" can find a window that is not docked and leave the new one floating.)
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
    /// The pages the windows of RootView draw (events, geometry, field, the event's tables, the plots): one of
    /// each kind (<see cref="HostedPage"/>, never a window), shared by every window, the Inspector's panels
    /// and the Scene view's.
    /// </summary>
    [InitializeOnLoad]
    public static class HostedPages
    {
        // Found once per script reload: looking through every object at each call cost a frame its time.
        private static readonly Dictionary<Type, HostedPage> made = new Dictionary<Type, HostedPage>();

        static HostedPages()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.delayCall += SweepHiddenWindows;
        }

        /// <summary>
        /// The one page of a kind: the one already made, or a new one. Pages outlive a script reload while the
        /// references to them do not; making one each time had them pile up.
        /// </summary>
        public static T Instance<T>() where T : HostedPage
        {
            if (made.TryGetValue(typeof(T), out HostedPage kept) && kept != null) return (T)kept;
            T found = null;
            foreach (T one in Resources.FindObjectsOfTypeAll<T>())
            {
                if (one == null || (one.hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave) continue;
                if (found == null) found = one;
                else UnityEngine.Object.DestroyImmediate(one); // a duplicate left by an earlier reload
            }
            if (found == null)
            {
                found = ScriptableObject.CreateInstance<T>();
                found.hideFlags = HideFlags.HideAndDontSave;
            }
            made[typeof(T)] = found;
            return found;
        }

        /// <summary>
        /// True for a window of RootView that has no place in the editor's layout: made and never shown, or
        /// left from when pages were hidden windows. Unity takes such a window for a broken one ("Invalid editor
        /// window") whenever the layout changes, and undoes a view's maximizing.
        /// </summary>
        public static bool IsWithoutPlace(EditorWindow window) =>
            window != null && RootViewWindow.ParentField != null && RootViewWindow.ParentField.GetValue(window) == null
            && window.GetType().Namespace != null && window.GetType().Namespace.StartsWith("RootView", StringComparison.Ordinal);

        // The hidden windows the pages once were, if a reload kept any: gone.
        private static void SweepHiddenWindows()
        {
            foreach (EditorWindow one in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (IsWithoutPlace(one) && (one.hideFlags & HideFlags.HideAndDontSave) == HideFlags.HideAndDontSave)
                    UnityEngine.Object.DestroyImmediate(one);
        }

        /// <summary>The windows RootView's replace, if any is still open (docked in a saved layout): closed.</summary>
        public static void CloseReplacedWindows()
        {
            var parent = RootViewWindow.ParentField;
            foreach (EditorWindow one in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (one == null) continue;
                if (!(one is SourcesWindow || one is EventDisplayWindow || one is Geant4Window)) continue;
                // only those shown
                if (parent == null || parent.GetValue(one) == null) continue;
                one.Close();
            }
        }
    }
}
