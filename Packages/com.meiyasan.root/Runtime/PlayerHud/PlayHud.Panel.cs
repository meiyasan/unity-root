using System.Collections.Generic;
using System.Text;
using Forge.Toolkit;
using RootView.Physics;
using RootView.Plots;
using RootView.Rendering;
using UnityEngine;
using UnityEngine.UIElements;

namespace RootView.Player.Hud
{
    // The panel the bar brings in: the play panel's settings, as rows of [Hud] properties (made by the
    // toolkit's HudPanel) and, where a list changes with the event, rows made here; each section folds.
    public sealed partial class PlayHud
    {
        private static PlayDirector Director => PlayDirector.Current;
        private static DetectorView View => Director != null ? Director.View : null;
        private static DetectorRenderer Detector => Director != null ? Director.Detector : null;

        // ---- Detector view ---------------------------------------------------------------------------

        [Hud("Section", Section = "Detector view"), Tooltip("Cut the detector open: a wedge about one axis, or a plane across two")]
        private bool Section
        {
            get => View != null && View.Sectional;
            set { if (View != null) View.Sectional = value; }
        }

        // The section's one setting, 0 to 1 of its reach: the plane's place, or the wedge's opening.
        [Hud("  at", Section = "Detector view", Min = 0f, Max = 1f), Tooltip("Where the plane cuts, or how wide the wedge opens")]
        private float SectionAt
        {
            get
            {
                DetectorView view = View;
                if (view == null) return 0f;
                if (!view.SectionIsPlane) return view.OpeningDegrees / 360f;
                PlaneReach(view, out float low, out float high);
                return high > low ? Mathf.InverseLerp(low, high, view.PlaneOffset) : 0f;
            }
            set
            {
                DetectorView view = View;
                if (view == null) return;
                if (!view.SectionIsPlane) { view.OpeningDegrees = value * 360f; return; }
                PlaneReach(view, out float low, out float high);
                view.PlaneOffset = Mathf.Lerp(low, high, value);
            }
        }

        private static void PlaneReach(DetectorView view, out float low, out float high)
        {
            float reach = PlayControls.Reach(Detector);
            view.PlaneRange(out low, out high);
            low = Mathf.Max(low, -reach);
            high = Mathf.Min(high, reach);
        }

        [Hud("  turned", Section = "Detector view", Min = -180f, Max = 180f, Format = "0", Unit = "°"), Tooltip("The wedge turned about its axis")]
        private float Turned
        {
            get => View != null ? View.RotationDegrees : 0f;
            set { if (View != null) View.RotationDegrees = value; }
        }

        [Hud("Dashed outline", Section = "Detector view"), Tooltip("A dashed outline of what is cut away")]
        private bool DashedOutline
        {
            get => View != null && View.OutlineRemoved;
            set { if (View != null) View.OutlineRemoved = value; }
        }

        [Hud("  each part", Section = "Detector view"), Tooltip("The outline of each subsystem inside what is cut away too")]
        private bool OutlineEachPart
        {
            get => View != null && View.OutlineInner;
            set { if (View != null) View.OutlineInner = value; }
        }

        [Hud("Camera cut", Section = "Detector view"), Tooltip("Everything between the eye and a plane in front of it is cut away")]
        private bool CameraCut
        {
            get => View != null && View.CameraCut;
            set { if (View != null) View.CameraCut = value; }
        }

        // From the eye to the far side of the detector.
        private float CameraCutReach
        {
            get
            {
                float through = PlayControls.Reach(Detector);
                if (View != null && Director != null && Director.Camera != null) View.CameraCutRange(Director.Camera, out _, out through);
                return Mathf.Max(1f, Mathf.Ceil(through));
            }
        }

        [Hud("  distance", Section = "Detector view", Min = 0f, Max = 1f), Tooltip("How far in front of the eye the camera's cut lies")]
        private float CameraCutAt
        {
            get => View != null ? Mathf.Clamp01(View.CameraCutDistance / CameraCutReach) : 0f;
            set { if (View != null) View.CameraCutDistance = value * CameraCutReach; }
        }

        [Hud("Human figure", Section = "Detector view"), Tooltip("The figure carries a cut round itself: walk it into the detector to open it there")]
        private bool HumanCut
        {
            get => Director != null && Director.HumanCut != null && Director.HumanCut.enabled;
            set { if (Director != null && Director.HumanCut != null) Director.HumanCut.enabled = value; }
        }

        [Hud("  size", Section = "Detector view", Min = 0f, Max = 1f), Tooltip("How far round the figure its cut reaches")]
        private float HumanRadius
        {
            get => Director != null && Director.HumanCut != null ? Mathf.Clamp01(Director.HumanCut.Radius / HumanReach) : 0f;
            set { if (Director != null && Director.HumanCut != null) Director.HumanCut.Radius = value * HumanReach; }
        }

        private static float HumanReach => 0.5f * PlayControls.Reach(Detector);

        [Hud("  shape", Section = "Detector view"), Tooltip("The shape of the figure's cut")]
        private CutShape HumanShape
        {
            get => Director != null && Director.HumanCut != null ? Director.HumanCut.Shape : CutShape.Sphere;
            set { if (Director != null && Director.HumanCut != null) Director.HumanCut.Shape = value; }
        }

        [Hud("Exploded view", Section = "Detector view"), Tooltip("The parts taken apart along an axis")]
        private bool Exploded
        {
            get => View != null && View.Exploded;
            set { if (View != null) PlayControls.SetExploded(View, value, View.Separation); }
        }

        [Hud("  apart", Section = "Detector view", Min = 0f, Max = DetectorView.MaxSeparation, Format = "0.0"), Tooltip("How far apart the parts are taken")]
        private float Separation
        {
            get => View != null ? View.Separation : 0f;
            set { if (View != null) PlayControls.SetExploded(View, View.Exploded, value); }
        }

        public enum ExplodeAlong { [InspectorName("Beam line")] Auto, X, Y, Z }

        [Hud("  along", Section = "Detector view"), Tooltip("What the parts are taken apart along: the beam line is the detector's longest extent")]
        private ExplodeAlong ExplodeAxis
        {
            get => View != null ? (ExplodeAlong)(int)View.ExplodeAxis : ExplodeAlong.Auto;
            set { if (View != null) View.ExplodeAxis = (ViewAxis)(int)value; }
        }

        [Hud("  seconds", Section = "Detector view", Min = 0f, Max = DetectorView.MaxExplosionSeconds, Format = "0.0", Unit = "s"), Tooltip("How long the parts take to come apart or back")]
        private float ExplodeSeconds
        {
            get => View != null ? View.ExplosionSeconds : 0f;
            set { if (View != null) View.ExplosionSeconds = value; }
        }

        public enum Eyes { [InspectorName("Through its eyes")] FirstPerson, [InspectorName("From behind")] Behind }

        [Hud("See", Section = "Detector view"), Tooltip("The view through the figure's eyes, or from behind it (V)")]
        private Eyes SeeFrom
        {
            get => Director != null && Director.Human != null && Director.Human.FirstPerson ? Eyes.FirstPerson : Eyes.Behind;
            set { if (Director != null && Director.Human != null) Director.Human.FirstPerson = value == Eyes.FirstPerson; }
        }

