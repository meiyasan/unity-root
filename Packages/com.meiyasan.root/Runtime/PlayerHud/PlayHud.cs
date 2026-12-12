using System.Collections.Generic;
using Forge.Toolkit;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using UnityEngine.UIElements;

namespace RootView.Player.Hud
{
    /// <summary>
    /// RootView's display in play, on the Forge Toolkit's HUD kit, in the play panel's place (where the
    /// project has the toolkit): the picture first, the controls on demand.
    ///
    /// Nothing covers the detector while it plays but the toolkit's player bar at the foot: play or
    /// pause, a step of the clock either way, and the event player beside them (the event before and
    /// after, which one of how many, the clock to drag, what happens at the end); then the best view,
    /// Learn (a short tour, <see cref="PlayTour"/>) and the panels button. The panel it brings in, down
    /// the right side clear of the outreach caption, holds every setting of the play panel: the
    /// detector view, the events, the particles, the collections, the field, the geometry, the plots,
    /// the outreach display, and every key. Tab brings it in and takes it away as the bar's button does.
    ///
    /// The panel's rows are this component's [Hud] properties, made by the toolkit's
    /// <see cref="HudPanel"/>; what they do is <see cref="PlayControls"/>'s, shared with the play panel.
    /// The part under the pointer and the parts' names are still drawn by the play panel, which asks
    /// here where the pointer is the HUD's (<see cref="Covers"/>).
    /// </summary>
    [AddComponentMenu("")]
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class PlayHud : MonoBehaviour, IHudScene, IHudTransport, IHudView, IPlayDisplay
    {
        /// <summary>The HUD of the play going on, if any.</summary>
        public static PlayHud Current { get; private set; }

        private const string SheetName = "RootViewHud", ThemeName = "RootViewHudTheme";

        // ---- taking the play panel's place --------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            PlayDirector.Begun -= TakeOver;
            PlayDirector.Begun += TakeOver;
        }

        private static void TakeOver(PlayDirector director)
        {
            if (director == null) return;
            PanelSettings settings = MakeSettings();

            // The HUD and the toolkit's bar on one object; made inactive so that they wake set up.
            var hud = new GameObject("RootView HUD");
            hud.SetActive(false);
            hud.transform.SetParent(director.transform, false);
            hud.AddComponent<UIDocument>().panelSettings = settings;
            PlayHud made = hud.AddComponent<PlayHud>();
            made.settings = settings;
            HudPlayerBar bar = hud.AddComponent<HudPlayerBar>();
            bar.place = ScreenPlace.Bottom;
            bar.showHud = false;    // the picture first: the panels when asked for
            bar.showAxes = false;   // the figure stands in the scene: no axes over it

            // The tour, behind the bar's Learn button.
            var lesson = new GameObject("RootView tour");
            lesson.SetActive(false);
            lesson.transform.SetParent(director.transform, false);
            var lessonDocument = lesson.AddComponent<UIDocument>();
            lessonDocument.panelSettings = settings;
            lessonDocument.sortingOrder = 50f;
            PlayTour tour = lesson.AddComponent<PlayTour>();
            tour.behindLearn = true;
            // Down the right of the picture, its steps over it: clear of the caption (top left) and of the bar.
            tour.panelPlace = ScreenPlace.Right;
            tour.timelinePlace = ScreenPlace.TopRight;
            tour.panelWidth = 400f;

            hud.SetActive(true);
            lesson.SetActive(true);

            PlayPanel panel = director.Panel;
            if (panel != null)
            {
                panel.DrawnBy = made;
                panel.Visible = true;   // (its names over the picture; whether the old panel was hidden is its own)
            }
        }

        // Sized by the picture's height, never smaller than drawn at 1:1 (a small Game view keeps
        // readable text; a 4K frame gets larger controls).
        private static float ScaleFor(int height) => Mathf.Clamp(height / 1000f, 1f, 4f);

