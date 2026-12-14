using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using RootView.Rendering;

namespace RootView.EditorTools
{
    /// <summary>
    /// The last lines a step wrote, both streams, to be shown while it runs and after it (<see cref="RunLogView"/>): each
    /// cleaned for one line of a view (<see cref="Cleaned"/>), cut at <see cref="LongestLine"/> characters (the step's
    /// .log file keeps it whole), and said what it is (<see cref="LogLineKind"/>: the experiment's word, else
    /// <see cref="LogKinds"/>). Only the last <see cref="Capacity"/> are kept. Lines come from the step's two output
    /// threads and from the main thread, and are read on the main thread: they are kept under a lock of their own, and
    /// <see cref="Added"/> tells a view when to copy them again (<see cref="CopyLast"/>).
    /// </summary>
    public sealed class RunLog
    {
        /// <summary>How many lines a step's log keeps by default: its last.</summary>
        public const int Kept = 500;

        /// <summary>The longest a line is kept, in characters: a longer one is cut with "…" (<see cref="Line.Whole"/> keeps more of it).</summary>
        public const int LongestLine = 400;

        /// <summary>How much of a line cut at <see cref="LongestLine"/> is kept for its tooltip, in characters.</summary>
        public const int LongestWhole = 2000;

        /// <summary>A line as it is kept.</summary>
        public readonly struct Line
        {
            /// <summary>The line cleaned, cut at <see cref="LongestLine"/> characters.</summary>
            public readonly string Text;

            /// <summary>The line before it was cut (itself cut at <see cref="LongestWhole"/>); null when it was not cut.</summary>
            public readonly string Whole;

            /// <summary>What it is.</summary>
            public readonly LogLineKind Kind;

            /// <summary>Whether the step wrote it on its error stream. Not shown as such: ROOT informs there too.</summary>
            public readonly bool Stderr;

            public Line(string text, string whole, LogLineKind kind, bool stderr)
            {
                Text = text ?? string.Empty;
                Whole = whole;
                Kind = kind;
                Stderr = stderr;
            }
        }

        private readonly Line[] ring;
        private readonly object gate = new object();
        // where the next line goes, and how many are kept
        private int next, count, errors, warnings;
        private long added, written;

        /// <summary>A log that keeps a step's last <paramref name="capacity"/> lines.</summary>
        public RunLog(int capacity = Kept)
        {
            ring = new Line[Math.Max(1, capacity)];
        }

        /// <summary>How many lines it keeps at most.</summary>
        public int Capacity => ring.Length;

        /// <summary>How many lines it was given since it was emptied, RootView's own (<see cref="Note"/>) among them: it changes with each, for a view to copy them again.</summary>
        public long Added => Interlocked.Read(ref added);

        /// <summary>How many lines the step wrote since it was emptied (RootView's own aside), those no longer kept among them.</summary>
        public long Written
        {
            get
            {
                lock (gate) return written;
            }
        }

        /// <summary>How many lines are kept now.</summary>
        public int Count
        {
            get
            {
                lock (gate) return count;
            }
        }

        /// <summary>How many of the lines the step wrote were errors (<see cref="LogLineKind.Error"/>), those no longer kept among them.</summary>
        public int Errors
        {
            get
            {
                lock (gate) return errors;
            }
        }

        /// <summary>How many of the lines the step wrote were warnings (<see cref="LogLineKind.Warning"/>), those no longer kept among them.</summary>
        public int Warnings
        {
            get
            {
                lock (gate) return warnings;
            }
        }

        /// <summary>Whether it holds only the end of what was written: read from the end of a file (<see cref="OfFile"/>), the lines before not read.</summary>
        public bool OnlyTheEnd { get; private set; }

        /// <summary>
        /// A line the step wrote, kept: cleaned, cut, and said what it is (<paramref name="kindOf"/>: the experiment's word,
        /// null where it has none; else <see cref="LogKinds.Of"/>). Safe from any thread.
        /// </summary>
        public void Add(string raw, bool stderr = false, Func<string, LogLineKind?> kindOf = null)
        {
            string text = Cleaned(raw);
            Keep(Made(text, KindOf(text, kindOf), stderr), true);
        }

        /// <summary>A line of RootView's own among the step's ("■ Stopped"): kept in its place, not counted among what the step wrote.</summary>
        public void Note(string text, LogLineKind kind = LogLineKind.Warning) => Keep(Made(Cleaned(text), kind, false), false);

        /// <summary>Every line forgotten, and every count back to 0: a step about to run again.</summary>
        public void Clear()
        {
            lock (gate)
            {
                Array.Clear(ring, 0, ring.Length);
                next = count = errors = warnings = 0;
                written = 0;
                OnlyTheEnd = false;
                Interlocked.Exchange(ref added, 0);
            }
        }

        /// <summary>
        /// The lines kept, oldest first, copied into <paramref name="into"/> (only the last, when it is shorter than they are
        /// many): how many were copied, and in <paramref name="addedThen"/> what <see cref="Added"/> was as they were.
        /// </summary>
        public int CopyLast(Line[] into, out long addedThen)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            lock (gate)
            {
                int n = Math.Min(count, into.Length);
                int start = (next - n + ring.Length) % ring.Length;
                int first = Math.Min(n, ring.Length - start);
                Array.Copy(ring, start, into, 0, first);
                if (n > first) Array.Copy(ring, 0, into, first, n - first);
                addedThen = added;
                return n;
            }
        }

        /// <summary>The lines kept, oldest first, one a line (a cut one as far as it is kept whole): what Copy copies.</summary>
        public string Text()
        {
            var lines = new Line[ring.Length];
            int n = CopyLast(lines, out _);
            var text = new StringBuilder();
            for (int i = 0; i < n; i++) text.Append(lines[i].Whole ?? lines[i].Text).Append('\n');
            return text.ToString();
        }