        [Hud("Labels", Section = "Detector view"), Tooltip("The parts' names over the view: the one under the pointer, the one picked out, the others faint. Off: none (N, or the bar's Labels)")]
        private bool PartNames
        {
            get => PlayControls.ShowNames;
            set => PlayControls.ShowNames = value;
        }

        [Hud("Camera", Section = "Detector view"), Tooltip("Orbit: drag to turn round the collision, the wheel nearer. Walk: W A S D walk the figure. Attract: the camera turns by itself and the events follow one another (C goes round them)")]
        private PlayControls.CameraMode CameraMode
        {
            get => PlayControls.Camera;
            set => PlayControls.Camera = value;
        }

        // ---- Events ------------------------------------------------------------------------------------

        public enum EndOfEvent { [InspectorName("Stop at the end")] Stop, Loop, Next }

        [Hud("At the end", Section = "Events"), Tooltip("What happens when the event has played to its end: stop there, the event whole; play it again; or go on to the next. Kept for next time.")]
        private EndOfEvent AtTheEnd
        {
            get => (EndOfEvent)(int)PlayControls.EndChoice;
            set => PlayControls.EndChoice = (EventPlayer.EndAction)(int)value;
        }

        /// <summary>The grace time at an event's end, as the hold row offers it: <see cref="EventPlayer.HoldChoices"/>, in their order.</summary>
        public enum GraceTime { None, [InspectorName("1 s")] One, [InspectorName("3 s")] Three, [InspectorName("5 s")] Five, [InspectorName("10 s")] Ten }

        [Hud("  hold", Section = "Events"), Tooltip(EventPlayer.HoldTip + " Kept for next time.")]
        private GraceTime HoldAtTheEnd
        {
            get => (GraceTime)EventPlayer.HoldChoiceIndex;
            set => PlayControls.HoldChoice = EventPlayer.HoldChoices[Mathf.Clamp((int)value, 0, EventPlayer.HoldChoices.Length - 1)];
        }

        [Hud("Keep time", Section = "Events"), Tooltip("The event before or after is shown at the same time into it")]
        private bool KeepTime
        {
            get => EventPlayer.KeepTime;
            set => EventPlayer.KeepTime = value;
        }

        [Hud("Slow-down", Section = "Events", Min = 0f, Max = 6f, Step = 1f), Tooltip("How long one nanosecond of the event takes to play, in steps of ten")]
        private int SlowDown
        {
            get => EventPlayer.SlowDownIndex;
            set
            {
                int at = Mathf.Clamp(value, 0, EventPlayer.SlowDownsPerNs.Length - 1);
                EventPlayer.SecondsPerNanosecond = EventPlayer.SlowDownsPerNs[at];
            }
        }

        [Hud("Tracks", Section = "Events"), Tooltip("The particles' tracks drawn")]
        private bool Tracks { get => EventDrawing.ShowTracks; set => EventDrawing.ShowTracks = value; }

        [Hud("Hits", Section = "Events"), Tooltip("The detector's hits drawn")]
        private bool Hits { get => EventDrawing.ShowHits; set => EventDrawing.ShowHits = value; }

        [Hud("Charge +", Section = "Events"), Tooltip("Positive particles shown")]
        private bool Positive { get => EventFilter.Current.Positive; set { EventFilter.Current.Positive = value; EventFilter.NotifyChanged(); } }

        [Hud("Charge −", Section = "Events"), Tooltip("Negative particles shown")]
        private bool Negative { get => EventFilter.Current.Negative; set { EventFilter.Current.Negative = value; EventFilter.NotifyChanged(); } }

        [Hud("Neutral", Section = "Events"), Tooltip("Neutral particles shown")]
        private bool Neutral { get => EventFilter.Current.Neutral; set { EventFilter.Current.Neutral = value; EventFilter.NotifyChanged(); } }

        // The three categories, each off (left out), grey (under the others) or on (in its colours), as the editor's Player
        // sets them: the filter and the highlight in one (StageColours.LookOf); the last one in colour cannot be greyed.
        [Hud("Generated", Section = "Events"), Tooltip("What the generator made. Off: left out. Grey: grey and faint under what is in colour. On: in its colours. " + StageColours.LastInColourTip)]
        private StageLook GeneratedLook { get => StageColours.LookOf(Stage.Generator); set => PlayControls.SetLook(Stage.Generator, value); }

        [Hud("Simulated", Section = "Events"), Tooltip("What the simulation made of it: its particles and hits. Off: left out. Grey: grey and faint under what is in colour. On: in its colours. " + StageColours.LastInColourTip)]
        private StageLook SimulatedLook { get => StageColours.LookOf(Stage.Simulation); set => PlayControls.SetLook(Stage.Simulation, value); }

        [Hud("Reconstructed", Section = "Events"), Tooltip("What the reconstruction made of the detector's hits: its hits, tracks and clusters. Off: left out. Grey: grey and faint under what is in colour. On: in its colours. " + StageColours.LastInColourTip)]
        private StageLook ReconstructedLook { get => StageColours.LookOf(Stage.Reconstruction); set => PlayControls.SetLook(Stage.Reconstruction, value); }

        /// <summary>What the colours of a reconstruction's segmentation into collisions show, as the Reconstructed row's colours offer it.</summary>
        public enum SegmentationShown { Off, Collisions, [InspectorName("Right / wrong")] RightOrWrong, [InspectorName("Kept / dropped")] KeptOrDropped }

        [Hud("  colours", Section = "Events"), Tooltip("What the colours of the reconstruction's segmentation into collisions show, hits and towers alike, while Reconstructed is On. Off: its stage's own colours. Collisions: each hit in the colour of the collision it was put in, what was rejected grey. Right / wrong: whether each was put in the right collision, held against the truth (where the event holds one): right green, shared orange, wrong red, noise rejected rightly grey. Kept / dropped: what the segmentation kept and what it dropped")]
        private SegmentationShown Segmentation
        {
            get => !StageColours.SegmentationOn ? SegmentationShown.Off : (SegmentationShown)((int)StageColours.Segmentation + 1);
            set
            {
                StageColours.SegmentationOn = value != SegmentationShown.Off;
                if (value != SegmentationShown.Off) StageColours.Segmentation = (SegmentationColouring)((int)value - 1);
            }
        }

        // what was merged into the event from other sources: the same switches as the editor's Background row
        [Hud("Background", Section = "Events"), Tooltip("Off: left out. Shown: " + ShowBackgroundTip + ". Highlight: " + HighlightBackgroundTip + " For an event that holds known background.")]
        private BackgroundLook BackgroundShown { get => StageColours.BackgroundLookNow; set => StageColours.SetBackgroundLook(value); }

        // ---- the Filtering: a time frame's candidates laid over one another, what the classifier and the GNN rejected

        [Hud("Frame overlay", Section = "Events"), Tooltip(PlayControls.FrameOverlayTip)]
        private bool FrameOverlayOn { get => FrameOverlay.On; set => FrameOverlay.On = value; }

