using System.Collections.Generic;
using Forge.Toolkit;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Player.Hud
{
    /// <summary>
    /// How to move round a detector in play, in four short steps on the Forge Toolkit's step tour, behind
    /// the player bar's Learn button: look round by dragging, walk with W A S D, bring the panels in
    /// with Tab, and play a collision (the next one with ], more fired in the editor). Nothing is
    /// changed by a step but the last, which plays the event shown.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class PlayTour : HudTour
    {
        /// <summary>The tour of the play going on, if any.</summary>
        public static PlayTour Current { get; private set; }

        private List<TourStep> steps;

        public override IReadOnlyList<TourStep> Steps => steps ??= new List<TourStep>
        {
            new TourStep("Look around", "Look", "Drag    look around\nWheel   nearer, further",
                "Hold the left button (or the right) and drag in the picture: the view turns round the figure.",
                "The wheel brings the camera nearer the figure or further behind it.",
                "A click on a part picks it out, its name over it; a click on nothing lets go."),
            new TourStep("Walk", "Walk", "W A S D       walk\nSpace  Shift  up, down\nCtrl          fast\nV             through its eyes",
                "W A S D (or the arrows) walk the figure round the detector, and into it.",
                "Space rises, Shift comes down, Ctrl goes fast. H takes it back to where it began.",
                "Walked into the detector, the figure can carry a cut round itself: the Human figure row of the panel."),
            new TourStep("The panels", "Panels", "Tab   the panels in and out",
                "The picture comes first. Every setting waits in the panel: the cuts, the events, the field, the plots.",
                "Tab, or the bar's last button, brings it in and takes it away.",
                "Keys, at the foot of the panel, lists every key."),
            new TourStep("Play a collision", "Play", "P      play or pause\n]  [   the event after, before",
                "The bar at the foot plays the collision shown: its particles fly out as the clock runs. Drag the clock to any time.",
                "Stop at the end, Loop or Next: what happens when the event is over. Stop leaves it whole.",
                "] shows the next collision. More are fired in the editor (" + Where.EventDisplayEvent + "): each Fire adds one to those played here."),
        };

        protected override void OnEnable()
        {
            Current = this;
            base.OnEnable();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (Current == this) Current = null;
        }

        protected override void Update()
        {
            base.Update();
            HideOutreach();
        }

        private bool outreachHidden;

        // The tour's Outreach switch (it plays round and round by itself, for a show) is not this tour's:
        // the outreach scene has its own camera that turns by itself.
        private void HideOutreach()
        {
            if (outreachHidden) return;
            UnityEngine.UIElements.VisualElement root = GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            if (root == null) return;
            UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(root).ForEach(label =>
            {
                if (outreachHidden || label.text != "Outreach" || label.parent == null) return;
                label.parent.style.display = UnityEngine.UIElements.DisplayStyle.None;
                outreachHidden = true;
            });
        }

        protected override void Enter(int step)
        {
            if (!Application.isPlaying) return;
            // The last step plays the event shown, from where it is.
            if (step == 3 && !EventPlayer.Playing && PlayControls.Playable) EventPlayer.Play();
        }
    }
}
