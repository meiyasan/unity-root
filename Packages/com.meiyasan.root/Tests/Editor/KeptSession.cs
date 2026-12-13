using System;
using System.Collections.Generic;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// The events, the filter and the style the user is looking at are the session's, and the queue
    /// and the player they pass through are shared by everything. A test that publishes events of
    /// its own holds one of these: it starts from nothing — no events, no filter, the default look —
    /// and on disposal everything is as it was found.
    /// </summary>
    internal sealed class KeptSession : IDisposable
    {
        // Attract mode (a screen left playing where people pass) plays with settings of its own, and stands down at the
        // first pause, putting the user's back: stood down before anything is kept (the fields below are kept in their
        // order), so that what is kept and put back is the user's own. On again once the tests are done.
        private readonly bool attractWasOn = StandAttractDown();
        private readonly List<Event> events = new List<Event>(EventPlayer.Events);
        private readonly Event shown = EventQueue.Current;
        private readonly int index = EventPlayer.Index;
        private readonly double clock = EventQueue.Clock;
        private readonly bool playedThrough = EventPlayer.PlayedThrough;
        private readonly bool loop = EventPlayer.Loop, continuous = EventPlayer.Continuous, playing = EventPlayer.Playing, keepTime = EventPlayer.KeepTime;
        private readonly double duration = EventPlayer.Duration, speed = EventPlayer.Speed, slowDown = EventPlayer.SecondsPerMicrosecond, pace = EventPlayer.Pace;
        private readonly int capacity = EventPlayer.Capacity;
        private readonly bool skipQuiet = EventPlayer.SkipQuiet;
        // the grace time at an event's end (attract mode's own, while on, is not the user's: it stood down above)
        private readonly double hold = EventPlayer.HoldSeconds;
        // the user's own filter: the one in use, in either look
        private readonly EventFilter filter = EventFilter.Own;
        private readonly ParticleStyleTable style = ParticleStyleTable.Current;
        // The outreach display, when on, stands its own style in for the user's (it hides neutrals):
        // a test's layers must see the default look, not the user's outreach.
        private readonly ParticleStyleTable styleOverride = TrackLayer.StyleOverride;
        private readonly UnityEngine.Color hitOverride = HitLayer.ColourOverride;
        // With its towers on, it leaves the calorimeters' hits to them ("cal, zdc"): a test's layers draw every collection.
        private readonly string[] skipCollections = HitLayer.SkipCollections;
        // The stage highlighted greys the others: a test's layers draw every stage in its own colours (the picture most
        // tests were written for; a test of the highlight sets it), a segmentation's hits judged where they can be.
        private readonly int lit = StageColours.Lit;
        // The background highlighted greys everything else, and the background left out is not drawn: a test's layers draw it, in its colour.
        private readonly bool highlightBackground = StageColours.HighlightBackground, showBackground = StageColours.ShowBackground;
        private readonly bool segmentationOn = StageColours.SegmentationOn;
        private readonly SegmentationColouring segmentation = StageColours.Segmentation;
        // Where the outreach look's light stands, when something chooses (a collision picked): at the interaction point.
        private readonly Func<Event, OutreachLayer.LightPlace?> lightAt = OutreachLayer.LightAt;
        // What the experiment's display declares of the collections (CollectionRoles): a step or a repeat off at first, a
        // sampling calorimeter's fraction, the bits of a cell id that name its readout cell. A test's events are of no
        // experiment: nothing is declared unless the test declares it. (The collections switched on, EventFilter's
        // ShownCollections, go with the filter.)
        private readonly Func<string, CollectionRole> roles = CollectionRoles.RoleOf;
        private readonly Func<string, double> fractions = CollectionRoles.SamplingFractionOf;
        private readonly Func<string, ulong> readoutMasks = CollectionRoles.ReadoutMaskOf;
        // The experiment's steps: their plans take Run in and Set up from the user's settings, and ask the runner
        // whether a step runs now, through hooks the editor sets. A test that stands its own in (and a fired event's
        // folder of its own) gives them back even if it is dropped half way; a test sets its own, none is reset here.
        private readonly Func<string, (string RunIn, string SetUp)> runnerOf = Pipeline.RunnerOf;
        private readonly Func<string, bool> runningNow = Pipeline.RunningNow;
        // The steps' run that ended last, whose failed step the Pipeline block opens on its log: a test's run is not the user's last.
        private readonly PipelineRunner.Chain lastChain = PipelineRunner.Last;
        // The user may have tracks or hits switched off: a test's layers draw both.
        private readonly bool showTracks = EventDrawing.ShowTracks, showHits = EventDrawing.ShowHits;
        // The frame overlay (each frame's candidates laid over one another) and the share of a track's scored hits that makes
        // it of a collision: a test's events are shown one by one, with the share as it comes, unless it asks otherwise.
        // (The Filtering's switches go with the filter; its cursors go back to all with every event shown.)
        private readonly bool frameOverlay = FrameOverlay.On;
        private readonly double trackPurity = FrameCollisions.TrackPurity;
        // The user's plots hear every event the queue publishes: a test's would be added into their
        // sums (32 "events" in a plot of 6 kept, after a run). They stand aside meanwhile.
        private readonly List<Plots.LiveHistogram> plots = new List<Plots.LiveHistogram>(Plots.PlotBook.Histograms);
        private readonly List<Plots.SpiderPlot> spiders = new List<Plots.SpiderPlot>(Plots.PlotBook.Spiders);

        // What is taken and not given back yet — sessions, and what tests set up beside them — the last taken last
        // (see KeptSessionsGivenBack); and whether attract mode was stood down by a session.
        private static readonly List<IDisposable> taken = new List<IDisposable>();
        private static bool attractToResume;
        private static bool givenBackLate; // by the safety net: the scene says its own again once all is back

        public KeptSession()
        {
            if (attractWasOn) attractToResume = true;
            taken.Add(this);
            foreach (Plots.LiveHistogram plot in plots) plot.StopListening();
            foreach (Plots.SpiderPlot spider in spiders) spider.StopListening();
            EventPlayer.Pause();
            EventPlayer.Clear();
            EventPlayer.KeepTime = false; // each event from its beginning unless a test asks otherwise
            EventPlayer.SkipQuiet = false; // the clock evenly through time unless a test asks otherwise
            EventPlayer.Speed = 1; // forwards at speed 1, paced by time, at the default slow-down, unless a test asks otherwise
            EventPlayer.Pace = 0;
            EventPlayer.SecondsPerMicrosecond = EventPlayer.DefaultSecondsPerMicrosecond;
            EventPlayer.HoldSeconds = 0; // in turn, the next event at once unless a test asks for a grace time
            EventFilter.Own = new EventFilter();
            ParticleStyleTable.Current = ParticleStyleTable.ByCharge();
            TrackLayer.StyleOverride = null;
            HitLayer.ColourOverride = UnityEngine.Color.clear;
            HitLayer.SkipCollections = new string[0];
            StageColours.Highlight = null; // (the background's highlight let go with it)
            StageColours.ShowBackground = true;
            StageColours.SegmentationOn = true;
            StageColours.Segmentation = SegmentationColouring.RightOrWrong;
            OutreachLayer.LightAt = null;
            CollectionRoles.RoleOf = null;
            CollectionRoles.SamplingFractionOf = null;
            CollectionRoles.ReadoutMaskOf = null;
            EventDrawing.ShowTracks = EventDrawing.ShowHits = true;
            FrameOverlay.On = false; // (after the player is cleared: nothing shown again)
            FrameOverlay.LightCandidate(null, -1);
            FrameCollisions.TrackPurity = 0.6;
        }

        public void Dispose()
        {
            if (!taken.Remove(this)) return; // given back already
            EventPlayer.Pause();
            EventPlayer.Clear();
            EventPlayer.Capacity = capacity;
            EventPlayer.Loop = loop;
            EventPlayer.Continuous = continuous;
            EventPlayer.KeepTime = keepTime;
            EventPlayer.SkipQuiet = skipQuiet;
            EventPlayer.HoldSeconds = hold;
            EventPlayer.Duration = duration;
            EventPlayer.SecondsPerMicrosecond = slowDown;
            EventPlayer.Speed = speed;
            EventPlayer.Pace = pace;
            EventFilter.Own = filter;
            ParticleStyleTable.Current = style;
            TrackLayer.StyleOverride = styleOverride;
            EventDrawing.ShowTracks = showTracks;
            EventDrawing.ShowHits = showHits;
            FrameOverlay.On = frameOverlay; // before the user's events are back: they are shown as it says
            FrameOverlay.LightCandidate(null, -1);
            FrameCollisions.TrackPurity = trackPurity;
            HitLayer.ColourOverride = hitOverride;
            HitLayer.SkipCollections = skipCollections;
            StageColours.Lit = lit;
            if (highlightBackground) StageColours.HighlightBackground = true; // (the stage's highlight none then, as it was)
            StageColours.ShowBackground = showBackground; // after it: highlighting draws the background
            StageColours.SegmentationOn = segmentationOn;
            StageColours.Segmentation = segmentation;
            OutreachLayer.LightAt = lightAt;
            CollectionRoles.RoleOf = roles;
            CollectionRoles.SamplingFractionOf = fractions;
            CollectionRoles.ReadoutMaskOf = readoutMasks;
            Pipeline.RunnerOf = runnerOf;
            Pipeline.RunningNow = runningNow;
            EventDisplayRun.FiredFolder = null; // fired events' files in the project's own folder again
            // back before the user's events are, so that they see the event shown come back
            foreach (Plots.LiveHistogram plot in plots) plot.Listen();
            foreach (Plots.SpiderPlot spider in spiders) spider.Listen();
            EventPlayer.Restore(events, index);
            if (index >= 0)
            {
                EventPlayer.Seek(clock);
                EventPlayer.RestorePlayedThrough(playedThrough);
            }
            else if (!shown.IsEmpty)
            {
                // Something was shown that the player did not keep: shown again, and so kept now.
                EventQueue.Push(shown);
                EventPlayer.Seek(clock);
            }
            else EventQueue.Clear();
            if (playing) EventPlayer.Play();
            // last: it throws if the runner's PutBackLast moved (said, not passed over), once everything else is back
            PipelineRunnerTests.PutBackLast(lastChain);
        }

        /// <summary>
        /// Starts a run of the test's own (a reconstruction): the Viewer's top line, which says how the user's runs
        /// end, says nothing of it — a run that fails on purpose is not theirs to read.
        /// </summary>
        internal static T TestsOwn<T>(Func<T> start)
        {
            object before = TopLineCall("Counts");
            try
            {
                return start();
            }
            finally
            {
                if (before != null) TopLineCall("NotTheUsers", before);
            }
        }

        /// <summary>What the Viewer's top line says now: null when no run of the user's failed.</summary>
        internal static string TopLineSays()
        {
            System.Reflection.PropertyInfo said = TopLineType()?.GetProperty("Problem", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (said == null) throw new MissingMemberException("RootView.EditorTools.TopLine", "Problem"); // moved or renamed: said, not passed over
            return (string)said.GetValue(null);
        }

        /// <summary>
        /// For a test that waits between its steps while it holds a session: a run of the user's going on — a
        /// reconstruction, a write, a read, a Fire, a simulation — would end into the test's session, and what it
        /// made would be dropped when the session is given back. The test does not run beside it, nor stops it.
        /// (Called before the session is taken: an exception thrown in the test's own steps lets the session go.)
        /// </summary>
        internal static void NoRunOfTheUsers()
        {
            if (EventDisplayRun.Running || PodioWriter.Writing || PodioTools.Reading || FireRun.Running || Geant4Tools.Running)
                NUnit.Framework.Assert.Inconclusive("A run of the user's is going on (a reconstruction, a write, a read, a Fire or a simulation).");
        }

        /// <summary>How many reconstructions were asked for so far (a reconstruction going on is the last); -1 if that cannot be read.</summary>
        internal static int Reconstructions() =>
            typeof(EventDisplayRun).GetProperty("Runs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) is int runs ? runs : -1;

        /// <summary>
        /// What a test sets up beside the session it holds — a run of its own, an object, files — undone on disposal:
        /// <paramref name="stop"/> what goes on, then <paramref name="undo"/> the rest. Taken after the session, it is
        /// given back before it — by the safety net too, after a cancelled run of the tests, which first stops what
        /// goes on and waits for <paramref name="goesOn"/> to be over (what a test's run ends with does not fall into
        /// the user's events).
        /// </summary>
        internal static IDisposable Beside(Func<bool> goesOn, Action stop, Action undo) => new SetUpBeside(goesOn, stop, undo);

        private sealed class SetUpBeside : IDisposable
        {
            private readonly Func<bool> goesOn;
            private readonly Action stop, undo;

            public SetUpBeside(Func<bool> goesOn, Action stop, Action undo)
            {
                this.goesOn = goesOn;
                this.stop = stop;
                this.undo = undo;
                taken.Add(this);
            }

            public bool GoesOn => goesOn();

            public void Stop() => stop();

            public void Dispose()
            {
                if (!taken.Remove(this)) return; // given back already
                stop();
                undo();
            }
        }

        /// <summary>Whether something is taken and not given back yet.</summary>
        internal static bool AnyTaken => taken.Count > 0;

        /// <summary>Whether something is taken and not given back yet, or attract mode waits to be on again.</summary>
        internal static bool AnyLeft => taken.Count > 0 || attractToResume;

        /// <summary>
        /// Everything still taken given back, the last taken first; then the scene's own components say theirs again
        /// (what was kept was kept in the test runner's scene, and the user's is open again by now), and attract mode
        /// is on again if a session stood it down. False while a test's run still goes on: stopped, and given back
        /// (with what was taken before it) once over.
        /// </summary>
        internal static bool GiveBackLeftOvers()
        {
            while (taken.Count > 0)
            {
                IDisposable last = taken[taken.Count - 1];
                if (last is SetUpBeside beside && beside.GoesOn)
                {
                    beside.Stop();
                    return false;
                }
                GiveBack(last);
                givenBackLate = true;
            }
            if (givenBackLate)
            {
                givenBackLate = false;
                SceneAsItWas.Reapply();
            }
            ResumeAttract();
            return true;
        }

        /// <summary>Everything still taken given back at once, the last taken first (the scripts are about to go); true if anything was.</summary>
        internal static bool GiveBackAllNow()
        {
            bool any = taken.Count > 0;
            while (taken.Count > 0) GiveBack(taken[taken.Count - 1]);
            attractToResume = false; // a reload ends attract mode anyway
            return any;
        }

        // Given back, and no longer taken even if giving it back failed.
        private static void GiveBack(IDisposable one)
        {
            try
            {
                one.Dispose();
            }
            catch (Exception failure)
            {
                UnityEngine.Debug.LogException(failure);
            }
            taken.Remove(one);
        }

        private static bool StandAttractDown()
        {
            if (!AttractMode.On) return false;
            AttractMode.Switch(false);
            return true;
        }

        // Attract mode, stood down by a session, on again once none is held.
        private static void ResumeAttract()
        {
            if (!attractToResume || taken.Count > 0) return;
            attractToResume = false;
            AttractMode.Switch(true);
        }

        private static Type TopLineType() => typeof(EditorTools.RootWindow).Assembly.GetType("RootView.EditorTools.TopLine");

        private static object TopLineCall(string name, params object[] arguments) =>
            TopLineType()?.GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.Invoke(null, arguments.Length == 0 ? null : arguments);
    }

    /// <summary>
    /// A run of the tests cancelled while a test waits between its steps never ends that test: the test framework
    /// drops it where it stands, and what it took — the user's events, filter and look, a run of its own — would stay
    /// the test's (and be saved as the user's). Once no run goes on, what is still taken is given back; before the
    /// scripts are reloaded, at once.
    /// </summary>
    [UnityEditor.InitializeOnLoad]
    internal static class KeptSessionsGivenBack
    {
        // The test framework's own answer to "does a run go on" (not public in it).
        private static readonly System.Reflection.MethodInfo RunActive = typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi)
            .GetMethod("IsRunActive", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, Type.EmptyTypes, null);

        static KeptSessionsGivenBack()
        {
            UnityEditor.EditorApplication.update += GiveBack;
            // Reloaded, or quitting, with something still taken (a reload held back during a cancelled run comes before
            // the run is over): given back at once, as it goes with the scripts, and the session written again — it was
            // just written as the test's.
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += GiveBackBeforeGoing;
            UnityEditor.EditorApplication.quitting += GiveBackBeforeGoing;
        }

        private static void GiveBack()
        {
            if (!KeptSession.AnyLeft) return;
            // Not while a run goes on — nor when the test framework cannot say: a session may be a test's between its
            // steps, and attract mode switched on between two tests would play into the next.
            if (RunGoesOn() != false) return;
            KeptSession.GiveBackLeftOvers();
        }

        private static bool? RunGoesOn()
        {
            if (RunActive == null || RunActive.ReturnType != typeof(bool)) return null;
            try
            {
                return (bool)RunActive.Invoke(null, null);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void GiveBackBeforeGoing()
        {
            if (KeptSession.GiveBackAllNow()) EventTools.SaveSession();
        }
    }
}
