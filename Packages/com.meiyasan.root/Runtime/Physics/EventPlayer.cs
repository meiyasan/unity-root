using System;
using System.Collections.Generic;

namespace RootView.Physics
{
    /// <summary>
    /// Plays events: keeps the ones that have been published, shows any of them again, and moves
    /// animation time through the one that is shown.
    ///
    /// The <see cref="EventQueue"/> shows one event to every sink; this is what decides which, and
    /// when its clock moves. It has no clock of its own: whoever has a frame to draw — the editor's
    /// update in edit mode, the game's in play mode — says how much real time has passed
    /// (<see cref="Advance"/>), so that an event plays the same in both.
    ///
    /// Main thread only, like the queue.
    /// </summary>
    public static class EventPlayer
    {
        private static readonly List<Event> events = new List<Event>();
        private static bool listening, showing;

        /// <summary>The events kept, oldest first.</summary>
        public static IReadOnlyList<Event> Events => events;

        /// <summary>How many events are kept; the oldest go first.</summary>
        public static int Capacity = 200;

        /// <summary>Which of <see cref="Events"/> is shown; -1 if none of them is.</summary>
        public static int Index { get; private set; } = -1;

        /// <summary>Changes whenever the list does. A cheap way for a panel or a save to notice.</summary>
        public static long Version { get; private set; }

        /// <summary>
        /// Whether the clock moves on as real time passes (<see cref="Advance"/>). Paused, stepped, scrubbed, at the end:
        /// not. Each change is said by <see cref="PlayingChanged"/>.
        /// </summary>
        public static bool Playing
        {
            get => playing;
            private set
            {
                if (playing == value) return;
                playing = value;
                PlayingChanged?.Invoke();
            }
        }

        private static bool playing;

        /// <summary>
        /// Raised whenever <see cref="Playing"/> changes, however it changed (Play, Pause, a step, End, the next event
        /// begun, an event's end reached). Pausing does not move the clock, so what is drawn by whether the event plays
        /// (the hits' flare) is told here, not by the clock.
        /// </summary>
        public static event Action PlayingChanged;

        /// <summary>
        /// At the end of the event shown, play it again from its beginning. Wins over
        /// <see cref="Continuous"/>: with both on, the event shown repeats. (Going to another event by
        /// hand, before the first or after the last, also wraps round while it is on.)
        /// </summary>
        public static bool Loop = true;

        /// <summary>
        /// At the end of an event go on to the next one — after the last, the first again — unless
        /// <see cref="Loop"/> holds the event shown.
        /// </summary>
        public static bool Continuous;

        /// <summary>What happens when an event has played to its end.</summary>
        public enum EndAction { Stop, Loop, Next }

        /// <summary>
        /// At an event's end: stop there, play it again, or go on to the next (after the last, the
        /// first) — <see cref="Loop"/> and <see cref="Continuous"/> as one choice. Again or on, after
        /// the grace time (<see cref="HoldSeconds"/>), the event whole at its end meanwhile.
        /// </summary>
        public static EndAction AtTheEnd
        {
            get => Loop ? EndAction.Loop : Continuous ? EndAction.Next : EndAction.Stop;
            set
            {
                TakenOver?.Invoke();
                Loop = value == EndAction.Loop;
                Continuous = value == EndAction.Next;
            }
        }

        /// <summary>
        /// Long stretches where nothing new appears are not waited through: when the next point or
        /// hit is more than <see cref="QuietSeconds"/> of play away, the clock goes to just before it
        /// (<see cref="LeadSeconds"/>); and once <see cref="Tail"/> of the event's points and hits
        /// have appeared, to the end, where the rest is shown at once, if the rest is a long tail: more
        /// than <see cref="TailSeconds"/> of play, its quiet stretches skipped. While things happen the
        /// slow-down sets the pace as before. (A 15 µs frame of a file has 99 % of its activity in its
        /// first 2 µs, then late neutrons, one every few hundred nanoseconds.)
        /// </summary>
        public static bool SkipQuiet = true;
        /// <summary>Seconds of play with nothing new that are not waited through.</summary>
        public const double QuietSeconds = 0.5;
        /// <summary>Seconds of play before the next thing that a skip arrives at.</summary>
        public const double LeadSeconds = 0.15;
        /// <summary>The share of an event's points and hits after which the rest is shown at once, if it is a long tail (<see cref="TailSeconds"/>).</summary>
        public const double Tail = 0.99;
        /// <summary>
        /// The most play, seconds at the pace set, that what is left after the <see cref="Tail"/> may take and still be
        /// played, its quiet stretches skipped as anywhere: a short event's last stragglers are seen arriving, its end
        /// reached by playing (the clock jumped to the end from two thirds of the bar). Longer, the tail is not waited
        /// for: the hundreds of late neutrons of a 15 µs frame, microseconds apart, are shown at once at its end.
        /// </summary>
        public const double TailSeconds = 2;

        /// <summary>How long an event plays at speed 1, seconds, with quiet stretches skipped (<see cref="DurationOf"/> without).</summary>
        public static double PlayedSecondsOf(Event e)
        {
            double whole = DurationOf(e);
            if (!SkipQuiet || e == null || !(e.TimeMax > e.TimeMin)) return whole;
            double[] a = Activity(e);
            if (a.Length <= 2) return whole; // nothing drawn: nothing skipped
            double perNs = whole / (e.TimeMax - e.TimeMin);
            // (a short tail is played to the end of the run, the last of the activity)
            double tail = Math.Min(TailFrom(a, perNs), a[a.Length - 1]), played = 0;
            for (int i = 1; i < a.Length && a[i - 1] < tail; i++)
            {
                double gap = (Math.Min(a[i], tail) - a[i - 1]) * perNs;
                played += gap > QuietSeconds ? LeadSeconds : gap;
            }
            return Math.Max(0.05, played);
        }

