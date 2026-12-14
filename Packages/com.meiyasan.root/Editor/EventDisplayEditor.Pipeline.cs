using System;
using System.Collections.Generic;
using System.IO;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // The Experiment section's pipeline: the experiment's steps a row each under the three moves (everyday), and the
    // Pipeline block (More), in place of the one command: where the steps run, each step's switch, line and record, the
    // steps of a fired event, Copy all and the script.
    internal sealed partial class EventDisplayEditor
    {
        // the step shown open in the Pipeline block, by its id; null: none
        private static string openStep;
        // the Pipeline block shows the steps of a fired event, not the event file's
        private static bool firedView;
        private static bool stepLogOpen;
        private static Vector2 stepLineScroll, stepRunsScroll;
        // the last run looked at: one that failed opens its step on its log, once
        private static PipelineRunner.Chain seenLast;
        // Set up as it is being typed: kept for the user once the field is left
        private static string setUpTyped;
        private static bool focusRunIn;

        private const string RunInControl = "RootView.Pipeline.RunIn", SetUpControl = "RootView.Pipeline.SetUp";
        private const float UsedByWidth = 120f;

        private const string PipelineSaid = "The experiment's steps, in order: each a line of its own, run one after another (each the next once the one before ended well), in your login shell or through Run in. Each step's record and log are kept beside the files it makes.";
        private const string RunInSaid = "Each step's line runs in this. Kept for you on this computer, never in a setup. RootView never starts a container by itself: one runs only when you choose this line.";
        private const string SetUpSaid = "Lines run before each step's line, in the same shell: under set -e, the step's own line under set +e. Kept for you on this computer, never in a setup. Empty: the lines RootView finds its tools after (\"toolsSetUp\" in UserSettings/RootView.json), if any.";
        private const string UsedBySaid = "The steps whose lines use the variable, and the step that makes it.";

        // ---- the plans ---------------------------------------------------------------------------------

        // The event file's plan is kept while the display's settings stay as they are (EventDisplay.PlanFor), and worked out
        // again as soon as a run of steps starts, goes on to its next step or ends (each writes a step's record, which the
        // plan reads), a reconstruction is asked for, or a file the windows look at is found otherwise than before (come,
        // gone, written again: FileLooks) — not every second, which cost a plan (1.2 ms, 0.5 MB) a second for each display.
        [InitializeOnLoadMethod]
        private static void PlanWithTheRuns()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EventDisplay.PlansStamp = PlansStamp;
        }

        /// <summary>What has the event file's plan worked out again besides the display's settings (<see cref="EventDisplay.PlansStamp"/>).</summary>
        internal static long PlansStamp()
        {
            PipelineRunner.Chain running = PipelineRunner.Current;
            unchecked
            {
                long stamp = 17;
                stamp = stamp * 31 + (running == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(running));
                stamp = stamp * 31 + (running?.At ?? -1);
                stamp = stamp * 31 + (PipelineRunner.Last == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(PipelineRunner.Last));
                stamp = stamp * 31 + EventDisplayRun.Runs;
                stamp = stamp * 31 + FileLooks.Changes;
                return stamp;
            }
        }

        // The event file's plan of a display with steps; null for a display without (or, with why, when it cannot be made).
        private static Pipeline PlanOf(EventDisplay display, out string problem)
        {
            problem = null;
            if (display == null || display.Steps == null) return null;
            try
            {
                return display.PlanFor();
            }
            catch (InvalidOperationException e)
            {
                problem = e.Message;
                return null;
            }
        }

        // The plan of a fired event's run (null: an example's); null, with why, when it cannot be made.
        private static Pipeline FiredPlanOf(EventDisplay display, Physics.Event one, out string problem)
        {
            problem = null;
            try
            {
                return EventDisplayRun.FiredPlan(display, one);
            }
            catch (InvalidOperationException e)
            {
                problem = e.Message;
                return null;
            }
        }

        // The event the Player shows; null: none.
        private static Physics.Event ShownEvent()
        {
            IReadOnlyList<Physics.Event> events = Physics.EventPlayer.Events;
            int at = Physics.EventPlayer.Index;
            return at >= 0 && at < events.Count ? events[at] : null;
        }

        // ---- how a step stands -------------------------------------------------------------------------

        // How a step stands: running when the runner runs it; else as its plan says (for a plan made before records were read,
        // from its switch, its line and where it runs).
        private static StepState StateOf(PlannedStep step)
        {
            if (PipelineRunner.IsRunning(step)) return StepState.Running;
            try
            {
                return step.State;
            }
            catch (NotImplementedException)
            {
                if (!step.On) return string.IsNullOrWhiteSpace(step.Template) ? StepState.NoLine : StepState.Off;
                return step.Here ? StepState.Idle : StepState.Elsewhere;
            }
        }

        // How a step stands, in words: "Running · 0:41" while it runs, "Not run: Merge failed." after a run that stopped
        // before it, else as its plan says.
        private static string StateSaidOf(PlannedStep step, StepState state)
        {
            if (state == StepState.Running && PipelineRunner.IsRunning(step)) return "Running · " + PipelineRunner.Clock(PipelineRunner.StepRunningFor);
            string notRun = PipelineRunner.NotRunSaid(step);
            if (notRun != null) return notRun;
            try
            {
                return step.StateSaid ?? string.Empty;
            }
            catch (NotImplementedException)
            {
                switch (state)
                {
                    case StepState.NoLine: return "No line yet.";
                    case StepState.Off:
                    case StepState.Elsewhere: return step.Off ?? "Off.";
                    default: return "Not run yet.";
                }
            }
        }

        // What changed since a step's last run; null: nothing, or not known.
        private static string ChangedSinceOf(PlannedStep step)
        {
            try
            {
                return step.ChangedSince;
            }
            catch (NotImplementedException)
            {
                return null;
            }
        }

        // The record of a step's last run; null: none, or not read.
        private static StepRecord RecordOf(PlannedStep step)
        {
            try
            {
                return step.Record;
            }
            catch (Exception e) when (e is NotImplementedException || e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        // The mark of a step: a step run elsewhere is marked so while it has no line yet.
        private static StepState MarkOf(PlannedStep step, StepState state) =>
            state == StepState.NoLine && step.Step.Place == StepPlace.Elsewhere ? StepState.Elsewhere : state;

        // What a step's row says it runs: its program; for a step run elsewhere without one, where it runs.
        private static string ProgramSaid(PlannedStep step) =>
            step.Step.Program ?? (step.Step.Place == StepPlace.Elsewhere ? step.Step.Elsewhere ?? "elsewhere" : string.Empty);

        // What a step's row says of it after how it stands: the user's command, what it replaces; a step run elsewhere, its
        // file chosen or not ("Segmented not chosen").
        private static string RowSaid(EventDisplay display, PlannedStep step, string said)
        {
            if (step.Step.Id == Pipeline.CommandId && display.Steps != null)
            {
                string replaced = ReplacedSaid(display);
                if (replaced.Length > 0) said = "In place of " + replaced + " · " + said;
            }
            if (step.Step.Place != StepPlace.Elsewhere) return said;
            string variable = step.Step.Writes.First;
            if (variable == null) return said;
            foreach (EventDisplay.InputFile input in display.Inputs())
                if (string.Equals(input.Is.Placeholder, variable, StringComparison.OrdinalIgnoreCase))
                    return said.TrimEnd('.') + (input.Set ? $" · {input.Is.Label}: {Path.GetFileName(input.Full)}" : $" · {input.Is.Label} not chosen");
            return said;
        }

        // The experiment's steps the user's whole command takes the place of: "Merge and Reconstruct".
        private static string ReplacedSaid(EventDisplay display)
        {
            var titles = new List<string>();
            IReadOnlyList<PipelineStep> declared = display.Steps;
            if (declared != null)
                foreach (PipelineStep one in declared)
                    if (one != null && one.InCommand) titles.Add(one.Title);
            return And(titles);
        }

        // "A", "A and B", "A, B and C".
        private static string And(IReadOnlyList<string> words)
        {
            if (words.Count == 0) return string.Empty;
            if (words.Count == 1) return words[0];
            var head = new List<string>();
            for (int i = 0; i < words.Count - 1; i++) head.Add(words[i]);
            return string.Join(", ", head) + " and " + words[words.Count - 1];
        }

        // A step's row's tooltip: what it does, how it stands, what is said of it (a file outside the project, a relative
        // path: shown under it once open), and its line as it runs (or what its line must do).
        private static string RowTip(Pipeline plan, PlannedStep step, string said)
        {
            var tip = new List<string>();
            if (!string.IsNullOrEmpty(step.Step.Does)) tip.Add(step.Step.Does);
            if (!string.IsNullOrEmpty(said)) tip.Add(said);
            if (!string.IsNullOrWhiteSpace(step.Warning)) tip.Add(step.Warning.Trim());
            string runs = step.Command?.Line != null ? PipelineRunner.AsItRuns(plan, step, out _) : null;
            if (!string.IsNullOrEmpty(runs)) tip.Add(runs);
            else if (string.IsNullOrWhiteSpace(step.Template) && !string.IsNullOrEmpty(step.Step.LineHint)) tip.Add(step.Step.LineHint);
            return string.Join("\n\n", tip);
        }

        // ---- everyday: the steps under the moves -------------------------------------------------------

        /// <summary>
        /// The experiment's steps under the three moves, a row each: its mark (✓ done, ✗ failed, … running, – off or not run,
        /// · idle, → elsewhere), its number, title and program, how it stands, and ▸ to run it alone (■ to stop it), or Read on a
        /// step run elsewhere; then what Read result reads, and the programs your login shell did not find. A title pressed opens
        /// its step in the Pipeline block (in the Viewer, its section expanded). Nothing for a display without steps.
        /// </summary>
        internal static void DrawStepList(EventDisplay display)
        {
            Pipeline plan = PlanOf(display, out _);
            if (plan != null && plan.Steps.Count > 0) DrawStepList(display, plan);
        }

        private static void DrawStepList(EventDisplay display, Pipeline plan)
        {
            EditorGUILayout.Space(2);
            // where a step opens: the Pipeline block, drawn here too (the Inspector, the Viewer's Experiment expanded) or not
            bool blockShown = RootViewWindow.More || RootViewWindow.ExpandedNow;
            foreach (PlannedStep step in plan.Steps)
            {
                StepState state = StateOf(step);
                string said = RowSaid(display, step, StateSaidOf(step, state));
                string tip = RowTip(plan, step, said);
                bool notRun = PipelineRunner.NotRunSaid(step) != null;
                bool open = blockShown && !firedView && openStep == step.Step.Id;
                string press = !blockShown ? $"Press its title for its files, line and log ({PipelineRunner.PipelineWhere})."
                    : open ? "Press its title to close it in the Pipeline block."
                    : "Press its title for its files, line and log, in the Pipeline block.";
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.StepMarkCell(MarkOf(step, state), tip, notRun);
                    if (StepRow(step.Number, step.Step.Title, open, ProgramSaid(step), said, notRun ? PanelStyle.Grey : PanelStyle.StepColour(state), string.IsNullOrEmpty(tip) ? press : tip + "\n\n" + press))
                        OpenFromList(step.Step.Id, open, blockShown);
                    StepButtons(display, step, false);
                }
            }
            // what Read result reads once the steps are done
            bool reads = false;
            foreach (PlannedStep step in plan.Running)
                if (step.Writes.ContainsKey("output")) reads = true;
            string output = plan.Value("output");
            if (reads && output.Length > 0)
                using (new EditorGUILayout.HorizontalScope())
                {
                    string tip = "What Read result reads once the steps are done: " + output;
                    PanelStyle.StepMarkCell(StepState.Idle, tip);
                    Color was = GUI.contentColor;
                    GUI.contentColor = PanelStyle.Grey;
                    PanelStyle.ElidedValue(new GUIContent("then Read result: " + Path.GetFileName(output), tip));
                    GUI.contentColor = was;
                }
            NotFoundNotes(plan);
        }

        private static GUIStyle stepTitle;

        // A step's row after its mark or its switch, in the columns of PanelStyle.StepRow (its number and title, "▾" before it
        // while open; its program in grey), how it stands cut at its end with "…" and whole in the tooltip: a note says what
        // it is first ("No Generation file chosen…"), and cut in its middle it said neither what nor why. True when the title
        // is pressed.
        private static bool StepRow(int number, string title, bool open, string program, string said, Color colour, string tooltip)
        {
            if (stepTitle == null) stepTitle = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, fixedHeight = 18f, padding = new RectOffset(2, 2, 1, 1) };
            string head = (open ? "▾ " : string.Empty) + number + " " + title;
            bool pressed = GUILayout.Button(new GUIContent(PanelStyle.Elided(head, stepTitle, PanelStyle.StepTitleWidth - 4f), tooltip ?? string.Empty), stepTitle, GUILayout.Width(PanelStyle.StepTitleWidth));
            EditorGUIUtility.AddCursorRect(GUILayoutUtility.GetLastRect(), MouseCursor.Link);
            Color was = GUI.contentColor;
            GUI.contentColor = PanelStyle.Grey;
            program = program ?? string.Empty;
            GUILayout.Label(new GUIContent(PanelStyle.Elided(program, PanelStyle.Value, PanelStyle.StepProgramWidth - 4f), program), PanelStyle.Value, GUILayout.Width(PanelStyle.StepProgramWidth));
            GUI.contentColor = colour;
            Rect at = GUILayoutUtility.GetRect(GUIContent.none, PanelStyle.Value, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Layout)
            {
                string text = said ?? string.Empty;
                GUI.Label(at, new GUIContent(PanelStyle.CutAtEnd(text, PanelStyle.Value, at.width), string.IsNullOrEmpty(tooltip) ? text : tooltip), PanelStyle.Value);
            }
            GUI.contentColor = was;
            return pressed;
        }

        // With no Run in, one note for the programs of the steps that run here that your login shell did not find (as the tools
        // were last looked for: nothing is looked for while drawing, and nothing is kept from running on its word), saying
        // where Run in is; what each is for in its tooltip.
        private static void NotFoundNotes(Pipeline plan)
        {
            if (plan.RunIn.Length > 0) return;
            var missing = new List<string>();
            var purposes = new List<string>();
            foreach (PlannedStep step in plan.Running)
            {
                string program = step.Step.Program;
                if (string.IsNullOrEmpty(program) || missing.Contains(program)) continue;
                Tool tool = Toolchain.Peek(program);
                if (tool == null || tool.Found) continue;
                missing.Add(program);
                if (!string.IsNullOrWhiteSpace(tool.Purpose)) purposes.Add(program + ": " + tool.Purpose.Trim());
            }
            if (missing.Count == 0) return;
            PanelStyle.Note($"{And(missing)}: not found by your login shell. Set Run in ({PipelineRunner.PipelineWhere}), or run the lines where {(missing.Count == 1 ? "it is" : "they are")}.",
                string.Join("\n", purposes));
        }

        // A step's title pressed: it is shown open in the Pipeline block (More), or closed.
        private static void Open(string id)
        {
            openStep = openStep == id ? null : id;
            stepLogOpen = false;
            GUI.FocusControl(null);
            GUIUtility.ExitGUI(); // what follows the row is drawn anew
        }

        // A step's title pressed in the everyday rows, the event file's steps: shown open in the Pipeline block, with the event
        // file's steps, or closed there. Where the block is not drawn (the Viewer's everyday rows), shown open there, its
        // section expanded.
        private static void OpenFromList(string id, bool open, bool blockShown)
        {
            if (blockShown && open) openStep = null;
            else
            {
                openStep = id;
                firedView = false;
                if (!blockShown) RootWindow.Open(RootWindow.Section.Experiment, expand: true);
            }
            stepLogOpen = false;
            GUI.FocusControl(null);
            GUIUtility.ExitGUI(); // what follows the row is drawn anew
        }

        // A step's buttons at the end of its row: ■ while it runs; ▸ to run it alone (greyed, its tooltip says why); Read on a
        // step run elsewhere, and beside ▸ on one run here that makes a reconstruction of its own (not {output}, which a run
        // reads itself); in the Pipeline block, Write line on a step without one.
        private static void StepButtons(EventDisplay display, PlannedStep step, bool block)
        {
            string id = step.Step.Id;
            if (PipelineRunner.IsRunning(step))
            {
                if (PanelStyle.IconButton(null, "■", $"Stops {step.Step.Title}: the steps after it are not run, and the events shown stay as they are."))
                {
                    EventDisplayRun.Stop();
                    GUIUtility.ExitGUI();
                }
                return;
            }
            if (block && string.IsNullOrWhiteSpace(step.Template) && id != Pipeline.CommandId)
            {
                if (PanelStyle.RowButton("Write line", step.Step.LineHint ?? $"{step.Step.Title} has no line yet: write it."))
                {
                    openStep = id;
                    GUI.FocusControl(null);
                    GUIUtility.ExitGUI();
                }
                return;
            }
            if (step.Step.Place == StepPlace.Elsewhere)
            {
                ReadButton(display, step);
                return;
            }
            string why = EventDisplayRun.CannotRunStep(display, step, true);
            using (new EditorGUI.DisabledScope(why != null))
                if (PanelStyle.IconButton(null, "▸", why ?? $"Runs {step.Step.Title} alone, in your login shell or through Run in; what it reads must be there."))
                {
                    TopLine.Clear();
                    EventDisplayRun.RunStep(display, id);
                    GUIUtility.ExitGUI();
                }
            if (EventDisplayRun.MakesItsOwnReading(step)) ReadButton(display, step);
        }

        // Read: the file the step writes, chosen among the display's files or made (greyed, its tooltip says why).
        private static void ReadButton(EventDisplay display, PlannedStep step)
        {
            string cannot = EventDisplayRun.CannotReadStepFile(display, step);
            using (new EditorGUI.DisabledScope(cannot != null))
                if (PanelStyle.RowButton("Read", cannot ?? $"Reads what {step.Step.Title} wrote: the {step.Step.Writes.First} file chosen, else the one made."))
                {
                    TopLine.Clear();
                    EventDisplayRun.ReadStepFile(display, step);
                    GUIUtility.ExitGUI();
                }
        }

        // ---- More: the Pipeline block ------------------------------------------------------------------

        /// <summary>
        /// The Pipeline block (More), in place of the command: for a display with steps, a bar (Copy all, Write script…), For
        /// (the event file's steps, or a fired event's), where the steps run (Run in, Set up), then each step a row: its switch,
        /// how it stands, its buttons and ⋯; the one open with its files, its line (the experiment's, or yours, kept with the
        /// setup), the line as it runs, its record and its log. For a display without steps: its command, as before.
        /// </summary>
        internal static void DrawPipeline(EventDisplay display, SerializedObject serialized, string output)
        {
            if (display.Steps == null)
            {
                DrawCommandBox(display, serialized, output);
                return;
            }
            OpenTheFailedStep(display);
            Physics.Event shown = ShownEvent();
            Physics.Event fired = shown != null && FireRun.OfTheGun(shown) ? shown : null;
            string problem;
            Pipeline plan = firedView ? FiredPlanOf(display, fired, out problem) : PlanOf(display, out problem);

            EditorGUILayout.Space(4);
            DrawPipelineBar(display, plan, firedView ? fired : null);
            DrawFor();
            DrawRunIn(display);
            if (plan == null)
            {
                PanelStyle.Warning(problem);
                return;
            }
            if (firedView)
            {
                // what the experiment's events are simulated with (EventDisplay.SimulatedWith): RootView's Geant4 here by default
                EventSimulator with = display.SimulatedWith;
                if (display.Simulator == null)
                    PanelStyle.Note(with == null || with.RunsHere
                        ? $"Simulated with {(with ?? Geant4Simulator.Default).Name}, here: {EventDisplayRun.EventReconstructWhere} then reconstructs an event from the simulation made here."
                        : $"{with.Name}'s step is switched off or has no line: {EventDisplayRun.EventReconstructWhere} then reconstructs an event from the simulation made here ({Geant4Simulator.Default.Name}).",
                        (with ?? Geant4Simulator.Default).Does);
                else if (fired != null) PanelStyle.Note($"The steps of {EventDisplayRun.Named(fired)}: an event's steps run from {EventDisplayRun.EventReconstructWhere}.");
                else PanelStyle.Note($"An example ({EventDisplayRun.ExampleName}): the event shown was not fired. An event's steps run from {EventDisplayRun.EventReconstructWhere}.");
            }
            EditorGUILayout.Space(2);
            foreach (PlannedStep step in plan.Steps) DrawStep(display, serialized, plan, step, firedView);
            if (plan.Steps.Count == 0) PanelStyle.Warning(plan.Cannot);
            if (firedView && fired != null) ReadBackButton(display, fired);
        }

        // After a run of steps that failed, its step shown open on its log, once (in the view of the run it was): a run of this
        // display's, its event file's steps (the same records) or a fired event's (in the fired events' folder), never another's
        // (a test's, say).
        private static void OpenTheFailedStep(EventDisplay display)
        {
            PipelineRunner.Chain last = PipelineRunner.Last;
            if (ReferenceEquals(last, seenLast)) return;
            seenLast = last;
            if (last == null || !last.Failed || last.Stopped || last.OfACommand || last.Plan == null) return;
            PlannedStep failed = last.StepAt(last.At);
            if (failed == null) return;
            bool ofTheFile = last.IsOf(PlanOf(display, out _));
            bool ofAFired = !ofTheFile && SameFolder(last.Plan.Folder, EventDisplayRun.FiredFolder);
            if (!ofTheFile && !ofAFired) return;
            openStep = failed.Step.Id;
            stepLogOpen = true;
            firedView = ofAFired;
        }

        private static bool SameFolder(string a, string b)
        {
            try
            {
                return string.Equals(Path.GetFullPath(a ?? string.Empty).TrimEnd('/', '\\'), Path.GetFullPath(b ?? string.Empty).TrimEnd('/', '\\'), StringComparison.Ordinal);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return false;
            }
        }

        // The block's bar: its name, Copy all and Write script… (● Write script when the script beside the setup is no longer
        // what would be written).
        private static void DrawPipelineBar(EventDisplay display, Pipeline plan, Physics.Event fired)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Pipeline", PipelineSaid), GUILayout.Width(PanelStyle.NameWidth));
                GUILayout.FlexibleSpace();
                string copyTip = firedView
                    ? "Copies the lines of the event's steps, joined, for a terminal where the programs are (its generation is written first, if it is not there yet); then Read back takes what they wrote into its row."
                    : "Copies the lines of the steps that run here, joined, for a terminal where the programs are; then Read result reads what they write.";
                if (GUILayout.Button(new GUIContent("Copy all", copyTip), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    CopyAll(plan, fired);
                    GUIUtility.ExitGUI();
                }
                string setup = EventDisplaySetup.Chosen;
                string file = string.IsNullOrEmpty(setup) ? null : EventDisplayRun.ScriptFile(setup);
                string title = string.IsNullOrEmpty(setup) ? display.Experiment + "'s pipeline" : $"the setup \"{setup}\"";
                bool stale = file != null && EventDisplayRun.ScriptStale(display, file, title);
                string scriptTip = stale ? $"{Path.GetFileName(file)} is no longer what would be written: write it again. It is never written on its own."
                    : file != null ? $"Writes {Path.GetFileName(file)} beside the setup: the steps, their lines, the variables and the records as a bash script, to run where the programs are (a cluster, say)."
                    : "Writes the steps as a bash script where you say: their lines, the variables and the records, to run where the programs are (a cluster, say).";
                if (GUILayout.Button(new GUIContent(stale ? "● Write script" : "Write script…", scriptTip), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    if (file == null)
                    {
                        string folder = EventDisplaySetup.Folder;
                        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) folder = Toolchain.ProjectDirectory;
                        file = EditorUtility.SaveFilePanel("Write script", folder, PipelineScript.FileName(display.Experiment), "sh");
                    }
                    if (!string.IsNullOrEmpty(file))
                    {
                        TopLine.Clear();
                        bool written = EventDisplayRun.WriteScript(display, file, title);
                        EditorWindow.focusedWindow?.ShowNotification(new GUIContent(written ? "Script written" : "The script was not written"), 1.5);
                    }
                    GUIUtility.ExitGUI();
                }
            }
        }

        // Copy all: the lines of the steps the plan runs here, joined; for a fired event, its generation written first when it
        // is not there yet.
        private static void CopyAll(Pipeline plan, Physics.Event fired)
        {
            EventDisplayCommand all = plan?.Command();
            if (all?.Line == null)
            {
                EditorWindow.focusedWindow?.ShowNotification(new GUIContent("Nothing to copy: " + (all?.Problem ?? "no step runs here.")), 2.0);
                return;
            }
            if (fired != null && !File.Exists(EventDisplayRun.GenerationOf(EventDisplayRun.FiredName(fired))) && EventDisplayRun.WriteGeneration(fired, out string problem) == null)
            {
                EditorWindow.focusedWindow?.ShowNotification(new GUIContent(problem), 2.0);
                return;
            }
            EditorGUIUtility.systemCopyBuffer = all.Line;
            EditorWindow.focusedWindow?.ShowNotification(new GUIContent("Lines copied"), 1.0);
        }

        // For: the event file's steps (what Reconstruct runs), or a fired event's (what Reconstruct in the Viewer's Events runs).
        private static void DrawFor()
        {
            PanelStyle.Pills(new GUIContent("For", $"Whose steps are shown: the event file's, which Reconstruct runs, or those of an event fired with Fire, which {EventDisplayRun.EventReconstructWhere} runs."), new[]
            {
                PanelStyle.Pill.Switch("Event file", "The steps of the event file: what Reconstruct runs.", !firedView, () =>
                {
                    firedView = false;
                    GUIUtility.ExitGUI();
                }),
                PanelStyle.Pill.Switch("Fired event", "The steps of an event fired with Fire (the one shown, if it was fired): the simulation first, from the event's generation; here only.", firedView, () =>
                {
                    firedView = true;
                    GUIUtility.ExitGUI();
                }),
            });
        }

        /// <summary>
        /// Where the experiment's steps run on this computer: Run in, a line around each step's line ({line} where it goes;
        /// empty: your login shell), and Set up, lines run before each step's line in the same shell; both kept for you, never
        /// in a setup, and saved when the field is left. Run in's ▾ offers your login shell, the experiment's suggestions and
        /// your own; a suggestion chosen is named under them, what more it says in the tooltip. Greyed while a step runs.
        /// </summary>
        internal static void DrawRunIn(EventDisplay display)
        {
            string experiment = display.Experiment;
            (string RunIn, string SetUp) saved = PipelineRunner.UsersRunner(experiment);
            string runIn = saved.RunIn ?? string.Empty, setUp = saved.SetUp ?? string.Empty;
            bool busy = EventDisplayRun.Running;
            using (new EditorGUI.DisabledScope(busy))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("Run in", busy ? "A step is running." : RunInSaid), GUILayout.Width(PanelStyle.NameWidth));
                    GUI.SetNextControlName(RunInControl);
                    string typed = EditorGUILayout.DelayedTextField(runIn, PanelStyle.CodeField, GUILayout.MinWidth(0));
                    Placeholder(GUILayoutUtility.GetLastRect(), runIn, RunInControl, $"Your login shell ({PipelineRunner.ShellName}): nothing around the lines");
                    if (focusRunIn)
                    {
                        focusRunIn = false;
                        EditorGUI.FocusTextInControl(RunInControl);
                    }
                    if (GUILayout.Button(new GUIContent("▾", busy ? "A step is running." : "Choose what runs the steps: your login shell, a line the experiment suggests, or one of your own."), EditorStyles.miniButton, GUILayout.Width(PanelStyle.IconWidth)))
                        RunInMenu(display, runIn);
                    if (typed != runIn && !busy) Keep(display, typed.Trim(), setUp);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("Set up", busy ? "A step is running." : SetUpSaid), GUILayout.Width(PanelStyle.NameWidth));
                    GUI.SetNextControlName(SetUpControl);
                    string shown = setUpTyped ?? setUp;
                    string typed = EditorGUILayout.TextArea(shown, PanelStyle.CodeField, GUILayout.MinWidth(0));
                    string tools = PipelineRunner.ToolsSetUp(experiment);
                    Placeholder(GUILayoutUtility.GetLastRect(), shown, SetUpControl,
                        tools.Length > 0 ? "None: toolsSetUp's, " + tools.Replace("\n", "; ") : "None: lines to run before each step's line");
                    // kept once the field is left, never on each key
                    if (GUI.GetNameOfFocusedControl() == SetUpControl)
                    {
                        if (typed != shown || setUpTyped != null) setUpTyped = typed;
                    }
                    else if (setUpTyped != null)
                    {
                        string done = setUpTyped;
                        setUpTyped = null;
                        if (done != setUp && !busy) Keep(display, runIn, done);
                    }
                    PanelStyle.IconSpace();
                }
            }
            if (runIn.Length > 0 && !CommandTemplate.Used(runIn).Exists(one => string.Equals(one, Pipeline.LineName, StringComparison.OrdinalIgnoreCase)))
                PanelStyle.Warning("Run in needs {line}: where each step's line goes.");
            // the suggestion chosen, by its name in a line; what more it says, in its tooltip
            foreach (RunnerSuggestion one in display.SuggestedRunners ?? Array.Empty<RunnerSuggestion>())
                if (one != null && !string.IsNullOrWhiteSpace(one.RunIn) && SameLine(one.RunIn, runIn) && !string.IsNullOrEmpty(one.Note))
                {
                    if (string.IsNullOrWhiteSpace(one.Name)) PanelStyle.Note(one.Note);
                    else PanelStyle.Note(one.Name.Trim(), one.Note);
                }
        }

        private static GUIStyle placeholder;

        // What an empty field stands for, in grey, while it is not being written in.
        private static void Placeholder(Rect field, string value, string control, string text)
        {
            if (!string.IsNullOrEmpty(value) || Event.current.type != EventType.Repaint || GUI.GetNameOfFocusedControl() == control) return;
            if (placeholder == null)
            {
                placeholder = new GUIStyle(PanelStyle.CodeField) { clipping = TextClipping.Clip };
                placeholder.normal.background = null;
                placeholder.normal.scaledBackgrounds = new Texture2D[0];
                placeholder.normal.textColor = PanelStyle.Grey;
            }
            placeholder.Draw(field, new GUIContent(text), false, false, false, false);
        }

        // Run in's menu: your login shell, the experiment's suggestions (each with its Run in and Set up), your own.
        private static void RunInMenu(EventDisplay display, string runIn)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent($"Your login shell ({PipelineRunner.ShellName}): nothing around the lines"), runIn.Length == 0, () => Keep(display, string.Empty, string.Empty));
            foreach (RunnerSuggestion one in display.SuggestedRunners ?? Array.Empty<RunnerSuggestion>())
            {
                if (one == null || string.IsNullOrWhiteSpace(one.RunIn)) continue;
                RunnerSuggestion chosen = one;
                // a slash would open a submenu
                string name = (string.IsNullOrWhiteSpace(one.Name) ? one.RunIn : one.Name).Replace('/', '∕');
                menu.AddItem(new GUIContent(name), SameLine(one.RunIn, runIn), () => Keep(display, chosen.RunIn.Trim(), chosen.SetUp ?? string.Empty));
            }
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Your own…"), false, () =>
            {
                focusRunIn = true;
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            });
            menu.ShowAsContext();
        }

        // Run in and Set up kept for the user on this computer, for this experiment; the plans worked out again with them.
        private static void Keep(EventDisplay display, string runIn, string setUp)
        {
            if (display == null || EventDisplayRun.Running) return;
            PipelineRunner.SetRunner(display.Experiment, runIn, setUp);
            setUpTyped = null;
            display.ForgetPlan();
            GUI.FocusControl(null);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        // Two lines alike but for the spaces about them and between their words.
        private static bool SameLine(string a, string b) => CommandTemplate.SameWords((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim());

        // One step of the block: its switch (its mark while it runs), number, title, program, how it stands and its buttons
        // (none in a fired event's view, whose steps the Viewer's Events run), ⋯; open, what is shown of it under its row.
        private static void DrawStep(EventDisplay display, SerializedObject serialized, Pipeline plan, PlannedStep step, bool fired)
        {
            string id = step.Step.Id;
            bool open = openStep == id;
            StepState state = StateOf(step);
            string said = RowSaid(display, step, StateSaidOf(step, state));
            string tip = RowTip(plan, step, said);
            bool notRun = PipelineRunner.NotRunSaid(step) != null;
            using (new EditorGUILayout.HorizontalScope())
            {
                StepSwitch(display, serialized, step, state, tip);
                if (StepRow(step.Number, step.Step.Title, open, ProgramSaid(step), said, notRun ? PanelStyle.Grey : PanelStyle.StepColour(state), tip))
                    Open(id);
                if (!fired) StepButtons(display, step, true);
                if (id == Pipeline.CommandId && PanelStyle.RowButton("Reset", $"Back to the {display.Experiment}'s steps: your command goes to the clipboard first."))
                    ResetCommand(display, serialized);
                if (PanelStyle.IconButton(null, "⋯", (fired ? string.Empty : "Run from here, ") + "copy its line, reveal what it writes, open its log, forget its run."))
                    StepMenu(display, plan, step, fired);
            }
            if (open) DrawStepOpen(display, serialized, plan, step, state, said, notRun);
        }

        // A step's switch, in the column of the marks: on, off, or greyed with why (a step that cannot be switched, one whose
        // file is not set). While it runs, its mark.
        private static void StepSwitch(EventDisplay display, SerializedObject serialized, PlannedStep step, StepState state, string tip)
        {
            string id = step.Step.Id;
            if (state == StepState.Running)
            {
                PanelStyle.StepMarkCell(state, tip);
                return;
            }
            bool on, enabled;
            string said;
            if (id == Pipeline.CommandId)
            {
                on = true;
                enabled = false;
                said = "Your command runs in place of the experiment's steps it took the place of: Reset gives them back.";
            }
            else if (!step.Step.CanSwitch)
            {
                on = true;
                enabled = false;
                said = "Always on: the pipeline's point.";
            }
            else if (display.IsOff(id))
            {
                on = false;
                enabled = true;
                said = "Switched off: press to switch it on again.";
            }
            else if (!step.On && !string.IsNullOrWhiteSpace(step.Template))
            {
                on = false;
                enabled = false;
                said = step.Off ?? step.Step.OffWhy ?? "Off.";
            }
            else
            {
                on = true;
                enabled = true;
                said = "On: press to switch it off. Kept with the setup.";
            }
            using (new EditorGUI.DisabledScope(!enabled))
            {
                bool now = GUILayout.Toggle(on, new GUIContent(string.Empty, said), GUILayout.Width(PanelStyle.StepMarkWidth));
                if (now == on || !enabled) return;
            }
            serialized.ApplyModifiedProperties();
            Undo.RecordObject(display, on ? "Switch a step off" : "Switch a step on");
            display.KeepStep(id, on, KeptLine(display, id));
            EditorUtility.SetDirty(display);
            serialized.Update();
            GUIUtility.ExitGUI();
        }

        // The line the user keeps for a step; empty: none (the experiment's own).
        private static string KeptLine(EventDisplay display, string id)
        {
            foreach (StepKept kept in display.StepsKept)
                if (kept != null && kept.Id == id && !string.IsNullOrWhiteSpace(kept.Line)) return kept.Line;
            return string.Empty;
        }

        // The user's whole command given up: it goes to the clipboard, and the experiment's steps are back.
        private static void ResetCommand(EventDisplay display, SerializedObject serialized)
        {
            EditorGUIUtility.systemCopyBuffer = display.Command;
            SerializedProperty kept = serialized.FindProperty(EventDisplay.CommandField);
            if (kept != null)
            {
                kept.stringValue = string.Empty;
                serialized.ApplyModifiedProperties();
            }
            display.ForgetPlan();
            if (openStep == Pipeline.CommandId) openStep = null;
            EditorWindow.focusedWindow?.ShowNotification(new GUIContent("Your command copied"), 1.0);
            GUI.FocusControl(null);
            GUIUtility.ExitGUI();
        }

        // A step's ⋯: Run from here, Copy the line, Copy as it runs, Reveal what it writes, Open its log, Forget its run.
        private static void StepMenu(EventDisplay display, Pipeline plan, PlannedStep step, bool fired)
        {
            var menu = new GenericMenu();
            string id = step.Step.Id;
            if (!fired)
            {
                string cannot = EventDisplayRun.CannotRunStep(display, step, false);
                if (cannot == null)
                    menu.AddItem(new GUIContent("Run from here"), false, () =>
                    {
                        TopLine.Clear();
                        EventDisplayRun.RunFrom(display, id);
                    });
                else menu.AddDisabledItem(new GUIContent(MenuText("Run from here: " + cannot))); // a menu item has no tooltip: why, in its text
                menu.AddSeparator(string.Empty);
            }
            string line = step.Command?.Line;
            Item(menu, "Copy the line", line != null, () => Copied(line, "Line copied"));
            string runs = line != null ? PipelineRunner.AsItRuns(plan, step, out _) : null;
            Item(menu, "Copy as it runs", runs != null, () => Copied(runs, "Copied as it runs"));
            string written = null;
            foreach (string path in step.Writes.Values)
                if (written == null && !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path))) written = path;
            // greyed with why while nothing it writes is there (a step that is off names the file it would make)
            Item(menu, written != null ? "Reveal what it writes" : step.Writes.Count == 0 ? "Reveal what it writes: no file" : "Reveal what it writes: not made yet",
                written != null, () => EditorUtility.RevealInFinder(written));
            string log = step.LogFile;
            Item(menu, "Open its log", !string.IsNullOrEmpty(log) && File.Exists(log), () => EditorUtility.OpenWithDefaultApp(log));
            string record = step.RecordFile;
            Item(menu, "Forget its run", !string.IsNullOrEmpty(record) && File.Exists(record) && !PipelineRunner.IsRunning(step), () => Forget(display, step));
            menu.ShowAsContext();
        }

        // A menu item's text from a sentence: one line, no slash (it would open a submenu), cut at a menu's width.
        private static string MenuText(string text)
        {
            const int Most = 110;
            string line = (text ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ').Replace('/', '∕').Trim();
            return line.Length <= Most ? line : line.Substring(0, Most - 1).TrimEnd() + "…";
        }

        private static void Item(GenericMenu menu, string text, bool enabled, GenericMenu.MenuFunction pressed)
        {
            if (enabled) menu.AddItem(new GUIContent(text), false, pressed);
            else menu.AddDisabledItem(new GUIContent(text));
        }

        private static void Copied(string text, string said)
        {
            EditorGUIUtility.systemCopyBuffer = text;
            EditorWindow.focusedWindow?.ShowNotification(new GUIContent(said), 1.0);
        }

        // Forget its run: its record deleted (its log stays), so it says it was not run.
        private static void Forget(EventDisplay display, PlannedStep step)
        {
            try
            {
                if (!string.IsNullOrEmpty(step.RecordFile) && File.Exists(step.RecordFile)) File.Delete(step.RecordFile);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                EditorWindow.focusedWindow?.ShowNotification(new GUIContent("Its record could not be deleted: " + e.Message), 2.0);
            }
            step.ForgetRecord();
            display?.ForgetPlan();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        // What is shown of the open step: whose line (Reset), what it does, the files it reads and writes, its line to write,
        // the line as it runs, how its last run went with its log, and what is said of it.
        private static void DrawStepOpen(EventDisplay display, SerializedObject serialized, Pipeline plan, PlannedStep step, StepState state, string said, bool notRun)
        {
            string id = step.Step.Id;
            bool command = id == Pipeline.CommandId;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(PanelStyle.StepMarkWidth + 4f);
                using (new EditorGUILayout.VerticalScope())
                {
                    string kept = command ? display.Command : KeptLine(display, id);
                    bool yours = command || kept.Length > 0;
                    bool canReset = command || !display.StepIsDefault(id);
                    string own = display.Experiment + "'s own";
                    if (PanelStyle.ButtonRow(
                            new GUIContent(step.Step.Title, step.Step.Does ?? string.Empty),
                            new GUIContent(yours ? "Yours" : own, yours ? $"You changed its line: it no longer follows the settings. Reset brings back the {own}." : $"The {own}: it follows the settings until you change it."),
                            "Reset", canReset ? (command ? $"Back to the {display.Experiment}'s steps: your command goes to the clipboard first." : $"Back to the {own} line and switch, which follow the settings.") : $"The {own}: it follows the settings.", canReset))
                    {
                        if (command) ResetCommand(display, serialized);
                        serialized.ApplyModifiedProperties();
                        Undo.RecordObject(display, "Reset a step");
                        display.ResetStep(id);
                        EditorUtility.SetDirty(display);
                        serialized.Update();
                        GUI.FocusControl(null); // the field shows the experiment's line, not what was being typed
                        GUIUtility.ExitGUI();
                    }
                    PanelStyle.Note(step.Step.Does);
                    FileRows(plan, "reads", step.Reads, false);
                    FileRows(plan, "writes", step.Writes, true);

                    // its line as written: the experiment's, or yours (kept with the setup)
                    string written = command ? display.Command : kept.Length > 0 ? kept : step.Step.Line ?? string.Empty;
                    EditorGUILayout.Space(2);
                    EditorGUI.BeginChangeCheck();
                    string typed = PanelStyle.CodeArea(written, ref stepLineScroll);
                    if (EditorGUI.EndChangeCheck()) KeepLine(display, serialized, id, typed);
                    if (string.IsNullOrWhiteSpace(written) && !string.IsNullOrEmpty(step.Step.LineHint)) PanelStyle.Note(step.Step.LineHint);

                    // as it runs: filled in, in your login shell or through Run in, in the run's working folder
                    EventDisplayCommand filled = step.Command;
                    if (filled?.Line != null)
                    {
                        string through = plan.RunIn.Length > 0 ? ", through: " + plan.RunIn : string.Empty;
                        PanelStyle.CommandBlock(filled.Line, filled.Filled, new GUIContent("Runs in " + PipelineRunner.ShellName + through, plan.WorkingFolderSaid), ref stepRunsScroll);
                    }
                    else if (!string.IsNullOrEmpty(filled?.Problem)) PanelStyle.Warning(filled.Problem);

                    // how its last run went, and its log
                    StepRecord record = RecordOf(step);
                    string ran = state == StepState.Done && record?.Exit != null ? (said ?? string.Empty).TrimEnd('.') + " · exit " + record.Exit.Value : said;
                    // looked at every second and a half at most (FileLooks): asked at each pass of the window
                    bool hasLog = FileLooks.Of(step.LogFile).IsFile;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        PanelStyle.StepMarkCell(MarkOf(step, state), ran, notRun);
                        PanelStyle.Status(ran, notRun ? PanelStyle.Grey : PanelStyle.StepColour(state), ran, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                        bool shown = stepLogOpen && hasLog;
                        using (new EditorGUI.DisabledScope(!hasLog))
                            if (GUILayout.Toggle(shown, new GUIContent(shown ? "▾ Log" : "▸ Log", hasLog ? "Its log, both streams: " + step.LogFile : "No log yet: one is kept once it runs here."), EditorStyles.miniButton, GUILayout.Width(PanelStyle.ButtonWidth)) != shown)
                            {
                                stepLogOpen = !shown;
                                GUIUtility.ExitGUI();
                            }
                    }
                    if (stepLogOpen && hasLog) DrawStepLog(display, step, state == StepState.Running);
                    if (!string.IsNullOrEmpty(step.Warning)) PanelStyle.Warning(step.Warning);
                    if (step.Here && !string.IsNullOrEmpty(step.Cannot)) PanelStyle.Warning(step.Cannot);
                    string changed = ChangedSinceOf(step);
                    if (!string.IsNullOrEmpty(changed)) PanelStyle.Note(changed);
                    EditorGUILayout.Space(4);
                }
            }
        }

        // A step's line as written, kept: the user's whole command in its field; a step's line through what is kept of it.
        private static void KeepLine(EventDisplay display, SerializedObject serialized, string id, string typed)
        {
            if (id == Pipeline.CommandId)
            {
                SerializedProperty command = serialized.FindProperty(EventDisplay.CommandField);
                if (command == null) return;
                command.stringValue = display.CommandKept(typed);
                serialized.ApplyModifiedProperties();
                display.ForgetPlan();
                return;
            }
            serialized.ApplyModifiedProperties();
            Undo.RecordObject(display, "Change a step's line");
            display.KeepStep(id, display.IsOff(id), typed);
            EditorUtility.SetDirty(display);
            serialized.Update();
        }

        // The files a step reads or writes, a row each: its {variable}, its path from the project, and whether it is there
        // (a file written: when).
        private static void FileRows(Pipeline plan, string what, IReadOnlyDictionary<string, string> files, bool written)
        {
            bool first = true;
            foreach (KeyValuePair<string, string> file in files)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(first ? what : string.Empty, PanelStyle.ColumnTitle, GUILayout.Width(44f));
                    first = false;
                    string name = "{" + file.Key + "}";
                    GUILayout.Label(new GUIContent(PanelStyle.Elided(name, PanelStyle.CodeName, 106f), name), PanelStyle.CodeName, GUILayout.Width(110f));
                    string path = file.Value ?? string.Empty;
                    // looked at every second and a half at most (FileLooks): each row asked at each pass of the window
                    FileLooks.Look look = FileLooks.Of(path);
                    bool there = look.There;
                    Color was = GUI.contentColor;
                    GUI.contentColor = PanelStyle.Grey;
                    PanelStyle.ElidedValue(new GUIContent(path.Length > 0 ? FromProject(plan, path) : "none", path), true);
                    GUI.contentColor = was;
                    string at = !there ? (written ? "not yet" : path.Length > 0 ? "not there" : "not set") : written ? When(look.Written) : "there";
                    PanelStyle.Status(at, there || written ? PanelStyle.Grey : PanelStyle.Amber, there && written ? "Written " + look.Written.ToString("d MMM yyyy HH:mm") : at, GUILayout.Width(64f));
                }
            }
        }

        // A path as the project has it ("var/data/…"); a path outside the project, whole.
        private static string FromProject(Pipeline plan, string path)
        {
            string project = (plan?.Project ?? Toolchain.ProjectDirectory ?? string.Empty).TrimEnd('/', '\\');
            return project.Length > 0 && path.StartsWith(project + "/", StringComparison.Ordinal) ? path.Substring(project.Length + 1) : path;
        }

        // When a file was written: "14:02" today, else "12 Dec 14:02".
        private static string When(DateTime local) => local.Date == DateTime.Today ? local.ToString("HH:mm") : local.ToString("d MMM HH:mm");

        // The open step's last lines (RunLogView): as they come while it runs, as the last run kept them, else the end of its log
        // file (a run from before the scripts were last loaded, or the cluster's), each in the colour of what it is.
        private static void DrawStepLog(EventDisplay display, PlannedStep step, bool running)
        {
            // the run going on first (the step running, or one it has run already: the last run's lines of it are older than
            // its log file), then the last run
            RunLog lines = LinesOf(PipelineRunner.Current, step, true) ?? LinesOf(PipelineRunner.Last, step, false);
            RunLogView.OpenStep.DrawLines(lines, step.LogFile, step, display != null ? display.KindOfLogLine : (Func<PlannedStep, string, LogLineKind?>)null, running);
        }

        // A step's lines as a chain keeps them, when the chain has run it (or runs it now); null: not run there.
        private static RunLog LinesOf(PipelineRunner.Chain chain, PlannedStep step, bool goingOn)
        {
            int at = chain != null ? chain.PlaceOf(step) : -1;
            if (at < 0) return null;
            return chain.StateAt(at) != null || (goingOn && at == chain.At) ? chain.LogAt(at) : null;
        }

        // A fired event's Read back: once what its steps write is there, newer than its generation (the lines run elsewhere).
        private static void ReadBackButton(EventDisplay display, Physics.Event fired)
        {
            if (EventDisplayRun.CannotReadBack(display, fired, drawn: true) != null) return;
            string busy = EventDisplayRun.BusyWith();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(busy != null))
                    if (GUILayout.Button(new GUIContent("Read back into " + EventDisplayRun.Named(fired), busy ?? "Takes what the lines wrote, run where the programs are, into the event's row, as Reconstruct in " + Where.ViewerEvents + " would."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        TopLine.Clear();
                        EventDisplayRun.ReadBack(display, fired);
                        GUIUtility.ExitGUI();
                    }
            }
        }

        // ---- a display without steps: its command -------------------------------------------------------

        // The command of a display without steps: the experiment's own, which follows the settings, or the user's, kept with
        // the setup (Reset brings the experiment's back); under it the line as it runs, with its variables filled in, to copy
        // into a terminal.
        private static void DrawCommandBox(EventDisplay display, SerializedObject serialized, string output)
        {
            SerializedProperty kept = serialized.FindProperty(EventDisplay.CommandField);
            if (kept == null) return;
            bool own = !display.CommandIsDefault;
            bool hasDefault = !string.IsNullOrWhiteSpace(display.DefaultCommand);
            string state = own ? "Yours" : hasDefault ? display.Experiment + "'s own" : "None: write one";

            EditorGUILayout.Space(4);
            if (PanelStyle.ButtonRow(
                    new GUIContent("Command", "The reconstruction as a line for a terminal, kept with the setup. A variable written {name} is filled in when it runs (Name and Value, above): write it bare, each value is quoted for the shell. A backslash at the end of a line goes on to the next."
                        + (string.IsNullOrEmpty(display.CommandNote) ? string.Empty : " " + display.CommandNote)),
                    new GUIContent(state, own ? "You changed it: it no longer follows the settings above. Reset brings back the experiment's." : hasDefault ? "The experiment's command: it follows the settings above until you change it." : display.NoReconstruction),
                    "Reset", "Back to the experiment's command, which follows the settings.", own && hasDefault))
            {
                kept.stringValue = string.Empty;
                serialized.ApplyModifiedProperties();
                GUI.FocusControl(null); // the field shows the experiment's line, not what was being typed
            }
            EditorGUI.BeginChangeCheck();
            string written = PanelStyle.CodeArea(display.Command, ref commandScroll);
            if (EditorGUI.EndChangeCheck()) kept.stringValue = display.CommandKept(written);

            EventDisplayCommand asked = display.Reconstruction(output);
            string shell = EventDisplayRun.Shell();
            string shellName = shell != null ? Path.GetFileName(shell) : "your shell";
            EditorGUILayout.Space(4);
            if (asked == null) PanelStyle.Note(display.NoReconstruction);
            else if (asked.Line == null) PanelStyle.Warning(asked.Problem);
            else
                PanelStyle.CommandBlock(asked.Line, asked.Filled, new GUIContent("Runs in " + shellName,
                    $"The command with its variables filled in (in colour), as Reconstruct runs it: through your login shell ({shell ?? "none found"}), in the project's folder ({Toolchain.ProjectDirectory}). Selected and copied, it runs as it is."), ref lineScroll);
            PanelStyle.Note("Reconstruct runs it here. Or run it yourself in a terminal, then press Read result."
                + (string.IsNullOrEmpty(display.CommandNote) ? string.Empty : " " + display.CommandNote));
        }

        // ---- the variables' Used by --------------------------------------------------------------------

        // The Used by of a variable's row: the steps whose lines use it ("(off)" after one that is off), Run in when it uses it,
        // Read result for the output, and the step that makes it while that step is on; its tooltip in full.
        private static void UsedByCell(Pipeline plan, CommandVariable one)
        {
            string text = UsedByOf(plan, one, out string tip);
            Color was = GUI.contentColor;
            GUI.contentColor = PanelStyle.Grey;
            GUILayout.Label(new GUIContent(PanelStyle.Elided(text, PanelStyle.Value, UsedByWidth - 4f), tip), PanelStyle.Value, GUILayout.Width(UsedByWidth));
            GUI.contentColor = was;
        }

        private static string UsedByOf(Pipeline plan, CommandVariable one, out string tip)
        {
            var parts = new List<string>();
            var offUsers = new List<PlannedStep>();
            // the steps that use it, as the cell names them (the one that makes it left out), for the plan to say it
            var used = new CommandVariable { Name = one.Name, Type = one.Type, Kind = one.Kind };
            if (string.Equals(one.Name, "output", StringComparison.OrdinalIgnoreCase)) parts.Add("Read result");
            if (one.UsedBy != null)
                foreach (string id in one.UsedBy)
                {
                    if (id == one.MadeBy) continue; // the step that makes it writes it: it does not use it
                    used.UsedBy.Add(id);
                    PlannedStep user = plan[id];
                    string title = user?.Step.Title ?? id;
                    bool on = user == null || user.On;
                    parts.Add(on ? title : title + " (off)");
                    if (!on) offUsers.Add(user);
                }
            bool runIn = plan.RunIn.Length > 0 && CommandTemplate.Used(plan.RunIn).Exists(name => string.Equals(name, one.Name, StringComparison.OrdinalIgnoreCase));
            if (runIn) parts.Add("Run in");
            PlannedStep maker = one.MadeBy != null ? plan[one.MadeBy] : null;
            string text = string.Join(", ", parts);
            if (maker != null && maker.On)
            {
                string made = "made by " + maker.Step.Title + (maker.Step.Place == StepPlace.Elsewhere ? ", " + (maker.Step.Elsewhere ?? "elsewhere") : string.Empty);
                text = text.Length > 0 ? text + " (" + made + ")" : "(" + made + ")";
            }
            if (text.Length == 0) text = "—";

            // as the plan says it (Pipeline.UsedSaid): the steps on that use it, or those that wait for it to be on, or none;
            // with one step off, not for want of it, why. Then the step that makes it, and while it is not on, what it waits
            // for (its switch, its line, a value it needs).
            var said = new List<string>();
            string usedSaid = plan.UsedSaid(used);
            if (!string.IsNullOrEmpty(usedSaid))
            {
                bool anyOn = offUsers.Count < used.UsedBy.Count;
                bool waitsForIt = offUsers.Exists(user => user != null && user.Waits && user.Step.OnlyWith.Exists(name => string.Equals(name, one.Name, StringComparison.OrdinalIgnoreCase)));
                string why = !anyOn && !waitsForIt && offUsers.Count == 1 ? offUsers[0]?.Off?.Trim() : null;
                said.Add(usedSaid + (string.IsNullOrEmpty(why) ? string.Empty : " " + why));
            }
            if (runIn) said.Add("Run in uses it.");
            if (parts.Count > 0 && parts[0] == "Read result") said.Add("Read result reads it.");
            if (maker != null)
            {
                string who = maker.Step.Title + (string.IsNullOrEmpty(maker.Step.Program) ? string.Empty : " (" + maker.Step.Program + ")");
                string hint = maker.Step.LineHint?.Trim();
                string off = maker.Off?.Trim();
                if (maker.On) said.Add($"Made by {who}" + (maker.Step.Place == StepPlace.Elsewhere ? $", {maker.Step.Elsewhere ?? "elsewhere"}." : "."));
                else if (maker.SwitchedOff) said.Add($"Made by {who} once it is switched on again.");
                else if (string.IsNullOrWhiteSpace(maker.Template)) said.Add($"Made by {who} once it has a line" + (string.IsNullOrEmpty(hint) ? "." : ": " + hint));
                else said.Add($"Made by {who} once it is on" + (string.IsNullOrEmpty(off) ? "." : ": " + off));
            }
            tip = said.Count > 0 ? string.Join(" ", said) : "No step uses it.";
            return text;
        }
    }
}
