using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace RootView.Physics
{
    /// <summary>
    /// Where an experiment's reconstruction writes what it made of an event, beside its hits and
    /// tracks: the class of physics it took the event for, and which collision each hit belongs to
    /// (a classifier separating collisions laid over one another); and, when it writes it too, the
    /// collision each hit truly belongs to. Collection and field names, as the experiment's event
    /// display says them (<c>EventDisplay.Classifier</c>); nothing of any one experiment here.
    ///
    /// The forms read:
    ///   class:        a collection with one element per event (the first is read), whose field
    ///                 <see cref="ClassField"/> is the class's number and <see cref="ProbabilityField"/>
    ///                 its probability. A field named with a place, "weights[1]", is that number of the
    ///                 field's (from 0): a vector member of numbers, read whole, holds several (an
    ///                 EventHeader's weights, say). Or, with no class field, the collection's numbers are
    ///                 a score for each class, the highest taken (as probabilities if they sum to one,
    ///                 else through a softmax).
    ///   segmentation: a collection with one element per hit, each related to its hit, whose field
    ///                 <see cref="SlotField"/> is the hit's collision: 0 rejected, 1, 2, 3… the first,
    ///                 second, third collision; below 0 the hit was not scored, and is not held (nor is a
    ///                 number above <see cref="Verdict.LargestSlot"/>). A collection of plain numbers, or
    ///                 a field whose elements relate to no hit, is read in the order of the hits of
    ///                 <see cref="SegmentationHits"/>: collection by collection, each one's hits by their
    ///                 number in it.
    ///   truth:        the same forms (<see cref="TruthCollection"/>, <see cref="TruthSlotField"/>): the
    ///                 collision each hit truly belongs to, as the reconstruction numbers its own; 0 none
    ///                 of the candidate's (the background, or a collision the candidate does not list).
    ///   collisions:   the collisions the file lists for the event, in the order the statuses' slots number
    ///                 them (<see cref="GeneratorStatusCode.SlotStep"/>): a number of a field
    ///                 (<see cref="CollisionsCollection"/>, <see cref="CollisionsField"/>: "weights[25]") is how
    ///                 many there are, and after it come two numbers for each in turn, collision 1 first: its
    ///                 time, ns, and what made it, a status without its code (<see cref="CollisionStatusStep"/>).
    /// </summary>
    [Serializable]
    public sealed class VerdictLayout
    {
        /// <summary>What makes the verdict, as the public is told it ("GNN": "Classified by the GNN as …"); empty: "Reconstructed as …".</summary>
        public string Classifier = string.Empty;

        public string ClassCollection = string.Empty;
        /// <summary>The field of the class's number ("physicsClass"), or a number of a field ("weights[0]").</summary>
        public string ClassField = string.Empty;
        /// <summary>The field of the class's probability ("probability"), or a number of a field ("weights[1]").</summary>
        public string ProbabilityField = string.Empty;
        /// <summary>The classes' names, by their number; a number without a name is shown as "class N".</summary>
        public string[] ClassNames = Array.Empty<string>();
        /// <summary>
        /// What each class is, in words, beside its name (<see cref="ClassNames"/>, place for place): "NC DIS, Q² ≥ 10 GeV²" for
        /// "dis10". Said in tooltips only, the lists keep the short names; empty (or shorter than the names): none said.
        /// </summary>
        public string[] ClassTitles = Array.Empty<string>();
        /// <summary>Whether the first class's number is 1 rather than 0.</summary>
        public bool ClassesFromOne;
        /// <summary>P(fake) of the candidate, a number of the class collection ("weights[2]"); empty: not said.</summary>
        public string FakeField = string.Empty;
        /// <summary>How many collisions the classifier predicts, a number of the class collection ("weights[3]"); empty: not said.</summary>
        public string MultiplicityField = string.Empty;
        /// <summary>The predicted number that means "this many or more" (4: four or more); 0: every number exact.</summary>
        public int MultiplicityOrMore;
        /// <summary>Whether the candidate was accepted, a number of the class collection ("weights[4]"): 0 rejected, any other number accepted; empty: not said.</summary>
        public string AcceptedField = string.Empty;
        /// <summary>The segmentation's slot that lumps that collision and every later one (3: "3+"); 0: none.</summary>
        public int SlotOrMore;
        /// <summary>Events that are candidates of time frames: EventHeader.Number = frame × this + candidate. 0: they are not.</summary>
        public int CandidatesPerFrame;

        public string SegmentationCollection = string.Empty;
        public string SlotField = string.Empty;
        /// <summary>For numbers that relate to no hit: the hit collections, in order, whose hits they are of.</summary>
        public string[] SegmentationHits = Array.Empty<string>();

        /// <summary>Where the reconstruction writes each hit's true collision, in the forms of the segmentation; empty if it does not.</summary>
        public string TruthCollection = string.Empty;
        /// <summary>The field of each hit's true collision ("trueSlot", "weights"), as <see cref="SlotField"/> is the segmentation's.</summary>
        public string TruthSlotField = string.Empty;

        /// <summary>
        /// Where the file lists the event's collisions (<see cref="Verdict.ListedCollisions"/>): the collection, whose first element
        /// holds them; empty if it lists none. Collision k of the list is the one a status's slot k names.
        /// </summary>
        public string CollisionsCollection = string.Empty;
        /// <summary>The number of a field that says how many collisions are listed ("weights[25]"): two numbers for each follow it.</summary>
        public string CollisionsField = string.Empty;
        /// <summary>
        /// What a listed collision's second number is multiplied by to be the status of its particles, their code left out
        /// (<see cref="GeneratorStatusCode"/>): 1000 where a status is 1000 × that number + the generator's code; 1, the status itself.
        /// </summary>
        public int CollisionStatusStep = 1;

        /// <summary>What a class is, in words (<see cref="ClassTitles"/>), by its name; empty when the layout says nothing of it.</summary>
        public string TitleOf(string name)
        {
            if (string.IsNullOrEmpty(name) || ClassNames == null || ClassTitles == null) return string.Empty;
            int at = Array.IndexOf(ClassNames, name);
            return at >= 0 && at < ClassTitles.Length ? ClassTitles[at] ?? string.Empty : string.Empty;
        }

        /// <summary>A class's name by its number as the file gives it (<see cref="ClassesFromOne"/> counted): "class N" for a number without one.</summary>
        public string NameOf(int number)
        {
            int index = number - (ClassesFromOne ? 1 : 0);
            string name = ClassNames != null && index >= 0 && index < ClassNames.Length ? ClassNames[index] : null;
            return string.IsNullOrEmpty(name) ? "class " + number.ToString(CultureInfo.InvariantCulture) : name;
        }

        /// <summary>The collections to read from a file for it (what the reader is asked for), each once.</summary>
        public IEnumerable<string> Collections
        {
            get
            {
                var named = new List<string>();
                foreach (string c in new[] { ClassCollection, SegmentationCollection, TruthCollection, CollisionsCollection })
                    if (!string.IsNullOrEmpty(c) && !named.Contains(c))
                    {
                        named.Add(c);
                        yield return c;
                    }
            }
        }
    }

    /// <summary>A collision the file lists for an event (<see cref="VerdictLayout.CollisionsCollection"/>): when it happens and what made it.</summary>
    public readonly struct ListedCollision
    {
        /// <summary>When it happens, ns, as the file lists it.</summary>
        public readonly double Time;
        /// <summary>The status of its particles, their code left out: what made it, for the scheme to read (<see cref="GeneratorStatusCode"/>).</summary>
        public readonly int Status;

        public ListedCollision(double time, int status)
        {
            Time = time;
            Status = status;
        }
    }

    /// <summary>What a reconstruction made of an event (<see cref="VerdictLayout"/>), read from the numbers its file holds.</summary>
    public sealed class Verdict
    {
        /// <summary>The layout of the scene's experiment; null when it has none (then no event has a verdict).</summary>
        public static VerdictLayout Layout;

        /// <summary>The largest collision number held: a number above it is not taken for a collision.</summary>
        public const int LargestSlot = 255;

        /// <summary>The class the event was taken for; empty if the file says none.</summary>
        public string Class = string.Empty;
        /// <summary>That class's number, as the file gives it (<see cref="VerdictLayout.NameOf"/> names it); -1 when it gives none.</summary>
        public int ClassNumber = -1;
        /// <summary>What took it for that (<see cref="VerdictLayout.Classifier"/>); empty if not said.</summary>
        public string By = string.Empty;
        /// <summary>Its probability, 0 to 1; NaN if not known.</summary>
        public double Probability = double.NaN;
        /// <summary>The probability that the candidate is fake, 0 to 1; NaN if not said.</summary>
        public double Fake = double.NaN;
        /// <summary>How many collisions the classifier predicts (<see cref="VerdictLayout.MultiplicityOrMore"/> and more: that many or more); -1 if not said.</summary>
        public int Multiplicity = -1;
        /// <summary>Whether the candidate was accepted; null if not said.</summary>
        public bool? Accepted;
        /// <summary>The collision each hit was put in: 0 rejected, 1, 2, 3…; a hit not in it was not segmented (or not scored).</summary>
        public readonly Dictionary<ItemKey, int> Slots = new Dictionary<ItemKey, int>();
        /// <summary>The collision each hit truly belongs to, as the reconstruction's file says it (<see cref="VerdictLayout.TruthCollection"/>): 0 none of the event's, 1, 2, 3…; a hit not in it, not known.</summary>
        public readonly Dictionary<ItemKey, int> TrueSlots = new Dictionary<ItemKey, int>();
        /// <summary>
        /// What does not add up in numbers read in the order of the hits (<see cref="VerdictLayout.SegmentationHits"/>):
        /// "Segmentation: 7 numbers for 5 hits in order, 2 left over"; empty when there is one number for
        /// each hit, or the numbers relate to their hits. They are read one for each hit as far as both go, so
        /// a hit collection the file lacks (or that was not read) puts every number after it on another hit.
        /// </summary>
        public string Mismatch = string.Empty;

        /// <summary>
        /// Raised once for each file (<see cref="EventHeader.Source"/>) whose numbers in the order of the hits
        /// do not add up (<see cref="Mismatch"/>), the first time a verdict on one of its events finds it: what
        /// was found, and where. The physics assembly cannot log; the editor or player that can says it.
        /// </summary>
        public static event Action<string> Mismatched;

        // The files whose mismatch was said, each with the hit collections it was read against (a layout
        // that names other collections is said again).
        private static readonly HashSet<string> mismatchSaid = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Whether the reconstruction's file gave a class for the event.</summary>
        public bool HasClass => Class.Length > 0;
        /// <summary>Whether the file says which collision hits were put in.</summary>
        public bool HasSegmentation => Slots.Count > 0 || anySlot;
        /// <summary>Whether the file says the true collision of hits too, to hold the segmentation against.</summary>
        public bool HasTrueSlots => TrueSlots.Count > 0 || anyTrue;

        // An indexed verdict (Indexed): each hit's slots by its index in one event, in place of the keys.
        private Event indexedFor;
        private int[] slotAt, trueSlotAt;
        private bool anySlot, anyTrue;

        // The verdicts given to events that are not read from their numbers (Attach).
        private static readonly ConditionalWeakTable<Event, Verdict> attached = new ConditionalWeakTable<Event, Verdict>();

        /// <summary>"Classified by the GNN as DIS (p = 0.87)", or without a classifier named "Reconstructed as: DIS (p = 0.87)"; empty without a class.</summary>
        public string Line => !HasClass ? string.Empty
            : (By.Length > 0 ? "Classified by the " + By + " as " : "Reconstructed as: ") + Class
              + (double.IsNaN(Probability) ? string.Empty : " (p = " + Probability.ToString("0.00", CultureInfo.InvariantCulture) + ")");

        private static Event lastEvent;
        private static VerdictLayout lastLayout;
        private static Verdict last;

        /// <summary>The verdict on an event with the scene's layout; null if there is none (no layout, or none of its collections in the event). Kept for the last event asked about.</summary>
        public static Verdict Of(Event e)
        {
            if (ReferenceEquals(e, lastEvent) && ReferenceEquals(Layout, lastLayout)) return last;
            lastEvent = e;
            lastLayout = Layout;
            return last = Of(e, Layout);
        }

        /// <summary>
        /// The verdict on an event with a layout; null if there is none (no class and no segmentation: a truth
        /// alone is no verdict). Numbers in the order of the hits that are not one for each hit are said once for
        /// the event's file (<see cref="Mismatched"/>).
        /// </summary>
        public static Verdict Of(Event e, VerdictLayout layout)
        {
            if (e != null && attached.TryGetValue(e, out Verdict a)) return layout == null ? null : a;
            EventValues values = e?.Header.Values;
            if (layout == null || values == null || values.Columns.Count == 0) return null;
            var verdict = new Verdict { By = layout.Classifier ?? string.Empty };
            ReadClass(values, layout, verdict);
            List<(ItemKey Key, bool Copy)> inOrder = null; // the hits of SegmentationHits in order, found once for both
            string segmentation = ReadSlots(e, values, layout, layout.SegmentationCollection, layout.SlotField, verdict.Slots, ref inOrder);
            string truth = ReadSlots(e, values, layout, layout.TruthCollection, layout.TruthSlotField, verdict.TrueSlots, ref inOrder);
            verdict.Mismatch = segmentation.Length > 0 && truth.Length > 0 ? segmentation + "; " + truth : segmentation + truth;
            if (!verdict.HasClass && !verdict.HasSegmentation) return null;
            if (verdict.Mismatch.Length > 0) SayMismatch(e, layout, verdict.Mismatch);
            return verdict;
        }

        /// <summary>
        /// A verdict that gives each hit of one event its slots by the hit's index (-1: none), for an event made of others
        /// whose verdicts key their hits by ids that collide (a frame's candidates laid over one another). No class.
        /// </summary>
        public static Verdict Indexed(Event e, string by, int[] slots, int[] trueSlots)
        {
            var verdict = new Verdict { By = by ?? string.Empty, indexedFor = e, slotAt = slots ?? Array.Empty<int>(), trueSlotAt = trueSlots ?? Array.Empty<int>() };
            foreach (int s in verdict.slotAt) verdict.anySlot |= s >= 0;
            foreach (int s in verdict.trueSlotAt) verdict.anyTrue |= s >= 0;
            return verdict;
        }

        /// <summary>Gives an event a verdict of its own, the one <see cref="Of(Event, VerdictLayout)"/> then returns for it with any layout; null takes it back.</summary>
        public static void Attach(Event e, Verdict v)
        {
            if (e == null) return;
            attached.Remove(e);
            if (v != null) attached.Add(e, v);
            if (ReferenceEquals(e, lastEvent)) lastEvent = null;
        }

        /// <summary>
        /// The class an event was taken for, with its probability, P(fake), the collisions predicted and whether it was
        /// accepted, from the class collection's numbers alone: no hit is looked at, so it is cheap enough for every row of
        /// a list. Null when the event's file gives no class (or the event has a verdict of its own without one).
        /// </summary>
        public static Verdict ClassOf(Event e, VerdictLayout layout)
        {
            if (e != null && attached.TryGetValue(e, out Verdict a)) return layout != null && a.HasClass ? a : null;
            EventValues values = e?.Header.Values;
            if (layout == null || values == null || values.Columns.Count == 0) return null;
            var verdict = new Verdict { By = layout.Classifier ?? string.Empty };
            ReadClass(values, layout, verdict);
            return verdict.HasClass ? verdict : null;
        }

        /// <summary>Whether an event's candidate was accepted (true), rejected (false), or not said (null), from the class collection's numbers alone.</summary>
        public static bool? AcceptedOf(Event e, VerdictLayout layout) => AcceptedOf(e?.Header.Values, layout);

        /// <summary>P(fake) of an event's candidate, from the class collection's numbers alone; NaN when not said.</summary>
        public static double FakeOf(Event e, VerdictLayout layout)
        {
            EventValues values = e?.Header.Values;
            if (layout == null || values == null || string.IsNullOrEmpty(layout.FakeField)
                || string.IsNullOrEmpty(layout.ClassCollection) || !values.Has(layout.ClassCollection)) return double.NaN;
            return NumberAt(values, layout.ClassCollection, layout.FakeField);
        }

        private static bool? AcceptedOf(EventValues values, VerdictLayout layout)
        {
            if (layout == null || values == null || string.IsNullOrEmpty(layout.AcceptedField)
                || string.IsNullOrEmpty(layout.ClassCollection) || !values.Has(layout.ClassCollection)) return null;
            double accepted = NumberAt(values, layout.ClassCollection, layout.AcceptedField);
            return double.IsNaN(accepted) || double.IsInfinity(accepted) ? (bool?)null : accepted != 0;
        }

        // Says a mismatch, once for each file and the hit collections it was read against.
        private static void SayMismatch(Event e, VerdictLayout layout, string mismatch)
        {
            string file = string.IsNullOrEmpty(e.Header.Source) ? "an event without a file" : e.Header.Source;
            string collections = string.Join(", ", layout.SegmentationHits);
            lock (mismatchSaid)
                if (!mismatchSaid.Add(file + "\n" + collections)) return;
            Mismatched?.Invoke(string.Format(CultureInfo.InvariantCulture,
                "{0} (entry {1}): {2}. Numbers that relate to no hit are read one for each hit of {3}, in that order, as far as both go: a hit collection the file lacks, or that was not read, puts every number after it on another hit. Said once for the file.",
                file, e.Header.Entry, mismatch, collections));
        }

        /// <summary>
        /// A field as a layout names it: "probability", the field's first number; "weights[1]", the second
        /// number of the field "weights" (from 0). The field's name, and the place of the number in it.
        /// </summary>
        public static string FieldAt(string named, out int place)
        {
            place = 0;
            if (string.IsNullOrEmpty(named)) return string.Empty;
            string field = named.Trim();
            int open = field.LastIndexOf('[');
            if (open <= 0 || field[field.Length - 1] != ']') return field;
            string inside = field.Substring(open + 1, field.Length - open - 2).Trim();
            if (!int.TryParse(inside, NumberStyles.None, CultureInfo.InvariantCulture, out int at)) return field;
            place = at;
            return field.Substring(0, open).TrimEnd();
        }

        // The number a layout names in a collection ("weights[1]"); NaN if the event has none there.
        private static double NumberAt(EventValues values, string collection, string named)
        {
            string field = FieldAt(named, out int place);
            ValueColumn c = values.Find(collection, field);
            return c != null && place < c.Values.Length ? c.Values[place] : double.NaN;
        }

        /// <summary>
        /// The collisions an event's file lists for it (<see cref="VerdictLayout.CollisionsCollection"/>), collision 1 first: the
        /// numbers the statuses' slots give them. Null when the layout names no list or the event holds none, or the numbers there
        /// are not one (a count that is no whole number, or more collisions than numbers follow it); empty when it lists none.
        /// </summary>
        public static IReadOnlyList<ListedCollision> ListedCollisions(Event e, VerdictLayout layout)
        {
            EventValues values = e?.Header.Values;
            if (layout == null || values == null || string.IsNullOrEmpty(layout.CollisionsCollection) || !values.Has(layout.CollisionsCollection)) return null;
            string field = FieldAt(layout.CollisionsField, out int place);
            ValueColumn c = values.Find(layout.CollisionsCollection, field);
            if (c == null || place >= c.Values.Length) return null;
            double count = c.Values[place];
            if (!(count >= 0) || count != Math.Floor(count) || count > (c.Values.Length - place - 1) / 2) return null;
            long step = Math.Max(1, layout.CollisionStatusStep);
            var listed = new List<ListedCollision>((int)count);
            for (int k = 0; k < (int)count; k++)
            {
                double made = c.Values[place + 2 + 2 * k] * step;
                listed.Add(new ListedCollision(c.Values[place + 1 + 2 * k], made >= 0 && made <= int.MaxValue ? (int)Math.Round(made) : -1));
            }
            return listed;
        }

        private static void ReadClass(EventValues values, VerdictLayout layout, Verdict verdict)
        {
            if (string.IsNullOrEmpty(layout.ClassCollection) || !values.Has(layout.ClassCollection)) return;
            if (!string.IsNullOrEmpty(layout.FakeField)) verdict.Fake = NumberAt(values, layout.ClassCollection, layout.FakeField);
            if (!string.IsNullOrEmpty(layout.MultiplicityField))
            {
                double predicted = NumberAt(values, layout.ClassCollection, layout.MultiplicityField);
                if (predicted >= 0 && predicted <= int.MaxValue) verdict.Multiplicity = (int)Math.Round(predicted);
            }
            verdict.Accepted = AcceptedOf(values, layout);
            int number;
            double probability = double.NaN;
            if (!string.IsNullOrEmpty(layout.ClassField))
            {
                double found = NumberAt(values, layout.ClassCollection, layout.ClassField);
                if (double.IsNaN(found) || double.IsInfinity(found) || Math.Abs(found) > int.MaxValue) return;
                number = (int)Math.Round(found);
                if (!string.IsNullOrEmpty(layout.ProbabilityField)) probability = NumberAt(values, layout.ClassCollection, layout.ProbabilityField);
            }
            else
            {
                ValueColumn scores = values.Find(layout.ClassCollection);
                if (scores == null || scores.Values.Length == 0) return;
                (number, probability) = Highest(scores.Values);
            }
            verdict.ClassNumber = number;
            verdict.Class = layout.NameOf(number);
            verdict.Probability = probability;
        }

        /// <summary>The highest of some scores and its probability: as they are if they are probabilities summing to one, else through a softmax.</summary>
        public static (int Index, double Probability) Highest(IReadOnlyList<double> scores)
        {
            int best = 0;
            double sum = 0, most = double.NegativeInfinity;
            bool probabilities = true;
            for (int i = 0; i < scores.Count; i++)
            {
                if (scores[i] > most) { most = scores[i]; best = i; }
                sum += scores[i];
                probabilities &= scores[i] >= 0 && scores[i] <= 1;
            }
            if (probabilities && Math.Abs(sum - 1) < 0.02) return (best, scores[best]);
            double total = 0;
            for (int i = 0; i < scores.Count; i++) total += Math.Exp(scores[i] - most);
            return (best, total > 0 ? 1 / total : double.NaN);
        }

        // A collision number as the file has it, held when it is 0 to LargestSlot: below 0 the hit was not
        // scored; above, or not a number, it is no collision's.
        private static bool Held(double value, out int slot)
        {
            slot = -1;
            if (double.IsNaN(value)) return false;
            double rounded = Math.Round(value);
            if (rounded < 0 || rounded > LargestSlot) return false;
            slot = (int)rounded;
            return true;
        }

        // Each hit's collision number from a collection (the segmentation's, or the truth's): by the hit each
        // element relates to; or, numbers that relate to no hit, one for each hit of SegmentationHits in order.
        // What does not add up in the second form ("Segmentation: 7 numbers for 5 hits in order, 2 left over"), else empty.
        private static string ReadSlots(Event e, EventValues values, VerdictLayout layout, string collection, string field, Dictionary<ItemKey, int> into, ref List<(ItemKey Key, bool Copy)> inOrder)
        {
            if (string.IsNullOrEmpty(collection) || !values.Has(collection)) return string.Empty;
            ValueColumn slots = values.Find(collection, field ?? string.Empty);
            if (slots == null && string.IsNullOrEmpty(field))
            {
                // no field named: the collection's one field, if it has only one
                foreach (ValueColumn c in values.Columns)
                    if (string.Equals(c.Collection, collection, StringComparison.Ordinal))
                    {
                        if (slots != null) return string.Empty;
                        slots = c;
                    }
            }
            if (slots == null) return string.Empty;
            if (slots.Of.Length == slots.Values.Length && slots.Of.Length > 0)
            {
                for (int i = 0; i < slots.Values.Length; i++)
                    if (slots.Of[i].IsValid && Held(slots.Values[i], out int slot)) into[slots.Of[i]] = slot;
                return string.Empty;
            }
            // numbers that relate to no hit: one for each hit of the named collections, in their order
            if (layout.SegmentationHits == null || layout.SegmentationHits.Length == 0) return string.Empty;
            if (inOrder == null) inOrder = HitsInOrder(e, layout.SegmentationHits);
            int count = Math.Min(inOrder.Count, slots.Values.Length);
            bool copies = false;
            for (int i = 0; i < count; i++)
            {
                if (inOrder[i].Copy) copies = true;
                else if (Held(slots.Values[i], out int slot)) into[inOrder[i].Key] = slot;
            }
            // a hit left out as an exact repeat gives its number to the copy kept only when that one has none of its own
            for (int i = 0; copies && i < count; i++)
                if (inOrder[i].Copy && Held(slots.Values[i], out int slot) && !into.ContainsKey(inOrder[i].Key)) into[inOrder[i].Key] = slot;
            int numbers = slots.Values.Length, hits = inOrder.Count;
            if (numbers == hits) return string.Empty;
            return collection + ": " + Counted(numbers, "number") + " for " + Counted(hits, "hit") + " in order, "
                + (numbers > hits ? (numbers - hits).ToString("N0", CultureInfo.InvariantCulture) + " left over" : Counted(hits - numbers, "hit") + " without one");
        }

        // "1 hit", "1,203 hits".
        private static string Counted(int n, string what) => n.ToString("N0", CultureInfo.InvariantCulture) + " " + what + (n == 1 ? string.Empty : "s");

        // The hits of some collections, collection by collection in the order named, each one's by their number in it. A hit
        // left out as an exact repeat of one kept (ExactRepeats) keeps its place, under the key of the one kept, as a copy:
        // the numbers after it stay on their hits.
        private static List<(ItemKey Key, bool Copy)> HitsInOrder(Event e, string[] collections)
        {
            var of = new Dictionary<string, List<long>>(StringComparer.Ordinal);
            foreach (string c in collections)
                if (!string.IsNullOrEmpty(c)) of[c] = new List<long>();
            HitTable hits = e.Hits;
            for (int i = 0; i < hits.Count; i++)
                if (of.TryGetValue(e.CollectionName(ItemKind.Hit, i), out List<long> ids)) ids.Add(hits.Id[i]);
            var keptFor = new Dictionary<(string, long), long>();
            RepeatsLeftOut repeats = e.Header.Repeats;
            for (int k = 0; repeats != null && k < repeats.Count; k++)
                if (of.TryGetValue(repeats.Collection(k), out List<long> ids) && keptFor.TryAdd((repeats.Collection(k), repeats.Id(k)), repeats.KeptId(k)))
                    ids.Add(repeats.Id(k));
            var inOrder = new List<(ItemKey Key, bool Copy)>(hits.Count + keptFor.Count);
            foreach (string c in collections)
            {
                if (string.IsNullOrEmpty(c)) continue;
                List<long> ids = of[c];
                ids.Sort();
                foreach (long id in ids)
                    inOrder.Add(keptFor.Count > 0 && keptFor.TryGetValue((c, id), out long kept)
                        ? (new ItemKey(ItemKind.Hit, c, kept), true)
                        : (new ItemKey(ItemKind.Hit, c, id), false));
            }
            return inOrder;
        }

        /// <summary>The collision a hit of the event was put in: 0 rejected, 1, 2, 3…; -1 if the segmentation does not hold it (or did not score it).</summary>
        public int SlotOf(Event e, int hit) => slotAt != null ? At(slotAt, e, hit) : Find(Slots, e, hit);

        /// <summary>The collision a hit of the event truly belongs to, as the reconstruction's file says it: 0 none of the event's, 1, 2, 3…; -1 if not known.</summary>
        public int TrueSlotOf(Event e, int hit) => trueSlotAt != null ? At(trueSlotAt, e, hit) : Find(TrueSlots, e, hit);

        private int At(int[] slots, Event e, int hit) => ReferenceEquals(e, indexedFor) && (uint)hit < (uint)slots.Length ? slots[hit] : -1;

        private static int Find(Dictionary<ItemKey, int> slots, Event e, int hit)
        {
            if (slots.Count == 0) return -1;
            ItemKey key = ItemKey.Of(e, ItemKind.Hit, hit);
            return key.IsValid && slots.TryGetValue(key, out int slot) ? slot : -1;
        }
    }
}