        // Where the clock goes instead, playing forwards at progress p: past a long tail, to the end; with
        // nothing for a while, to just before the next thing. p itself when neither.
        private static double SkipFrom(Event e, double p)
        {
            if (!SkipQuiet || Pace > 0 || !(e.TimeMax > e.TimeMin) || p >= 1) return p;
            double[] a = Activity(e);
            // Nothing of the event is drawn (every stage switched off, all of it filtered out): there is no
            // "next thing" to skip to. Skipping then went straight to the end, and with events played in
            // turn the player ran through them one a frame. The event plays out in its own time instead.
            if (a.Length <= 2) return p;
            double now = ClockAt(e, p);
            double perNs = DurationOf(e) / (e.TimeMax - e.TimeMin) / Math.Max(Math.Abs(Speed), 1e-9);
            if (now >= TailFrom(a, perNs)) return 1;
            int j = Array.BinarySearch(a, now);
            j = j < 0 ? ~j : j + 1;
            while (j < a.Length && a[j] <= now) j++;
            if (j >= a.Length) return 1;
            if ((a[j] - now) * perNs <= QuietSeconds) return p;
            return Math.Max(p, ProgressAt(e, a[j] - LeadSeconds / perNs));
        }

        // Where a long tail begins, ns: the time by which Tail of the activity a (sorted, the run's ends in it) has
        // appeared, when what is left after it would take more than TailSeconds of play at perNs seconds a nanosecond,
        // its quiet stretches skipped as Advance skips them; else +∞, a short tail being played. Kept for the activity
        // and the pace last asked about: it is asked at every frame of play.
        private static double TailFrom(double[] a, double perNs)
        {
            if (ReferenceEquals(a, tailOf) && perNs == tailPerNs) return tailFrom;
            int at = (int)(Tail * (a.Length - 1));
            double left = 0, from = double.PositiveInfinity;
            for (int i = at + 1; i < a.Length; i++)
            {
                double gap = (a[i] - a[i - 1]) * perNs;
                left += gap > QuietSeconds ? LeadSeconds : gap;
                if (left > TailSeconds)
                {
                    from = a[at];
                    break;
                }
            }
            tailOf = a;
            tailPerNs = perNs;
            return tailFrom = from;
        }

        private static double[] tailOf;
        private static double tailPerNs, tailFrom;

        /// <summary>The choices of <see cref="AtTheEnd"/> in words.</summary>
        public static readonly string[] EndActionNames = { "Stop", "Loop", "Next event" };

        /// <summary>Seconds a whole event takes to play at speed 1.</summary>
        public static double Duration = 4;

        /// <summary>The ends of the speed slider: −MaxSpeed (backwards, fast) to +MaxSpeed; 1 is real pace at the slow-down set.</summary>
        public const double MaxSpeed = 4;
        /// <summary>The slowest the slider plays, either way: a speed of 0 would stand still.</summary>
        public const double MinSpeed = 0.05;

        /// <summary>A slider's value as a speed: clamped to ±MaxSpeed and kept away from 0 (the sign chooses the direction).</summary>
        public static double SpeedFromSlider(double value)
        {
            double v = Math.Max(-MaxSpeed, Math.Min(MaxSpeed, value));
            if (Math.Abs(v) < MinSpeed) v = v < 0 ? -MinSpeed : MinSpeed;
            return v;
        }

        /// <summary>A speed in words, short enough for a label: "1×", "0.25×", "◀ 2×" (backwards).</summary>
        public static string SpeedText(double speed) => (speed < 0 ? "◀ " : "") + Math.Abs(speed).ToString("0.##") + "×";

        /// <summary>
        /// Seconds of play for each microsecond of an event's clock, at speed 1 — so that events
        /// play in proportion to their length (a 29 ns event briefly, a 14 µs frame long). 0: every
        /// event plays in <see cref="Duration"/> seconds whatever its length.
        /// </summary>
        public static double SecondsPerMicrosecond = DefaultSecondsPerMicrosecond;
        /// <summary>
        /// The slow-down to start with: one nanosecond of the event in a tenth of a second (Marco,
        /// watching: at 1 ns = 0.02 s a speed of 0.12× was right, i.e. 1 ns ≈ 0.17 s; a 30 ns gun event
        /// takes 3 s, a 2 µs Geant4 event 200 s — the speed slider or a coarser step for those).
        /// </summary>
        public const double DefaultSecondsPerMicrosecond = 100;

        /// <summary>
        /// The slow-downs offered, as seconds of play for one nanosecond of the event, in steps of ten:
        /// the coarse factor; the speed slider is the fine one.
        /// </summary>
        public static readonly double[] SlowDownsPerNs = { 1e-4, 1e-3, 1e-2, 1e-1, 1, 10, 100 };

        /// <summary>Seconds of play for one nanosecond of the event (the slow-down), at speed 1.</summary>
        public static double SecondsPerNanosecond
        {
            get => SecondsPerMicrosecond / 1000.0;
            set => SecondsPerMicrosecond = Math.Max(1e-9, value) * 1000.0;
        }