        [Hud("  hide rejected", Section = "Events"), Tooltip(PlayControls.HideRejectedTip)]
        private bool HideRejected { get => PlayControls.HideRejected; set => PlayControls.HideRejected = value; }

        [Hud("  hide GNN noise", Section = "Events"), Tooltip(PlayControls.HideGnnNoiseTip)]
        private bool HideGnnNoise { get => PlayControls.HideGnnNoise; set => PlayControls.HideGnnNoise = value; }

        [Hud("p above", Section = "Events", Min = 0f, Max = 1f), Tooltip("Particles of less momentum are left out")]
        private float MomentumAbove
        {
            get => Mathf.Clamp01(PlayControls.MomentumAbove / PlayControls.LargestMomentum);
            set => PlayControls.MomentumAbove = value * PlayControls.LargestMomentum;
        }

        // ---- Magnetic field ------------------------------------------------------------------------------

        private readonly PlayFieldChoice fieldChoice = new PlayFieldChoice();
        private static FieldVolume Field => Detector != null ? Detector.GetComponent<FieldVolume>() : null;

        [Hud("Shown", Section = "Magnetic field"), Tooltip("The field drawn: its volume, its lines and its magnets (F, or the bar's Field)")]
        private bool FieldShown
        {
            get => PlayControls.FieldShown;
            set => PlayControls.FieldShown = value;
        }

        [Hud("Look", Section = "Magnetic field"), Tooltip("Lines of equal strength on a slice, a haze in the volume, or both")]
        private FieldLook FieldLooks
        {
            get => Field != null ? Field.Look : FieldLook.Isolines;
            set { if (Field != null) Field.Look = value; }
        }

        // The haze's opacity, or the step between the isolines.
        [Hud("  amount", Section = "Magnetic field", Min = 0f, Max = 1f), Tooltip("The haze's opacity, or the step between the lines in tesla")]
        private float FieldAmount
        {
            get => Field == null ? 0f : Field.Look == FieldLook.Haze ? Field.Opacity : Mathf.InverseLerp(0.02f, 1f, Field.IsoStep);
            set
            {
                if (Field == null) return;
                if (Field.Look == FieldLook.Haze) Field.Opacity = value;
                else Field.IsoStep = Mathf.Lerp(0.02f, 1f, value);
            }
        }

        public enum Slice { [InspectorName("Facing you")] Facing, [InspectorName("x–z")] XZ, [InspectorName("y–z")] YZ }

        [Hud("  slice", Section = "Magnetic field"), Tooltip("The slice the lines are drawn on")]
        private Slice FieldSlice
        {
            get => Field != null ? (Slice)(int)Field.SlicePlane : Slice.Facing;
            set { if (Field != null) Field.SlicePlane = (FieldSlicePlane)(int)value; }
        }

        [Hud("Uniform instead", Section = "Magnetic field"), Tooltip("A uniform field drawn in place of the one chosen in the editor")]
        private bool UniformInstead
        {
            get => fieldChoice.UniformInstead;
            set { fieldChoice.ChosenInEditor(Field); fieldChoice.UniformInstead = value; fieldChoice.Show(Director, Field); }
        }

        [Hud("  strength", Section = "Magnetic field", Min = -4f, Max = 4f, Format = "0.00", Unit = "T"), Tooltip("The uniform field's strength along the beam")]
        private float UniformTesla
        {
            get => fieldChoice.UniformTesla;
            set { fieldChoice.ChosenInEditor(Field); fieldChoice.UniformTesla = value; if (fieldChoice.UniformInstead) fieldChoice.Show(Director, Field); }
        }

        [Hud("Map ×", Section = "Magnetic field", Min = 0f, Max = 2f, Format = "0.00"), Tooltip("The field map chosen in the editor, scaled")]
        private float MapScale
        {
            get => fieldChoice.MapScale;
            set => fieldChoice.SetMapScale(Director, Field, value);
        }

        // ---- Plots ------------------------------------------------------------------------------------------

        [Hud("Shown", Section = "Plots"), Tooltip("The plots drawn in this panel, filling as events play")]
        private bool PlotsShown { get; set; } = true;

        public enum PlotOf { Particles, Hits }

        [Hud("New plot of", Section = "Plots"), Tooltip("What a new plot is made of")]
        private PlotOf MakeOf
        {
            get => makeOf;
            set { makeOf = value; makeQuantity = 0; plotsBuiltFor = null; }
        }
        private PlotOf makeOf;
        private int makeQuantity;

        public enum PlotStage { Shown, Generator, Simulation, Reconstruction }

        [Hud("  stage", Section = "Plots"), Tooltip("Which stage the new plot takes: the one shown, or one of the three")]
        private PlotStage MakeStage { get; set; }

        // ---- Outreach display --------------------------------------------------------------------------------

        private static OutreachDisplay Outreach => Detector != null ? Detector.GetComponent<OutreachDisplay>() : null;

        private static bool OutreachFlag(System.Func<OutreachLook, bool> get) => Outreach != null && get(Outreach.Look);

        private static void SetOutreach(System.Action<OutreachLook> set)
        {
            OutreachDisplay display = Outreach;
            if (display == null) return;
            set(display.Look);
            display.Apply();
        }

        [Hud("Public's picture", Section = "Outreach display"), Tooltip("The public's picture: glass, one colour, towers, cones")]
        private bool OutreachOn { get => OutreachFlag(l => l.On); set => SetOutreach(l => l.On = value); }

        [Hud("Logo and caption", Section = "Outreach display"), Tooltip("The logo and the caption over the picture")]
        private bool OutreachCaption { get => OutreachFlag(l => l.Caption); set => SetOutreach(l => l.Caption = value); }

        [Hud("Towers", Section = "Outreach display"), Tooltip("The calorimeters' energy as towers")]
        private bool OutreachTowers { get => OutreachFlag(l => l.Towers); set => SetOutreach(l => l.Towers = value); }

        [Hud("Jets", Section = "Outreach display"), Tooltip("The jets as cones")]
        private bool OutreachJets { get => OutreachFlag(l => l.Jets); set => SetOutreach(l => l.Jets = value); }

        [Hud("Light", Section = "Outreach display", Min = 0f, Max = 1f), Tooltip("A light where the collision happens: 0 none, 1 the strongest, brighter and larger. It flashes as the collision happens, then stays lit")]
        private float OutreachLight
        {
            get => Outreach != null ? Outreach.Look.Light : OutreachLayer.DefaultLight;
            set
            {
                OutreachDisplay display = Outreach;
                if (display != null) display.SetLight(value); // the light alone drawn again
            }
        }

        [Hud("Neutrals", Section = "Outreach display"), Tooltip("The neutral particles drawn")]
        private bool OutreachNeutrals { get => OutreachFlag(l => l.Neutrals); set => SetOutreach(l => l.Neutrals = value); }

        [Hud("Glass", Section = "Outreach display", Min = 0f, Max = 1f), Tooltip("How much the detector's glass shows")]
        private float OutreachGlass { get => Outreach != null ? Outreach.Look.GlassOpacity : 0f; set => SetOutreach(l => l.GlassOpacity = value); }

