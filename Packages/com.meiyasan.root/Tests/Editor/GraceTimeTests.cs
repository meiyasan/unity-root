using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Player;
using PlayerPrefs = UnityEngine.PlayerPrefs;

namespace RootView.Tests
{
    /// <summary>
    /// The end of an event played. In turn, and looping, it stays whole at its end for a grace time before the next
    /// begins (or itself again): the knob at the end of the bar, the clock at the event's end, never on from the middle
    /// of the bar; with none, at once. Each event's hold is its own and whole (one shown from outside meanwhile waits
    /// all of it); paused in it, Play goes on with the run; running backwards, each event is played from its end. Quiet
    /// stretches are not waited through, nor a long tail of stragglers (a 15 µs frame's late hits); a short tail is
    /// played. The grace time is the user's: a test starts with none and gives it back, and in play it is kept for
    /// next time.
    /// </summary>
    public sealed class GraceTimeTests
    {
        // Seconds of one frame of play.
        private const double Frame = 0.05;

        // Hits of no particle at the given times, ns, a centimetre apart.
        private static Event Hits(IEnumerable<double> times)
        {
            var b = new EventBuilder();
            int k = 0;
            foreach (double t in times) b.Add(new Hit { Stage = Stage.Simulation, Position = new Vec3(k++, 0, 0), Time = t, Particle = -1 });
            return b.Build();
        }

        // n times evenly from one to another, both included.
        private static List<double> Even(int n, double from, double to)
        {
            var times = new List<double>(n);
            for (int i = 0; i < n; i++) times.Add(from + (to - from) * i / (n - 1));
            return times;
        }

        // The tests themselves, each on the player as a session leaves it (KeptSession: no events, no grace time, each
        // event from its beginning, evenly through time, at the default slow-down: 1 ns = 0.1 s).

        [Test]
        public void InTurnAnEventStaysWholeAtItsEndForTheGraceTimeThenTheNextBeginsAtItsBeginning()
        {
            using (new KeptSession()) HeldInTurn();
        }

        [Test]
        public void WithNoGraceTimeTheNextBeginsAtOnce()
        {
            using (new KeptSession()) NotHeld();
        }

        [Test]
        public void LoopingTheEventStaysWholeAtItsEndBeforeItBeginsAgain()
        {
            using (new KeptSession()) HeldLooping();
        }

        [Test]
        public void AShortTailIsPlayedAndALongOneShownAtOnceAtTheEnd()
        {
            using (new KeptSession())
            {
                ShortTailPlayed();
                LongTailSkipped();
            }
        }

        [Test]
        public void AnEventShownDuringAHoldIsHeldAtItsOwnEndTheWholeGraceTime()
        {
            using (new KeptSession()) HeldAfresh();
        }

        [Test]
        public void PausedInTheGraceTimeThenPlayedTheRunGoesOn()
        {
            using (new KeptSession()) PausedInTheHold();
        }

        [Test]
        public void RunningBackwardsInTurnEachEventIsPlayedFromItsEnd()
        {
            using (new KeptSession()) BackwardsInTurn();
        }

