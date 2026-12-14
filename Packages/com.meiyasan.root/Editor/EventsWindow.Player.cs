using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Player;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // Playing the event shown: the play and speed rows, the events kept as a table, and how the event is drawn (stages, tracks, hits).
    public sealed partial class EventsWindow
    {
        /// <summary>What Scale with zoom does, on: a hit's mark sized in the detector, held within a few pixels on screen.</summary>
        internal const string ScaleWithZoomTip = "A hit's mark grows and shrinks with the zoom: its size in the detector (cm), within 2 and 24 pixels on screen, the same rule for every hit. Quiet hits (noise, steps, rejected) are 0.6 of it, a picked particle's 1.7.";
        /// <summary>What Scale with zoom does, off: one size on screen.</summary>
        internal const string OneSizeOnScreenTip = "Every hit's mark one size on screen, in pixels, whatever the zoom: as a picture whose marks keep one size wants. On: its size in the detector, growing and shrinking with the zoom.";

        // How hits are drawn: what colours them, and how large their marks are: a size in the detector that grows and
        // shrinks with the zoom (Scale with zoom), or one size on screen. Always there, so that it is found: greyed, with
        // the reason in its tooltip, while there are no hits to draw.
        private static void HitsSection(Physics.Event current)
        {
            HitLayer hits = EventTools.HitsOnDetector();
            string cannot = hits == null ? "No detector is shown: hits are drawn in one." : current.Hits.Count == 0 ? "The event shown has no hits." : null;
            bool zoom = hits != null && hits.ScaleWithZoom;
            using (new EditorGUI.DisabledScope(cannot != null))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    // the unit is said in the tooltip: a "px" or "cm" after the slider ran the row off a narrow window
                    EditorGUILayout.PrefixLabel(new GUIContent("Hits", cannot ?? (zoom
                        ? $"A mark at each hit, appearing when the clock reaches its time: what colours it, and how large it is in the detector, in centimetres ({HitLayer.DefaultWorldSize:0} at first), growing and shrinking with the zoom within 2 and 24 pixels on screen (Scale with zoom). At 0, one size on screen, in pixels."
                        : "A mark at each hit, appearing when the clock reaches its time: what colours it, and how large it is on screen, in pixels, whatever the zoom (Scale with zoom off).")));
                    if (hits == null)
                    {
                        // no layer to read its colour and size from
                        PanelStyle.InlineNote(new GUIContent("no detector shown", cannot), GUILayout.MinWidth(0));
                        return;
                    }
                    EditorGUI.BeginChangeCheck();
                    var by = (HitColour)EditorGUILayout.EnumPopup(hits.ColourBy, GUILayout.Width(84));
                    // the size the marks are given: in the detector while they scale with the zoom, else on screen
                    if (zoom)
                    {
                        float centimetres = EditorGUILayout.Slider(hits.WorldSize, 0f, HitLayer.MostWorldSize, GUILayout.MinWidth(40));
                        if (!Mathf.Approximately(centimetres, hits.WorldSize)) hits.WorldSize = centimetres;
                    }
                    else
                    {
                        float size = EditorGUILayout.Slider(hits.Size, 2f, 24f, GUILayout.MinWidth(40));
                        if (!Mathf.Approximately(size, hits.Size)) hits.Size = size;
                    }
                    if (by != hits.ColourBy) hits.ColourBy = by;
                    if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
                }
                if (hits != null)
                {
                    bool scale = EditorGUILayout.Toggle(new GUIContent("Scale with zoom", zoom ? ScaleWithZoomTip : OneSizeOnScreenTip), zoom);
                    if (scale != zoom)
                    {
                        hits.ScaleWithZoom = scale;
                        SceneView.RepaintAll();
                    }
                }
            }
            if (cannot != null || hits.ColourBy == HitColour.Particle || TrackLayer.StyleOverride != null) return;
            // the hits' own colours, not the particles': what they run over, and what the legend's then say
            if (hits.ColourBy == HitColour.Energy && hits.EnergyHigh > 0)
                ColourBar(0f, (float)hits.EnergyHigh, "GeV", $"Hits by the energy left, from none to the largest drawn, through {RootPalette.Name}.");
            else if (hits.ColourBy == HitColour.Collection)
                PanelStyle.Note($"Hits by their collection: one colour of {RootPalette.Name} each, in the file's order.");
            if (StageColours.On) PanelStyle.Note("The legend's colours are then the tracks'; its switches still leave hits out.", "With the hits coloured by their energy or their collection, a hit keeps that colour whatever its stage and however well it was reconstructed. What was missed is still drawn as a ring.");
        }


        // ---- The top of the ROOT Viewer: the event shown, what is drawn of it, playing it -----------------

        /// <summary>
        /// Which event is shown, of which list, and its name, in one line; with none shown, why, and what to do.
        /// </summary>
        internal static void EventLine(Physics.Event current)
        {
            int kept = EventPlayer.Events.Count;
            if (kept == 0)
            {
                PanelStyle.InlineNote(new GUIContent("No event yet: Read a file or Fire the gun.", "Read takes the next entries of the event file (" + Where.ViewerEventFile + "); Fire makes new events with the particle gun (" + Where.ViewerGun + "). Both are the first buttons of " + Where.Viewer + "."), GUILayout.MinWidth(0));
                return;
            }
            if (EventPlayer.Index < 0 || current == null || current.IsEmpty)
            {
                PanelStyle.InlineNote(new GUIContent($"{kept:N0} kept, none shown: click one in Events.", "The events kept are listed in " + Where.ViewerEvents + ": a click on one shows it."), GUILayout.MinWidth(0));
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                (int at, int of) = EventPlayer.InItsList;
                bool gun = FireRun.OfTheGun(current);
                FrameOverlay overlay = FrameOverlay.Of(current);
                string unit = overlay != null || FrameOverlay.On && FrameOverlay.TryFrameOf(current, out _, out _) ? "frame" : "event";
                GUILayout.Label(new GUIContent($"{at + 1} / {of} " + (gun ? "fired" : "read"),
                        (EventPlayer.Playing ? "Playing" : "Shown") + $": {unit} {at + 1} of the {of} " + (gun ? "the particle gun fired" : "read from the event file") + " (" + Where.ViewerEvents + "). Stepping stays within that list" + (unit == "frame" ? ", frame by frame (Frame overlay)." : ".")),
                    PanelStyle.HeaderStyle, GUILayout.ExpandWidth(false));
                string holds = $"{current.Particles.Count:N0} particles, {current.Hits.Count:N0} hits" + (current.Tracks.Count > 0 ? $", {current.Tracks.Count:N0} tracks" : "");
                GUILayout.Label(new GUIContent("· " + (overlay != null ? OverlayLine(overlay) : LineName(current)), holds + "\n\n" + Described(current)), PanelStyle.Clipped, GUILayout.MinWidth(0));
            }
        }

        // A frame overlay in the event line: "Frame 12 · 38 candidates kept (3 rejected hidden) · entries 1200–1241".
        private static string OverlayLine(FrameOverlay overlay)
        {
            int shown = overlay.Visible.Count;
            long first = long.MaxValue, last = long.MinValue;
            foreach (Physics.Event c in overlay.Candidates)
            {
                first = Math.Min(first, c.Header.Entry);
                last = Math.Max(last, c.Header.Entry);
            }
            return $"Frame {overlay.Frame} · {shown} candidate" + (shown == 1 ? "" : "s") + " kept" + (overlay.HiddenCount > 0 ? $" ({overlay.HiddenCount} rejected hidden)" : "")
                   + (first == last ? $" · entry {first}" : $" · entries {first}–{last}");
        }

        /// <summary>
        /// What is drawn of the event shown, in a line that is always there (the rows under it never jump):
        /// how many of its particles and hits, its process; or, in amber, why nothing can be seen, with the
        /// one button that changes it.
        /// </summary>
        internal static void WhatIsDrawn(Physics.Event current)
        {
            HitLayer hits = EventTools.HitsOnDetector();
            int particles = current.Particles.Count, passing = Passing(current);
            int drawn = hits != null ? hits.Hits : 0;
            string cause = null, fix = null, fixTip = null;
            Action fixIt = null;
            if (!EventDrawing.ShowTracks && !EventDrawing.ShowHits) cause = "Tracks and hits are both off.";
            else if (countedStagesOff) cause = "Every stage this event holds is off.";
            else if (passing == 0 && drawn == 0) cause = "The filter leaves everything out.";
            if (cause != null)
            {
                fix = "Show all";
                fixTip = ShowAllTip;
                fixIt = ShowEverything;
            }
            else if (current.TimeMax > current.TimeMin && !EventPlayer.Playing && EventPlayer.Progress <= 0.0)
            {
                cause = "The clock is at the start: nothing has happened yet.";
                fix = "End";
                fixTip = "The event at its end, whole: every track drawn, every hit shown.";
                fixIt = EventPlayer.End;
            }
            using (new EditorGUILayout.HorizontalScope(GUILayout.Height(18f)))
            {
                if (cause != null)
                {
                    StatusLine(cause, true, cause);
                    if (PanelStyle.RowButton(fix, fixTip))
                    {
                        fixIt();
                        SceneView.RepaintAll();
                        GUIUtility.ExitGUI();
                    }
                    return;
                }
                string said = $"{passing:N0} / {particles:N0} particles · {drawn:N0} hits";
                string process = ProcessLine(current);
                if (process.Length > 0) said += " · " + process.Replace("  ·  ", " · ");
                // numbers in the order of the hits that do not add up: said in the Console once for the file, noted here for each of its events
                string mismatch = Verdict.Of(current)?.Mismatch ?? string.Empty;
                if (mismatch.Length > 0) said += " · numbers off by hits";
                StatusLine(said, mismatch.Length > 0, said + "\n\nParticles: those the filter and the legend leave drawn, of all the event's. Hits: those drawn. " +
                                                  "Process: the generator's, as the event file names it; reconstructed as: the class the experiment's reconstruction gave the event, with its probability (" + Where.ViewerExperiment + ")." +
                                                  (mismatch.Length > 0 ? "\n\nNumbers off by hits: " + mismatch + ". Numbers read in the order of the hits are not one for each hit, so some are put on other hits than theirs (the Console says more, once for the file)." : string.Empty));
            }
        }

        private static GUIStyle lineGrey, lineAmber;

        /// <summary>
        /// A line that says how something stands, in the room its row leaves: small, grey or (something to
        /// look at) amber, cut with "…" at its end — its beginning says what it is — and whole in its tooltip.
        /// </summary>
        internal static void StatusLine(string text, bool amber, string tooltip)
        {
            if (lineGrey == null)
            {
                lineGrey = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, fixedHeight = 18f, wordWrap = false, normal = { textColor = PanelStyle.Grey } };
                lineAmber = new GUIStyle(lineGrey) { normal = { textColor = PanelStyle.Amber } };
            }
            GUIStyle style = amber ? lineAmber : lineGrey;
            Rect at = GUILayoutUtility.GetRect(GUIContent.none, style, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
            if (UnityEngine.Event.current.type == EventType.Layout) return;
            GUI.Label(at, new GUIContent(PanelStyle.CutAtEnd(text, style, at.width), tooltip), style);
        }

        // What the top rows count of the event shown — the particles the filter leaves, whether every stage it
        // holds is off — counted again only once the event or what is left out has changed: the rows are drawn
        // at every repaint, every frame while an event plays.
        private static Physics.Event countedEvent;
        private static string countedState;
        private static int countedParticles = -1, countedPassing;
        private static bool countedStagesOff;

        /// <summary>How many of the event's particles the filter leaves drawn.</summary>
        internal static int Passing(Physics.Event current)
        {
            string state = ShownState();
            if (ReferenceEquals(current, countedEvent) && current.Particles.Count == countedParticles && state == countedState) return countedPassing;
            countedEvent = current;
            countedParticles = current.Particles.Count;
            countedState = state;
            countedPassing = EventFilter.Current.CountPassing(current);
            countedStagesOff = EveryStageOff(current, EventFilter.Current);
            return countedPassing;
        }

        // Whether every stage the event holds is switched off (the filter's stages, which the legend's colours switch too).
        private static bool EveryStageOff(Physics.Event current, EventFilter filter)
        {
            bool any = false;
            foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
            {
                if (!Holds(current, stage)) continue;
                any = true;
                if (filter.Passes(stage)) return false;
            }
            return any;
        }

        // ---- Show all, and Back ---------------------------------------------------------------------------

        private const string ShowAllTip = "Everything drawn: no filter, every colour of the legend, tracks and hits. Back, in its place then, leaves out again what was left out.";

        // What Show all took away, for Back: kept until anything else changes the filter, the legend or the
        // two switches (what it was changed to is compared with what is now).
        private sealed class LeftOut
        {
            public string Filter, After;
            public bool Tracks, Hits, Missed;
            public readonly List<Reconstructed> Hidden = new List<Reconstructed>();
            public readonly List<Segmented> HiddenJudged = new List<Segmented>(); // the segmented hits' colours, by their judgement
        }

        private static LeftOut beforeShowAll;

        // The filter, the legend's colours and the two switches, as one text: what Back compares.
        private static string ShownState()
        {
            var text = new System.Text.StringBuilder(JsonUtility.ToJson(EventFilter.Current));
            text.Append(EventDrawing.ShowTracks ? "|T" : "|t").Append(EventDrawing.ShowHits ? "H" : "h").Append(StageColours.ShowMissed ? "M" : "m");
            foreach (Reconstructed quality in (Reconstructed[])Enum.GetValues(typeof(Reconstructed)))
                text.Append(StageColours.Shows(quality) ? '1' : '0');
            text.Append('|');
            foreach (Segmented judged in (Segmented[])Enum.GetValues(typeof(Segmented)))
                text.Append(StageColours.Shows(judged) ? '1' : '0');
            return text.ToString();
        }

        /// <summary>
        /// Whether anything of the event is left out: by the filter, by the legend, or tracks or hits off. A step or a repeat
        /// of the reconstruction the experiment leaves off at first is not (<see cref="EventFilter.LeavesNothingOut"/>): only
        /// once switched on and off again.
        /// </summary>
        internal static bool SomethingLeftOut => !EventFilter.Current.LeavesNothingOut || StageColours.AnyHidden || !EventDrawing.ShowTracks || !EventDrawing.ShowHits
                                                 || EventFilter.Current.HideRejectedCandidates;

        /// <summary>
        /// Show all: nothing filtered out (the filter's settings kept, its switches all open), every colour of
        /// the legend, tracks and hits. What was left out is kept for <see cref="Back"/>.
        /// </summary>
        internal static void ShowEverything()
        {
            var was = new LeftOut
            {
                Filter = JsonUtility.ToJson(EventFilter.Current), Tracks = EventDrawing.ShowTracks, Hits = EventDrawing.ShowHits, Missed = StageColours.ShowMissed,
            };
            foreach (Reconstructed quality in (Reconstructed[])Enum.GetValues(typeof(Reconstructed)))
                if (!StageColours.Shows(quality)) was.Hidden.Add(quality);
            foreach (Segmented judged in (Segmented[])Enum.GetValues(typeof(Segmented)))
                if (!StageColours.Shows(judged)) was.HiddenJudged.Add(judged);
            var open = new EventFilter();
            JsonUtility.FromJsonOverwrite(was.Filter, open);
            open.Positive = open.Negative = open.Neutral = true;
            open.Generator = open.Simulation = open.Reconstruction = true;
            open.PrimariesOnly = false;
            open.HiddenPdg.Clear();
            open.HiddenCollections.Clear();
            open.Selection = string.Empty;
            open.TimeWindow = false;
            open.HideRejectedCandidates = open.HideGnnRejected = false; // the Filtering's switches too (Back sets them again)
            foreach (QuantityRange range in open.Ranges)
                if (range != null) range.On = false;
            bool candidatesBack = EventFilter.Current.HideRejectedCandidates;
            EventFilter.Current = open;
            StageColours.ShowAll();
            EventDrawing.ShowTracks = true;
            EventDrawing.ShowHits = true;
            EventFilter.NotifyChanged();
            if (candidatesBack) EventPlayer.ShowAgain(); // the overlay with its rejected candidates
            SceneView.RepaintAll();
            RootViewWindow.RepaintAll();
            was.After = ShownState();
            beforeShowAll = was;
        }

        /// <summary>Whether Back can leave out again what Show all brought back: until anything else changes what is drawn.</summary>
        internal static bool CanGoBack
        {
            get
            {
                if (beforeShowAll == null) return false;
                if (beforeShowAll.After == ShownState()) return true;
                beforeShowAll = null;
                return false;
            }
        }

        /// <summary>Back: what was left out before Show all, left out again.</summary>
        internal static void Back()
        {
            LeftOut was = beforeShowAll;
            beforeShowAll = null;
            if (was == null) return;
            var filter = new EventFilter();
            JsonUtility.FromJsonOverwrite(was.Filter, filter);
            bool candidatesOut = filter.HideRejectedCandidates != EventFilter.Current.HideRejectedCandidates;
            EventFilter.Current = filter;
            foreach (Reconstructed quality in (Reconstructed[])Enum.GetValues(typeof(Reconstructed)))
                StageColours.Show(quality, !was.Hidden.Contains(quality));
            foreach (Segmented judged in (Segmented[])Enum.GetValues(typeof(Segmented)))
                StageColours.Show(judged, !was.HiddenJudged.Contains(judged));
            StageColours.ShowMissed = was.Missed;
            EventDrawing.ShowTracks = was.Tracks;
            EventDrawing.ShowHits = was.Hits;
            EventFilter.NotifyChanged();
            if (candidatesOut) EventPlayer.ShowAgain();
            SceneView.RepaintAll();
            RootViewWindow.RepaintAll();
        }

        // ---- Viewer > Events -------------------------------------------------------------------------------

        /// <summary>How many events are picked, in both lists.</summary>
        internal int PickedCount => (fileList.Picked?.Count ?? 0) + (gunList.Picked?.Count ?? 0);

        /// <summary>The fired events picked in Viewer > Events, in the list's order.</summary>
        internal List<Physics.Event> PickedFired()
        {
            var those = new List<Physics.Event>();
            if (gunList.Picked == null) return those;
            foreach (Physics.Event one in EventPlayer.Events)
                if (gunList.Picked.Contains(one)) those.Add(one);
            return those;
        }

        // The events kept are two lists, never mixed: what a file holds, read as it is, and what the particle
        // gun fired (and Geant4 simulated here). The rows of one of them in the player's list.
        private List<int> Rows(bool ofTheGun, out IReadOnlyList<Physics.Event> kept)
        {
            kept = EventPlayer.Events;
            List<int> rows = RowsOf(kept, ofTheGun, out _);
            var all = kept;
            fileList.Picked.RemoveWhere(one => !Contains(all, one));
            gunList.Picked.RemoveWhere(one => !Contains(all, one));
            return rows;
        }

        /// <summary>
        /// The rows of one list (read, or fired) among the events kept: the candidates left out (Hide rejected) not among
        /// them, but for the one shown; <paramref name="hidden"/>, how many were left out.
        /// </summary>
        internal static List<int> RowsOf(IReadOnlyList<Physics.Event> kept, bool ofTheGun, out int hidden)
        {
            var rows = new List<int>();
            hidden = 0;
            for (int i = 0; i < kept.Count; i++)
            {
                if (FireRun.OfTheGun(kept[i]) != ofTheGun) continue;
                if (i != EventPlayer.Index && FrameOverlay.Hidden(kept[i])) hidden++;
                else rows.Add(i);
            }
            return rows;
        }

        /// <summary>
        /// Viewer > Events: the events kept, those read and those fired, each list under its own head (Replace,
        /// Forget all); what can be done with the fired ones picked. A click on a row shows it; Ctrl or Cmd adds
        /// or takes one, Shift a run, and the × of a picked row forgets all those picked.
        /// </summary>
        internal void EventsPage()
        {
            if (RootViewWindow.Everyday)
            {
                if (EventPlayer.Events.Count == 0)
                    PanelStyle.Note("No event yet: Read a file or Fire the gun, at the top.", "Read takes the next entries of the event file (" + Where.ViewerEventFile + "), as the file has them; Fire makes new events with the particle gun (" + Where.ViewerGun + ").");
                else
                {
                    List<int> read = Rows(false, out IReadOnlyList<Physics.Event> kept);
                    List<int> fired = Rows(true, out _);
                    ListHead(false, read, kept);
                    if (read.Count > 0) EventTable(kept, read, fileList, false);
                    EditorGUILayout.Space(4);
                    ListHead(true, fired, kept);
                    if (fired.Count > 0)
                    {
                        EventTable(kept, fired, gunList, true);
                        ActionRow(kept, fired);
                    }
                }
            }
            if (RootViewWindow.More)
            {
                SimulateTheRestRow();
                StepLog(FireRun.Generation, 0);
                StepLog(FireRun.Simulation, 1, false);
                StepLog(FireRun.Reconstruction, 2, false);
                LastGeant4Line();
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(fileList.Height <= 0f && gunList.Height <= 0f))
                        if (GUILayout.Button(new GUIContent("Reset list heights", "Both lists as tall as their rows, up to eight, as at first (the grip under a list makes it taller or shorter)."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        {
                            fileList.Height = 0f;
                            gunList.Height = 0f;
                        }
                }
            }
        }

        // A list's head: READ or FIRED and how many, then Replace and Forget all of that list.
        private void ListHead(bool ofTheGun, List<int> rows, IReadOnlyList<Physics.Event> kept)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                string tip = ofTheGun
                    ? "Events the particle gun fired (Fire, at the top), simulated here as " + Where.ViewerGun + " says. Simulate, Reconstruct and Write work on them."
                    : "Events read from the event file (Read, at the top), as the file has them: its generation, its own simulation and its reconstruction. Nothing is run on them here.";
                RowsOf(kept, ofTheGun, out int hidden);
                if (hidden > 0) tip += $"\n\n{hidden:N0} candidates the classifier rejected are not listed: Hide rejected is on (Filtering, at the top).";
                GUILayout.Label(new GUIContent((ofTheGun ? "FIRED" : "READ") + " · " + (rows.Count == 0 ? "none" : rows.Count.ToString("N0")) + (hidden > 0 ? $" · {hidden:N0} rejected hidden" : ""), tip), EditorStyles.miniBoldLabel, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                bool replace = GUILayout.Toggle(ofTheGun ? replaceOnFire : replaceOnRead, new GUIContent("Replace", "On: the events of the next " + (ofTheGun ? "Fire" : "Read") + " take the place of this list's. Off: they are added after them."), GUILayout.ExpandWidth(false));
                if (ofTheGun) replaceOnFire = replace;
                else replaceOnRead = replace;
                using (new EditorGUI.DisabledScope(rows.Count == 0 && hidden == 0))
                    if (PanelStyle.RowButton("Forget all", "Forget every event of this list" + (hidden > 0 ? ", the rejected candidates hidden too." : ".")))
                    {
                        // every event of the list, those Hide rejected leaves out of its rows too
                        var those = new HashSet<Physics.Event>();
                        for (int i = 0; i < kept.Count; i++)
                            if (FireRun.OfTheGun(kept[i]) == ofTheGun) those.Add(kept[i]);
                        EventPlayer.Remove(those);
                        (ofTheGun ? gunList : fileList).Picked.Clear();
                        Shown();
                    }
            }
        }

        // The events last written from the row, and which write that was: while they are still the ones it acts
        // on and no other write came after, it says how the write went in place of which they are.
        private static List<Physics.Event> writtenFromHere;
        private static int writtenAt = -1;

        // What is done with fired events: those picked, or the one shown when it is fired and none is picked.
        // Simulate (again) with Geant4, Reconstruct with the experiment's command, Write as an EDM4hep file.
        private void ActionRow(IReadOnlyList<Physics.Event> kept, List<int> rows)
        {
            var those = new List<Physics.Event>();
            foreach (int i in rows)
                if (gunList.Picked.Contains(kept[i])) those.Add(kept[i]);
            bool picked = those.Count > 0;
            if (!picked && EventPlayer.Index >= 0 && rows.Contains(EventPlayer.Index)) those.Add(kept[EventPlayer.Index]);
            if (those.Count == 0)
            {
                PanelStyle.Note("Pick fired events, or show one, to simulate, reconstruct or write them.");
                return;
            }
            string which = picked ? (those.Count == 1 ? "the one picked" : $"{those.Count} picked") : "the one shown";
            string said = which, saidTip = which;
            bool writeFailed = false;
            if (writtenFromHere != null && PodioWriter.Writes == writtenAt && SameEvents(writtenFromHere, those) && !string.IsNullOrEmpty(PodioWriter.Status))
            {
                said = PodioWriter.Status;
                writeFailed = !PodioWriter.Writing && PodioWriter.LastFailed;
                saidTip = said + (PodioWriter.Writing ? "" : writeFailed ? "\n\nAlso said in " + Where.WriterEvents + "." : "\n\nThe file, to reveal or read back: " + Where.WriterEvents + ".");
            }
            string busy = BusyWith;
            // Simulate: each of them through Geant4, in the geometry and field shown
            string cannotSimulate = busy != null ? "Busy: " + busy : null;
            bool again = true;
            foreach (Physics.Event one in those)
            {
                cannotSimulate = cannotSimulate ?? FireRun.CannotSimulate(one);
                if (CountOf(one, ItemKind.Particle, Stage.Simulation) + CountOf(one, ItemKind.Hit, Stage.Simulation) == 0) again = false;
            }
            // Reconstruct: one at a time, in an experiment's scene
            EventDisplay display = EventDisplay.OfActiveScene();
            string cannotReconstruct = display == null ? null
                : busy != null ? "Busy: " + busy
                : those.Count > 1 ? "One event at a time: pick one."
                : EventDisplayRun.CannotReconstruct(those[0], display);
            string cannotWrite = busy != null ? "Busy: " + busy : PodioWriter.Unavailable();
            bool narrow = PanelStyle.LineWidth < 360f;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(cannotSimulate != null))
                    if (GUILayout.Button(new GUIContent(again ? "Simulate again" : "Simulate", cannotSimulate ?? "Through Geant4, in the geometry and field shown: " + which + ". A new simulation takes the place of the one an event holds, in its row."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        Geant4Tools.Simulate(those);
                        TopLine.Clear();
                        GUIUtility.ExitGUI();
                    }
                if (display != null)
                    using (new EditorGUI.DisabledScope(cannotReconstruct != null))
                        if (GUILayout.Button(new GUIContent("Reconstruct", cannotReconstruct ?? ReconstructSaid(display, those[0])), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        {
                            EventDisplayRun.Reconstruct(display, those[0]);
                            TopLine.Clear();
                            RootViewWindow.RepaintAll();
                            GUIUtility.ExitGUI();
                        }
                using (new EditorGUI.DisabledScope(cannotWrite != null))
                    if (GUILayout.Button(new GUIContent("Write…", cannotWrite ?? "As an EDM4hep file, for any EDM4hep reader: " + which + ". " + PodioWriter.NamesNote + " The file and how it went: " + Where.WriterEvents + "."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        int before = PodioWriter.Writes;
                        WriterWindow.WriteEvents(those); // a file asked for, then written: not if the dialog is cancelled
                        if (PodioWriter.Writes != before)
                        {
                            writtenFromHere = new List<Physics.Event>(those);
                            writtenAt = PodioWriter.Writes;
                        }
                        GUIUtility.ExitGUI();
                    }
                if (!narrow) StatusLine(said, writeFailed, saidTip);
                else GUILayout.FlexibleSpace();
            }
            if (narrow)
            {
                if (writeFailed) PanelStyle.Warning(said, saidTip);
                else PanelStyle.Note(said, saidTip);
            }
            if (display != null && EventDisplayRun.OfAnEvent && !EventDisplayRun.Running && !EventDisplayRun.LastFailed && !string.IsNullOrEmpty(EventDisplayRun.Status))
                PanelStyle.Note(EventDisplayRun.Status, string.IsNullOrEmpty(EventDisplayRun.StatusMore) ? null : EventDisplayRun.StatusMore);
        }

        // What Reconstruct does with the event picked, in its tooltip: with a step that simulates, the experiment's steps from
        // its generation (EventDisplayRun.ReconstructSays); else its steps or its command on the event written as an EDM4hep
        // file, which keeps RootView's part names.
        private static string ReconstructSaid(EventDisplay display, Physics.Event one) =>
            display.Simulator != null
                ? EventDisplayRun.ReconstructSays(display, one)
                : display.Steps != null
                    ? $"With the experiment's steps ({PipelineRunner.PipelineWhere}), on the event written as an EDM4hep file: the result takes its place, in its row.\n\n{PodioWriter.NamesNote}"
                    : $"With the experiment's command ({Where.ViewerExperiment} > Expand > Command), on the event written as an EDM4hep file: the result takes its place, in its row.\n\n{PodioWriter.NamesNote}";

        private static bool SameEvents(List<Physics.Event> a, List<Physics.Event> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }

        /// <summary>
        /// How events play, set once and seldom (under the ▾ at the end of the play row): what happens at an
        /// event's end, whether going to another keeps the time, whether quiet stretches are skipped, the
        /// pace; in a narrow window the steps back and on too, which the play row has no room for.
        /// </summary>
        internal static void PlayingOptions(Physics.Event current)
        {
            bool playable = current != null && !current.IsEmpty && current.TimeMax > current.TimeMin;
            using (new EditorGUI.DisabledScope(!playable))
            {
                if (PanelStyle.LineWidth < StepsWidth)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(new GUIContent("Step", "A fiftieth of the event, back or on."), GUILayout.Width(PanelStyle.NameWidth));
                        if (GUILayout.Button(Icon("Animation.PrevKey", "A step back: a fiftieth of the event"), EditorStyles.miniButtonLeft, GUILayout.Width(30), GUILayout.Height(20))) { EventPlayer.Step(-0.02); SceneView.RepaintAll(); }
                        if (GUILayout.Button(Icon("Animation.NextKey", "A step on: a fiftieth of the event"), EditorStyles.miniButtonRight, GUILayout.Width(30), GUILayout.Height(20))) { EventPlayer.Step(0.02); SceneView.RepaintAll(); }
                        GUILayout.FlexibleSpace();
                    }
                // at the end: stop there, play it again, or the next event — one choice
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("At the end", "What happens when the event has played to its end. (Attract mode plays the events at random whatever is set here.)"), GUILayout.Width(PanelStyle.NameWidth));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        var choices = new[]
                        {
                            new GUIContent("Stop", "Stop at the end, the event whole."),
                            new GUIContent("Loop", "Play this event again and again."),
                            new GUIContent("Next", "Go on to the next event of its list; after the last, the first again."),
                        };
                        int now = (int)EventPlayer.AtTheEnd, chosen = PanelStyle.Segmented(now, choices);
                        if (chosen != now) EventPlayer.AtTheEnd = (EventPlayer.EndAction)chosen;
                    }
                }
                // the grace time: how long the event stays whole at its end before it begins again or the next one does
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool stops = EventPlayer.AtTheEnd == EventPlayer.EndAction.Stop;
                    GUILayout.Label(new GUIContent("Hold", stops ? EventPlayer.HoldTip + " Stop holds the event at its end for good: a grace time is for Loop and Next." : EventPlayer.HoldTip), GUILayout.Width(PanelStyle.NameWidth));
                    using (new EditorGUI.DisabledScope(stops))
                    using (new EditorGUILayout.VerticalScope())
                    {
                        var holds = new GUIContent[EventPlayer.HoldChoices.Length];
                        for (int i = 0; i < holds.Length; i++)
                        {
                            double seconds = EventPlayer.HoldChoices[i];
                            holds[i] = new GUIContent(EventPlayer.HoldText(seconds), seconds <= 0
                                ? "No grace time: the event begins again, or the next one begins, as soon as it has played to its end."
                                : $"The event stays whole at its end for {EventPlayer.HoldText(seconds)} before it begins again or the next one begins.");
                        }
                        int now = EventPlayer.HoldChoiceIndex, chosen = PanelStyle.Segmented(now, holds);
                        if (chosen != now) EventPlayer.HoldSeconds = EventPlayer.HoldChoices[chosen];
                    }
                }
                PanelStyle.Pills(new GUIContent("Clock", "How the clock goes from an event to another, and through an event."), new List<PanelStyle.Pill>
                {
                    PanelStyle.Pill.Switch("Keep time", "Before, after or picking an event keeps the time into it.", EventPlayer.KeepTime, () => EventPlayer.KeepTime = !EventPlayer.KeepTime),
                    PanelStyle.Pill.Switch("Skip quiet", $"Stretches where nothing new appears are not waited through, and once 99 % of the event has appeared, a long tail of stragglers (more than {EventPlayer.TailSeconds:0} s of play) is shown at once; a short one is played. While things happen, the pace is the one set here.", EventPlayer.SkipQuiet, () => EventPlayer.SkipQuiet = !EventPlayer.SkipQuiet),
                    // lit while held: every event gone to is shown at its end, until Play, a step or a scrub
                    PanelStyle.Pill.Switch("End", "Every event at its end, whole: every track drawn, every hit shown — this one and any you go to next, until Play, a step or the slider.", EventPlayer.AtEnd, () => { EventPlayer.End(); SceneView.RepaintAll(); }),
                });
                // the slow-down: one number, how many milliseconds of play one nanosecond of the event takes
                using (new EditorGUILayout.HorizontalScope())
                {
                    const string SlowTip = "How many milliseconds of play one nanosecond of the event takes: a larger number plays slower. Type it, or step by ten. Every event plays in proportion to its own length.";
                    EditorGUILayout.PrefixLabel(new GUIContent("Slow-down", SlowTip));
                    double ms = EditorGUILayout.DoubleField(EventPlayer.SecondsPerNanosecond * 1000.0, GUILayout.MinWidth(40));
                    PanelStyle.InlineNote(new GUIContent("ms/ns", SlowTip), GUILayout.ExpandWidth(false));
                    if (Math.Abs(ms - EventPlayer.SecondsPerNanosecond * 1000.0) > 1e-9 && ms > 0) EventPlayer.SecondsPerNanosecond = ms / 1000.0;
                    if (GUILayout.Button(new GUIContent("÷10", "A tenth of the slow-down: ten times faster"), EditorStyles.miniButtonLeft, GUILayout.Width(32))) { EventPlayer.SecondsPerNanosecond = EventPlayer.SecondsPerNanosecond / 10.0; GUI.FocusControl(null); }
                    if (GUILayout.Button(new GUIContent("×10", "Ten times the slow-down: ten times slower"), EditorStyles.miniButtonRight, GUILayout.Width(32))) { EventPlayer.SecondsPerNanosecond = EventPlayer.SecondsPerNanosecond * 10.0; GUI.FocusControl(null); }
                }
                if (playable)
                {
                    double whole = EventPlayer.DurationOf(current), played = EventPlayer.PlayedSecondsOf(current);
                    PanelStyle.Note(EventPlayer.SkipQuiet && played < 0.95 * whole ? $"This event plays in {Seconds(played)} (of {Seconds(whole)}, the quiet stretches skipped)." : $"This event plays in {Seconds(whole)}.");
                }
            }
        }

        // Narrower than this, the play row leaves its steps back and on to the playing options.
        private const float StepsWidth = 320f;

        // A length of play in a few characters: 0.4 s, 12 s, 3 min, 2.5 h.
        private static string Seconds(double seconds) =>
            seconds < 10 ? $"{seconds:0.#} s" : seconds < 120 ? $"{seconds:0} s" : seconds < 7200 ? $"{seconds / 60:0} min" : $"{seconds / 3600:0.#} h";

        // What is set once and seldom: the tail, tracks seen through the detector, how hits are drawn,
        // and the account of every hit.
        private const string StageColoursPref = "RootView.StageColours";
        // the judgement's switch of old (right or wrong, else by collision): what the choice starts from until one is made
        private const string JudgeSegmentationPref = "RootView.JudgeSegmentation";
        private const string HighlightPref = "RootView.Highlight"; // of before: the stage, or -1: none
        private const string LitPref = "RootView.LitStages"; // the stages lit, one bit each; 0: all
        private const string HighlightBackgroundPref = "RootView.HighlightBackground"; // the background highlighted (the stage's then -1)
        private const string SegmentationOnPref = "RootView.SegmentationColours";
        private const string SegmentationPref = "RootView.Segmentation";
        private const string FrameOverlayPref = "RootView.FrameOverlay"; // a time frame's candidates laid over one another

        [InitializeOnLoadMethod]
        private static void RecallStageColours()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            StageColours.On = EditorPrefs.GetBool(StageColoursPref, true);
            if (EditorPrefs.HasKey(LitPref)) StageColours.Lit = EditorPrefs.GetInt(LitPref, 1 << (int)Stage.Reconstruction);
            else
            {
                // kept before the stages added up: one stage, or -1: none
                int one = EditorPrefs.GetInt(HighlightPref, (int)Stage.Reconstruction);
                StageColours.Highlight = one >= 0 && one <= 2 ? (Stage?)(Stage)one : null;
            }
            if (EditorPrefs.GetBool(HighlightBackgroundPref, false))
            {
                // (highlighting draws the background: left out as the session kept it, the highlight waits for it)
                bool shown = StageColours.ShowBackground;
                StageColours.HighlightBackground = true;
                StageColours.ShowBackground = shown;
            }
            StageColours.SegmentationOn = EditorPrefs.GetBool(SegmentationOnPref, true);
            int chosen = EditorPrefs.GetInt(SegmentationPref, EditorPrefs.GetBool(JudgeSegmentationPref, true) ? (int)SegmentationColouring.RightOrWrong : (int)SegmentationColouring.Collisions);
            StageColours.Segmentation = chosen >= 0 && chosen <= 2 ? (SegmentationColouring)chosen : SegmentationColouring.RightOrWrong;
            FrameOverlay.On = EditorPrefs.GetBool(FrameOverlayPref, false);
        }

        // ---- The categories: Colours, Generated, Simulated, Reconstructed, Background; then the Filtering ----------

        // The categories, by stage, as their rows name them, and what each is.
        private static readonly Stage[] CategoryStages = { Stage.Generator, Stage.Simulation, Stage.Reconstruction };
        private static readonly string[] CategoryNames = { "Generated", "Simulated", "Reconstructed" };
        private static readonly string[] CategoryTips =
        {
            "What the generator made: the collision itself, before any detector.",
            "What the simulation made of it in the detector: its particles and the hits they left.",
            "What the reconstruction concluded: its hits, tracks and clusters.",
        };
        private const string LooksTip = " Off: left out. Grey: drawn grey and faint under what is in colour. On: in its own colours. The categories On add up, and whenever one is shown, one is On.";
        private static readonly string[] LookNames = { "Off", "Grey", "On" };
        private static readonly string[] LookTips =
        {
            "Left out: not drawn.",
            "Drawn grey and faint, under the categories in colour.",
            "In its own colours.",
        };

        /// <summary>What the Colours row's All does.</summary>
        internal const string AllInColourTip = "Every category shown in its own colours, the background and the noise in theirs: nothing greyed.";
        /// <summary>Why the segmentation's colours wait.</summary>
        internal const string ReconstructedNotOnTip = "Reconstructed is not On: put it On to see these colours.";
        /// <summary>Why Right / wrong is not offered on a frame overlay.</summary>
        internal const string JudgeWithOverlayOffTip = "Not on a frame overlay: judge a candidate with Frame overlay off.";
        /// <summary>What the background is, for its row.</summary>
        internal const string BackgroundTip = "Background: what was merged into the event from other sources (beam gas, synchrotron radiation, other collisions), drawn in its own colour at every stage.";
        /// <summary>The background's three looks.</summary>
        internal static readonly string[] BackgroundLookNames = { "Off", "Shown", "Highlight" };
        internal static readonly string[] BackgroundLookTips =
        {
            "Left out: its particles' tracks, their hits, what was reconstructed of it alone and the towers of those hits.",
            "Drawn in its own colour, beside the rest.",
            "In its own colour, everything else grey and faint under it. Picking a category's look lets it go.",
        };
        /// <summary>What the Filtering rows are.</summary>
        internal const string FilteringTip = "What is left out or lit beyond the categories: a time frame's candidates laid over one another, what the classifier and the segmentation rejected, one candidate or one collision lit (the rest grey).";

        /// <summary>
        /// The categories of the event shown, a row each, its legend's colours on the line under it while the stage colours
        /// are on: Colours (All), Generated, Simulated, Reconstructed (with its segmentation's colours), Background; then the
        /// Filtering. Under the play row of the ROOT Viewer.
        /// </summary>
        public static void CategoryRows(Physics.Event current)
        {
            List<Chip> chips = StageColours.On ? LegendChips(current) : null;
            ColoursRow();
            foreach (Stage stage in CategoryStages)
            {
                CategoryRow(current, stage);
                Stage mine = stage;
                if (chips != null) DrawChips(chips, c => (c.Of ?? c.Under) == mine);
            }
            if (StageColours.HasBackground(current)) BackgroundRow();
            if (chips != null) DrawChips(chips, c => c.Of == null && c.Under == null);
            if (PlayControls.FilteringOffered(current)) FilteringRows(current);
        }

        // A click's work, then the window drawn again from the start (what it was drawn from has changed).
        private static void Then(Action work)
        {
            work();
            GUIUtility.ExitGUI();
        }

        private static void RepaintViews()
        {
            SceneView.RepaintAll();
            RootViewWindow.RepaintAll(); // the Player's rows and the Scene band, wherever they were not clicked
        }

        // Colours: All, every category shown in its colours.
        private static void ColoursRow()
        {
            bool all = StageColours.Lit == 0 && !StageColours.HighlightBackground;
            PanelStyle.Pills(new GUIContent("Colours", "Which categories are in their colours: each one's On, below. All: every category shown in them."), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("All", AllInColourTip, all, () => Then(SetAllInColour)),
            });
        }

        // A category: Off, Grey or On; the generator's particle options, the reconstruction's segmentation colours.
        private static void CategoryRow(Physics.Event current, Stage stage)
        {
            EventFilter filter = EventFilter.Current;
            StageLook look = StageColours.LookOf(stage, filter);
            string holds = StageColours.Holds(current, stage) ? string.Empty : " The event shown holds nothing of it.";
            var pills = new List<PanelStyle.Pill>();
            for (int k = 0; k < LookNames.Length; k++)
            {
                var one = (StageLook)k;
                bool can = StageColours.CanSetLook(stage, one, filter);
                pills.Add(PanelStyle.Pill.Switch(LookNames[k], (can ? LookTips[k] : StageColours.LastInColourTip) + holds, look == one, () => Then(() => SetLook(stage, one)), can));
            }
            if (stage == Stage.Generator)
            {
                bool shown = look != StageLook.Off;
                string off = shown ? string.Empty : " Generated is Off: show it to use this.";
                pills.Add(PanelStyle.Pill.Note("·", null));
                pills.Add(PanelStyle.Pill.Switch("Primaries only", PrimariesOnlyTip + off, filter.PrimariesOnly, () => Then(() =>
                {
                    filter.PrimariesOnly = !filter.PrimariesOnly;
                    FilterChanged(filter);
                    RepaintViews();
                }), shown));
                pills.Add(PanelStyle.Pill.Switch("One path each", OnePathEachTip + off, filter.GeneratorOnlyWhereNotSimulated, () => Then(() =>
                {
                    filter.GeneratorOnlyWhereNotSimulated = !filter.GeneratorOnlyWhereNotSimulated;
                    FilterChanged(filter);
                    RepaintViews();
                }), shown));
            }
            else if (stage == Stage.Reconstruction) SegmentationPills(current, pills, look);
            PanelStyle.Pills(new GUIContent(CategoryNames[(int)stage], CategoryTips[(int)stage] + LooksTip), pills);
        }

        // What the colours of the reconstruction's segmentation into collisions show: off (its stage's own colours), each
        // hit's collision, right or wrong against the truth, or what was kept and dropped. For an event with a segmentation
        // alone; usable while Reconstructed is On (and not under the background highlighted, which greys it).
        private static void SegmentationPills(Physics.Event current, List<PanelStyle.Pill> pills, StageLook look)
        {
            Verdict verdict = Verdict.Of(current);
            if (verdict == null || !verdict.HasSegmentation) return;
            bool litBackground = StageColours.BackgroundHighlightedIn(current);
            bool open = look == StageLook.On && !litBackground;
            SegmentationColouring? drawn = StageColours.SegmentationOf(current, StageColours.LitIn(current));
            bool canJudge = StageColours.CanJudgeSegmentation(current);
            string maker = !string.IsNullOrEmpty(verdict.By) ? "the " + verdict.By : "the reconstruction";
            string greyed = open ? "" : "\n\n" + (look != StageLook.On ? ReconstructedNotOnTip : "The reconstruction is drawn grey under the background highlighted: show the background without its highlight to see these colours.");
            const string Unscored = " What was not scored: grey and faint, under the rest.";
            pills.Add(PanelStyle.Pill.Note("· colours", "What the colours of the reconstruction's segmentation into collisions show, hits and towers alike, while Reconstructed is On. The legend under the row names what is drawn." + greyed, open));
            pills.Add(PanelStyle.Pill.Switch("Off", "The segmented hits and towers in their stage's own colours, as if there were no segmentation." + greyed, open && !StageColours.SegmentationOn, () => Then(() => SetSegmentation(null)), open));
            pills.Add(PanelStyle.Pill.Switch("Collisions", $"Each segmented hit in the colour of the collision {maker} put it in, its towers alike; what it rejected grey." + Unscored + greyed,
                open && drawn == SegmentationColouring.Collisions, () => Then(() => SetSegmentation(SegmentationColouring.Collisions)), open));
            pills.Add(PanelStyle.Pill.Switch("Right / wrong", (canJudge
                    ? $"Each segmented hit by whether {maker} put it in the right collision, held against the truth: right green, shared orange, wrong red; what it rejected smaller and fainter, and what it rejected rightly (noise) grey."
                    : FrameOverlay.IsOverlay(current) ? JudgeWithOverlayOffTip
                    : "Not for this event: it holds no truth to hold the segmentation against (the true collision of each hit, or simulated hits and a ground truth); its collisions' colours instead.") + greyed,
                open && drawn == SegmentationColouring.RightOrWrong, () => Then(() => SetSegmentation(SegmentationColouring.RightOrWrong)), open && canJudge));
            pills.Add(PanelStyle.Pill.Switch("Kept / dropped", $"The filtering of {maker}: what it kept in a collision bright, what it rejected in a quiet colour of its own, smaller and fainter, under the rest." + Unscored + greyed,
                open && drawn == SegmentationColouring.KeptOrDropped, () => Then(() => SetSegmentation(SegmentationColouring.KeptOrDropped)), open));
        }

        // The background: Off, Shown or Highlight. For an event that holds some.
        private static void BackgroundRow()
        {
            BackgroundLook now = StageColours.BackgroundLookNow;
            var pills = new List<PanelStyle.Pill>();
            for (int k = 0; k < BackgroundLookNames.Length; k++)
            {
                var one = (BackgroundLook)k;
                pills.Add(PanelStyle.Pill.Switch(BackgroundLookNames[k], BackgroundLookTips[k], now == one, () => Then(() => SetBackgroundLook(one))));
            }
            PanelStyle.Pills(new GUIContent("Background", BackgroundTip), pills);
        }

        // ---- the Filtering: a frame's candidates laid over one another, what was rejected left out, the cursors ----

        // The frames whose every candidate was read (Read whole frame): their source, run and number.
        private static readonly HashSet<(string Source, long Run, long Frame)> framesReadWhole = new HashSet<(string, long, long)>();

        private static void FilteringRows(Physics.Event current)
        {
            FrameOverlay overlay = FrameOverlay.Of(current);
            var pills = new List<PanelStyle.Pill>();
            if (PlayControls.OverlayOffered(current))
                pills.Add(PanelStyle.Pill.Switch("Frame overlay", PlayControls.FrameOverlayTip, FrameOverlay.On, () => Then(() => SetFrameOverlay(!FrameOverlay.On))));
            pills.Add(PanelStyle.Pill.Switch($"Hide rejected ({PlayControls.Rejected(current)})", PlayControls.HideRejectedTip + (overlay != null ? " Counted: the frame shown's." : " Counted: the events kept."),
                PlayControls.HideRejected, () => Then(() => SetHideRejected(!PlayControls.HideRejected))));
            if (PlayControls.HasSegmentation(current))
                pills.Add(PanelStyle.Pill.Switch("Hide GNN noise", PlayControls.HideGnnNoiseTip, PlayControls.HideGnnNoise, () => Then(() => SetHideGnnRejected(!PlayControls.HideGnnNoise))));
            PanelStyle.Pills(new GUIContent("Filtering", FilteringTip), pills);
            CandidateRow(current, overlay);
            CollisionCursorRow(current, overlay);
        }

        // The candidate lit on a frame overlay: before, which, after, all; and every candidate of the frame read. A
        // candidate alone in its frame with the overlay on: that, and the read.
        private static void CandidateRow(Physics.Event current, FrameOverlay overlay)
        {
            bool alone = overlay == null && FrameOverlay.On && FrameOverlay.TryFrameOf(current, out _, out _);
            if (overlay == null && !alone) return;
            var pills = new List<PanelStyle.Pill>();
            if (overlay != null)
            {
                int lit = FrameOverlay.CandidateLitIn(current);
                pills.Add(PanelStyle.Pill.Switch("◀", "The candidate before: from All the last, from the first All.", false, () => Then(() => StepCandidate(-1))));
                pills.Add(PanelStyle.Pill.Note(PlayControls.CandidateText(current), PlayControls.CandidateTip(current)));
                pills.Add(PanelStyle.Pill.Switch("▶", "The candidate after: from All the first, from the last All.", false, () => Then(() => StepCandidate(1))));
                pills.Add(PanelStyle.Pill.Switch("All", "Every candidate lit, each one's reconstruction in its own colour.", lit < 0, () => Then(() => LightCandidate(-1))));
            }
            else pills.Add(PanelStyle.Pill.Note("alone in its frame", "No other candidate of its time frame is kept: nothing to lay over it. Read whole frame reads them."));
            string cannot = CannotReadWholeFrame(current, overlay);
            pills.Add(PanelStyle.Pill.Switch("Read whole frame", cannot ?? "Reads every candidate of the frame from the event file, and keeps those not kept yet beside the others: one read, the file's event headers scanned.",
                false, () => Then(() => ReadWholeFrame(current, overlay)), cannot == null));
            PanelStyle.Pills(new GUIContent("Candidate", "The candidate lit, the others grey; All: each in its own colour. A click on a row of the list lights its candidate too."), pills);
        }

        // Why the frame's candidates cannot be read now; null: they can.
        private static string CannotReadWholeFrame(Physics.Event current, FrameOverlay overlay)
        {
            Physics.Event one = overlay != null ? overlay.Candidates[0] : current;
            int k = Verdict.Layout?.CandidatesPerFrame ?? 0;
            if (k <= 0 || !FrameOverlay.TryFrameOf(one, out long frame, out _)) return "The scene's layout says its events are no candidates of time frames.";
            if (PodioTools.Reading) return "Busy: events are being read.";
            if (framesReadWhole.Contains((one.Header.Source ?? string.Empty, one.Header.Run, frame))) return "Every candidate of the frame is kept.";
            if (string.IsNullOrEmpty(PodioTools.File) || PodioTools.Provider != "podio" || !System.IO.File.Exists(PodioTools.File)
                || !string.Equals(System.IO.Path.GetFileName(PodioTools.File), one.Header.Source, StringComparison.Ordinal))
                return "The frame's file is not the event file chosen (" + Where.ViewerEventFile + "): choose it there to read the frame.";
            return null;
        }

        // Every candidate of the frame read, those not kept yet kept after the frame's last; the overlay made again.
        private static void ReadWholeFrame(Physics.Event current, FrameOverlay overlay)
        {
            Physics.Event one = overlay != null ? overlay.Candidates[0] : current;
            if (!FrameOverlay.TryFrameOf(one, out long frame, out _)) return;
            List<Physics.Event> read = PodioTools.ReadFrame(PodioTools.File, frame, Verdict.Layout.CandidatesPerFrame, out string problem);
            if (read == null)
            {
                Debug.LogWarning("RootView: " + problem);
                RepaintViews();
                return;
            }
            IReadOnlyList<Physics.Event> kept = EventPlayer.Events;
            Physics.Event last = null;
            foreach (Physics.Event e in kept)
                if (FrameOverlay.SameFrame(one, e)) last = e;
            foreach (Physics.Event e in read)
            {
                bool known = false;
                foreach (Physics.Event k in kept)
                    if (k.Header.Number == e.Header.Number && string.Equals(k.Header.Source, e.Header.Source, StringComparison.Ordinal)) { known = true; break; }
                if (known) continue;
                EventPlayer.InsertAfter(last, e);
                last = e;
            }
            framesReadWhole.Add((one.Header.Source ?? string.Empty, one.Header.Run, frame));
            EventTools.LayerOnDetector();
            EventTools.HitsOnDetector();
            EventPlayer.ShowAgain();
            RepaintViews();
        }

        // The collision lit: All, or one of the target's (the candidate lit on an overlay, else the event); the collisions
        // the GNN predicted held against those found.
        private static void CollisionCursorRow(Physics.Event current, FrameOverlay overlay)
        {
            IReadOnlyList<FrameCollisions.Collision> all = PlayControls.CollisionsOffered(current);
            if (overlay == null && all.Count < 1) return;
            bool canLight = overlay == null || FrameOverlay.CandidateLitIn(current) >= 0;
            string wait = canLight ? null : PlayControls.LightACandidateFirst;
            Physics.Event target = FrameOverlay.Target(current);
            int lit = FrameOverlay.CollisionLitIn(current);
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("All", wait ?? "Every collision in its colours, none greyed.", lit < 1, () => Then(() => LightCollision(0)), canLight),
            };
            for (int k = 1; k <= all.Count; k++)
            {
                int mine = k;
                pills.Add(PanelStyle.Pill.Switch(PlayControls.CollisionName(all[k - 1], k), CollisionTooltip(target, all[k - 1], true), lit == k, () => Then(() => LightCollision(mine)), canLight));
            }
            string said = canLight ? PlayControls.MultiplicityText(current) : PlayControls.LightACandidateFirst;
            if (said.Length > 0)
                pills.Add(PanelStyle.Pill.Note(said, canLight ? "The collisions the classifier predicted for it, held against those found (N+: that many or more). ⚠: the two disagree." : said));
            PanelStyle.Pills(new GUIContent("Collision", (wait != null ? wait + " " : string.Empty) + "One collision highlighted, the rest grey: what is of no collision too. " + PlayControls.CollisionCursorTip), pills);
        }

        // ---- the setters: every control of the categories and the Filtering, here or in the Scene band, goes through these ----

        /// <summary>Gives a category a look (Off, Grey, On), the filter told when what it shows changed; kept for the next session. False: refused, nothing changed.</summary>
        public static bool SetLook(Stage stage, StageLook look)
        {
            bool done = PlayControls.SetLook(stage, look);
            if (done) KeepHighlight();
            return done;
        }

        /// <summary>Every category shown in its colours (<see cref="StageColours.AllInColour"/>); kept for the next session.</summary>
        public static void SetAllInColour()
        {
            StageColours.AllInColour();
            KeepHighlight();
        }

        /// <summary>The background left out, shown, or highlighted; kept for the next session.</summary>
        public static void SetBackgroundLook(BackgroundLook look)
        {
            StageColours.SetBackgroundLook(look);
            EditorPrefs.SetBool(HighlightBackgroundPref, look == BackgroundLook.Highlight);
            RepaintViews();
        }

        /// <summary>A time frame's candidates laid over one another, or not (<see cref="FrameOverlay.On"/>); kept for the next session.</summary>
        public static void SetFrameOverlay(bool on)
        {
            FrameOverlay.On = on;
            EditorPrefs.SetBool(FrameOverlayPref, on);
            RepaintViews();
        }

        /// <summary>The candidates the classifier rejected left out, or not (<see cref="EventFilter.HideRejectedCandidates"/>, kept with the filter).</summary>
        public static void SetHideRejected(bool on)
        {
            PlayControls.HideRejected = on;
            RepaintViews();
        }

        /// <summary>The hits the segmentation rejected left out, or not (<see cref="EventFilter.HideGnnRejected"/>, kept with the filter).</summary>
        public static void SetHideGnnRejected(bool on)
        {
            PlayControls.HideGnnNoise = on;
            RepaintViews();
        }

        /// <summary>Lights a candidate of the overlay shown by its place (-1: all of them).</summary>
        public static void LightCandidate(int place)
        {
            FrameOverlay.LightCandidate(EventQueue.Current, place);
            RepaintViews();
        }

        /// <summary>Lights the candidate after (or before) the one lit, through All.</summary>
        public static void StepCandidate(int step)
        {
            FrameOverlay.StepCandidate(EventQueue.Current, step);
            RepaintViews();
        }

        /// <summary>Lights a collision of the event shown, or of the candidate lit (its place + 1; 0: all of them).</summary>
        public static void LightCollision(int number)
        {
            FrameOverlay.LightCollision(EventQueue.Current, number);
            RepaintViews();
        }

        /// <summary>Lights a stage too, or greys it (the last lit stays); null: all of them. A stage lit is shown if it is not; the background's highlight let go. Kept for the next session.</summary>
        public static void SetHighlight(Stage? stage)
        {
            if (stage.HasValue)
            {
                bool lighting = StageColours.HighlightBackground || !StageColours.IsLit(stage.Value);
                if (!StageColours.SwitchLit(stage.Value)) return;
                if (lighting && !EventFilter.Current.Passes(stage.Value))
                {
                    SetStage(stage.Value, true);
                    EventFilter.NotifyChanged();
                }
            }
            else StageColours.Lit = 0;
            KeepHighlight();
        }

        /// <summary>Lights these stages alone (one bit each, 1 &lt;&lt; stage; 0: all), each shown if it is not; the background's highlight let go. Kept for the next session.</summary>
        public static void SetLit(int stages)
        {
            for (int k = 0; k < 3; k++)
                if ((stages & (1 << k)) != 0 && !EventFilter.Current.Passes((Stage)k))
                {
                    SetStage((Stage)k, true);
                    EventFilter.NotifyChanged();
                }
            StageColours.Lit = stages;
            KeepHighlight();
        }

        private static void KeepHighlight()
        {
            EditorPrefs.SetInt(LitPref, StageColours.Lit);
            EditorPrefs.DeleteKey(HighlightPref);
            EditorPrefs.SetBool(HighlightBackgroundPref, false);
            RepaintViews();
        }

        /// <summary>
        /// Highlights the background (<see cref="StageColours.HighlightBackground"/>): in its colour, everything else grey and
        /// faint; no stage then, and the background drawn if it was left out. Kept for the next session.
        /// </summary>
        public static void SetHighlightBackground() => SetBackgroundLook(BackgroundLook.Highlight);

        /// <summary>What the segmentation's colours show (null: off, the stage's own colours); kept for the next session.</summary>
        public static void SetSegmentation(SegmentationColouring? choice)
        {
            StageColours.SegmentationOn = choice.HasValue;
            if (choice.HasValue) StageColours.Segmentation = choice.Value;
            EditorPrefs.SetBool(SegmentationOnPref, StageColours.SegmentationOn);
            EditorPrefs.SetInt(SegmentationPref, (int)StageColours.Segmentation);
            EditorPrefs.SetBool(JudgeSegmentationPref, StageColours.JudgeSegmentation);
            RepaintViews();
        }

        private static GUIStyle swatchOn, swatchOff;

        private static void SwatchStyles()
        {
            if (swatchOn != null) return;
            // the body's own size, as every other row of the window: the legend is read all the time
            swatchOn = new GUIStyle(EditorStyles.label) { padding = new RectOffset(17, 2, 1, 1), wordWrap = false };
            swatchOff = new GUIStyle(swatchOn);
            swatchOff.normal.textColor = swatchOff.hover.textColor = new Color(PanelStyle.Grey.r, PanelStyle.Grey.g, PanelStyle.Grey.b, 0.75f);
        }

        // A square of a colour and what it stands for, in a line of them: a click draws it or leaves it out
        // (off: the square hollow, the words greyed). Where a stage is drawn in a style's several colours,
        // the square holds them side by side (four at most). None of it in the event shown: the square
        // faint and the words greyed, the switch still there for the next event. True when it was clicked.
        // A colour that is not a switch says what its click does (clickSays) in place of the switch's words.
        private static bool Swatch(Color[] colours, string text, string tooltip, bool shown = true, bool ring = false, bool none = false, string clickSays = null)
        {
            SwatchStyles();
            var content = new GUIContent(text, tooltip + (clickSays != null ? "\n\n" + clickSays : shown ? "\n\nClick: leave these out. Alt click: these alone." : "\n\nLeft out. Click: draw them again. Alt click: these alone."));
            Rect r = GUILayoutUtility.GetRect(content, swatchOn, GUILayout.ExpandWidth(false));
            var square = new Rect(r.x + 2f, r.y + Mathf.Round((r.height - 11f) * 0.5f), 11f, 11f);
            if (UnityEngine.Event.current.type == EventType.Repaint)
            {
                int bands = colours == null ? 0 : Mathf.Min(colours.Length, 4);
                for (int k = 0; k < Mathf.Max(bands, 1); k++)
                {
                    Color colour = bands == 0 ? PanelStyle.Grey : colours[k];
                    Color c = shown && !none ? new Color(colour.r, colour.g, colour.b, 1f) : new Color(colour.r, colour.g, colour.b, 0.45f);
                    // its share of the square, left to right
                    float from = Mathf.Round(square.width * k / Mathf.Max(bands, 1)), to = Mathf.Round(square.width * (k + 1) / Mathf.Max(bands, 1));
                    var band = new Rect(square.x + from, square.y, to - from, square.height);
                    if (shown && !ring) EditorGUI.DrawRect(band, c);
                    else
                    {
                        // hollow: left out; or, for what was missed, the ring it is drawn as
                        EditorGUI.DrawRect(new Rect(band.x, square.y, band.width, 2f), c);
                        EditorGUI.DrawRect(new Rect(band.x, square.yMax - 2f, band.width, 2f), c);
                        if (k == 0) EditorGUI.DrawRect(new Rect(square.x, square.y, 2f, square.height), c);
                        if (k == Mathf.Max(bands, 1) - 1) EditorGUI.DrawRect(new Rect(square.xMax - 2f, square.y, 2f, square.height), c);
                    }
                }
                if (r.Contains(UnityEngine.Event.current.mousePosition)) EditorGUI.DrawRect(r, new Color(1f, 1f, 1f, 0.06f));
            }
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            bool clicked = GUI.Button(r, content, shown && !none ? swatchOn : swatchOff);
            GUILayout.Space(4f);
            return clicked;
        }

        // A stage's colour clicked in the legend: Off, or shown again as it was picked (On where it is lit, else Grey).
        private static void FlipStage(Stage stage) =>
            SetLook(stage, StageColours.LookOf(stage) == StageLook.Off ? (StageColours.IsLit(stage) ? StageLook.On : StageLook.Grey) : StageLook.Off);

        // A category shown again from one of its colours: as it was picked, so that one shown stays in colour.
        private static void ShowStage(Stage stage)
        {
            if (StageColours.LookOf(stage) == StageLook.Off) SetLook(stage, StageColours.IsLit(stage) ? StageLook.On : StageLook.Grey);
        }

        private static void FlipQuality(Reconstructed quality)
        {
            if (!EventFilter.Current.Reconstruction)
            {
                // drawn off because its stage is off: the click draws this colour, stage and all
                StageColours.Show(quality, true);
                ShowStage(Stage.Reconstruction);
                EventFilter.NotifyChanged();
            }
            else StageColours.Show(quality, !StageColours.Shows(quality));
            SceneView.RepaintAll();
        }

        private static void FlipBackground() =>
            SetBackgroundLook(StageColours.BackgroundLookNow == BackgroundLook.Off ? BackgroundLook.Shown : BackgroundLook.Off);

        private static void FlipMissed()
        {
            if (!EventFilter.Current.Simulation)
            {
                StageColours.ShowMissed = true;
                ShowStage(Stage.Simulation);
                EventFilter.NotifyChanged();
            }
            else StageColours.ShowMissed = !StageColours.ShowMissed;
            SceneView.RepaintAll();
        }

        // What a colour of the legend counts, said in its tooltip: its hits and its tracks (or particles) of the collections
        // drawn, as its chip says them short (LegendCounts.Said); the tracks of those collections it does not count (no line
        // drawn for them, or the same track drawn again: LegendCounts.TracksNotCounted); how many more of those collections the
        // rest of the filter leaves out of the drawing (LegendCounts.LeftOut: its time window, the collision chosen…); and how
        // many more the collections left out hold.
        private static string CountedFor(int hits, int more, int leftOut, string others = "tracks", int notCounted = 0, int filtered = 0)
        {
            string said = $"\n\nCounted: {hits:N0} hit" + (hits == 1 ? "" : "s") + $" and {more:N0} " + (more == 1 ? others.Substring(0, others.Length - 1) : others) + ", of the collections drawn.";
            if (notCounted > 0)
                said += notCounted == 1
                    ? " 1 more track of them is not counted: no line is drawn for it (fewer than two points of its own), or another collection draws the same track (made of the same hits: its segments, its projections to the calorimeters)."
                    : $" {notCounted:N0} more tracks of them are not counted: no line is drawn for them (fewer than two points of their own), or another collection draws the same track (made of the same hits: its segments, its projections to the calorimeters).";
            if (filtered > 0)
                said += filtered == 1
                    ? " 1 more of them is not counted: the Filter leaves it out of the drawing (outside its time window, of another collision than the one chosen, of a stage switched off, or cut by what it asks of the particles)."
                    : $" {filtered:N0} more of them are not counted: the Filter leaves them out of the drawing (outside its time window, of another collision than the one chosen, of a stage switched off, or cut by what it asks of the particles).";
            return leftOut <= 0 ? said : said + $" {leftOut:N0} more in collections left out: switched off, or a step or a repeat of the reconstruction off until switched on.";
        }

        // One colour of the legend: its square, its words, whether it is drawn, what a click does.
        private struct Chip
        {
            public Color Colour;
            public Color[] Colours; // the several a style draws the stage in, in place of the one
            public string Text, Tooltip;
            public bool Shown, Ring, None;
            public Action Click;
            public Action<bool> Set; // drawn (true) or left out, whatever it is now: what an Alt click does to every colour
            public string ClickSays; // a colour that is not a switch of what is drawn (the colouring's own): what its click does
            public Stage? Of; // a stage's own colour: its switch
            public Stage? Under; // a colour of a stage's (how well it was reconstructed, what was missed): drawn with its stage, which its switch shows too
        }

        // An Alt click on a colour: that colour alone; on the only one drawn, every colour again. Only the switches count,
        // and not the switch of the colour's own stage, which drawing the colour alone shows too.
        private static void Solo(List<Chip> chips, int k)
        {
            bool OwnStage(int i) => chips[k].Under.HasValue && chips[i].Of == chips[k].Under;
            bool alone = chips[k].Shown;
            for (int i = 0; i < chips.Count && alone; i++)
                if (i != k && chips[i].Set != null && !OwnStage(i) && chips[i].Shown) alone = false;
            for (int i = 0; i < chips.Count; i++) chips[i].Set?.Invoke(alone || i == k || OwnStage(i));
            EventFilter.NotifyChanged();
            SceneView.RepaintAll();
        }

        private static void SetStage(Stage stage, bool on)
        {
            EventFilter filter = EventFilter.Current;
            if (stage == Stage.Generator) filter.Generator = on;
            else if (stage == Stage.Simulation) filter.Simulation = on;
            else filter.Reconstruction = on;
        }

        private static void SetQuality(Reconstructed quality, bool on)
        {
            if (on) EventFilter.Current.Reconstruction = true;
            StageColours.Show(quality, on);
        }

        // The rules a style draws a stage with, named for a tooltip: "positive, negative, neutral".
        private static string RuleNames(ParticleStyleTable style, Stage stage)
        {
            if (!string.IsNullOrEmpty(style.ColourBy)) return "by " + style.ColourBy + ", through " + RootPalette.Name;
            var names = new List<string>();
            foreach (StyleRule rule in style.Rules)
                if (rule != null && rule.Visible && (!rule.OneStage || rule.Stage == stage)) names.Add(rule.Name);
            return names.Count == 0 ? "one colour" : string.Join(", ", names);
        }

        // What an event holds of each stage — particles, hits, tracks, clusters — its particles by kind (for tooltips)
        // and its names: its header and its items are set when the event is made, so each is worked out once for it —
        // the rows that say them are drawn every frame while it plays. (Which particles are background can be set
        // later: that line is said as it stands. The particles' names come from the particle table: once it is asked
        // of the bridge again — the bridge built — the names are made again.)
        private static readonly ItemKind[] Counted = { ItemKind.Particle, ItemKind.Hit, ItemKind.Track, ItemKind.Cluster };
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, int[]> counted = new System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, int[]>();
        private static System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, string> described, shortNames, lineNames;
        private static int namedFrom = -1;

        // The names as the particle table has them now.
        private static void NamesOfTheTable()
        {
            int read = EventTools.ParticlesRead;
            if (read == namedFrom && described != null) return;
            namedFrom = read;
            described = new System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, string>();
            shortNames = new System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, string>();
            lineNames = new System.Runtime.CompilerServices.ConditionalWeakTable<Physics.Event, string>();
        }

        /// <summary>How many items of a kind the event holds at a stage.</summary>
        internal static int CountOf(Physics.Event e, ItemKind kind, Stage stage)
        {
            if (e == null) return 0;
            int k = Array.IndexOf(Counted, kind);
            return k < 0 ? e.Count(kind, stage) : counted.GetValue(e, CountEach)[k * 3 + (int)stage];
        }

        /// <summary>How many particles, hits, tracks and clusters the event holds at a stage.</summary>
        internal static int ItemsOf(Physics.Event e, Stage stage) =>
            CountOf(e, ItemKind.Particle, stage) + CountOf(e, ItemKind.Hit, stage) + CountOf(e, ItemKind.Track, stage) + CountOf(e, ItemKind.Cluster, stage);

        private static int[] CountEach(Physics.Event e)
        {
            var n = new int[Counted.Length * 3];
            for (int k = 0; k < Counted.Length; k++)
                for (int s = 0; s < 3; s++)
                    n[k * 3 + s] = e.Count(Counted[k], (Stage)s);
            return n;
        }

        private static bool Holds(Physics.Event e, Stage stage) => ItemsOf(e, stage) > 0;

        private static string Described(Physics.Event e)
        {
            NamesOfTheTable();
            return described.GetValue(e, Describe) + (e.HasBackground ? $"\n{e.BackgroundParticles:N0} of its particles are background: merged from other sources, or made of something the file does not hold." : "");
        }

        /// <summary>
        /// The legend of the event shown: what each colour stands for, with how many there are, and what a click on it
        /// does — a stage (its look), or, of the reconstruction, how well it stands against the simulation. What is drawn
        /// grey is shown grey. Each colour goes under its category's row (<see cref="CategoryRows"/>): its stage, the stage
        /// it is drawn with, or neither (the background).
        /// </summary>
        private static List<Chip> LegendChips(Physics.Event current)
        {
            RecoQuality q = RecoQuality.Of(current);
            EventFilter filter = EventFilter.Current;
            string near = RecoQuality.GoodCm.ToString("0.#") + " cm", far = RecoQuality.FarCm.ToString("0.#") + " cm";
            // The squares hold the colours the picture is drawn in. In the plain look: the particle style's own
            // for what was simulated (and for what was generated, where white would take the picture away),
            // or the simulation's one blue in an event whose reconstruction is held against it. (Under the
            // outreach look the picture is its own: the squares stay the stages' key colours.)
            bool plain = TrackLayer.StyleOverride == null;
            ParticleStyleTable style = ParticleStyleTable.Current;
            bool byQuantity = !string.IsNullOrEmpty(style.ColourBy);
            bool key = StageColours.KeySimulation(q) && !byQuantity;
            bool styleDraws = plain && !key; // what was simulated in the style's own colours
            bool whiteGenerated = !plain || (q.HasSimulation && !byQuantity);
            bool anyGenerated = Holds(current, Stage.Generator), anySimulated = Holds(current, Stage.Simulation), anyReconstructed = Holds(current, Stage.Reconstruction);
            const string noneOfIt = " None in the event shown; the switch is for every event.";
            // The stage highlighted: the others' colours, the background's, the noise's and what is not judged are drawn grey.
            // The background highlighted: every colour but its own.
            LitStages lit = StageColours.LitIn(current, filter);
            bool litBackground = StageColours.BackgroundHighlightedIn(current);
            bool Grey(Stage stage) => litBackground || lit.Greys(stage);
            string greyed = lit.Any ? "\n\nDrawn grey and faint, under " + LitSaid(lit) + " (the categories' Grey and On, above)."
                : litBackground ? "\n\nDrawn grey and faint, under the background highlighted (Background, above)." : "";
            var chips = new List<Chip>
            {
                new Chip
                {
                    Colour = Grey(Stage.Generator) ? StageColours.Faint : StageColours.Generated, Colours = whiteGenerated || Grey(Stage.Generator) ? null : StageColours.BandsOf(style, Stage.Generator), Text = anyGenerated ? "generated" : "generated: none",
                    Tooltip = "What the generator made: the collision itself, before any detector. " +
                              (whiteGenerated ? "White. " : "In the particle style's own colours (" + RuleNames(style, Stage.Generator) + "): the event holds nothing simulated, or the style colours by a quantity. ") +
                              "A path is solid, and dashed beside the same particle's simulated track where both are drawn." + (anyGenerated ? "" : noneOfIt) + (Grey(Stage.Generator) ? greyed : ""),
                    Shown = filter.Generator, None = !anyGenerated, Click = () => FlipStage(Stage.Generator), Set = on => SetStage(Stage.Generator, on), Of = Stage.Generator,
                },
                new Chip
                {
                    Colour = Grey(Stage.Simulation) ? StageColours.Faint : StageColours.Simulated, Colours = styleDraws && !Grey(Stage.Simulation) ? StageColours.BandsOf(style, Stage.Simulation) : null, Text = anySimulated ? "simulated" : "simulated: none",
                    Tooltip = "What the simulation made of it in the detector. " +
                              (key ? "In this one blue while the event's reconstruction is held against it: the particle style's own colours would be taken for the reconstruction's. (An event with no reconstruction, or the stage colours off: the style's colours.)"
                                  : styleDraws ? "In the particle style's own colours (" + RuleNames(style, Stage.Simulation) + "): " + Where.ViewerStyle + "."
                                  : "In the look's own colours.") + (anySimulated ? "" : noneOfIt) + (Grey(Stage.Simulation) ? greyed : ""),
                    Shown = filter.Simulation, None = !anySimulated, Click = () => FlipStage(Stage.Simulation), Set = on => SetStage(Stage.Simulation, on), Of = Stage.Simulation,
                },
            };
            bool r = filter.Reconstruction;
            bool greyReconstruction = Grey(Stage.Reconstruction);
            Color Reco(Color colour) => greyReconstruction ? StageColours.Faint : colour;
            string recoGreyed = greyReconstruction ? greyed : "";
            // While the segmented hits are drawn by whether each was put in the right collision, they are counted and
            // switched by those colours (SegmentationChips): the colours of how the reconstruction stands against the
            // simulation count, and switch, what is left.
            SegmentationQuality judged = HitLayer.JudgesSegmentation(current) ? SegmentationQuality.Of(current) : null;
            int Left(Reconstructed quality, int count) => judged != null ? count - judged.Holds(quality) : count;
            // Each colour counts its hits and its tracks apart, of the collections drawn (LegendCounts): one switched off, or a
            // step or a repeat of the reconstruction left off at first, is not counted.
            LegendCounts drawn = LegendCounts.Of(current, filter);
            int Hits(Reconstructed quality) => drawn.Hits(quality) - (judged != null ? drawn.Segmented(quality) : 0);
            // what the rest of the filter leaves out of the collections drawn (its time window, the collision chosen…)
            int Filtered(Reconstructed quality) => drawn.LeftOut(quality) - (judged != null ? drawn.SegmentedLeftOut(quality) : 0);
            string Said(Reconstructed quality) => LegendCounts.Said(Hits(quality), drawn.Tracks(quality));
            string Count(Reconstructed quality, int all) =>
                CountedFor(Hits(quality), drawn.Tracks(quality), Left(quality, all) - Hits(quality) - drawn.Tracks(quality) - drawn.TracksNotCounted(quality) - Filtered(quality),
                    notCounted: drawn.TracksNotCounted(quality), filtered: Filtered(quality));
            string apart = judged != null && q.HitsCompared && judged.Right + judged.Shared + judged.Wrong + judged.NotJudged > 0
                ? "\n\nThe hits a segmentation put in collisions or rejected are not counted here: they are drawn, counted and switched by whether each was put in the right collision."
                : "";
            if (!q.Compared)
                chips.Add(new Chip
                {
                    Colour = Reco(StageColours.Good), Text = anyReconstructed ? "reconstructed" : "reconstructed: none",
                    Tooltip = "What the reconstruction concluded: its hits and tracks. " + (!anyReconstructed ? "This event holds no reconstruction; the switch is for every event."
                        : judged != null ? "This event holds no simulation to hold it against; its hits are drawn by its segmentation into collisions, held against the true collision its file gives each hit (the colours that follow)."
                        : "This event holds no simulation to hold it against, so it is not judged.") + recoGreyed,
                    Shown = r, None = !anyReconstructed, Click = () => FlipStage(Stage.Reconstruction), Set = on => SetStage(Stage.Reconstruction, on), Of = Stage.Reconstruction,
                });
            else
            {
                // (under the highlight what stands for the background or the noise alone, and what is not judged, is grey whatever is highlighted)
                string litGreyed = lit.Any || litBackground ? greyed : "";
                chips.Add(new Chip { Colour = Reco(StageColours.Good), Text = "good " + Said(Reconstructed.Good), Tooltip = "Reconstructed, and standing for one thing of the simulation. A hit: the same cell or the file's own links, else the hits of one particle within " + near + ". A track: the file links it to one particle." + Count(Reconstructed.Good, q.Good) + apart + recoGreyed, Shown = r && StageColours.Shows(Reconstructed.Good), Click = () => FlipQuality(Reconstructed.Good), Set = on => SetQuality(Reconstructed.Good, on), Under = Stage.Reconstruction });
                chips.Add(new Chip { Colour = Reco(StageColours.Ambiguous), Text = "ambiguous " + Said(Reconstructed.Ambiguous), Tooltip = "Reconstructed, but it could stand for several things of the simulation. A hit: several particles' hits, or only near one (within " + far + "). A track: the file links it to several particles." + Count(Reconstructed.Ambiguous, q.Ambiguous) + apart + recoGreyed, Shown = r && StageColours.Shows(Reconstructed.Ambiguous), Click = () => FlipQuality(Reconstructed.Ambiguous), Set = on => SetQuality(Reconstructed.Ambiguous, on), Under = Stage.Reconstruction });
                chips.Add(new Chip { Colour = Reco(StageColours.Wrong), Text = "wrong " + Said(Reconstructed.Wrong), Tooltip = "Reconstructed, and nothing of the simulation is there: a ghost, a wrong combination. A hit: the simulation left nothing within " + far + ", where other hits of its collection stand for something simulated. A track: the file links it to no particle, where it links other tracks of its collection." + Count(Reconstructed.Wrong, q.Wrong) + apart + recoGreyed, Shown = r && StageColours.Shows(Reconstructed.Wrong), Click = () => FlipQuality(Reconstructed.Wrong), Set = on => SetQuality(Reconstructed.Wrong, on), Under = Stage.Reconstruction });
                int noise = Left(Reconstructed.Noise, q.Noise), notJudged = Left(Reconstructed.Unknown, q.NotJudged);
                if (noise > 0)
                    chips.Add(new Chip { Colour = lit.Any || litBackground ? StageColours.Faint : StageColours.Noise, Text = "noise " + Said(Reconstructed.Noise), Tooltip = "Reconstructed hits with nothing simulated about them, in collections the experiment's event display says hold its detector's own noise: not a mistake of the reconstruction. Drawn smaller and fainter than the hits that are judged, and under them." + Count(Reconstructed.Noise, q.Noise) + apart + litGreyed, Shown = r && StageColours.Shows(Reconstructed.Noise), Click = () => FlipQuality(Reconstructed.Noise), Set = on => SetQuality(Reconstructed.Noise, on), Under = Stage.Reconstruction });
                if (notJudged > 0)
                    chips.Add(new Chip { Colour = lit.Any || litBackground ? StageColours.Faint : StageColours.NotJudged, Text = "not judged " + Said(Reconstructed.Unknown), Tooltip = "Reconstructed, with nothing in the file to hold it against the simulation, so neither good nor wrong. A hit: no hit of its collection stands for anything simulated (the file lacks that detector's simulation). A track: the file links no track of its collection to a particle." + Count(Reconstructed.Unknown, q.NotJudged) + apart + litGreyed, Shown = r && StageColours.Shows(Reconstructed.Unknown), Click = () => FlipQuality(Reconstructed.Unknown), Set = on => SetQuality(Reconstructed.Unknown, on), Under = Stage.Reconstruction });
                // (a ring in the simulation's colour: what was missed is drawn open, in the simulation's colours)
                chips.Add(new Chip
                {
                    Colour = Grey(Stage.Simulation) ? StageColours.Faint : StageColours.Simulated, Colours = styleDraws && !Grey(Stage.Simulation) ? StageColours.BandsOf(style, Stage.Simulation) : null, Text = "missed " + LegendCounts.Said(drawn.MissedHits, drawn.MissedParticles, "particles"),
                    Tooltip = "Simulated, and nothing reconstructed stands for it: a hit drawn as a ring, a particle's path " + (key ? "dotted, in the simulation's blue." : "dashed, in the simulation's colours.")
                              + " A calorimeter's simulated hit with nothing reconstructed in its cell is counted here too: mostly energy under the reconstruction's threshold, which it reads as an empty cell, rather than something it failed to find."
                              + CountedFor(drawn.MissedHits, drawn.MissedParticles, q.Missed - drawn.MissedHits - drawn.MissedParticles - drawn.MissedLeftOut, "particles", filtered: drawn.MissedLeftOut) + (Grey(Stage.Simulation) ? greyed : ""),
                    Shown = filter.Simulation && StageColours.ShowMissed, Ring = true, Click = FlipMissed, Under = Stage.Simulation,
                    Set = on =>
                    {
                        if (on) EventFilter.Current.Simulation = true;
                        StageColours.ShowMissed = on;
                    },
                });
            }
            // what was merged into the event from other sources (or made of what the file does not hold), beside the judged colours (before "missed")
            if (q.HasBackground)
            {
                var background = new Chip
                {
                    Colour = lit.Any ? StageColours.Faint : StageColours.Background, Text = q.Compared ? "background " + Said(Reconstructed.Background) : "background",
                    Tooltip = $"Background: what was merged into the event from other sources (beam gas, synchrotron radiation, other collisions), or made by the simulation of something the file does not hold: its {q.BackgroundParticles:N0} particles and {q.BackgroundHits:N0} simulated hits"
                              + (q.Compared ? ", and the reconstructed hits and tracks that stand only for it" : "") + ", drawn in this colour. Never counted as wrong or missed. Click: Off, or Shown (the Background row)."
                              + (q.Compared ? Count(Reconstructed.Background, q.Background) : "") + apart
                              + (lit.Any ? greyed : litBackground ? "\n\nHighlighted (Background, above): everything else grey and faint under it." : ""),
                    Shown = StageColours.ShowBackground, Click = FlipBackground, Set = on => StageColours.ShowBackground = on,
                };
                if (q.Compared) chips.Insert(chips.Count - 1, background);
                else chips.Add(background);
            }
            // the reconstruction's segmentation into collisions, in the colours its hits and towers are drawn in; on a frame
            // overlay with no candidate lit, each candidate's colour in their place (its reconstruction is drawn in it)
            if (!CandidateChips(current, chips, filter)) SegmentationChips(current, chips, lit);
            return chips;
        }

        // A key colour of each candidate shown of a frame overlay with none lit, while Reconstructed is On: what its
        // reconstruction is drawn in. A click lights it. False: not such an overlay.
        private static bool CandidateChips(Physics.Event current, List<Chip> chips, EventFilter filter)
        {
            FrameOverlay overlay = FrameOverlay.Of(current);
            if (overlay == null || FrameOverlay.CandidateLitIn(current) >= 0 || StageColours.LookOf(Stage.Reconstruction, filter) != StageLook.On) return false;
            foreach (int place in overlay.Visible)
            {
                int mine = place, number = overlay.CandidateNumber(place);
                bool rejected = FrameOverlay.IsRejected(overlay.Candidates[place]);
                chips.Add(new Chip
                {
                    Colour = StageColours.CandidateColour(place), Text = "c" + number + (rejected ? " ✕" : string.Empty),
                    Tooltip = $"Candidate {number}: its reconstructed hits and tracks, in this colour" + (rejected ? ". Rejected by the classifier, shown while Hide rejected is off." : "."),
                    Shown = true, ClickSays = "Click: light it, the other candidates grey.", Click = () => LightCandidate(mine), Under = Stage.Reconstruction,
                });
            }
            return true;
        }

        // The legend's colours that go under one category, as many on a line as the window's width takes, starting under
        // the row's first pill. An Alt click still walks every colour of the legend (Solo).
        private static void DrawChips(List<Chip> chips, Func<Chip, bool> inCategory)
        {
            SwatchStyles();
            float indent = PanelStyle.NameWidth, room = PanelStyle.LineWidth - indent - 8f, used = 0f;
            bool open = false;
            for (int k = 0; k < chips.Count; k++)
            {
                Chip chip = chips[k];
                if (!inCategory(chip)) continue;
                float width = swatchOn.CalcSize(new GUIContent(chip.Text)).x + swatchOn.margin.horizontal + 4f; // its margins and the gap after it
                if (!open || (used > 0f && used + width > room))
                {
                    if (open)
                    {
                        GUILayout.FlexibleSpace();
                        EditorGUILayout.EndHorizontal();
                    }
                    EditorGUILayout.BeginHorizontal();
                    PanelStyle.PillIndent(indent);
                    open = true;
                    used = 0f;
                }
                used += width;
                Color[] colours = chip.Colours != null && chip.Colours.Length > 0 ? chip.Colours : new[] { chip.Colour };
                if (Swatch(colours, chip.Text, chip.Tooltip, chip.Shown, chip.Ring, chip.None, chip.ClickSays))
                {
                    if (UnityEngine.Event.current.alt && chip.Set != null) Solo(chips, k);
                    else chip.Click();
                    RepaintViews();
                    GUIUtility.ExitGUI();
                }
            }
            if (!open) return;
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        // The colours the reconstruction's segmentation into collisions is drawn in (StageColours.SegmentationOf), each named
        // only where something is drawn in it (StageColours.Drawn), or where it is switched off: by collision, right or
        // wrong, or kept and dropped; and the hits it did not score, drawn grey. What they show is chosen in the
        // Reconstructed row above (colours); the judgement's colours are switches of what is drawn, the others a key.
        // The stages lit in words: "the reconstruction lit", "the simulation and the reconstruction lit".
        private static string LitSaid(LitStages lit)
        {
            var names = new List<string>();
            foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                if (lit.Has(stage)) names.Add(stage == Stage.Generator ? "the generator" : stage == Stage.Simulation ? "the simulation" : "the reconstruction");
            return string.Join(" and ", names) + " lit";
        }

        private static void SegmentationChips(Physics.Event current, List<Chip> chips, LitStages lit)
        {
            SegmentationColouring? colouring = StageColours.SegmentationOf(current, lit);
            if (colouring == null) return;
            ColoursDrawn drawn = StageColours.Drawn(current);
            string by = Verdict.Of(current)?.By;
            string maker = !string.IsNullOrEmpty(by) ? "the " + by : "the reconstruction";
            const string Chosen = "Click: what these colours show is chosen in the Reconstructed row above (colours).";
            bool noiseNamed = false;
            if (colouring == SegmentationColouring.RightOrWrong) JudgementChips(current, chips, drawn, lit);
            else
                foreach (OutreachDisplay.KeyColour c in OutreachDisplay.SegmentationKey(current))
                {
                    string which = c.Slot == 1 ? "first" : c.Slot == 2 ? "second" : c.Name == "3+" ? "third or a later" : "third";
                    string text = c.Name == "kept" || c.Name == "dropped" || c.Slot == 0 ? c.Name : "collision " + c.Name;
                    string tooltip = c.Name == "kept" ? $"Reconstructed hits {maker} kept in one of the collisions it separated the event into, and the calorimeter towers they make: what its filtering keeps."
                        : c.Name == "dropped" ? $"Reconstructed hits {maker} rejected, in none of its collisions, and their towers: what its filtering drops. Drawn smaller and fainter, under what it kept."
                        : c.Slot == 0 ? $"Reconstructed hits {maker} rejected: in none of the collisions it separated the event into, and their towers, drawn grey."
                        : $"Reconstructed hits {maker} put in its {which} collision, and the calorimeter towers they make, drawn in this colour.";
                    if (c.Name == "dropped" || c.Slot == 0)
                    {
                        // what it rejected: the switch of Hide GNN noise (Filtering)
                        noiseNamed = true;
                        chips.Add(NoiseChip(c.Colour, text + $" {c.Hits:N0}", tooltip));
                    }
                    else chips.Add(new Chip { Colour = c.Colour, Text = text + $" {c.Hits:N0}", Tooltip = tooltip, Shown = true, ClickSays = Chosen, Click = () => { }, Under = Stage.Reconstruction });
                }
            // hidden, what it rejected draws nothing to name: named still, to be shown again
            if (!noiseNamed && EventFilter.Current.HideGnnRejected && colouring != SegmentationColouring.RightOrWrong)
            {
                bool dropped = colouring == SegmentationColouring.KeptOrDropped;
                chips.Add(NoiseChip(dropped ? StageColours.Dropped : HitLayer.SlotColour(0), dropped ? "dropped" : "rejected",
                    $"Reconstructed hits {maker} rejected, in none of its collisions, and their towers."));
            }
            // (with nothing simulated, what was not scored is not judged either: the judgement's chip counts it)
            bool counted = colouring == SegmentationColouring.RightOrWrong && SegmentationQuality.Of(current)?.NotScoredNotJudged == true;
            if (drawn.NotScored > 0 && !counted)
                chips.Add(new Chip
                {
                    Colour = StageColours.Faint, Text = $"not scored {drawn.NotScored:N0}",
                    Tooltip = $"Reconstructed hits (and towers) {maker} did not score: in none of its collisions, nor rejected. Drawn grey and faint, under the rest.",
                    Shown = true, ClickSays = Chosen, Click = () => { }, Under = Stage.Reconstruction,
                });
        }

        // The hits the segmentation rejected, as a colour of the legend: shown, or left out (Hide GNN noise, Filtering).
        private static Chip NoiseChip(Color colour, string text, string tooltip) => new Chip
        {
            Colour = colour, Text = text, Tooltip = tooltip + " Left out with Hide GNN noise (Filtering, below): a click on this colour does the same.",
            Shown = !EventFilter.Current.HideGnnRejected, Click = () => SetHideGnnRejected(!EventFilter.Current.HideGnnRejected),
            Set = on => EventFilter.Current.HideGnnRejected = !on, Under = Stage.Reconstruction,
        };

        // The segmented hits by whether they were put in the right collision, each colour a switch: named where something is
        // drawn in it, or where it is switched off (to be switched on again).
        private static void JudgementChips(Physics.Event current, List<Chip> chips, ColoursDrawn drawn, LitStages lit)
        {
            SegmentationQuality s = SegmentationQuality.Of(current);
            if (s == null) return;
            bool file = s.FromTrueSlots; // held against the true collision the reconstruction's file gives each hit
            string mapping = SlotsFound(s);
            bool r = EventFilter.Current.Reconstruction;
            bool Named(Segmented judged) => drawn.Judged[(int)judged] > 0 || !StageColours.Shows(judged);
            const string quiet = " What was rejected is drawn smaller and fainter, under what was kept in a collision.";
            string ofNone = file ? "the file says they are of no collision of the event" : "they stand for no collision (nothing simulated, or only background)";
            string rejectedRightly = s.RejectedRightly == 0 ? "" : $" {s.RejectedRightly:N0} of them were rejected, rightly: {ofNone}. Rejected rightly: grey, as noise, not green.";
            string wrongly = (s.RejectedWrongly == 0 ? "" : $" {s.RejectedWrongly:N0} of them are a collision's and were rejected.")
                             + (s.KeptWrongly == 0 ? "" : $" {s.KeptWrongly:N0} of them were kept in a collision, while {ofNone}.");
            if (Named(Segmented.Right))
                chips.Add(new Chip
                {
                    Colour = StageColours.Good, Text = $"right collision {s.Right:N0}",
                    Tooltip = (file
                                  ? "Segmented hits put in their true collision, as the reconstruction's file gives it for each hit: the reconstruction's collision matched to the file's by the hits in common. Also a hit rejected that the file says is of no collision of the event."
                                  : "Segmented hits put in the collision they stand for: the reconstruction's collision matched to the ground truth's of the simulated hits they stand for. Also a hit rejected that stands for no collision.")
                              + rejectedRightly + quiet + mapping,
                    Shown = r && StageColours.Shows(Segmented.Right), Click = () => FlipSegmented(Segmented.Right), Set = on => SetSegmented(Segmented.Right, on), Under = Stage.Reconstruction,
                });
            if (s.Shared > 0 && Named(Segmented.Shared))
                chips.Add(new Chip
                {
                    Colour = StageColours.Ambiguous, Text = $"shared {s.Shared:N0}",
                    Tooltip = "Segmented hits that stand for several collisions at once (or a collision and the background): no one collision is right for them, wherever they were put.",
                    Shown = r && StageColours.Shows(Segmented.Shared), Click = () => FlipSegmented(Segmented.Shared), Set = on => SetSegmented(Segmented.Shared, on), Under = Stage.Reconstruction,
                });
            if (Named(Segmented.Wrong))
                chips.Add(new Chip
                {
                    Colour = StageColours.Wrong, Text = $"wrong collision {s.Wrong:N0}",
                    Tooltip = (file
                                  ? "Segmented hits put in another collision than their true one (or in a collision matched to none of the file's), rejected while they are a collision's, or put in a collision while the file says they are of none of the event's."
                                  : "Segmented hits put in another collision than the one they stand for (or in a collision matched to none of the truth's), rejected while they are a collision's, or put in a collision while they stand for none.")
                              + wrongly + quiet + mapping,
                    Shown = r && StageColours.Shows(Segmented.Wrong), Click = () => FlipSegmented(Segmented.Wrong), Set = on => SetSegmented(Segmented.Wrong, on), Under = Stage.Reconstruction,
                });
            // with nothing simulated to hold them against, the hits the segmentation did not score go with these (HitLayer);
            // grey under the highlight, whatever it is on
            int notScored = s.NotScoredNotJudged ? s.NotScored : 0, notJudged = s.NotJudged + notScored;
            if (notJudged > 0 && (Named(Segmented.Unknown) || (lit.Any && drawn.Faint > 0)))
            {
                // what the chip holds, said of each part it has: segmented hits not judged, hits not scored
                const string unscored = "reconstructed hits the segmentation did not score: with nothing simulated to hold them against, nothing judges them. Drawn smaller and fainter, under the rest.";
                string segmentedOnes = file
                    ? "Segmented hits the file gives no true collision for: nothing to judge their collision by."
                    : "Segmented hits with nothing to judge their collision by: their collection holds nothing to hold them against, or they stand for a particle whose collision the truth does not say (it could be any collision's).";
                chips.Add(new Chip
                {
                    Colour = lit.Any ? StageColours.Faint : StageColours.NotJudged, Text = $"collision not judged {notJudged:N0}",
                    Tooltip = (s.NotJudged == 0 ? "The " + unscored : segmentedOnes + (notScored == 0 ? "" : $" Also the {notScored:N0} " + unscored) + quiet)
                              + (lit.Any ? "\n\nGrey and faint while a highlight is on." : ""),
                    Shown = r && StageColours.Shows(Segmented.Unknown), Click = () => FlipSegmented(Segmented.Unknown), Set = on => SetSegmented(Segmented.Unknown, on), Under = Stage.Reconstruction,
                });
            }
        }

        // "\n\nThe reconstruction's collisions, matched by the most hits in common to the ground truth's: its 1 is the
        // truth's 2 (upsilon); its 2 is none of the truth's.", for a tooltip. Held against the true collisions its file
        // gives: "… matched by the most hits in common to the true ones its file gives: its 2 is the truth's 1.", numbers
        // alone (the file names no process).
        private static string SlotsFound(SegmentationQuality s)
        {
            if (s.Slots.Count == 0) return string.Empty;
            var said = new List<string>();
            foreach (int slot in s.Slots)
            {
                int c = s.CollisionOfSlot(slot);
                string process = s.ProcessOfSlot(slot);
                said.Add(c == 0 ? $"its {slot} is none of the truth's" : $"its {slot} is the truth's {c}" + (process.Length > 0 ? " (" + process + ")" : ""));
            }
            return "\n\nThe reconstruction's collisions, matched by the most hits in common to " + (s.FromTrueSlots ? "the true ones its file gives" : "the ground truth's") + ": " + string.Join("; ", said) + ".";
        }

        private static void FlipSegmented(Segmented judged)
        {
            if (!EventFilter.Current.Reconstruction)
            {
                // drawn off because its stage is off: the click draws this colour, stage and all
                StageColours.Show(judged, true);
                ShowStage(Stage.Reconstruction);
                EventFilter.NotifyChanged();
            }
            else StageColours.Show(judged, !StageColours.Shows(judged));
            SceneView.RepaintAll();
        }

        private static void SetSegmented(Segmented judged, bool on)
        {
            if (on) EventFilter.Current.Reconstruction = true;
            StageColours.Show(judged, on);
        }

        // The stages told apart by colour: the switch, and what each colour says of the event shown.
        private static void StageColoursRow(Physics.Event current)
        {
            bool on = EditorGUILayout.Toggle(new GUIContent("Stage colours", "Tell the three stages apart whatever the particle style: generated in white, simulated in the style's colours, reconstructed hits and tracks by how they stand against the simulation of the same event — and there what was simulated in one blue, since the style's red and green would be taken for the reconstruction's. Off: every stage in the style's colours."), StageColours.On);
            if (on != StageColours.On)
            {
                StageColours.On = on;
                EditorPrefs.SetBool(StageColoursPref, on);
                SceneView.RepaintAll();
            }
        }

        /// <summary>What of the event is drawn besides its stages: tracks, hits, collections; Show all, or Back.</summary>
        public static void ShowSwitches() => ShowRow(EventQueue.Current);

        // How much of each track is drawn behind its particle, and how tracks show through the detector's parts;
        // with no detector shown, why these cannot be set.
        private static void TrackRows(TrackLayer layer)
        {
            if (layer == null)
            {
                NoDetector("No detector is shown: tracks are drawn in one.");
                return;
            }
            EditorGUI.BeginChangeCheck();
            float tail = EditorGUILayout.Slider(new GUIContent("Tail", "Only the last part of each track is drawn, fading behind its particle: this fraction of the event. 0: the whole track stays."), layer.Tail, 0f, 1f);
            int percent = EditorGUILayout.IntSlider(new GUIContent("Behind parts (%)", "How opaque a track is drawn where a part of the detector is in front of it: 0 % hidden, 100 % as bright as in the open."), Mathf.RoundToInt(layer.HiddenOpacity * 100f), 0, 100);
            if (EditorGUI.EndChangeCheck())
            {
                layer.Tail = tail;
                layer.HiddenOpacity = percent / 100f;
                SceneView.RepaintAll();
            }
        }

        // Where every hit of the event went, in one note: nothing is hidden without saying so.
        private static void HitsAccount(Physics.Event current, TrackLayer layer)
        {
            HitLayer hits = EventTools.HitsOnDetector();
            if (hits != null && hits.Hits + hits.Filtered + hits.InNoPart + hits.InPassive > 0)
                PanelStyle.Note($"Hits: {current.Hits.Count:N0} in the event, in {current.Collections.Count} collections; {hits.Hits:N0} drawn, {hits.Reached:N0} of them reached by the clock" +
                    (hits.Filtered > 0 ? $"; {hits.Filtered:N0} left out by the filter" : "") +
                    (hits.InNoPart > 0 ? $"; {hits.InNoPart:N0} outside the detector " + (EventDrawing.OutsideDetector ? "(grey)" : "(not drawn)") : "") +
                    (hits.InPassive > 0 ? $"; {hits.InPassive:N0} in passive material " + (EventDrawing.PassiveMaterial ? "(drawn)" : "(not drawn)") : "") +
                    (layer != null && layer.Outside > 0 ? $". Tracks cut at the detector: {layer.Outside}" : ""));
        }

        /// <summary>
        /// The detector's own opacity, luminosity and saturation: the plain look's. (The outreach look has its
        /// own, set with it; while it is on these rows wait, and say so.)
        /// </summary>
        public static void DetectorLook()
        {
            DetectorRenderer detector = DetectorImport.Shown;
            if (detector == null) return;
            bool lookOn = detector.LookStandsIn;
            using (new EditorGUI.DisabledScope(lookOn))
            {
                EditorGUI.BeginChangeCheck();
                float opacity = EditorGUILayout.Slider(new GUIContent("Detector opacity", "How much of the detector shows against what is behind it. 0: none of it, only what happens in it. 0.5: as it is made. 1: nothing shows through it or through its tracks and hits; for a picture saved without its background."), detector.Opacity, 0f, 1f);
                float luminosity = EditorGUILayout.Slider(new GUIContent("Luminosity", "How light the detector is: 1 as its colours and its lighting make it, more for a lighter detector, less for a darker one."), detector.Luminosity, 0f, 4f);
                float saturation = EditorGUILayout.Slider(new GUIContent("Saturation", "How much colour the detector has: 1 as it is, 0 grey, more for stronger colours."), detector.Saturation, 0f, 2f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(detector, "Detector opacity, luminosity, saturation");
                    detector.Opacity = opacity;
                    detector.Luminosity = luminosity;
                    detector.Saturation = saturation;
                    EditorUtility.SetDirty(detector);
                    SceneView.RepaintAll();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                // wrapped in what the row leaves it: one line of it would set the page's width (and cut every row's right end)
                if (lookOn) GUILayout.Label(new GUIContent("The outreach look is on: it draws the detector with its own.", "These three are the detector's without the look. The look's own are set with it (" + Where.ViewerOutreach + ")."), PanelStyle.NoteStyle, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                else GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(lookOn || detector.GradeIsAsMade))
                    if (GUILayout.Button(new GUIContent("As made", "Opacity 0.5, luminosity 1, saturation 1: the detector as its colours and its lighting make it."), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        Undo.RecordObject(detector, "Detector as made");
                        detector.GradeAsMade();
                        EditorUtility.SetDirty(detector);
                        SceneView.RepaintAll();
                    }
            }
        }

        /// <summary>No detector is shown: said in a line, with the way to open a geometry.</summary>
        internal static void NoDetector(string said)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                PanelStyle.Warning(said);
                if (PanelStyle.RowButton("Geometry…", Where.ViewerGeometry)) RootWindow.Open(RootWindow.Section.Geometry);
            }
        }

        private static void Shown()
        {
            SceneView.RepaintAll();
            GUIUtility.ExitGUI(); // the list this was drawn from has changed
        }

        // What of the event is drawn: tracks, hits, which collections; and, while anything is left out, Show all
        // (after it, Back, until anything else changes).
        private static void ShowRow(Physics.Event current)
        {
            EventFilter filter = EventFilter.Current;
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Tracks", "The tracks, the incoming beams among them.", EventDrawing.ShowTracks, () => { EventDrawing.ShowTracks = !EventDrawing.ShowTracks; SceneView.RepaintAll(); GUIUtility.ExitGUI(); }),
                PanelStyle.Pill.Switch("Hits", "The hits. (Calorimeter towers, made of hits, are the outreach look's own switch.)", EventDrawing.ShowHits, () => { EventDrawing.ShowHits = !EventDrawing.ShowHits; SceneView.RepaintAll(); GUIUtility.ExitGUI(); }),
                PanelStyle.Pill.MenuButton(CollectionsOff(current, filter), "Show or hide the event's collections — one detector's hits, one algorithm's tracks — grouped by the part of the detector they lie in. A step of the reconstruction or a repeat of another collection, as the experiment declares them, is off until switched on.", () => CollectionMenu.Of(current, filter).ShowAsContext(), !current.IsEmpty),
            };
            if (CanGoBack) pills.Add(PanelStyle.Pill.Switch("Back", "What was left out before Show all, left out again.", false, () => { Back(); GUIUtility.ExitGUI(); }));
            else if (SomethingLeftOut) pills.Add(PanelStyle.Pill.Switch("Show all", ShowAllTip, false, () => { ShowEverything(); GUIUtility.ExitGUI(); }));
            PanelStyle.Pills(new GUIContent("Show", "What of the event is drawn."), pills);
        }

        // The collections pill's words: all on, or how many are off (switched off, and the steps and repeats off at first).
        private static string CollectionsOff(Physics.Event current, EventFilter filter)
        {
            int off = EventCollections.Off(current, filter);
            return off == 0 ? "All collections" : off == 1 ? "1 collection off" : $"{off} collections off";
        }

        /// <summary>What lies outside the detector, and hits in passive material: drawn too, or left out (Viewer > Filter).</summary>
        internal static void OutsideAndPassiveRow()
        {
            PanelStyle.Pills(new GUIContent("Show too", "What no detector measures, drawn or left out."), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Outside detector", "What a simulation follows beyond the detector — escaping muons, neutrons, photons, through the world's air for tens of metres — and the energy it leaves there. Nothing measures it. Off: tracks end at the detector's box, hits in no part are left out; on: all of it, those hits grey.", EventDrawing.OutsideDetector, () => { EventDrawing.OutsideDetector = !EventDrawing.OutsideDetector; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Passive material", "Hits in parts that hold no sensitive detector (magnets, beam pipe, supports). A simulation that scores every volume, as RootView's Geant4 run does, leaves most of the energy there; no detector measures it.", EventDrawing.PassiveMaterial, () => { EventDrawing.PassiveMaterial = !EventDrawing.PassiveMaterial; SceneView.RepaintAll(); }),
            });
        }

        /// <summary>One list of events as it stands in the window: how far it is scrolled, how tall the user made it.</summary>
        [System.Serializable]
        private sealed class ListState
        {
            public Vector2 Scroll;
            public float Height; // 0: as many rows as fit, up to eight
            [System.NonSerialized] public int ShownBefore = -2, CountBefore = -1;
            // The events picked out in this list (to forget together), and where a Shift click's run begins.
            [System.NonSerialized] public HashSet<Physics.Event> Picked = new HashSet<Physics.Event>();
            [System.NonSerialized] public Physics.Event PickedFrom;
        }

        [SerializeField] private ListState fileList = new ListState(), gunList = new ListState();

        private const float RowHeight = 20f, HeaderHeight = 16f;

        private static bool Contains(IReadOnlyList<Physics.Event> kept, Physics.Event one)
        {
            for (int i = 0; i < kept.Count; i++)
                if (ReferenceEquals(kept[i], one)) return true;
            return false;
        }

        private static int IndexIn(IReadOnlyList<Physics.Event> kept, Physics.Event one)
        {
            for (int i = 0; i < kept.Count; i++)
                if (ReferenceEquals(kept[i], one)) return i;
            return -1;
        }
        private static GUIStyle cell, cellRight, cellIndex, badge, cellBold;

        // A stage's badge: the stage's key colour (StageColours.Key, as the legend has it), darkened for the white letter on it.
        private static Color BadgeColour(Stage stage)
        {
            Color key = StageColours.Key(stage);
            return new Color(key.r * 0.62f, key.g * 0.62f, key.b * 0.62f, 1f);
        }

        // The events kept as a table, newest at the bottom: number, where it came from, which stages it
        // holds, particles, hits, and × to forget it. A click shows one. Up to eight rows before it
        // scrolls (the grip beneath gives it more or less room); the one shown is kept in sight when
        // another is shown or more are added.
        private void EventTable(IReadOnlyList<Physics.Event> kept, List<int> rows, ListState list, bool fired)
        {
            if (list.Picked == null) list.Picked = new HashSet<Physics.Event>(); // (not serialized: gone after a reload)
            HashSet<Physics.Event> picked = list.Picked;
            if (cell == null)
            {
                cell = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, padding = new RectOffset(2, 2, 0, 0) };
                cellBold = new GUIStyle(cell) { fontStyle = FontStyle.Bold };
                cellRight = new GUIStyle(cell) { alignment = TextAnchor.MiddleRight };
                cellIndex = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip };
                badge = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0) };
            }
            // (narrower, with a shorter title, in a narrow window: the event's name keeps most of the room)
            bool narrow = EditorGUIUtility.currentViewWidth < 400f;
            // the counts' columns as wide as their widest count, and a gap before it, so that two never run together;
            // candidates of time frames by their frame and number ("12·3"), the file's entry in the tooltip
            VerdictLayout layout = Verdict.Layout;
            bool candidates = layout != null && layout.CandidatesPerFrame > 0;
            bool accepted = candidates && !string.IsNullOrEmpty(layout.AcceptedField);
            int mostParticles = 0, mostHits = 0;
            long mostEntry = 0;
            string widestIndex = string.Empty;
            foreach (int i in rows)
            {
                mostParticles = Mathf.Max(mostParticles, kept[i].Particles.Count);
                mostHits = Mathf.Max(mostHits, kept[i].Hits.Count);
                mostEntry = Math.Max(mostEntry, kept[i].Header.Entry);
                string said = candidates ? CandidateIndex(kept[i]) : null;
                if (said != null && said.Length > widestIndex.Length) widestIndex = said;
            }
            if (widestIndex.Length > mostEntry.ToString().Length) widestIndex = widestIndex + " ";
            else widestIndex = mostEntry.ToString();
            // on a frame overlay: its candidates' rows tinted, the one lit's as the one shown
            FrameOverlay overlay = FrameOverlay.Of(EventQueue.Current);
            int litPlace = FrameOverlay.CandidateLitIn(EventQueue.Current);
            Physics.Event litOne = overlay != null && litPlace >= 0 ? overlay.Candidates[litPlace] : null;
            const float Gap = 8f;
            float Wide(int most) => cellRight.CalcSize(new GUIContent(most.ToString("N0"))).x + Gap;
            // the first column: the row in its list (fired), or the file's own entry (read), as wide as the largest
            float Index = fired ? (narrow ? 20f : 30f) : Mathf.Max(narrow ? 30f : 38f, cellIndex.CalcSize(new GUIContent(widestIndex)).x + 4f), Particles = Mathf.Max(narrow ? 40f : 70f, Wide(mostParticles)), HitsWidth = Mathf.Max(narrow ? 40f : 62f, Wide(mostHits));
            float Badges = accepted ? 73f : 54f;
            const float Forget = 20f;
            // the columns, right to left, within a row's rect
            void Columns(Rect r, out Rect index, out Rect name, out Rect stages, out Rect particles, out Rect hits, out Rect forget)
            {
                forget = new Rect(r.xMax - Forget, r.y, Forget, r.height);
                hits = new Rect(forget.x - HitsWidth - 4f, r.y, HitsWidth, r.height);
                particles = new Rect(hits.x - Particles, r.y, Particles, r.height);
                stages = new Rect(particles.x - Badges - 6f, r.y, Badges, r.height);
                index = new Rect(r.x, r.y, Index, r.height);
                name = Rect.MinMaxRect(index.xMax + 4f, r.y, stages.x - 4f, r.yMax);
            }

            // titles over the columns
            Rect head = EditorGUILayout.GetControlRect(false, HeaderHeight);
            head.xMin += 4f; head.xMax -= 4f + 14f; // the box's edge and its scrollbar
            Columns(head, out Rect hIndex, out Rect hName, out Rect hStages, out Rect hParticles, out Rect hHits, out _);
            GUI.Label(hIndex, fired ? new GUIContent("#", "The row in the list.")
                : candidates ? new GUIContent(narrow ? "Fr." : "Frame", "Of a candidate of a time frame: its frame and its number in it (12·3); its entry in the file in the tooltip. Else the file's own entry: what Read took.")
                : new GUIContent(narrow ? "Ent." : "Entry", "The file's own entry: what Read took."), PanelStyle.ColumnTitleRight);
            GUI.Label(hName, new GUIContent("Event", fired ? "What was fired, and what simulated it." : "What the file says of the event besides its name (the file's is the list's): its source, else its process."), PanelStyle.ColumnTitle);
            GUI.Label(hStages, new GUIContent("Stages", "G generator, S simulation, R reconstruction: what the event holds." + (accepted ? " ✓ / ✕: the candidate accepted or rejected by the classifier." : "")), PanelStyle.ColumnTitle);
            GUI.Label(hParticles, new GUIContent(narrow ? "Part." : "Particles", "Particles"), PanelStyle.ColumnTitleRight);
            GUI.Label(hHits, "Hits", PanelStyle.ColumnTitleRight);

            float content = rows.Count * RowHeight;
            float height = list.Height > 0 ? list.Height : Mathf.Min(rows.Count, 8) * RowHeight + EditorStyles.helpBox.padding.vertical + 2f;
            // keep the one shown in sight when it changes or more come
            float view = height - EditorStyles.helpBox.padding.vertical - 2f;
            if (EventPlayer.Index != list.ShownBefore || rows.Count != list.CountBefore)
            {
                int at = rows.IndexOf(EventPlayer.Index);
                if (at >= 0)
                {
                    float top = at * RowHeight;
                    if (top < list.Scroll.y) list.Scroll.y = top;
                    else if (top + RowHeight > list.Scroll.y + view) list.Scroll.y = top + RowHeight - view;
                }
                list.ShownBefore = EventPlayer.Index;
                list.CountBefore = rows.Count;
            }
            list.Scroll = EditorGUILayout.BeginScrollView(list.Scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, EditorStyles.helpBox, GUILayout.Height(height));
            UnityEngine.Event e = UnityEngine.Event.current;
            Color selected = PanelStyle.SelectedRow, stripe = PanelStyle.StripeRow, hover = PanelStyle.HoverRow;
            Color pickedColour = new Color(selected.r, selected.g, selected.b, 0.45f);
            int forget = -1, show = -1;
            for (int row = 0; row < rows.Count; row++)
            {
                int i = rows[row];
                Rect r = GUILayoutUtility.GetRect(10f, RowHeight, GUILayout.ExpandWidth(true));
                // rows out of sight are laid out but not drawn: told by the row's number, the same in every
                // pass (a layout pass has no rects yet, and would count other controls than the passes after it)
                float rowTop = row * RowHeight;
                if (rowTop + RowHeight < list.Scroll.y || rowTop > list.Scroll.y + view) continue;
                Physics.Event one = kept[i];
                bool inFrame = overlay != null && overlay.PlaceOf(one) >= 0;
                bool isShown = overlay != null ? ReferenceEquals(one, litOne) : i == EventPlayer.Index;
                Columns(r, out Rect index, out Rect name, out Rect stages, out Rect particles, out Rect hits, out Rect cross);
                if (e.type == EventType.Repaint)
                {
                    if (isShown) EditorGUI.DrawRect(r, selected);
                    else if (inFrame || picked.Contains(one)) EditorGUI.DrawRect(r, pickedColour);
                    else if (r.Contains(e.mousePosition)) EditorGUI.DrawRect(r, hover);
                    else if (row % 2 == 1) EditorGUI.DrawRect(r, stripe);
                }
                string candidate = candidates ? CandidateIndex(one) : null;
                if (candidate != null) GUI.Label(index, new GUIContent(candidate, $"Frame {candidate.Replace("·", ", candidate ")}; entry {one.Header.Entry} of the file."), cellIndex);
                else GUI.Label(index, fired ? (row + 1).ToString() : one.Header.Entry.ToString(), cellIndex);
                GUI.Label(name, new GUIContent(ShortName(one), Described(one)), isShown ? cellBold : cell);
                // a badge per stage: lit in the stage's colour when the event holds some of it
                float x = stages.x;
                foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                {
                    var b = new Rect(x, r.y + 3f, 16f, r.height - 6f);
                    x += 19f;
                    int n = ItemsOf(one, stage);
                    // a reconstruction beside a simulation run here is not that simulation's: said, not passed over
                    bool apart = stage == Stage.Reconstruction && n > 0 && (one.Header.Source ?? string.Empty).Contains(" + ") && !EventDisplayRun.IsReconstructedHere(one);
                    string letter = stage == Stage.Generator ? "G" : stage == Stage.Simulation ? "S" : "R";
                    if (e.type == EventType.Repaint)
                    {
                        Color c = BadgeColour(stage);
                        EditorGUI.DrawRect(b, n > 0 && !apart ? c : new Color(c.r, c.g, c.b, apart ? 0.4f : 0.12f));
                    }
                    Color was = GUI.contentColor;
                    GUI.contentColor = n > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                    string holds = $"{stage}: " + (n > 0 ? $"{CountOf(one, ItemKind.Particle, stage):N0} particles, {CountOf(one, ItemKind.Hit, stage):N0} hits" : "none");
                    // what the event holds of the stage: said, not done (Simulate and Reconstruct are under the list)
                    string tip = holds;
                    if (stage == Stage.Simulation && n > 0 && FireRun.OfTheGun(one)) tip += "\n\nSimulated here, in the geometry and field shown.";
                    else if (stage == Stage.Reconstruction && n > 0)
                        tip += apart ? "\n\nNot this simulation's: it was made from the file's own simulation, and this event was simulated again here. Read the entry again to have the three together."
                            : EventDisplayRun.IsReconstructedHere(one) ? "\n\nReconstructed here, with the experiment's command (" + Where.ViewerExperiment + ")."
                            : "\n\nAn experiment's own algorithms, not run here: it comes with an event file, beside the file's own simulation.";
                    GUI.Label(b, new GUIContent(letter, tip), badge);
                    GUI.contentColor = was;
                }
                if (accepted)
                {
                    // the classifier's word on the candidate: accepted, rejected, or none
                    bool? said = Verdict.AcceptedOf(one, layout);
                    var b = new Rect(x, r.y + 3f, 16f, r.height - 6f);
                    if (said.HasValue && e.type == EventType.Repaint)
                    {
                        Color c = said.Value ? StageColours.Good : StageColours.Wrong;
                        EditorGUI.DrawRect(b, new Color(c.r * 0.62f, c.g * 0.62f, c.b * 0.62f, 1f));
                    }
                    double fake = Verdict.FakeOf(one, layout);
                    string tip = (said == null ? "The classifier says nothing of this candidate." : said.Value ? "Accepted by the classifier." : "Rejected by the classifier.")
                                 + (double.IsNaN(fake) ? "" : " P(fake) " + fake.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ".");
                    GUI.Label(b, new GUIContent(said == null ? "" : said.Value ? "✓" : "✕", tip), badge);
                }
                GUI.Label(particles, one.Particles.Count.ToString("N0"), cellRight);
                GUI.Label(hits, one.Hits.Count.ToString("N0"), cellRight);
                if (GUI.Button(new Rect(cross.x + 2f, r.y + 2f, cross.width - 2f, r.height - 4f), new GUIContent("×", picked.Count > 1 && picked.Contains(one) ? $"Forget the {picked.Count} events picked." : "Forget this event."), EditorStyles.miniButton)) forget = i;
                else if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                {
                    if (e.shift && list.PickedFrom != null && IndexIn(kept, list.PickedFrom) >= 0)
                    {
                        // a run, from the one last clicked to this one
                        int from = IndexIn(kept, list.PickedFrom);
                        if (!(e.control || e.command)) picked.Clear();
                        for (int k = Mathf.Min(from, i); k <= Mathf.Max(from, i); k++)
                            if (rows.Contains(k)) picked.Add(kept[k]); // a run stays within its list
                    }
                    else if (e.control || e.command)
                    {
                        // one more, or one fewer; the one shown counts as picked from the start
                        if (picked.Count == 0 && rows.Contains(EventPlayer.Index) && EventPlayer.Index != i) picked.Add(kept[EventPlayer.Index]);
                        if (!picked.Remove(one)) picked.Add(one);
                        list.PickedFrom = one;
                    }
                    else
                    {
                        picked.Clear();
                        picked.Add(one);
                        list.PickedFrom = one;
                        show = i;
                    }
                    e.Use();
                    RootViewWindow.RepaintAll();
                }
            }
            EditorGUILayout.EndScrollView();
            list.Height = ListGrip(list.Height, height, Repaint);
            if (forget >= 0)
            {
                if (picked.Count > 1 && picked.Contains(kept[forget])) EventPlayer.Remove(new HashSet<Physics.Event>(picked));
                else EventPlayer.Remove(forget);
                picked.Clear();
                Shown();
            }
            if (show >= 0)
            {
                // on a frame overlay, the row's candidate lit too (within the frame shown, nothing pushed again)
                Physics.Event clicked = kept[show];
                bool moved = show != EventPlayer.Index && EventPlayer.Show(show);
                if (FrameOverlay.IsOverlay(EventQueue.Current))
                {
                    FrameOverlay.LightCandidateOf(EventQueue.Current, clicked);
                    moved = true;
                }
                if (moved) Shown();
            }
            if (e.type == EventType.MouseMove) RootViewWindow.RepaintAll(); // the hover follows the pointer
        }

        // A candidate of a time frame as the list says it, "12·3"; null for any other event.
        private static string CandidateIndex(Physics.Event one) =>
            FrameOverlay.TryFrameOf(one, out long frame, out int candidate) ? frame.ToString(System.Globalization.CultureInfo.InvariantCulture) + "·" + candidate.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

        // "Process: DIS  ·  Reconstructed as: DIS (p = 0.87)": what is known of the two, empty if neither.
        internal static string ProcessLine(Physics.Event one)
        {
            if (one == null || one.IsEmpty) return string.Empty;
            var parts = new List<string>();
            string process = Truth.ProcessLine(one);
            if (process.Length > 0) parts.Add(process);
            string verdict = Verdict.Of(one)?.Line ?? string.Empty;
            if (verdict.Length > 0) parts.Add(verdict);
            return string.Join("  ·  ", parts);
        }

        // RootView's own Geant4 runs as "Geant4": the version and physics list are in the tooltip, with everything else.
        private static string Geant4Short(string source) => System.Text.RegularExpressions.Regex.Replace(source, @"Geant4 \d[\d.]*( \S+)?", "Geant4");

        // An event's name at the top of the Viewer: a read one's file and entry ("pions.edm4hep.root #2"), a fired one's as in its list.
        private static string LineName(Physics.Event one)
        {
            NamesOfTheTable();
            return lineNames.GetValue(one, e =>
                FireRun.OfTheGun(e) ? ShortName(e) : Geant4Short(string.IsNullOrEmpty(e.Header.Source) ? "event" : e.Header.Source) + " #" + e.Header.Entry);
        }

        // An event's name in its list, without what the list's head and first column say: of a read event what its
        // source says besides the file's name, else its process, else "event"; of a fired one what was fired and
        // what simulated it ("10 × pi+ at 1 GeV/c + Geant4", "Collision 12 + Geant4").
        private static string ShortName(Physics.Event one)
        {
            NamesOfTheTable();
            return shortNames.GetValue(one, NamedOnce);
        }

        private static string NamedOnce(Physics.Event one)
        {
            string source = Geant4Short(one.Header.Source ?? string.Empty);
            int plus = source.IndexOf(" + ", StringComparison.Ordinal);
            string head = plus >= 0 ? source.Substring(0, plus) : source, tail = plus >= 0 ? source.Substring(plus) : string.Empty;
            if (FireRun.OfTheGun(one))
                return (head.StartsWith(Collisions.SourcePrefix, StringComparison.Ordinal) ? $"Collision {one.Header.Entry}" : Primaries(one)) + tail;
            if (head.EndsWith(".root", StringComparison.OrdinalIgnoreCase)) head = string.Empty;
            string rest = (head + tail).Trim(' ', '+');
            if (rest.Length == 0) rest = one.Header.Process ?? string.Empty;
            return rest.Length > 0 ? rest : "event";
        }

        // What the gun fired in an event, in a few words: "pi- at 1 GeV/c", "10 × pi+ at 2 GeV/c", "12 particles".
        private static string Primaries(Physics.Event one)
        {
            ParticleTable particles = one.Particles;
            int n = 0, pdg = 0;
            bool samePdg = true, sameMomentum = true;
            double momentum = 0;
            for (int i = 0; i < particles.Count; i++)
            {
                if (particles.Stage[i] != Stage.Generator || particles.Status[i] != ParticleStatus.Primary) continue;
                Vec3 m = particles.Momentum[i];
                double size = Math.Sqrt(m.X * m.X + m.Y * m.Y + m.Z * m.Z);
                if (n == 0)
                {
                    pdg = particles.Pdg[i];
                    momentum = size;
                }
                else
                {
                    if (particles.Pdg[i] != pdg) samePdg = false;
                    if (Math.Abs(size - momentum) > 1e-6 * Math.Max(1.0, momentum)) sameMomentum = false;
                }
                n++;
            }
            if (n == 0) return "event";
            if (!samePdg) return $"{n} particles";
            return (n > 1 ? n + " × " : "") + NameOf(pdg) + (sameMomentum ? $" at {momentum:0.###} GeV/c" : "");
        }

        /// <summary>
        /// A grip under a list: dragged, it gives the list more or less room. Returns the list's height
        /// (<paramref name="height"/> until it is first dragged, from <paramref name="heightNow"/> then).
        /// </summary>
        private static readonly int GripHint = "RootViewListGrip".GetHashCode();

        internal static float ListGrip(float height, float heightNow, Action repaint)
        {
            Rect grip = EditorGUILayout.GetControlRect(false, 7f);
            var handle = new Rect(grip.center.x - 18f, grip.y + 2f, 36f, 3f);
            EditorGUI.DrawRect(handle, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.3f) : new Color(0f, 0f, 0f, 0.3f));
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeVertical);
            int id = GUIUtility.GetControlID(GripHint, FocusType.Passive, grip);
            UnityEngine.Event e = UnityEngine.Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (grip.Contains(e.mousePosition)) { GUIUtility.hotControl = id; height = heightNow; e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { height = Mathf.Clamp(height + e.delta.y, 32f, 1200f); e.Use(); repaint?.Invoke(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
            }
            return height;
        }

        // One of the editor's own icons (its dark-skin form in the dark skin), with a tooltip.
        private static GUIContent Icon(string name, string tooltip)
        {
            Texture image = EditorGUIUtility.FindTexture(EditorGUIUtility.isProSkin ? "d_" + name : name) ?? EditorGUIUtility.FindTexture(name);
            return image != null ? new GUIContent(image, tooltip) : new GUIContent(name, tooltip);
        }

        // Playing the event shown, as the player bar along the Scene view does it: the event before and
        // after (within its list, whether it plays or not), a step back and on beside play, the clock; at the
        // end ▾, how events play (open or not). The same EventPlayer behind both.
        private static GUIStyle rightLabel;
        private static GUIStyle RightLabel => rightLabel ?? (rightLabel = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip });

        internal static void PlayRow(Physics.Event current, ref bool optionsOpen)
        {
            bool playable = current != null && !current.IsEmpty && current.TimeMax > current.TimeMin;
            bool steps = PanelStyle.LineWidth >= StepsWidth; // narrower: the steps are with the playing options, and the slider keeps its room
            bool others = EventPlayer.InItsList.Of >= 2;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!others))
                    if (GUILayout.Button(Icon("Animation.FirstKey", "The event before in its list (from the first, the last)"), EditorStyles.miniButtonLeft, GUILayout.Width(26), GUILayout.Height(20)) && EventPlayer.Previous()) Shown();
                using (new EditorGUI.DisabledScope(!playable))
                {
                    if (steps && GUILayout.Button(Icon("Animation.PrevKey", "A step back: a fiftieth of the event"), EditorStyles.miniButtonMid, GUILayout.Width(26), GUILayout.Height(20))) { EventPlayer.Step(-0.02); SceneView.RepaintAll(); }
                    if (GUILayout.Button(Icon(EventPlayer.Playing ? "PauseButton" : "PlayButton", EventPlayer.Playing ? "Pause" : "Play"), EditorStyles.miniButtonMid, GUILayout.Width(30), GUILayout.Height(20)))
                    {
                        int was = EventPlayer.Index;
                        if (EventPlayer.Playing) EventTools.Pause(); else EventTools.Play();
                        SceneView.RepaintAll();
                        if (EventPlayer.Index != was) Shown(); // in turn, gone on from an event played through: the next one shown
                    }
                    if (steps && GUILayout.Button(Icon("Animation.NextKey", "A step on: a fiftieth of the event"), EditorStyles.miniButtonMid, GUILayout.Width(26), GUILayout.Height(20))) { EventPlayer.Step(0.02); SceneView.RepaintAll(); }
                }
                using (new EditorGUI.DisabledScope(!others))
                    if (GUILayout.Button(Icon("Animation.LastKey", "The event after in its list (from the last, the first)"), EditorStyles.miniButtonRight, GUILayout.Width(26), GUILayout.Height(20)) && EventPlayer.Next()) Shown();
                using (new EditorGUI.DisabledScope(!playable))
                {
                    // The clock, even along the slider at the pace set; the reading in ns.
                    EditorGUI.BeginChangeCheck();
                    float progress = GUILayout.HorizontalSlider((float)EventPlayer.Progress, 0f, 1f, GUILayout.MinWidth(70), GUILayout.ExpandWidth(true));
                    if (EditorGUI.EndChangeCheck())
                    {
                        EventPlayer.Pause();
                        EventPlayer.SeekProgress(progress);
                        SceneView.RepaintAll();
                    }
                    double clock = EventQueue.Clock, span = playable ? current.TimeMax - current.TimeMin : 0;
                    // in the unit the event's length is best read in, and as wide as that length written twice
                    double unit = span >= 1e9 ? 1e9 : span >= 1e6 ? 1e6 : span >= 1e3 ? 1e3 : 1;
                    string unitName = unit == 1e9 ? "s" : unit == 1e6 ? "ms" : unit == 1e3 ? "µs" : "ns";
                    string digits = span / unit >= 100 ? "F1" : "F2";
                    string whole = (span / unit).ToString(digits);
                    // in a narrow window the clock alone, the event's length in the tooltip: the slider keeps some room
                    bool both = PanelStyle.LineWidth >= 360f;
                    string longest = both ? $"{whole} / {whole} {unitName}" : $"{whole} {unitName}";
                    float reading = playable ? RightLabel.CalcSize(new GUIContent(longest)).x + 4f : 0f;
                    string now = playable ? ((clock - current.TimeMin) / unit).ToString(digits) : string.Empty;
                    GUILayout.Label(new GUIContent(playable ? (both ? $"{now} / {whole} {unitName}" : $"{now} {unitName}") : "", $"The clock, of the event's length: {whole} {unitName} ({span:N1} ns)."), RightLabel, GUILayout.Width(reading));
                }
                if (PanelStyle.Switch(optionsOpen, new GUIContent("▾", "How events play: at the end, the clock, the slow-down."), GUILayout.Width(20), GUILayout.Height(20))) optionsOpen = !optionsOpen;
            }
            if (EventPlayer.Playing) EditorWindow.focusedWindow?.Repaint();
        }

        // An event in a line: its source and number, and what it is made of (which of it is background is added as it stands).
        private static string Describe(Physics.Event one)
        {
            var counts = new SortedDictionary<int, int>();
            for (int i = 0; i < one.Particles.Count; i++)
            {
                counts.TryGetValue(one.Particles.Pdg[i], out int n);
                counts[one.Particles.Pdg[i]] = n + 1;
            }
            var parts = new List<string>();
            foreach (KeyValuePair<int, int> kind in counts)
            {
                if (parts.Count == 4)
                {
                    parts.Add("…");
                    break;
                }
                parts.Add((kind.Value > 1 ? kind.Value + " " : "") + NameOf(kind.Key));
            }
            return EventPlayer.Describe(one) + (parts.Count > 0 ? "  (" + string.Join(", ", parts) + ")" : "");
        }

        private static string askedWhatItHolds;
    }
}