        private static PanelSettings MakeSettings()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "RootView HUD";
            settings.hideFlags = HideFlags.DontSave;
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemeName);
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = ScaleFor(Screen.height);
            settings.sortingOrder = 10f;
            return settings;
        }

        // ---- lifetime ------------------------------------------------------------------------------

        private PanelSettings settings;
        private UIDocument document;
        private HudPlayerBar bar;
        private StyleSheet sheet;
        private float nextRefresh;

        private void OnEnable()
        {
            Current = this;
            document = GetComponent<UIDocument>();
            bar = GetComponent<HudPlayerBar>();
            sheet = Resources.Load<StyleSheet>(SheetName);
            OutreachDisplay.KeepClearOf = default;   // the panel is on the right: the caption keeps its corner
            Build();
        }

        private void OnDisable()
        {
            if (Current == this) Current = null;
            barBuilt = false;
        }

        private void OnDestroy()
        {
            if (settings != null) Destroy(settings);
        }

        private void Update()
        {
            if (settings != null)
            {
                float scale = ScaleFor(Screen.height);
                if (!Mathf.Approximately(settings.scale, scale)) settings.scale = scale;
            }

            // Tab: the panels in and out, as the bar's last button.
            PlayInput input = PlayInput.Read();
            if (input.TogglePanel && bar != null) bar.HudShown = !bar.HudShown;

            if (!barBuilt) BuildBar();
            RefreshBar();

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.25f;
                RefreshPanel();
            }
        }

        /// <summary>Whether the panels are shown now (the bar's panels button, Tab).</summary>
        public bool PanelsShown
        {
            get => bar != null && bar.HudShown;
            set { if (bar != null) bar.HudShown = value; }
        }

        // ---- the player bar's transport and view ---------------------------------------------------

        /// <summary>The bar's play and pause: the event player's own clock.</summary>
        public bool Playing
        {
            get => EventPlayer.Playing;
            set
            {
                if (value == EventPlayer.Playing) return;
                PlayControls.PlayOrPause();
            }
        }

        public bool CanStepBack => PlayControls.Playable;

        /// <summary>A small step of the clock, forwards or back: a film stepped a frame.</summary>
        public void Step(int direction)
        {
            if (PlayControls.Playable) PlayControls.StepClock(direction);
        }

        /// <summary>The bar's camera button: the figure back where it began, looking at the detector.</summary>
        public void BestView()
        {
            PlayDirector director = PlayDirector.Current;
            if (director == null) return;
            if (PlayControls.Camera == PlayControls.CameraMode.Walk) PlayControls.Look(director.Human, director.View, PlayControls.LookFrom.Origin);
            else if (director.Orbit != null) director.Orbit.Home();
        }

        // ---- where the pointer is the HUD's ---------------------------------------------------------

        private readonly List<UIDocument> documents = new List<UIDocument>();

        /// <summary>True if a point of the screen (pixels from the bottom left) is on the HUD: its panel, the bar, the tour.</summary>
        public bool Covers(Vector2 pointer)
        {
            documents.Clear();
            if (document != null) documents.Add(document);
            if (bar != null && bar.Document != null) documents.Add(bar.Document);
            if (PlayTour.Current != null && PlayTour.Current.Learning) documents.Add(PlayTour.Current.GetComponent<UIDocument>());
            foreach (UIDocument one in documents)
            {
                VisualElement root = one != null ? one.rootVisualElement : null;
                if (root?.panel == null) continue;
                Vector2 at = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(pointer.x, Screen.height - pointer.y));
                VisualElement picked = root.panel.Pick(at);
                if (picked != null && picked != root && picked.pickingMode == PickingMode.Position) return true;
            }
            return false;
        }

        // ---- the event player in the bar -------------------------------------------------------------

        private bool barBuilt;
        private VisualElement transport;
        private Button previousEvent, nextEvent;
        private Label eventLabel, timeLabel;
        private Slider timeSlider;
        private HudSwitches ends, cameras, drawn;
        private Button holdSwitch;
        private VisualElement viewing;
        private Button fieldSwitch;

        // Put into the toolkit's bar once it is made: after its play and step buttons, before the view,
        // Learn and the panels.
        private void BuildBar()
        {
            if (bar == null || bar.Document == null) return;
            VisualElement root = bar.Document.rootVisualElement;
            HudBar strip = root?.Q<HudBar>();
            if (strip == null) return;
            if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
            root.AddToClassList("rv-hud");

            transport = new VisualElement { name = "event-player" };
            transport.AddToClassList("rv-transport");
            transport.Add(Gap());
            previousEvent = BarButton("previous-event", "The event before", () => EventPlayer.Previous(), false);
            transport.Add(previousEvent);
            eventLabel = new Label { name = "event", tooltip = "The event shown, of those kept to play" };
            eventLabel.AddToClassList("rv-bar-event");
            transport.Add(eventLabel);
            nextEvent = BarButton("next-event", "The event after", () => EventPlayer.Next(), true);
            transport.Add(nextEvent);
            timeSlider = new Slider(0f, 1f) { name = "clock", tooltip = "The event's clock: drag it to any time of the event" };
            timeSlider.AddToClassList("rv-bar-slider");
            timeSlider.RegisterValueChangedCallback(e => { if (!refreshing) PlayControls.ScrubTo(e.newValue); });
            transport.Add(timeSlider);
            timeLabel = new Label { name = "time", tooltip = "The time since the event began, and how long it lasts" };
            timeLabel.AddToClassList("rv-bar-time");
            transport.Add(timeLabel);
            ends = new HudSwitches { name = "at-the-end" };
            for (int i = 0; i < PlayControls.EndNames.Length; i++)
            {
                var choice = (EventPlayer.EndAction)i;
                ends.Add(PlayControls.EndNames[i], () => PlayControls.EndChoice == choice, () => PlayControls.EndChoice = choice, PlayControls.EndTips[i]);
            }
            // beside them, the grace time at the end: one button that goes round the choices ("Hold 3 s", ..., "No hold")
            holdSwitch = ends.Add(PlayControls.HoldButtonText, () => EventPlayer.HoldSeconds > 0, () =>
            {
                PlayControls.NextHold();
                holdSwitch.text = PlayControls.HoldButtonText;
            }, EventPlayer.HoldTip + " A click: the next of none, 1, 3, 5 and 10 s. Kept for next time.", gapBefore: 6f);
            transport.Add(ends);
            transport.Add(Gap());

            // How the camera moves, and what is drawn over the detector: there with or without an event.
            viewing = new VisualElement { name = "viewing" };
            viewing.AddToClassList("rv-transport");
            cameras = new HudSwitches { name = "camera" };
            for (int i = 0; i < PlayControls.CameraNames.Length; i++)
            {
                var mode = (PlayControls.CameraMode)i;
                cameras.Add(PlayControls.CameraNames[i], () => PlayControls.Camera == mode, () => PlayControls.Camera = mode, PlayControls.CameraTips[i] + " (C)");
            }
            viewing.Add(cameras);
            viewing.Add(Gap());
            drawn = new HudSwitches { name = "drawn" };
            drawn.Add("Labels", () => PlayControls.ShowNames, () => PlayControls.ShowNames = !PlayControls.ShowNames,
                "The parts' names over the picture: the one under the pointer, the one picked out, the others faint (N)");
            fieldSwitch = drawn.Add("Field", () => PlayControls.FieldShown, () => PlayControls.FieldShown = !PlayControls.FieldShown,
                "The magnetic field drawn on the detector: its volume, its lines, its magnets (F)");
            viewing.Add(drawn);
            viewing.Add(Gap());

            Button on = strip.Q<Button>("on");
            int at = on != null ? strip.IndexOf(on) + 1 : strip.childCount;
            strip.Insert(Mathf.Clamp(at, 0, strip.childCount), transport);
            strip.Insert(Mathf.Clamp(strip.IndexOf(transport) + 1, 0, strip.childCount), viewing);
            // The bar is wider now: its column across the whole foot, the bar in its middle (held at the
            // middle by a translate of half its own width, a column that began halfway across squeezed it
            // against the right edge).
            VisualElement dock = strip.parent;
            if (dock != null)
            {
                dock.style.left = 0;
                dock.style.right = 0;
                dock.style.translate = new Translate(0, 0);
            }
            barBuilt = true;
        }

        private static VisualElement Gap()
        {
            var gap = new VisualElement { pickingMode = PickingMode.Ignore };
            gap.AddToClassList("rv-bar-gap");
            return gap;
        }

        // A button of the bar, drawn as the toolkit's are: two triangles and a bar, to the event before or after.
        private static Button BarButton(string name, string tip, System.Action click, bool forwards)
        {
            var b = new Button(click) { name = name, tooltip = tip, focusable = false, text = "" };
            IStyle s = b.style;
            s.width = 40; s.height = 34; s.marginLeft = s.marginRight = 2; s.marginTop = s.marginBottom = 0;
            s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = 0;
            s.borderLeftWidth = s.borderRightWidth = s.borderTopWidth = s.borderBottomWidth = 0;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 8;
            s.backgroundColor = HudBar.Idle;
            var glyph = new VisualElement { pickingMode = PickingMode.Ignore };
            glyph.style.flexGrow = 1;
            glyph.generateVisualContent += context =>
            {
                Painter2D p = context.painter2D;
                p.fillColor = HudBar.Ink;
                Rect r = glyph.contentRect;
                float h = r.height, way = forwards ? 1f : -1f, size = 0.2f * h;
                Vector2 c = r.center;
                // Two triangles pointing the way, and a bar where they stop.
                for (int k = 0; k < 2; k++)
                {
                    Vector2 tip = c + new Vector2(way * (0.02f + 0.18f * k) * h, 0f);
                    p.BeginPath();
                    p.MoveTo(tip + new Vector2(-way * 2f * size * 0.9f, -size));
                    p.LineTo(tip);
                    p.LineTo(tip + new Vector2(-way * 2f * size * 0.9f, size));
                    p.ClosePath();
                    p.Fill();
                }
                float x = c.x + way * 0.23f * h;
                p.BeginPath();
                p.MoveTo(new Vector2(x - 0.04f * h, c.y - size)); p.LineTo(new Vector2(x + 0.04f * h, c.y - size));
                p.LineTo(new Vector2(x + 0.04f * h, c.y + size)); p.LineTo(new Vector2(x - 0.04f * h, c.y + size));
                p.ClosePath();
                p.Fill();
            };
            b.Add(glyph);
            return b;
        }

        private double sliderLow = double.NaN, sliderHigh = double.NaN;
        // (Set while the bar follows the event: a new range clamps the slider's value and
        // notifies, which is not the player's drag.)
        private bool refreshing;

        private void RefreshBar()
        {
            if (!barBuilt || transport == null) return;
            cameras.Refresh();
            drawn.Refresh();
            // the field's switch only where there is a field to draw
            DisplayStyle withField = PlayControls.HasField ? DisplayStyle.Flex : DisplayStyle.None;
            if (fieldSwitch.style.display != withField) fieldSwitch.style.display = withField;
            int kept = PlayControls.Kept;
            Physics.Event current = EventQueue.Current;
            // (No event to play: the bar is the toolkit's alone.)
            DisplayStyle shown = kept > 0 && !current.IsEmpty ? DisplayStyle.Flex : DisplayStyle.None;
            if (transport.style.display != shown) transport.style.display = shown;
            if (shown == DisplayStyle.None) return;
            // another event of the shown one's list to go to (stepping stays within it)
            bool another = EventPlayer.InItsList.Of > 1;
            previousEvent.SetEnabled(another);
            nextEvent.SetEnabled(another);
            string which = PlayControls.EventText;
            if (eventLabel.text != which) eventLabel.text = which;
            bool playable = PlayControls.Playable;
            timeSlider.SetEnabled(playable);
            if (playable)
            {
                if (current.TimeMin != sliderLow || current.TimeMax != sliderHigh)
                {
                    sliderLow = current.TimeMin; sliderHigh = current.TimeMax;
                    refreshing = true;
                    try
                    {
                        timeSlider.lowValue = (float)sliderLow;
                        timeSlider.highValue = (float)sliderHigh;
                    }
                    finally { refreshing = false; }
                }
                float clock = (float)EventQueue.Clock;
                if (!Mathf.Approximately(timeSlider.value, clock)) timeSlider.SetValueWithoutNotify(clock);
            }
            string time = PlayControls.TimeText;
            if (timeLabel.text != time) timeLabel.text = time;
            ends.Refresh();
            // the grace time as it is (set elsewhere too: the panel, a session kept); for Loop and Next, Stop holding for good
            string hold = PlayControls.HoldButtonText;
            if (holdSwitch.text != hold) holdSwitch.text = hold;
            bool holds = PlayControls.EndChoice != EventPlayer.EndAction.Stop;
            if (holdSwitch.enabledSelf != holds) holdSwitch.SetEnabled(holds);
        }
    }
}
