using System;
using System.Collections.Generic;

namespace RootView.Physics
{
    /// <summary>
    /// Two events as one: everything of the first, then everything of the second, with what refers
    /// to an item by its place — a parent, a track's owner, a hit's particle, a link's ends — still
    /// referring to the same item. It is how the theory (the generator's particles and their ideal
    /// paths) and what a simulation made of the same particles are shown, filtered and plotted
    /// together, each under its own stage.
    /// </summary>
    public static class EventMerge
    {
        /// <summary>
        /// The two as one, under <paramref name="header"/>. What was left out of each as exact repeats when it was read
        /// (<see cref="EventHeader.Repeats"/>) goes with its hits: the record is theirs, not the header's.
        /// </summary>
        public static Event Combine(Event first, Event second, EventHeader header) => CombineAll(new[] { first, second }, header);

        /// <summary>
        /// Several events as one, in their order, under <paramref name="header"/>: each item's index is its index in its event plus the
        /// counts of the events before it. What was left out of each as exact repeats goes with its hits, as in <see cref="Combine"/>.
        /// </summary>
        public static Event CombineAll(IReadOnlyList<Event> events, EventHeader header)
        {
            RepeatsLeftOut repeats = null;
            double placedAt = double.NaN;
            foreach (Event e in events)
            {
                repeats = RepeatsLeftOut.Joined(repeats, e.Header.Repeats);
                // what was placed at an impact keeps the record of it (the first's, where several have one)
                if (double.IsNaN(placedAt) && e.HasPlacedTimes) placedAt = e.PlacedAt;
            }
            header.Repeats = repeats;
            var builder = new EventBuilder { Header = header, PlacedAt = placedAt };
            int particles = 0, points = 0, hits = 0, clusters = 0, tracks = 0;
            foreach (Event e in events)
            {
                Append(builder, e, particles, points, hits, clusters, tracks);
                particles += e.Particles.Count;
                points += e.TrackPoints.Count;
                hits += e.Hits.Count;
                clusters += e.Clusters.Count;
                tracks += e.Tracks.Count;
            }
            return builder.Build();
        }

        /// <summary>
        /// The items of one stage of an event, and nothing else: what refers to an item still refers
        /// to it, and a reference to an item left out refers to none. Simulating an event again starts
        /// from its generator stage, so a simulation replaces the last one instead of piling onto it.
        /// </summary>
        public static Event StageOnly(Event e, Stage keep) => Stages(e, s => s == keep);

        /// <summary>
        /// The items of the stages <paramref name="kept"/> says, and nothing else, references kept as
        /// <see cref="StageOnly"/> keeps them (a file's generation and reconstruction without its
        /// simulation, which is made again).
        /// </summary>
        public static Event Stages(Event e, Func<Stage, bool> kept) => Copy(e, kept, null, null, null);

        /// <summary>
        /// The event again, each particle's time and each track point's what <paramref name="particleTime"/>
        /// and <paramref name="pointTime"/> say of it by its index, all else as it was: what a reader gave no
        /// time is placed so once it can be (<see cref="Paths"/>).
        /// </summary>
        public static Event Retimed(Event e, Func<int, double> particleTime, Func<int, double> pointTime) => Copy(e, s => true, particleTime, pointTime, null);

        /// <summary>
        /// As <see cref="Retimed(Event, Func{int, double}, Func{int, double})"/>, with which times are placed at an impact rather
        /// than read (<see cref="Particle.TimePlaced"/>, <see cref="TrackPoint.TimePlaced"/>) and the impact they were placed at
        /// (<see cref="Event.PlacedAt"/>): what <see cref="Paths.Placed"/> makes, and places again when the impact moves.
        /// </summary>
        public static Event Retimed(Event e, Func<int, double> particleTime, Func<int, double> pointTime, Func<int, bool> particlePlaced, Func<int, bool> pointPlaced, double placedAt) =>
            Copy(e, s => true, particleTime, pointTime, new Placing { Particle = particlePlaced, Point = pointPlaced, At = placedAt });

        // Which times are placed, and at what impact.
        private sealed class Placing
        {
            public Func<int, bool> Particle, Point;
            public double At;
        }

