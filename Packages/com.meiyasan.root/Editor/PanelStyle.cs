using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The few text styles RootView's panels use, so that every panel reads alike: a section's
    /// header (bold, the body's size, a rule beneath), the body (Unity's own controls and labels),
    /// and notes (small, grey, wrapped) for what a section reports rather than asks.
    /// </summary>
    public static class PanelStyle
    {
        private static GUIStyle header, note, subFoldout, tab;

        /// <summary>Bold at the body's size.</summary>
        public static GUIStyle HeaderStyle => header ?? (header = new GUIStyle(EditorStyles.boldLabel) { fontSize = EditorStyles.label.fontSize, margin = new RectOffset(3, 3, 2, 0) });

        /// <summary>Small, grey, wrapped.</summary>
        public static GUIStyle NoteStyle => note ?? (note = new GUIStyle(EditorStyles.wordWrappedMiniLabel)
        {
            normal = { textColor = Grey },
        });

        /// <summary>A foldout inside a section: the body's font, not bold.</summary>
        // made once, not at every drawing (a style is an object the editor then has to collect)
        private static GUIStyle inlineNote, group, miniRight, clipped, boldCell;
        private static GUIStyle InlineNoteStyle => inlineNote ?? (inlineNote = new GUIStyle(NoteStyle) { wordWrap = false, alignment = TextAnchor.MiddleLeft });
        private static GUIStyle GroupStyle => group ?? (group = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = Grey } });
        /// <summary>A small label set to the right: a column's title over numbers.</summary>
        public static GUIStyle MiniRight => miniRight ?? (miniRight = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight });
        /// <summary>A label cut at its edge instead of widening its row.</summary>
        public static GUIStyle Clipped => clipped ?? (clipped = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip });

        public static GUIStyle SubFoldout => subFoldout ?? (subFoldout = new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Normal });

        /// <summary>The tabs along the top of a panel: they share the width, clipped if it is short.</summary>
        public static GUIStyle Tab => tab ?? (tab = new GUIStyle(EditorStyles.toolbarButton) { fontSize = EditorStyles.label.fontSize, fixedHeight = 22f, clipping = TextClipping.Clip, stretchWidth = true });

        // ---- the few sizes and colours every panel shares -------------------------------------------

        /// <summary>The width of a small button at the end of a row ("Choose…", "Save", "Stop").</summary>
        public const float ButtonWidth = 66f;
        /// <summary>The width of a button that is one sign or one icon.</summary>
        public const float IconWidth = 24f;
        /// <summary>The width of a row's name where the row is not a field: the fields' own column, so that all line up.</summary>
        public static float NameWidth => Mathf.Max(60f, EditorGUIUtility.labelWidth - 2f);

        /// <summary>Something missing or to look at: the one amber.</summary>
        public static Color Amber => EditorGUIUtility.isProSkin ? new Color(1f, 0.72f, 0.3f) : new Color(0.72f, 0.42f, 0f);
        /// <summary>Something that went wrong: the one red.</summary>
        public static Color Red => EditorGUIUtility.isProSkin ? new Color(1f, 0.45f, 0.4f) : new Color(0.75f, 0.1f, 0.08f);
        /// <summary>Something done or on: the one green.</summary>
        public static Color Green => EditorGUIUtility.isProSkin ? new Color(0.5f, 0.85f, 0.55f) : new Color(0.1f, 0.5f, 0.2f);
        /// <summary>What matters less: the notes' grey.</summary>
        public static Color Grey => EditorGUIUtility.isProSkin ? new Color(0.62f, 0.62f, 0.62f) : new Color(0.35f, 0.35f, 0.35f);

        private static GUIStyle warning, value, iconButton, callout, calloutText;
        private static GUIStyle WarningStyle => warning ?? (warning = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { normal = { textColor = Amber } });
        /// <summary>A value shown beside its name, not edited: small, cut at its edge.</summary>
        public static GUIStyle Value => value ?? (value = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, fixedHeight = 18f });
        private static GUIStyle IconButtonStyle => iconButton ?? (iconButton = new GUIStyle(EditorStyles.miniButton) { padding = new RectOffset(2, 2, 2, 2), fixedHeight = 18f });

        /// <summary>Something missing or that failed, in the notes' size and the one amber: never a box of its own.</summary>
        public static void Warning(string text, string tooltip = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            EditorGUILayout.LabelField(new GUIContent(text, tooltip ?? string.Empty), WarningStyle);
        }

        /// <summary>
        /// The one thing to do next, said once at the top of a window: a line of words and, at its right,
        /// the button that does it (<paramref name="tooltip"/> is the button's, <paramref name="more"/> what
        /// the words have further to say). The only boxed text of a window.
        /// </summary>
        public static bool Callout(string text, string button = null, string tooltip = null, string more = null)
        {
            if (callout == null)
            {
                callout = new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(8, 6, 5, 5) };
                calloutText = new GUIStyle(EditorStyles.wordWrappedLabel) { fontSize = EditorStyles.label.fontSize };
            }
            bool pressed = false;
            using (new EditorGUILayout.HorizontalScope(callout))
            {
                GUILayout.Label(new GUIContent(text, more ?? string.Empty), calloutText);
                if (button != null)
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(false)))
                        pressed = GUILayout.Button(new GUIContent(button, tooltip ?? string.Empty), GUILayout.MinWidth(ButtonWidth), GUILayout.ExpandWidth(false));
                }
            }
            return pressed;
        }

        /// <summary>A line that says how something stands, in one of the status colours: small, one line, cut at its edge.</summary>
        public static void Status(string text, Color colour, string tooltip = null, params GUILayoutOption[] options)
        {
            Color was = GUI.contentColor;
            GUI.contentColor = colour;
            GUILayout.Label(new GUIContent(text, tooltip ?? text), Value, options);
            GUI.contentColor = was;
        }

        /// <summary>A name in the fields' column and, beside it, a value that is read, not set: cut at its edge, whole in the tooltip.</summary>
        public static void ValueRow(string name, string value, string tooltip = null)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(name, tooltip ?? string.Empty), GUILayout.Width(NameWidth));
                GUILayout.Label(new GUIContent(value, tooltip ?? value), Value, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
            }
        }

        /// <summary>One switch inside a row, lit when on as a row of <see cref="Pills"/> lights its own. True when pressed.</summary>
        public static bool Switch(bool on, GUIContent content, params GUILayoutOption[] options)
        {
            Color was = GUI.backgroundColor;
            if (on) GUI.backgroundColor = Lit;
            bool pressed = GUILayout.Toggle(on, content, EditorStyles.miniButton, options) != on;
            GUI.backgroundColor = was;
            return pressed;
        }

        /// <summary>
        /// A colour that is data (a stage's, a particle's) made readable as text on this skin: lightened
        /// on the dark one, darkened on the light one.
        /// </summary>
        public static Color Readable(Color colour) => EditorGUIUtility.isProSkin
            ? Color.Lerp(colour, Color.white, 0.35f)
            : new Color(colour.r * 0.55f, colour.g * 0.55f, colour.b * 0.55f, 1f);

        /// <summary>The row of a list that is chosen, the one under the pointer, and every other row's faint stripe.</summary>
        public static Color SelectedRow => EditorGUIUtility.isProSkin ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.24f, 0.49f, 0.91f, 0.45f);
        public static Color HoverRow => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.07f) : new Color(0f, 0f, 0f, 0.07f);
        public static Color StripeRow => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.03f) : new Color(0f, 0f, 0f, 0.04f);

        private static GUIStyle columnTitle, columnTitleRight;
        /// <summary>A column's title over a list or a table: small and grey; <see cref="ColumnTitleRight"/> over numbers.</summary>
        public static GUIStyle ColumnTitle => columnTitle ?? (columnTitle = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, normal = { textColor = Grey } });
        public static GUIStyle ColumnTitleRight => columnTitleRight ?? (columnTitleRight = new GUIStyle(ColumnTitle) { alignment = TextAnchor.MiddleRight });

        /// <summary>
        /// The room a window's fields give their names, from the window's width: a narrow window's fields
        /// keep some room, and a vector's three numbers go beside its name only when there is room.
        /// Returns what was set before, to put back.
        /// </summary>
        public static (float LabelWidth, bool WideMode) FitLabels(float room)
        {
            var was = (EditorGUIUtility.labelWidth, EditorGUIUtility.wideMode);
            EditorGUIUtility.labelWidth = Mathf.Clamp(room * 0.38f, 92f, 160f);
            EditorGUIUtility.wideMode = room > 330f;
            return was;
        }

        /// <summary>A note on the right of a row with more to say in its tooltip: small and grey, one line.</summary>
        public static void InlineNote(GUIContent content, params GUILayoutOption[] options) =>
            GUILayout.Label(content, InlineNoteStyle, options);

        private static GUIStyle sectionTitle;

        /// <summary>
        /// A window's section, as its title across the window: a click opens or folds it. Returns whether
        /// it is open now; <paramref name="alone"/> is true on an Alt click (that section alone).
        /// </summary>
        public static bool Section(bool open, GUIContent title, out bool alone, out Rect bar)
        {
            if (sectionTitle == null) sectionTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = EditorStyles.label.fontSize, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(22, 4, 0, 0) };
            alone = false;
            bar = GUILayoutUtility.GetRect(10f, 24f, GUILayout.ExpandWidth(true));
            Event e = Event.current;
            if (e.type == EventType.Repaint)
            {
                bool pro = EditorGUIUtility.isProSkin;
                EditorGUI.DrawRect(bar, pro ? new Color(1f, 1f, 1f, bar.Contains(e.mousePosition) ? 0.10f : 0.06f) : new Color(0f, 0f, 0f, bar.Contains(e.mousePosition) ? 0.12f : 0.07f));
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 1f), pro ? new Color(0f, 0f, 0f, 0.35f) : new Color(0f, 0f, 0f, 0.2f));
                EditorStyles.foldout.Draw(new Rect(bar.x + 6f, bar.y + 4f, 14f, 16f), GUIContent.none, false, false, open, false);
            }
            GUI.Label(bar, new GUIContent(title.text, string.IsNullOrEmpty(title.tooltip) ? string.Empty : title.tooltip + "\n\nClick: open or fold. Alt click: this one alone."), sectionTitle);
            if (e.type == EventType.MouseDown && e.button == 0 && bar.Contains(e.mousePosition))
            {
                alone = e.alt;
                e.Use();
                return alone || !open;
            }
            return open;
        }

        /// <summary>A small button at the end of a row, of the one width.</summary>
        public static bool RowButton(string text, string tooltip = null) =>
            GUILayout.Button(new GUIContent(text, tooltip ?? string.Empty), EditorStyles.miniButton, GUILayout.Width(ButtonWidth));

        /// <summary>A button that is one of Unity's icons (or, if this Unity has none of that name, a sign), of the one size.</summary>
        public static bool IconButton(string icon, string sign, string tooltip)
        {
            Texture image = string.IsNullOrEmpty(icon) ? null : EditorGUIUtility.FindTexture(icon);
            GUIContent content = image != null ? new GUIContent(image, tooltip) : new GUIContent(sign, tooltip);
            return GUILayout.Button(content, IconButtonStyle, GUILayout.Width(IconWidth));
        }

        /// <summary>What a row of <see cref="FileRow"/> was asked.</summary>
        public enum FileAsked { Nothing, Choose, Clear }

        /// <summary>
        /// A file a panel needs, as a row: what it is for, its name (amber when it is not there, its
        /// place in the tooltip), and at the right "Choose…" — with "×" before it when it can be done without.
        /// </summary>
        public static FileAsked FileRow(GUIContent name, string full, bool set, bool there, bool required, bool clearable = false)
        {
            FileAsked asked = FileAsked.Nothing;
            using (new EditorGUILayout.HorizontalScope())
            {
                // the name takes the fields' own column: file rows and fields line up
                GUILayout.Label(name, GUILayout.Width(NameWidth));
                bool wrong = set ? !there : required;
                string shown = !set ? (required ? "to choose" : "none") : System.IO.Path.GetFileName(full.TrimEnd('/', '\\')) + (there ? string.Empty : " (missing)");
                string where = !set ? name.tooltip : (there ? "At " : "Not on this computer. Looked for at ") + full;
                Color was = GUI.contentColor;
                if (wrong) GUI.contentColor = Amber;
                else if (!set) GUI.contentColor = Grey;
                GUILayout.Label(new GUIContent(shown, where), Value, GUILayout.MinWidth(30), GUILayout.ExpandWidth(true));
                GUI.contentColor = was;
                if (clearable && set && IconButton(null, "×", "Without it.")) asked = FileAsked.Clear;
                if (RowButton("Choose…")) asked = FileAsked.Choose;
            }
            return asked;
        }

        /// <summary>A section's header: space above, its name, a rule beneath. Anything drawn right of it goes in <paramref name="right"/>.</summary>
        public static void Header(string title, string tooltip = null, System.Action right = null, bool first = false)
        {
            if (!first) EditorGUILayout.Space(10);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(title, tooltip ?? string.Empty), HeaderStyle);
                GUILayout.FlexibleSpace();
                right?.Invoke();
            }
            Rect rule = EditorGUILayout.GetControlRect(false, 1f);
            EditorGUI.DrawRect(rule, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.12f) : new Color(0f, 0f, 0f, 0.18f));
            EditorGUILayout.Space(3);
        }

        /// <summary>What a section reports: small, grey, wrapped.</summary>
        public static void Note(string text, string tooltip = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            EditorGUILayout.LabelField(new GUIContent(text, tooltip ?? string.Empty), NoteStyle);
        }

        /// <summary>A note on the right of a row: small and grey, one line.</summary>
        public static void InlineNote(string text, params GUILayoutOption[] options) =>
            GUILayout.Label(text, InlineNoteStyle, options);

        /// <summary>One button of a row of switches: its words, whether it is on, whether it can be pressed, what a press does. A menu opens a menu instead and is never lit.</summary>
        public struct Pill
        {
            public GUIContent Content;
            public bool On, Enabled, Menu;
            public System.Action Pressed;

            public static Pill Switch(string text, string tooltip, bool on, System.Action pressed, bool enabled = true) =>
                new Pill { Content = new GUIContent(text, tooltip), On = on, Enabled = enabled, Pressed = pressed };

            public static Pill MenuButton(string text, string tooltip, System.Action pressed, bool enabled = true) =>
                new Pill { Content = new GUIContent(text, tooltip), Enabled = enabled, Menu = true, Pressed = pressed };
        }

        // on and chosen are lit alike: one accent in every window
        private static readonly Color Lit = new Color(0.9f, 0.97f, 1.08f);

        /// <summary>
        /// A row of switches: a name, then buttons at the width their words need, lit when on, on as
        /// many lines as the window's width takes (they wrap rather than being cut short). The look of
        /// every row of switches in RootView's windows.
        /// </summary>
        /// <summary>A thin line across, between two rows of switches that are about different things.</summary>
        public static void Rule()
        {
            EditorGUILayout.Space(3);
            Rect line = EditorGUILayout.GetControlRect(false, 1f);
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(line, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.09f) : new Color(0f, 0f, 0f, 0.14f));
            EditorGUILayout.Space(3);
        }

        /// <summary>
        /// The room a row's name takes, left empty: what begins a line that continues a row of switches,
        /// so that it starts exactly under the first of them (the same label, without its words —
        /// a space of a width worked out by hand was a few points off).
        /// </summary>
        public static void PillIndent(float nameWidth = -1f)
        {
            if (nameWidth < 0) nameWidth = NameWidth;
            GUILayout.Label(GUIContent.none, GUILayout.Width(nameWidth));
        }

        public static void Pills(GUIContent name, System.Collections.Generic.IList<Pill> pills)
        {
            float nameWidth = NameWidth; // the fields' own column: a row of switches lines up with the fields about it
            var widths = new float[pills.Count];
            for (int i = 0; i < pills.Count; i++) widths[i] = (pills[i].Menu ? EditorStyles.miniPullDown : EditorStyles.miniButton).CalcSize(pills[i].Content).x + 8f;
            const float Gap = 6f, LineGap = 4f;
            float lineRoom = EditorGUIUtility.currentViewWidth - 28f - nameWidth, used = 0;
            Color was = GUI.backgroundColor;
            EditorGUILayout.Space(2);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(name, GUILayout.Width(nameWidth));
            for (int i = 0; i < pills.Count; i++)
            {
                if (used > 0 && used + widths[i] > lineRoom)
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.Space(LineGap);
                    EditorGUILayout.BeginHorizontal();
                    PillIndent(nameWidth);
                    used = 0;
                }
                else if (i > 0) GUILayout.Space(Gap - 3f); // buttons keep 3 of their own
                Pill pill = pills[i];
                GUI.backgroundColor = pill.On && pill.Enabled && !pill.Menu ? Lit : was;
                using (new EditorGUI.DisabledScope(!pill.Enabled))
                {
                    if (pill.Menu)
                    {
                        if (GUILayout.Button(pill.Content, EditorStyles.miniPullDown, GUILayout.Width(widths[i]))) pill.Pressed?.Invoke();
                    }
                    else if (GUILayout.Toggle(pill.On, pill.Content, EditorStyles.miniButton, GUILayout.Width(widths[i])) != pill.On) pill.Pressed?.Invoke();
                }
                GUI.backgroundColor = was;
                used += widths[i] + Gap;
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(2);
        }

        private static readonly Color Chosen = new Color(0.9f, 0.97f, 1.08f);

        /// <summary>
        /// Tabs that wrap: one chosen of several, each at the width its words need, on as many lines as
        /// the window's width takes (a detector's list of systems is as long as its rules make it).
        /// </summary>
        public static int WrappingTabs(int chosen, System.Collections.Generic.IList<GUIContent> tabs)
        {
            const float Gap = 4f, LineGap = 3f;
            float lineRoom = EditorGUIUtility.currentViewWidth - 24f, used = 0;
            int now = chosen;
            Color was = GUI.backgroundColor;
            EditorGUILayout.Space(2);
            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < tabs.Count; i++)
            {
                float width = EditorStyles.miniButton.CalcSize(tabs[i]).x + 10f;
                if (used > 0 && used + width > lineRoom)
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.Space(LineGap);
                    EditorGUILayout.BeginHorizontal();
                    used = 0;
                }
                else if (i > 0) GUILayout.Space(Gap - 3f);
                GUI.backgroundColor = i == chosen ? Chosen : was;
                if (GUILayout.Toggle(i == chosen, tabs[i], EditorStyles.miniButton, GUILayout.Width(width)) && i != chosen) now = i;
                GUI.backgroundColor = was;
                used += width + Gap;
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(2);
            return now;
        }

        /// <summary>
        /// One of several, as a segmented control: joined buttons at their words' width, the chosen one
        /// lit; on further lines when the window is too narrow for them all.
        /// </summary>
        public static int Segmented(int chosen, System.Collections.Generic.IList<GUIContent> items)
        {
            float room = EditorGUIUtility.currentViewWidth - 24f;
            var widths = new float[items.Count];
            for (int i = 0; i < items.Count; i++) widths[i] = EditorStyles.miniButtonMid.CalcSize(items[i]).x + 12f;
            // the lines: as many items on each as fit
            var lines = new System.Collections.Generic.List<(int From, int To)>();
            int start = 0;
            float used = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (i > start && used + widths[i] > room) { lines.Add((start, i)); start = i; used = 0; }
                used += widths[i];
            }
            lines.Add((start, items.Count));
            int now = chosen;
            Color was = GUI.backgroundColor;
            EditorGUILayout.Space(2);
            foreach ((int from, int to) in lines)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int i = from; i < to; i++)
                    {
                        GUIStyle style = to - from == 1 ? EditorStyles.miniButton : i == from ? EditorStyles.miniButtonLeft : i == to - 1 ? EditorStyles.miniButtonRight : EditorStyles.miniButtonMid;
                        GUI.backgroundColor = i == chosen ? Chosen : was;
                        if (GUILayout.Toggle(i == chosen, items[i], style, GUILayout.Width(widths[i])) && i != chosen) now = i;
                        GUI.backgroundColor = was;
                    }
                    GUILayout.FlexibleSpace();
                }
            }
            EditorGUILayout.Space(2);
            return now;
        }

        /// <summary>A small heading inside a section, grouping the rows under it.</summary>
        public static void Group(string title, string tooltip = null)
        {
            EditorGUILayout.Space(6);
            GUILayout.Label(new GUIContent(title, tooltip ?? string.Empty), GroupStyle);
        }

        /// <summary>A row of tabs; returns the one chosen.</summary>
        public static int Tabs(int chosen, GUIContent[] tabs)
        {
            int now;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(22f)))
                now = GUILayout.Toolbar(chosen, tabs, Tab, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
            EditorGUILayout.Space(2);
            return now;
        }
    }
}
