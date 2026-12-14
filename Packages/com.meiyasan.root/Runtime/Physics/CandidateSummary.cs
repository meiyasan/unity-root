using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RootView.Physics
{
    /// <summary>
    /// What a classifier made of the candidates of one time frame, kept on an event that is none of them: a collision fired
    /// and reconstructed here, whose frame the classifier's step wrote to a file of its own beside the reconstruction. For
    /// each candidate: its class and probability, P(fake), the collisions it predicts, whether it was accepted, how many of
    /// its hits it scored and how many of those it put in a collision, and how many collisions the file lists for it; and
    /// which candidate is the event's own (<see cref="Choose"/>).
    ///
    /// Kept in the event's numbers (<see cref="EventHeader.Values"/>) under a collection of its own (<see cref="Collection"/>),
    /// so that it is saved with the event as its file's numbers are; never under the layout's collections. Under the class
    /// collection the event would be taken for a candidate of a time frame (<see cref="FrameOverlay.TryFrameOf"/>), and under
    /// the segmentation's the candidates' numbers for each hit would be put on its hits, which are another reconstruction's.
    /// </summary>
    public sealed class CandidateSummary
    {
        /// <summary>The collection of the event's numbers a summary is kept under: RootView's own, no file's.</summary>
        public const string Collection = "RootView.Candidates";

        /// <summary>One candidate of the frame, as the classifier's file says it.</summary>
        public sealed class Candidate
        {
            /// <summary>Its number in its frame (EventHeader.Number = frame × candidates per frame + this).</summary>
            public int Number;
            /// <summary>Its class's number as the file gives it; -1 when it gives none.</summary>
            public int ClassNumber = -1;
            /// <summary>Its class's name (<see cref="VerdictLayout.NameOf"/>); empty when the file gives none.</summary>
            public string Class = string.Empty;
            /// <summary>The probability of that class, 0 to 1; NaN if not said.</summary>
            public double Probability = double.NaN;
            /// <summary>P(fake), 0 to 1; NaN if not said.</summary>
            public double Fake = double.NaN;
            /// <summary>How many collisions the classifier predicts for it; -1 if not said.</summary>
            public int Multiplicity = -1;
            /// <summary>Whether it was accepted; null if not said.</summary>
            public bool? Accepted;
            /// <summary>How many of its hits the segmentation scored (put in a collision or rejected).</summary>
            public int Hits;
            /// <summary>How many of those it put in a collision.</summary>
            public int Kept;
            /// <summary>How many collisions the file lists for it (<see cref="Verdict.ListedCollisions"/>).</summary>
            public int Listed;

            /// <summary>Whether the classifier gave it a class.</summary>
            public bool HasClass => Class.Length > 0;
            /// <summary>"c8".</summary>
            public string Name => "c" + Number.ToString(CultureInfo.InvariantCulture);
            /// <summary>What the classifier took it for, in a list: "dis10 .81", "✕ rho" (<see cref="EventNames.Found"/>).</summary>
            public string Short => EventNames.Found(Class, Probability, Accepted);
        }

        /// <summary>The frame the candidates are of.</summary>
        public long Frame;
        /// <summary>What classified them (<see cref="VerdictLayout.Classifier"/>: "GNN"); empty if not said.</summary>
        public string By = string.Empty;
        /// <summary>The number of collisions predicted that means "that many or more" (<see cref="VerdictLayout.MultiplicityOrMore"/>); 0: none.</summary>
        public int OrMore;
        /// <summary>The frame's candidates, by their number.</summary>
        public readonly List<Candidate> Candidates = new List<Candidate>();
        /// <summary>The event's own candidate, its place in <see cref="Candidates"/>; -1: none (<see cref="Choose"/>).</summary>
        public int Chosen = -1;

        /// <summary>The event's own candidate; null when none is (<see cref="Choose"/>).</summary>
        public Candidate Own => Chosen >= 0 && Chosen < Candidates.Count ? Candidates[Chosen] : null;

        /// <summary>How many of the candidates the file lists a collision for: those that hold one.</summary>
        public int Holding
        {
            get
            {
                int n = 0;
                foreach (Candidate c in Candidates)
                    if (c.Listed > 0) n++;
                return n;
            }
        }

        /// <summary>
        /// The summary of some candidates as a file holds them, with a layout: those of the first one's frame, by their number;
        /// null when there is none, or no layout. Each candidate's class, probability, P(fake), collisions predicted and accepted
        /// from its class collection, its hits from its segmentation, its collisions from the file's list.
        /// </summary>
        public static CandidateSummary Of(IReadOnlyList<Event> candidates, VerdictLayout layout)
        {
            if (candidates == null || layout == null) return null;
            int k = layout.CandidatesPerFrame;
            var summary = new CandidateSummary { By = layout.Classifier ?? string.Empty, OrMore = layout.MultiplicityOrMore };
            bool framed = false;
            foreach (Event e in candidates)
            {
                if (e == null || e.IsEmpty) continue;
                long number = e.Header.Number;
                long frame = k > 0 && number >= 0 ? number / k : 0;
                if (!framed)
                {
                    summary.Frame = frame;
                    framed = true;
                }
                else if (frame != summary.Frame) continue;
                var one = new Candidate { Number = k > 0 && number >= 0 ? (int)(number % k) : summary.Candidates.Count };
                Verdict v = Verdict.Of(e, layout);
                if (v != null)
                {
                    one.ClassNumber = v.HasClass ? v.ClassNumber : -1;
                    one.Class = v.Class;
                    one.Probability = v.Probability;
                    one.Fake = v.Fake;
                    one.Multiplicity = v.Multiplicity;
                    one.Accepted = v.Accepted;
                    foreach (KeyValuePair<ItemKey, int> slot in v.Slots)
                    {
                        one.Hits++;
                        if (slot.Value >= 1) one.Kept++;
                    }
                }
                one.Listed = Verdict.ListedCollisions(e, layout)?.Count ?? 0;
                summary.Candidates.Add(one);
            }
            if (summary.Candidates.Count == 0) return null;
            summary.Candidates.Sort((a, b) => a.Number.CompareTo(b.Number));
            summary.Chosen = Choose(summary.Candidates);
            return summary;
        }

        /// <summary>
        /// Which candidate is the event's own, its place; -1 when none is. Of those the classifier gave a class and the file
        /// lists a collision for, the one that put the most of its hits in a collision (on a tie, the more probable class);
        /// when none lists one, the accepted candidate of the most probable class.
        /// </summary>
        public static int Choose(IReadOnlyList<Candidate> candidates)
        {
            if (candidates == null) return -1;
            int best = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                Candidate c = candidates[i];
                if (c == null || !c.HasClass || c.Listed < 1) continue;
                if (best < 0 || c.Kept > candidates[best].Kept || (c.Kept == candidates[best].Kept && More(c.Probability, candidates[best].Probability))) best = i;
            }
            if (best >= 0) return best;
            for (int i = 0; i < candidates.Count; i++)
            {
                Candidate c = candidates[i];
                if (c == null || !c.HasClass || c.Accepted != true) continue;
                if (best < 0 || More(c.Probability, candidates[best].Probability)) best = i;
            }
            return best;
        }

        // Whether a probability is more than another, one not known less than any.
        private static bool More(double a, double b) => !double.IsNaN(a) && (double.IsNaN(b) || a > b);

        // The fields it is kept in, under Collection: the frame and the own candidate's number (one number each), then one
        // number per candidate in each of the others.
        private const string FrameField = "frame", ChosenField = "chosen", NumberField = "number", ClassField = "class", ProbabilityField = "p",
            FakeField = "fake", MultiplicityField = "multiplicity", AcceptedField = "accepted", HitsField = "hits", KeptField = "kept", ListedField = "listed";

        /// <summary>The summary as numbers of an event (<see cref="Collection"/>): what <see cref="Of(Event, VerdictLayout)"/> reads back.</summary>
        public IReadOnlyList<ValueColumn> Columns()
        {
            int n = Candidates.Count;
            double[] Each(Func<Candidate, double> of)
            {
                var values = new double[n];
                for (int i = 0; i < n; i++) values[i] = of(Candidates[i]);
                return values;
            }
            ValueColumn Column(string field, double[] values) => new ValueColumn { Collection = Collection, Field = field, Values = values };
            return new[]
            {
                Column(FrameField, new double[] { Frame }),
                Column(ChosenField, new double[] { Own?.Number ?? -1 }),
                Column(NumberField, Each(c => c.Number)),
                Column(ClassField, Each(c => c.ClassNumber >= 0 ? c.ClassNumber : double.NaN)),
                Column(ProbabilityField, Each(c => c.Probability)),
                Column(FakeField, Each(c => c.Fake)),
                Column(MultiplicityField, Each(c => c.Multiplicity)),
                Column(AcceptedField, Each(c => c.Accepted.HasValue ? (c.Accepted.Value ? 1 : 0) : double.NaN)),
                Column(HitsField, Each(c => c.Hits)),
                Column(KeptField, Each(c => c.Kept)),
                Column(ListedField, Each(c => c.Listed)),
            };
        }

        /// <summary>Whether an event holds a summary of candidates.</summary>
        public static bool Holds(Event e) => e?.Header.Values != null && e.Header.Values.Has(Collection);

        /// <summary>
        /// The summary an event holds (<see cref="Columns"/>), its classes named with a layout (null: "class N"); null when it
        /// holds none, or its numbers are not one.
        /// </summary>
        public static CandidateSummary Of(Event e, VerdictLayout layout)
        {
            EventValues values = e?.Header.Values;
            if (values == null || !values.Has(Collection)) return null;
            double[] numbers = values.Find(Collection, NumberField)?.Values;
            if (numbers == null || numbers.Length == 0) return null;
            double At(string field, int i)
            {
                double[] column = values.Find(Collection, field)?.Values;
                return column != null && i < column.Length ? column[i] : double.NaN;
            }
            var summary = new CandidateSummary { By = layout?.Classifier ?? string.Empty, OrMore = layout?.MultiplicityOrMore ?? 0 };
            double frame = At(FrameField, 0), chosen = At(ChosenField, 0);
            summary.Frame = double.IsNaN(frame) ? 0 : (long)frame;
            for (int i = 0; i < numbers.Length; i++)
            {
                double cls = At(ClassField, i), multiplicity = At(MultiplicityField, i), accepted = At(AcceptedField, i);
                var one = new Candidate
                {
                    Number = (int)numbers[i],
                    ClassNumber = double.IsNaN(cls) ? -1 : (int)Math.Round(cls),
                    Probability = At(ProbabilityField, i),
                    Fake = At(FakeField, i),
                    Multiplicity = double.IsNaN(multiplicity) ? -1 : (int)Math.Round(multiplicity),
                    Accepted = double.IsNaN(accepted) ? (bool?)null : accepted != 0,
                    Hits = Whole(At(HitsField, i)),
                    Kept = Whole(At(KeptField, i)),
                    Listed = Whole(At(ListedField, i)),
                };
                if (one.ClassNumber >= 0)
                    one.Class = layout != null ? layout.NameOf(one.ClassNumber) : "class " + one.ClassNumber.ToString(CultureInfo.InvariantCulture);
                summary.Candidates.Add(one);
                if (!double.IsNaN(chosen) && one.Number == (int)chosen) summary.Chosen = i;
            }
            return summary;
        }

        private static int Whole(double v) => double.IsNaN(v) || v < 0 ? 0 : (int)Math.Round(v);

        /// <summary>
        /// The event's own candidate in a line, for a status: "GNN: dis10 (p = 0.81)", then ✓ when the truth says that
        /// class (<paramref name="agrees"/> 1), ✗ when it says another (-1), nothing when it says none (0).
        /// </summary>
        public string Line(int agrees)
        {
            string by = By.Length > 0 ? By : "Classifier";
            Candidate own = Own;
            if (own == null) return by + ": no candidate of its own";
            var said = new List<string>();
            if (!double.IsNaN(own.Probability)) said.Add("p = " + own.Probability.ToString("0.00", CultureInfo.InvariantCulture));
            if (own.Accepted == false) said.Add("rejected");
            return by + ": " + own.Class + (said.Count > 0 ? " (" + string.Join(", ", said) + ")" : string.Empty)
                   + (agrees > 0 ? " ✓" : agrees < 0 ? " ✗" : string.Empty);
        }

        /// <summary>
        /// A candidate in a line: "c8: dis10 (p = 0.81), P(fake) 0.0004, 1 collision predicted, accepted; 670 of its 670
        /// hits scored put in a collision, 1 collision listed".
        /// </summary>
        public string Said(Candidate c)
        {
            if (c == null) return string.Empty;
            var b = new StringBuilder(c.Name).Append(": ").Append(c.HasClass ? c.Class : "no class");
            if (c.HasClass && !double.IsNaN(c.Probability)) b.Append(" (p = ").Append(c.Probability.ToString("0.00", CultureInfo.InvariantCulture)).Append(')');
            if (!double.IsNaN(c.Fake)) b.Append(", P(fake) ").Append(EventNames.Odds(c.Fake));
            if (c.Multiplicity >= 0) b.Append(", ").Append(Predicted(c.Multiplicity)).Append(" predicted");
            if (c.Accepted.HasValue) b.Append(c.Accepted.Value ? ", accepted" : ", rejected");
            if (c.Hits > 0) b.Append("; ").Append(c.Kept.ToString("N0", CultureInfo.InvariantCulture)).Append(" of its ").Append(c.Hits.ToString("N0", CultureInfo.InvariantCulture)).Append(" hits scored put in a collision");
            if (c.Listed > 0) b.Append(c.Hits > 0 ? ", " : "; ").Append(c.Listed == 1 ? "1 collision listed" : c.Listed.ToString(CultureInfo.InvariantCulture) + " collisions listed");
            return b.ToString();
        }

        // "1 collision", "4 or more collisions".
        private string Predicted(int n) =>
            n.ToString(CultureInfo.InvariantCulture) + (OrMore > 0 && n >= OrMore ? " or more collisions" : n == 1 ? " collision" : " collisions");

        /// <summary>
        /// The summary in full, a line each, for a tooltip: what the classifier took the event for (with the class's title from
        /// the layout), its own candidate, <paramref name="truth"/> (the caller's line on what the truth says, if any), then
        /// the frame's other candidates.
        /// </summary>
        public string Tooltip(string truth, VerdictLayout layout)
        {
            var lines = new List<string>();
            string by = By.Length > 0 ? "the " + By : "the classifier";
            Candidate own = Own;
            if (own == null) lines.Add("None of the " + Candidates.Count.ToString(CultureInfo.InvariantCulture) + " candidates " + by + " found in the frame is this collision's: none it gave a class lists a collision, and none of them is accepted.");
            else
            {
                string title = layout?.TitleOf(own.Class) ?? string.Empty;
                lines.Add("Classified by " + by + " as " + own.Class + (title.Length > 0 ? " (" + title + ")" : string.Empty)
                          + (double.IsNaN(own.Probability) ? string.Empty : ", p = " + own.Probability.ToString("0.00", CultureInfo.InvariantCulture))
                          + (double.IsNaN(own.Fake) ? string.Empty : "; P(fake) " + EventNames.Odds(own.Fake))
                          + (own.Multiplicity >= 0 ? ", " + Predicted(own.Multiplicity) + " predicted" : string.Empty)
                          + (own.Accepted.HasValue ? own.Accepted.Value ? ", accepted." : ", rejected." : "."));
                lines.Add("Its candidate: " + own.Name + " of the " + Candidates.Count.ToString(CultureInfo.InvariantCulture) + " of frame " + Frame.ToString(CultureInfo.InvariantCulture)
                          + (own.Listed > 0 ? ", the one that put the most of its hits in a collision the file lists" : ", accepted, the most probable (none lists a collision)")
                          + (own.Hits > 0 ? " (" + own.Kept.ToString("N0", CultureInfo.InvariantCulture) + " of its " + own.Hits.ToString("N0", CultureInfo.InvariantCulture) + " hits scored)." : "."));
            }
            if (!string.IsNullOrEmpty(truth)) lines.Add(truth);
            bool others = false;
            foreach (Candidate c in Candidates)
            {
                if (ReferenceEquals(c, own)) continue;
                if (!others)
                {
                    lines.Add(own != null ? "The frame's other candidates:" : "The frame's candidates:");
                    others = true;
                }
                lines.Add(Said(c));
            }
            return string.Join("\n", lines);
        }
    }
}
