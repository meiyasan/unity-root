using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // What of the event is left out: charges, kinds, a time window, what no detector measures, primaries and
    // paths, ranges, a selection, collections.
    public sealed partial class EventsWindow
    {
        private static string NameOf(int code)
        {
            ParticleInfo info = EventTools.Particle(code);
            return info != null ? info.Name : code.ToString();
        }

        // How many of an event's particles one range keeps by itself.
        private static string KeptBy(Physics.Event current, QuantityRange range, Quantity quantity)
        {
            if (quantity == null || current.Particles.Count == 0) return string.Empty;
            int kept = 0, valued = 0;
            for (int i = 0; i < current.Particles.Count; i++)
            {
                double value = quantity.Evaluate(current, i);
                if (double.IsNaN(value)) continue;
                valued++;
                if (value >= range.Min && value <= range.Max) kept++;
            }
            return $"keeps {kept} of {valued}";
        }

        /// <summary>
        /// The Viewer's Filter section: charges, the kinds the event has most of and the time window; behind
        /// Expand, what no detector measures, primaries and paths, the window's width, every kind, ranges, the
        /// selection and collections.
        /// </summary>
        internal void FilterPage() => Filter(EventQueue.Current, EventTools.LayerOnDetector());

        // How many kinds of particle the everyday rows show, those the event has most of: every kind is behind Expand.
        private const int EverydayKinds = 6;

        private const string TimeWindowTip = "Only what happens within a window of time is shown — particles born in it, hits made in it — and the clock runs over that window alone. For a time frame, it keeps the collision and leaves out the background around it; a frame whose reconstruction separated several collisions is shown whole under All, and each collision chosen has a window of its own. A scene of an experiment keeps it too: the same switch is in the scene's ExperimentScene (Inspector).";

        // Which particles are shown: switches, the kinds present, the time window, what no detector measures,
        // quantities kept in a range, a written selection and collections. All of it is one EventFilter, which
        // the track layer asks. In a window's section the everyday rows and the rest are drawn apart; anywhere
        // else every row at once.
        internal void Filter(Physics.Event current, TrackLayer layer)
        {
            EventFilter filter = EventFilter.Current;
            bool whole = RootViewWindow.Everyday && RootViewWindow.More;
            SortedDictionary<int, int> kinds = KindsOf(current, filter);
            if (RootViewWindow.Everyday)
            {
                bool moreKinds = false;
                EditorGUI.BeginChangeCheck();
                PanelStyle.Pills(new GUIContent("Charge", "Which charges are shown."), new[]
                {
                    PanelStyle.Pill.Switch("positive", "Positive particles.", filter.Positive, () => filter.Positive = !filter.Positive),
                    PanelStyle.Pill.Switch("neutral", "Neutral particles.", filter.Neutral, () => filter.Neutral = !filter.Neutral),
                    PanelStyle.Pill.Switch("negative", "Negative particles.", filter.Negative, () => filter.Negative = !filter.Negative),
                });
                // drawn whole, every kind in one row; else the kinds the event has most of, and "more…"
                if (whole) KindsRow(new GUIContent("Kinds", "The kinds of particle in the event shown. Switch one off to hide it in every event."), filter, kinds, false, null);
                else if (RootViewWindow.ExpandedNow) KindsRow(new GUIContent("Kinds", "The kinds of particle the event shown has most of. Switch one off to hide it in every event. Every kind is below."), filter, kinds, true, null);
                else KindsRow(new GUIContent("Kinds", "The kinds of particle the event shown has most of. Switch one off to hide it in every event. Every kind is behind Expand."), filter, kinds, true, () => moreKinds = true);
                TimeWindowRow(current, filter, whole);
                bool changed = EditorGUI.EndChangeCheck();
                if (moreKinds)
                {
                    // every kind is behind Expand: the section shown with it
                    RootWindow.Open(RootWindow.Section.Filter, expand: true);
                    GUIUtility.ExitGUI();
                }
                if (changed) FilterChanged(filter);
                DrawnNote(current, filter, layer);
            }
            if (!RootViewWindow.More) return;

            OutsideAndPassiveRow();
            EditorGUI.BeginChangeCheck();
            PanelStyle.Pills(new GUIContent("Particles", "Which particles are drawn, and how many paths each one has."), new[]
            {
                PanelStyle.Pill.Switch("Primaries only", PrimariesOnlyTip, filter.PrimariesOnly, () => filter.PrimariesOnly = !filter.PrimariesOnly),
                PanelStyle.Pill.Switch("One path each", OnePathEachTip, filter.GeneratorOnlyWhereNotSimulated, () => filter.GeneratorOnlyWhereNotSimulated = !filter.GeneratorOnlyWhereNotSimulated),
            });
            TimeWindowSpan(current, filter);
            // the everyday row holds every kind when there are no more than it shows
            if (!whole && kinds.Count > EverydayKinds)
                KindsRow(new GUIContent("Every kind", "Every kind of particle in the event shown, by its PDG code, and those switched off that it has none of. Switch one off to hide it in every event."), filter, kinds, false, null);
            string[] quantities = RangeRows(current, filter);
            filter.Selection = EditorGUILayout.DelayedTextField(new GUIContent("Selection", "Written out, over the same quantities: pT > 0.2 && abs(eta) < 1. Functions: abs sqrt log exp sin cos atan2 min max pow ..."), filter.Selection ?? string.Empty);
            if (!string.IsNullOrEmpty(filter.SelectionError))
                PanelStyle.Warning(filter.SelectionError + ". Nothing is selected by it until it reads.", "Quantities: " + string.Join(", ", quantities));
            CollectionRows(current, filter);
            if (EditorGUI.EndChangeCheck()) FilterChanged(filter);
        }

        // After the filter was edited: what is drawn follows, and so does the scene's own time window (its
        // ExperimentScene component, in the Inspector).
        private static void FilterChanged(EventFilter filter)
        {
            EventFilter.NotifyChanged();
            ExperimentScene scene = ExperimentScene.OfActiveScene();
            if (scene != null && (scene.TimeWindow != filter.TimeWindow || scene.TimeWindowNs != filter.TimeHalfWidth))
            {
                Undo.RecordObject(scene, "Time window");
                scene.TimeWindow = filter.TimeWindow;
                scene.TimeWindowNs = filter.TimeHalfWidth;
                EditorUtility.SetDirty(scene);
            }
            SceneView.RepaintAll();
        }

        // A note at the top of a page saying that something else stands in for what it sets, with the one button
        // that takes it away at its right. True when that button is pressed.
        private static bool NoteWithButton(string text, string tooltip, string button, string buttonTooltip)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                PanelStyle.Note(text, tooltip);
                return GUILayout.Button(new GUIContent(button, buttonTooltip), EditorStyles.miniButton, GUILayout.ExpandWidth(false));
            }
        }

        // The kinds of particle in the event shown, by PDG code, with how many of each; and those switched off
        // that it has none of, so that they can be switched on again.
        private static SortedDictionary<int, int> KindsOf(Physics.Event current, EventFilter filter)
        {
            var kinds = new SortedDictionary<int, int>();
            for (int i = 0; i < current.Particles.Count; i++)
            {
                kinds.TryGetValue(current.Particles.Pdg[i], out int n);
                kinds[current.Particles.Pdg[i]] = n + 1;
            }
            foreach (int hiddenCode in filter.HiddenPdg)
                if (!kinds.ContainsKey(hiddenCode)) kinds[hiddenCode] = 0;
            return kinds;
        }

        // A switch for each kind, wrapping to the window's width: every kind by its code, or (largest) the few
        // the event has most of, the most numerous first, then "more…", which asks for the rest (more).
        private static void KindsRow(GUIContent name, EventFilter filter, SortedDictionary<int, int> kinds, bool largest, Action more)
        {
            if (kinds.Count == 0) return;
            var shown = new List<KeyValuePair<int, int>>(kinds);
            if (largest)
            {
                // of as many, the lower code first: the row keeps its order from one look to the next
                shown.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
                if (shown.Count > EverydayKinds) shown.RemoveRange(EverydayKinds, shown.Count - EverydayKinds);
            }
            var switches = new List<PanelStyle.Pill>(shown.Count + 1);
            var drawn = new HashSet<int>();
            foreach (KeyValuePair<int, int> kind in shown)
            {
                int code = kind.Key;
                bool on = !filter.HiddenPdg.Contains(code);
                drawn.Add(code);
                switches.Add(PanelStyle.Pill.Switch(NameOf(code) + (kind.Value > 1 ? $" ×{kind.Value}" : ""), $"PDG {code}: {kind.Value} in the event shown.", on, () =>
                {
                    if (on) filter.HiddenPdg.Add(code);
                    else filter.HiddenPdg.Remove(code);
                }));
            }
            if (largest && more != null && kinds.Count > shown.Count)
            {
                // a kind switched off among the rest is said, since it is not in sight
                int rest = kinds.Count - shown.Count, off = 0;
                foreach (int code in filter.HiddenPdg)
                    if (!drawn.Contains(code)) off++;
                string tip = $"{rest} more kind" + (rest == 1 ? "" : "s") + (off > 0 ? $", {off} of them switched off" : "") + ": every kind is behind Expand, which this opens.";
                switches.Add(PanelStyle.Pill.Switch("more…", tip, false, more));
            }
            PanelStyle.Pills(name, switches);
        }

        // The time window as a switch, and how it is set beside it. Its width and centre are set behind Expand
        // (below it, where the page is drawn whole). Above it, for an event of several collisions, which of them is
        // shown (all, or one: its own window then, and how far about its time it reaches).
        private static void TimeWindowRow(Physics.Event current, EventFilter filter, bool whole)
        {
            CollisionRows(current, filter);
            FrameCollisions.Collision chosen = filter.ChosenCollision(current);
            bool wholeFrame = chosen == null && filter.IsWholeFrame(current);
            string said = chosen != null ? "the collision's, " + Span(filter.WindowFor(current))
                : wholeFrame ? "none: All is the whole frame"
                : filter.TimeWindow
                    ? $"±{filter.TimeHalfWidth:G4} ns about " + (filter.TimeAtImpact ? $"the impact ({EventFilter.ImpactTime(current):F0} ns)" : $"{filter.TimeCentre:G4} ns") + Reach(current, filter)
                    : "off";
            string where = chosen != null ? "A collision is chosen: the window is its own, set by Around it, above. This switch is for events of one collision."
                : wholeFrame ? "All of this frame's collisions is the frame whole, its clock free; a collision chosen above has a window of its own. This switch is for events of one collision, and files that do not separate collisions."
                : whole ? "Its width and centre are set below." : "Its width and centre are set behind Expand.";
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(chosen != null))
                    if (PanelStyle.Switch(filter.TimeWindow, new GUIContent("Time window", TimeWindowTip), GUILayout.Width(PanelStyle.NameWidth)))
                        filter.TimeWindow = !filter.TimeWindow;
                PanelStyle.InlineNote(new GUIContent(said, (chosen != null || wholeFrame || filter.TimeWindow ? said : "Off") + ". " + where), GUILayout.MinWidth(0));
            }
        }

        // What the generator's two particle options do: here, and on the Player's Generated row.
        private const string PrimariesOnlyTip = "Only what the generator made: the simulation's secondaries (what was produced in the detector) and the background merged into the event are hidden too.";
        private const string OnePathEachTip = "The simulation takes over from the generator. The generator shows the initial interaction — the incoming beams and what leaves the vertex — and the simulation takes over from there: a generator particle that was simulated is drawn as Geant4 transported it, not again as the generator's ideal path. Off: both paths, the theory's dashed beside Geant4's.";

        private static string Span((double From, double To) window) => $"{window.From:F0}–{window.To:F0} ns";

        private const string CollisionTip = "Which of the event's collisions is shown: All, the whole frame (no time window, its clock free, whatever the time window below says), or one of them. A collision is a group by what belongs to it, as the file says, not by time: the hits the reconstruction put in it, the particles of the true collision matched to it (the one it shares the most hits with; none on a tie; two may be matched to the same one) and what they made, and what the file links to those alone. What the file ties to no collision, or to several, is of none. What belongs to another collision is left out; what is of none stays (the background, the detector's noise, what the reconstruction rejected or did not score), grey under the highlight. The window of time and the clock are the collision's, the outreach light stands at its vertex. Each new event starts at All: a collision's number says nothing of another event's.";

        /// <summary>
        /// The collision shown of an event of several (<see cref="FrameCollisions.Collisions"/>): a slider from All to the
        /// last; with one chosen, how far about its time the window reaches. Nothing for an event of one collision or none.
        /// </summary>
        private static void CollisionRows(Physics.Event current, EventFilter filter)
        {
            IReadOnlyList<FrameCollisions.Collision> all = CollisionsToChoose(current);
            if (all == null) return;
            int chosen = filter.CollisionOf(current);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Collision", CollisionTip), GUILayout.Width(PanelStyle.NameWidth));
                int picked = Mathf.RoundToInt(GUILayout.HorizontalSlider(chosen, 0, all.Count, GUILayout.MinWidth(60), GUILayout.MaxWidth(160)));
                if (picked != chosen)
                {
                    // the rows below follow the choice (Around it comes or goes): drawn again from the start
                    filter.ChooseCollision(current, picked);
                    FilterChanged(filter);
                    GUIUtility.ExitGUI();
                }
                string said = picked < 1 ? "All" : $"{picked} of {all.Count}: " + CollisionLine(all[picked - 1]);
                GUILayout.Label(new GUIContent(said, picked < 1 ? $"All {all.Count} collisions: the whole frame. " + CollisionTip : CollisionTooltip(current, all[picked - 1])), PanelStyle.Value, GUILayout.MinWidth(0));
            }
            FrameCollisions.Collision one = filter.ChosenCollision(current);
            if (one == null) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                double reach = Math.Max(one.Reach, FrameCollisions.NarrowestNs);
                double half = filter.CollisionHalfWidth > 0 && filter.CollisionHalfWidth < reach ? filter.CollisionHalfWidth : reach;
                GUILayout.Label(new GUIContent("Around it", "How far about the collision's time the window reaches, ns: a part of it about the moment it happens. At the right end, the collision whole: from the first to the last of its hits and of its particles' births, as the file names them."), GUILayout.Width(PanelStyle.NameWidth));
                float set = GUILayout.HorizontalSlider((float)half, (float)(FrameCollisions.NarrowestNs / 2), (float)reach, GUILayout.MinWidth(60), GUILayout.MaxWidth(160));
                if (Math.Abs(set - half) > 1e-4) filter.CollisionHalfWidth = set >= reach - 0.01 * reach ? 0 : Math.Round(set, set < 10 ? 1 : 0);
                string width = filter.CollisionHalfWidth > 0 && filter.CollisionHalfWidth < reach ? $"±{filter.CollisionHalfWidth:G3} ns" : "whole";
                GUILayout.Label(new GUIContent(width + ", " + Span(filter.WindowFor(current)), $"The collision's time: {one.Time:F1} ns. Its group: {one.First:F1} to {one.Last:F1} ns."), PanelStyle.Value, GUILayout.MinWidth(0));
            }
        }

        /// <summary>
        /// The collisions of an event that can be chosen among: null for an event of one collision or none, and for a frame
        /// overlay (its candidates' collisions are lit, not chosen: the Player's collision cursor).
        /// </summary>
        internal static IReadOnlyList<FrameCollisions.Collision> CollisionsToChoose(Physics.Event current)
        {
            if (current == null || current.IsEmpty || FrameOverlay.IsOverlay(current)) return null;
            IReadOnlyList<FrameCollisions.Collision> all = FrameCollisions.Of(current).Collisions;
            return all.Count >= 2 ? all : null;
        }

        // "dempq10to20, 1509.9 ns": a collision in a few words.
        private static string CollisionLine(FrameCollisions.Collision c) => (c.Process.Length > 0 ? c.Process + ", " : "") + $"{c.Time:F1} ns";

        /// <summary>
        /// What a collision is, for a tooltip: whose, the true collision matched to it and its process, when (and where the
        /// time comes from) and where, what belongs to it, and how many hits the file says are shared. Lit (the collision
        /// cursor): what lighting it does, in place of what choosing it does.
        /// </summary>
        internal static string CollisionTooltip(Physics.Event current, FrameCollisions.Collision c, bool lit = false)
        {
            Verdict verdict = Verdict.Of(current);
            // the true collisions: the candidate's, as its file lists or numbers them; else the truth's
            string trueOnes = FrameCollisions.Of(current).OfCandidate ? "the candidate's collision" : "the truth's collision";
            string whose = c.OfSegmentation ? (verdict != null && verdict.By.Length > 0 ? "The " + verdict.By + "'s" : "The reconstruction's") + $" collision {c.Number}"
                : char.ToUpperInvariant(trueOnes[0]) + trueOnes.Substring(1) + $" {c.Number}";
            string what = !c.OfSegmentation ? (c.Process.Length > 0 ? $": {c.Process}" : "")
                : c.TrueCollision > 0 ? $": {trueOnes} {c.TrueCollision}" + (c.Process.Length > 0 ? $", {c.Process}" : "") + ", the true collision it shares the most hits with"
                : ": no true collision matched to it (it shares no hit with one, or as many with two)";
            string when;
            switch (c.TimeFrom)
            {
                case FrameCollisions.TimeSource.Listed: when = $", at {c.Time:F1} ns, the time its file lists"; break;
                case FrameCollisions.TimeSource.Primaries: when = $", at {c.Time:F1} ns, when its own primaries start"; break;
                case FrameCollisions.TimeSource.Births: when = $", its first particle made at {c.Time:F1} ns"; break;
                case FrameCollisions.TimeSource.Hits: when = $", its first hits at {c.Time:F1} ns"; break;
                default: when = $", at the event's impact, {c.Time:F1} ns: nothing of it holds a time"; break;
            }
            string where = c.HasVertex ? $", its vertex at z = {c.Vertex.Z:F1} cm" : " (no primary of its own in the event: its vertex is not known)";
            string shared = c.SharedHits > 0 ? $" {c.SharedHits:N0} hits are shared: the file ties each both to its true collision and to another, and its per-hit truth gives it neither, so they are of none." : "";
            return whose + what + when + where + $". {c.Hits:N0} hits and {c.Particles:N0} particles belong to it." + shared + (lit ? "\n\n" + RootView.Player.PlayControls.CollisionCursorTip : " What belongs to another collision is left out, and the window of time is this one's.");
        }

        // ", 1480–1620 ns with the collisions found": where the window about the impact reaches further than its
        // width, to hold every hit of the event's collisions (those its reconstruction put in one, those its file
        // says belong to one); empty where it does not.
        private static string Reach(Physics.Event current, EventFilter filter)
        {
            if (!filter.TimeAtImpact || current == null || current.IsEmpty) return string.Empty;
            (double from, double to) = filter.WindowFor(current);
            double impact = EventFilter.ImpactTime(current), half = Math.Max(0, filter.TimeHalfWidth);
            return from < impact - half || to > impact + half ? $", {from:F0}–{to:F0} ns with the collisions found" : string.Empty;
        }

        // How wide the time window is and what it is about: on one line where there is room, else on two.
        // Greyed while the window is off (its switch is with the everyday rows).
        private static void TimeWindowSpan(Physics.Event current, EventFilter filter)
        {
            string off = filter.CollisionOf(current) > 0 ? "A collision is chosen: the window is its own, set by Around it, above."
                : filter.IsWholeFrame(current) ? "All of this frame's collisions is the frame whole, with no time window: the window is for events of one collision."
                : filter.TimeWindow ? null : "The time window is off: its switch is above.";
            // the width, "ns about", the centre's popup and the impact's time take some 280 points after the name; the span
            // the impact is looked for in, for an event whose impact is no start's, some 90 more
            bool densest = filter.TimeAtImpact && current != null && !current.IsEmpty && FrameCollisions.Of(current).ImpactStart < 0;
            bool oneLine = PanelStyle.LineWidth - PanelStyle.NameWidth >= (densest ? 370f : 280f);
            using (new EditorGUI.DisabledScope(off != null))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("Time window", off ?? "How long before and after its centre the window reaches, in ns, and where its centre is: the impact, found for each event, or a time given."), GUILayout.Width(PanelStyle.NameWidth));
                    GUILayout.Label("±", GUILayout.ExpandWidth(false));
                    filter.TimeHalfWidth = Math.Max(0.1, EditorGUILayout.DoubleField(filter.TimeHalfWidth, GUILayout.Width(44)));
                    GUILayout.Label("ns about", GUILayout.ExpandWidth(false));
                    if (oneLine) TimeWindowCentre(current, filter);
                    else GUILayout.FlexibleSpace();
                }
                if (!oneLine)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        PanelStyle.PillIndent();
                        TimeWindowCentre(current, filter);
                    }
            }
        }

        private const string ImpactTip = "This event's impact. Of a frame whose file lists its collisions, the time it lists for the true collision matched to the one the reconstruction put the most hits in (else for the one the file names the most hits of, none on a tie; else for the only one listed). Else when its own primaries start (the simulation's; the generator's too where background was merged into it, never the reconstruction's); of a frame of several collisions, the start of the one the reconstruction put the most hits in, as the file names them. With nothing to say it (a list that names no collision, several the file prefers none of: no rule of time picks one), where its hits (with none, the points of its paths) are densest: the start of the span set beside it. The window reaches further where it must to hold every hit of the event's collisions: those the reconstruction put in one, and those its file says belong to one.";

        // The time window's centre: the impact (its time beside it) or a time given. For an event with nothing to say when
        // its collision happens, the span its impact is looked for in, where its hits (with none, the points of its paths)
        // are densest: what was placed at the impact follows it when it moves.
        private static void TimeWindowCentre(Physics.Event current, EventFilter filter)
        {
            filter.TimeAtImpact = EditorGUILayout.Popup(filter.TimeAtImpact ? 0 : 1, new[] { "the impact", "a time" }, GUILayout.Width(80)) == 0;
            // the impact's time gives way first: cut at its edge, explained in the tooltip
            if (filter.TimeAtImpact)
            {
                GUILayout.Label(new GUIContent($"{EventFilter.ImpactTime(current):F0} ns", ImpactTip), PanelStyle.Value, GUILayout.MinWidth(0));
                if (current != null && !current.IsEmpty && FrameCollisions.Of(current).ImpactStart < 0)
                {
                    GUILayout.Label(new GUIContent("densest", "Nothing in this event says when its collision happens (its file's list names no collision of it; without a list, it has no own primary; or the file prefers none of several): its impact is the start of the span of time where its hits (with none, the points of its paths) are densest, this many ns long. A choice of the display: it says nothing of which collision anything belongs to. What the reconstruction holds no time for, placed at the impact, moves with it."), GUILayout.ExpandWidth(false));
                    double span = Math.Max(0.1, EditorGUILayout.DelayedDoubleField(filter.ImpactSpanNs, GUILayout.Width(44)));
                    if (span != filter.ImpactSpanNs)
                    {
                        filter.ImpactSpanNs = span;
                        // the impact moves: what was placed at it moves with it, in every event kept
                        Paths.FollowImpact();
                    }
                }
            }
            else filter.TimeCentre = EditorGUILayout.DoubleField(filter.TimeCentre, GUILayout.MinWidth(40));
            GUILayout.FlexibleSpace();
        }

        // How many of the event's particles the filter leaves drawn, in a line; the track layer's own account
        // (tracks, points, what the style hides, the event's time span) in its tooltip.
        private static void DrawnNote(Physics.Event current, EventFilter filter, TrackLayer layer)
        {
            int count = current.Particles.Count;
            if (count == 0) return;
            string account = layer == null ? null
                : $"{layer.Tracks} tracks, {layer.Points:N0} points drawn" + (layer.Filtered > 0 ? $"; {layer.Filtered} filtered out" : "") +
                  (layer.Hidden > 0 ? $"; {layer.Hidden} hidden by the style" : "") + $"; {current.TimeMin:F2} to {current.TimeMax:F2} ns.";
            PanelStyle.Note($"{filter.CountPassing(current):N0} of {count:N0} particles drawn", account);
        }

        // Quantities kept in a range: a line each, and a button for another. The quantities' names, for what
        // the selection can say.
        private static string[] RangeRows(Physics.Event current, EventFilter filter)
        {
            if (filter.Ranges.Count > 0)
                EditorGUILayout.LabelField(new GUIContent("Keep only particles whose", "Each line, when ticked, keeps the particles whose quantity lies between its two values; the lines all apply together. Touching a line's values ticks it. The bar spans the event's own smallest and largest values."));
            var names = new List<string>();
            foreach (Quantity quantity in Quantities.For(ItemKind.Particle)) names.Add(quantity.Name);
            string[] nameArray = names.ToArray();
            // the units share the widest one's width, so that the lines' fields and bars line up
            float unitWidth = PanelStyle.Value.CalcSize(GUIContent.none).x;
            foreach (QuantityRange each in filter.Ranges)
                if (each != null && Quantities.TryGet(ItemKind.Particle, each.Quantity, out Quantity of) && of != null)
                    unitWidth = Mathf.Max(unitWidth, PanelStyle.Value.CalcSize(new GUIContent(of.Unit)).x);
            int remove = -1;
            for (int r = 0; r < filter.Ranges.Count; r++)
            {
                QuantityRange range = filter.Ranges[r];
                if (range == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    range.On = GUILayout.Toggle(range.On, GUIContent.none, GUILayout.Width(16));
                    int which = Mathf.Max(0, names.IndexOf(range.Quantity));
                    int chosen = EditorGUILayout.Popup(which, nameArray, GUILayout.Width(64));
                    if (chosen != which || names[chosen] != range.Quantity)
                    {
                        range.Quantity = names[chosen];
                        Limits(current, range.Quantity, out double low, out double high);
                        range.Min = low;
                        range.Max = high;
                    }
                    Limits(current, range.Quantity, out double least, out double most);
                    least = Math.Min(least, range.Min);
                    most = Math.Max(most, range.Max);
                    // An unticked line is faded, not locked: moving its values ticks it (a locked slider looked broken).
                    Color was = GUI.color;
                    if (!range.On) GUI.color = new Color(was.r, was.g, was.b, was.a * 0.5f);
                    float min = (float)range.Min, max = (float)range.Max;
                    // Only an edit by hand counts (a change check, not a comparison of values, which
                    // drawing the window could trip and so switch lines on that nobody touched).
                    EditorGUI.BeginChangeCheck();
                    min = EditorGUILayout.FloatField(min, GUILayout.Width(48));
                    EditorGUILayout.MinMaxSlider(ref min, ref max, (float)least, (float)most, GUILayout.MinWidth(0));
                    max = EditorGUILayout.FloatField(max, GUILayout.Width(48));
                    bool edited = EditorGUI.EndChangeCheck();
                    GUI.color = was;
                    if (edited)
                    {
                        range.Min = min;
                        range.Max = max;
                        range.On = true;
                    }
                    Quantities.TryGet(ItemKind.Particle, range.Quantity, out Quantity described);
                    // the unit whole, the slider giving way first; the count beside it where there is room,
                    // always in the tooltip
                    string unit = described != null ? described.Unit : "";
                    string kept = range.On ? KeptBy(current, range, described) : "off";
                    string keptSaid = kept + ": how many of the event's particles this line keeps on its own.";
                    var unitShown = new GUIContent(unit, keptSaid);
                    GUILayout.Label(unitShown, PanelStyle.Value, GUILayout.Width(unitWidth));
                    if (PanelStyle.LineWidth >= 400f) GUILayout.Label(new GUIContent(kept, keptSaid), PanelStyle.Value, GUILayout.Width(76));
                    if (PanelStyle.IconButton(null, "×", "Remove this line.")) remove = r;
                }
            }
            if (remove >= 0) filter.Ranges.RemoveAt(remove);
            if (GUILayout.Button(new GUIContent("Add a range", "Keep only the particles whose quantity lies in a range: p, pT, eta, theta, phi, E, vertex position…"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                Limits(current, "theta", out double low, out double high);
                filter.Ranges.Add(new QuantityRange("theta", low, high, true));
            }
            return nameArray;
        }

        // The event's collections, grouped by the detector part their items lie in: each a switch, each
        // part a switch for all of its own and an "only". The same list as the show row's menu.
        private void CollectionRows(Physics.Event current, EventFilter filter)
        {
            List<EventCollections.Group> groups = EventCollections.Groups(current, filter);
            if (groups.Count == 0) return;
            int off = EventCollections.Off(current, filter);
            using (new EditorGUILayout.HorizontalScope())
            {
                showCollections = EditorGUILayout.Foldout(showCollections, new GUIContent($"Collections ({off} off)",
                    "Show or hide the event's collections — one detector's hits, one algorithm's tracks — grouped by the part of the detector they lie in (found from where they are, not from their names). Hidden collections are hidden in every event, and in the plots. A step of the reconstruction, or a collection that repeats what another holds, as the experiment declares them, is off until switched on, and said so."), true, PanelStyle.SubFoldout);
                GUILayout.FlexibleSpace();
                if (off > 0 && PanelStyle.RowButton("All on", "Every collection shown again, the steps and the repeats too, in every event.")) EventCollections.AllOn(filter);
            }
            if (!showCollections) return;
            foreach (EventCollections.Group group in groups)
            {
                EditorGUI.indentLevel++;
                // a part holding one collection of its own name is one line, not a heading over itself
                bool single = group.Entries.Count == 1 && group.Entries[0].Name == group.Title;
                if (single)
                {
                    EventCollections.Entry entry = group.Entries[0];
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool on = filter.ShowsCollection(entry.Name);
                        bool now = EditorGUILayout.ToggleLeft(new GUIContent(EventCollections.Describe(entry), RowTip(current, entry)), on, GUILayout.MinWidth(0));
                        if (now != on) EventCollections.Set(filter, entry.Name, now);
                        if (PanelStyle.RowButton("Only", "This collection alone; every other off.")) EventCollections.Only(filter, groups, group);
                    }
                    EditorGUI.indentLevel--;
                    continue;
                }
                bool grouped = group.Part.Length > 0 || group.Entries.Count > 1;
                if (grouped)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool all = group.AllOn(filter), any = group.AnyOn(filter);
                        EditorGUI.showMixedValue = any && !all;
                        bool now = EditorGUILayout.ToggleLeft(new GUIContent(group.Title, "All of this part's collections."), all, GUILayout.MinWidth(0));
                        EditorGUI.showMixedValue = false;
                        if (now != all) EventCollections.Set(filter, group, now);
                        if (PanelStyle.RowButton("Only", "This part's collections alone; every other off.")) EventCollections.Only(filter, groups, group);
                    }
                if (grouped) EditorGUI.indentLevel++;
                foreach (EventCollections.Entry entry in group.Entries)
                {
                    bool on = filter.ShowsCollection(entry.Name);
                    bool now = EditorGUILayout.ToggleLeft(new GUIContent(EventCollections.Describe(entry), RowTip(current, entry)), on, GUILayout.MinWidth(0));
                    if (now != on) EventCollections.Set(filter, entry.Name, now);
                }
                if (grouped) EditorGUI.indentLevel--;
                EditorGUI.indentLevel--;
            }
        }

        // A collection's row tip, with the hits of it left out of the event as exact repeats when it was read (ExactRepeats).
        private static string RowTip(Physics.Event current, EventCollections.Entry entry)
        {
            string tip = EventCollections.Tip(entry);
            int repeats = ExactRepeats.Of(current, entry.Name);
            if (repeats == 0) return tip;
            string said = ExactRepeats.Said(repeats) + ": hits the file holds more than once, alike bit for bit in cell, energy, place, time and particle, and in the scores and labels it relates to them; the first copy is kept and takes the others' links.";
            return string.IsNullOrEmpty(tip) ? said : tip + "\n\n" + said;
        }

        // The span a quantity has in the event shown, with a little room: what a range slider runs over.
        private static void Limits(Physics.Event current, string name, out double low, out double high)
        {
            low = double.PositiveInfinity;
            high = double.NegativeInfinity;
            if (Quantities.TryGet(ItemKind.Particle, name, out Quantity quantity))
                for (int i = 0; i < current.Particles.Count; i++)
                {
                    double value = quantity.Evaluate(current, i);
                    if (double.IsNaN(value) || double.IsInfinity(value)) continue;
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
            if (low > high)
            {
                low = 0;
                high = 1;
            }
            double room = Math.Max(0.05 * (high - low), 1e-3 * Math.Max(Math.Abs(low), Math.Abs(high)));
            if (room <= 0) room = 0.5;
            // A quantity that cannot be negative starts its slider at zero.
            low = low >= 0 ? Math.Max(0, low - room) : low - room;
            high += room;
        }
    }
}