        // In turn, at the default grace time: an event whose drawn activity ends at 10 ns of its 60 reaches its end by
        // playing (a straggler's quiet stretch skipped), stays there whole for 3 s of play, then the next begins.
        private static void HeldInTurn()
        {
            EventPlayer.HoldSeconds = EventPlayer.DefaultHoldSeconds;
            Assert.AreEqual(3, EventPlayer.HoldSeconds, "a few seconds, to begin with");
            EventPlayer.SkipQuiet = true;
            List<double> drawn = Even(200, 0, 10);
            var times = new List<double>(drawn) { 60 };
            Event first = Hits(times), second = Hits(times);
            EventPlayer.Add(first);
            EventPlayer.Add(second);
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Next;
            var layer = new object();
            EventPlayer.Drawn(layer, first, drawn); // what a layer draws of it ends at 10 ns
            try
            {
                EventPlayer.Play();
                double t = 0, reached = -1;
                while (t < 30)
                {
                    double before = EventPlayer.Progress;
                    EventPlayer.Advance(Frame);
                    t += Frame;
                    if (EventPlayer.Index != 0)
                    {
                        Assert.AreEqual(1, before, 1e-12, "on to the next from the end of the bar, never from its middle");
                        break;
                    }
                    if (reached < 0 && EventPlayer.Progress >= 1) reached = t;
                    if (reached < 0) continue;
                    Assert.AreEqual(1, EventPlayer.Progress, 1e-12, "held: the knob at the end of the bar");
                    Assert.AreEqual(first.TimeMax, EventQueue.Clock, 1e-9, "held: the clock at the event's end");
                    Assert.IsTrue(EventPlayer.Playing, "held, still playing");
                }
                Assert.That(reached, Is.GreaterThan(0).And.LessThan(2), "the end reached by playing");
                Assert.AreEqual(1, EventPlayer.Index, "then the next");
                Assert.AreEqual(EventPlayer.DefaultHoldSeconds, t - reached, Frame / 2, "after the grace time");
                Assert.AreEqual(second.TimeMin, EventQueue.Clock, 1e-9, "from its beginning");
                Assert.IsTrue(EventPlayer.Playing);
            }
            finally
            {
                EventPlayer.Forget(layer);
            }
        }

        // No grace time: the frame that reaches the end goes on to the next.
        private static void NotHeld()
        {
            EventPlayer.HoldSeconds = 0;
            EventPlayer.SkipQuiet = true;
            var times = new List<double>(Even(200, 0, 10)) { 60 };
            Event first = Hits(times), second = Hits(times);
            EventPlayer.Add(first);
            EventPlayer.Add(second);
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Next;
            EventPlayer.Play();
            double t = 0;
            while (t < 30 && EventPlayer.Index == 0)
            {
                EventPlayer.Advance(Frame);
                t += Frame;
                if (EventPlayer.Index == 0) Assert.That(EventPlayer.Progress, Is.LessThan(1), "never held at its end");
            }
            Assert.AreEqual(1, EventPlayer.Index, "the next at once");
            Assert.AreEqual(second.TimeMin, EventQueue.Clock, 1e-9);
            Assert.IsTrue(EventPlayer.Playing);
        }

        // Looping with a grace time of 1 s: the event whole at its end for 1 s, then itself again from its beginning.
        private static void HeldLooping()
        {
            EventPlayer.HoldSeconds = 1;
            Event one = Hits(Even(50, 0, 10)), other = Hits(Even(50, 0, 10));
            EventPlayer.Add(one);
            EventPlayer.Add(other);
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Loop;
            EventPlayer.Play();
            double t = 0, reached = -1, again = -1;
            while (t < 10)
            {
                EventPlayer.Advance(Frame);
                t += Frame;
                if (reached < 0 && EventPlayer.Progress >= 1) reached = t;
                if (reached >= 0 && EventPlayer.Progress < 1)
                {
                    again = t;
                    break;
                }
            }
            Assert.That(reached, Is.GreaterThan(0), "the end reached");
            Assert.AreEqual(1, again - reached, Frame / 2, "held for the grace time");
            Assert.AreEqual(0, EventPlayer.Index, "the same event");
            Assert.AreEqual(one.TimeMin, EventQueue.Clock, 1e-9, "again from its beginning");
            Assert.IsTrue(EventPlayer.Playing);
        }

