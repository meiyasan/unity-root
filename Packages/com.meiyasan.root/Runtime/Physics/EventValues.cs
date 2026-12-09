using System;
using System.Collections.Generic;

namespace RootView.Physics
{
    /// <summary>
    /// An item named so that it is found again whatever was kept of the event: its kind, its
    /// collection and its number there (<see cref="ItemTable.Id"/>), not its place in a table, which
    /// changes when a stage is left out or two events are laid together.
    /// </summary>
    public readonly struct ItemKey : IEquatable<ItemKey>
    {
        public readonly ItemKind Kind;
        public readonly string Collection;
        public readonly long Id;

        public ItemKey(ItemKind kind, string collection, long id)
        {
            Kind = kind;
            Collection = collection ?? string.Empty;
            Id = id;
        }

        public static readonly ItemKey None = new ItemKey(ItemKind.Particle, string.Empty, -1);
        public bool IsValid => Id >= 0 && Collection.Length > 0;

        /// <summary>The key of an item of an event.</summary>
        public static ItemKey Of(Event e, ItemKind kind, int index) =>
            e == null || index < 0 || index >= e.Count(kind) ? None : new ItemKey(kind, e.CollectionName(kind, index), e.Table(kind).Id[index]);

        public bool Equals(ItemKey other) => Kind == other.Kind && Id == other.Id && string.Equals(Collection, other.Collection, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is ItemKey other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 397) ^ Id.GetHashCode() ^ (Collection?.GetHashCode() ?? 0);
        public override string ToString() => IsValid ? $"{Collection}[{Id}]" : "none";
    }

    /// <summary>
    /// One field of numbers of a collection a file holds beside what is drawn: the scores and labels
    /// a reconstruction adds (a classifier's verdict on the event, a label on each hit), kept as they
    /// are, one number per element, with the item each element is about when it relates to one. Or
    /// a vector member of numbers, whole (an EventHeader's weights): every number of the event, the
    /// elements' ranges one after another, about no item.
    /// What they mean is said elsewhere (<see cref="Verdict"/>): the file only gives the numbers.
    /// </summary>
    public sealed class ValueColumn
    {
        /// <summary>The collection's name in the file ("Segmentation").</summary>
        public string Collection = string.Empty;
        /// <summary>The field ("slot", "position.x") or the vector member ("weights"); empty for a collection of plain numbers.</summary>
        public string Field = string.Empty;
        public double[] Values = Array.Empty<double>();
        /// <summary>The item each element is about, as many as <see cref="Values"/>; empty when the elements relate to none.</summary>
        public ItemKey[] Of = Array.Empty<ItemKey>();
    }

    /// <summary>The numbers an event's file holds beside what is drawn (<see cref="ValueColumn"/>); none for most events.</summary>
    public sealed class EventValues
    {
        public static readonly EventValues None = new EventValues(Array.Empty<ValueColumn>());

        public IReadOnlyList<ValueColumn> Columns { get; }

        public EventValues(IReadOnlyList<ValueColumn> columns) => Columns = columns ?? Array.Empty<ValueColumn>();

        /// <summary>A collection's field; null if the event has none of that name. An empty field: the collection's plain numbers.</summary>
        public ValueColumn Find(string collection, string field = "")
        {
            foreach (ValueColumn c in Columns)
                if (string.Equals(c.Collection, collection, StringComparison.Ordinal) && string.Equals(c.Field, field ?? string.Empty, StringComparison.Ordinal))
                    return c;
            return null;
        }

        /// <summary>Whether the event has a collection of that name, any of its fields.</summary>
        public bool Has(string collection)
        {
            foreach (ValueColumn c in Columns)
                if (string.Equals(c.Collection, collection, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
