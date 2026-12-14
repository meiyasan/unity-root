using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using Expression = System.Linq.Expressions.Expression;
using System.Reflection;
using System.Runtime.CompilerServices;
using RootView.Physics;
using UnityEditor;
using UnityEditor.SceneManagement;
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
            // the pointer's moves are heard, for what lights under it (HoverZone): a move that crosses no zone is not drawn.
            // Every event keeps its own layout pass (not wantsLessLayoutEvents): with fewer, a scroll, a drag, a key or a
            // command is handled against the layout of the last drawing, made before a run ended, a read added events or
            // the next event began to play, and GUILayout throws ("Getting control n's position in a group with only n
            // controls") when the rows have changed since.
            wantsMouseMove = true;
            wantsLessLayoutEvents = false;
            wantsMouseEnterLeaveWindow = true; // what was lit under the pointer as it left goes out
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

        // ---- drawn again: when what it shows changed --------------------------------------------------

        // When the window last drew itself (its Repaint pass), what it showed then (ShownStamp), and when it was last asked
        // to by the editor's updates (WhileBusy).
        [NonSerialized] private double drawnAt = double.NegativeInfinity, askedAt = double.NegativeInfinity;
        [NonSerialized] private long drawnStamp;

        /// <summary>
        /// How long a window goes at most without drawing itself again while nothing it shows moves, seconds: what changes
        /// without moving <see cref="ShownStamp"/> (a file come, a setting changed in another window) is seen within that.
        /// </summary>
        public const double IdleRepaintSeconds = 1.0;

        /// <summary>How many times a second a window draws itself at most while the event plays: its clock and slider move with it.</summary>
        public const double PlayingRepaintsPerSecond = 15;

        /// <summary>
        /// How many times a second a window draws itself at most while something runs (a read, a Fire, Geant4, the
        /// experiment's steps, a write): the bar of what runs and its clock move with it. A run lasts minutes; its steps' lines,
        /// as they come, are drawn by the runner's own asking, which this counts in.
        /// </summary>
        public const double RunningRepaintsPerSecond = 10;

        /// <summary>
        /// What the windows of RootView show, in a number that changes when it does: the event shown and the clock, the events
        /// kept, whether the event plays, how the event is drawn (the filter, the legend, the style), what runs and how the last
        /// run went (a read, a Fire, Geant4, the experiment's steps, a write, a bridge's build), the line of what failed, and
        /// what changed in the scene or the selection. Cheap to work out (a few fields read): a window looks at it ten times a
        /// second and draws itself again only once it moved, or after <see cref="IdleRepaintSeconds"/> all the same.
        /// </summary>
        public static long ShownStamp => RootViewRepaints.Stamp();

        // What moves the pages with the clock and with work done elsewhere: drawn again once what they show moved, or a
        // second after the last drawing (what moved without saying so). Not again within a fifteenth of a second of the last.
        // While a field of this window is being typed in, four times a second, for its caret to blink.
        private void OnInspectorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - drawnAt < 1.0 / PlayingRepaintsPerSecond) return;
            if (RootViewRepaints.Stamp() != drawnStamp || now - drawnAt >= IdleRepaintSeconds
                || (hasFocus && EditorGUIUtility.editingTextField && now - drawnAt >= CaretRepaintSeconds)) Repaint();
        }

        // How often a window being typed in draws itself at least, seconds: its field's caret blinks with it.
        private const double CaretRepaintSeconds = 0.25;

        /// <summary>
        /// Has every window of RootView that has not drawn itself for <paramref name="seconds"/> draw itself again: what the
        /// editor's updates ask while the event plays or something runs (<see cref="PlayingRepaintsPerSecond"/>,
        /// <see cref="RunningRepaintsPerSecond"/>). A window drawn since for another reason (the runner's lines) is not asked.
        /// </summary>
        internal static void RepaintOlderThan(double seconds)
        {
            double now = EditorApplication.timeSinceStartup;
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                RootViewWindow window = shown[i];
                if (window == null)
                {
                    shown.RemoveAt(i);
                    continue;
                }
                if (now - window.drawnAt < seconds || now - window.askedAt < seconds) continue;
                window.askedAt = now;
                window.Repaint();
            }
        }

        // ---- what lights under the pointer -----------------------------------------------------------

        // The zones of the window's last drawing, and which of them the pointer was in (HoverZones.At) as last seen.
        [NonSerialized] private readonly HoverZones zones = new HoverZones();
        [NonSerialized] private int hovered;

        // The zones of the window drawing itself now (its Repaint pass); null outside one.
        private static HoverZones recording;

        /// <summary>How long a window waits at least between two drawings as the pointer moves, seconds, in a Unity where what is drawn with a style cannot be found (<see cref="HoverZones"/>).</summary>
        public const double PointerRepaintSeconds = 0.1;

        /// <summary>
        /// Says that what is drawn in <paramref name="rect"/> (in the coordinates it is drawn in) looks otherwise under the
        /// pointer: a row of a list lit under it, a swatch, a bar. Called while a window of RootView draws itself (its Repaint
        /// pass), it has the window draw itself again when the pointer goes into or out of the rect, and only then: a window
        /// does not draw itself at each move of the pointer, which cost a whole drawing (6 ms) each time. Anywhere else (the
        /// Inspector, the Scene view's panels, a pass that is not a Repaint) it does nothing, so a page calls it where it
        /// draws, wherever it is drawn. <paramref name="id"/> tells apart zones with the same rect (a row's place in its list,
        /// say). What is drawn with a style that takes the pointer or has a tooltip (a button, a field, a foldout, a label with
        /// a tooltip) is a zone already, found as it is drawn: what needs saying is what a page lights itself, a rect filled
        /// under the pointer. A part of the rect out of sight (scrolled away in a list) is no zone.
        /// </summary>
        public static void HoverZone(Rect rect, int id = 0)
        {
            if (recording == null || UnityEngine.Event.current == null || UnityEngine.Event.current.type != EventType.Repaint) return;
            Func<Rect> visible = StyleDraws.Visible;
            if (visible != null)
            {
                Rect seen = visible();
                rect = Rect.MinMaxRect(Mathf.Max(rect.xMin, seen.xMin), Mathf.Max(rect.yMin, seen.yMin), Mathf.Min(rect.xMax, seen.xMax), Mathf.Min(rect.yMax, seen.yMax));
            }
            if (rect.width <= 0f || rect.height <= 0f) return;
            recording.Add(GUIUtility.GUIToScreenRect(rect), id);
        }

        // What else a move of the pointer may change in the pages, as they said (WatchPointer).
        private static readonly List<Func<Vector2, bool>> pointerWatches = new List<Func<Vector2, bool>>();

        /// <summary>
        /// Has <paramref name="moved"/> asked at each move of the pointer over a window of RootView, the pointer given as a
        /// point of the screen (<see cref="GUIUtility.GUIToScreenPoint"/>; out of reach, at minus infinity, once it left the
        /// window): true when what a page draws under it changed since the page last said (a row of a list lit under it,
        /// found from where the page drew its rows), and the window draws itself again. For a page that keeps where it drew
        /// what lights, rather than saying it as it draws (<see cref="HoverZone"/>). The same one is kept once, however many
        /// times it is given; one that throws is let go.
        /// </summary>
        public static void WatchPointer(Func<Vector2, bool> moved)
        {
            if (moved != null && !pointerWatches.Contains(moved)) pointerWatches.Add(moved);
        }

        // The pointer moved, came in or went out: drawn again only once it is in other zones than it was, or a page says what
        // it draws under it changed. Where what is drawn with a style cannot be found, every move draws the window again, at
        // most ten times a second.
        private void Pointed(UnityEngine.Event e)
        {
            bool left = e.type == EventType.MouseLeaveWindow;
            Vector2 screen = left ? new Vector2(float.NegativeInfinity, float.NegativeInfinity) : GUIUtility.GUIToScreenPoint(e.mousePosition);
            int now = left ? 0 : zones.At(screen);
            bool crossed = now != hovered;
            hovered = now;
            for (int i = pointerWatches.Count - 1; i >= 0; i--)
            {
                try
                {
                    crossed |= pointerWatches[i](screen);
                }
                catch (Exception failure)
                {
                    pointerWatches.RemoveAt(i);
                    Debug.LogWarning("RootView: what a page said of the pointer failed, and is no longer asked (" + failure.Message + ").");
                }
            }
            if (crossed || (!StyleDraws.Found && EditorApplication.timeSinceStartup - drawnAt >= PointerRepaintSeconds)) Repaint();
        }

        // A drawing begins: its zones are found as it goes (those said, and those of what is drawn with a style). A window
        // drawn while another draws itself finds none of its own.
        private bool BeginZones()
        {
            zones.Clear();
            if (recording != null) return false;
            recording = zones;
            StyleDraws.Begin();
            return true;
        }

        // A drawing ended (or was cut short): the zones the pointer is in as it was drawn.
        private void EndZones(bool began, Vector2 pointer)
        {
            if (began)
            {
                StyleDraws.End();
                recording = null;
            }
            hovered = zones.At(pointer);
        }

        // ---- the bars: worked out once for the passes of a drawing ----------------------------------

        // What each bar says (its summary, its display button's tip, what its Expand row holds, the group it begins), worked
        // out at a layout pass and kept for the passes after it (a click, the drawing), which must see what it laid out:
        // working out the bars at every pass cost 0.2 ms and some 50 KB each time. Worked out again at a layout once what
        // the windows show moved (ShownStamp), half a second after (BarsKeptSeconds), or after a click or a key here.
        [NonSerialized] private string[] barSummary, barTip, barDetails, barGroup;
        [NonSerialized] private long barsStamp;
        [NonSerialized] private double barsAt = double.NegativeInfinity;
        [NonSerialized] private bool barsKnown;

        /// <summary>How long what the bars say is kept at most while nothing the windows show moves, seconds.</summary>
        public const double BarsKeptSeconds = 0.5;

        private void KnowBars(int count, bool layout)
        {
            bool sized = barSummary != null && barSummary.Length == count;
            if (sized && !layout) return; // as the layout pass had them, whatever moved since
            double now = EditorApplication.timeSinceStartup;
            long stamp = RootViewRepaints.Stamp();
            if (sized && barsKnown && stamp == barsStamp && now - barsAt < BarsKeptSeconds) return;
            if (!sized)
            {
                barSummary = new string[count];
                barTip = new string[count];
                barDetails = new string[count];
                barGroup = new string[count];
            }
            for (int i = 0; i < count; i++)
            {
                barSummary[i] = Summary(i);
                barTip[i] = DisplayTip(i);
                barDetails[i] = Details(i);
                barGroup[i] = GroupBefore(i);
            }
            barsStamp = stamp;
            barsAt = now;
            barsKnown = true;
        }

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
            UnityEngine.Event e = UnityEngine.Event.current;
            // The pointer moved: drawn again only if it went into or out of what lights under it. The move's own pass draws
            // nothing and makes no GUILayout call (the layout pass Unity makes before it is the only one it costs). A drag is
            // not a move: the lists' grips and the plots' ranges have it as before.
            if (e.type == EventType.MouseMove || e.type == EventType.MouseEnterWindow || e.type == EventType.MouseLeaveWindow)
            {
                Pointed(e);
                return;
            }
            bool drawing = e.type == EventType.Repaint;
            int count = Sections.Length;
            KnowBars(count, e.type == EventType.Layout);
            // a click, a key, a command: the bars are worked out again at the next layout (not for a scroll or a drag's every step)
            if (!drawing && e.type != EventType.Layout && e.type != EventType.ScrollWheel && e.type != EventType.MouseDrag && e.type != EventType.Used && e.type != EventType.Ignore)
                barsKnown = false;
            Vector2 pointer = GUIUtility.GUIToScreenPoint(e.mousePosition);
            bool began = false;
            if (drawing)
            {
                drawnAt = EditorApplication.timeSinceStartup;
                drawnStamp = RootViewRepaints.Stamp();
                began = BeginZones();
            }
            try
            {
                Draw();
            }
            finally
            {
                if (drawing) EndZones(began, pointer);
            }
        }

        private void Draw()
        {
            // the scrollbar's strip is always there: the sections reach it, and the rows above stop where theirs do
            float bar = GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.horizontal;
            if (top == null)
            {
                top = new GUIStyle { padding = new RectOffset(PanelStyle.BodyStyle.padding.left, PanelStyle.BodyStyle.padding.right + Mathf.RoundToInt(bar), 6, 2) };
            }
            if (titleContent.text != Title) titleContent = new GUIContent(Title, Purpose);
            // Drawn again while the event plays or something runs from the editor's updates (RootViewRepaints), at most
            // fifteen times a second; the experiment's steps also have it drawn as their lines come (PipelineRunner); else once
            // what it shows moved (OnInspectorUpdate).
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
                    for (int i = 0; i < names.Length; i++) barsHeight += 24f + (string.IsNullOrEmpty(barGroup[i]) ? 0f : 20f);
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
                            string group = barGroup[i];
                            if (!string.IsNullOrEmpty(group)) PanelStyle.SectionGroup(group);
                            bool? displayed = Displayed(i);
                            PanelStyle.BarAsked asked = PanelStyle.SectionBar(was, names[i], barSummary[i], displayed, barTip[i], out title);
                            // the bar lights under the pointer, and its display button apart from it (where PanelStyle draws it)
                            HoverZone(title, i + 1);
                            if (displayed.HasValue) HoverZone(new Rect(title.xMax - 26f, title.y + 3f, 22f, 18f), -(i + 1));
                            switch (asked)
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
                            string what = barDetails[i];
                            if (what == null) Page(i);
                            else
                            {
                                Drawing = RowsDrawn.Everyday;
                                ExpandedNow = expanded[i];
                                Page(i);
                                Drawing = RowsDrawn.All;
                                bool flipped = PanelStyle.ExpandRow(expanded[i], what);
                                HoverZone(GUILayoutUtility.GetLastRect(), 1000 + i); // the row lights under the pointer
                                if (flipped)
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
    /// What lights under the pointer in a window's last drawing, as zones of the screen: a window draws itself again only
    /// when the pointer goes into or out of one of them (<see cref="RootViewWindow.HoverZone"/>). Zones may overlap (a
    /// button on a lit row): what tells where the pointer is is the set of zones it is in.
    /// </summary>
    public sealed class HoverZones
    {
        private readonly List<Rect> rects = new List<Rect>();
        private readonly List<int> ids = new List<int>();

        /// <summary>How many zones there are.</summary>
        public int Count => rects.Count;

        /// <summary>Forgets every zone (a drawing begins).</summary>
        public void Clear()
        {
            rects.Clear();
            ids.Clear();
        }

        /// <summary>A zone: a rect of the screen, and what tells it apart from another of the same rect.</summary>
        public void Add(Rect screen, int id = 0)
        {
            rects.Add(screen);
            ids.Add(id);
        }

        /// <summary>
        /// Which zones <paramref name="screen"/> is in, as a number: the same for two points in the same zones, another for a
        /// point in others, 0 for a point in none. Made of each zone's place among them and its id: worked out against the
        /// zones of one drawing, it is compared with another worked out against the same.
        /// </summary>
        public int At(Vector2 screen)
        {
            unchecked
            {
                int found = 0;
                for (int i = 0; i < rects.Count; i++)
                    if (rects[i].Contains(screen)) found = found * 31 + (((i + 1) * 397) ^ ids[i]) + 1;
                return found;
            }
        }
    }

    /// <summary>
    /// What is drawn with a style while a window of RootView draws itself, each a hover zone where it is a control's (it
    /// takes the pointer: a button, a field, a foldout) or has a tooltip, which shows only from a drawing with the pointer on
    /// it. The editor draws every style through a hook of its own (GUIStyle.onDraw, through which its style sheets paint):
    /// this stands in that hook for the window's drawing alone, sees each draw and calls on to the editor's, then gives it
    /// back. In a Unity without that hook nothing is found (<see cref="Found"/> false), and a window draws itself again as
    /// the pointer moves, at most ten times a second.
    /// </summary>
    internal static class StyleDraws
    {
        private static readonly FieldInfo HookField = typeof(GUIStyle).GetField("onDraw", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        // The hook made for each hook of the editor's found there (one, as a rule), and the one made for none; the editor's
        // own while this stands in for it; whether making them was tried.
        private static readonly Dictionary<Delegate, Delegate> made = new Dictionary<Delegate, Delegate>();
        private static Delegate madeForNone;
        private static Delegate standingIn;
        private static object editorsOwn;
        private static bool tried, works;
        private static Type handler, states;
        private static FieldInfo control;

        /// <summary>The part of the clip drawn in that is seen, in its own coordinates (GUIClip.visibleRect); null where not found.</summary>
        internal static Func<Rect> Visible { get; private set; }

        /// <summary>Whether what is drawn with a style is found in this Unity.</summary>
        internal static bool Found
        {
            get
            {
                Prepare();
                return works;
            }
        }

        /// <summary>Stands in the editor's hook for a window's drawing.</summary>
        internal static void Begin()
        {
            if (!Found || standingIn != null) return;
            try
            {
                object own = HookField.GetValue(null);
                Delegate hook = own is Delegate editors ? HookFor(editors) : madeForNone ?? (madeForNone = Make(null));
                if (hook == null) return;
                editorsOwn = own;
                standingIn = hook;
                HookField.SetValue(null, hook);
            }
            catch (Exception failure)
            {
                works = false;
                standingIn = null;
                Debug.LogWarning("RootView: what lights under the pointer is found without the editor's drawing hook (" + failure.Message + "): the windows draw themselves as the pointer moves.");
            }
        }

        /// <summary>Gives the editor its hook back.</summary>
        internal static void End()
        {
            if (standingIn == null) return;
            try
            {
                if (ReferenceEquals(HookField.GetValue(null), standingIn)) HookField.SetValue(null, editorsOwn);
            }
            catch (Exception failure) when (failure is ArgumentException || failure is FieldAccessException || failure is TargetException)
            {
            }
            standingIn = null;
            editorsOwn = null;
        }

        // What each draw is told to: a zone, where it takes the pointer (a control's id) or has a tooltip.
        private static void Seen(GUIStyle style, Rect rect, GUIContent content, int id)
        {
            try
            {
                if (id > 0 || (content != null && !string.IsNullOrEmpty(content.tooltip))) RootViewWindow.HoverZone(rect, id);
            }
            catch (Exception)
            {
                // nothing seen of this draw: the drawing itself goes on
            }
        }

        private static Delegate HookFor(Delegate editors)
        {
            if (made.TryGetValue(editors, out Delegate hook)) return hook;
            hook = Make(editors);
            if (hook != null) made[editors] = hook;
            return hook;
        }

        // The hook: Seen, then the editor's own (its answer, whether it drew), or false (the style draws itself).
        private static Delegate Make(Delegate editors)
        {
            ParameterExpression style = Expression.Parameter(typeof(GUIStyle), "style");
            ParameterExpression rect = Expression.Parameter(typeof(Rect), "rect");
            ParameterExpression content = Expression.Parameter(typeof(GUIContent), "content");
            ParameterExpression drawn = Expression.Parameter(states, "states");
            Action<GUIStyle, Rect, GUIContent, int> seen = Seen;
            Expression see = Expression.Invoke(Expression.Constant(seen), style, rect, content, Expression.Field(drawn, control));
            Expression then = editors != null ? Expression.Invoke(Expression.Constant(editors, handler), style, rect, content, drawn) : (Expression)Expression.Constant(false);
            return Expression.Lambda(handler, Expression.Block(see, then), style, rect, content, drawn).Compile();
        }

        // The hook's type and what a draw is told (its control's id), checked once: another Unity's may differ.
        private static void Prepare()
        {
            if (tried) return;
            tried = true;
            try
            {
                handler = HookField?.FieldType;
                MethodInfo invoke = handler != null && typeof(Delegate).IsAssignableFrom(handler) ? handler.GetMethod("Invoke") : null;
                ParameterInfo[] parameters = invoke?.GetParameters();
                if (parameters == null || invoke.ReturnType != typeof(bool) || parameters.Length != 4 || parameters[0].ParameterType != typeof(GUIStyle)
                    || parameters[1].ParameterType != typeof(Rect) || parameters[2].ParameterType != typeof(GUIContent)) return;
                states = parameters[3].ParameterType;
                control = states.GetField("controlId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (control == null || control.FieldType != typeof(int)) return;
                MethodInfo visible = typeof(GUIStyle).Assembly.GetType("UnityEngine.GUIClip")?.GetProperty("visibleRect", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetGetMethod(true);
                if (visible != null && visible.ReturnType == typeof(Rect)) Visible = (Func<Rect>)Delegate.CreateDelegate(typeof(Func<Rect>), visible);
                madeForNone = Make(null);
                works = madeForNone != null;
            }
            catch (Exception failure)
            {
                works = false;
                Debug.LogWarning("RootView: what is drawn with a style cannot be found in this Unity (" + failure.Message + "): the windows draw themselves as the pointer moves, at most ten times a second.");
            }
        }
    }

    /// <summary>
    /// When the windows of RootView draw themselves again besides being asked by what they show: from the editor's updates
    /// while the event plays or something runs, a few times a second at most; and what tells that what they show moved
    /// (<see cref="RootViewWindow.ShownStamp"/>), which they look at ten times a second. (A static class of its own: a window
    /// class's static constructor runs while Unity reads windows back.)
    /// </summary>
    [InitializeOnLoad]
    internal static class RootViewRepaints
    {
        // How many times how the event is drawn was said to change (the filter, the legend, the style: EventQueue's
        // NotifyStyleChanged), and how many times the scene, the selection, an undo or Play mode moved.
        private static long styleChanges, outsideChanges;

        static RootViewRepaints()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update -= WhileBusy;
            EditorApplication.update += WhileBusy;
            EventQueue.Register(new StyleWatch());
            EditorApplication.hierarchyChanged += Outside;
            Undo.undoRedoPerformed += Outside;
            Selection.selectionChanged += Outside;
            EditorSceneManager.activeSceneChangedInEditMode += (was, now) => Outside();
            EditorApplication.playModeStateChanged += change => Outside();
        }

        private static void Outside() => outsideChanges++;

        private sealed class StyleWatch : IEventSink
        {
            public void OnEvent(Physics.Event current) { }
            public void OnClock(double timeNs) { }
            public void OnStyleChanged() => styleChanges++;
        }

        /// <summary>Whether something runs whose bar moves in the windows: a read, a Fire, Geant4, the experiment's steps, a write.</summary>
        internal static bool Running => FireRun.Running || PodioTools.Reading || Geant4Tools.Running || EventDisplayRun.Running || PodioWriter.Writing;

        // What runs and how far it went, as last seen: once it moves, the files a run writes are looked at again.
        private static long runsSeen;

        // While the event plays or something runs: the windows drawn again, fifteen or ten times a second at most. A run
        // started, gone on to its next step or ended: what was seen of the files (FileLooks) is looked at again at the next
        // ask, so that a file it wrote is said there at once, not a moment later.
        private static void WhileBusy()
        {
            long runs = Runs();
            if (runs != runsSeen)
            {
                runsSeen = runs;
                FileLooks.Forget();
            }
            if (EventPlayer.Playing) RootViewWindow.RepaintOlderThan(1.0 / RootViewWindow.PlayingRepaintsPerSecond);
            else if (Running) RootViewWindow.RepaintOlderThan(1.0 / RootViewWindow.RunningRepaintsPerSecond);
        }

        // What runs and how far it went, in a number: every kind of run, and the experiment's steps one by one.
        private static long Runs()
        {
            PipelineRunner.Chain running = PipelineRunner.Current;
            long runs = Mix(17, (FireRun.Running ? 1 : 0) | (PodioTools.Reading ? 2 : 0) | (Geant4Tools.Running ? 4 : 0) | (PodioWriter.Writing ? 8 : 0) | (BridgeBuild.Running ? 16 : 0));
            runs = Mix(runs, FireRun.Runs);
            runs = Mix(runs, PodioTools.Reads);
            runs = Mix(runs, Geant4Tools.Runs);
            runs = Mix(runs, EventDisplayRun.Runs);
            runs = Mix(runs, PodioWriter.Writes);
            runs = Mix(runs, Identity(running));
            runs = Mix(runs, running?.At ?? -1);
            return Mix(runs, Identity(PipelineRunner.Last));
        }

        /// <summary>What the windows show, in a number (<see cref="RootViewWindow.ShownStamp"/>).</summary>
        internal static long Stamp()
        {
            long stamp = unchecked((long)14695981039346656037UL);
            stamp = Mix(stamp, EventQueue.Version);
            stamp = Mix(stamp, BitConverter.DoubleToInt64Bits(EventQueue.Clock));
            stamp = Mix(stamp, EventPlayer.Version);
            stamp = Mix(stamp, EventPlayer.Index);
            stamp = Mix(stamp, EventPlayer.Events.Count);
            stamp = Mix(stamp, EventPlayer.Playing ? 1 : 0);
            stamp = Mix(stamp, styleChanges);
            stamp = Mix(stamp, outsideChanges);
            stamp = Mix(stamp, (PodioTools.Reading ? 1 : 0) | (FireRun.Running ? 2 : 0) | (Geant4Tools.Running ? 4 : 0) | (EventDisplayRun.Running ? 8 : 0)
                               | (PodioWriter.Writing ? 16 : 0) | (BridgeBuild.Running ? 32 : 0) | (Geant4Tools.Building ? 64 : 0));
            stamp = Mix(stamp, PodioTools.Reads);
            stamp = Mix(stamp, FireRun.Runs);
            stamp = Mix(stamp, Geant4Tools.Runs);
            stamp = Mix(stamp, EventDisplayRun.Runs);
            stamp = Mix(stamp, PodioWriter.Writes);
            stamp = Mix(stamp, BridgeBuild.Ended);
            // what they said: a new line is a new string
            stamp = Mix(stamp, Identity(PodioTools.Status));
            stamp = Mix(stamp, Identity(Geant4Tools.Status));
            stamp = Mix(stamp, Identity(EventDisplayRun.Status));
            stamp = Mix(stamp, Identity(TopLine.Problem));
            PipelineRunner.Chain running = PipelineRunner.Current;
            stamp = Mix(stamp, Identity(running));
            stamp = Mix(stamp, running?.At ?? -1);
            stamp = Mix(stamp, Identity(PipelineRunner.Last));
            return stamp;
        }

        private static long Mix(long stamp, long value) => unchecked((stamp ^ value) * 1099511628211L);

        private static long Identity(object one) => one == null ? 0 : RuntimeHelpers.GetHashCode(one);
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