        // 200 hits within 10 ns and three stragglers at 15, 20 and 25 ns: what is left after the tail takes about 1.5 s of
        // play at 1 ns = 0.1 s, within the tail's seconds: played, the clock going through the stragglers' times.
        private static void ShortTailPlayed()
        {
            EventPlayer.SkipQuiet = true;
            var times = new List<double>(Even(200, 0, 10)) { 15, 20, 25 };
            Event e = Hits(times);
            EventPlayer.Add(e);
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Stop;
            Assert.That(EventPlayer.TailSeconds, Is.GreaterThan(1.5).And.LessThan(5), "a few seconds, named");
            EventPlayer.Restart();
            EventPlayer.Play();
            double t = 0;
            bool through = false;
            while (EventPlayer.Playing && t < 30)
            {
                EventPlayer.Advance(Frame);
                t += Frame;
                through |= EventQueue.Clock > 15 && EventQueue.Clock < 25;
            }
            Assert.IsTrue(through, "the clock went through the stragglers' times: the tail played");
            Assert.AreEqual(e.TimeMax, EventQueue.Clock, 1e-9, "to the end");
            Assert.AreEqual(EventPlayer.PlayedSecondsOf(e), t, 0.1, "as long as the window says it takes");
            EventPlayer.Clear();
        }

        // A 15 µs frame of a file: 3,000 hits within its first 2 µs, then 30 late ones to 15 µs (1 ns = 1 ms, 15 s in all):
        // what is left after the tail would take far more than the tail's seconds, so the clock goes from the action
        // straight to the end, where the stragglers are shown at once.
        private static void LongTailSkipped()
        {
            EventPlayer.SkipQuiet = true;
            List<double> times = Even(3000, 0, 2000);
            times.AddRange(Even(30, 2500, 15000));
            Event e = Hits(times);
            Assert.AreEqual(15000, e.TimeMax, 1e-9, "the frame's run reaches its last straggler");
            EventPlayer.Add(e);
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Stop;
            EventPlayer.SecondsPerNanosecond = 0.001;
            EventPlayer.Restart();
            EventPlayer.Play();
            double t = 0, from = 0;
            while (EventPlayer.Playing && t < 60)
            {
                from = EventQueue.Clock;
                EventPlayer.Advance(Frame);
                t += Frame;
            }
            Assert.AreEqual(e.TimeMax, EventQueue.Clock, 1e-9, "at the end");
            Assert.That(from, Is.LessThanOrEqualTo(2000 + 1e-6), "gone there from the action, the late stragglers not waited for");
            Assert.That(t, Is.LessThan(2.2), "in the action's 2 s, not the frame's 15");
            EventPlayer.Clear();
        }

        // Plays the event shown until it stands at its end (its beginning, backwards): seconds of play it took.
        private static double ToItsEnd()
        {
            double t = 0;
            while (t < 30 && (EventPlayer.Speed >= 0 ? EventPlayer.Progress < 1 : EventPlayer.Progress > 0))
            {
                EventPlayer.Advance(Frame);
                t += Frame;
            }
            return t;
        }

        // In turn, at the default grace time: 1 s into the first event's hold, another is shown from outside (fired, a
        // run's result). It plays from its beginning and stands whole at its own end the whole 3 s, not what was left
        // of the first's.
        private static void HeldAfresh()
        {
            EventPlayer.Listen();
            EventPlayer.HoldSeconds = EventPlayer.DefaultHoldSeconds;
            List<double> times = Even(50, 0, 10);
            EventPlayer.Add(Hits(times));
            EventPlayer.Add(Hits(times));
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Next;
            EventPlayer.Play();
            ToItsEnd();
            for (int i = 0; i < 20; i++) EventPlayer.Advance(Frame); // 1 s of its hold
            Assert.AreEqual(0, EventPlayer.Index, "the first still held at its end");
            Assert.AreEqual(1, EventPlayer.Progress, 1e-12);

            Event fired = Hits(times);
            EventQueue.Push(fired);
            Assert.AreSame(fired, EventQueue.Current);
            int its = EventPlayer.Index;
            Assert.AreEqual(fired.TimeMin, EventQueue.Clock, 1e-9, "shown from its beginning");
            Assert.IsFalse(EventPlayer.PlayedThrough, "it has not played through");
            Assert.IsTrue(EventPlayer.Playing, "playing on");
            double t = ToItsEnd(), reached = t;
            Assert.AreEqual(its, EventPlayer.Index);
            Assert.That(reached, Is.GreaterThan(0.5), "its end reached by playing");
            while (t < 30 && EventPlayer.Index == its)
            {
                EventPlayer.Advance(Frame);
                t += Frame;
                if (EventPlayer.Index == its) Assert.AreEqual(1, EventPlayer.Progress, 1e-12, "held whole at its end");
            }
            Assert.AreNotEqual(its, EventPlayer.Index, "then the next");
            Assert.AreEqual(EventPlayer.DefaultHoldSeconds, t - reached, Frame / 2, "after the whole grace time");
        }