        // The items of the stages kept, their times as given (null: as they were), and which are placed (null: as they were).
        private static Event Copy(Event e, Func<Stage, bool> kept, Func<int, double> particleTime, Func<int, double> pointTime, Placing placing)
        {
            int[] Map(int count, Func<int, bool> kept)
            {
                var map = new int[count];
                int next = 0;
                for (int i = 0; i < count; i++) map[i] = kept(i) ? next++ : -1;
                return map;
            }
            int[] particleMap = Map(e.Particles.Count, i => kept(e.Particles.Stage[i]));
            int[] pointMap = Map(e.TrackPoints.Count, i => kept(e.TrackPoints.Stage[i]));
            int[] hitMap = Map(e.Hits.Count, i => kept(e.Hits.Stage[i]));
            int[] clusterMap = Map(e.Clusters.Count, i => kept(e.Clusters.Stage[i]));
            int[] trackMap = Map(e.Tracks.Count, i => kept(e.Tracks.Stage[i]));
            int Index(int[] map, int i) => i >= 0 && i < map.Length ? map[i] : -1;
            ItemRef Ref(ItemRef r)
            {
                if (!r.IsValid) return r;
                int at;
                switch (r.Kind)
                {
                    case ItemKind.Particle: at = Index(particleMap, r.Index); break;
                    case ItemKind.TrackPoint: at = Index(pointMap, r.Index); break;
                    case ItemKind.Hit: at = Index(hitMap, r.Index); break;
                    case ItemKind.Cluster: at = Index(clusterMap, r.Index); break;
                    case ItemKind.Track: at = Index(trackMap, r.Index); break;
                    default: return r;
                }
                return at >= 0 ? new ItemRef(r.Kind, at) : ItemRef.None;
            }

            var builder = new EventBuilder { Header = e.Header, PlacedAt = placing != null ? placing.At : e.PlacedAt };
            ParticleTable p = e.Particles;
            for (int i = 0; i < p.Count; i++)
                if (particleMap[i] >= 0)
                    builder.Add(new Particle
                    {
                        Stage = p.Stage[i], Collection = e.CollectionName(ItemKind.Particle, i), Id = p.Id[i], Pdg = p.Pdg[i], Charge = p.Charge[i], Mass = p.Mass[i],
                        Status = p.Status[i], Vertex = p.Vertex[i], Momentum = p.Momentum[i], Time = particleTime != null ? particleTime(i) : p.Time[i],
                        Endpoint = p.Endpoint[i], HasEndpoint = p.HasEndpoint[i], Parent = Index(particleMap, p.Parent[i]), Source = p.Source[i],
                        TimePlaced = placing?.Particle != null ? placing.Particle(i) : p.TimePlaced[i],
                    });
            TrackPointTable tp = e.TrackPoints;
            for (int i = 0; i < tp.Count; i++)
                if (pointMap[i] >= 0)
                    builder.Add(new TrackPoint
                    {
                        Stage = tp.Stage[i], Collection = e.CollectionName(ItemKind.TrackPoint, i), Id = tp.Id[i], Position = tp.Position[i], Momentum = tp.Momentum[i],
                        HasMomentum = tp.HasMomentum[i], Time = pointTime != null ? pointTime(i) : tp.Time[i], PathLength = tp.PathLength[i], Owner = Ref(tp.Owner[i]),
                        TimePlaced = placing?.Point != null ? placing.Point(i) : tp.TimePlaced[i],
                    });
            HitTable h = e.Hits;
            for (int i = 0; i < h.Count; i++)
                if (hitMap[i] >= 0)
                    builder.Add(new Hit
                    {
                        Stage = h.Stage[i], Collection = e.CollectionName(ItemKind.Hit, i), Id = h.Id[i], Position = h.Position[i], Energy = h.Energy[i], Time = h.Time[i],
                        CellId = h.CellId[i], Particle = Index(particleMap, h.Particle[i]),
                    });
            ClusterTable c = e.Clusters;
            for (int i = 0; i < c.Count; i++)
                if (clusterMap[i] >= 0)
                    builder.Add(new Cluster
                    {
                        Stage = c.Stage[i], Collection = e.CollectionName(ItemKind.Cluster, i), Id = c.Id[i], Position = c.Position[i], Energy = c.Energy[i], Time = c.Time[i], Size = c.Size[i],
                    });
            TrackTable t = e.Tracks;
            for (int i = 0; i < t.Count; i++)
                if (trackMap[i] >= 0)
                {
                    // A track's points are a run of the points: kept whole when its first point is kept.
                    int first = Index(pointMap, t.FirstPoint[i]);
                    builder.Add(new Track
                    {
                        Stage = t.Stage[i], Collection = e.CollectionName(ItemKind.Track, i), Id = t.Id[i], QOverP = t.QOverP[i], Theta = t.Theta[i], Phi = t.Phi[i],
                        D0 = t.D0[i], Z0 = t.Z0[i], Chi2 = t.Chi2[i], Ndf = t.Ndf[i], FirstPoint = first, PointCount = first >= 0 ? t.PointCount[i] : 0,
                    });
                }
            LinkTable l = e.Links;
            for (int i = 0; i < l.Count; i++)
            {
                if (!kept(l.Stage[i])) continue;
                ItemRef from = Ref(l.From[i]), to = Ref(l.To[i]);
                // an item left out takes its links with it; a link of one item alone (the file holds not the other) stays with it
                if ((l.From[i].IsValid && !from.IsValid) || (l.To[i].IsValid && !to.IsValid) || (!from.IsValid && !to.IsValid)) continue;
                builder.Add(new Link { Stage = l.Stage[i], Collection = e.CollectionName(ItemKind.Link, i), Id = l.Id[i], From = from, To = to, Weight = l.Weight[i] });
            }
            return builder.Build();
        }