        [Hud("Faces", Section = "Outreach display", Min = 0f, Max = 1f), Tooltip("How much the solids' faces show")]
        private float OutreachFaces { get => Outreach != null ? Outreach.Look.FaceOpacity : 0f; set => SetOutreach(l => l.FaceOpacity = value); }

        [Hud("Solid", Section = "Outreach display", Min = 0f, Max = 1f), Tooltip("How much of the detector shows against what is behind it: 0 none, 1 nothing shows through")]
        private float OutreachSolid { get => Outreach != null ? Outreach.Look.Opacity : 0.5f; set => SetOutreach(l => l.Opacity = value); }

        // ---- building the panel ----------------------------------------------------------------------------

        private const string PanelKey = "RootView.Hud";
        private ScrollView panel;
        private readonly List<HudPanel> rows = new List<HudPanel>();
        private readonly HudClasses classes = new HudClasses();
        private VisualElement picked, particles, collections, geometry, plots;
        private Label fieldNote, outreachNote, eventsNote;
        private HudSwitches along, grid, views;
        private HudSwitches candidates, collisionsLit;
        private Label candidateNote, collisionNote;

        private void Build()
        {
            VisualElement root = document != null ? document.rootVisualElement : null;
            if (root == null) return;
            root.Clear();
            rows.Clear();
            root.pickingMode = PickingMode.Ignore;
            if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
            root.AddToClassList("rv-hud");

            panel = new ScrollView(ScrollViewMode.Vertical) { name = "settings" };
            panel.verticalScrollerVisibility = ScrollerVisibility.Hidden;   // the wheel scrolls it
            panel.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            panel.AddToClassList(HudPlayerBar.PanelClass);
            panel.AddToClassList("rv-panel");
            root.Add(panel);

            var head = new VisualElement();
            head.AddToClassList("rv-head");
            head.Add(new Label("Detector") { name = "title" });
            head.Add(new Label("Tab brings this panel in and out. Learn, on the bar, shows how to move round.") { name = "subtitle" });
            panel.Add(head);

            // Detector view
            Title("Detector view");
            Rows("Detector view", "Section", "SectionAt");
            along = new HudSwitches();
            foreach (SectionAxes one in new[] { SectionAxes.X, SectionAxes.Y, SectionAxes.Z })
            {
                SectionAxes axis = one;
                along.Add(one.ToString(), () => View != null && (View.SectionAxes & axis) != 0, () => { if (View != null) View.SectionAxes = DetectorView.ToggledAxes(View.SectionAxes, axis); }, "Cut along " + one + ": one axis is a wedge about it, two the plane they span");
            }
            along.Add("follow", () => View != null && View.FollowCamera, () => { if (View != null) View.FollowCamera = !View.FollowCamera; }, "The wedge turns to face the camera", gapBefore: 8f);
            along.Add("flip", () => View != null && View.PlaneFlip, () => { if (View != null) View.PlaneFlip = !View.PlaneFlip; }, "The other side of the plane cut away");
            Line("  along", along);
            Rows("Detector view", "Turned", "DashedOutline", "OutlineEachPart", "CameraCut", "CameraCutAt", "HumanCut", "HumanRadius", "HumanShape", "Exploded", "Separation", "ExplodeAxis", "ExplodeSeconds");
            grid = new HudSwitches();
            grid.Add("floor", () => Grid != null && Grid.Floor, () => { if (Grid != null) Grid.Floor = !Grid.Floor; }, "A grid on the floor");
            grid.Add("Z", () => Grid != null && Grid.Across, () => { if (Grid != null) Grid.Across = !Grid.Across; }, "A grid across the beam");
            grid.Add("X", () => Grid != null && Grid.Along, () => { if (Grid != null) Grid.Along = !Grid.Along; }, "A grid along the beam");
            grid.Add("facing", () => Grid != null && Grid.FacingView, () => { if (Grid != null) Grid.FacingView = !Grid.FacingView; }, "A grid facing the view");
            Line("Grid", grid);
            views = new HudSwitches();
            void LookButton(string text, PlayControls.LookFrom from, string tip) =>
                views.Add(text, null, () => { if (Director != null) PlayControls.Look(Director.Human, View, from); }, tip);
            LookButton("Origin", PlayControls.LookFrom.Origin, "Back where the figure began (H)");
            LookButton("End", PlayControls.LookFrom.End, "Look along the beam");
            LookButton("Side", PlayControls.LookFrom.Side, "Look from the side");
            LookButton("Top", PlayControls.LookFrom.Top, "Look down from above");
            LookButton("3/4", PlayControls.LookFrom.ThreeQuarter, "Look from three quarters");
            Line("Look from", views);
            Rows("Detector view", "SeeFrom", "PartNames");
            picked = new VisualElement { name = "picked" };
            panel.Add(picked);

            // Events
            Title("Events");
            eventsNote = Note("");
            Rows("Events", "AtTheEnd", "HoldAtTheEnd", "KeepTime");
            Rows("Events", "SlowDown", "Tracks", "Hits", "Positive", "Negative", "Neutral", "GeneratedLook", "SimulatedLook", "ReconstructedLook", "Segmentation", "BackgroundShown", "FrameOverlayOn", "HideRejected", "HideGnnNoise", "MomentumAbove");
            candidates = new HudSwitches();
            Line("  candidate", candidates);
            candidateNote = new Label();
            candidateNote.AddToClassList("rv-note");
            candidates.parent.Add(candidateNote);
            collisionsLit = new HudSwitches();
            Line("  collision", collisionsLit);
            collisionNote = new Label();
            collisionNote.AddToClassList("rv-note");
            collisionsLit.parent.Add(collisionNote);
            filteringFor = null;
            var end = new VisualElement();
            end.AddToClassList("rv-line");
            Action(end, "To the end", "The event at its end, whole: every track drawn, every hit shown", () => EventPlayer.End());
            panel.Add(end);

            Title("Particles");
            particles = new VisualElement { name = "particles" };
            panel.Add(particles);

            Title("Collections");
            collections = new VisualElement { name = "collections" };
            panel.Add(collections);

            Title("Magnetic field");
            fieldNote = Note("");
            Rows("Magnetic field", "FieldShown", "FieldLooks", "FieldAmount", "FieldSlice", "UniformInstead", "UniformTesla", "MapScale");

            Title("Geometry");
            geometry = new VisualElement { name = "geometry" };
            panel.Add(geometry);

            Title("Plots");
            Rows("Plots", "PlotsShown", "MakeOf", "MakeStage");
            plots = new VisualElement { name = "plots" };
            panel.Add(plots);

            Title("Outreach display");
            outreachNote = Note("");
            Rows("Outreach display", "OutreachOn", "OutreachCaption", "OutreachTowers", "OutreachJets", "OutreachLight", "OutreachNeutrals", "OutreachGlass", "OutreachFaces", "OutreachSolid");

            Title("Keys");
            Keys();

            HudSections.Fold(panel, PanelKey, "rv-section");
            RefreshPanel();
        }

        private static DetectorGrid Grid => View != null ? View.GetComponent<DetectorGrid>() : null;

