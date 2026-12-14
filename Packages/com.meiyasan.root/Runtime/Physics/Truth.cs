using System;
using System.Collections.Generic;
using System.Text;

namespace RootView.Physics
{
    /// <summary>
    /// What the generator statuses of an event's particles say, decoded with the scene's experiment's
    /// scheme (<see cref="GeneratorStatusCode"/>): each particle's process and collision, the processes of
    /// the event, and the background apart from them. The ground truth a reconstruction's verdict
    /// (<see cref="Verdict"/>) is held against.
    ///
    /// The statuses are the numbers the reader gives beside the particles (field "generatorStatus" of
    /// a particles collection). A particle the simulation made (status 0) is its parent's; one whose
    /// ancestry the file cuts off (no ancestor with a status) is of no collision the file names
    /// (<see cref="NoCollision"/>).
    /// </summary>
    public sealed class Truth
    {
        /// <summary>The field the reader gives the statuses in.</summary>
        public const string StatusField = "generatorStatus";

        /// <summary>
        /// The source (<see cref="Particle.Source"/>) of a particle the simulation made whose ancestry the
        /// file cuts off: status 0, and no ancestor with a status (a frame of time keeps what was made in it,
        /// not always what made it). It is of no collision the file names, so it is drawn and counted with
        /// the background (<see cref="ParticleTable.IsBackground"/>); no band of background is given this source.
        /// </summary>
        public const byte NoCollision = byte.MaxValue;

        /// <summary>The scheme of the scene's experiment; null when it has none (then no event has a truth).</summary>
        public static GeneratorStatusCode Code;

        /// <summary>Each particle's origin, by its index.</summary>
        public GeneratorStatusCode.Origin[] Origins = Array.Empty<GeneratorStatusCode.Origin>();
        /// <summary>Each particle's collision: 1, 2, 3… the collisions of the event in order; 0 the background or unknown.</summary>
        public int[] Slots = Array.Empty<int>();
        /// <summary>The processes of the event, by collision: the name of collision k at k − 1.</summary>
        public readonly List<string> Processes = new List<string>();
        /// <summary>How many statuses had lost their high bits and were recovered.</summary>
        public int Recovered;
        /// <summary>How many particles of the simulation the file cuts off from their ancestry, of no collision it names (<see cref="NoCollision"/>).</summary>
        public int CutOff;

        /// <summary>Whether the statuses name a process (a collision of physics).</summary>
        public bool HasProcess => Processes.Count > 0;

        /// <summary>"Process: ncdisq10", or, for several collisions, "Processes: ncdisq10 · upsilon"; empty without one.</summary>
        public string Line
        {
            get
            {
                if (!HasProcess) return string.Empty;
                if (Processes.Count == 1) return "Process: " + Processes[0];
                var b = new StringBuilder("Processes: ");
                for (int i = 0; i < Processes.Count; i++) b.Append(i == 0 ? "" : " · ").Append(Processes[i]);
                return b.ToString();
            }
        }

        /// <summary>
        /// "Process: …" of an event: what its file's parameters name, else what its particles' statuses say
        /// (several collisions: "Processes: … · …"), else what its beams and scattered lepton say
        /// (<see cref="Kinematics"/>: "Process: neutral-current DIS (ncdisq1)"); empty when none says.
        /// </summary>
        public static string ProcessLine(Event e)
        {
            if (e == null) return string.Empty;
            if (!string.IsNullOrEmpty(e.Header.Process)) return "Process: " + e.Header.Process;
            string said = Of(e)?.Line ?? string.Empty;
            if (said.Length > 0) return said;
            Kinematics k = Kinematics.Of(e);
            return k != null ? "Process: " + k.Description : string.Empty;
        }

        /// <summary>The collision of a hit's particle: 1, 2, 3…; 0 the background or unknown; -1 a hit of no particle.</summary>
        public int SlotOfHit(Event e, int hit)
        {
            if (hit < 0 || hit >= e.Hits.Count) return -1;
            int p = e.Hits.Particle[hit];
            return p >= 0 && p < Slots.Length ? Slots[p] : -1;
        }

