using RootView.Physics;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>
    /// How the Filtering's cursors (<see cref="FrameOverlay"/>) light the items of the event shown, the one look the hit, track
    /// and tower layers share. A candidate lit: the other candidates' items grey. A collision lit: what of its event is not of
    /// it grey, what is of no collision too. In a frame overlay with no candidate lit, each candidate's reconstruction in its
    /// own colour (<see cref="StageColours.CandidateColour"/>). Nothing is hidden. Worked out once for each build of a layer.
    /// </summary>
    public readonly struct CandidateLight
    {
        private readonly FrameOverlay overlay;
        private readonly int litCandidate;
        private readonly int litCollision;
        private readonly FrameCollisions collisions;
        private readonly bool paints;

        private CandidateLight(FrameOverlay overlay, int litCandidate, int litCollision, FrameCollisions collisions, bool paints)
        {
            this.overlay = overlay;
            this.litCandidate = litCandidate;
            this.litCollision = litCollision;
            this.collisions = collisions;
            this.paints = paints;
        }

        /// <summary>The cursors as they light an event shown; inert (<see cref="Active"/> false) with no overlay and no collision lit.</summary>
        public static CandidateLight For(Physics.Event shown)
        {
            FrameOverlay overlay = FrameOverlay.Of(shown);
            int candidate = FrameOverlay.CandidateLitIn(shown);
            int collision = FrameOverlay.CollisionLitIn(shown);
            Physics.Event target = collision > 0 ? FrameOverlay.Target(shown) : null;
            FrameCollisions of = target != null ? FrameCollisions.Of(target) : null;
            if (of == null) collision = 0;
            bool paints = overlay != null && candidate < 0 && StageColours.On && StageColours.LookOf(Stage.Reconstruction) == StageLook.On;
            return new CandidateLight(overlay, candidate, collision, of, paints);
        }

        /// <summary>Whether the cursors light anything of the event: it is an overlay, or a collision is lit.</summary>
        public bool Active => overlay != null || litCollision > 0;

        /// <summary>
        /// Whether an item (a hit, a particle or a track; a track point by what it is of) is grey: of another candidate than the
        /// one lit, or, a collision lit, of the event lit but not of that collision (of none, too).
        /// </summary>
        public bool Greys(ItemKind kind, int index)
        {
            int local = index;
            if (overlay != null)
            {
                if (litCandidate < 0) return false;
                if (overlay.CandidateOf(kind, index) != litCandidate) return true;
                local = overlay.LocalIndex(kind, index);
            }
            return litCollision > 0 && !collisions.IsOf(litCollision, kind, local);
        }

        /// <summary>
        /// Whether an item is drawn in its candidate's colour, and that colour: in a frame overlay with no candidate lit, what
        /// is reconstructed, while the reconstruction is in colour.
        /// </summary>
        public bool Paints(ItemKind kind, int index, Stage stage, out Color colour)
        {
            colour = default;
            if (!paints || stage != Stage.Reconstruction) return false;
            int place = overlay.CandidateOf(kind, index);
            if (place < 0) return false;
            colour = StageColours.CandidateColour(place);
            return true;
        }
    }
}