        private void Title(string text)
        {
            var title = new Label(text.ToUpperInvariant());
            title.AddToClassList("rv-section");
            panel.Add(title);
        }

        private Label Note(string text)
        {
            var note = new Label(text);
            note.AddToClassList("rv-note");
            panel.Add(note);
            return note;
        }

        // Some of a section's [Hud] rows, in the order given.
        private void Rows(string section, params string[] members)
        {
            var made = new HudPanel(this, classes, _ => RefreshPanel());
            List<HudField> fields = HudPanel.Fields(GetType());
            foreach (string member in members)
            {
                VisualElement row = made.Make(member);
                if (row == null) continue;
                if (row.ClassListContains(classes.Buttons))
                {
                    // (A choice's buttons come without a name: given one, as the other rows have.)
                    HudField field = fields.Find(f => f.Member == member);
                    row.style.flexGrow = 1;
                    Line(field != null ? field.Label : member, row);
                    continue;
                }
                panel.Add(row);
            }
            rows.Add(made);
        }

        private void Line(string name, VisualElement content)
        {
            var line = new VisualElement();
            line.AddToClassList("rv-line");
            var label = new Label(name);
            label.AddToClassList("rv-name");
            line.Add(label);
            line.Add(content);
            panel.Add(line);
        }

        private static Button Action(VisualElement into, string text, string tip, System.Action click)
        {
            var b = new Button(click) { text = text, tooltip = tip, focusable = false };
            b.AddToClassList("rv-button");
            into.Add(b);
            return b;
        }

        private VisualElement RowOf(string member)
        {
            foreach (HudPanel made in rows)
            {
                VisualElement row = made.Row(member);
                if (row != null) return row;
            }
            return null;
        }

        private void Show(string member, bool shown)
        {
            VisualElement row = RowOf(member);
            if (row != null && row.parent != null && row.parent.ClassListContains("rv-line")) row = row.parent;
            if (row == null) return;
            DisplayStyle want = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (row.style.display != want) row.style.display = want;
        }

        private void Enable(string member, bool on) => RowOf(member)?.SetEnabled(on);

        // Every row as things are now; what is not there (no figure, no field, a plane's own settings) hidden.
        private void RefreshPanel()
        {
            if (panel == null) return;
            PlayDirector director = Director;
            DetectorView view = View;
            bool plane = view != null && view.SectionIsPlane;

            foreach (HudPanel made in rows) made.Refresh();
            along.Refresh(); grid.Refresh();

            Enable("SectionAt", view != null && view.Sectional);
            Show("Turned", !plane);
            Enable("Turned", view != null && view.Sectional);
            Enable("OutlineEachPart", view != null && view.OutlineRemoved);
            Enable("CameraCutAt", view != null && view.CameraCut);
            bool figure = director != null && director.HumanCut != null;
            Show("HumanCut", figure); Show("HumanRadius", figure); Show("HumanShape", figure);
            Enable("HumanRadius", HumanCut); Enable("HumanShape", HumanCut);
            Enable("Separation", Exploded); Enable("ExplodeAxis", Exploded); Enable("ExplodeSeconds", Exploded);
            Show("SeeFrom", director != null && director.Human != null);
            along.SetEnabled(view != null && view.Sectional);
            grid.parent.style.display = Grid != null ? DisplayStyle.Flex : DisplayStyle.None;
            views.parent.style.display = director != null && director.Human != null ? DisplayStyle.Flex : DisplayStyle.None;
            // (The readouts in the detector's own units.)
            SectionReadouts();

            int kept = PlayControls.Kept;
            eventsNote.text = kept == 0 ? "None yet. Read an event file or fire the gun in the editor (" + Where.ReadOrFire + "): those events are played here." : "Event " + PlayControls.EventText + ".";
            // a grace time is for Loop and Next: Stop holds the event at its end for good
            Enable("HoldAtTheEnd", PlayControls.EndChoice != EventPlayer.EndAction.Stop);
            RefreshBackground();
            RefreshFiltering();

            FieldVolume field = Field;
            bool there = field != null && field.Field != null;
            fieldNote.text = !there ? "No field is chosen. Choose one in the editor (" + Where.ViewerField + "): what is chosen there is shown here." : field.Field.Description;
            foreach (string member in new[] { "FieldShown", "FieldLooks", "FieldAmount", "FieldSlice", "UniformInstead", "UniformTesla", "MapScale" }) Show(member, there);
            if (there)
            {
                Show("FieldSlice", field.Look != FieldLook.Haze);
                Enable("UniformTesla", fieldChoice.UniformInstead);
                Show("MapScale", !fieldChoice.UniformInstead && fieldChoice.IsMap(field));
            }

            OutreachDisplay outreach = Outreach;
            outreachNote.text = outreach == null ? "Not set up: switch it on once in the editor (" + Where.ViewerOutreach + ")." : "Its full settings are in the editor (" + Where.ViewerOutreach + ").";
            foreach (string member in new[] { "OutreachOn", "OutreachCaption", "OutreachTowers", "OutreachJets", "OutreachLight", "OutreachNeutrals", "OutreachGlass", "OutreachFaces", "OutreachSolid" })
            {
                Show(member, outreach != null);
                if (member != "OutreachOn") Enable(member, outreach != null && outreach.Look.On);
            }

            RefreshPicked();
            RefreshParticles();
            RefreshCollections();
            RefreshGeometry();
            RefreshPlots();
        }

        // The categories' looks and the background's: a category's Grey refused while it is the last in colour; the
        // segmentation's colours for an event that holds one, while Reconstructed is On; the background's row for an event
        // that holds known background.
        private void RefreshBackground()
        {
            Physics.Event shown = EventQueue.Current;
            foreach ((string member, Stage stage) in new[] { ("GeneratedLook", Stage.Generator), ("SimulatedLook", Stage.Simulation), ("ReconstructedLook", Stage.Reconstruction) })
            {
                VisualElement row = RowOf(member);
                if (row == null || row.childCount <= (int)StageLook.On) continue;
                bool can = StageColours.CanSetLook(stage, StageLook.Grey);
                VisualElement grey = row[(int)StageLook.Grey];
                if (grey.enabledSelf != can) grey.SetEnabled(can);
                grey.tooltip = can ? null : StageColours.LastInColourTip;
                row.tooltip = StageColours.Holds(shown, stage) ? null : "The event shown holds nothing of it.";
            }
            Show("Segmentation", PlayControls.HasSegmentation(shown));
            Enable("Segmentation", StageColours.On && StageColours.LookOf(Stage.Reconstruction) == StageLook.On);
            // Right / wrong: not on a frame overlay, which is not judged
            VisualElement colours = RowOf("Segmentation");
            if (colours != null && colours.childCount > (int)SegmentationShown.RightOrWrong)
            {
                bool judged = !FrameOverlay.IsOverlay(shown);
                VisualElement rightOrWrong = colours[(int)SegmentationShown.RightOrWrong];
                if (rightOrWrong.enabledSelf != judged) rightOrWrong.SetEnabled(judged);
                rightOrWrong.tooltip = judged ? null : "Judge a candidate with Frame overlay off.";
            }
            Show("BackgroundShown", StageColours.HasBackground(shown));
        }