        // In turn, paused while an event stands whole at its end in the grace time, then played: the run goes on, the
        // next from its beginning (as Next would), not the same event again. Moved by hand meanwhile, it plays on from
        // there; looping, the same event begins again, as the loop would; stopped at its end, Play plays it again.
        private static void PausedInTheHold()
        {
            EventPlayer.HoldSeconds = EventPlayer.DefaultHoldSeconds;
            List<double> times = Even(50, 0, 10);
            Event first = Hits(times), second = Hits(times);
            EventPlayer.Add(first);
            EventPlayer.Add(second);
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Next;
            EventPlayer.Play();
            ToItsEnd();
            EventPlayer.Advance(Frame);
            Assert.AreEqual(0, EventPlayer.Index, "held");
            Assert.IsTrue(EventPlayer.PlayedThrough, "whole at its end, played through");
            EventPlayer.Pause();
            EventPlayer.Play();
            Assert.AreEqual(1, EventPlayer.Index, "the next");
            Assert.AreEqual(second.TimeMin, EventQueue.Clock, 1e-9, "from its beginning");
            Assert.IsTrue(EventPlayer.Playing, "playing");

            // moved by hand in the grace time: played on from where it was put
            ToItsEnd();
            EventPlayer.Advance(Frame);
            Assert.AreEqual(1, EventPlayer.Index, "held");
            EventPlayer.Pause();
            EventPlayer.SeekProgress(0.5);
            EventPlayer.Play();
            Assert.AreEqual(1, EventPlayer.Index, "the same event");
            Assert.AreEqual(0.5, EventPlayer.Progress, 1e-9, "on from the middle");

            // looping: the same event again, from its beginning
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Loop;
            ToItsEnd();
            EventPlayer.Advance(Frame);
            Assert.AreEqual(1, EventPlayer.Progress, 1e-12, "held at its end");
            EventPlayer.Pause();
            EventPlayer.Play();
            Assert.AreEqual(1, EventPlayer.Index, "the same event");
            Assert.AreEqual(second.TimeMin, EventQueue.Clock, 1e-9, "again from its beginning");

            // stopped at its end: played again, as ever
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Stop;
            ToItsEnd();
            EventPlayer.Advance(Frame);
            Assert.IsFalse(EventPlayer.Playing, "stopped at its end");
            EventPlayer.Play();
            Assert.AreEqual(1, EventPlayer.Index, "the same event");
            Assert.AreEqual(second.TimeMin, EventQueue.Clock, 1e-9, "from its beginning");
        }

