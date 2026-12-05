using RootView.Physics;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>
    /// The three stages of an event told apart at a glance, whatever the particle style in use:
    /// what was generated in white; what was simulated in the style's own colours (the outreach look's
    /// too); what was reconstructed in a colour that says how it stands against the simulation —
    /// green when it stands for one thing of it, orange when that is ambiguous, red when nothing of the
    /// simulation is there (<see cref="RecoQuality"/>), hits and tracks alike. What the reconstruction
    /// missed stays in the simulation's colours, drawn open: a hit as a ring, a particle's path dashed.
    /// What was merged into the event from other sources (background) is drawn in a colour of its own
    /// at every stage: its particles, their simulated hits, and what was reconstructed of it alone.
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

        public static Color Generated = new Color(0.97f, 0.97f, 0.97f, 1f);
        /// <summary>The simulation's colour where one colour must stand for the stage (a badge, the legend): in the scene, what was simulated keeps the particle style's own colours.</summary>
        public static Color Simulated = new Color(0.35f, 0.65f, 1.00f, 1f);
        /// <summary>What the reconstruction missed, in the legend: drawn open, in the simulation's colours.</summary>
        public static Color Missed = new Color(0.80f, 0.80f, 0.80f, 1f);

        /// <summary>The one colour that stands for a stage wherever a stage is named: generated white, simulated blue, reconstructed green.</summary>
        public static Color Key(Stage stage) => stage == Stage.Generator ? Generated : stage == Stage.Simulation ? Simulated : Good;

        public static Color Good = new Color(0.15f, 1.00f, 0.30f, 1f);
        public static Color Ambiguous = new Color(1.00f, 0.60f, 0.05f, 1f);
        public static Color Wrong = new Color(1.00f, 0.13f, 0.13f, 1f);

        /// <summary>
        /// What is reconstructed and not judged, in an event held against its simulation: hits and tracks of a
        /// collection the event holds nothing to compare with (no simulation of its detector, no links). A quiet grey teal, apart from the judged colours, the
        /// generated white and the simulated blue, on the dark outreach ground and the editor's alike.
        /// </summary>
        public static Color NotJudged = new Color(0.50f, 0.70f, 0.66f, 1f);

        /// <summary>The detector's own noise among the reconstructed hits: there, and out of the way.</summary>
        public static Color Noise = new Color(0.55f, 0.45f, 0.85f, 1f);

        /// <summary>
        /// What was merged into the event from other sources (<see cref="Particle.Source"/>: beam gas,
        /// synchrotron radiation, another collision), whatever its stage: a muted sand, apart from the judged
        /// colours, the noise and the not judged.
        /// </summary>
        public static Color Background = new Color(0.85f, 0.72f, 0.45f, 1f);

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

        /// <summary>
        /// Draw what was merged into the event from other sources: its particles and their simulated hits, and
        /// what was reconstructed of it alone (<see cref="Reconstructed.Background"/>). One switch for all of it.
        /// </summary>
        public static bool ShowBackground
        {
            get => Shows(Reconstructed.Background);
            set => Show(Reconstructed.Background, value);
        }

        /// <summary>The line style a missed particle's path is drawn with (ROOT's 2: dashed).</summary>
        public const int MissedLineStyle = 2;

        /// <summary>The line style a generated particle's path is drawn with beside its simulated track (ROOT's 2: dashed).</summary>
        public const int BesideSimulationLineStyle = 2;

        /// <summary>
        /// The line style of a particle's path: its rule's, except for a generated particle whose simulated
        /// track is drawn too (the generator's path and Geant4's of the same particle, both shown): dashed,
        /// so that the two are told apart where they lie over one another. A generated particle with no
        /// simulated copy drawn keeps its rule's style (solid, for a charged one): its path is its only line.
        /// A rule with a style of its own keeps it.
        /// </summary>
        public static int LineStyleOf(Physics.Event e, int particle, int ruleStyle, EventFilter filter)
        {
            if (ruleStyle > 1 || e == null || filter == null || particle < 0 || particle >= e.Particles.Count) return ruleStyle;
            ParticleTable p = e.Particles;
            if (p.Stage[particle] != Stage.Generator || p.Status[particle] != ParticleStatus.Primary) return ruleStyle;
            return filter.Simulation && filter.WasSimulated(e, particle) ? BesideSimulationLineStyle : ruleStyle;
        }

        /// <summary>
        /// The colour of something reconstructed. Not judged (<see cref="Reconstructed.Unknown"/>): in an event
        /// held against its simulation, the quiet colour of its own (<see cref="NotJudged"/>); in an event with
        /// nothing to hold it against, the reconstruction's plain colour (the good one's, as the legend's "reconstructed").
        /// </summary>
        public static Color Of(Reconstructed quality, bool compared = false) =>
            quality == Reconstructed.Wrong ? Wrong : quality == Reconstructed.Noise ? Noise : quality == Reconstructed.Ambiguous ? Ambiguous
            : quality == Reconstructed.Background ? Background : quality == Reconstructed.Unknown && compared ? NotJudged : Good;

        /// <summary>A stage's colour over a style's own, keeping the style's opacity; the simulation's is the style's.</summary>
        /// <remarks>
        /// <paramref name="greyGenerated"/> is false where white would take away what the picture is of: an
        /// event that is its generation alone (the gun, with no simulation), or a style that colours
        /// every particle by a quantity. <paramref name="background"/>: the item is of what was merged into the
        /// event from another source, drawn in <see cref="Background"/> whatever its stage.
        /// </remarks>
        public static Color Over(Color style, Stage stage, Reconstructed quality = Reconstructed.Unknown, bool greyGenerated = true, bool compared = false, bool background = false)
        {
            if (!on) return style;
            if (background)
            {
                Color b = Background;
                b.a = style.a;
                return b;
            }
            if (stage == Stage.Simulation) return style;
            if (stage == Stage.Generator && !greyGenerated) return style;
            Color c = stage == Stage.Generator ? Generated : Of(quality, compared);
            c.a = style.a;
            return c;
        }
    }
}
