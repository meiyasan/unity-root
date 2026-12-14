using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RootView.Physics
{
    /// <summary>
    /// An event named in a few words for a list, the most telling first, so that a narrow column cuts the least useful
    /// end: what kind of event it is, its Q², what simulated it ("dis1 · Q² 7.5 · fastsim"); and what a classifier took
    /// a candidate for, with its probability ("dis10 .81"). Its kind is what its file names (the generator's process),
    /// else the processes its particles' statuses say, else the experiment's classes its true kinematics fall in, else
    /// the process those kinematics say, in short ("NC DIS"). Nothing of any one experiment here: the classes and their
    /// names are the experiment's (<see cref="Kinematics.ClassesOf"/>, <see cref="GeneratorStatusCode"/>,
    /// <see cref="VerdictLayout.ClassNames"/>).
    /// </summary>
    public static class EventNames
    {
        /// <summary>What goes between the parts of a name.</summary>
        public const string Separator = " · ";

        /// <summary>The mark of a candidate the classifier rejected, before its class.</summary>
        public const string RejectedMark = "✕";

        /// <summary>
        /// The last part of the source of an event reconstructed here ("… + fastsim + reconstruction"): no simulator, and the
        /// list's R says it already.
        /// </summary>
        public const string ReconstructionPart = "reconstruction";

        /// <summary>The name of an event nothing says anything of.</summary>
        public const string Unnamed = "event";

        /// <summary>
        /// What made an event after its generation, as its source says it after its first " + ", part by part and as
        /// written ("fastsim", "Geant4 11.4.3 FTFP_BERT"), the reconstruction made here left out; none for a source of one part.
        /// </summary>
        public static List<string> MadeBy(string source)
        {
            var parts = new List<string>();
            if (string.IsNullOrEmpty(source)) return parts;
            int plus = source.IndexOf(" + ", StringComparison.Ordinal);
            if (plus < 0) return parts;
            foreach (string part in source.Substring(plus + 3).Split(new[] { " + " }, StringSplitOptions.RemoveEmptyEntries))
            {
                string one = part.Trim();
                if (one.Length > 0 && !string.Equals(one, ReconstructionPart, StringComparison.Ordinal)) parts.Add(one);
            }
            return parts;
        }

        /// <summary>
        /// What simulated an event, in a word, from its source (<see cref="MadeBy"/>): "fastsim"; "G4" for Geant4, whatever
        /// its version and physics list (they are in the tooltip); empty when the source says none.
        /// </summary>
        public static string SimulatorOf(string source)
        {
            List<string> parts = MadeBy(source);
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].StartsWith("Geant4", StringComparison.Ordinal)) parts[i] = "G4";
            return string.Join(" + ", parts);
        }

        /// <summary>
        /// The kind of an event in a word or two: the process its file names (<paramref name="process"/>), else the processes
        /// its particles' statuses say, collision by collision ("dis10 + jpsi"; one of several collisions once, with how
        /// many: "dis1 ×2 + jpsi"), else the experiment's classes its true kinematics fall in (<see cref="Classes"/>:
        /// "dis1/10"), else the process those kinematics say in short (<see cref="Kinematics.ShortName"/>); empty when
        /// nothing says it.
        /// </summary>
        public static string KindOf(string process, IReadOnlyList<string> processes, Kinematics k)
        {
            if (!string.IsNullOrWhiteSpace(process)) return process.Trim();
            string together = Together(processes);
            if (together.Length > 0) return together;
            if (k == null) return string.Empty;
            string classes = Classes(k.Classes);
            return classes.Length > 0 ? classes : k.ShortName;
        }

        // Some collisions' processes in their order, each once with how many when several have it: "dis1 ×2 + jpsi".
        private static string Together(IReadOnlyList<string> processes)
        {
            if (processes == null || processes.Count == 0) return string.Empty;
            var order = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string p in processes)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (counts.TryGetValue(p, out int n)) counts[p] = n + 1;
                else
                {
                    counts[p] = 1;
                    order.Add(p);
                }
            }
            var parts = new List<string>(order.Count);
            foreach (string p in order) parts.Add(counts[p] > 1 ? p + " ×" + counts[p].ToString(CultureInfo.InvariantCulture) : p);
            return string.Join(" + ", parts);
        }

        /// <summary>
        /// Some classes in one word: each after the first without the letters it shares with it before its number, where
        /// only the number differs ("dis1", "dis10" give "dis1/10"); any other in full ("photoprod/dis1").
        /// </summary>
        public static string Classes(IReadOnlyList<string> classes)
        {
            if (classes == null || classes.Count == 0) return string.Empty;
            string first = classes[0] ?? string.Empty;
            int stem = Stem(first);
            var b = new StringBuilder(first);
            for (int i = 1; i < classes.Count; i++)
            {
                string c = classes[i] ?? string.Empty;
                bool sameStem = stem > 0 && Stem(c) == stem && c.Length > stem && string.CompareOrdinal(first, 0, c, 0, stem) == 0;
                b.Append('/').Append(sameStem ? c.Substring(stem) : c);
            }
            return b.ToString();
        }

        // A name's length without the number it ends with ("dis10": 3).
        private static int Stem(string name)
        {
            int n = name.Length;
            while (n > 0 && char.IsDigit(name[n - 1])) n--;
            return n;
        }

        /// <summary>
        /// A name for a list: the event's kind, its Q² when its kinematics are known, then whatever else is said of it (what
        /// simulated it), between <see cref="Separator"/>s: "dis1 · Q² 7.5 · fastsim", "NC DIS · Q² 7.5", "pi+ at 1 GeV/c · G4";
        /// <see cref="Unnamed"/> when nothing says anything.
        /// </summary>
        public static string Named(string kind, Kinematics k, string more)
        {
            var parts = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(kind)) parts.Add(kind.Trim());
            if (k != null && !double.IsNaN(k.Q2)) parts.Add("Q² " + Kinematics.Brief(k.Q2));
            if (!string.IsNullOrWhiteSpace(more)) parts.Add(more.Trim());
            return parts.Count == 0 ? Unnamed : string.Join(Separator, parts);
        }

        /// <summary>
        /// The process of an event its kinematics say, with its classes first when the experiment has some: "dis1 (NC DIS,
        /// Q² 7.5)"; without: "neutral-current DIS (Q² 7.5)". Empty without kinematics.
        /// </summary>
        public static string ProcessSaid(Kinematics k)
        {
            if (k == null) return string.Empty;
            string classes = Classes(k.Classes), q2 = "Q² " + Kinematics.Brief(k.Q2);
            return classes.Length > 0 ? classes + " (" + k.ShortName + ", " + q2 + ")" : k.ProcessName + " (" + q2 + ")";
        }

        /// <summary>A probability in a list, two decimals and no 0 before them: ".81", "1.00"; empty when not known.</summary>
        public static string Probability(double p)
        {
            if (double.IsNaN(p) || double.IsInfinity(p)) return string.Empty;
            string said = p.ToString("0.00", CultureInfo.InvariantCulture);
            return said.StartsWith("0.", StringComparison.Ordinal) ? said.Substring(1) : said;
        }

        /// <summary>
        /// What a classifier took a candidate for, in a list: its class and probability, "dis10 .81"; rejected, its class
        /// after <see cref="RejectedMark"/> ("✕ rho": the probability of a class it gave up on says little); empty without a class.
        /// </summary>
        public static string Found(string name, double probability, bool? accepted)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            if (accepted == false) return RejectedMark + " " + name;
            string p = Probability(probability);
            return p.Length > 0 ? name + " " + p : name;
        }

        /// <summary>A small probability (P(fake)) with the figures that tell it from none: 0.89, 0.0004, 8 × 10⁻⁵; "?" when not known.</summary>
        public static string Odds(double p)
        {
            if (double.IsNaN(p) || double.IsInfinity(p)) return "?";
            if (p >= 0.01 || p <= 0) return p.ToString("0.00", CultureInfo.InvariantCulture);
            if (p >= 1e-4) return p.ToString("0.####", CultureInfo.InvariantCulture);
            return Kinematics.Number(p);
        }

        /// <summary>
        /// The classes the truth says an event is: the process its file names, the processes its statuses say, the classes its
        /// kinematics fall in, each once; with <paramref name="known"/> (a classifier's classes) only those among them, so that
        /// a process named in words is not held against a class.
        /// </summary>
        public static List<string> TrueClasses(string process, IReadOnlyList<string> processes, Kinematics k, IReadOnlyList<string> known)
        {
            var all = new List<string>();
            void Add(string name)
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                string trimmed = name.Trim();
                if (!all.Contains(trimmed)) all.Add(trimmed);
            }
            Add(process);
            if (processes != null) foreach (string p in processes) Add(p);
            if (k != null) foreach (string c in k.Classes) Add(c);
            if (known != null && known.Count > 0) all.RemoveAll(name => !Contains(known, name));
            return all;
        }

        /// <summary>
        /// The classes the truth says an event is (<see cref="TrueClasses"/>), among a layout's: its statuses read with a scheme
        /// and its kinematics worked out afresh with them (<see cref="Truth.ProcessesOf(Event, GeneratorStatusCode, out Kinematics)"/>:
        /// nothing of the event set, not the one event kept), so that any row of a list can be asked.
        /// </summary>
        public static List<string> TrueClassesOf(Event e, GeneratorStatusCode code, VerdictLayout layout)
        {
            if (e == null) return new List<string>();
            IReadOnlyList<string> processes = Truth.ProcessesOf(e, code, out Kinematics k);
            return TrueClasses(e.Header.Process, processes, k, layout?.ClassNames);
        }

        /// <summary>
        /// Whether what a classifier found is what the truth says: 1 when the truth's classes hold it (they can be several,
        /// overlapping samples), -1 when they do not, 0 when the truth names none (or nothing was found).
        /// </summary>
        public static int Agreement(string found, IReadOnlyList<string> truth)
        {
            if (string.IsNullOrEmpty(found) || truth == null || truth.Count == 0) return 0;
            return Contains(truth, found) ? 1 : -1;
        }

        private static bool Contains(IReadOnlyList<string> names, string name)
        {
            for (int i = 0; i < names.Count; i++)
                if (string.Equals(names[i], name, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