        /// <summary>Which of <see cref="SlowDownsPerNs"/> is nearest the slow-down in use.</summary>
        public static int SlowDownIndex
        {
            get
            {
                int best = 0;
                double target = Math.Log10(Math.Max(1e-12, SecondsPerNanosecond));
                for (int i = 1; i < SlowDownsPerNs.Length; i++)
                    if (Math.Abs(Math.Log10(SlowDownsPerNs[i]) - target) < Math.Abs(Math.Log10(SlowDownsPerNs[best]) - target)) best = i;
                return best;
            }
        }

        /// <summary>A slow-down in words: "1 ns = 0.01 s".</summary>
        public static string SlowDownText(double secondsPerNs) => "1 ns = " + (secondsPerNs >= 1 ? secondsPerNs.ToString("0.#") + " s" : secondsPerNs >= 1e-3 ? (secondsPerNs * 1000).ToString("0.#") + " ms" : (secondsPerNs * 1e6).ToString("0.#") + " µs");

        /// <summary>How long an event plays at speed 1, seconds: <see cref="Duration"/>, or in proportion to its clock's span.</summary>
        public static double DurationOf(Event e)
        {
            double span = e != null ? e.TimeMax - e.TimeMin : 0;
            if (SecondsPerMicrosecond > 0 && span > 0) return Math.Max(0.05, span / 1000.0 * SecondsPerMicrosecond);
            return Math.Max(0.05, Duration);
        }

        /// <summary>
        /// How many nanoseconds of an event's clock pass in a second of play, at the pace set (the slow-down and the speed,
        /// either way); with every event played in <see cref="Duration"/>, its span over that. A flash meant to last a moment
        /// of play (the vertex's light, a hit's flare) lasts that many nanoseconds for each second: the same moment at any
        /// pace. (Paced by activity, <see cref="Pace"/>, the clock goes faster or slower than this where little or much
        /// happens: near enough for a flash.)
        /// </summary>
        public static double NsPerSecondOf(Event e)
        {
            double span = e != null ? e.TimeMax - e.TimeMin : 0;
            return SecondsPerMicrosecond > 0 ? Math.Abs(Speed) * 1000.0 / SecondsPerMicrosecond
                : span > 0 ? Math.Abs(Speed) * span / Math.Max(Duration, 0.05) : 10.0;
        }

        /// <summary>Multiplies the rate; below zero the event runs backwards.</summary>
        public static double Speed = 1;

        /// <summary>
        /// How the clock paces an event, 0 to 1. At 0 it runs evenly in time: an event whose late
        /// neutrons reach the calorimeters microseconds after its tracks have flown out (a time frame
        /// from a file: 15 µs long, every track out within 200 ns) flashes and then shows stragglers.
        /// At 1 it runs by activity — advancing so that the event's points and hits appear at an even
        /// rate, slowly where much happens and quickly where nothing does — and the event is seen.
        /// Between, a blend. Scrubbing and the clock reading are in time whatever the pace.
        /// </summary>
        public static double Pace = 0; // by time: one nanosecond of the event is the same length of play wherever it falls (the slow-down is the one control)

        // The activity of the event shown: the times of its points and hits within the clock's run, sorted, with
        // the run's ends added, so that the f-th part of them has happened by Quantile(f). Kept for the run it
        // was worked out for: a time window held or let go changes it.
        private static Event pacedFor;
        private static double pacedMin, pacedMax;
        private static double[] activity;

        // The times of what is drawn of an event, told by each layer that draws it: what is not drawn
        // (a stage switched off, a filtered collection, the generator's thousands of synchrotron
        // photons) must not keep the clock busy while nothing is seen.
        private static readonly Dictionary<object, (Event For, double[] Times)> drawn = new Dictionary<object, (Event For, double[] Times)>();

        /// <summary>A layer tells the player the times of what it draws of an event (any order).</summary>
        public static void Drawn(object layer, Event e, IReadOnlyList<double> times)
        {
            if (layer == null) return;
            var copy = new double[times?.Count ?? 0];
            for (int i = 0; i < copy.Length; i++) copy[i] = times[i];
            drawn[layer] = (e, copy);
            pacedFor = null; // worked out again
        }

        /// <summary>A layer that no longer draws.</summary>
        public static void Forget(object layer)
        {
            if (layer != null && drawn.Remove(layer)) pacedFor = null;
        }

        // What is drawn of the event within its clock's run (past a time window held, or with the stragglers
        // after its end, it does not take the clock further: paced by it, a held clock reached its end with a
        // quarter of the play to go).
        private static double[] Activity(Event e)
        {
            double min = e.TimeMin, max = e.TimeMax;
            if (ReferenceEquals(e, pacedFor) && activity != null && min == pacedMin && max == pacedMax) return activity;
            var times = new List<double>(e.TrackPoints.Count + e.Hits.Count + 2) { min, max };
            void Within(IReadOnlyList<double> told)
            {
                foreach (double t in told)
                    if (t >= min && t <= max) times.Add(t);
            }
            bool wasTold = false;
            foreach (KeyValuePair<object, (Event For, double[] Times)> layer in drawn)
            {
                if (!ReferenceEquals(layer.Value.For, e)) continue;
                wasTold = true;
                Within(layer.Value.Times);
            }
            if (!wasTold)
            {
                // no layer has said what it draws (none on a detector): every point and hit
                for (int i = 0; i < e.TrackPoints.Count; i++)
                {
                    double t = e.TrackPoints.Time[i];
                    if (t >= min && t <= max) times.Add(t);
                }
                for (int i = 0; i < e.Hits.Count; i++)
                {
                    double t = e.Hits.Time[i];
                    if (t >= min && t <= max) times.Add(t);
                }
            }
            times.Sort();
            pacedFor = e;
            pacedMin = min;
            pacedMax = max;
            return activity = times.ToArray();
        }