        private static Event lastEvent;
        private static GeneratorStatusCode lastCode;
        private static Truth last;

        /// <summary>The truth of an event with the scene's scheme; null if there is none. Kept for the last event asked about.</summary>
        public static Truth Of(Event e)
        {
            if (ReferenceEquals(e, lastEvent) && ReferenceEquals(Code, lastCode)) return last;
            lastEvent = e;
            lastCode = Code;
            return last = Of(e, Code);
        }

        /// <summary>
        /// The truth of an event with a scheme; null if the event's file gave no statuses, or none says a
        /// process. The particles' background is set from it (<see cref="ParticleTable.IsBackground"/>): a
        /// band of background is the source of that number, a particle the simulation made whose ancestry
        /// the file cuts off the source <see cref="NoCollision"/>, every other particle the event's own. So is
        /// what each of the generator's particles is (<see cref="ParticleTable.Status"/>), by the code the
        /// scheme leaves of its status: 1, the final state (<see cref="ParticleStatus.Primary"/>); any other,
        /// the generator's history (<see cref="ParticleStatus.Intermediate"/>). The reader, which knows no
        /// scheme, takes every status but 1 for history, a collision's final state among them once a class
        /// or a collision is written beside its code. What the simulation made (status 0) is left as it was read,
        /// and so is all of an event whose statuses say nothing (null).
        /// </summary>
        public static Truth Of(Event e, GeneratorStatusCode code) => Read(e, code, true);

        /// <summary>
        /// The processes an event's statuses say with a scheme, collision by collision, as <see cref="Of(Event, GeneratorStatusCode)"/>
        /// finds them, with nothing of the event set: for the name of an event in a list, which must not change what its
        /// particles are while another is shown. Empty when there is no scheme or the statuses say none.
        /// </summary>
        public static IReadOnlyList<string> ProcessesOf(Event e, GeneratorStatusCode code) =>
            (IReadOnlyList<string>)Read(e, code, false)?.Processes ?? Array.Empty<string>();

        /// <summary>
        /// The processes an event's statuses say with a scheme (<see cref="ProcessesOf(Event, GeneratorStatusCode)"/>), and its
        /// true kinematics as they are once the scheme has said which particles are the final state and which the background
        /// (<see cref="Kinematics.Compute(Event)"/> on what <see cref="Of(Event, GeneratorStatusCode)"/> would set): the same for
        /// a row of a list whether or not its event was shown, and nothing of the event set. The kinematics are null without
        /// a lepton–hadron collision.
        /// </summary>
        public static IReadOnlyList<string> ProcessesOf(Event e, GeneratorStatusCode code, out Kinematics kinematics)
        {
            Truth truth = Read(e, code, false);
            kinematics = Kinematics.Compute(e, truth?.readStatuses, truth?.readSources);
            return (IReadOnlyList<string>)truth?.Processes ?? Array.Empty<string>();
        }

        // What Of would set of the particles' statuses and sources, kept by a read that sets nothing (ProcessesOf).
        private ParticleStatus[] readStatuses;
        private byte[] readSources;

