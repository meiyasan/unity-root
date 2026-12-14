using System.Collections.Generic;
using RootView.Rendering;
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
        private static GUIStyle header, note, subFoldout, tab, body;

        /// <summary>A window's content, as far in from its edges as every window's (the controls' own margins fall within it).</summary>
        public static GUIStyle BodyStyle => body ?? (body = new GUIStyle { padding = new RectOffset(10, 8, 6, 12) });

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

        /// <summary>
        /// The width a row has in the panel being drawn, from its left edge to its right: what rows that
        /// wrap fill. A window of RootView says it (<see cref="RootViewWindow"/>); drawn anywhere else
        /// (the Inspector), the view's width less its margins and scrollbar.
        /// </summary>
        public static float LineWidth => lineWidth > 0f ? lineWidth : EditorGUIUtility.currentViewWidth - 44f;
        internal static float lineWidth;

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

        /// <summary>What a section's bar was asked: nothing, to open or fold, to be the one open, or to draw or leave out what it stands for.</summary>
        public enum BarAsked { Nothing, Fold, Alone, Display }

        private static GUIStyle sectionSummary, sectionGroup, barButton;
        private static GUIContent eyeOpen, eyeShut;

        // The editor's own eye, open and shut (the Hierarchy's "shown in the scene"), for its skin; a sign where this Unity has none.
        private static GUIContent Eye(bool open)
        {
            if (eyeOpen == null)
            {
                Texture Find(string name) => EditorGUIUtility.FindTexture((EditorGUIUtility.isProSkin ? "d_" : "") + name) ?? EditorGUIUtility.FindTexture(name);
                Texture shown = Find("scenevis_visible_hover"), hidden = Find("scenevis_hidden_hover");
                eyeOpen = shown != null ? new GUIContent(shown) : new GUIContent("●");
                eyeShut = hidden != null ? new GUIContent(hidden) : new GUIContent("○");
            }
            return open ? eyeOpen : eyeShut;
        }

        /// <summary>
        /// A window's section, as a bar across the window: a fold arrow and its title; at their right a line
        /// saying how the section stands (<paramref name="summary"/>: grey, cut at its edge, whole in its
        /// tooltip), read whether the section is open or folded; and at the far right, where the section stands
        /// for something drawn in the scene, its display button (<paramref name="displayed"/>: an eye, open
        /// while it is drawn; null: no button). A click on the bar opens or folds it, an Alt click asks for it alone.
        /// </summary>
        public static BarAsked SectionBar(bool open, GUIContent title, string summary, bool? displayed, string displayTip, out Rect bar)
        {
            if (sectionTitle == null) sectionTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = EditorStyles.label.fontSize, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(22, 4, 0, 0) };
            if (sectionSummary == null) sectionSummary = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0), normal = { textColor = Grey } };
            if (barButton == null) barButton = new GUIStyle(EditorStyles.iconButton) { fixedWidth = 0f, fixedHeight = 0f, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(2, 2, 1, 1) };
            bar = GUILayoutUtility.GetRect(10f, 24f, GUILayout.ExpandWidth(true));
            Event e = Event.current;
            bool pro = EditorGUIUtility.isProSkin;
            var eye = new Rect(bar.xMax - 26f, bar.y + 3f, 22f, 18f);
            bool over = bar.Contains(e.mousePosition), overEye = displayed.HasValue && eye.Contains(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, pro ? new Color(1f, 1f, 1f, over && !overEye ? 0.10f : 0.06f) : new Color(0f, 0f, 0f, over && !overEye ? 0.12f : 0.07f));
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 1f), pro ? new Color(0f, 0f, 0f, 0.35f) : new Color(0f, 0f, 0f, 0.2f));
                EditorStyles.foldout.Draw(new Rect(bar.x + 6f, bar.y + 4f, 14f, 16f), GUIContent.none, false, false, open, false);
            }
            // the display button first: a click on it is its own, not the bar's
            if (displayed.HasValue)
            {
                GUIContent icon = Eye(displayed.Value);
                var content = new GUIContent(icon.text, icon.image, (displayTip ?? string.Empty) + (displayed.Value ? "\n\nDrawn. Click: leave it out." : "\n\nLeft out. Click: draw it."));
                Color was = GUI.contentColor;
                if (!displayed.Value) GUI.contentColor = new Color(was.r, was.g, was.b, 0.55f);
                bool pressed = GUI.Button(eye, content, barButton);
                GUI.contentColor = was;
                if (pressed) return BarAsked.Display;
            }
            float titleWidth = sectionTitle.CalcSize(title).x;
            string hint = string.IsNullOrEmpty(title.tooltip) ? string.Empty : title.tooltip + "\n\nClick: open or fold. Alt click: this one alone.";
            GUI.Label(new Rect(bar.x, bar.y, Mathf.Min(titleWidth, bar.width), bar.height), new GUIContent(title.text, hint), sectionTitle);
            if (!string.IsNullOrEmpty(summary))
            {
                var room = Rect.MinMaxRect(bar.x + titleWidth + 6f, bar.y, (displayed.HasValue ? eye.x : bar.xMax) - 6f, bar.yMax);
                if (room.width > 24f)
                {
                    string cut = Elided(summary, sectionSummary, room.width);
                    GUI.Label(room, new GUIContent(cut, summary + (hint.Length > 0 ? "\n\n" + hint : string.Empty)), sectionSummary);
                }
            }
            if (e.type == EventType.MouseDown && e.button == 0 && over && !overEye)
            {
                bool alone = e.alt;
                e.Use();
                return alone ? BarAsked.Alone : BarAsked.Fold;
            }
            return BarAsked.Nothing;
        }

        /// <summary>The name of a group of sections, small and grey over the first of them.</summary>
        public static void SectionGroup(string name)
        {
            if (sectionGroup == null) sectionGroup = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.LowerLeft, padding = new RectOffset(8, 4, 0, 2), normal = { textColor = Grey } };
            Rect at = GUILayoutUtility.GetRect(10f, 20f, GUILayout.ExpandWidth(true));
            GUI.Label(at, name.ToUpperInvariant(), sectionGroup);
        }

        private static GUIStyle expandRow;

        /// <summary>
        /// The row at the foot of a section's everyday rows: "Expand: " and what the section holds besides
        /// them, or "Compact" once those are shown under it. The whole row is the button; a thin line sets
        /// it off from the rows above. True when it is pressed.
        /// </summary>
        public static bool ExpandRow(bool expanded, string what)
        {
            if (expandRow == null) expandRow = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(2, 2, 0, 0), normal = { textColor = Grey } };
            EditorGUILayout.Space(3);
            Rect row = GUILayoutUtility.GetRect(10f, 18f, GUILayout.ExpandWidth(true));
            Event e = Event.current;
            bool over = row.Contains(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                bool pro = EditorGUIUtility.isProSkin;
                EditorGUI.DrawRect(new Rect(row.x, row.y, row.width, 1f), pro ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.12f));
                if (over) EditorGUI.DrawRect(row, pro ? new Color(1f, 1f, 1f, 0.05f) : new Color(0f, 0f, 0f, 0.05f));
            }
            string text = expanded ? "▾ Compact" : "▸ Expand: " + what;
            string tip = expanded ? "Show only this section's everyday rows." : "Show the rest of this section: " + what + ".";
            GUI.Label(row, new GUIContent(CutAtEnd(text, expandRow, row.width), tip), expandRow);
            EditorGUIUtility.AddCursorRect(row, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && over)
            {
                e.Use();
                return true;
            }
            return false;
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
        /// A file a panel needs, as a row: what it is for, its name (amber when it is not there, cut with
        /// "…" when it is long, its place in the tooltip), and at the right "Choose…" — with "×" before it
        /// when it can be done without. Choose… stays in the one column at the right with or without it.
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
                ElidedValue(new GUIContent(shown, where));
                GUI.contentColor = was;
                if (clearable && set && IconButton(null, "×", "Without it.")) asked = FileAsked.Clear;
                if (RowButton("Choose…")) asked = FileAsked.Choose;
            }
            return asked;
        }

        /// <summary>
        /// The row file rows are made like, for what is set elsewhere: a name in the fields' column, a value
        /// that is read (<see cref="ElidedValue"/>), and at the right a button of the one width, in the
        /// column of the files' Choose…. True when the button is pressed.
        /// </summary>
        public static bool ButtonRow(GUIContent name, GUIContent value, string button, string buttonTooltip = null, bool enabled = true)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(name, GUILayout.Width(NameWidth));
                ElidedValue(value);
                using (new EditorGUI.DisabledScope(!enabled))
                    return RowButton(button, buttonTooltip);
            }
        }

        /// <summary>
        /// A setting as a row of the files' columns: its name in the fields' column, its field beside it
        /// where a file row's name is. A setting made of others is drawn as Unity draws it.
        /// </summary>
        public static void FieldRow(GUIContent name, SerializedProperty property)
        {
            if (property.hasVisibleChildren)
            {
                EditorGUILayout.PropertyField(property, name, true);
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(name, GUILayout.Width(NameWidth));
                EditorGUILayout.PropertyField(property, GUIContent.none, GUILayout.MinWidth(0));
            }
        }

        // ---- code: a command being written, a command that runs ------------------------------------

        private static Font codeFont;
        private static GUIStyle codeText, codeRich, codeHidden, codeEdit, codeEditRich, codeEditHidden, codeName, codeField, codeBar, codePrompt, unitStyle;

        // Unity's own monospaced font (the Console's), else the body's
        private static Font CodeFont => codeFont != null ? codeFont : (codeFont = EditorGUIUtility.Load("Fonts/RobotoMono/RobotoMono-Regular.ttf") as Font);
        private static int CodeSize => EditorStyles.label.fontSize - 1;

        /// <summary>Behind code, in either skin: darker than the panel, as a terminal is.</summary>
        public static Color CodeBackground => EditorGUIUtility.isProSkin ? new Color(0.105f, 0.11f, 0.12f) : new Color(0.15f, 0.16f, 0.18f);
        /// <summary>The bar at the top of a block of code.</summary>
        public static Color CodeBar => EditorGUIUtility.isProSkin ? new Color(0.165f, 0.17f, 0.185f) : new Color(0.23f, 0.24f, 0.265f);
        /// <summary>The frame around code.</summary>
        public static Color CodeFrame => EditorGUIUtility.isProSkin ? new Color(0f, 0f, 0f, 0.6f) : new Color(0f, 0f, 0f, 0.5f);
        /// <summary>Code's own text, light on <see cref="CodeBackground"/>.</summary>
        public static readonly Color CodeInk = new Color(0.86f, 0.87f, 0.89f);
        /// <summary>A variable in code: written {name} in a command, and what its value came to in the line that runs.</summary>
        public static readonly Color CodeVariable = new Color(0.5f, 0.8f, 1f);
        /// <summary>The prompt before a line that runs.</summary>
        public static readonly Color CodePrompt = new Color(0.45f, 0.8f, 0.5f);
        /// <summary>A variable's name on the panel, of the hue of <see cref="CodeVariable"/>, readable in either skin.</summary>
        public static Color Variable => EditorGUIUtility.isProSkin ? new Color(0.5f, 0.8f, 1f) : new Color(0.08f, 0.36f, 0.64f);

        private static GUIStyle Coloured(GUIStyle from, Color colour, bool rich)
        {
            var style = new GUIStyle(from) { richText = rich };
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = colour;
            style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = colour;
            return style;
        }

        // a style as another but without its ground: named anew, for the editor draws the ground of a style it knows by its name
        private static GUIStyle Bare(GUIStyle from)
        {
            var style = new GUIStyle(from) { name = "RootView" + from.name + "Bare" };
            style.normal.background = style.hover.background = style.active.background = style.focused.background = null;
            style.onNormal.background = style.onHover.background = style.onActive.background = style.onFocused.background = null;
            style.normal.scaledBackgrounds = style.hover.scaledBackgrounds = style.active.scaledBackgrounds = style.focused.scaledBackgrounds = new Texture2D[0];
            style.onNormal.scaledBackgrounds = style.onHover.scaledBackgrounds = style.onActive.scaledBackgrounds = style.onFocused.scaledBackgrounds = new Texture2D[0];
            return style;
        }

        // a line that runs: one line of text a line of the command, never wrapped
        private static GUIStyle CodeText => codeText ?? (codeText = Coloured(new GUIStyle(EditorStyles.label) { font = CodeFont, fontSize = CodeSize, wordWrap = false, alignment = TextAnchor.UpperLeft, padding = new RectOffset(), margin = new RectOffset(), clipping = TextClipping.Overflow }, CodeInk, false));
        private static GUIStyle CodeRich => codeRich ?? (codeRich = Coloured(CodeText, CodeInk, true));
        // the same, its text not drawn: what selects, under the text drawn in colours
        private static GUIStyle CodeHidden => codeHidden ?? (codeHidden = Coloured(CodeText, Color.clear, false));
        // a command being written: the code's look, as a field, its lines never wrapped (they scroll sideways, see CodeArea)
        private static GUIStyle CodeEdit => codeEdit ?? (codeEdit = Coloured(Bare(new GUIStyle(EditorStyles.textArea) { font = CodeFont, fontSize = CodeSize, wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(8, 8, 6, 6), margin = new RectOffset(3, 3, 2, 2) }), CodeInk, false));
        private static GUIStyle CodeEditRich => codeEditRich ?? (codeEditRich = Coloured(CodeEdit, CodeInk, true));
        private static GUIStyle CodeEditHidden => codeEditHidden ?? (codeEditHidden = Coloured(CodeEdit, Color.clear, false));
        private static GUIStyle CodePromptStyle => codePrompt ?? (codePrompt = Coloured(CodeText, CodePrompt, false));
        private static GUIStyle CodeBarStyle => codeBar ?? (codeBar = Coloured(new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 4, 0, 0) }, new Color(0.68f, 0.7f, 0.73f), false));
        private static GUIStyle UnitStyle => unitStyle ?? (unitStyle = new GUIStyle(InlineNoteStyle) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), clipping = TextClipping.Overflow });

        /// <summary>A variable's name as code writes it, monospaced, in the hue of <see cref="CodeVariable"/>: a row's name in a table of variables.</summary>
        public static GUIStyle CodeName => codeName ?? (codeName = Coloured(new GUIStyle(EditorStyles.label) { font = CodeFont, fontSize = CodeSize, clipping = TextClipping.Clip }, Variable, false));
        /// <summary>A field where a variable's name is written: monospaced as <see cref="CodeName"/>.</summary>
        public static GUIStyle CodeField => codeField ?? (codeField = new GUIStyle(EditorStyles.textField) { font = CodeFont, fontSize = CodeSize });

        /// <summary>
        /// A text with the spans given in <paramref name="colour"/>, as rich text: the rest as it is. Null when the
        /// text holds a "&lt;" (it could be read as a mark of rich text: such a text is shown plain).
        /// </summary>
        public static string Coloured(string text, IReadOnlyList<CommandSpan> spans, Color colour)
        {
            text = text ?? string.Empty;
            if (text.IndexOf('<') >= 0) return null;
            string open = "<color=#" + ColorUtility.ToHtmlStringRGB(colour) + ">";
            var rich = new System.Text.StringBuilder(text.Length + 32 * (spans?.Count ?? 0));
            int at = 0;
            if (spans != null)
                foreach (CommandSpan span in spans)
                {
                    if (span.Length <= 0 || span.Start < at || span.Start + span.Length > text.Length) continue;
                    rich.Append(text, at, span.Start - at).Append(open).Append(text, span.Start, span.Length).Append("</color>");
                    at = span.Start + span.Length;
                }
            return rich.Append(text, at, text.Length - at).ToString();
        }

        // the frame and the ground of code
        private static void CodeGround(Rect at)
        {
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(at, CodeFrame);
            EditorGUI.DrawRect(new Rect(at.x + 1f, at.y + 1f, at.width - 2f, at.height - 2f), CodeBackground);
        }

        /// <summary>
        /// A command being written, in the look of <see cref="CommandBlock"/> (monospaced, light on dark, framed)
        /// but editable: as tall as its lines and never under <paramref name="lines"/>, each {variable} in
        /// <see cref="CodeVariable"/>. Its lines are never wrapped: a line longer than the field scrolls sideways
        /// (<paramref name="scroll"/>, kept by the caller), as the block's do, following the cursor.
        /// </summary>
        public static string CodeArea(string text, ref Vector2 scroll, int lines = 2)
        {
            text = text ?? string.Empty;
            string sized = text;
            for (int n = text.Split('\n').Length; n < lines; n++) sized += "\n";
            // room after the longest line for the cursor and a few letters more: the field itself never scrolls
            Vector2 size = CodeEdit.CalcSize(new GUIContent(sized));
            size.x += 3f * CodeEdit.CalcSize(new GUIContent("m")).x;
            float scrollbar = GUI.skin.horizontalScrollbar.fixedHeight > 0f ? GUI.skin.horizontalScrollbar.fixedHeight : 12f;
            bool wide = size.x + 2f > LineWidth - 6f;
            Rect at = GUILayoutUtility.GetRect(10f, size.y + (wide ? scrollbar : 0f) + 2f, GUILayout.ExpandWidth(true));
            CodeGround(at);
            var view = new Rect(at.x + 1f, at.y + 1f, at.width - 2f, at.height - 2f);
            var inside = new Rect(0f, 0f, Mathf.Max(size.x, view.width), size.y);
            scroll = GUI.BeginScrollView(view, scroll, inside, false, false, GUI.skin.horizontalScrollbar, GUIStyle.none);
            string rich = Coloured(text, RootView.Rendering.CommandTemplate.Written(text), CodeVariable);
            // the field draws its selection and its cursor (light, on the dark ground), the text in colours over it
            GUISettings settings = GUI.skin.settings;
            Color cursor = settings.cursorColor;
            settings.cursorColor = CodeInk;
            string written = EditorGUI.TextArea(inside, text, rich != null ? CodeEditHidden : CodeEdit);
            settings.cursorColor = cursor;
            if (rich != null && Event.current.type == EventType.Repaint && written == text)
                CodeEditRich.Draw(inside, new GUIContent(rich), false, false, false, false);
            float? cursorX = CursorX(inside);
            GUI.EndScrollView();
            // the cursor kept in sight as it moves along a long line
            if (cursorX.HasValue)
            {
                float margin = 2f * CodeEdit.CalcSize(new GUIContent("m")).x;
                float was = scroll.x;
                if (cursorX.Value - margin < scroll.x) scroll.x = Mathf.Max(0f, cursorX.Value - margin);
                else if (cursorX.Value + margin > scroll.x + view.width) scroll.x = Mathf.Min(inside.width - view.width, cursorX.Value + margin - view.width);
                if (!Mathf.Approximately(was, scroll.x)) EditorWindow.focusedWindow?.Repaint();
            }
            return written;
        }

        private static System.Reflection.FieldInfo activeEditor;

        // Where the cursor of the field being written at that place stands, across (null when that field is not being written in):
        // the editor's own text editor, which keeps its line in view itself only in a field narrower than its text.
        private static float? CursorX(Rect field)
        {
            if (activeEditor == null)
                activeEditor = typeof(EditorGUI).GetField("activeEditor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (!(activeEditor?.GetValue(null) is TextEditor editor) || editor.controlID != GUIUtility.keyboardControl || editor.position != field) return null;
            editor.scrollOffset = Vector2.zero;
            return editor.graphicalCursorPos.x;
        }

        /// <summary>
        /// A command line as it runs, as a terminal shows it: a framed block, light text on dark, a "$" before it,
        /// and a bar on top saying what runs it (<paramref name="runsIn"/>, "Runs in bash") with Copy at the right.
        /// Its lines are the line's own, each whole: a line longer than the block scrolls sideways
        /// (<paramref name="scroll"/>, kept by the caller). What the variables came to (<paramref name="filled"/>) is
        /// in <see cref="CodeVariable"/>. Selected and copied (Cmd+C), or by Copy, it is the line as it runs.
        /// </summary>
        public static void CommandBlock(string line, IReadOnlyList<CommandSpan> filled, GUIContent runsIn, ref Vector2 scroll)
        {
            line = line ?? string.Empty;
            const float BarHeight = 20f, Pad = 7f;
            var content = new GUIContent(line);
            Vector2 size = CodeText.CalcSize(content);
            float gutter = CodeText.CalcSize(new GUIContent("$ ")).x;
            float scrollbar = GUI.skin.horizontalScrollbar.fixedHeight > 0f ? GUI.skin.horizontalScrollbar.fixedHeight : 12f;
            // the room the text has, from the row's width: the scrollbar only when a line is longer than that
            bool wide = size.x + gutter + 2f * Pad + 4f > LineWidth - 6f;
            Rect block = GUILayoutUtility.GetRect(10f, BarHeight + size.y + 2f * Pad + (wide ? scrollbar : 0f), GUILayout.ExpandWidth(true));
            CodeGround(block);
            var bar = new Rect(block.x + 1f, block.y + 1f, block.width - 2f, BarHeight - 1f);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, CodeBar);
                EditorGUI.DrawRect(new Rect(bar.x, bar.yMax, bar.width, 1f), CodeFrame);
            }
            GUI.Label(new Rect(bar.x, bar.y, bar.width - ButtonWidth - 6f, bar.height), runsIn, CodeBarStyle);
            if (CodeButton(new Rect(bar.xMax - ButtonWidth - 3f, bar.y + 2f, ButtonWidth, bar.height - 4f), new GUIContent("Copy", "Copies the line, to run it in a terminal of yours.")))
            {
                EditorGUIUtility.systemCopyBuffer = line;
                EditorWindow.focusedWindow?.ShowNotification(new GUIContent("Line copied"), 1.0);
            }

            var text = new Rect(block.x + Pad, bar.yMax + Pad, block.width - 2f * Pad, block.yMax - bar.yMax - 2f * Pad + (wide ? Pad : 0f));
            if (Event.current.type == EventType.Repaint)
                CodePromptStyle.Draw(new Rect(text.x, text.y, gutter, size.y), new GUIContent("$"), false, false, false, false);
            var view = new Rect(text.x + gutter, text.y, text.width - gutter, text.height);
            var inside = new Rect(0f, 0f, Mathf.Max(size.x + 4f, view.width), size.y);
            scroll = GUI.BeginScrollView(view, scroll, inside, false, false, GUI.skin.horizontalScrollbar, GUIStyle.none);
            string rich = Coloured(line, filled, CodeVariable);
            // the line, selectable as it is, under it drawn in colours
            EditorGUI.SelectableLabel(inside, line, rich != null ? CodeHidden : CodeText);
            if (rich != null && Event.current.type == EventType.Repaint)
                CodeRich.Draw(inside, new GUIContent(rich), false, false, false, false);
            GUI.EndScrollView();
        }

        // A button on the bar of a block of code, of the block's own colours in either skin.
        private static bool CodeButton(Rect at, GUIContent content)
        {
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(at, CodeFrame);
                EditorGUI.DrawRect(new Rect(at.x + 1f, at.y + 1f, at.width - 2f, at.height - 2f), CodeButtonGround);
            }
            return GUI.Button(at, content, CodeButtonStyle);
        }

        private static readonly Color CodeButtonGround = new Color(0.3f, 0.31f, 0.34f);
        private static GUIStyle codeButton;
        private static GUIStyle CodeButtonStyle => codeButton ?? (codeButton = Coloured(Bare(new GUIStyle(EditorStyles.miniButton) { padding = new RectOffset(4, 4, 0, 0), margin = new RectOffset(), alignment = TextAnchor.MiddleCenter, fixedHeight = 0f, contentOffset = Vector2.zero }), CodeInk, false));

        /// <summary>A unit at the end of a row, in the column of its buttons that are one sign (<see cref="IconButton"/>, <see cref="IconSpace"/>).</summary>
        public static void RowUnit(GUIContent unit) =>
            GUILayout.Label(unit, UnitStyle, GUILayout.Width(IconWidth), GUILayout.Height(IconButtonStyle.fixedHeight));

        /// <summary>A button that adds a row to a table: Unity's plus and a few words, as wide as they need.</summary>
        public static bool AddButton(string text, string tooltip)
        {
            Texture plus = EditorGUIUtility.FindTexture("Toolbar Plus");
            var content = plus != null ? new GUIContent(" " + text, plus, tooltip) : new GUIContent("+ " + text, tooltip);
            return GUILayout.Button(content, AddStyle, GUILayout.ExpandWidth(false));
        }

        private static GUIStyle add;
        private static GUIStyle AddStyle => add ?? (add = new GUIStyle(EditorStyles.miniButton) { fixedHeight = 18f, padding = new RectOffset(4, 6, 1, 1), imagePosition = ImagePosition.ImageLeft });

        /// <summary>
        /// A value that is read, not set, in the room its row leaves it (none, if the buttons after it need
        /// it all): cut with "…" in its middle when it is longer (<see cref="Elided"/>), or before its end for
        /// a path (<paramref name="keepEnd"/>: the file's name and the folders nearest it show), and then whole
        /// in its tooltip, unless the tooltip has something else to say.
        /// </summary>
        public static void ElidedValue(GUIContent value, bool keepEnd = false)
        {
            Rect at = GUILayoutUtility.GetRect(GUIContent.none, Value, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Layout) return;
            string text = value.text ?? string.Empty;
            string shown = Elided(text, Value, at.width, keepEnd);
            GUI.Label(at, new GUIContent(shown, !string.IsNullOrEmpty(value.tooltip) ? value.tooltip : shown == text ? string.Empty : text), Value);
        }

        private static readonly GUIContent measured = new GUIContent();

        /// <summary>
        /// A text cut to <paramref name="width"/> in <paramref name="style"/>, with "…" in its middle so that
        /// both its ends show (a file's name keeps its extension), or at its start (<paramref name="keepEnd"/>);
        /// as it is when it fits.
        /// </summary>
        public static string Elided(string text, GUIStyle style, float width, bool keepEnd = false)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var key = new CutKey(text, style, width, keepEnd ? CutHow.KeepEnd : CutHow.Middle);
            if (cut.TryGetValue(key, out string kept)) return kept;
            return Keep(key, ElidedNow(text, style, width, keepEnd));
        }

        // How a text is cut to its room: in its middle, at its start (its end kept), at its end.
        private enum CutHow { Middle, KeepEnd, AtEnd }

        // A text cut to its room, as it was cut before: the same text in the same style and room is cut the same, and rows
        // are drawn at every repaint, a status line every frame while something runs. Its style's font and size are part
        // of it, so that a style changed in place is measured again.
        private readonly struct CutKey : System.IEquatable<CutKey>
        {
            private readonly string text;
            private readonly GUIStyle style;
            private readonly Font font;
            private readonly int fontSize;
            private readonly float width;
            private readonly CutHow how;

            public CutKey(string text, GUIStyle style, float width, CutHow how)
            {
                this.text = text;
                this.style = style;
                font = style != null ? style.font : null;
                fontSize = style != null ? style.fontSize : 0;
                this.width = width;
                this.how = how;
            }

            public bool Equals(CutKey other) => how == other.how && width == other.width && fontSize == other.fontSize && ReferenceEquals(style, other.style)
                                                && ReferenceEquals(font, other.font) && string.Equals(text, other.text, System.StringComparison.Ordinal);

            public override bool Equals(object other) => other is CutKey key && Equals(key);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = text.GetHashCode();
                    hash = hash * 31 + (style != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(style) : 0);
                    hash = hash * 31 + width.GetHashCode();
                    hash = hash * 31 + fontSize;
                    return hash * 31 + (int)how;
                }
            }
        }

        // The texts cut, up to a few hundred: all forgotten past that (a window resized makes a room of each width).
        private static readonly Dictionary<CutKey, string> cut = new Dictionary<CutKey, string>();
        private const int MostCut = 512;

        private static string Keep(CutKey key, string shown)
        {
            if (cut.Count >= MostCut) cut.Clear();
            cut[key] = shown;
            return shown;
        }

        /// <summary>How many texts cut to their room are kept (<see cref="Elided"/>, <see cref="CutAtEnd"/>): never more than a few hundred (for checking).</summary>
        public static int CutKept => cut.Count;

        private static string ElidedNow(string text, GUIStyle style, float width, bool keepEnd)
        {
            if (Fits(text, style, width)) return text;
            // the most characters kept that fit, about as many from each end, or all from the end
            string best = "…";
            int fewest = 1, most = text.Length - 1;
            while (fewest <= most)
            {
                int kept = (fewest + most) / 2, head = keepEnd ? 0 : (kept + 1) / 2;
                string tried = text.Substring(0, head) + "…" + text.Substring(text.Length - (kept - head));
                if (Fits(tried, style, width))
                {
                    best = tried;
                    fewest = kept + 1;
                }
                else most = kept - 1;
            }
            return best;
        }

        /// <summary>A text cut to <paramref name="width"/> in <paramref name="style"/> with "…" at its end: its beginning is what says what it is.</summary>
        public static string CutAtEnd(string text, GUIStyle style, float width)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var key = new CutKey(text, style, width, CutHow.AtEnd);
            if (cut.TryGetValue(key, out string kept)) return kept;
            return Keep(key, CutAtEndNow(text, style, width));
        }

        private static string CutAtEndNow(string text, GUIStyle style, float width)
        {
            if (Fits(text, style, width)) return text;
            int fewest = 0, most = text.Length - 1;
            while (fewest < most)
            {
                int kept = (fewest + most + 1) / 2;
                if (Fits(text.Substring(0, kept).TrimEnd() + "…", style, width)) fewest = kept;
                else most = kept - 1;
            }
            return text.Substring(0, fewest).TrimEnd() + "…";
        }

        private static bool Fits(string text, GUIStyle style, float width)
        {
            measured.text = text;
            return style.CalcSize(measured).x <= width;
        }

        /// <summary>The room of a button that is one sign or one icon (<see cref="IconButton"/>), left empty: rows with one and without end in one column.</summary>
        public static void IconSpace() => GUILayoutUtility.GetRect(IconWidth, IconButtonStyle.fixedHeight, IconButtonStyle, GUILayout.Width(IconWidth));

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
            public bool On, Enabled, Menu, Words;
            public System.Action Pressed;

            public static Pill Switch(string text, string tooltip, bool on, System.Action pressed, bool enabled = true) =>
                new Pill { Content = new GUIContent(text, tooltip), On = on, Enabled = enabled, Pressed = pressed };

            public static Pill MenuButton(string text, string tooltip, System.Action pressed, bool enabled = true) =>
                new Pill { Content = new GUIContent(text, tooltip), Enabled = enabled, Menu = true, Pressed = pressed };

            /// <summary>Words among the switches, not pressed: what a cursor stands on, a count.</summary>
            public static Pill Note(string text, string tooltip, bool enabled = true) =>
                new Pill { Content = new GUIContent(text, tooltip), Enabled = enabled, Words = true };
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
            for (int i = 0; i < pills.Count; i++)
                widths[i] = pills[i].Words ? EditorStyles.miniLabel.CalcSize(pills[i].Content).x + 2f
                    : (pills[i].Menu ? EditorStyles.miniPullDown : EditorStyles.miniButton).CalcSize(pills[i].Content).x + 8f;
            const float Gap = 6f, LineGap = 4f;
            // the name's column and the gaps about it taken off: what the switches have
            float lineRoom = LineWidth - nameWidth - 8f, used = 0;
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
                    if (pill.Words) GUILayout.Label(pill.Content, EditorStyles.miniLabel, GUILayout.Width(widths[i]), GUILayout.Height(18f));
                    else if (pill.Menu)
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
            float lineRoom = LineWidth - 6f, used = 0;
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
            float room = LineWidth - 6f;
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

        // ---- an experiment's steps: a row each ------------------------------------------------------

        /// <summary>The room of a step's mark (or its switch) at the start of its row.</summary>
        public const float StepMarkWidth = 18f;

        /// <summary>The room of a step's program, after its number and title.</summary>
        public const float StepProgramWidth = 112f;

        /// <summary>The room of a step's number and title: what the fields' column leaves after its mark, so that what follows lines up with the values above.</summary>
        public static float StepTitleWidth => Mathf.Max(84f, NameWidth - StepMarkWidth - 4f);

        /// <summary>How a step's state is marked: ✓ done, ✗ failed, … running, – off, stopped or not run, · idle, → elsewhere.</summary>
        public static string StepMark(StepState state)
        {
            switch (state)
            {
                case StepState.Done: return "✓";
                case StepState.Failed: return "✗";
                case StepState.Running: return "…";
                case StepState.Elsewhere: return "→";
                case StepState.Idle: return "·";
                default: return "–";
            }
        }

        /// <summary>The colour a step's state is said in: green done, red failed, amber stopped, the text's own while it runs or waits to, grey off or elsewhere.</summary>
        public static Color StepColour(StepState state)
        {
            switch (state)
            {
                case StepState.Done: return Green;
                case StepState.Failed: return Red;
                case StepState.Stopped: return Amber;
                case StepState.Running:
                case StepState.Idle: return EditorStyles.label.normal.textColor;
                default: return Grey;
            }
        }

        private static GUIStyle stepMarkStyle, stepTitleStyle;
        private static GUIStyle StepMarkStyle => stepMarkStyle ?? (stepMarkStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), fixedHeight = 18f });
        private static GUIStyle StepTitleStyle => stepTitleStyle ?? (stepTitleStyle = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, fixedHeight = 18f, padding = new RectOffset(2, 2, 1, 1) });

        /// <summary>A step's mark in the column that starts its row, in its state's colour (<see cref="StepMark"/>); <paramref name="notRun"/>: "–", grey, whatever its state was.</summary>
        public static void StepMarkCell(StepState state, string tooltip, bool notRun = false)
        {
            Color was = GUI.contentColor;
            GUI.contentColor = notRun ? Grey : StepColour(state);
            GUILayout.Label(new GUIContent(notRun ? "–" : StepMark(state), tooltip ?? string.Empty), StepMarkStyle, GUILayout.Width(StepMarkWidth));
            GUI.contentColor = was;
        }

        /// <summary>
        /// A step's row after its mark or its switch, in the columns every step row keeps: its number and title ("▾" before it
        /// while it is open), its program in grey, then how it stands in <paramref name="colour"/>, cut at its end with "…" in
        /// the row's room — a note says what it is first ("No file chosen…"), and cut in its middle it said neither what nor
        /// why — and whole in its tooltip (<paramref name="tooltip"/> in its place when there is one). The caller opens the row
        /// (a horizontal scope) and ends it with its buttons. True when the title is pressed: to open what is shown of the
        /// step, or close it.
        /// </summary>
        public static bool StepRow(int number, string title, bool open, string program, string said, Color colour, string tooltip)
        {
            string head = (open ? "▾ " : string.Empty) + number + " " + title;
            bool pressed = GUILayout.Button(new GUIContent(Elided(head, StepTitleStyle, StepTitleWidth - 4f), tooltip ?? string.Empty), StepTitleStyle, GUILayout.Width(StepTitleWidth));
            EditorGUIUtility.AddCursorRect(GUILayoutUtility.GetLastRect(), MouseCursor.Link);
            Color was = GUI.contentColor;
            GUI.contentColor = Grey;
            program = program ?? string.Empty;
            GUILayout.Label(new GUIContent(Elided(program, Value, StepProgramWidth - 4f), program), Value, GUILayout.Width(StepProgramWidth));
            GUI.contentColor = colour;
            Rect at = GUILayoutUtility.GetRect(GUIContent.none, Value, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Layout)
            {
                string text = said ?? string.Empty;
                GUI.Label(at, new GUIContent(CutAtEnd(text, Value, at.width), string.IsNullOrEmpty(tooltip) ? text : tooltip), Value);
            }
            GUI.contentColor = was;
            return pressed;
        }
    }
}
