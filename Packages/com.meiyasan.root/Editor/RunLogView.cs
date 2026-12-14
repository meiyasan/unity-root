using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The log of a run of an experiment's steps, as RootView shows it wherever it is: a row with its fold and a button for
    /// each step (✓ done, … running, ✗ failed, – not run; the one running shown until another is chosen); open, a line on
    /// the step shown ("Merge · mixer · 1,390 lines · 4 warnings", errors in red, warnings in amber) with Copy and Open
    /// log, and under it the step's last lines in the code's look: one line each, never wrapped (a long one scrolls sideways,
    /// more of it in its tooltip), in the colour of what it is (an error red, a warning amber, a harmless line grey), no rich
    /// text (ROOT writes "&lt;…&gt;"). The end is followed as lines come; scrolled up, it is no longer, until it is scrolled
    /// back to or ↓ Follow is pressed. Only the lines in sight are drawn, from a copy taken when lines came. A step whose
    /// lines are not kept (run before the scripts were last loaded) shows the end of its log file. Whether it is open, the
    /// step chosen, whether the end is followed and how tall it is are kept for the session, each place its own.
    /// </summary>
    internal sealed class RunLogView
    {
        /// <summary>The ROOT Viewer's, under the bar of what runs: open at first, then as the user leaves it.</summary>
        internal static readonly RunLogView Running = new RunLogView("RootView.RunLog.Running", true);

        /// <summary>The ROOT Viewer's once a run is over, until the next starts or it is put away: folded, open on the failed step once.</summary>
        internal static readonly RunLogView LastRun = new RunLogView("RootView.RunLog.LastRun", false);

        /// <summary>The Experiment section's and the Inspector's: the steps running, or the last run's; folded at first.</summary>
        internal static readonly RunLogView Reconstruction = new RunLogView("RootView.RunLog.Reconstruction", false);

        /// <summary>The Pipeline block's, under the step open there.</summary>
        internal static readonly RunLogView OpenStep = new RunLogView("RootView.RunLog.Step", true);

        private const float DefaultLines = 12f, FewestLines = 6f, MostLines = 40f, Pad = 4f;

        // The lines' colours, on the code's dark ground in either skin.
        private static readonly Color QuietInk = new Color(0.55f, 0.57f, 0.6f);
        private static readonly Color WarningInk = new Color(1f, 0.72f, 0.3f);
        private static readonly Color ErrorInk = new Color(1f, 0.45f, 0.4f);

        private readonly string key;
        private readonly bool openAtFirst;

        private RunLogView(string key, bool openAtFirst)
        {
            this.key = key;
            this.openAtFirst = openAtFirst;
        }

        /// <summary>Whether its lines are shown (its fold open).</summary>
        internal bool Open
        {
            get => SessionState.GetBool(key + ".Open", openAtFirst);
            set => SessionState.SetBool(key + ".Open", value);
        }

        /// <summary>The step shown, by its place; -1: the one running (once the run is over, the last that ran).</summary>
        internal int Chosen
        {
            get => SessionState.GetInt(key + ".Step", -1);
            set => SessionState.SetInt(key + ".Step", value);
        }

        /// <summary>Whether the end is followed as lines come.</summary>
        internal bool Follow
        {
            get => SessionState.GetBool(key + ".Follow", true);
            set => SessionState.SetBool(key + ".Follow", value);
        }

        /// <summary>How tall the lines are shown, in lines (between 6 and 40).</summary>
        internal float HeightInLines
        {
            get => Mathf.Clamp(SessionState.GetFloat(key + ".Lines", DefaultLines), FewestLines, MostLines);
            set => SessionState.SetFloat(key + ".Lines", Mathf.Clamp(value, FewestLines, MostLines));
        }

        // ---- the steps --------------------------------------------------------------------------------

        // One step as the view shows it.
        private sealed class Tab
        {
            public string Title, Program, File;
            public StepState State;
            public bool NotRun;
            public double Seconds;
            public RunLog Lines;      // null: not kept (the end of File is shown)
            public PlannedStep Step;
        }

        private readonly List<Tab> tabs = new List<Tab>();
        private int tabCount;
        // the chain shown last, and the log file shown last by DrawLines: another, and the step running is shown, its end followed
        private PipelineRunner.Chain shownChain;
        private string shownFile;
        // the step DrawTabs showed last: its lines, or its log file's path
        private object shownStep;

        private Tab TabAt(int i)
        {
            while (tabs.Count <= i) tabs.Add(new Tab());
            return tabs[i];
        }

        /// <summary>Whether a chain has something to show: a step that runs or ran, or lines.</summary>
        internal static bool Ran(PipelineRunner.Chain chain)
        {
            if (chain == null) return false;
            if (ReferenceEquals(chain, PipelineRunner.Current)) return true;
            for (int i = 0; i < chain.Count; i++)
                if (chain.StateAt(i) != null || (chain.LogAt(i)?.Added ?? 0) > 0) return true;
            return false;
        }

        private void FillTabs(PipelineRunner.Chain chain, bool running)
        {
            tabCount = chain.Count;
            for (int i = 0; i < tabCount; i++)
            {
                Tab tab = TabAt(i);
                string title = chain.TitleAt(i);
                tab.Title = chain.OfACommand && title.Length > 0 ? char.ToUpperInvariant(title[0]) + title.Substring(1) : title;
                tab.Program = chain.ProgramAt(i);
                tab.File = chain.LogFileAt(i);
                tab.Lines = chain.LogAt(i);
                tab.Step = chain.StepAt(i);
                tab.Seconds = chain.SecondsAt(i);
                string state = chain.StateAt(i);
                tab.NotRun = false;
                if (running && i == chain.At) tab.State = StepState.Running;
                else if (state == StepRecord.Done) tab.State = StepState.Done;
                else if (state == StepRecord.Failed) tab.State = StepState.Failed;
                else if (state == StepRecord.Stopped) tab.State = StepState.Stopped;
                else
                {
                    tab.State = StepState.Off;
                    tab.NotRun = true;
                }
            }
        }

        // ---- the last run, as kept for after a reload -----------------------------------------------------

        private const string KeptKey = "RootView.RunLog.Kept";
        private static PipelineRunner.Chain remembered;

        /// <summary>
        /// The last run's steps kept for the session (titles, programs, how each ended, their log files): what "Log of the
        /// last run" shows once the scripts were reloaded and the runner no longer knows the run. Called as the editor
        /// updates; the chain is looked at only when it is another.
        /// </summary>
        internal static void Remember(PipelineRunner.Chain last)
        {
            if (last == null || ReferenceEquals(last, remembered) || ReferenceEquals(last, PipelineRunner.Current)) return;
            remembered = last;
            var kept = new List<string>();
            bool anyFile = false;
            for (int i = 0; i < last.Count; i++)
            {
                string file = last.LogFileAt(i) ?? string.Empty;
                anyFile |= file.Length > 0;
                kept.Add(string.Join("\t", Flat(last.TitleAt(i)), Flat(last.ProgramAt(i)), last.StateAt(i) ?? string.Empty,
                    last.SecondsAt(i).ToString("R", CultureInfo.InvariantCulture), Flat(file)));
            }
            if (anyFile) SessionState.SetString(KeptKey, string.Join("\n", kept));
            else SessionState.EraseString(KeptKey);
        }

        private static string Flat(string text) => (text ?? string.Empty).Replace('\t', ' ').Replace('\n', ' ');

        // The kept run's steps as tabs; false: none kept. The step shown at first: the last that ran.
        private bool FillKept(out int last)
        {
            last = 0;
            string kept = SessionState.GetString(KeptKey, string.Empty);
            if (kept.Length == 0) return false;
            string[] rows = kept.Split('\n');
            tabCount = 0;
            foreach (string row in rows)
            {
                string[] cells = row.Split('\t');
                if (cells.Length < 5) continue;
                Tab tab = TabAt(tabCount);
                tab.Title = cells[0];
                tab.Program = cells[1].Length > 0 ? cells[1] : null;
                tab.Seconds = double.TryParse(cells[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ? seconds : 0;
                tab.File = cells[4].Length > 0 ? cells[4] : null;
                tab.Lines = null;
                tab.Step = null;
                tab.NotRun = false;
                switch (cells[2])
                {
                    case StepRecord.Done: tab.State = StepState.Done; break;
                    case StepRecord.Failed: tab.State = StepState.Failed; break;
                    case StepRecord.Stopped: tab.State = StepState.Stopped; break;
                    default:
                        tab.State = StepState.Off;
                        tab.NotRun = true;
                        break;
                }
                if (!tab.NotRun) last = tabCount;
                tabCount++;
            }
            return tabCount > 0;
        }

        // ---- drawn --------------------------------------------------------------------------------------

        /// <summary>
        /// The log of a chain's steps: <paramref name="title"/> on its fold ("Log", "Log of the last run"), a button for each
        /// step, the lines of the step chosen. <paramref name="dismissable"/>: × at the end of its row, to put it away. True
        /// when × was pressed.
        /// </summary>
        internal bool Draw(PipelineRunner.Chain chain, string title, bool dismissable = false)
        {
            if (chain == null || chain.Count == 0) return false;
            if (!ReferenceEquals(chain, shownChain))
            {
                shownChain = chain;
                Chosen = -1;
                Follow = true;
            }
            bool running = ReferenceEquals(chain, PipelineRunner.Current);
            FillTabs(chain, running);
            return DrawTabs(title, dismissable, chain.At, chain.KindOfLine, running);
        }

        /// <summary>
        /// The log of the last run once the runner no longer knows it (the scripts were reloaded since): its steps as they
        /// were kept (<see cref="Remember"/>), the end of each one's log file, its lines said what they are as the experiment
        /// reads them (<paramref name="kindOf"/>). Nothing when no run was kept.
        /// </summary>
        internal bool DrawKept(string title, Func<PlannedStep, string, LogLineKind?> kindOf, bool dismissable = false)
        {
            if (!FillKept(out int last)) return false;
            if (shownChain != null)
            {
                shownChain = null;
                Chosen = -1;
                Follow = true;
            }
            return DrawTabs(title, dismissable, last, kindOf, false);
        }

        /// <summary>
        /// The lines of one step, without its row of steps (the Pipeline block's open step): <paramref name="lines"/> as they
        /// come or as the last run kept them; null: the end of its log file (<paramref name="file"/>), its lines said what
        /// they are as the experiment reads them (<paramref name="kindOf"/>). A line on them, with Copy and Open log, then
        /// the lines.
        /// </summary>
        internal void DrawLines(RunLog lines, string file, PlannedStep step, Func<PlannedStep, string, LogLineKind?> kindOf, bool running)
        {
            if (!string.Equals(file, shownFile, StringComparison.Ordinal))
            {
                shownFile = file;
                Follow = true;
            }
            RunLog log = lines ?? FileLog(file, step, kindOf);
            Tab tab = TabAt(0);
            tab.Title = null;
            tab.Program = null;
            tab.File = file;
            tab.Lines = lines;
            tab.State = running ? StepState.Running : StepState.Done;
            tab.NotRun = false;
            SummaryRow(tab, log, running);
            Body(log, Empty(tab, log, running));
            Grip();
        }

        private bool DrawTabs(string title, bool dismissable, int current, Func<PlannedStep, string, LogLineKind?> kindOf, bool running)
        {
            if (tabCount == 0) return false;
            int chosen = Chosen;
            int at = chosen >= 0 && chosen < tabCount ? chosen : Mathf.Clamp(current, 0, tabCount - 1);
            Tab tab = tabs[at];
            // another step shown (the next one, as the run goes on): its end followed
            object showing = (object)tab.Lines ?? tab.File;
            if (!Equals(showing, shownStep))
            {
                shownStep = showing;
                Follow = true;
            }
            RunLog log = tab.Lines ?? FileLog(tab.File, tab.Step, kindOf);
            bool open = Open, dismissed = false;
            float room = PanelStyle.LineWidth - (dismissable ? PanelStyle.IconWidth + 6f : 0f);
            using (new EditorGUILayout.HorizontalScope())
            {
                string head = open ? title : title + " · " + tab.Title + " · " + LinesSaid(log);
                string tip = open ? "Fold the log." : "The last lines each step wrote, as they come: open to read them.";
                var content = new GUIContent(PanelStyle.CutAtEnd(head, PanelStyle.SubFoldout, room - 4f), tip);
                float width = Mathf.Min(PanelStyle.SubFoldout.CalcSize(content).x + 4f, Mathf.Max(40f, room));
                Rect fold = GUILayoutUtility.GetRect(width, 18f, GUILayout.Width(width));
                bool now = EditorGUI.Foldout(fold, open, content, true, PanelStyle.SubFoldout);
                if (open) StepButtons(at, current, room - width - 4f);
                GUILayout.FlexibleSpace();
                if (dismissable && PanelStyle.IconButton(null, "×", "Put the log away until the next run (it stays in " + Where.ViewerExperiment + ", behind its Expand)."))
                    dismissed = true;
                if (now != open)
                {
                    Open = now;
                    GUIUtility.ExitGUI(); // what follows the row is drawn anew
                }
            }
            if (!open || dismissed) return dismissed;
            SummaryRow(tab, log, running && tab.State == StepState.Running);
            Body(log, Empty(tab, log, running && tab.State == StepState.Running));
            Grip();
            return false;
        }

        // One button for each step: its mark and title, or its number when the row is too narrow for the titles.
        private void StepButtons(int at, int current, float room)
        {
            if (tabCount < 2) return;
            float whole = 0f;
            for (int i = 0; i < tabCount; i++) whole += EditorStyles.miniButton.CalcSize(new GUIContent(TabText(tabs[i], i, false))).x + 4f;
            bool brief = whole > room;
            Color was = GUI.contentColor;
            for (int i = 0; i < tabCount; i++)
            {
                Tab tab = tabs[i];
                var content = new GUIContent(TabText(tab, i, brief), TabTip(tab));
                float width = EditorStyles.miniButton.CalcSize(content).x;
                if (tab.State == StepState.Failed) GUI.contentColor = PanelStyle.Red;
                else if (tab.State == StepState.Stopped) GUI.contentColor = PanelStyle.Amber;
                else if (tab.NotRun) GUI.contentColor = PanelStyle.Grey;
                bool pressed = PanelStyle.Switch(i == at, content, GUILayout.Width(width));
                GUI.contentColor = was;
                if (!pressed || i == at) continue;
                // the step running (or the last that ran) chosen: it is followed again as the run goes on
                Chosen = i == current ? -1 : i;
                Follow = true;
            }
        }

        private static string TabText(Tab tab, int i, bool brief) =>
            PanelStyle.StepMark(tab.State) + " " + (brief ? (i + 1).ToString(CultureInfo.InvariantCulture) : tab.Title);

        private static string TabTip(Tab tab)
        {
            string program = Named(tab) ? " (" + tab.Program.Trim() + ")" : string.Empty;
            string state;
            switch (tab.State)
            {
                case StepState.Running: state = "running"; break;
                case StepState.Done: state = "ended well after " + PipelineRunner.Took(tab.Seconds); break;
                case StepState.Failed: state = "failed after " + PipelineRunner.Took(tab.Seconds); break;
                case StepState.Stopped: state = "stopped after " + PipelineRunner.Took(tab.Seconds); break;
                default: state = "not run"; break;
            }
            return tab.Title + program + ": " + state + ". Its last lines.";
        }

        // Whether a step's program is said beside its title: known, and not its title again.
        private static bool Named(Tab tab) =>
            !string.IsNullOrWhiteSpace(tab.Program) && !string.Equals(tab.Program.Trim(), tab.Title, StringComparison.OrdinalIgnoreCase);

        // "1,390 lines", "last 512 lines" (the end of a file), "no lines".
        private static string LinesSaid(RunLog log)
        {
            if (log == null) return "no log";
            long n = log.Written;
            string lines = n.ToString("N0", CultureInfo.InvariantCulture) + (n == 1 ? " line" : " lines");
            return log.OnlyTheEnd ? "last " + lines : lines;
        }

        // What the lines say when there are none.
        private static string Empty(Tab tab, RunLog log, bool running)
        {
            if (tab.NotRun) return "Not run.";
            if (log == null) return string.IsNullOrEmpty(tab.File) ? "No log was kept." : "No log yet: " + tab.File;
            return running ? "Nothing written yet." : "It wrote nothing.";
        }

        // the warnings and errors SummaryRow said, as its layout found them
        private int warningsSaid, errorsSaid;

        private static GUIStyle summary;
        private static GUIStyle Summary => summary ?? (summary = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, wordWrap = false });

        // The line on the step shown: its title and program, how many lines it wrote, its warnings (amber) and errors (red);
        // ↓ Follow while the end is not followed, Copy, Open log.
        private void SummaryRow(Tab tab, RunLog log, bool running)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                string said = (tab.Title != null ? tab.Title + (Named(tab) ? " · " + tab.Program.Trim() : string.Empty) + " · " : string.Empty) + LinesSaid(log);
                // the counts as the layout found them: lines come on other threads, and a first warning or error between the
                // layout and the drawing would add a label the layout did not place
                if (Event.current.type == EventType.Layout)
                {
                    warningsSaid = log?.Warnings ?? 0;
                    errorsSaid = log?.Errors ?? 0;
                }
                int warnings = warningsSaid, errors = errorsSaid;
                string warned = warnings > 0 ? " · " + warnings.ToString("N0", CultureInfo.InvariantCulture) + (warnings == 1 ? " warning" : " warnings") : null;
                string erred = errors > 0 ? " · " + errors.ToString("N0", CultureInfo.InvariantCulture) + (errors == 1 ? " error" : " errors") : null;
                bool follow = Follow;
                var followContent = new GUIContent("↓ Follow", "Follow the end as lines come (scrolled up, it is no longer followed; scrolled back to the end, it is again).");
                var copy = new GUIContent("Copy", $"Copies the lines shown here (the last {RunLog.Kept} at most, each as far as it is kept); Open log has every line, whole.");
                bool there = !string.IsNullOrEmpty(tab.File) && File.Exists(tab.File);
                var openLog = new GUIContent("Open log", there ? "Opens its log file, every line whole" + (running ? " (written to it twice a second while it runs)" : string.Empty) + ": " + tab.File
                    : string.IsNullOrEmpty(tab.File) ? "A display's whole command keeps no log file." : "No log file yet: " + tab.File);
                float buttons = (follow ? 0f : EditorStyles.miniButton.CalcSize(followContent).x + 4f) + EditorStyles.miniButton.CalcSize(copy).x + EditorStyles.miniButton.CalcSize(openLog).x + 8f;
                float extra = (warned != null ? Summary.CalcSize(new GUIContent(warned)).x : 0f) + (erred != null ? Summary.CalcSize(new GUIContent(erred)).x : 0f);
                float room = Mathf.Max(20f, PanelStyle.LineWidth - buttons - extra - 8f);
                Color was = GUI.contentColor;
                GUI.contentColor = PanelStyle.Grey;
                string cut = PanelStyle.CutAtEnd(said, Summary, room);
                GUILayout.Label(new GUIContent(cut, said), Summary, GUILayout.Width(Mathf.Min(room, Summary.CalcSize(new GUIContent(cut)).x + 2f)));
                if (warned != null)
                {
                    GUI.contentColor = PanelStyle.Amber;
                    GUILayout.Label(new GUIContent(warned, "Lines that warn of something, as RootView or the experiment reads them."), Summary, GUILayout.ExpandWidth(false));
                }
                if (erred != null)
                {
                    GUI.contentColor = PanelStyle.Red;
                    GUILayout.Label(new GUIContent(erred, "Lines that say something went wrong, as RootView or the experiment reads them (those the experiment knows harmless are grey, not counted)."), Summary, GUILayout.ExpandWidth(false));
                }
                GUI.contentColor = was;
                GUILayout.FlexibleSpace();
                if (!follow && GUILayout.Button(followContent, EditorStyles.miniButton, GUILayout.ExpandWidth(false))) Follow = true;
                using (new EditorGUI.DisabledScope(log == null || log.Count == 0))
                    if (GUILayout.Button(copy, EditorStyles.miniButton, GUILayout.ExpandWidth(false)) && log != null)
                    {
                        EditorGUIUtility.systemCopyBuffer = log.Text();
                        EditorWindow.focusedWindow?.ShowNotification(new GUIContent("Lines copied"), 1.0);
                    }
                using (new EditorGUI.DisabledScope(!there))
                    if (GUILayout.Button(openLog, EditorStyles.miniButton, GUILayout.ExpandWidth(false)) && there)
                    {
                        EditorUtility.OpenWithDefaultApp(tab.File);
                        GUIUtility.ExitGUI();
                    }
            }
        }

        // ---- a log file's end, for a step whose lines are not kept ---------------------------------------

        private string filePath;
        private long fileLength = -1, fileReadAt;
        private DateTime fileWritten;
        private RunLog fileLog;

        // The end of a log file as lines (RunLog.OfFile), read again at most twice a second, and only when it changed.
        private RunLog FileLog(string path, PlannedStep step, Func<PlannedStep, string, LogLineKind?> kindOf)
        {
            if (string.IsNullOrEmpty(path)) return null;
            long now = Stopwatch.GetTimestamp();
            if (path == filePath && now - fileReadAt < Stopwatch.Frequency / 2) return fileLog;
            fileReadAt = now;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    filePath = path;
                    fileLog = null;
                    return null;
                }
                if (path == filePath && fileLog != null && info.Length == fileLength && info.LastWriteTimeUtc == fileWritten) return fileLog;
                Func<string, LogLineKind?> kind = kindOf != null ? line => kindOf(step, line) : (Func<string, LogLineKind?>)null;
                fileLog = RunLog.OfFile(path, kind);
                fileLength = info.Length;
                fileWritten = info.LastWriteTimeUtc;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                fileLog = new RunLog(1);
                fileLog.Note("The log could not be read: " + e.Message, LogLineKind.Error);
            }
            filePath = path;
            return fileLog;
        }

        // ---- the lines ------------------------------------------------------------------------------------

        private static GUIStyle[] inks;
        private static float lineHeight, charWidth;
        private static readonly GUIContent drawn = new GUIContent();

        // A line's look by what it is: the code's font, one line, no rich text, its colour.
        private static GUIStyle Ink(LogLineKind kind)
        {
            if (inks == null)
            {
                GUIStyle code = PanelStyle.CodeName;
                Color[] colours = { PanelStyle.CodeInk, QuietInk, WarningInk, ErrorInk };
                inks = new GUIStyle[colours.Length];
                for (int i = 0; i < colours.Length; i++)
                {
                    var style = new GUIStyle(EditorStyles.label)
                    {
                        font = code.font,
                        fontSize = code.fontSize,
                        wordWrap = false,
                        richText = false,
                        clipping = TextClipping.Overflow,
                        alignment = TextAnchor.UpperLeft,
                        padding = new RectOffset(),
                        margin = new RectOffset(),
                    };
                    style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = colours[i];
                    style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = colours[i];
                    inks[i] = style;
                }
                lineHeight = Mathf.Ceil(inks[0].CalcSize(new GUIContent("Mg")).y) + 1f;
                charWidth = inks[0].CalcSize(new GUIContent(new string('0', 20))).x / 20f;
            }
            int at = (int)kind;
            return inks[at >= 0 && at < inks.Length ? at : 0];
        }

        private static float LineHeight
        {
            get
            {
                Ink(LogLineKind.Plain);
                return lineHeight;
            }
        }

        // The copy of the lines shown, taken again only when lines came (no copy, and nothing made, at each drawing).
        private RunLog.Line[] lines = new RunLog.Line[RunLog.Kept];
        private RunLog shown;
        private long shownAdded = -1;
        private int shownCount, widest;
        private Vector2 scroll;
        // where they were scrolled to at the last drawing that was not a layout's: moved down since, by the user
        private float scrolledTo;
        // where the lines were last drawn: what a layout pass works out the end from (its own rect is a stand-in)
        private Rect lastArea;

        private void Snapshot(RunLog log)
        {
            if (log == null)
            {
                shown = null;
                shownCount = widest = 0;
                return;
            }
            long added = log.Added;
            if (ReferenceEquals(log, shown) && added == shownAdded) return;
            bool same = ReferenceEquals(log, shown);
            long addedBefore = shownAdded;
            int countBefore = shownCount;
            if (lines.Length < log.Capacity) lines = new RunLog.Line[log.Capacity];
            shownCount = log.CopyLast(lines, out shownAdded);
            shown = log;
            widest = 0;
            for (int i = 0; i < shownCount; i++) widest = Mathf.Max(widest, lines[i].Text.Length);
            // the first lines let go as more came: while the end is not followed, the lines in sight stay in sight
            if (!same || Follow) return;
            long dropped = shownAdded - addedBefore - (shownCount - countBefore);
            if (dropped > 0) scroll.y = Mathf.Max(0f, scroll.y - dropped * LineHeight);
        }

        // The lines in the code's look, as tall as asked, those in sight drawn one by one; the end followed or not.
        private void Body(RunLog log, string empty)
        {
            Snapshot(log);
            float line = LineHeight;
            float height = Mathf.Round(HeightInLines * line) + 2f * Pad + 2f;
            Rect area = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Layout) area = lastArea;
            else lastArea = area;
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(area, PanelStyle.CodeFrame);
                EditorGUI.DrawRect(new Rect(area.x + 1f, area.y + 1f, area.width - 2f, area.height - 2f), PanelStyle.CodeBackground);
            }
            var view = new Rect(area.x + 1f, area.y + 1f, Mathf.Max(0f, area.width - 2f), Mathf.Max(0f, area.height - 2f));
            float contentHeight = shownCount * line + 2f * Pad;
            float contentWidth = (widest + 2) * charWidth + 2f * Pad;
            // where the scroll view's bars go, about as it places them (the sideways one first): what is left of the view for
            // the lines, and so where their end is, within a few points (what follows the end allows a line for it)
            GUIStyle across = GUI.skin.horizontalScrollbar, down = GUI.skin.verticalScrollbar;
            float clipWidth = view.width, clipHeight = view.height;
            bool sideways = false;
            if (contentWidth > clipWidth)
            {
                clipHeight -= across.fixedHeight + across.margin.top;
                sideways = true;
            }
            if (contentHeight > clipHeight)
            {
                clipWidth -= down.fixedWidth + down.margin.left;
                if (!sideways && contentWidth > clipWidth) clipHeight -= across.fixedHeight + across.margin.top;
            }
            float bottom = Mathf.Max(0f, contentHeight - clipHeight);
            bool follow = Follow;
            Event e = Event.current;
            bool layout = e.type == EventType.Layout;
            // the wheel turned up over the lines while the end is followed: no longer followed, the turn taken from the end
            // itself (followed, each drawing puts the lines back at their end, and a small turn, a trackpad's, was undone)
            if (follow && bottom > 0f && e.type == EventType.ScrollWheel && e.delta.y < 0f && view.Contains(e.mousePosition))
            {
                Follow = follow = false;
                scrolledTo = scroll.y = bottom;
            }
            // past the end: the scroll bar stops it at its own
            if (follow) scroll.y = bottom + line;
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0f, 0f, contentWidth, contentHeight));
            if (Event.current.type == EventType.Repaint)
            {
                float width = Mathf.Max(contentWidth, clipWidth) - Pad;
                if (shownCount == 0)
                {
                    drawn.text = empty;
                    drawn.tooltip = string.Empty;
                    GUI.Label(new Rect(Pad, Pad, width, line), drawn, Ink(LogLineKind.Quiet));
                }
                else
                {
                    int first = Mathf.Max(0, Mathf.FloorToInt((scroll.y - Pad) / line));
                    int last = Mathf.Min(shownCount - 1, Mathf.CeilToInt((scroll.y + clipHeight - Pad) / line));
                    for (int i = first; i <= last; i++)
                    {
                        drawn.text = lines[i].Text;
                        drawn.tooltip = lines[i].Whole ?? string.Empty;
                        GUI.Label(new Rect(Pad, Pad + i * line, width, line), drawn, Ink(lines[i].Kind));
                    }
                }
            }
            GUI.EndScrollView();
            // never while the layout is worked out: the row above draws ↓ Follow by it, and the drawing after the layout must
            // find the same controls (a wheel's turn is applied at the layout that follows it)
            if (layout) return;
            // the bar dragged up by a line or more: the end is no longer followed; brought back down to it by the user (the
            // wheel, the bar), it is again
            if (follow && scroll.y < bottom - line) Follow = false;
            else if (!follow && bottom > 0f && scroll.y > scrolledTo + 0.5f && scroll.y >= bottom - 0.75f * line) Follow = true;
            scrolledTo = scroll.y;
        }

        private static readonly int GripHint = "RootViewRunLogGrip".GetHashCode();

        // A grip under the lines: dragged, it shows more lines or fewer (between 6 and 40), kept for the session.
        private void Grip()
        {
            Rect grip = GUILayoutUtility.GetRect(10f, 7f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(grip.center.x - 18f, grip.y + 2f, 36f, 3f), EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.3f) : new Color(0f, 0f, 0f, 0.3f));
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeVertical);
            int id = GUIUtility.GetControlID(GripHint, FocusType.Passive, grip);
            Event e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && grip.Contains(e.mousePosition))
                    {
                        GUIUtility.hotControl = id;
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id)
                    {
                        HeightInLines += e.delta.y / LineHeight;
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0;
                        e.Use();
                    }
                    break;
            }
        }
    }
}