        private void Keep(Line line, bool counted)
        {
            lock (gate)
            {
                ring[next] = line;
                next = (next + 1) % ring.Length;
                if (count < ring.Length) count++;
                if (counted)
                {
                    written++;
                    if (line.Kind == LogLineKind.Error) errors++;
                    else if (line.Kind == LogLineKind.Warning) warnings++;
                }
                Interlocked.Increment(ref added);
            }
        }

        // What a line is: the experiment's word, else RootView's own reading. The experiment's is called on an output thread,
        // where whatever it throws would end more than the line: the line is then read as RootView reads it.
        private static LogLineKind KindOf(string text, Func<string, LogLineKind?> kindOf)
        {
            if (kindOf != null)
            {
                try
                {
                    LogLineKind? known = kindOf(text);
                    if (known.HasValue) return known.Value;
                }
                catch (Exception)
                {
                }
            }
            return LogKinds.Of(text);
        }

        // A line as kept: cut at LongestLine, and then kept longer for its tooltip.
        private static Line Made(string text, LogLineKind kind, bool stderr)
        {
            if (text.Length <= LongestLine) return new Line(text, null, kind, stderr);
            return new Line(CutAt(text, LongestLine), text.Length <= LongestWhole ? text : CutAt(text, LongestWhole), kind, stderr);
        }

        // A text cut to at most `most` characters with "…" at its end, never between the two halves of a character.
        private static string CutAt(string text, int most)
        {
            int kept = most - 1;
            if (kept > 0 && char.IsHighSurrogate(text[kept - 1])) kept--;
            return text.Substring(0, kept) + "…";
        }

        // Terminal escapes: colours and cursor moves (CSI), titles (OSC), and the two-character ones.
        private static readonly Regex Escapes = new Regex(@"\x1b\[[0-?]*[ -/]*[@-~]|\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)?|\x1b[@-Z\\-_]", RegexOptions.CultureInvariant);

        /// <summary>
        /// A line as a view shows it: what a progress bar wrote before its last carriage return gone (the line as it was left),
        /// terminal colours and cursor moves taken out, then NULs and every other control character, tabs as spaces up to
        /// the next of every eighth column. A line without any of them is given back as it is.
        /// </summary>
        public static string Cleaned(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            bool plain = true;
            foreach (char c in raw)
                if (c < ' ' || c == '\x7f')
                {
                    plain = false;
                    break;
                }
            if (plain) return raw;
            string text = raw.TrimEnd('\r');
            int carriage = text.LastIndexOf('\r');
            if (carriage >= 0) text = text.Substring(carriage + 1);
            if (text.IndexOf('\x1b') >= 0) text = Escapes.Replace(text, string.Empty);
            var kept = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\t') kept.Append(' ', 8 - kept.Length % 8);
                else if (c >= ' ' && c != '\x7f') kept.Append(c);
            }
            return kept.ToString();
        }

        /// <summary>
        /// The end of a log file, read as a step's log keeps it while it runs (<see cref="Add"/>): what is shown of a step whose
        /// lines are not kept (one run before the scripts were last loaded, or on the cluster). At most its last
        /// <paramref name="bytes"/> are read; when there is more before them, the log says so (<see cref="OnlyTheEnd"/>, and
        /// a first line "…"). Throws what reading the file throws.
        /// </summary>
        public static RunLog OfFile(string path, Func<string, LogLineKind?> kindOf = null, int capacity = Kept, int bytes = 128 * 1024)
        {
            var log = new RunLog(capacity);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long from = Math.Max(0, stream.Length - Math.Max(1024, bytes));
                stream.Seek(from, SeekOrigin.Begin);
                using (var reader = new StreamReader(stream, new UTF8Encoding(false), false))
                {
                    if (from > 0)
                    {
                        reader.ReadLine(); // the line reading began within
                        log.Note("…", LogLineKind.Quiet);
                        log.OnlyTheEnd = true;
                    }
                    for (string line = reader.ReadLine(); line != null; line = reader.ReadLine()) log.Add(line, false, kindOf);
                }
            }
            return log;
        }
    }

    /// <summary>
    /// What a line of a step's log is, as RootView reads it whatever the experiment: the marks programs commonly put on an
    /// error ([error], ERROR, FATAL, ROOT's "Error in &lt;…&gt;", a Python traceback, a shell's "command not found", a crash)
    /// and on a warning ([warn], WARNING, ROOT's "Warning in &lt;…&gt;"). Not a bare "error" written any way: "[info] … Time
    /// error (ns)" and "Abort gap" are what runs that end well say. Not the stream a line came on either: ROOT informs on
    /// the error stream.
    /// </summary>
    public static class LogKinds
    {
        private static readonly Regex Error = new Regex(
            @"(?i:\[(?:error|fatal|critical)\])|\b(?:ERROR|FATAL|CRITICAL)\b|^Error in <|^Traceback \(most recent call last\)|(?i:segmentation (?:fault|violation))|command not found|terminate called after throwing|\bException:",
            RegexOptions.CultureInvariant);

        private static readonly Regex Warning = new Regex(@"(?i:\[warn(?:ing)?\])|\bWARN(?:ING)?\b|^Warning in <", RegexOptions.CultureInvariant);

        /// <summary>What a line is: an error, a warning, else plain (never quiet: only the experiment knows a line harmless).</summary>
        public static LogLineKind Of(string line)
        {
            if (string.IsNullOrEmpty(line)) return LogLineKind.Plain;
            if (Error.IsMatch(line)) return LogLineKind.Error;
            return Warning.IsMatch(line) ? LogLineKind.Warning : LogLineKind.Plain;
        }
    }
}
