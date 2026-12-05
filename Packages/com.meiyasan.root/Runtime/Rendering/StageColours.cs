using RootView.Physics;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>
    /// The three stages of an event told apart at a glance, whatever the particle style in use:
    /// what was generated in grey; what was simulated in the style's own colours (the outreach look's
    /// too); what was reconstructed in a colour that says how it stands against the simulation —
    /// green when it stands for one thing of it, orange when that is ambiguous, red when nothing of the
    /// simulation is there (<see cref="RecoQuality"/>). What the reconstruction missed stays in the
    /// simulation's colours, drawn open: a hit as a ring, a particle's path dashed.
    /// </summary>
    public static class StageColours
    {
        private static bool on = true;

        /// <summary>Tell the stages apart by colour. Off: every stage in the particle style's colours.</summary>
        public static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                EventQueue.NotifyStyleChanged(); // the layers build again
            }
        }

        public static Color Generated = new Color(0.62f, 0.63f, 0.67f, 1f);
        /// <summary>The simulation's colour where one colour must stand for the stage (a badge, the legend): in the scene, what was simulated keeps the particle style's own colours.</summary>
        public static Color Simulated = new Color(0.35f, 0.65f, 1.00f, 1f);
        /// <summary>What the reconstruction missed, in the legend: drawn open, in the simulation's colours.</summary>
        public static Color Missed = new Color(0.80f, 0.80f, 0.80f, 1f);

        /// <summary>The one colour that stands for a stage wherever a stage is named: generated grey, simulated blue, reconstructed green.</summary>
        public static Color Key(Stage stage) => stage == Stage.Generator ? Generated : stage == Stage.Simulation ? Simulated : Good;

        public static Color Good = new Color(0.15f, 1.00f, 0.30f, 1f);
        public static Color Ambiguous = new Color(1.00f, 0.60f, 0.05f, 1f);
        public static Color Wrong = new Color(1.00f, 0.13f, 0.13f, 1f);

        /// <summary>The detector's own noise among the reconstructed hits: there, and out of the way.</summary>
        public static Color Noise = new Color(0.55f, 0.45f, 0.85f, 1f);

        // What of the reconstruction is drawn, by how it stands against the simulation: one bit a quality.
        private static int hidden;
        private static bool showMissed = true;

        /// <summary>Whether what was reconstructed this well is drawn (a click on its colour in the legend).</summary>
        public static bool Shows(Reconstructed quality) => (hidden & (1 << (int)quality)) == 0;

        /// <summary>Draws, or leaves out, what was reconstructed this well.</summary>
        public static void Show(Reconstructed quality, bool show)
        {
            int now = show ? hidden & ~(1 << (int)quality) : hidden | (1 << (int)quality);
            if (now == hidden) return;
            hidden = now;
            EventQueue.NotifyStyleChanged();
        }

        /// <summary>Draw what the reconstruction missed (rings, dashed paths); off, those simulated hits and paths are left out.</summary>
        public static bool ShowMissed
        {
            get => showMissed;
            set
            {
                if (showMissed == value) return;
                showMissed = value;
                EventQueue.NotifyStyleChanged();
            }
        }

        /// <summary>Whether any colour of the legend is switched off.</summary>
        public static bool AnyHidden => hidden != 0 || !showMissed;

        /// <summary>Everything of the legend drawn again.</summary>
        public static void ShowAll()
        {
            if (!AnyHidden) return;
            hidden = 0;
            showMissed = true;
            EventQueue.NotifyStyleChanged();
        }

        /// <summary>Draw the reconstructed hits that are the detector's noise (<see cref="Reconstructed.Noise"/>).</summary>
        public static bool ShowNoise
        {
            get => Shows(Reconstructed.Noise);
            set => Show(Reconstructed.Noise, value);
        }

        /// <summary>The line style a missed particle's path is drawn with (ROOT's 2: dashed).</summary>
        public const int MissedLineStyle = 2;

        /// <summary>The colour of something reconstructed; with nothing to compare it with, the good one's.</summary>
        public static Color Of(Reconstructed quality) =>
            quality == Reconstructed.Wrong ? Wrong : quality == Reconstructed.Noise ? Noise : quality == Reconstructed.Ambiguous ? Ambiguous : Good;

        /// <summary>A stage's colour over a style's own, keeping the style's opacity; the simulation's is the style's.</summary>
        /// <remarks>
        /// <paramref name="greyGenerated"/> is false where grey would take away what the picture is of: an
        /// event that is its generation alone (the gun, with no simulation), or a style that colours
        /// every particle by a quantity.
        /// </remarks>
        public static Color Over(Color style, Stage stage, Reconstructed quality = Reconstructed.Unknown, bool greyGenerated = true)
        {
            if (!on || stage == Stage.Simulation) return style;
            if (stage == Stage.Generator && !greyGenerated) return style;
            Color c = stage == Stage.Generator ? Generated : Of(quality);
            c.a = style.a;
            return c;
        }
    }
}