        // The Filtering's rows under the editor Player's conditions; the candidate and collision cursors made again when the
        // event, its collisions or the candidate lit change.
        private void RefreshFiltering()
        {
            Physics.Event shown = EventQueue.Current;
            bool offered = PlayControls.FilteringOffered(shown);
            bool overlay = FrameOverlay.IsOverlay(shown);
            Show("FrameOverlayOn", offered && PlayControls.OverlayOffered(shown));
            Show("HideRejected", offered);
            Show("HideGnnNoise", offered && PlayControls.HasSegmentation(shown));
            if (RowOf("HideRejected") is Toggle hide)
            {
                string said = "  hide rejected (" + PlayControls.Rejected(shown) + ")";
                if (hide.label != said) hide.label = said;
            }
            IReadOnlyList<FrameCollisions.Collision> offeredCollisions = PlayControls.CollisionsOffered(shown);
            int lit = FrameOverlay.CandidateLitIn(shown);
            if (!ReferenceEquals(shown, filteringFor) || lit != filteringLit || offeredCollisions.Count != filteringCollisions)
            {
                filteringFor = shown;
                filteringLit = lit;
                filteringCollisions = offeredCollisions.Count;
                candidates.Empty();
                candidates.Add("◀", null, () => FrameOverlay.StepCandidate(EventQueue.Current, -1), "The candidate before; before the first, all of them");
                candidates.Add("All", () => FrameOverlay.CandidateLitIn(EventQueue.Current) < 0, () => FrameOverlay.LightCandidate(EventQueue.Current, -1), "Every candidate in its colour, none greyed");
                candidates.Add("▶", null, () => FrameOverlay.StepCandidate(EventQueue.Current, 1), "The next candidate; after the last, all of them");
                collisionsLit.Empty();
                collisionsLit.Add("All", () => FrameOverlay.CollisionLitIn(EventQueue.Current) < 1, () => FrameOverlay.LightCollision(EventQueue.Current, 0), "Every collision in its colours, none greyed");
                for (int k = 1; k <= offeredCollisions.Count; k++)
                {
                    int number = k;
                    collisionsLit.Add(PlayControls.CollisionName(offeredCollisions[k - 1], k), () => FrameOverlay.CollisionLitIn(EventQueue.Current) == number,
                        () => FrameOverlay.LightCollision(EventQueue.Current, number), "Collision " + k + ". " + PlayControls.CollisionCursorTip);
                }
            }
            candidates.Refresh();
            collisionsLit.Refresh();
            candidates.parent.style.display = offered && overlay ? DisplayStyle.Flex : DisplayStyle.None;
            candidateNote.text = PlayControls.CandidateText(shown);
            candidateNote.tooltip = PlayControls.CandidateTip(shown);
            // a candidate's collisions: on an overlay, those of the candidate lit
            bool collisionsShown = offered && (overlay || offeredCollisions.Count >= 1);
            collisionsLit.parent.style.display = collisionsShown ? DisplayStyle.Flex : DisplayStyle.None;
            bool canLight = !overlay || lit >= 0;
            collisionsLit.SetEnabled(canLight);
            collisionsLit.tooltip = canLight ? null : PlayControls.LightACandidateFirst;
            collisionNote.text = canLight ? PlayControls.MultiplicityText(shown) : PlayControls.LightACandidateFirst;
        }

        private Physics.Event filteringFor;
        private int filteringLit = -2, filteringCollisions = -1;

        private const string ShowBackgroundTip = "What was merged into the event from other sources (beam gas, synchrotron radiation, other collisions) drawn: its tracks, its hits, what was reconstructed of it alone";
        private const string HighlightBackgroundTip = "in its own colour, at every stage; everything else grey and faint under it.";

        private void SectionReadouts()
        {
            if (sectionReadouts) return;
            sectionReadouts = true;
            foreach (HudPanel made in rows)
            {
                if (made.Row("SectionAt") != null)
                    made.Readout("SectionAt", v =>
                    {
                        DetectorView view = View;
                        if (view == null) return "";
                        if (!view.SectionIsPlane) return (v * 360f).ToString("F0") + "°";
                        PlaneReach(view, out float low, out float high);
                        return Mathf.Lerp(low, high, v).ToString("F2") + " m";
                    });
                if (made.Row("SlowDown") != null) made.Readout("SlowDown", v => EventPlayer.SlowDownText(EventPlayer.SlowDownsPerNs[Mathf.Clamp(Mathf.RoundToInt(v), 0, EventPlayer.SlowDownsPerNs.Length - 1)]));
                if (made.Row("CameraCutAt") != null) made.Readout("CameraCutAt", v => (v * CameraCutReach).ToString("F1") + " m");
                if (made.Row("HumanRadius") != null) made.Readout("HumanRadius", v => (v * HumanReach).ToString("F1") + " m");
                if (made.Row("MomentumAbove") != null) made.Readout("MomentumAbove", v => (v * PlayControls.LargestMomentum).ToString("F2") + " GeV");
                if (made.Row("FieldAmount") != null) made.Readout("FieldAmount", v => Field != null && Field.Look == FieldLook.Haze ? v.ToString("F2") : Mathf.Lerp(0.02f, 1f, v).ToString("F2") + " T");
            }
        }
        private bool sectionReadouts;

        // ---- what is picked out --------------------------------------------------------------------------

        private int pickedShownPart = -2, pickedShownSolid = -2;

        private void RefreshPicked()
        {
            PlayDirector director = Director;
            PlayPanel playPanel = director != null ? director.Panel : null;
            DetectorRenderer detector = Detector;
            int part = playPanel != null ? playPanel.PickedPart : -1, solid = playPanel != null ? playPanel.PickedSolid : -1;
            if (part == pickedShownPart && solid == pickedShownSolid) return;
            pickedShownPart = part; pickedShownSolid = solid;
            picked.Clear();
            if (detector == null || part < 0 || part >= detector.Subsystems.Count)
            {
                var hint = new Label("Click a part to pick it out; click nothing to let go.");
                hint.AddToClassList("rv-note");
                picked.Add(hint);
                return;
            }
            var name = new Label("Picked: " + detector.Subsystems[part].Name);
            name.AddToClassList("rv-strong");
            picked.Add(name);
            foreach (string line in playPanel.PickedLines(detector))
            {
                var l = new Label(line);
                l.AddToClassList("rv-note");
                picked.Add(l);
            }
            var buttons = new VisualElement();
            buttons.AddToClassList("rv-line");
            Action(buttons, "The whole part", "The whole part lit, not its one solid", () => { playPanel.PickWholePart(Detector); pickedShownPart = -2; });
            Action(buttons, "Hide it", "The part hidden", () => playPanel.HidePicked(Detector));
            Action(buttons, "Let go", "Nothing picked out", () => playPanel.LetGo(Detector));
            picked.Add(buttons);
        }

        // ---- the particles ------------------------------------------------------------------------------

        private string particlesShownFor;
        private readonly List<(Button button, int index)> particleButtons = new List<(Button, int)>();

