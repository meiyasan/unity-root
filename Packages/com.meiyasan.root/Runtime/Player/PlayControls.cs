using System.Collections.Generic;
using RootView.Physics;
using RootView.Plots;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Player
{
    /// <summary>
    /// What the controls shown while playing do, apart from how they are drawn: the play panel
    /// (<see cref="PlayPanel"/>, immediate-mode) and a project's HUD both press these. The event
    /// player's bar, the slow-down, the filter's momentum, the views to look from, the particles
    /// listed, a plot made, the field shown.
    /// </summary>
    public static class PlayControls
    {
        // ---- the camera: turned round the collision, the figure walked, or turning by itself -------------

        /// <summary>How the camera is moved in play.</summary>
        public enum CameraMode
        {
            /// <summary>Round the collision: a drag turns it, the wheel brings it nearer (<see cref="OutreachCamera"/>).</summary>
            Orbit,
            /// <summary>Behind the figure or through its eyes, W A S D walking it (<see cref="PlayableHuman"/>).</summary>
            Walk,
            /// <summary>Attract mode: the camera turns round the collision by itself and the events follow one another; any drag, wheel or key ends it.</summary>
            Attract,
        }

        public static readonly string[] CameraNames = { "Orbit", "Walk", "Attract" };
        public static readonly string[] CameraTips =
        {
            "Turn round the collision: drag in the picture to turn, the wheel to come nearer; a click picks a part",
            "Walk the figure: W A S D, Space and Shift up and down, Ctrl fast, V through its eyes; drag to look round",
            "Attract mode: the camera turns by itself and the events play one after another; a drag, the wheel or a key ends it",
        };

        private static CameraMode camera = CameraMode.Orbit;
        private static EventPlayer.EndAction endBeforeAttract;
        private static bool continuousBeforeAttract;

        /// <summary>Told when the camera's mode changes, with the mode left.</summary>
        public static event System.Action<CameraMode> CameraChanged;

        /// <summary>How the camera is moved now. Attract mode plays the events one after another; left, they play as chosen before.</summary>
        public static CameraMode Camera
        {
            get => camera;
            set
            {
                if (camera == value) return;
                CameraMode was = camera;
                camera = value;
                if (value == CameraMode.Attract)
                {
                    endBeforeAttract = EventPlayer.AtTheEnd;
                    continuousBeforeAttract = EventPlayer.Continuous;
                    EventPlayer.AtTheEnd = EventPlayer.EndAction.Next;
                    EventPlayer.Continuous = true;
                    if (EventPlayer.Events.Count > 0)
                    {
                        if (EventPlayer.Index < 0) EventPlayer.Show(0);
                        if (!EventPlayer.Playing) EventPlayer.Play();
                    }
                }
                else if (was == CameraMode.Attract)
                {
                    EventPlayer.AtTheEnd = endBeforeAttract;
                    EventPlayer.Continuous = continuousBeforeAttract;
                }
                CameraChanged?.Invoke(was);
            }
        }

        // ---- what is drawn over the detector -----------------------------------------------------------

        private const string NamesKey = "RootView.Play.Names";

        /// <summary>Whether the parts' names are written over the picture: the one under the pointer and the one picked out. Off unless asked for; kept for next time.</summary>
        public static bool ShowNames
        {
            get => PlayerPrefs.GetInt(NamesKey, 0) != 0;
            set => PlayerPrefs.SetInt(NamesKey, value ? 1 : 0);
        }

        /// <summary>Whether the magnetic field is drawn on the detector played: its volume, its lines and its magnets (which follow the volume); false if it has none.</summary>
        public static bool FieldShown
        {
            get
            {
                DetectorRenderer d = PlayDirector.Current != null ? PlayDirector.Current.Detector : null;
                if (d == null) return false;
                FieldVolume volume = d.GetComponent<FieldVolume>();
                FieldLines lines = d.GetComponent<FieldLines>();
                return (volume != null && volume.Field != null && volume.Visible) || (lines != null && lines.Shown);
            }
            set
            {
                DetectorRenderer d = PlayDirector.Current != null ? PlayDirector.Current.Detector : null;
                if (d == null) return;
                FieldVolume volume = d.GetComponent<FieldVolume>();
                if (volume != null && volume.Field != null) volume.Visible = value;
                FieldLines lines = d.GetComponent<FieldLines>();
                if (lines != null) lines.Shown = value;
            }
        }

        /// <summary>Whether the detector played has a field to draw at all.</summary>
        public static bool HasField
        {
            get
            {
                DetectorRenderer d = PlayDirector.Current != null ? PlayDirector.Current.Detector : null;
                if (d == null) return false;
                FieldVolume volume = d.GetComponent<FieldVolume>();
                FieldLines lines = d.GetComponent<FieldLines>();
                return (volume != null && volume.Field != null) || (lines != null && lines.Lines > 0);
            }
        }

        // ---- the event player ------------------------------------------------------------------

        /// <summary>Plays the event shown, or pauses it.</summary>
        public static void PlayOrPause()
        {
            if (EventPlayer.Playing) EventPlayer.Pause();
            else EventPlayer.Play();
        }

        /// <summary>How many events are kept to play.</summary>
        public static int Kept => EventPlayer.Events.Count;

        /// <summary>Whether the event shown takes any time to play (one that does not has no clock to move).</summary>
        public static bool Playable
        {
            get
            {
                Physics.Event current = EventQueue.Current;
                return !current.IsEmpty && current.TimeMax > current.TimeMin;
            }
        }

        /// <summary>Which event is shown, of how many of its list: "10 of 17 fired", "none of 17", "none" (<see cref="EventPlayer.Counter"/>).</summary>
        public static string EventText => EventPlayer.Counter;

        /// <summary>Where the clock is in the event shown, from its beginning, and how long it lasts: "42.79 / 65.01 ns".</summary>
        public static string TimeText
        {
            get
            {
                Physics.Event current = EventQueue.Current;
                if (current.IsEmpty) return "";
                return $"{EventQueue.Clock - current.TimeMin:F2} / {current.TimeMax - current.TimeMin:F2} ns";
            }
        }

        /// <summary>The clock put at a time of the event shown (ns), the player paused: a drag on its slider.</summary>
        public static void ScrubTo(double timeNs)
        {
            EventPlayer.Pause();
            EventPlayer.Seek(timeNs);
        }

        /// <summary>A small step of the clock, forwards (1) or back (-1), paused: a film stepped a frame.</summary>
        public static void StepClock(int direction) => EventPlayer.Step(0.02 * Mathf.Sign(direction));

        /// <summary>The slow-down a step of ten slower (1) or faster (-1).</summary>
        public static void SlowDown(int direction)
        {
            int at = EventPlayer.SlowDownIndex + (direction > 0 ? 1 : -1);
            if (at >= 0 && at < EventPlayer.SlowDownsPerNs.Length) EventPlayer.SecondsPerNanosecond = EventPlayer.SlowDownsPerNs[at];
        }

        // ---- what happens at the end of an event, kept between sessions -----------------------

        private const string EndKey = "RootView.Play.AtTheEnd";

        /// <summary>
        /// What happens when the event shown has played to its end: stop there (the clock at its last
        /// time, every track drawn whole), play it again, or go on to the next. Chosen here, it is kept
        /// for the next session (<see cref="RecallEndChoice"/>).
        /// </summary>
        public static EventPlayer.EndAction EndChoice
        {
            get => EventPlayer.AtTheEnd;
            set
            {
                if (EventPlayer.AtTheEnd != value) EventPlayer.AtTheEnd = value;
                PlayerPrefs.SetInt(EndKey, (int)value);
            }
        }

        /// <summary>The choices of <see cref="EndChoice"/>, as a control writes them, and what each does.</summary>
        public static readonly string[] EndNames = { "Stop at the end", "Loop", "Next" };
        public static readonly string[] EndTips =
        {
            "At the end of the event, stop there: the clock halts at its last time and every track stays drawn whole",
            "At the end of the event, play it again from its beginning",
            "At the end of the event, go on to the next one (after the last, the first again)",
        };

        /// <summary>
        /// The end choice and the grace time kept from a session before, put back. In the editor the
        /// session of the editor's own windows already keeps them (what is chosen there is what plays):
        /// only a built player takes them from here.
        /// </summary>
        public static void RecallEndChoice()
        {
#if !UNITY_EDITOR
            if (PlayerPrefs.HasKey(HoldKey)) EventPlayer.HoldSeconds = Mathf.Max(0f, PlayerPrefs.GetFloat(HoldKey));
            if (!PlayerPrefs.HasKey(EndKey)) return;
            int kept = PlayerPrefs.GetInt(EndKey);
            if (kept >= 0 && kept <= (int)EventPlayer.EndAction.Next) EventPlayer.AtTheEnd = (EventPlayer.EndAction)kept;
#endif
        }

        /// <summary>The end choice kept for next time, as it is now (however it was chosen).</summary>
        public static void KeepEndChoice() => PlayerPrefs.SetInt(EndKey, (int)EventPlayer.AtTheEnd);

        /// <summary>The end choice as kept for next time (-1: none kept).</summary>
        public static int KeptEndChoice => PlayerPrefs.GetInt(EndKey, -1);

        // ---- the grace time at the end of an event, kept between sessions ---------------------

        private const string HoldKey = "RootView.Play.HoldSeconds";

        /// <summary>
        /// How long an event that has played to its end stays there, whole, before it begins again or
        /// the next one does (<see cref="EventPlayer.HoldSeconds"/>), seconds; 0: at once. Chosen here,
        /// it is kept for the next session (<see cref="RecallEndChoice"/>).
        /// </summary>
        public static double HoldChoice
        {
            get => EventPlayer.HoldSeconds;
            set
            {
                EventPlayer.HoldSeconds = value;
                PlayerPrefs.SetFloat(HoldKey, (float)EventPlayer.HoldSeconds);
            }
        }

        /// <summary>The next of the grace times offered (<see cref="EventPlayer.HoldChoices"/>), after the longest none: what a button that goes round them does.</summary>
        public static void NextHold() => HoldChoice = EventPlayer.HoldChoices[(EventPlayer.HoldChoiceIndex + 1) % EventPlayer.HoldChoices.Length];

        /// <summary>The grace time in words for a button of the bar: "Hold 3 s", "No hold".</summary>
        public static string HoldButtonText => EventPlayer.HoldSeconds > 0 ? "Hold " + EventPlayer.HoldText(EventPlayer.HoldSeconds) : "No hold";

        /// <summary>The grace time kept for next time, as it is now (however it was chosen).</summary>
        public static void KeepHoldChoice() => PlayerPrefs.SetFloat(HoldKey, (float)EventPlayer.HoldSeconds);

        /// <summary>The grace time as kept for next time, seconds (-1: none kept).</summary>
        public static float KeptHoldChoice => PlayerPrefs.GetFloat(HoldKey, -1f);

        // ---- the filter --------------------------------------------------------------------------

        /// <summary>The filter's range on the momentum p, made (off) if there was none: in play its lower end alone is set.</summary>
        public static QuantityRange MomentumRange(EventFilter filter)
        {
            foreach (QuantityRange candidate in filter.Ranges)
                if (candidate != null && candidate.Quantity == "p") return candidate;
            var range = new QuantityRange("p", 0, 20);
            filter.Ranges.Add(range);
            return range;
        }

        /// <summary>The largest momentum of the event shown, GeV (at least 0.1): the reach of the "p above" slider.</summary>
        public static float LargestMomentum
        {
            get
            {
                Physics.Event current = EventQueue.Current;
                float most = 0.1f;
                for (int i = 0; i < current.Particles.Count; i++) most = Mathf.Max(most, (float)current.Particles.Momentum[i].Magnitude);
                return most;
            }
        }

        /// <summary>The momentum below which particles are left out, GeV (0: none left out).</summary>
        public static float MomentumAbove
        {
            get
            {
                QuantityRange range = MomentumRange(EventFilter.Current);
                return range.On ? (float)range.Min : 0f;
            }
            set
            {
                QuantityRange range = MomentumRange(EventFilter.Current);
                range.On = value > 0f;
                range.Min = value;
                float most = LargestMomentum;
                if (range.Max < most) range.Max = most;
                EventFilter.NotifyChanged();
            }
        }

        // ---- the detector ------------------------------------------------------------------------

        /// <summary>How far a section or a cut is worth reaching from the detector's middle, m: across it, not along its longest extent.</summary>
        public static float Reach(DetectorRenderer detector)
        {
            if (detector == null || detector.LastReport == null) return 1f;
            Vector3 size = detector.LastReport.WorldBounds.size;
            float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            return Mathf.Max(1f, Mathf.Ceil(Mathf.Sqrt(Mathf.Max(0f, size.sqrMagnitude - longest * longest))));
        }

        /// <summary>The views a player is offered to look at the detector from.</summary>
        public enum LookFrom { Origin, End, Side, Top, ThreeQuarter }

        /// <summary>The figure turned (or sent back to where it began) to look at the detector from one of the views.</summary>
        public static void Look(PlayableHuman human, DetectorView view, LookFrom from)
        {
            if (human == null || view == null) return;
            switch (from)
            {
                case LookFrom.Origin: human.GoHome(); break;
                case LookFrom.End: human.LookAlong(view.AxisWorld); break;
                case LookFrom.Side: human.LookAlong(-view.DirectionAtAzimuth(0)); break;
                case LookFrom.Top: human.LookAlong(Vector3.down + 0.001f * view.AxisWorld); break;
                case LookFrom.ThreeQuarter: human.LookAlong(Quaternion.Euler(20f, 215f, 0f) * Vector3.forward); break;
            }
        }

        /// <summary>The exploded view switched and set: its separation, and on or off as it eases there.</summary>
        public static void SetExploded(DetectorView view, bool on, float separation)
        {
            bool switched = on != view.Exploded;
            view.Separation = separation;
            if (switched) view.SwitchExploded(on);
        }

        // ---- the particles -----------------------------------------------------------------------

        /// <summary>The particles of the event shown that the filter lets through, the largest momentum first, at most <paramref name="most"/>.</summary>
        public static List<int> ParticlesByMomentum(int most = 60)
        {
            Physics.Event current = EventQueue.Current;
            ParticleTable particles = current.Particles;
            EventFilter filter = EventFilter.Current;
            var order = new List<int>();
            for (int i = 0; i < particles.Count; i++) if (filter.PassesParticle(current, i)) order.Add(i);
            order.Sort((a, b) => particles.Momentum[b].Magnitude.CompareTo(particles.Momentum[a].Magnitude));
            if (order.Count > most) order.RemoveRange(most, order.Count - most);
            return order;
        }

        /// <summary>One particle of the event shown in a line: what it is, its momentum, η, and its stage.</summary>
        public static string ParticleLine(int i)
        {
            ParticleTable particles = EventQueue.Current.Particles;
            Vec3 p = particles.Momentum[i];
            return $"{ParticleName(particles.Pdg[i])}   {p.Magnitude:G3} GeV   η {Eta(p):0.00}   {particles.Stage[i].ToString().ToLowerInvariant()}";
        }

        /// <summary>The pseudorapidity of a momentum.</summary>
        public static double Eta(Vec3 p)
        {
            double m = p.Magnitude;
            return m - System.Math.Abs(p.Z) > 1e-12 ? 0.5 * System.Math.Log((m + p.Z) / (m - p.Z)) : System.Math.Sign(p.Z) * 99;
        }

        /// <summary>
        /// A few names for the commonest codes; any other is written as its code (the editor asks
        /// ROOT's particle table, which a built player does not have).
        /// </summary>
        public static string ParticleName(int pdg)
        {
            switch (pdg)
            {
                case 11: return "e−"; case -11: return "e+"; case 13: return "μ−"; case -13: return "μ+";
                case 22: return "γ"; case 211: return "π+"; case -211: return "π−"; case 111: return "π0";
                case 321: return "K+"; case -321: return "K−"; case 2212: return "p"; case -2212: return "p̄";
                case 2112: return "n"; case -2112: return "n̄"; case 12: case -12: case 14: case -14: return "ν";
                default: return pdg.ToString();
            }
        }

        // ---- a plot made in play -----------------------------------------------------------------

        /// <summary>What a plot made in play is of: the particles or the hits.</summary>
        public static readonly ItemKind[] PlotKinds = { ItemKind.Particle, ItemKind.Hit };
        /// <summary>Which stage it takes: the one shown, or one of the three.</summary>
        public static readonly string[] PlotStages = { "shown", "Generator", "Simulation", "Reconstruction" };

        /// <summary>The quantities a plot of a kind can be drawn of.</summary>
        public static List<string> PlotQuantities(ItemKind kind)
        {
            var names = new List<string>();
            foreach (Quantity q in Quantities.For(kind)) names.Add(q.Name);
            return names;
        }

        /// <summary>A plot's name as its button says it: "Draw p of the particles (simulation)".</summary>
        public static string PlotTitle(ItemKind kind, string quantity, int stage) =>
            $"Draw {quantity} of the {kind.ToString().ToLowerInvariant()}s" + (stage <= 0 ? "" : $" ({PlotStages[stage].ToLowerInvariant()})");

        /// <summary>
        /// A plot of one quantity made and added to the plots, filling as events play: its range from
        /// the event shown, with a little room either side.
        /// </summary>
        public static LiveHistogram MakePlot(ItemKind kind, string quantity, int stage)
        {
            Physics.Event current = EventQueue.Current;
            stage = Mathf.Clamp(stage, 0, PlotStages.Length - 1);
            var d = new HistogramDef { Name = quantity + (stage == 0 ? "" : "  (" + PlotStages[stage].ToLowerInvariant() + ")"), Kind = kind, X = quantity, Stage = stage == 0 ? string.Empty : PlotStages[stage], Accumulate = true };
            if (Quantities.TryGet(kind, quantity, out Quantity q) && current.Count(kind) > 0)
            {
                double low = double.MaxValue, high = double.MinValue;
                for (int i = 0; i < current.Count(kind); i++)
                {
                    double v = q.Evaluate(current, i);
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    low = System.Math.Min(low, v);
                    high = System.Math.Max(high, v);
                }
                if (high > low) { double room = 0.05 * (high - low); d.XBins = new Binning(40, low - room, high + room); }
                else if (high == low) d.XBins = new Binning(40, low - 0.5, high + 0.5);
            }
            d.Id = System.Guid.NewGuid().ToString("N");
            var plot = new LiveHistogram(d);
            PlotBook.Histograms.Add(plot);
            plot.Listen();
            return plot;
        }

        /// <summary>A plot painter for a game's picture: a pane of dark glass, not a sheet of white paper.</summary>
        public static PlotPainter DarkPainter() => new PlotPainter
        {
            Background = new Color(0.06f, 0.06f, 0.08f, 0.82f), Ink = new Color(0.92f, 0.92f, 0.92f, 1f), Line = new Color(0.45f, 0.75f, 1f, 1f),
        };
    }

    /// <summary>
    /// The magnetic field shown in play: as chosen in the editor, its map scaled, or a uniform one
    /// instead. What is drawn only: the tracks of an event were followed through the field it was made in.
    /// </summary>
    public sealed class PlayFieldChoice
    {
        public bool UniformInstead;
        public float UniformTesla = 1.7f, MapScale = 1f;
        private IField chosenInEditor;

        /// <summary>The field chosen in the editor (noted the first time it is asked for).</summary>
        public IField ChosenInEditor(FieldVolume field)
        {
            if (chosenInEditor == null && field != null) chosenInEditor = field.Field;
            return chosenInEditor;
        }

        /// <summary>Whether the field chosen in the editor is a map that can be scaled.</summary>
        public bool IsMap(FieldVolume field) => ChosenInEditor(field) is GridField;

        /// <summary>The map's scale set (a map's alone), and the field drawn again.</summary>
        public void SetMapScale(PlayDirector director, FieldVolume field, float scale)
        {
            MapScale = scale;
            if (ChosenInEditor(field) is GridField map) map.Scale = scale;
            Show(director, field);
        }

        /// <summary>The field drawn as chosen: the uniform one or the editor's.</summary>
        public void Show(PlayDirector director, FieldVolume field)
        {
            DetectorRenderer detector = director != null ? director.Detector : null;
            if (detector == null || detector.LastReport == null || field == null) return;
            IField editors = ChosenInEditor(field);
            IField shown = UniformInstead ? new UniformField(new Vec3(0, 0, UniformTesla)) : editors;
            if (shown != null) field.Show(shown, detector.LastReport.DetectorMin, detector.LastReport.DetectorMax);
        }
    }
}
