using System.Collections.Generic;
using RootView.Physics;

namespace RootView.Rendering
{
    /// <summary>
    /// The collections of the event shown — one detector's hits, one algorithm's tracks, the
    /// particles — each with what it holds, grouped by the part of the detector its items lie in
    /// (<see cref="CollectionPlaces"/>), and switched on and off through the filter
    /// (<see cref="EventFilter.HiddenCollections"/>; a step of the reconstruction or a repeat of what
    /// another collection holds, off at first, through <see cref="EventFilter.ShownCollections"/>:
    /// <see cref="CollectionRoles"/>). The one list behind the Events panel's switches, the player
    /// bar's menu and the play panel's section.
    /// </summary>
    public static class EventCollections
    {
        public sealed class Entry
        {
            public string Name;
            public ItemKind Kind;
            public Stage Stage;
            public int Count;
            /// <summary>The detector part its items lie in, or empty.</summary>
            public string Part = string.Empty;
            /// <summary>What the experiment says it is (<see cref="CollectionRoles"/>): a step or a repeat is off until switched on.</summary>
            public CollectionRole Role;
        }

        public sealed class Group
        {
            /// <summary>A detector part's name, or empty for collections that lie in none (particles, tracks, vertices).</summary>
            public string Part;
            public readonly List<Entry> Entries = new List<Entry>();
            public string Title => Part.Length > 0 ? Part : "Not in a detector part";
            public bool AllOn(EventFilter filter)
            {
                foreach (Entry e in Entries) if (!filter.ShowsCollection(e.Name)) return false;
                return true;
            }
            public bool AnyOn(EventFilter filter)
            {
                foreach (Entry e in Entries) if (filter.ShowsCollection(e.Name)) return true;
                return false;
            }
        }

        /// <summary>What a kind of item is called in a list.</summary>
        public static string KindWord(ItemKind kind, int count)
        {
            string one = kind == ItemKind.TrackPoint ? "point" : kind.ToString().ToLowerInvariant();
            return count == 1 ? one : one + "s";
        }

        /// <summary>What a collection's role is called in a list, in brackets after its line; empty for its own.</summary>
        public static string RoleWords(CollectionRole role) =>
            role == CollectionRole.Step ? "a step of the reconstruction" : role == CollectionRole.Repeat ? "repeats what another collection holds" : string.Empty;

        /// <summary>How many of what a collection holds, of which stage: "12 hits, reconstruction".</summary>
        public static string Counted(Entry entry) => $"{entry.Count:N0} {KindWord(entry.Kind, entry.Count)}, {entry.Stage.ToString().ToLowerInvariant()}";

        /// <summary>One line about a collection: its name, and how many of what, of which stage; a step or a repeat said in brackets.</summary>
        public static string Describe(Entry entry) =>
            $"{entry.Name}   {Counted(entry)}" + (entry.Role == CollectionRole.Own ? string.Empty : " (" + RoleWords(entry.Role) + ")");

        /// <summary>What a collection's switch explains: its name, and for a step or a repeat what that is, and that it is off until switched on.</summary>
        public static string Tip(Entry entry)
        {
            switch (entry.Role)
            {
                case CollectionRole.Step:
                    return entry.Name + ": a step of the reconstruction on its way, kept in its output (light attenuated along fibres, photo-electrons counted, "
                        + "hits processed before they are digitised, clusters on the way), neither the simulation nor what the reconstruction made, as the "
                        + "experiment declares it. Off until switched on; then on in every event.";
                case CollectionRole.Repeat:
                    return entry.Name + ": what the reconstruction made, again in another form or by another route (hits merged into coarser cells or split "
                        + "into finer ones, tracks before their filter or seeded from the truth, clusters gathered into another collection), as the experiment "
                        + "declares it: drawn, the same things lie twice. Off until switched on; then on in every event.";
                default:
                    return entry.Name;
            }
        }