        private void RefreshParticles()
        {
            Physics.Event current = EventQueue.Current;
            List<int> order = current.IsEmpty ? new List<int>() : PlayControls.ParticlesByMomentum(40);
            var key = new StringBuilder();
            key.Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(current)).Append(':');
            foreach (int i in order) key.Append(i).Append(',');
            string signature = key.ToString();
            if (signature != particlesShownFor)
            {
                particlesShownFor = signature;
                particles.Clear();
                particleButtons.Clear();
                if (order.Count == 0)
                {
                    var none = new Label(current.IsEmpty ? "No event is shown." : "None of the particles is shown by the filter.");
                    none.AddToClassList("rv-note");
                    particles.Add(none);
                    return;
                }
                var note = new Label($"The {order.Count} with the largest momentum of those shown, of {current.Particles.Count:N0}. A click picks one out: its track heavier, the rest fainter.");
                note.AddToClassList("rv-note");
                particles.Add(note);
                var list = new ScrollView(ScrollViewMode.Vertical);
                list.AddToClassList("rv-list");
                list.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                foreach (int i in order)
                {
                    int index = i;
                    var b = new Button(() => EventSelection.Particle = EventSelection.Particle == index ? -1 : index) { text = PlayControls.ParticleLine(i), focusable = false };
                    b.AddToClassList("rv-item");
                    list.Add(b);
                    particleButtons.Add((b, index));
                }
                particles.Add(list);
                var line = new VisualElement();
                line.AddToClassList("rv-line");
                Action(line, "Let go of it", "No particle picked out", () => EventSelection.Particle = -1);
                particles.Add(line);
            }
            foreach ((Button button, int index) in particleButtons) button.EnableInClassList("on", EventSelection.Particle == index);
        }

        // ---- the collections ------------------------------------------------------------------------------

        private string collectionsShownFor;
        private readonly List<(Toggle toggle, System.Func<bool> on)> collectionToggles = new List<(Toggle, System.Func<bool>)>();