        /// <summary>
        /// An event of the gun simulated here with each primary once, as a file of the experiment's holds it:
        /// after <see cref="Combine"/> the generator's primary (the event's own, of the stage Generator) and
        /// the simulation's copy of it (stage Simulation, without a parent) are two particles. Each copy is
        /// paired with its generator particle — in their order when the pdg and momentum of each pair agree,
        /// else by pdg and the closest momentum (a simulation that left out a particle it did not know) — and
        /// gives it where it ended; then it goes, and whatever referred to it (a secondary's parent, a hit, a
        /// track point, a link) refers to the generator particle. A copy without a pair stays as it is. The
        /// event is not changed; one without copies comes back as it is.
        /// </summary>
        public static Event FoldPrimaries(Event e)
        {
            ParticleTable p = e.Particles;
            var generated = new System.Collections.Generic.List<int>();
            var simulated = new System.Collections.Generic.List<int>();
            for (int i = 0; i < p.Count; i++)
            {
                if (p.Source[i] != 0 || p.Status[i] != ParticleStatus.Primary) continue;
                if (p.Stage[i] == Stage.Generator) generated.Add(i);
                else if (p.Stage[i] == Stage.Simulation && p.Parent[i] < 0) simulated.Add(i);
            }
            if (generated.Count == 0 || simulated.Count == 0) return e;

            bool Close(Vec3 a, Vec3 b)
            {
                double scale = Math.Max(1e-12, Math.Max(a.Magnitude, b.Magnitude));
                return (a - b).Magnitude <= 1e-6 * scale;
            }
            var copyOf = new int[p.Count]; // the generator particle a copy folds into, else -1
            for (int i = 0; i < copyOf.Length; i++) copyOf[i] = -1;
            bool inOrder = generated.Count == simulated.Count;
            for (int k = 0; inOrder && k < simulated.Count; k++)
                inOrder = p.Pdg[generated[k]] == p.Pdg[simulated[k]] && Close(p.Momentum[generated[k]], p.Momentum[simulated[k]]);
            if (inOrder)
                for (int k = 0; k < simulated.Count; k++) copyOf[simulated[k]] = generated[k];
            else
            {
                var taken = new bool[p.Count];
                foreach (int s in simulated)
                {
                    int best = -1;
                    double nearest = double.MaxValue;
                    foreach (int g in generated)
                    {
                        if (taken[g] || p.Pdg[g] != p.Pdg[s]) continue;
                        double d = (p.Momentum[g] - p.Momentum[s]).Magnitude;
                        if (d < nearest) { nearest = d; best = g; }
                    }
                    if (best < 0) continue;
                    taken[best] = true;
                    copyOf[s] = best;
                }
            }

            // the particles kept, renumbered; a copy's references go to its generator particle
            var map = new int[p.Count];
            int next = 0;
            for (int i = 0; i < p.Count; i++) map[i] = copyOf[i] >= 0 ? -1 : next++;
            for (int i = 0; i < p.Count; i++) if (copyOf[i] >= 0) map[i] = map[copyOf[i]];
            var endOf = new int[p.Count]; // the copy whose end a generator particle takes
            for (int i = 0; i < endOf.Length; i++) endOf[i] = -1;
            for (int i = 0; i < p.Count; i++) if (copyOf[i] >= 0) endOf[copyOf[i]] = i;
            int Particle(int i) => i >= 0 && i < map.Length ? map[i] : -1;
            ItemRef Ref(ItemRef r) => r.IsValid && r.Kind == ItemKind.Particle ? (Particle(r.Index) is int at && at >= 0 ? new ItemRef(ItemKind.Particle, at) : ItemRef.None) : r;

            var builder = new EventBuilder { Header = e.Header, PlacedAt = e.PlacedAt };
            for (int i = 0; i < p.Count; i++)
            {
                if (copyOf[i] >= 0) continue;
                int end = endOf[i];
                builder.Add(new Particle
                {
                    Stage = p.Stage[i], Collection = e.CollectionName(ItemKind.Particle, i), Id = p.Id[i], Pdg = p.Pdg[i], Charge = p.Charge[i], Mass = p.Mass[i],
                    Status = p.Status[i], Vertex = p.Vertex[i], Momentum = p.Momentum[i], Time = p.Time[i],
                    Endpoint = end >= 0 ? p.Endpoint[end] : p.Endpoint[i], HasEndpoint = end >= 0 ? p.HasEndpoint[end] : p.HasEndpoint[i],
                    Parent = Particle(p.Parent[i]), Source = p.Source[i], TimePlaced = p.TimePlaced[i],
                });
            }
            TrackPointTable tp = e.TrackPoints;
            for (int i = 0; i < tp.Count; i++)
                builder.Add(new TrackPoint
                {
                    Stage = tp.Stage[i], Collection = e.CollectionName(ItemKind.TrackPoint, i), Id = tp.Id[i], Position = tp.Position[i], Momentum = tp.Momentum[i],
                    HasMomentum = tp.HasMomentum[i], Time = tp.Time[i], PathLength = tp.PathLength[i], Owner = Ref(tp.Owner[i]), TimePlaced = tp.TimePlaced[i],
                });
            HitTable h = e.Hits;
            for (int i = 0; i < h.Count; i++)
                builder.Add(new Hit
                {
                    Stage = h.Stage[i], Collection = e.CollectionName(ItemKind.Hit, i), Id = h.Id[i], Position = h.Position[i], Energy = h.Energy[i], Time = h.Time[i],
                    CellId = h.CellId[i], Particle = Particle(h.Particle[i]),
                });
            ClusterTable c = e.Clusters;
            for (int i = 0; i < c.Count; i++)
                builder.Add(new Cluster
                {
                    Stage = c.Stage[i], Collection = e.CollectionName(ItemKind.Cluster, i), Id = c.Id[i], Position = c.Position[i], Energy = c.Energy[i], Time = c.Time[i], Size = c.Size[i],
                });
            TrackTable t = e.Tracks;
            for (int i = 0; i < t.Count; i++)
                builder.Add(new Track
                {
                    Stage = t.Stage[i], Collection = e.CollectionName(ItemKind.Track, i), Id = t.Id[i], QOverP = t.QOverP[i], Theta = t.Theta[i], Phi = t.Phi[i],
                    D0 = t.D0[i], Z0 = t.Z0[i], Chi2 = t.Chi2[i], Ndf = t.Ndf[i], FirstPoint = t.FirstPoint[i], PointCount = t.PointCount[i],
                });
            LinkTable l = e.Links;
            for (int i = 0; i < l.Count; i++)
            {
                ItemRef from = Ref(l.From[i]), to = Ref(l.To[i]);
                // an item left out takes its links with it; a link of one item alone (the file holds not the other) stays with it
                if ((l.From[i].IsValid && !from.IsValid) || (l.To[i].IsValid && !to.IsValid) || (!from.IsValid && !to.IsValid)) continue;
                builder.Add(new Link { Stage = l.Stage[i], Collection = e.CollectionName(ItemKind.Link, i), Id = l.Id[i], From = from, To = to, Weight = l.Weight[i] });
            }
            return builder.Build();
        }