        /// <summary>The clock's time, ns, when the event shown is a fraction <paramref name="progress"/> (0 to 1) of the way through, at the pace set.</summary>
        public static double ClockAt(Event e, double progress)
        {
            progress = Math.Min(1, Math.Max(0, progress));
            if (!(e.TimeMax > e.TimeMin)) return e.TimeMin + progress * (e.TimeMax - e.TimeMin);
            // The ends are the event's own times, not a rounding off them (-15 + (0.1 - -15) is not 0.1):
            // an event played through stops at its TimeMax, where its stragglers are drawn and from
            // where the next one gone to starts at its beginning.
            if (progress >= 1) return e.TimeMax;
            if (progress <= 0) return e.TimeMin;
            double linear = e.TimeMin + progress * (e.TimeMax - e.TimeMin);
            double w = Math.Min(1, Math.Max(0, Pace));
            if (w <= 0) return linear;
            double[] a = Activity(e);
            double place = progress * (a.Length - 1);
            int k = Math.Min(a.Length - 2, (int)place);
            double byActivity = a[k] + (a[k + 1] - a[k]) * (place - k);
            // within the clock's run: items outside it (stragglers, a time window) do not take it further
            return Math.Min(e.TimeMax, Math.Max(e.TimeMin, (1 - w) * linear + w * byActivity));
        }

        /// <summary>How far through the event shown a time is, 0 to 1, at the pace set: the inverse of <see cref="ClockAt"/>.</summary>
        public static double ProgressAt(Event e, double timeNs)
        {
            if (!(e.TimeMax > e.TimeMin)) return 0;
            if (timeNs <= e.TimeMin) return 0;
            if (timeNs >= e.TimeMax) return 1;
            // ClockAt does not decrease with progress: bisection.
            double low = 0, high = 1;
            for (int i = 0; i < 40; i++)
            {
                double mid = 0.5 * (low + high);
                if (ClockAt(e, mid) < timeNs) low = mid;
                else high = mid;
            }
            return 0.5 * (low + high);
        }

        /// <summary>
        /// Going to another event by hand (before, after, picked from the list) keeps the time the
        /// clock was at, counted from the event's beginning, so that two events are compared at the
        /// same moment. Off: each starts at its beginning. Playing one after another always starts
        /// each at its beginning, and so does going to another once the one shown has played through
        /// to its end (it plays on from there).
        /// </summary>
        public static bool KeepTime = true;

        /// <summary>
        /// Starts keeping what the queue publishes. Called by whoever sets events up (the editor's
        /// tools, the play director); calling it again does nothing.
        /// </summary>
        public static void Listen()
        {
            if (listening) return;
            listening = true;
            EventQueue.Published += OnPublished;
        }

        private static void OnPublished(Event published)
        {
            if (showing) return; // one of ours, shown again
            // Another event shown (fired, a run's result): it has not played through, and a hold at its end is its own,
            // whole, whatever was left of one when it came (as Show does for the events gone to).
            playedThrough = false;
            holdLeft = -1;
            if (published == null || published.IsEmpty)
            {
                Index = -1;
                Playing = false;
                return;
            }
            Keep(published);
            Index = events.Count - 1;
        }

        private static void Keep(Event one)
        {
            events.Add(one);
            if (Capacity > 0 && events.Count > Capacity)
            {
                int excess = events.Count - Capacity;
                events.RemoveRange(0, excess);
                Index = Math.Max(-1, Index - excess);
            }
            Version++;
        }

        /// <summary>Adds an event to the list without showing it.</summary>
        public static void Add(Event one)
        {
            if (one == null || one.IsEmpty) return;
            Keep(one);
        }

        /// <summary>
        /// Puts another event in the place of a kept one (the same event simulated, say): the list
        /// keeps its length and order, and if it was the one shown, the new one is shown in its place.
        /// False if the old one is no longer kept.
        /// </summary>
        public static bool Replace(Event old, Event with)
        {
            if (old == null || with == null || with.IsEmpty) return false;
            int at = events.IndexOf(old);
            if (at < 0) return false;
            events[at] = with;
            Version++;
            if (at == Index) Show(at, true);
            return true;
        }

        /// <summary>
        /// Puts an event right after a kept one (the same event simulated again, beside the
        /// simulation it already had, to compare the two). At the end if the other is no longer kept.
        /// </summary>
        public static void InsertAfter(Event after, Event one)
        {
            if (one == null || one.IsEmpty) return;
            int at = after != null ? events.IndexOf(after) : -1;
            if (at < 0) { Keep(one); return; }
            events.Insert(at + 1, one);
            if (Index > at) Index++;
            Version++;
        }

        /// <summary>
        /// Shows one of the kept events, gone to by hand (picked, before, after): at the same time into it as the one
        /// shown was, with <see cref="KeepTime"/>; else from its beginning. Once the event shown has played through
        /// to its end, the one gone to starts at its beginning and plays on: the end of an event played is no moment
        /// to compare another at.
        /// </summary>
        public static bool Show(int index)
        {
            Event shown = EventQueue.Current;
            bool playOn = playedThrough && !AtEnd && !shown.IsEmpty && EventQueue.Clock >= shown.TimeMax;
            if (!Show(index, KeepTime && !playOn)) return false;
            if (playOn) Play();
            return true;
        }

        // The event shown played through to its end and stopped there (not sent there by hand, nor by End): the
        // next one gone to by hand starts at its beginning, playing. Let go of as the clock is moved or another
        // event is shown.
        private static bool playedThrough;

