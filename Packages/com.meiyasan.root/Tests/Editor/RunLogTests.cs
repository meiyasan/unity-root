using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// A step's last lines as RootView keeps them to be shown (<see cref="RunLog"/>): each cleaned for one line of a view (no
    /// NUL, no terminal escapes, the end of a progress bar's line), cut at 400 characters, said what it is (the experiment's
    /// word, else the usual marks of errors and warnings, never a bare "error"); the last ones kept in order, from threads
    /// adding while the main thread reads; the end of a log file read the same way.
    /// </summary>
    public sealed class RunLogTests
    {
        [Test]
        public void ALineIsCleanedForOneLineOfAView()
        {
            // a program's banner pads a line with NULs
            Assert.That(RunLog.Cleaned("16:10:11.005  [info]   Install prefix:  /opt/tools" + new string('\0', 222)), Is.EqualTo("16:10:11.005  [info]   Install prefix:  /opt/tools"));
            Assert.That(RunLog.Cleaned("\x1b[31mred\x1b[0m and \x1b[1;32mgreen\x1b[m"), Is.EqualTo("red and green"), "terminal colours");
            Assert.That(RunLog.Cleaned("\u001b]0;a title\u0007after"), Is.EqualTo("after"), "a terminal's title");
            Assert.That(RunLog.Cleaned("10%\r50%\r100%"), Is.EqualTo("100%"), "a progress bar: the line as it was left");
            Assert.That(RunLog.Cleaned("done\r"), Is.EqualTo("done"), "a line ended by \\r\\n");
            Assert.That(RunLog.Cleaned("a\tb\tc"), Is.EqualTo("a       b       c"), "tabs to every eighth column");
            Assert.That(RunLog.Cleaned("bell\a and\x7f delete"), Is.EqualTo("bell and delete"));
            const string Plain = "Error in <TChain::SetBranchAddress>: unknown branch -> SubEventHeaders";
            Assert.That(RunLog.Cleaned(Plain), Is.SameAs(Plain), "a line without any is given back as it is");
            Assert.That(RunLog.Cleaned(null), Is.Empty);

            // a long line (a parameter dump of 13,761 characters) cut at 400, more of it for its tooltip
            var log = new RunLog();
            string longLine = "value:       " + new string('x', 14000);
            log.Add(longLine);
            log.Add("short");
            var lines = new RunLog.Line[2];
            Assert.That(log.CopyLast(lines, out _), Is.EqualTo(2));
            Assert.That(lines[0].Text, Has.Length.EqualTo(RunLog.LongestLine).And.EndWith("…").And.StartWith("value:       xxx"));
            Assert.That(lines[0].Whole, Has.Length.EqualTo(RunLog.LongestWhole).And.EndWith("…"));
            Assert.That(lines[1].Text, Is.EqualTo("short"));
            Assert.That(lines[1].Whole, Is.Null, "not cut: nothing more to keep");
            string fits = new string('y', RunLog.LongestLine);
            log.Add(fits);
            log.CopyLast(lines, out _);
            Assert.That(lines[1].Text, Is.SameAs(fits), "a line of 400 is not cut");
            // never between the halves of a character
            log.Add(new string('z', RunLog.LongestLine - 2) + "😀" + "after");
            log.CopyLast(lines, out _);
            Assert.That(char.IsHighSurrogate(lines[1].Text[lines[1].Text.Length - 2]), Is.False);
        }

        [Test]
        public void ErrorsAndWarningsAreReadByTheirUsualMarksNotByAWord()
        {
            Assert.That(LogKinds.Of("Error in <TChain::SetBranchAddress>: unknown branch -> SubEventHeaders"), Is.EqualTo(LogLineKind.Error), "ROOT's");
            Assert.That(LogKinds.Of("VolumeManager    ERROR lookupContext: Failed to search Volume context 000B00510608B11F"), Is.EqualTo(LogLineKind.Error));
            Assert.That(LogKinds.Of("[e:0] [Tracker:VertexHits] [error] Failed to get position and dimension for cell ID b00510608b11f"), Is.EqualTo(LogLineKind.Error));
            Assert.That(LogKinds.Of("[Fatal] it broke"), Is.EqualTo(LogLineKind.Error));
            Assert.That(LogKinds.Of("/bin/bash: line 1: sim: command not found"), Is.EqualTo(LogLineKind.Error));
            Assert.That(LogKinds.Of("Traceback (most recent call last):"), Is.EqualTo(LogLineKind.Error));
            Assert.That(LogKinds.Of(" *** Break *** segmentation violation"), Is.EqualTo(LogLineKind.Error));
            Assert.That(LogKinds.Of("terminate called after throwing an instance of 'std::runtime_error'"), Is.EqualTo(LogLineKind.Error));
            Assert.That(LogKinds.Of("Unhandled Exception: no factory"), Is.EqualTo(LogLineKind.Error));

            Assert.That(LogKinds.Of("16:10:11.005  [warn] Setting signal handler USR1. Use to write status info to the named pipe."), Is.EqualTo(LogLineKind.Warning));
            Assert.That(LogKinds.Of("Geant4Kernel     WARN  +++ Falling back to single threaded mode."), Is.EqualTo(LogLineKind.Warning));
            Assert.That(LogKinds.Of("Warning in <TFile::Init>: no StreamerInfo found"), Is.EqualTo(LogLineKind.Warning));
            Assert.That(LogKinds.Of("[Warning] a setting was ignored"), Is.EqualTo(LogLineKind.Warning));

            // what runs that end well say: a bare word is not a mark
            Assert.That(LogKinds.Of("16:10:34.374  [info]    description: Time error (ns) assumed for calorimeter hits that carry none"), Is.EqualTo(LogLineKind.Plain));
            Assert.That(LogKinds.Of("Abort gap: 100 crossings"), Is.EqualTo(LogLineKind.Plain));
            Assert.That(LogKinds.Of("Errors: 0, warnings: 0"), Is.EqualTo(LogLineKind.Plain));
            Assert.That(LogKinds.Of("Info in <TGeoManager::TGeoManager>: Geometry default, Detector Geometry created"), Is.EqualTo(LogLineKind.Plain));
            Assert.That(LogKinds.Of(string.Empty), Is.EqualTo(LogLineKind.Plain));
        }

        [Test]
        public void TheExperimentsWordComesFirst()
        {
            var log = new RunLog();
            Func<string, LogLineKind?> experiment = line =>
                line.Contains("No beam protons found") ? LogLineKind.Quiet : line.Contains("was trained with") ? LogLineKind.Error : (LogLineKind?)null;
            log.Add("[e:0] [Forward:Particles] [error] No beam protons found", true, experiment);
            log.Add("  Message:  The model was trained with other reconstruction settings", false, experiment);
            log.Add("[warn] as RootView reads it", false, experiment);
            log.Add("[error] what throws is read as RootView reads it", false, line => throw new InvalidOperationException("the experiment's word failed"));
            var lines = new RunLog.Line[4];
            log.CopyLast(lines, out _);
            Assert.That(new[] { lines[0].Kind, lines[1].Kind, lines[2].Kind, lines[3].Kind }, Is.EqualTo(new[] { LogLineKind.Quiet, LogLineKind.Error, LogLineKind.Warning, LogLineKind.Error }));
            Assert.That(lines[0].Stderr, Is.True);
            Assert.That(lines[1].Stderr, Is.False);
            Assert.That((log.Errors, log.Warnings), Is.EqualTo((2, 1)), "a harmless line is not counted");
        }

        [Test]
        public void TheLastLinesAreKeptInOrderAndCounted()
        {
            var log = new RunLog(5);
            Assert.That(log.Capacity, Is.EqualTo(5));
            for (int i = 1; i <= 12; i++) log.Add((i % 4 == 0 ? "[error] " : i % 3 == 0 ? "[warn] " : "line ") + i);
            Assert.That(log.Count, Is.EqualTo(5));
            Assert.That(log.Added, Is.EqualTo(12));
            Assert.That(log.Written, Is.EqualTo(12));
            Assert.That((log.Errors, log.Warnings), Is.EqualTo((3, 3)), "those no longer kept counted too (4, 8, 12; 3, 6, 9)");
            var lines = new RunLog.Line[8];
            Assert.That(log.CopyLast(lines, out long added), Is.EqualTo(5));
            Assert.That(added, Is.EqualTo(12));
            Assert.That(Texts(lines, 5), Is.EqualTo(new[] { "[error] 8", "[warn] 9", "line 10", "line 11", "[error] 12" }));
            // into fewer: the last of them
            var two = new RunLog.Line[2];
            Assert.That(log.CopyLast(two, out _), Is.EqualTo(2));
            Assert.That(Texts(two, 2), Is.EqualTo(new[] { "line 11", "[error] 12" }));

            // RootView's own line: in its place, not counted as written
            log.Note(PipelineRunner.StoppedMark);
            Assert.That((log.Added, log.Written, log.Warnings), Is.EqualTo((13L, 12L, 3)));
            log.CopyLast(two, out _);
            Assert.That(two[1].Text, Is.EqualTo("■ Stopped"));
            Assert.That(two[1].Kind, Is.EqualTo(LogLineKind.Warning));
            Assert.That(log.Text(), Is.EqualTo("[warn] 9\nline 10\nline 11\n[error] 12\n■ Stopped\n"));

            log.Clear();
            Assert.That((log.Count, log.Added, log.Written, log.Errors, log.Warnings), Is.EqualTo((0, 0L, 0L, 0, 0)));
            Assert.That(log.CopyLast(lines, out added), Is.Zero);
            Assert.That(log.Text(), Is.Empty);
            log.Add("again");
            Assert.That(log.CopyLast(lines, out _), Is.EqualTo(1));
            Assert.That(lines[0].Text, Is.EqualTo("again"));
        }

        [Test]
        public void LinesAddedFromTwoThreadsAreReadWhileTheyCome()
        {
            const int Each = 100000;
            var log = new RunLog();
            Func<string, LogLineKind?> plain = line => LogLineKind.Plain; // the threads' own work, not the reading of each line
            Exception failed = null;
            var go = new ManualResetEventSlim(false);
            Thread Producer(string name) => new Thread(() =>
            {
                try
                {
                    go.Wait();
                    for (int i = 0; i < Each; i++) log.Add(name + " " + i, name == "err", plain);
                }
                catch (Exception e)
                {
                    failed = e;
                }
            });
            Thread output = Producer("out"), errors = Producer("err");
            output.Start();
            errors.Start();
            go.Set();
            var lines = new RunLog.Line[RunLog.Kept];
            int copies = 0;
            while (output.IsAlive || errors.IsAlive || copies == 0)
            {
                int n = log.CopyLast(lines, out long added);
                Assert.That(n, Is.LessThanOrEqualTo(RunLog.Kept));
                Assert.That(added, Is.GreaterThanOrEqualTo(n));
                InOrder(lines, n);
                copies++;
            }
            output.Join();
            errors.Join();
            Assert.That(failed, Is.Null, failed?.ToString());
            Assert.That(log.Added, Is.EqualTo(2 * Each));
            Assert.That(log.Written, Is.EqualTo(2 * Each));
            Assert.That(log.Count, Is.EqualTo(RunLog.Kept));
            Assert.That(log.CopyLast(lines, out long all), Is.EqualTo(RunLog.Kept));
            Assert.That(all, Is.EqualTo(2 * Each));
            InOrder(lines, RunLog.Kept);
            Assert.That(lines[RunLog.Kept - 1].Text, Is.EqualTo("out " + (Each - 1)).Or.EqualTo("err " + (Each - 1)), "the last line one of the two last");
        }

        [Test]
        public void TheEndOfALogFileIsReadAsAStepsLinesAre()
        {
            string file = Path.Combine(Path.GetTempPath(), "rootview-runlog-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".log");
            try
            {
                var text = new StringBuilder();
                text.Append("16:10:11.005  [info]   Install prefix:  /opt/tools").Append('\0', 222).Append('\n');
                for (int i = 1; i <= 1000; i++) text.Append(i % 100 == 0 ? "[error] line " : "line ").Append(i).Append('\n');
                File.WriteAllText(file, text.ToString(), new UTF8Encoding(false));

                RunLog whole = RunLog.OfFile(file, null, 2000);
                Assert.That(whole.OnlyTheEnd, Is.False);
                Assert.That((whole.Written, whole.Count, whole.Errors), Is.EqualTo((1001L, 1001, 10)));
                var lines = new RunLog.Line[2000];
                whole.CopyLast(lines, out _);
                Assert.That(lines[0].Text, Is.EqualTo("16:10:11.005  [info]   Install prefix:  /opt/tools"), "its NULs taken out");
                Assert.That(lines[1000].Text, Is.EqualTo("[error] line 1000"));

                // its last 500 kept, as a step's are
                RunLog kept = RunLog.OfFile(file);
                Assert.That(kept.Count, Is.EqualTo(RunLog.Kept));
                kept.CopyLast(lines, out _);
                Assert.That(lines[0].Text, Is.EqualTo("line 501"));

                // the experiment's word on its lines
                RunLog quiet = RunLog.OfFile(file, line => line.StartsWith("[error]", StringComparison.Ordinal) ? LogLineKind.Quiet : (LogLineKind?)null);
                Assert.That(quiet.Errors, Is.Zero);

                // only its end read: said so, the line reading began within left out
                RunLog end = RunLog.OfFile(file, null, RunLog.Kept, 1024);
                Assert.That(end.OnlyTheEnd, Is.True);
                end.CopyLast(lines, out _);
                Assert.That(lines[0].Text, Is.EqualTo("…"));
                Assert.That(lines[0].Kind, Is.EqualTo(LogLineKind.Quiet));
                Assert.That(lines[1].Text, Does.StartWith("line ").Or.StartWith("[error] line "));
                Assert.That(lines[end.Count - 1].Text, Is.EqualTo("[error] line 1000"));
                Assert.That(end.Written, Is.LessThan(200), "about a kilobyte of lines");
            }
            finally
            {
                if (File.Exists(file)) File.Delete(file);
            }
        }

        private static string[] Texts(RunLog.Line[] lines, int n)
        {
            var texts = new string[n];
            for (int i = 0; i < n; i++) texts[i] = lines[i].Text;
            return texts;
        }

        // Each producer's lines ("out 12", "err 7") in the order it added them, one after another.
        private static void InOrder(RunLog.Line[] lines, int n)
        {
            var last = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                string[] parts = lines[i].Text.Split(' ');
                Assert.That(parts, Has.Length.EqualTo(2), lines[i].Text);
                int at = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                if (last.TryGetValue(parts[0], out int before)) Assert.That(at, Is.EqualTo(before + 1), "one after another: " + parts[0]);
                last[parts[0]] = at;
                Assert.That(lines[i].Stderr, Is.EqualTo(parts[0] == "err"));
            }
        }
    }
}
