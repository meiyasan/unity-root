using System;
using System.Collections.Generic;

namespace RootView.Physics
{
    /// <summary>
    /// What a collection of an event is, beside what its type says, as the experiment's display declares it
    /// (<see cref="CollectionRoles"/>).
    /// </summary>
    public enum CollectionRole : byte
    {
        /// <summary>What its type says: the simulation, or what the reconstruction made.</summary>
        Own = 0,
        /// <summary>
        /// A step of the reconstruction on its way, kept in its output: neither the simulation nor its result (light
        /// attenuated along fibres, photo-electrons counted, hits processed before digitisation, particle flow's
        /// intermediate clusters).
        /// </summary>
        Step = 1,
        /// <summary>
        /// The reconstruction's result again, in another form or by another route: hits merged into coarser cells or
        /// split into finer ones, tracks before their filter or seeded from the truth, a part's clusters merged into
        /// another collection. Drawn with the rest, it lays the same things over one another.
        /// </summary>
        Repeat = 2,
    }

    /// <summary>
    /// What each collection of an event is, as the experiment's display declares it (the package asks nothing of a
    /// name itself). Its role (<see cref="CollectionRole"/>): a step of the reconstruction or a repeat of what another
    /// collection holds is off until the user switches it on (<see cref="EventFilter.PassesCollection"/>,
    /// <see cref="EventFilter.ShownCollections"/>) and marked so in the lists of collections; what judges or draws the
    /// reconstruction can leave it aside (a step's hits are not the ground truth, a repeat draws nothing twice). And,
    /// by collection of simulated hits, a sampling calorimeter's sampling fraction: its sensitive layers take that
    /// share of a shower's energy, which a simulated hit holds, while the reconstruction calibrates its hits back to
    /// the whole shower — a simulated hit's energy over the fraction compares with the reconstructed hits'. And, by
    /// collection of hits, the bits of their cell ids that name the cell they are read out in
    /// (<see cref="ReadoutMask"/>): what a reconstructed hit's cell is compared with.
    /// </summary>
    public static class CollectionRoles
    {
        private static Func<string, CollectionRole> roleOf;
        private static Func<string, double> samplingFractionOf;
        private static Func<string, ulong> readoutMaskOf;
        private static int version; // the declaration of roles, counted up each time it is another

        /// <summary>
        /// The role of each collection, by its name, as the experiment's display says it (it sets it when switched on,
        /// lets it go when switched off). Null: every collection is its own, and nothing is left off at first. Another
        /// raises <see cref="Changed"/>.
        /// </summary>
        public static Func<string, CollectionRole> RoleOf
        {
            get => roleOf;
            set
            {
                if (Equals(roleOf, value)) return;
                roleOf = value;
                version++;
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// The sampling fraction of each collection of simulated hits, by its name, as the experiment's display says
        /// it. Null: 1 for every collection. Another raises <see cref="Changed"/>.
        /// </summary>
        public static Func<string, double> SamplingFractionOf
        {
            get => samplingFractionOf;
            set
            {
                if (Equals(samplingFractionOf, value)) return;
                samplingFractionOf = value;
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// The bits of each collection's cell ids that name the cell its hits are read out in, by its name, as the
        /// experiment's display says it: a simulated hit's cell id can name something finer that the readout leaves
        /// out (a fibre within the cell, a place along it), in bits a reconstructed hit's cell id does not have. Null:
        /// every bit, for every collection. Another raises <see cref="Changed"/>.
        /// </summary>
        public static Func<string, ulong> ReadoutMaskOf
        {
            get => readoutMaskOf;
            set
            {
                if (Equals(readoutMaskOf, value)) return;
                readoutMaskOf = value;
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// Raised when the roles, the sampling fractions or the readout cells declared are others: whatever was worked
        /// out with them (the reconstruction's judgement, counts, towers) is to be worked out again.
        /// </summary>
        public static event Action Changed;

        /// <summary>Whether the experiment declares roles (<see cref="RoleOf"/>): only then can a collection be off at first.</summary>
        public static bool Declared => roleOf != null;

        /// <summary>A collection's role, by its name: its own when nothing says otherwise.</summary>
        public static CollectionRole Of(string collection)
        {
            Func<string, CollectionRole> said = roleOf;
            if (said == null || string.IsNullOrEmpty(collection)) return CollectionRole.Own;
            CollectionRole role = said(collection);
            return role == CollectionRole.Step || role == CollectionRole.Repeat ? role : CollectionRole.Own;
        }

        /// <summary>Whether a collection is off until the user switches it on: a step of the reconstruction, or a repeat.</summary>
        public static bool OffAtFirst(string collection) => Of(collection) != CollectionRole.Own;

        /// <summary>
        /// The sampling fraction of a collection of simulated hits, by its name: what its display declares, within
        /// (0, 1]; else 1 (nothing declared, a collection that is not a sampling calorimeter's, a value that cannot be one).
        /// </summary>
        public static double SamplingFraction(string collection)
        {
            Func<string, double> said = samplingFractionOf;
            if (said == null || string.IsNullOrEmpty(collection)) return 1;
            double fraction = said(collection);
            return fraction > 0 && fraction <= 1 ? fraction : 1;
        }

        /// <summary>
        /// The bits of a collection's cell ids that name the cell its hits are read out in, by its name
        /// (<see cref="ReadoutMaskOf"/>): a hit's cell id and these bits is its readout cell, what the cells of
        /// simulated and reconstructed hits are compared by. Every bit when nothing is declared (or 0, which names no
        /// cell).
        /// </summary>
        public static ulong ReadoutMask(string collection)
        {
            Func<string, ulong> said = readoutMaskOf;
            if (said == null || string.IsNullOrEmpty(collection)) return ulong.MaxValue;
            ulong mask = said(collection);
            return mask != 0 ? mask : ulong.MaxValue;
        }

        // The roles of the last event asked about, by the index of its collections, with the declaration they were
        // asked of: wanted for every item a filter passes. One reference, written whole.
        private sealed class OfEvent
        {
            public WeakReference<Event> Event;
            public int Version;
            public CollectionRole[] Roles;
        }

        private static OfEvent last;

        /// <summary>The roles of an event's collections, by their index (<see cref="Event.Collections"/>), asked once for the event.</summary>
        public static IReadOnlyList<CollectionRole> In(Event e)
        {
            if (e == null) return Array.Empty<CollectionRole>();
            OfEvent known = last;
            if (known != null && known.Version == version && known.Event.TryGetTarget(out Event was) && ReferenceEquals(was, e)) return known.Roles;
            var roles = new CollectionRole[e.Collections.Count];
            for (int c = 0; c < roles.Length; c++) roles[c] = Of(e.Collections[c]);
            last = new OfEvent { Event = new WeakReference<Event>(e), Version = version, Roles = roles };
            return roles;
        }
    }
}