        /// <summary>Whether the event shown has played through to its end and stopped there (see <see cref="Show(int)"/>): kept with the session.</summary>
        public static bool PlayedThrough => playedThrough;

        /// <summary>
        /// Gives <see cref="PlayedThrough"/> back as it was kept (a script reload, the tests), once the events and the
        /// clock are back: the event shown stood whole at its end, played through, and stands there again. Giving the
        /// clock back alone would make that end a time sought by hand, kept for the next event gone to.
        /// </summary>
        public static void RestorePlayedThrough(bool value)
        {
            playedThrough = false;
            Event shown = EventQueue.Current;
            if (!value || shown.IsEmpty || Index < 0) return;
            EventQueue.SetClock(shown.TimeMax);
            playedThrough = true;
        }

        /// <summary>Shows one of the kept events, at the time the one shown was at (<paramref name="keepTime"/>) or from its beginning.</summary>
        public static bool Show(int index, bool keepTime)
        {
            if (index < 0 || index >= events.Count) return false;
            playedThrough = false;
            holdLeft = -1; // a hold at the end is the event's own: the next one held at its end waits the whole hold
            Event was = EventQueue.Current;
            double into = keepTime && !was.IsEmpty ? EventQueue.Clock - was.TimeMin : double.NaN;
            ShowFromStart(index);
            if (AtEnd)
            {
                // after End, every event gone to is shown whole, until the clock is moved again
                Playing = false;
                EventQueue.SetClock(EventQueue.Current.TimeMax);
            }
            else if (!double.IsNaN(into))
            {
                Event now = EventQueue.Current;
                EventQueue.SetClock(Math.Min(Math.Max(now.TimeMin + into, now.TimeMin), now.TimeMax));
            }
            return true;
        }

        // Pushes a kept event, or with the frame overlay on the overlay of its frame (FrameOverlay.For): that of the frame
        // shown already is not pushed again (its clock goes on), the cursors only drawn again.
        private static bool ShowFromStart(int index)
        {
            if (index < 0 || index >= events.Count) return false;
            Event shown = FrameOverlay.On ? FrameOverlay.For(events[index])?.Merged ?? events[index] : events[index];
            Index = index;
            if (ReferenceEquals(shown, EventQueue.Current) && !shown.IsEmpty && FrameOverlay.IsOverlay(shown))
            {
                EventQueue.NotifyStyleChanged();
                return true;
            }
            showing = true;
            try
            {
                EventQueue.Push(shown);
            }
            finally
            {
                showing = false;
            }
            return true;
        }

        /// <summary>
        /// Shows the event shown again (<see cref="Show(int, bool)"/>, at the same time): what it is shown as changed (the frame
        /// overlay switched, its candidates left out or kept).
        /// </summary>
        public static void ShowAgain()
        {
            if (Index >= 0) Show(Index, true);
        }

        // A candidate left out (FrameOverlay.Hidden): stepping, shuffling and the counter go past it.
        private static bool Skipped(int i) => FrameOverlay.Hidden(events[i]);

        // With the frame overlay on, another candidate of the frame shown: one stop with it.
        private static bool SameStop(int i) => FrameOverlay.On && Index >= 0 && Index < events.Count && i != Index && FrameOverlay.SameFrame(events[Index], events[i]);

        // With the frame overlay on, the first candidate of an event's frame not left out, among those next to it in the list,
        // where the player stops for the frame; the event itself otherwise.
        private static int FrameStart(int i)
        {
            if (!FrameOverlay.On) return i;
            int first = i;
            for (int j = i - 1; j >= 0 && FrameOverlay.SameFrame(events[i], events[j]); j--)
                if (!Skipped(j)) first = j;
            return first;
        }

        /// <summary>
        /// The next event; from the last, round to the first. False only with no other event to go to. Candidates left out
        /// (<see cref="FrameOverlay.Hidden"/>) are gone past; with the frame overlay on (<see cref="FrameOverlay.On"/>), it is the next frame.
        /// </summary>
        public static bool Next()
        {
            int next = Beside(+1);
            return next >= 0 && Show(next);
        }

        /// <summary>
        /// Whether two events are of one list: stepping from an event goes only to those of its list (what was
        /// read from a file and what a gun fired are kept together and never played one after the other).
        /// Null: every event is of the one list.
        /// </summary>
        public static Func<Event, Event, bool> SameList;

        private static bool With(int index, int other) =>
            SameList == null || index < 0 || index >= events.Count || SameList(events[index], events[other]);

        /// <summary>
        /// The word for the list an event is of ("read", "fired"), said after its counter so that every
        /// counter tells which list it counts. Null: the lists are not named (a build).
        /// </summary>
        public static Func<Event, string> ListWord;

        /// <summary>
        /// Which event is shown, of how many of its list, in the words every counter uses: "3 of 8 fired",
        /// "3 of 8" where the lists are not named, "none of 8" with none shown, "none" with none kept.
        /// </summary>
        public static string Counter
        {
            get
            {
                if (events.Count == 0) return "none";
                if (Index < 0 || Index >= events.Count) return $"none of {events.Count}";
                (int at, int of) = InItsList;
                string word = ListWord?.Invoke(events[Index]);
                return $"{at + 1} of {of}" + (string.IsNullOrEmpty(word) ? string.Empty : " " + word);
            }
        }

