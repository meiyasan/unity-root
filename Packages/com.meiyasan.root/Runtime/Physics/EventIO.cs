using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RootView.Physics
{
    /// <summary>
    /// Events written out and read back, exactly: every item of every kind, as the contract holds
    /// it. What keeps the events one is looking at through a script reload, into play mode and
    /// across a restart of the editor; and the form in which a reader outside Unity can hand
    /// events over.
    ///
    /// The file says what it is and which version of this layout it has; a file that is neither is
    /// refused with a reason, never misread. Little-endian, doubles as doubles.
    ///
    /// Layout 2 added the process name and the timestamp to each event's header; layout 3 the
    /// numbers a file holds beside what is drawn (<see cref="EventValues"/>), after the links;
    /// layout 4 each particle's source (<see cref="Particle.Source"/>: 0 the event's own, k the
    /// k-th source merged into it), after its parent; layout 5 which times were placed at the impact rather
    /// than read, and that impact (<see cref="Event.PlacedAt"/>), after the collections' names: the impact, then
    /// the places of the particles and of the track points so placed. Layouts 1 (what the Geant4 bridge writes)
    /// to 4 are still read, what they lack left unknown, every particle the event's own and every time read. Events
    /// with no time placed are written in layout 4, which every reader of layout 4 reads.
    ///
    /// Every event is read without the hits that repeat another exactly (<see cref="ExactRepeats"/>), whatever its
    /// layout: a file written before they were left out is read as one written since. Which were left out when the
    /// events were first read is kept after the events, in a part of its own ("RVRP": for each event, how many, then
    /// each one's collection, number and the number of the copy kept), written only when some were; a reader that
    /// stops after the events passes it over, and a file without it has none left out.
    /// </summary>
    public static class EventIO
    {
        private const uint Magic = 0x56455652; // "RVEV"
        public const int Version = 5;
        private const int Oldest = 1;
        // the layout that holds everything but placed times
        private const int WithoutPlacedTimes = 4;
        // the part after the events that says which hits were left out of them as exact repeats
        private const uint RepeatsMagic = 0x50525652; // "RVRP"

        public static void Write(Stream stream, IReadOnlyList<Event> events)
        {
            int version = WithoutPlacedTimes;
            bool repeats = false;
            foreach (Event one in events)
            {
                if (one != null && one.HasPlacedTimes) version = Version;
                if (one != null && ExactRepeats.Of(one) > 0) repeats = true;
            }
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(version);
                w.Write(events.Count);
                foreach (Event one in events) Write(w, one, version);
                if (repeats) WriteRepeats(w, events);
            }
        }

        public static List<Event> Read(Stream stream)
        {
            using (var r = new BinaryReader(stream, Encoding.UTF8, true))
            {
                if (r.ReadUInt32() != Magic) throw new InvalidDataException("This is not a file of RootView events.");
                int version = r.ReadInt32();
                if (version < Oldest || version > Version) throw new InvalidDataException($"These events were written in layout {version}; this RootView reads layouts {Oldest} to {Version}.");
                int count = r.ReadInt32();
                if (count < 0) throw new InvalidDataException("The file of events is damaged.");
                var events = new List<Event>(count);
                for (int i = 0; i < count; i++) events.Add(ExactRepeats.LeaveOut(Read(r, version)));
                ReadRepeats(r, events);
                return events;
            }
        }

        // Which hits were left out of each event as exact repeats, when any of them had some.
        private static void WriteRepeats(BinaryWriter w, IReadOnlyList<Event> events)
        {
            w.Write(RepeatsMagic);
            w.Write(events.Count);
            foreach (Event one in events)
            {
                RepeatsLeftOut repeats = one?.Header.Repeats;
                int n = repeats?.Count ?? 0;
                w.Write(n);
                for (int k = 0; k < n; k++)
                {
                    w.Write(repeats.Collection(k) ?? string.Empty);
                    w.Write(repeats.Id(k));
                    w.Write(repeats.KeptId(k));
                }
            }
        }

        // What the part after the events says was left out of them, kept with each (beside what was left out now); nothing
        // when the file ends with the events, or goes on with something else.
        private static void ReadRepeats(BinaryReader r, List<Event> events)
        {
            Stream stream = r.BaseStream;
            if (!stream.CanSeek || stream.Length - stream.Position < 8) return;
            long start = stream.Position;
            if (r.ReadUInt32() != RepeatsMagic || r.ReadInt32() != events.Count)
            {
                stream.Position = start;
                return;
            }
            foreach (Event one in events)
            {
                int n = Count(r);
                if (n == 0) continue;
                var collections = new string[n];
                var ids = new long[n];
                var kept = new long[n];
                for (int k = 0; k < n; k++)
                {
                    collections[k] = r.ReadString();
                    ids[k] = r.ReadInt64();
                    kept[k] = r.ReadInt64();
                }
                one.SetRepeats(new RepeatsLeftOut(collections, ids, kept));
            }
        }

        public static void Save(string path, IReadOnlyList<Event> events)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            // Written beside and moved into place, so that a crash half way leaves the old file whole.
            string partial = path + ".partial";
            using (FileStream stream = File.Create(partial)) Write(stream, events);
            if (File.Exists(path)) File.Delete(path);
            File.Move(partial, path);
        }

        public static List<Event> Load(string path)
        {
            using (FileStream stream = File.OpenRead(path)) return Read(stream);
        }

        private static void Write(BinaryWriter w, in Vec3 v)
        {
            w.Write(v.X);
            w.Write(v.Y);
            w.Write(v.Z);
        }

        private static Vec3 ReadVec3(BinaryReader r) => new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());

        private static void Write(BinaryWriter w, ItemRef reference)
        {
            w.Write((byte)reference.Kind);
            w.Write(reference.Index);
        }

        private static ItemRef ReadRef(BinaryReader r) => new ItemRef((ItemKind)r.ReadByte(), r.ReadInt32());

        private static void Common(BinaryWriter w, Event e, ItemTable table, int i)
        {
            w.Write((byte)table.Stage[i]);
            w.Write(table.Collection[i]);
            w.Write(table.Id[i]);
        }

        private static void Write(BinaryWriter w, Event e, int version)
        {
            EventHeader header = e.Header;
            w.Write(header.Run);
            w.Write(header.Number);
            w.Write(header.Source ?? string.Empty);
            w.Write(header.Entry);
            w.Write(header.TimeOrigin);
            w.Write(header.Process ?? string.Empty);
            w.Write(header.Timestamp);

            w.Write(e.Collections.Count);
            foreach (string name in e.Collections) w.Write(name ?? string.Empty);

            ParticleTable p = e.Particles;
            TrackPointTable tp = e.TrackPoints;
            if (version >= 5)
            {
                // which times were placed at the impact, and that impact
                w.Write(e.PlacedAt);
                WritePlaces(w, p.TimePlaced);
                WritePlaces(w, tp.TimePlaced);
            }

            w.Write(p.Count);
            for (int i = 0; i < p.Count; i++)
            {
                Common(w, e, p, i);
                w.Write(p.Pdg[i]);
                w.Write(p.Charge[i]);
                w.Write(p.Mass[i]);
                w.Write((byte)p.Status[i]);
                Write(w, p.Vertex[i]);
                Write(w, p.Momentum[i]);
                w.Write(p.Time[i]);
                Write(w, p.Endpoint[i]);
                w.Write(p.HasEndpoint[i]);
                w.Write(p.Parent[i]);
                w.Write(p.Source[i]);
            }

            w.Write(tp.Count);
            for (int i = 0; i < tp.Count; i++)
            {
                Common(w, e, tp, i);
                Write(w, tp.Position[i]);
                Write(w, tp.Momentum[i]);
                w.Write(tp.HasMomentum[i]);
                w.Write(tp.Time[i]);
                w.Write(tp.PathLength[i]);
                Write(w, tp.Owner[i]);
            }

            HitTable h = e.Hits;
            w.Write(h.Count);
            for (int i = 0; i < h.Count; i++)
            {
                Common(w, e, h, i);
                Write(w, h.Position[i]);
                w.Write(h.Energy[i]);
                w.Write(h.Time[i]);
                w.Write(h.CellId[i]);
                w.Write(h.Particle[i]);
            }

            ClusterTable c = e.Clusters;
            w.Write(c.Count);
            for (int i = 0; i < c.Count; i++)
            {
                Common(w, e, c, i);
                Write(w, c.Position[i]);
                w.Write(c.Energy[i]);
                w.Write(c.Time[i]);
                w.Write(c.Size[i]);
            }

            TrackTable t = e.Tracks;
            w.Write(t.Count);
            for (int i = 0; i < t.Count; i++)
            {
                Common(w, e, t, i);
                w.Write(t.QOverP[i]);
                w.Write(t.Theta[i]);
                w.Write(t.Phi[i]);
                w.Write(t.D0[i]);
                w.Write(t.Z0[i]);
                w.Write(t.Chi2[i]);
                w.Write(t.Ndf[i]);
                w.Write(t.FirstPoint[i]);
                w.Write(t.PointCount[i]);
            }

            LinkTable l = e.Links;
            w.Write(l.Count);
            for (int i = 0; i < l.Count; i++)
            {
                Common(w, e, l, i);
                Write(w, l.From[i]);
                Write(w, l.To[i]);
                w.Write(l.Weight[i]);
            }

            IReadOnlyList<ValueColumn> columns = header.Values?.Columns ?? Array.Empty<ValueColumn>();
            w.Write(columns.Count);
            foreach (ValueColumn column in columns)
            {
                w.Write(column.Collection ?? string.Empty);
                w.Write(column.Field ?? string.Empty);
                double[] values = column.Values ?? Array.Empty<double>();
                w.Write(values.Length);
                foreach (double v in values) w.Write(v);
                ItemKey[] of = column.Of ?? Array.Empty<ItemKey>();
                w.Write(of.Length);
                foreach (ItemKey key in of)
                {
                    w.Write(key.IsValid ? (byte)key.Kind : (byte)255);
                    w.Write(key.Collection ?? string.Empty);
                    w.Write(key.Id);
                }
            }
        }

        // The places that are set, how many first.
        private static void WritePlaces(BinaryWriter w, ReadOnlySpan<bool> set)
        {
            int n = 0;
            foreach (bool one in set) if (one) n++;
            w.Write(n);
            for (int i = 0; i < set.Length; i++)
                if (set[i]) w.Write(i);
        }

        private static HashSet<int> ReadPlaces(BinaryReader r)
        {
            var places = new HashSet<int>();
            for (int i = 0, n = Count(r); i < n; i++) places.Add(r.ReadInt32());
            return places;
        }

        private static int Count(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0) throw new InvalidDataException("The file of events is damaged.");
            return n;
        }

        private static Event Read(BinaryReader r, int version)
        {
            var builder = new EventBuilder();
            var header = new EventHeader
            {
                Run = r.ReadInt64(), Number = r.ReadInt64(), Source = r.ReadString(), Entry = r.ReadInt64(), TimeOrigin = r.ReadDouble(),
            };
            if (version >= 2)
            {
                header.Process = r.ReadString();
                header.Timestamp = r.ReadInt64();
            }
            builder.Header = header;
            var names = new string[Count(r)];
            for (int i = 0; i < names.Length; i++) names[i] = r.ReadString();
            string Name(int index) => index >= 0 && index < names.Length ? names[index] : string.Empty;
            HashSet<int> placedParticles = null, placedPoints = null;
            if (version >= 5)
            {
                builder.PlacedAt = r.ReadDouble();
                placedParticles = ReadPlaces(r);
                placedPoints = ReadPlaces(r);
            }

            for (int i = 0, n = Count(r); i < n; i++)
            {
                var row = new Particle { Stage = (Stage)r.ReadByte(), Collection = Name(r.ReadInt32()), Id = r.ReadInt64() };
                row.Pdg = r.ReadInt32();
                row.Charge = r.ReadDouble();
                row.Mass = r.ReadDouble();
                row.Status = (ParticleStatus)r.ReadByte();
                row.Vertex = ReadVec3(r);
                row.Momentum = ReadVec3(r);
                row.Time = r.ReadDouble();
                row.Endpoint = ReadVec3(r);
                row.HasEndpoint = r.ReadBoolean();
                row.Parent = r.ReadInt32();
                if (version >= 4) row.Source = r.ReadByte();
                row.TimePlaced = placedParticles != null && placedParticles.Contains(i);
                builder.Add(row);
            }
            for (int i = 0, n = Count(r); i < n; i++)
            {
                var row = new TrackPoint { Stage = (Stage)r.ReadByte(), Collection = Name(r.ReadInt32()), Id = r.ReadInt64() };
                row.Position = ReadVec3(r);
                row.Momentum = ReadVec3(r);
                row.HasMomentum = r.ReadBoolean();
                row.Time = r.ReadDouble();
                row.PathLength = r.ReadDouble();
                row.Owner = ReadRef(r);
                row.TimePlaced = placedPoints != null && placedPoints.Contains(i);
                builder.Add(row);
            }
            for (int i = 0, n = Count(r); i < n; i++)
            {
                var row = new Hit { Stage = (Stage)r.ReadByte(), Collection = Name(r.ReadInt32()), Id = r.ReadInt64() };
                row.Position = ReadVec3(r);
                row.Energy = r.ReadDouble();
                row.Time = r.ReadDouble();
                row.CellId = r.ReadUInt64();
                row.Particle = r.ReadInt32();
                builder.Add(row);
            }
            for (int i = 0, n = Count(r); i < n; i++)
            {
                var row = new Cluster { Stage = (Stage)r.ReadByte(), Collection = Name(r.ReadInt32()), Id = r.ReadInt64() };
                row.Position = ReadVec3(r);
                row.Energy = r.ReadDouble();
                row.Time = r.ReadDouble();
                row.Size = r.ReadInt32();
                builder.Add(row);
            }
            for (int i = 0, n = Count(r); i < n; i++)
            {
                var row = new Track { Stage = (Stage)r.ReadByte(), Collection = Name(r.ReadInt32()), Id = r.ReadInt64() };
                row.QOverP = r.ReadDouble();
                row.Theta = r.ReadDouble();
                row.Phi = r.ReadDouble();
                row.D0 = r.ReadDouble();
                row.Z0 = r.ReadDouble();
                row.Chi2 = r.ReadDouble();
                row.Ndf = r.ReadInt32();
                row.FirstPoint = r.ReadInt32();
                row.PointCount = r.ReadInt32();
                builder.Add(row);
            }
            for (int i = 0, n = Count(r); i < n; i++)
            {
                var row = new Link { Stage = (Stage)r.ReadByte(), Collection = Name(r.ReadInt32()), Id = r.ReadInt64() };
                row.From = ReadRef(r);
                row.To = ReadRef(r);
                row.Weight = r.ReadDouble();
                builder.Add(row);
            }
            if (version >= 3)
            {
                int n = Count(r);
                var columns = new List<ValueColumn>(n);
                for (int c = 0; c < n; c++)
                {
                    var column = new ValueColumn { Collection = r.ReadString(), Field = r.ReadString() };
                    column.Values = new double[Count(r)];
                    for (int i = 0; i < column.Values.Length; i++) column.Values[i] = r.ReadDouble();
                    column.Of = new ItemKey[Count(r)];
                    for (int i = 0; i < column.Of.Length; i++)
                    {
                        byte kind = r.ReadByte();
                        string collection = r.ReadString();
                        long id = r.ReadInt64();
                        column.Of[i] = kind == 255 ? ItemKey.None : new ItemKey((ItemKind)kind, collection, id);
                    }
                    columns.Add(column);
                }
                if (columns.Count > 0)
                {
                    header.Values = new EventValues(columns);
                    builder.Header = header;
                }
            }
            return builder.Build();
        }
    }
}