        // In turn, running backwards, with a grace time of 1 s: each event from its end, played back to its beginning, held
        // there, then the next from its end. (Shown at its beginning, an event was at once where it ends backwards: held
        // there and never played.)
        private static void BackwardsInTurn()
        {
            EventPlayer.HoldSeconds = 1;
            List<double> times = Even(50, 0, 10);
            Event first = Hits(times), second = Hits(times), third = Hits(times);
            EventPlayer.Add(first);
            EventPlayer.Add(second);
            EventPlayer.Add(third);
            EventPlayer.Show(0, false);
            EventPlayer.AtTheEnd = EventPlayer.EndAction.Next;
            EventPlayer.Speed = -1;
            EventPlayer.Play();
            Assert.AreEqual(first.TimeMax, EventQueue.Clock, 1e-9, "from its end");
            double t = 0;
            while (t < 10 && EventPlayer.Index == 0)
            {
                EventPlayer.Advance(Frame);
                t += Frame;
            }
            Assert.AreEqual(1, EventPlayer.Index, "the next");
            Assert.AreEqual(second.TimeMax, EventQueue.Clock, 1e-9, "from its end");
            bool played = false;
            double begun = t, reached = -1;
            while (t < 20 && EventPlayer.Index == 1)
            {
                EventPlayer.Advance(Frame);
                t += Frame;
                if (EventPlayer.Index != 1) break;
                played |= EventPlayer.Progress > 0 && EventPlayer.Progress < 1;
                if (reached < 0 && EventPlayer.Progress <= 0) reached = t;
            }
            Assert.IsTrue(played, "played back through, not only held");
            Assert.That(reached - begun, Is.GreaterThan(0.5), "its beginning reached by playing");
            Assert.AreEqual(1, t - reached, Frame / 2, "held there for the grace time");
            Assert.AreEqual(2, EventPlayer.Index, "then the one after");
            Assert.AreEqual(third.TimeMax, EventQueue.Clock, 1e-9, "from its end");
        }

        // ---- kept ----

        [Test]
        public void AGraceTimeIsTheUsersATestStartsWithNoneAndGivesItBack()
        {
            double users = EventPlayer.HoldSeconds;
            using (new KeptSession())
            {
                Assert.AreEqual(0, EventPlayer.HoldSeconds, "a test: none unless it asks");
                EventPlayer.HoldSeconds = users + 7;
            }
            Assert.AreEqual(users, EventPlayer.HoldSeconds, "the user's, given back");
        }

        [Test]
        public void TheGraceTimesOfferedAreSaidAndOneChosenInPlayIsKeptForNextTime()
        {
            const string HoldKey = "RootView.Play.HoldSeconds";
            bool hadKey = PlayerPrefs.HasKey(HoldKey);
            float keptBefore = PlayerPrefs.GetFloat(HoldKey, 0f);
            using (new KeptSession())
            {
                try
                {
                    CollectionAssert.AreEqual(new double[] { 0, 1, 3, 5, 10 }, EventPlayer.HoldChoices);
                    Assert.AreEqual("None", EventPlayer.HoldText(0));
                    Assert.AreEqual("3 s", EventPlayer.HoldText(3));
                    Assert.AreEqual("No hold", PlayControls.HoldButtonText);

                    PlayControls.HoldChoice = 5;
                    Assert.AreEqual(5, EventPlayer.HoldSeconds);
                    Assert.AreEqual(5f, PlayControls.KeptHoldChoice, "kept for next time");
                    Assert.AreEqual("Hold 5 s", PlayControls.HoldButtonText);
                    Assert.AreEqual(3, EventPlayer.HoldChoiceIndex);

                    // the bar's button goes round them: after the longest, none
                    PlayControls.NextHold();
                    Assert.AreEqual(10, EventPlayer.HoldSeconds);
                    PlayControls.NextHold();
                    Assert.AreEqual(0, EventPlayer.HoldSeconds);
                    Assert.AreEqual(0f, PlayControls.KeptHoldChoice, "each kept");

                    // however it was chosen
                    EventPlayer.HoldSeconds = 1;
                    PlayControls.KeepHoldChoice();
                    Assert.AreEqual(1f, PlayControls.KeptHoldChoice);

                    // never below none
                    EventPlayer.HoldSeconds = -2;
                    Assert.AreEqual(0, EventPlayer.HoldSeconds);
                }
                finally
                {
                    if (hadKey) PlayerPrefs.SetFloat(HoldKey, keptBefore);
                    else PlayerPrefs.DeleteKey(HoldKey);
                }
            }
        }
    }
}