        private void RefreshCollections()
        {
            Physics.Event current = EventQueue.Current;
            EventFilter filter = EventFilter.Current;
            List<EventCollections.Group> groups = current.IsEmpty ? new List<EventCollections.Group>() : EventCollections.Groups(current, filter);
            var key = new StringBuilder();
            key.Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(current)).Append(':');
            foreach (EventCollections.Group g in groups) { key.Append(g.Title).Append('|'); foreach (EventCollections.Entry e in g.Entries) key.Append(e.Name).Append(','); }
            string signature = key.ToString();
            if (signature != collectionsShownFor)
            {
                collectionsShownFor = signature;
                collections.Clear();
                collectionToggles.Clear();
                if (groups.Count == 0)
                {
                    var none = new Label("The event shown has no collections.");
                    none.AddToClassList("rv-note");
                    collections.Add(none);
                    return;
                }
                var line = new VisualElement();
                line.AddToClassList("rv-line");
                // "only" acts on the groups the rows are built from: it knows its group as the very one listed
                Action(line, "All on", "Every collection shown, the steps and the repeats of the reconstruction too, in every event", () => { EventCollections.AllOn(EventFilter.Current); EventFilter.NotifyChanged(); });
                Action(line, "All off", "Every collection hidden; the steps and the repeats off at first again", () =>
                {
                    Physics.Event now = EventQueue.Current;
                    EventCollections.AllOff(EventFilter.Current, EventCollections.Groups(now, EventFilter.Current));
                    EventFilter.NotifyChanged();
                });
                collections.Add(line);
                var list = new ScrollView(ScrollViewMode.Vertical);
                list.AddToClassList("rv-list");
                list.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                foreach (EventCollections.Group group in groups)
                {
                    EventCollections.Group g = group;
                    bool grouped = g.Part.Length > 0 || g.Entries.Count > 1;
                    if (grouped)
                    {
                        var row = new VisualElement();
                        row.AddToClassList("rv-line");
                        var all = new Toggle { text = g.Title, tooltip = "Every collection of " + g.Title };
                        all.AddToClassList("hud-toggle");
                        all.style.flexGrow = 1;
                        all.RegisterValueChangedCallback(e => { EventCollections.Set(EventFilter.Current, g, e.newValue); EventFilter.NotifyChanged(); });
                        row.Add(all);
                        collectionToggles.Add((all, () => g.AllOn(EventFilter.Current)));
                        var only = new Button(() =>
                        {
                            EventCollections.Only(EventFilter.Current, groups, g);
                            EventFilter.NotifyChanged();
                        }) { text = "only", tooltip = "This one alone shown", focusable = false };
                        only.AddToClassList("rv-button");
                        only.style.flexGrow = 0;
                        row.Add(only);
                        list.Add(row);
                    }
                    foreach (EventCollections.Entry entry in g.Entries)
                    {
                        string name = entry.Name;
                        var one = new Toggle { text = EventCollections.Describe(entry), tooltip = EventCollections.Tip(entry) };
                        one.AddToClassList("hud-toggle");
                        if (grouped) one.AddToClassList("rv-sub");
                        one.RegisterValueChangedCallback(e => { EventCollections.Set(EventFilter.Current, name, e.newValue); EventFilter.NotifyChanged(); });
                        list.Add(one);
                        collectionToggles.Add((one, () => EventFilter.Current.ShowsCollection(name)));
                    }
                }
                collections.Add(list);
            }
            foreach ((Toggle toggle, System.Func<bool> on) in collectionToggles) toggle.SetValueWithoutNotify(on());
        }

        // ---- the geometry -----------------------------------------------------------------------------------

        private string geometryShownFor;
        private readonly List<(Toggle toggle, int part)> partToggles = new List<(Toggle, int)>();

        private void RefreshGeometry()
        {
            DetectorRenderer detector = Detector;
            string signature = detector == null ? "none" : detector.GetInstanceID() + ":" + detector.Subsystems.Count;
            if (signature != geometryShownFor)
            {
                geometryShownFor = signature;
                geometry.Clear();
                partToggles.Clear();
                if (detector == null)
                {
                    var none = new Label("No detector is shown. Open a geometry in the editor (" + Where.ViewerGeometry + ") and play again.");
                    none.AddToClassList("rv-note");
                    geometry.Add(none);
                    return;
                }
                var line = new VisualElement();
                line.AddToClassList("rv-line");
                Action(line, "Show all", "Every part shown", () => Detector?.ShowAllSubsystems());
                Action(line, "Hide all", "Every part hidden", () =>
                {
                    DetectorRenderer d = Detector;
                    if (d == null) return;
                    for (int i = 0; i < d.Subsystems.Count; i++) d.SetSubsystemVisible(i, false);
                });
                geometry.Add(line);
                var list = new ScrollView(ScrollViewMode.Vertical);
                list.AddToClassList("rv-list");
                list.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                for (int i = 0; i < detector.Subsystems.Count; i++)
                {
                    if (detector.Subsystems[i].Solids == 0) continue;   // nothing of it is drawn at this level of detail
                    int part = i;
                    var toggle = new Toggle { text = detector.Subsystems[i].Name };
                    toggle.AddToClassList("hud-toggle");
                    toggle.RegisterValueChangedCallback(e => Detector?.SetSubsystemVisible(part, e.newValue));
                    list.Add(toggle);
                    partToggles.Add((toggle, part));
                }
                geometry.Add(list);
            }
            if (detector == null) return;
            foreach ((Toggle toggle, int part) in partToggles)
                if (part < detector.Subsystems.Count) toggle.SetValueWithoutNotify(!detector.Subsystems[part].Hidden);
        }

        // ---- the plots ----------------------------------------------------------------------------------------

        private string plotsBuiltFor;
        private readonly List<(Label entries, LiveHistogram plot)> plotEntries = new List<(Label, LiveHistogram)>();
        private readonly Dictionary<object, PlotPainter> painters = new Dictionary<object, PlotPainter>();
        private DropdownField quantity;
        private Button draw;

        private void RefreshPlots()
        {
            var key = new StringBuilder(PlotsShown ? "shown:" : "hidden:");
            key.Append(makeOf).Append(':');
            foreach (LiveHistogram plot in PlotBook.Histograms) key.Append(plot.Definition.Id).Append(',');
            foreach (SpiderPlot spider in PlotBook.Spiders) key.Append(spider.Definition.Name).Append(',');
            string signature = key.ToString();
            if (signature != plotsBuiltFor)
            {
                plotsBuiltFor = signature;
                plots.Clear();
                plotEntries.Clear();

                // A new plot: of what, which quantity, which stage, and the button that draws it.
                ItemKind kind = PlayControls.PlotKinds[(int)makeOf];
                List<string> names = PlayControls.PlotQuantities(kind);
                if (names.Count > 0)
                {
                    makeQuantity = Mathf.Clamp(makeQuantity, 0, names.Count - 1);
                    quantity = new DropdownField(names, makeQuantity) { tooltip = "The quantity drawn" };
                    quantity.AddToClassList("rv-dropdown");
                    quantity.RegisterValueChangedCallback(_ => { makeQuantity = quantity.index; draw.text = DrawText(); });
                    var line = new VisualElement();
                    line.AddToClassList("rv-line");
                    var label = new Label("  quantity");
                    label.AddToClassList("rv-name");
                    line.Add(label);
                    quantity.style.flexGrow = 1;
                    line.Add(quantity);
                    plots.Add(line);
                    var go = new VisualElement();
                    go.AddToClassList("rv-line");
                    draw = Action(go, DrawText(), "A new plot of this quantity, filling as events play", () =>
                    {
                        ItemKind k = PlayControls.PlotKinds[(int)makeOf];
                        List<string> all = PlayControls.PlotQuantities(k);
                        if (all.Count == 0) return;
                        PlayControls.MakePlot(k, all[Mathf.Clamp(makeQuantity, 0, all.Count - 1)], (int)MakeStage);
                        PlotsShown = true;
                    });
                    plots.Add(go);
                }
                if (PlotBook.Count == 0)
                {
                    var none = new Label("No plots yet. Make one here, or in the editor (" + Where.ViewerPlots + "): they fill as the event plays.");
                    none.AddToClassList("rv-note");
                    plots.Add(none);
                    return;
                }
                foreach (LiveHistogram plot in PlotBook.Histograms)
                {
                    LiveHistogram one = plot;
                    var line = new VisualElement();
                    line.AddToClassList("rv-line");
                    var name = new Label(plot.Definition.Name);
                    name.AddToClassList("rv-strong");
                    name.style.flexGrow = 1;
                    line.Add(name);
                    var entries = new Label();
                    entries.AddToClassList("rv-note");
                    entries.style.marginRight = 6;
                    line.Add(entries);
                    Action(line, "reset", "The plot emptied", () => one.Reset()).style.flexGrow = 0;
                    plots.Add(line);
                    plotEntries.Add((entries, one));
                    if (PlotsShown && one.Problem == null) plots.Add(Picture(one));
                }
                foreach (SpiderPlot spider in PlotBook.Spiders)
                {
                    var name = new Label(spider.Definition.Name + "  (spider)");
                    name.AddToClassList("rv-strong");
                    plots.Add(name);
                    if (PlotsShown && spider.Problem == null) plots.Add(Picture(spider));
                }
            }
            if (draw != null) draw.text = DrawText();
            foreach ((Label entries, LiveHistogram plot) in plotEntries) entries.text = plot.Histogram.Entries.ToString("0") + " entries";
        }

        private string DrawText()
        {
            List<string> names = PlayControls.PlotQuantities(PlayControls.PlotKinds[(int)makeOf]);
            return names.Count == 0 ? "Draw" : PlayControls.PlotTitle(PlayControls.PlotKinds[(int)makeOf], names[Mathf.Clamp(makeQuantity, 0, names.Count - 1)], (int)MakeStage);
        }

        // A plot drawn in the panel by the plot painter the play panel uses, as a pane of dark glass.
        private VisualElement Picture(object plot)
        {
            if (!painters.TryGetValue(plot, out PlotPainter painter)) painters[plot] = painter = PlayControls.DarkPainter();
            var picture = new IMGUIContainer();
            picture.AddToClassList("rv-plot");
            picture.onGUIHandler = () =>
            {
                Rect area = picture.contentRect;
                if (area.width <= 0f || area.height <= 0f || UnityEngine.Event.current.type != EventType.Repaint) return;
                if (plot is LiveHistogram histogram)
                {
                    painter.LogY = histogram.Definition.Dimensions == 1 && histogram.Definition.Log;
                    painter.LogZ = histogram.Definition.Dimensions == 2 && histogram.Definition.Log;
                    painter.Draw(new Rect(0f, 0f, area.width, area.height), histogram.Histogram);
                }
                else if (plot is SpiderPlot spider) painter.Draw(new Rect(0f, 0f, area.width, area.height), spider);
            };
            // (Filled as events play: drawn again a few times a second.)
            picture.schedule.Execute(() => picture.MarkDirtyRepaint()).Every(250);
            return picture;
        }

        // ---- every key ----------------------------------------------------------------------------------------

        private void Keys()
        {
            var grid = new VisualElement();
            panel.Add(grid);
            void Row(string action, params string[] keys)
            {
                var row = new VisualElement();
                row.AddToClassList("rv-key-row");
                var caps = new VisualElement();
                caps.AddToClassList("rv-caps");
                foreach (string k in keys)
                {
                    var cap = new Label(k);
                    cap.AddToClassList("rv-cap");
                    caps.Add(cap);
                }
                row.Add(caps);
                var what = new Label(action);
                what.AddToClassList("rv-action");
                row.Add(what);
                grid.Add(row);
            }
            Row("Orbit, walk, attract", "C");
            Row("Turn round, look around", "Drag");
            Row("Nearer, further", "Wheel");
            Row("Walk (in Walk)", "W", "A", "S", "D");
            Row("Up, down", "Space", "Shift");
            Row("Fast", "Ctrl");
            Row("Through its eyes, from behind", "V");
            Row("Back to the start", "H");
            Row("Labels (the parts' names)", "N");
            Row("Magnetic field", "F");
            Row("Play or pause", "P");
            Row("Event before, after", "[", "]");
            Row("This panel", "Tab");
            Row("Pick a part out", "Click");
        }
    }
}