        /// <summary>The event's collections in groups: the detector's parts in the geometry's order, then those in no part; a hidden collection of no event stays listed so that it can be switched back on.</summary>
        public static List<Group> Groups(Event e, EventFilter filter)
        {
            var entries = new Dictionary<string, Entry>();
            void Count(ItemKind kind, ItemTable table)
            {
                for (int i = 0; i < table.Count; i++)
                {
                    string name = e.CollectionName(kind, i);
                    if (string.IsNullOrEmpty(name)) continue;
                    if (!entries.TryGetValue(name, out Entry entry)) entries[name] = entry = new Entry { Name = name, Kind = kind, Stage = table.Stage[i] };
                    entry.Count++;
                }
            }
            Count(ItemKind.Particle, e.Particles);
            Count(ItemKind.Hit, e.Hits);
            Count(ItemKind.Cluster, e.Clusters);
            Count(ItemKind.Track, e.Tracks);
            Count(ItemKind.Link, e.Links);
            foreach (string hidden in filter.HiddenCollections)
                if (!string.IsNullOrEmpty(hidden) && !entries.ContainsKey(hidden)) entries[hidden] = new Entry { Name = hidden, Kind = ItemKind.Hit };
            foreach (Entry entry in entries.Values) entry.Role = CollectionRoles.Of(entry.Name);

            DetectorRenderer detector = null;
            foreach (DetectorRenderer one in DetectorRenderer.All) detector = one;
            IReadOnlyDictionary<string, string> places = CollectionPlaces.Of(e, detector);
            var byPart = new Dictionary<string, Group>();
            var order = new List<Group>();
            Group For(string part)
            {
                if (!byPart.TryGetValue(part, out Group group)) { byPart[part] = group = new Group { Part = part }; order.Add(group); }
                return group;
            }
            if (detector != null)
                foreach (DetectorRenderer.Subsystem part in detector.Subsystems) For(part.Name);
            var names = new List<string>(entries.Keys);
            names.Sort(System.StringComparer.OrdinalIgnoreCase);
            foreach (string name in names)
            {
                Entry entry = entries[name];
                entry.Part = places.TryGetValue(name, out string part) ? part : string.Empty;
                For(entry.Part).Entries.Add(entry);
            }
            // Parts with nothing in them are left out; the unplaced come last.
            var groups = new List<Group>();
            foreach (Group group in order) if (group.Entries.Count > 0 && group.Part.Length > 0) groups.Add(group);
            if (byPart.TryGetValue(string.Empty, out Group unplaced) && unplaced.Entries.Count > 0) groups.Add(unplaced);
            return groups;
        }

        /// <summary>
        /// How many collections of the list are off: those hidden by their name (one of no event too, listed so that it can
        /// be switched back on), and the event's steps and repeats not switched on (<see cref="CollectionRoles"/>).
        /// </summary>
        public static int Off(Event e, EventFilter filter)
        {
            int off = filter.HiddenCollections.Count;
            if (e == null || !CollectionRoles.Declared || filter.StepsAndRepeatsOn) return off;
            IReadOnlyList<CollectionRole> roles = CollectionRoles.In(e);
            for (int c = 0; c < roles.Count; c++)
            {
                if (roles[c] == CollectionRole.Own) continue;
                string name = e.Collections[c];
                if (!filter.HiddenCollections.Contains(name) && (filter.ShownCollections == null || !filter.ShownCollections.Contains(name))) off++;
            }
            return off;
        }

        /// <summary>
        /// Switches a collection on or off. Off: hidden by its name, in every event. On: no longer hidden; a step or a repeat
        /// (<see cref="CollectionRoles"/>), off at first, is kept switched on (<see cref="EventFilter.ShownCollections"/>).
        /// </summary>
        public static void Set(EventFilter filter, string collection, bool on)
        {
            if (!on)
            {
                if (!filter.HiddenCollections.Contains(collection)) filter.HiddenCollections.Add(collection);
                return;
            }
            filter.HiddenCollections.Remove(collection);
            if (!CollectionRoles.OffAtFirst(collection)) return;
            if (filter.ShownCollections == null) filter.ShownCollections = new List<string>();
            if (!filter.ShownCollections.Contains(collection)) filter.ShownCollections.Add(collection);
        }

        public static void Set(EventFilter filter, Group group, bool on)
        {
            foreach (Entry e in group.Entries) Set(filter, e.Name, on);
        }

        /// <summary>
        /// Every collection on, in every event: none hidden by its name, and every step and repeat switched on
        /// (<see cref="EventFilter.StepsAndRepeatsOn"/>), those of an event shown later too.
        /// </summary>
        public static void AllOn(EventFilter filter)
        {
            filter.HiddenCollections.Clear();
            filter.StepsAndRepeatsOn = true;
        }

        /// <summary>As <see cref="AllOn(EventFilter)"/>, from a list's "All on": whatever the list holds, every collection comes on.</summary>
        public static void AllOn(EventFilter filter, List<Group> groups) => AllOn(filter);

        /// <summary>
        /// Every collection of the list off, by its name; and the steps and repeats of the events shown later off at first
        /// again (<see cref="EventFilter.StepsAndRepeatsOn"/> let go).
        /// </summary>
        public static void AllOff(EventFilter filter, List<Group> groups)
        {
            filter.StepsAndRepeatsOn = false;
            foreach (Group g in groups) Set(filter, g, false);
        }

        /// <summary>
        /// Only this group's collections on, every other off. A step or a repeat of it is on only if it was switched on
        /// before (by itself, or by All on), unless the group holds nothing else.
        /// </summary>
        public static void Only(EventFilter filter, List<Group> groups, Group keep)
        {
            bool ownOnes = keep.Entries.Exists(e => e.Role == CollectionRole.Own);
            foreach (Group g in groups)
            {
                if (!ReferenceEquals(g, keep))
                {
                    Set(filter, g, false);
                    continue;
                }
                foreach (Entry e in g.Entries)
                {
                    if (e.Role == CollectionRole.Own || !ownOnes) Set(filter, e.Name, true);
                    else filter.HiddenCollections.Remove(e.Name);
                }
            }
        }
    }
}