        private static ItemRef Moved(ItemRef reference, int particles, int points, int hits, int clusters, int tracks)
        {
            if (!reference.IsValid) return reference;
            switch (reference.Kind)
            {
                case ItemKind.Particle: return new ItemRef(reference.Kind, reference.Index + particles);
                case ItemKind.TrackPoint: return new ItemRef(reference.Kind, reference.Index + points);
                case ItemKind.Hit: return new ItemRef(reference.Kind, reference.Index + hits);
                case ItemKind.Cluster: return new ItemRef(reference.Kind, reference.Index + clusters);
                case ItemKind.Track: return new ItemRef(reference.Kind, reference.Index + tracks);
                default: return reference;
            }
        }

        private static void Append(EventBuilder builder, Event e, int particles, int points, int hits, int clusters, int tracks)
        {
            ParticleTable p = e.Particles;
            for (int i = 0; i < p.Count; i++)
                builder.Add(new Particle
                {
                    Stage = p.Stage[i], Collection = e.CollectionName(ItemKind.Particle, i), Id = p.Id[i], Pdg = p.Pdg[i], Charge = p.Charge[i], Mass = p.Mass[i],
                    Status = p.Status[i], Vertex = p.Vertex[i], Momentum = p.Momentum[i], Time = p.Time[i], Endpoint = p.Endpoint[i], HasEndpoint = p.HasEndpoint[i],
                    Parent = p.Parent[i] >= 0 ? p.Parent[i] + particles : -1, Source = p.Source[i], TimePlaced = p.TimePlaced[i],
                });
            TrackPointTable tp = e.TrackPoints;
            for (int i = 0; i < tp.Count; i++)
                builder.Add(new TrackPoint
                {
                    Stage = tp.Stage[i], Collection = e.CollectionName(ItemKind.TrackPoint, i), Id = tp.Id[i], Position = tp.Position[i], Momentum = tp.Momentum[i],
                    HasMomentum = tp.HasMomentum[i], Time = tp.Time[i], PathLength = tp.PathLength[i], Owner = Moved(tp.Owner[i], particles, points, hits, clusters, tracks),
                    TimePlaced = tp.TimePlaced[i],
                });
            HitTable h = e.Hits;
            for (int i = 0; i < h.Count; i++)
                builder.Add(new Hit
                {
                    Stage = h.Stage[i], Collection = e.CollectionName(ItemKind.Hit, i), Id = h.Id[i], Position = h.Position[i], Energy = h.Energy[i], Time = h.Time[i],
                    CellId = h.CellId[i], Particle = h.Particle[i] >= 0 ? h.Particle[i] + particles : -1,
                });
            ClusterTable c = e.Clusters;
            for (int i = 0; i < c.Count; i++)
                builder.Add(new Cluster
                {
                    Stage = c.Stage[i], Collection = e.CollectionName(ItemKind.Cluster, i), Id = c.Id[i], Position = c.Position[i], Energy = c.Energy[i], Time = c.Time[i], Size = c.Size[i],
                });
            TrackTable t = e.Tracks;
            for (int i = 0; i < t.Count; i++)
                builder.Add(new Track
                {
                    Stage = t.Stage[i], Collection = e.CollectionName(ItemKind.Track, i), Id = t.Id[i], QOverP = t.QOverP[i], Theta = t.Theta[i], Phi = t.Phi[i],
                    D0 = t.D0[i], Z0 = t.Z0[i], Chi2 = t.Chi2[i], Ndf = t.Ndf[i], FirstPoint = t.FirstPoint[i] >= 0 ? t.FirstPoint[i] + points : -1, PointCount = t.PointCount[i],
                });
            LinkTable l = e.Links;
            for (int i = 0; i < l.Count; i++)
                builder.Add(new Link
                {
                    Stage = l.Stage[i], Collection = e.CollectionName(ItemKind.Link, i), Id = l.Id[i],
                    From = Moved(l.From[i], particles, points, hits, clusters, tracks), To = Moved(l.To[i], particles, points, hits, clusters, tracks), Weight = l.Weight[i],
                });
        }
    }
}
