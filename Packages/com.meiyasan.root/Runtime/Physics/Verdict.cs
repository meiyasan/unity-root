using System;
using System.Collections.Generic;
using System.Globalization;

namespace RootView.Physics
{
    /// <summary>
    /// Where an experiment's reconstruction writes what it made of an event, beside its hits and
    /// tracks: the class of physics it took the event for, and which collision each hit belongs to
    /// (a classifier separating collisions laid over one another). Collection and field names, as
    /// the experiment's event display says them (<c>EventDisplay.Verdict</c>); nothing of any one
    /// experiment here.
    ///
    /// The forms read:
    ///   class:        a collection with one element per event (the first is read), whose field
    ///                 <see cref="ClassField"/> is the class's number and <see cref="ProbabilityField"/>
    ///                 its probability; or, with no class field, the collection's numbers are a score
    ///                 for each class, the highest taken (as probabilities if they sum to one, else
    ///                 through a softmax).
    ///   segmentation: a collection with one element per hit, each related to its hit, whose field
    ///                 <see cref="SlotField"/> is the hit's collision: 0 rejected, 1, 2, 3… the first,
    ///                 second, third collision. A collection of plain numbers relates to no hit: it
    ///                 is read in the order of the hits of <see cref="SegmentationHits"/>.
    /// </summary>
    [Serializable]
    public sealed class VerdictLayout
    {
        /// <summary>What makes the verdict, as the public is told it ("GNN": "Classified by the GNN as …"); empty: "Reconstructed as …".</summary>
        public string Classifier = string.Empty;

        public string ClassCollection = string.Empty;
        public string ClassField = string.Empty;
        public string ProbabilityField = string.Empty;
        /// <summary>The classes' names, by their number; a number without a name is shown as "class N".</summary>
        public string[] ClassNames = Array.Empty<string>();
        /// <summary>Whether the first class's number is 1 rather than 0.</summary>
        public bool ClassesFromOne;

        public string SegmentationCollection = string.Empty;
        public string SlotField = string.Empty;
        /// <summary>For a segmentation of plain numbers: the hit collections, in order, whose hits its numbers are of.</summary>
        public string[] SegmentationHits = Array.Empty<string>();

        /// <summary>The collections to read from a file for it (what the reader is asked for).</summary>
        public IEnumerable<string> Collections
        {
            get
            {
                if (!string.IsNullOrEmpty(ClassCollection)) yield return ClassCollection;
                if (!string.IsNullOrEmpty(SegmentationCollection)) yield return SegmentationCollection;
            }
        }
    }

    /// <summary>What a reconstruction made of an event (<see cref="VerdictLayout"/>), read from the numbers its file holds.</summary>
    public sealed class Verdict
    {
        /// <summary>The layout of the scene's experiment; null when it has none (then no event has a verdict).</summary>
        public static VerdictLayout Layout;

        /// <summary>The class the event was taken for; empty if the file says none.</summary>
        public string Class = string.Empty;
        /// <summary>What took it for that (<see cref="VerdictLayout.Classifier"/>); empty if not said.</summary>
        public string By = string.Empty;
        /// <summary>Its probability, 0 to 1; NaN if not known.</summary>
        public double Probability = double.NaN;
        /// <summary>The collision each hit was put in: 0 rejected, 1, 2, 3…; a hit not in it was not segmented.</summary>
        public readonly Dictionary<ItemKey, int> Slots = new Dictionary<ItemKey, int>();

        public bool HasClass => Class.Length > 0;
        public bool HasSegmentation => Slots.Count > 0;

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

        /// <summary>The verdict on an event with a layout; null if there is none.</summary>
        public static Verdict Of(Event e, VerdictLayout layout)
        {
            EventValues values = e?.Header.Values;
            if (layout == null || values == null || values.Columns.Count == 0) return null;
            var verdict = new Verdict { By = layout.Classifier ?? string.Empty };
            ReadClass(values, layout, verdict);
            ReadSegmentation(e, values, layout, verdict);
            return verdict.HasClass || verdict.HasSegmentation ? verdict : null;
        }

