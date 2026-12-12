using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace RootView.EditorTools
{
    /// <summary>
    /// The event player, in the Scene view: what a film player's bar is to a film. Back to the event
    /// before, a step back, play or pause, a step on, on to the next event; the clock to drag, with
    /// the time in nanoseconds; how fast; whether it goes round again or on to the next event; and
    /// how much of each track is kept behind its particle.
    ///
    /// It plays the events read from a file or fired by the gun: tracks grow as their particles
    /// travel, hits flare as they happen, plots fill. Everything here is the one
    /// <see cref="EventPlayer"/>, so the Viewer's player and this bar always agree.
    /// </summary>
    // Opened from the ROOT band (RootBand): no longer an overlay of its own.
    public sealed class EventPlayerOverlay : Overlay
    {
        /// <summary>The bar's widest, in points: the clock row fills it, the other rows wrap within it.</summary>
        public const float WidestPx = 520f;

        public override VisualElement CreatePanelContent()
        {
            // The other panels' root: never wider than the view it is in, the rows wrapping to the width they get
            // (680 took a third of a 2,000-pixel view: "why so large").
            VisualElement root = OverlayRows.Root(this, WidestPx, out VisualElement controls, out Label nothing, "No event yet: read an event file or fire the particle gun (" + Where.ReadOrFire + ").");

            // ---- the buttons, the clock, the time ----
            // wrapping: in a narrow view the clock and the time go to a line of their own rather than past the edge
            var top = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center } };
            Button Small(string text, string tooltip, System.Action clicked, float width = 26)
            {
                var button = new Button(() =>
                {
                    clicked();
                    SceneView.RepaintAll();
                }) { text = text, tooltip = tooltip };
                button.style.width = width;
                button.style.marginLeft = button.style.marginRight = 1;
                button.style.paddingLeft = button.style.paddingRight = 0;
                return button;
            }
            Button previous = Small("|◀", "The event before", () => EventPlayer.Previous(), 30);
            Button back = Small("◀", "A step back: a fiftieth of the event", () => EventPlayer.Step(-0.02));
            Button play = Small("Play", "Play, or pause", () =>
            {
                if (EventPlayer.Playing) EventTools.Pause();
                else EventTools.Play();
            }, 52);
            Button forward = Small("▶", "A step on: a fiftieth of the event", () => EventPlayer.Step(0.02));
            Button next = Small("▶|", "The event after", () => EventPlayer.Next(), 30);
            foreach (Button button in new[] { previous, back, play, forward, next }) top.Add(button);

            var clock = new Slider(0f, 1f) { tooltip = "Where the clock is in the event. Drag to scrub: tracks, hits and plots follow, forwards and back." };
            clock.style.flexGrow = 1;
            clock.style.minWidth = 120;
            clock.style.marginLeft = 8;
            clock.RegisterValueChangedCallback(e =>
            {
                EventPlayer.Pause();
                EventPlayer.SeekProgress(e.newValue); // even along the slider at the pace set
                SceneView.RepaintAll();
            });
            top.Add(clock);
            var time = new Label { style = { minWidth = 96, unityTextAlign = TextAnchor.MiddleRight } };
            top.Add(time);
            controls.Add(top);

            // ---- which event, how fast, what happens at the end, the tail ----
            // Which event, on a line of its own: what it is, and where it came from.
            var which = new Label { style = { opacity = 0.8f, overflow = Overflow.Hidden, whiteSpace = WhiteSpace.Normal, marginTop = 2 } };
            controls.Add(which);
            // Rows as the other panels have them: the word in a column of its own, what follows wrapping
            // under the first control, not under the word.
            var rows = new OverlayRows(controls);

            // ---- how it plays ----
            VisualElement playRow = rows.Row("Play", "How the event plays: how fast, what happens at its end, how the clock paces it.");
            // at the end: stop, play it again, or the next — one choice
            var atEnd = new DropdownField(new List<string>(EventPlayer.EndActionNames), (int)EventPlayer.AtTheEnd)
            {
                tooltip = "At the end of the event: stop there, play it again, or go on to the next (after the last, the first).",
                style = { marginLeft = 6 },
            };
            atEnd.RegisterValueChangedCallback(e =>
            {
                int at = System.Array.IndexOf(EventPlayer.EndActionNames, e.newValue);
                if (at >= 0) EventPlayer.AtTheEnd = (EventPlayer.EndAction)at;
            });
            playRow.Add(new Label("At the end") { style = { marginLeft = 6, unityTextAlign = TextAnchor.MiddleLeft } });
            playRow.Add(atEnd);
            // beside it, the grace time: how long the event stays whole at its end before it begins again or the next one does
            var holdNames = new List<string>();
            foreach (double seconds in EventPlayer.HoldChoices) holdNames.Add(EventPlayer.HoldText(seconds));
            var holdLabel = new Label("hold") { tooltip = EventPlayer.HoldTip, style = { marginLeft = 4, unityTextAlign = TextAnchor.MiddleLeft } };
            var hold = new DropdownField(holdNames, EventPlayer.HoldChoiceIndex) { tooltip = EventPlayer.HoldTip, style = { marginLeft = 2, width = 64 } };
            hold.RegisterValueChangedCallback(e =>
            {
                int at = holdNames.IndexOf(e.newValue);
                if (at >= 0) EventPlayer.HoldSeconds = EventPlayer.HoldChoices[at];
            });
            playRow.Add(holdLabel);
            playRow.Add(hold);
            var keepTime = new Toggle { text = "Keep time", tooltip = "Going to the event before or after keeps the time the clock is at, so that events are compared at the same moment. Off: each starts at its beginning. (Playing one after another always starts each at its beginning.)", style = { marginLeft = 6 } };
            keepTime.RegisterValueChangedCallback(e => EventPlayer.KeepTime = e.newValue);
            playRow.Add(keepTime);
            // The slow-down, in steps of ten: the coarse factor; the slider is the fine one.
            const string slowTip = "Slow-down: how long one nanosecond of the event takes to play at 1×, in steps of ten. Every event plays in proportion to its own length; type an exact value in " + Where.PlayingOptions + ".";
            var slowDowns = new List<string>();
            foreach (double perNs in EventPlayer.SlowDownsPerNs) slowDowns.Add(EventPlayer.SlowDownText(perNs));
            var slow = new DropdownField(slowDowns, EventPlayer.SlowDownIndex) { tooltip = slowTip };
            slow.style.width = 104;
            slow.style.marginLeft = 8;
            slow.RegisterValueChangedCallback(e =>
            {
                int at = slowDowns.IndexOf(e.newValue);
                if (at >= 0) EventPlayer.SecondsPerNanosecond = EventPlayer.SlowDownsPerNs[at];
            });
            playRow.Add(slow);
            // The whole event: the clock at its end, paused. (A "Whole" switch drew tracks whole
            // whatever the clock said, and so overrode the player; this goes to the same picture and
            // leaves the player in charge.)
            var whole = new Button(() =>
            {
                EventPlayer.End();
                SceneView.RepaintAll();
            }) { text = "End", tooltip = "To the end of the event, paused: every track whole, every hit shown. Play goes on from there.", style = { marginLeft = 8 } };
            playRow.Add(whole);

            // What is drawn (stages, tracks, hits, field, outreach) is the Display panel's; the filter and Fire, the Events panel's.

            rows.EvenSpacing();

            // Kept in step with the player: it is also driven from the Viewer, and by itself while playing.
            root.schedule.Execute(() =>
            {
                OverlayRows.Fit(this, root, WidestPx);
                Physics.Event current = EventQueue.Current;
                int kept = EventPlayer.Events.Count;
                bool any = kept > 0 && !current.IsEmpty;
                nothing.style.display = any ? DisplayStyle.None : DisplayStyle.Flex;
                controls.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
                if (!any) return;
                double span = current.TimeMax - current.TimeMin;
                bool playable = span > 0;
                play.text = EventPlayer.Playing ? "Pause" : "Play";
                play.SetEnabled(playable);
                back.SetEnabled(playable);
                forward.SetEnabled(playable);
                // another event of the shown one's list to go to (stepping stays within it)
                bool another = EventPlayer.InItsList.Of > 1;
                previous.SetEnabled(another);
                next.SetEnabled(another);
                clock.SetEnabled(playable);
                clock.SetValueWithoutNotify((float)EventPlayer.Progress);
                // The time since the event began, and how long it lasts: the same reading whichever event is shown.
                time.text = $"{EventQueue.Clock - current.TimeMin:F1} / {span:F1} ns";
                which.text = EventPlayer.Counter + ":  " + EventPlayer.Describe(current);
                slow.SetValueWithoutNotify(slowDowns[EventPlayer.SlowDownIndex]);
                atEnd.SetValueWithoutNotify(EventPlayer.EndActionNames[(int)EventPlayer.AtTheEnd]);
                hold.SetValueWithoutNotify(holdNames[EventPlayer.HoldChoiceIndex]);
                // a grace time is for Loop and Next: Stop holds the event at its end for good
                bool holds = EventPlayer.AtTheEnd != EventPlayer.EndAction.Stop;
                hold.SetEnabled(holds);
                holdLabel.SetEnabled(holds);
                keepTime.SetValueWithoutNotify(EventPlayer.KeepTime);
            }).Every(50);
            return root;
        }
    }
}