        /// <summary>
        /// Which of its list the event shown is, counted from 0, and how many that list holds: candidates left out
        /// (<see cref="FrameOverlay.Hidden"/>) not counted; with the frame overlay on, each frame once.
        /// </summary>
        public static (int At, int Of) InItsList
        {
            get
            {
                int at = -1, of = 0;
                bool shownIn = Index >= 0 && Index < events.Count;
                for (int i = 0; i < events.Count; i++)
                {
                    if (!With(Index, i) || Skipped(i) || FrameStart(i) != i) continue;
                    if (at < 0 && shownIn && (i == Index || (FrameOverlay.On && FrameOverlay.SameFrame(events[Index], events[i])))) at = of;
                    of++;
                }
                return (at, of);
            }
        }

        // The event one step on (or back) in the list of the one shown, round its ends; -1 with no other to go to.
        // Candidates left out are gone past; with the frame overlay on, the candidates of the frame shown too, and the event
        // found is its frame's first (FrameStart): back, too, the frame before is shown from its first candidate.
        private static int Beside(int step)
        {
            int n = events.Count;
            if (n == 0) return -1;
            if (Index < 0)
            {
                for (int k = 0; k < n; k++)
                {
                    int i = step > 0 ? k : n - 1 - k;
                    if (!Skipped(i)) return FrameStart(i);
                }
                return -1;
            }
            for (int k = 1; k < n; k++)
            {
                int i = ((Index + step * k) % n + n) % n;
                if (!With(Index, i) || Skipped(i) || SameStop(i)) continue;
                return FrameStart(i);
            }
            return -1;
        }

        /// <summary>In turn, but in a random order: each next event drawn at random (never the one just shown) among those <see cref="ShuffleAmong"/> lets through.</summary>
        public static bool Shuffle;
        /// <summary>Which events a shuffle draws from; null: all.</summary>
        public static Func<Event, bool> ShuffleAmong;

        /// <summary>The grace time to begin with, seconds: a few seconds to see the event whole at its end.</summary>
        public const double DefaultHoldSeconds = 3;

        /// <summary>The grace times offered, seconds; 0: none, the next begins at once.</summary>
        public static readonly double[] HoldChoices = { 0, 1, 3, 5, 10 };

        private static double holdSeconds = DefaultHoldSeconds;

        /// <summary>
        /// A grace time, in seconds of real time: how long an event that has played to its end stays there, whole —
        /// the knob at the end of the bar, the clock at the event's end — before the next one begins (in turn) or the
        /// same one begins again (<see cref="Loop"/>). 0: at once. (Stop holds the event at its end for good.) Set, it
        /// is what happens at the end that is chosen: a mode that drives the player stands down (<see cref="TakenOver"/>).
        /// </summary>
        public static double HoldSeconds
        {
            get => holdSeconds;
            set
            {
                double seconds = double.IsNaN(value) ? 0 : Math.Max(0, value);
                if (seconds == holdSeconds) return;
                TakenOver?.Invoke();
                holdSeconds = seconds;
            }
        }

        /// <summary>Which of <see cref="HoldChoices"/> is nearest the grace time in use.</summary>
        public static int HoldChoiceIndex
        {
            get
            {
                int best = 0;
                for (int i = 1; i < HoldChoices.Length; i++)
                    if (Math.Abs(HoldChoices[i] - holdSeconds) < Math.Abs(HoldChoices[best] - holdSeconds)) best = i;
                return best;
            }
        }

        /// <summary>A grace time in words, short enough for a button: "None", "1 s", "3 s".</summary>
        public static string HoldText(double seconds) => seconds <= 0 ? "None" : seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s";

        /// <summary>What the grace time is, for a tooltip beside the end choice.</summary>
        public const string HoldTip = "How long the event stays whole at its end before it begins again (Loop) or the next one begins (Next): a grace time to see it whole. None: at once.";

        // What is left of the grace time at the end of the event shown, seconds; -1 while it is not held there.
        private static double holdLeft = -1;
        private static readonly Random shuffleRandom = new Random();

        // In turn (the next at the end, not Loop), with another event of the list of the one shown to go on to.
        private static bool GoesOn => !Loop && Continuous && events.Count > 1 && Beside(+1) >= 0;

        // In turn: the next event from its beginning, after the last the first — or, shuffling, any other at random.
        // Running backwards, from its end: where it begins as it is played.
        private static bool NextRound()
        {
            if (events.Count == 0) return false;
            int next = Beside(+1);
            if (Shuffle)
            {
                // (never a candidate left out, nor, the frame overlay on, another of the frame shown: each frame by its first)
                bool Drawable(int i) => i != Index && With(Index, i) && !Skipped(i) && !SameStop(i) && FrameStart(i) == i;
                var among = new List<int>();
                for (int i = 0; i < events.Count; i++)
                    if (Drawable(i) && (ShuffleAmong == null || ShuffleAmong(events[i]))) among.Add(i);
                if (among.Count == 0) for (int i = 0; i < events.Count; i++) if (Drawable(i)) among.Add(i);
                if (among.Count == 0) return false;
                next = among[shuffleRandom.Next(among.Count)];
            }
            if (next < 0 || !Show(next, false)) return false;
            // (shown at its beginning, the clock at its TimeMin: played backwards from there, it was at its end already,
            // held there for the grace time and never played)
            if (Speed < 0) SetProgress(EventQueue.Current, 1);
            return true;
        }

        /// <summary>The event before; from the first, round to the last. False only with no other event to go to.</summary>
        public static bool Previous()
        {
            int previous = Beside(-1);
            return previous >= 0 && Show(previous);
        }

