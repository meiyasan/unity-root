using System;
using System.IO;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// When RootView's windows draw themselves again, and what they spare doing at each of their passes. A window draws
    /// itself again once what it shows moved (the event shown, the clock, whether the event plays, how the event is drawn),
    /// not ten times a second whatever happens; the pointer's moves draw it again only as the pointer goes into or out of what
    /// lights under it. What the passes ask of the files (a bridge built, a step's files, the user's settings) is looked at
    /// again after a moment, not at each ask.
    /// </summary>
    public sealed class RepaintPolicyTests
    {
        // ---- what lights under the pointer ------------------------------------------------------------

        [Test]
        public void ThePointerIsInTheSameZonesUntilItCrossesTheEdgeOfOne()
        {
            var zones = new HoverZones();
            zones.Add(new Rect(0, 0, 100, 20), 1);   // a row
            zones.Add(new Rect(0, 20, 100, 20), 2);  // the row under it
            zones.Add(new Rect(80, 2, 16, 16), 7);   // a button on the first row
            Assert.That(zones.Count, Is.EqualTo(3));

            int row = zones.At(new Vector2(10, 5));
            Assert.That(row, Is.Not.EqualTo(0), "on a row: in a zone");
            Assert.That(zones.At(new Vector2(60, 15)), Is.EqualTo(row), "elsewhere on the same row: the same zones, nothing to draw again");
            int button = zones.At(new Vector2(85, 10));
            Assert.That(button, Is.Not.EqualTo(row), "onto the button on the row: in another set of zones");
            Assert.That(zones.At(new Vector2(90, 6)), Is.EqualTo(button));
            int next = zones.At(new Vector2(10, 25));
            Assert.That(next, Is.Not.EqualTo(row).And.Not.EqualTo(button), "onto the next row");
            Assert.That(zones.At(new Vector2(10, 20)), Is.EqualTo(next), "a row's top edge is its own, its bottom edge the next one's");
            Assert.That(zones.At(new Vector2(150, 5)), Is.EqualTo(0), "out of every zone");
            Assert.That(zones.At(new Vector2(-1, -1)), Is.EqualTo(zones.At(new Vector2(300, 300))), "out of every zone, wherever");

            // the same rect said twice with other ids (two lists drawn in the same place, one after the other) is two zones
            var same = new HoverZones();
            same.Add(new Rect(0, 0, 10, 10), 1);
            var other = new HoverZones();
            other.Add(new Rect(0, 0, 10, 10), 2);
            Assert.That(same.At(new Vector2(5, 5)), Is.Not.EqualTo(other.At(new Vector2(5, 5))));

            zones.Clear();
            Assert.That(zones.Count, Is.EqualTo(0));
            Assert.That(zones.At(new Vector2(10, 5)), Is.EqualTo(0), "a drawing begun: no zone yet");
        }

        [Test]
        public void AZoneIsSaidOnlyWhileAWindowOfRootViewDrawsItself()
        {
            // outside a window's drawing (a test, the Inspector, a pass that is not a Repaint) it does nothing, and throws nothing
            Assert.DoesNotThrow(() => RootViewWindow.HoverZone(new Rect(0, 0, 10, 10), 3));
        }

        // ---- what the windows show ---------------------------------------------------------------------

        [Test]
        public void WhatTheWindowsShowMovesWithTheEventShownItsClockAndItsPlaying()
        {
            using (new KeptSession())
            {
                long still = RootViewWindow.ShownStamp;
                Assert.That(RootViewWindow.ShownStamp, Is.EqualTo(still), "nothing changed: the same, and no window draws itself again for it");

                Event one = Timed(0, 10, 50), another = Timed(5, 20, 80);
                EventQueue.Push(one);
                long shown = RootViewWindow.ShownStamp;
                Assert.That(shown, Is.Not.EqualTo(still), "another event shown");
                Assert.That(RootViewWindow.ShownStamp, Is.EqualTo(shown));

                EventQueue.SetClock(30);
                long moved = RootViewWindow.ShownStamp;
                Assert.That(moved, Is.Not.EqualTo(shown), "the clock moved: the play row's slider with it");

                EventPlayer.Add(one);
                EventPlayer.Add(another);
                long kept = RootViewWindow.ShownStamp;
                Assert.That(kept, Is.Not.EqualTo(moved), "events kept: the lists and the bars' summaries");

                EventPlayer.Show(1, false);
                long second = RootViewWindow.ShownStamp;
                Assert.That(second, Is.Not.EqualTo(kept), "the second event shown");

                EventPlayer.Play();
                Assert.That(EventPlayer.Playing, Is.True);
                long playing = RootViewWindow.ShownStamp;
                Assert.That(playing, Is.Not.EqualTo(second), "playing: the play button and the clock");
                EventPlayer.Pause();
                Assert.That(EventPlayer.Playing, Is.False);
                Assert.That(RootViewWindow.ShownStamp, Is.Not.EqualTo(playing), "paused");

                long before = RootViewWindow.ShownStamp;
                EventFilter.NotifyChanged();
                Assert.That(RootViewWindow.ShownStamp, Is.Not.EqualTo(before), "the filter changed: what of the event is drawn, and the Filter bar's summary");
            }
        }

        // An event of hits from from to to ns, n of them along x.
        private static Event Timed(double from, double to, int n)
        {
            var b = new EventBuilder();
            for (int i = 0; i < n; i++)
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSim", Id = i, Position = new Vec3(i, 0, 0), Energy = 1e-4, Time = from + (to - from) * i / Math.Max(1, n - 1), Particle = -1 });
            return b.Build();
        }

        // ---- the files looked at -----------------------------------------------------------------------

        [Test]
        public void AFileIsLookedAtAgainOnlyAfterAMomentOrOnceForgotten()
        {
            string folder = Path.Combine(Path.GetTempPath(), "RootView-looks-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string file = Path.Combine(folder, "made.root");
                Assert.That(FileLooks.Of(file).There, Is.False, "not there yet");
                long changes = FileLooks.Changes;

                File.WriteAllText(file, "events");
                Assert.That(FileLooks.Of(file).There, Is.False, "looked at a moment ago: as it was then");
                Assert.That(FileLooks.Of(file, 0).IsFile, Is.True, "looked at now");
                Assert.That(FileLooks.Changes, Is.EqualTo(changes + 1), "found otherwise than before: what is worked out of it is worked out again");
                Assert.That(FileLooks.Of(file).IsFile, Is.True, "and kept so");

                var written = new DateTime(2026, 12, 1, 14, 2, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(file, written);
                Assert.That(FileLooks.Of(file).WrittenUtc, Is.Not.EqualTo(written), "written again a moment ago: not seen yet");
                FileLooks.Forget(file);
                FileLooks.Look look = FileLooks.Of(file);
                Assert.That(look.WrittenUtc, Is.EqualTo(written), "forgotten: looked at again at the next ask");
                Assert.That(look.Written, Is.EqualTo(written.ToLocalTime()));
                Assert.That(FileLooks.Changes, Is.EqualTo(changes + 2));
                Assert.That(FileLooks.Of(file).WrittenUtc, Is.EqualTo(written));
                Assert.That(FileLooks.Changes, Is.EqualTo(changes + 2), "found as before: nothing moves");

                File.Delete(file);
                FileLooks.Forget();
                Assert.That(FileLooks.Of(file).There, Is.False, "everything forgotten: gone is seen at once");
                Assert.That(FileLooks.Changes, Is.EqualTo(changes + 3));

                FileLooks.Look of = FileLooks.Of(folder, 0);
                Assert.That(of.IsFolder && !of.IsFile && of.There, Is.True, "a folder is there, as a folder");
                Assert.That(FileLooks.Of(null).There || FileLooks.Of(string.Empty).There, Is.False, "no path: nothing there");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void WhatIsReadOfAFileIsKeptUntilTheFileIsWrittenAgain()
        {
            string folder = Path.Combine(Path.GetTempPath(), "RootView-kept-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string file = Path.Combine(folder, "settings.json");
                File.WriteAllText(file, "first");
                File.SetLastWriteTimeUtc(file, new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
                // looked at at each ask (0 s), to see what tells it was written again
                var read = new KeptRead<string>(() => file, path => File.Exists(path) ? File.ReadAllText(path) : "none", 0);
                string first = read.Value;
                Assert.That(first, Is.EqualTo("first"));
                Assert.That(read.Value, Is.SameAs(first), "the file as it was: the same, not read again");
                Assert.That(read.Reads, Is.EqualTo(1));

                File.WriteAllText(file, "second");
                File.SetLastWriteTimeUtc(file, new DateTime(2026, 12, 1, 9, 0, 5, DateTimeKind.Utc));
                Assert.That(read.Value, Is.EqualTo("second"), "written again: read again");
                Assert.That(read.Reads, Is.EqualTo(2));
                string second = read.Value;
                Assert.That(read.Value, Is.SameAs(second));

                // written again within the same tick of the file's clock: told by its length
                File.WriteAllText(file, "second, longer");
                File.SetLastWriteTimeUtc(file, new DateTime(2026, 12, 1, 9, 0, 5, DateTimeKind.Utc));
                Assert.That(read.Value, Is.EqualTo("second, longer"));
                // the same length and date (a save from here within its clock's tick): only Forget tells
                File.WriteAllText(file, "second, LONGER");
                File.SetLastWriteTimeUtc(file, new DateTime(2026, 12, 1, 9, 0, 5, DateTimeKind.Utc));
                Assert.That(read.Value, Is.EqualTo("second, longer"), "nothing tells it from the file: kept");
                read.Forget();
                Assert.That(read.Value, Is.EqualTo("second, LONGER"), "forgotten (a save): read again");

                File.Delete(file);
                Assert.That(read.Value, Is.EqualTo("none"), "gone: read as what reading gives without it");
                Assert.That(read.Value, Is.SameAs(read.Value));

                // looked at again only after its moment: a change within it is not seen, unless forgotten
                File.WriteAllText(file, "third");
                var slow = new KeptRead<string>(() => file, path => File.ReadAllText(path), 3600);
                Assert.That(slow.Value, Is.EqualTo("third"));
                File.WriteAllText(file, "fourth, written since");
                File.SetLastWriteTimeUtc(file, new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc));
                Assert.That(slow.Value, Is.EqualTo("third"), "within its moment: the file is not looked at");
                slow.Forget();
                Assert.That(slow.Value, Is.EqualTo("fourth, written since"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void TheUsersSettingsAsKeptAreTheSameWhileTheirFileStays()
        {
            // read only: the user's own file is never written by a test
            ToolchainSettings kept = ToolchainSettings.Shared;
            Assert.That(kept, Is.Not.Null);
            Assert.That(ToolchainSettings.Shared, Is.SameAs(kept), "asked again at once: the same settings, the file not parsed again");
            ToolchainSettings own = ToolchainSettings.Load();
            Assert.That(own, Is.Not.SameAs(kept), "Load gives settings of the caller's own, to change and save");
            Assert.That(own.RecentGeometry, Is.EqualTo(kept.RecentGeometry), "read from the same file");
        }
    }
}