        private static void ReadClass(EventValues values, VerdictLayout layout, Verdict verdict)
        {
            if (string.IsNullOrEmpty(layout.ClassCollection) || !values.Has(layout.ClassCollection)) return;
            int number;
            double probability = double.NaN;
            if (!string.IsNullOrEmpty(layout.ClassField))
            {
                ValueColumn classes = values.Find(layout.ClassCollection, layout.ClassField);
                if (classes == null || classes.Values.Length == 0) return;
                number = (int)Math.Round(classes.Values[0]);
                ValueColumn p = string.IsNullOrEmpty(layout.ProbabilityField) ? null : values.Find(layout.ClassCollection, layout.ProbabilityField);
                if (p != null && p.Values.Length > 0) probability = p.Values[0];
            }
            else
            {
                ValueColumn scores = values.Find(layout.ClassCollection);
                if (scores == null || scores.Values.Length == 0) return;
                (number, probability) = Highest(scores.Values);
            }
            int index = number - (layout.ClassesFromOne ? 1 : 0);
            string name = layout.ClassNames != null && index >= 0 && index < layout.ClassNames.Length ? layout.ClassNames[index] : null;
            verdict.Class = string.IsNullOrEmpty(name) ? "class " + number.ToString(CultureInfo.InvariantCulture) : name;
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

        private static void ReadSegmentation(Event e, EventValues values, VerdictLayout layout, Verdict verdict)
        {
            if (string.IsNullOrEmpty(layout.SegmentationCollection) || !values.Has(layout.SegmentationCollection)) return;
            ValueColumn slots = values.Find(layout.SegmentationCollection, layout.SlotField ?? string.Empty);
            if (slots == null && string.IsNullOrEmpty(layout.SlotField))
            {
                // no field named: the collection's one field, if it has only one
                foreach (ValueColumn c in values.Columns)
                    if (string.Equals(c.Collection, layout.SegmentationCollection, StringComparison.Ordinal))
                    {
                        if (slots != null) return;
                        slots = c;
                    }
            }
            if (slots == null) return;
            if (slots.Of.Length == slots.Values.Length && slots.Of.Length > 0)
            {
                for (int i = 0; i < slots.Values.Length; i++)
                    if (slots.Of[i].IsValid) verdict.Slots[slots.Of[i]] = Math.Max(0, (int)Math.Round(slots.Values[i]));
                return;
            }
            // plain numbers: one for each hit of the named collections, in their order
            if (layout.SegmentationHits == null || layout.SegmentationHits.Length == 0) return;
            HitTable hits = e.Hits;
            int at = 0;
            foreach (string collection in layout.SegmentationHits)
            {
                var ofCollection = new List<(long Id, int Index)>();
                for (int i = 0; i < hits.Count; i++)
                    if (string.Equals(e.CollectionName(ItemKind.Hit, i), collection, StringComparison.Ordinal)) ofCollection.Add((hits.Id[i], i));
                ofCollection.Sort((a, b) => a.Id.CompareTo(b.Id));
                foreach ((long id, int _) in ofCollection)
                {
                    if (at >= slots.Values.Length) return;
                    verdict.Slots[new ItemKey(ItemKind.Hit, collection, id)] = Math.Max(0, (int)Math.Round(slots.Values[at++]));
                }
            }
        }

        /// <summary>The collision a hit of the event was put in: 0 rejected, 1, 2, 3…; -1 if the segmentation does not hold it.</summary>
        public int SlotOf(Event e, int hit)
        {
            ItemKey key = ItemKey.Of(e, ItemKind.Hit, hit);
            return key.IsValid && Slots.TryGetValue(key, out int slot) ? slot : -1;
        }
    }
}
