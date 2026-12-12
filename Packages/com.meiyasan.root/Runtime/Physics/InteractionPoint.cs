using System;
using System.Collections.Generic;

namespace RootView.Physics
{
    /// <summary>
    /// Where an event happened: the point its primaries leave from. What a view turns about, and
    /// what "the vertex" means to anything that is not a particle.
    /// </summary>
    public static class InteractionPoint
    {
        /// <summary>
        /// Where an event's collision happens, in the detector's frame (cm): the vertex of the own primary its impact is
        /// the start of (<see cref="FrameCollisions.ImpactPrimary"/>: of a frame of several collisions, the candidate's,
        /// <see cref="EventFilter.ImpactTime"/>); else, for an event with no collision's start at all (no list of its
        /// collisions, no own primary with a time), of its earliest primary, or of its earliest particle of any kind if none
        /// is marked primary, one that is not the reconstruction's before one that is at the same time (a reconstruction
        /// placed at the impact has no vertex of its own to give). What was merged into the event from another source
        /// (background) is not its primary. False for an event without particles; for one whose impact is the start of a
        /// collision the file holds no primary of (a collision a frame lists, whose particles the event does not hold); and
        /// for one whose impact is no start's though its file says its collisions (a list that names none, several starts it
        /// prefers none of): no other collision's vertex stands for it.
        /// </summary>
        public static bool TryFind(Event source, out Vec3 point)
        {
            point = default;
            if (source == null) return false;
            ParticleTable particles = source.Particles;
            if (particles.Count == 0) return false;
            FrameCollisions collisions = FrameCollisions.Of(source);
            int own = collisions.ImpactPrimary;
            if (own >= 0 && own < particles.Count)
            {
                point = particles.Vertex[own];
                return true;
            }
            if (collisions.ImpactStart >= 0 || collisions.Starts.Count > 0 || collisions.Listed != null) return false;
            int found = -1;
            bool foundPrimary = false;
            for (int i = 0; i < particles.Count; i++)
            {
                bool primary = particles.Status[i] == ParticleStatus.Primary && !particles.IsBackground(i);
                if (foundPrimary && !primary) continue;
                bool earlier = found >= 0 && (particles.Time[i] < particles.Time[found]
                                              || (particles.Time[i] == particles.Time[found] && particles.Stage[found] == Stage.Reconstruction && particles.Stage[i] != Stage.Reconstruction));
                if (found < 0 || (primary && !foundPrimary) || earlier)
                {
                    found = i;
                    foundPrimary = primary;
                }
            }
            if (found < 0) return false;
            point = particles.Vertex[found];
            return true;
        }

        /// <summary>
        /// The collision alone, as its generator made it: the final-state particles that leave the
        /// interaction point and the beams that arrive there (particles without a parent that end at
        /// it), turned by <paramref name="turnRadians"/> about the beam axis (z). Everything else is
        /// left out: the generator's intermediate particles, and what a time frame laid over the
        /// collision (other collisions, beam gas, synchrotron photons), which does not come from that
        /// point. A primary's parent left out becomes none. Empty for an event without particles.
        /// </summary>
        public static Event Collision(Event source, double turnRadians = 0)
        {
            if (source == null || !TryFind(source, out Vec3 point)) return Event.Empty;
            ParticleTable p = source.Particles;
            // Only the generator's: a simulation of the event is made again from these.
            var kept = new List<int>();
            for (int i = 0; i < p.Count; i++)
            {
                if (p.Stage[i] != Stage.Generator || p.IsBackground(i)) continue;
                bool leaves = p.Status[i] == ParticleStatus.Primary && (p.Vertex[i] - point).Magnitude <= Paths.BeamEndsAtVertexCm;
                bool arrives = p.Status[i] != ParticleStatus.Primary && p.Parent[i] < 0 && p.HasEndpoint[i] && (p.Endpoint[i] - point).Magnitude <= Paths.BeamEndsAtVertexCm;
                if (leaves || arrives) kept.Add(i);
            }
            var index = new Dictionary<int, int>();
            for (int k = 0; k < kept.Count; k++) index[kept[k]] = k;
            double cos = Math.Cos(turnRadians), sin = Math.Sin(turnRadians);
            Vec3 Turn(Vec3 v) => new Vec3(cos * v.X - sin * v.Y, sin * v.X + cos * v.Y, v.Z);
            var builder = new EventBuilder { Header = source.Header };
            foreach (int i in kept)
            {
                bool primary = p.Status[i] == ParticleStatus.Primary;
                builder.Add(new Particle
                {
                    Stage = Stage.Generator, Collection = source.CollectionName(ItemKind.Particle, i), Id = p.Id[i], Pdg = p.Pdg[i], Charge = p.Charge[i], Mass = p.Mass[i],
                    Status = p.Status[i], Time = p.Time[i], HasEndpoint = p.HasEndpoint[i],
                    // the beams stay as they came (along the beamline, with its crossing angle); what leaves the point is turned about it
                    Vertex = primary ? point + Turn(p.Vertex[i] - point) : p.Vertex[i],
                    Momentum = primary ? Turn(p.Momentum[i]) : p.Momentum[i],
                    Endpoint = primary ? point + Turn(p.Endpoint[i] - point) : p.Endpoint[i],
                    Parent = index.TryGetValue(p.Parent[i], out int parent) ? parent : -1, Source = p.Source[i],
                });
            }
            return builder.Build();
        }
    }
}