        /// <summary>Forgets one event. If it was the one shown, its neighbour is shown instead.</summary>
        public static void Remove(int index)
        {
            if (index < 0 || index >= events.Count) return;
            events.RemoveAt(index);
            Version++;
            if (index != Index && FrameOverlay.IsOverlay(EventQueue.Current))
            {
                // a frame overlay shown is made of the events kept: made again without the one forgotten
                if (index < Index) Index--;
                Show(Index, KeepTime);
            }
            else if (index < Index) Index--;
            else if (index == Index)
            {
                if (events.Count == 0)
                {
                    Index = -1;
                    Playing = false;
                    EventQueue.Clear();
                }
                else Show(Math.Min(index, events.Count - 1), KeepTime);
            }
        }

        /// <summary>
        /// Forgets several events at once. The one shown stays shown if it is not among them; else the
        /// one that takes its place in the list is.
        /// </summary>
        public static void Remove(ICollection<Event> those)
        {
            if (those == null || those.Count == 0) return;
            Event shown = Index >= 0 && Index < events.Count ? events[Index] : null;
            int before = 0;
            for (int i = 0; i < Index && i < events.Count; i++)
                if (those.Contains(events[i])) before++;
            int at = Index - before;
            if (events.RemoveAll(those.Contains) == 0) return;
            Version++;
            if (events.Count == 0)
            {
                Index = -1;
                Playing = false;
                EventQueue.Clear();
            }
            else if (shown != null && !those.Contains(shown))
            {
                Index = events.IndexOf(shown);
                // a frame overlay shown is made of the events kept: made again without those forgotten
                if (FrameOverlay.IsOverlay(EventQueue.Current)) Show(Index, KeepTime);
            }
            else Show(Math.Min(Math.Max(at, 0), events.Count - 1), KeepTime);
        }

        /// <summary>Forgets every event and shows nothing.</summary>
        public static void Clear()
        {
            events.Clear();
            Version++;
            Index = -1;
            Playing = false;
            playedThrough = false;
            holdLeft = -1;
            EventQueue.Clear();
        }

        /// <summary>Replaces the list (what a saved session hands back), showing one of them.</summary>
        public static void Restore(IReadOnlyList<Event> kept, int index)
        {
            events.Clear();
            foreach (Event one in kept)
                if (one != null && !one.IsEmpty) events.Add(one);
            Version++;
            Index = -1;
            if (events.Count > 0) Show(Math.Min(Math.Max(index, 0), events.Count - 1), false);
        }

        /// <summary>
        /// Plays the event shown from where its clock is; from its beginning if it stands at its end (running backwards,
        /// from its end if it stands at its beginning). Played in turn, an event that played through and stands whole at
        /// its end (paused in the grace time, say) is not played again: the next one begins, from its beginning, as the
        /// run would have gone on.
        /// </summary>
        public static void Play()
        {
            AtEnd = false;
            Event current = EventQueue.Current;
            bool goOn = playedThrough && !current.IsEmpty && EventQueue.Clock >= current.TimeMax && GoesOn;
            playedThrough = false;
            holdLeft = -1;
            if (goOn && NextRound())
            {
                Playing = true;
                return;
            }
            if (current.TimeMax <= current.TimeMin) return;
            // At the end already: from the beginning (or, running backwards, from the end).
            if (Speed >= 0 && EventQueue.Clock >= current.TimeMax) EventQueue.SetClock(current.TimeMin);
            if (Speed < 0 && EventQueue.Clock <= current.TimeMin) EventQueue.SetClock(current.TimeMax);
            Playing = true;
        }

        public static void Pause()
        {
            TakenOver?.Invoke();
            Playing = false;
        }

        /// <summary>
        /// Someone took the player in hand — paused it, sent it to the end, chose what happens at the
        /// end — before it happens. A mode that drives the player by itself (the editor's attract mode)
        /// stands down here, so that what was asked is what is done.
        /// </summary>
        public static event Action TakenOver;

        /// <summary>Puts the clock at a time of the event shown, ns.</summary>
        public static void Seek(double timeNs)
        {
            AtEnd = false;
            playedThrough = false;
            holdLeft = -1;
            Event current = EventQueue.Current;
            EventQueue.SetClock(Math.Min(Math.Max(timeNs, current.TimeMin), current.TimeMax));
        }

        /// <summary>Puts the clock a fraction (0 to 1) of the way through the event shown, at the pace set.</summary>
        public static void SeekProgress(double progress)
        {
            AtEnd = false;
            playedThrough = false;
            holdLeft = -1;
            SetProgress(EventQueue.Current, progress);
        }

        /// <summary>Moves the clock by a fraction of the event shown (at the pace set), forwards or back, and pauses: a step, as a film is stepped a frame.</summary>
        public static void Step(double fraction)
        {
            Playing = false;
            SeekProgress(Progress + fraction);
        }

        /// <summary>Back to the beginning of the event shown; playing or paused as it was.</summary>
        public static void Restart()
        {
            AtEnd = false;
            playedThrough = false;
            holdLeft = -1;
            EventQueue.SetClock(EventQueue.Current.TimeMin);
        }

        /// <summary>
        /// To the end of the event shown, paused: every track drawn whole and every hit shown, and
        /// the player still the player (play goes on from there, or from the beginning with loop).
        /// </summary>
        public static void End()
        {
            TakenOver?.Invoke();
            Playing = false;
            playedThrough = false;
            holdLeft = -1;
            AtEnd = true;
            EventQueue.SetClock(EventQueue.Current.TimeMax);
        }

        /// <summary>
        /// True from <see cref="End"/> until the clock is moved again (play, a step, a scrub, back
        /// to the beginning): meanwhile every event gone to — before, after, picked from the list —
        /// is shown at its end, whole, as the one End was pressed on.
        /// </summary>
        public static bool AtEnd { get; private set; }