        // The truth of an event with a scheme; with apply, its particles' background and statuses set from it.
        private static Truth Read(Event e, GeneratorStatusCode code, bool apply)
        {
            EventValues values = e?.Header.Values;
            if (code == null || values == null || values.Columns.Count == 0) return null;
            ParticleTable p = e.Particles;
            var statuses = new int[p.Count];
            var said = new bool[p.Count]; // whether the file gave the particle a status (0 included)
            bool any = false;
            Dictionary<(string, long), int> index = null;
            foreach (ValueColumn column in values.Columns)
            {
                if (!string.Equals(column.Field, StatusField, StringComparison.Ordinal) || column.Of.Length != column.Values.Length) continue;
                if (index == null)
                {
                    index = new Dictionary<(string, long), int>(p.Count);
                    for (int i = 0; i < p.Count; i++) index[(e.CollectionName(ItemKind.Particle, i), p.Id[i])] = i;
                }
                for (int k = 0; k < column.Values.Length; k++)
                {
                    ItemKey key = column.Of[k];
                    if (key.Kind != ItemKind.Particle || !index.TryGetValue((key.Collection, key.Id), out int i)) continue;
                    statuses[i] = (int)column.Values[k];
                    said[i] = true;
                    any = true;
                }
            }
            if (!any) return null;

            var truth = new Truth { Origins = new GeneratorStatusCode.Origin[p.Count], Slots = new int[p.Count] };
            var decoded = new bool[p.Count];
            var unrooted = new bool[p.Count];
            for (int i = 0; i < p.Count; i++) Decode(truth, code, p, statuses, decoded, unrooted, i);

            // the collisions: the slots the statuses name, in order; without any, each process one collision
            var slotOf = new Dictionary<(int Slot, int Class), int>();
            bool named = false;
            foreach (GeneratorStatusCode.Origin o in truth.Origins) named |= o.Class > 0 && o.Slot > 0;
            var sources = new byte[p.Count];
            for (int i = 0; i < p.Count; i++)
            {
                GeneratorStatusCode.Origin o = truth.Origins[i];
                if (o.IsBackground) sources[i] = (byte)Math.Min(o.Band, NoCollision - 1);
                if (o.Class <= 0) continue;
                var key = (named ? o.Slot : 0, o.Class);
                if (!slotOf.TryGetValue(key, out int slot))
                {
                    slot = slotOf.Count + 1;
                    slotOf[key] = slot;
                    truth.Processes.Add(code.Name(o));
                }
                truth.Slots[i] = slot;
            }
            if (truth.Processes.Count == 0 && !Array.Exists(truth.Origins, o => o.IsBackground)) return null;
            // what the simulation made whose ancestry the file cuts off (status 0 up to one without a parent): of
            // no collision the file names, not the collision's own (what reached a frame of time from before it, say)
            for (int i = 0; i < p.Count; i++)
            {
                if (!said[i] || statuses[i] != 0 || !unrooted[i]) continue;
                sources[i] = NoCollision;
                truth.CutOff++;
            }

            // the generator's particles: final state or history, by the code their status holds
            var kinds = new ParticleStatus[p.Count];
            for (int i = 0; i < p.Count; i++)
                kinds[i] = p.Stage[i] == Stage.Generator && statuses[i] != 0
                    ? truth.Origins[i].Code == 1 ? ParticleStatus.Primary : ParticleStatus.Intermediate
                    : p.Status[i];
            if (!apply)
            {
                truth.readStatuses = kinds;
                truth.readSources = sources;
                return truth;
            }
            e.SetSources(sources);
            e.SetStatuses(kinds);
            return truth;
        }

        // A particle's origin: its own status's, or (made by the simulation, status 0) its parent's; unrooted when
        // its line of ancestors ends without one that has a status.
        private static void Decode(Truth truth, GeneratorStatusCode code, ParticleTable p, int[] statuses, bool[] decoded, bool[] unrooted, int i)
        {
            if (decoded[i]) return;
            int at = i, guard = 0;
            var chain = new List<int>();
            while (!decoded[at] && statuses[at] == 0 && p.Parent[at] >= 0 && p.Parent[at] < p.Count && guard++ < 1024)
            {
                chain.Add(at);
                at = p.Parent[at];
            }
            if (!decoded[at])
            {
                truth.Origins[at] = code.Decode(statuses[at]);
                if (truth.Origins[at].Recovered) truth.Recovered++;
                unrooted[at] = statuses[at] == 0;
                decoded[at] = true;
            }
            foreach (int c in chain)
            {
                truth.Origins[c] = truth.Origins[at];
                truth.Origins[c].Recovered = false;
                unrooted[c] = unrooted[at];
                decoded[c] = true;
            }
        }
    }
}