        /// <summary>The speeds a player offers, as multiples of the normal one; the negative ones run the event backwards.</summary>
        public static readonly double[] Speeds = { -1, -0.25, 0.05, 0.1, 0.25, 0.5, 1, 2, 4 };

        // How far through the event the player itself last put the clock: kept, because where many
        // items share one time the clock stands still over a stretch of progress, and working the
        // progress out again from the clock would put it back at the stretch's start every frame (an
        // event of 4 points all at 718.9 ns never got past them). Worked out afresh only when
        // something else moved the clock (a scrub, another event).
        private static double keptProgress = double.NaN, keptClock = double.NaN;
        private static Event keptFor;

        private static void SetProgress(Event e, double progress)
        {
            keptProgress = Math.Min(1, Math.Max(0, progress));
            keptFor = e;
            EventQueue.SetClock(ClockAt(e, keptProgress));
            keptClock = EventQueue.Clock;
        }

        /// <summary>How far through the event shown the clock is, 0 to 1, at the pace set (even along the clock's slider).</summary>
        public static double Progress
        {
            get
            {
                Event e = EventQueue.Current;
                if (ReferenceEquals(e, keptFor) && EventQueue.Clock == keptClock && !double.IsNaN(keptProgress)) return keptProgress;
                return ProgressAt(e, EventQueue.Clock);
            }
        }

        /// <summary>
        /// Moves animation time on by some real time, in seconds, if playing. True if anything
        /// changed, so that the caller knows to draw.
        /// </summary>
        public static bool Advance(double seconds)
        {
            if (!Playing || seconds <= 0) return false;
            Event current = EventQueue.Current;
            double span = current.TimeMax - current.TimeMin;
            bool goesOn = GoesOn; // in turn, with another event of its list to go on to
            if (span <= 0)
            {
                // Nothing to play in this one: shown whole for the grace time, then on to the next if events follow one another.
                if (goesOn && Held(seconds))
                {
                    playedThrough = true;
                    return true;
                }
                if (goesOn && NextRound()) return true;
                Playing = false;
                playedThrough = true;
                return true;
            }
            // Evenly through the event at the pace set: a whole event in DurationOf seconds at speed 1.
            double progress = Progress + seconds / DurationOf(current) * Speed;
            if (Speed > 0) progress = SkipFrom(current, progress); // forwards, nothing waited through
            // Paced by items outside the clock's run (stragglers, or past a time window), the clock reaches the
            // event's end before play does, and the event stands whole there: it has played through then, not
            // seconds later (the hold, the next event, Next by hand from its beginning start there).
            if (Speed > 0 && progress < 1 && ClockAt(current, progress) >= current.TimeMax) progress = 1;
            if (Speed < 0 && progress > 0 && ClockAt(current, progress) <= current.TimeMin) progress = 0;
            if (progress >= 1 || progress <= 0)
            {
                bool forwards = Speed >= 0;
                if ((forwards && progress >= 1) || (!forwards && progress <= 0))
                {
                    // Going on to the next, or round again: the event stays whole at its end for the grace time first,
                    // the knob at the end of the bar, the clock at the event's end (never on from the middle of the bar).
                    if ((goesOn || Loop) && Held(seconds))
                    {
                        SetProgress(current, forwards ? 1 : 0);
                        playedThrough = forwards; // held whole at its end: gone from by hand, the next starts at its beginning
                        return true;
                    }
                    if (goesOn && NextRound()) return true; // in turn, each from its beginning
                    if (Loop)
                    {
                        progress = forwards ? 0 : 1; // the same event again
                        playedThrough = false; // (held at its end meanwhile: playing again, no longer there)
                    }
                    else
                    {
                        progress = forwards ? 1 : 0;
                        Playing = false;
                        playedThrough = forwards; // the next event gone to starts at its beginning, playing
                    }
                }
            }
            else
            {
                // Playing within the event: neither held at its end nor played through. A hold at its end begins afresh,
                // whatever was left of one when the clock was moved (another time window, another collision).
                holdLeft = -1;
                playedThrough = false;
            }
            SetProgress(current, progress);
            return true;
        }

        // Whether the event shown is still held at its end, seconds having passed: the grace time begins with the frame
        // that reached the end (whose seconds went to playing) and runs over the frames after it; once over, let go of.
        private static bool Held(double seconds)
        {
            if (HoldSeconds <= 0)
            {
                holdLeft = -1;
                return false;
            }
            if (holdLeft < 0) holdLeft = HoldSeconds;
            else holdLeft = Math.Min(holdLeft, HoldSeconds) - seconds; // (a shorter one chosen meanwhile: at most that)
            if (holdLeft > 1e-9) return true;
            holdLeft = -1;
            return false;
        }

        /// <summary>One line about an event: where it came from and what is in it.</summary>
        public static string Describe(Event one)
        {
            if (one == null || one.IsEmpty) return "nothing";
            EventHeader header = one.Header;
            string source = string.IsNullOrEmpty(header.Source) ? "event" : header.Source;
            string what = one.Particles.Count + (one.Particles.Count == 1 ? " particle" : " particles");
            if (one.Hits.Count > 0) what += ", " + one.Hits.Count + " hits";
            int repeats = ExactRepeats.Of(one);
            if (repeats > 0) what += " (" + ExactRepeats.Said(repeats) + ")";
            if (one.Tracks.Count > 0) what += ", " + one.Tracks.Count + " tracks";
            return $"{source} #{header.Entry}: {what}";
        }
    }
}
