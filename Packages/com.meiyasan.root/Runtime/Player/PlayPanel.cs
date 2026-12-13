using System.Collections.Generic;
using RootView.Physics;
using RootView.Plots;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Player
{
    /// <summary>
    /// The detector's view, set while playing: the same controls the Scene view's overlay gives in
    /// the editor — the section, the camera's cut, the cut the human figure carries, the exploded
    /// view — the event player's bar and the plots, drawn over the game as a debugging display is:
    /// Tab shows all of it and Tab takes all of it away, leaving the picture alone. Whether it was
    /// shown is remembered from one play to the next. The mouse is always the user's and always
    /// seen; a drag that begins on any of this is this display's, and one that begins beside it
    /// turns the view.
    ///
    /// Drawn with Unity's immediate-mode GUI so that it needs nothing set up: no canvas, no assets,
    /// no scene. It changes the same <see cref="DetectorView"/> and <see cref="DetectorCut"/> the
    /// editor does, so what is set here is what the editor shows afterwards. A project's own display
    /// may stand in its place (<see cref="DrawnBy"/>): this panel then draws only what belongs to
    /// the picture (the part under the pointer, the parts' names) and still picks parts out.
    /// </summary>
    public sealed partial class PlayPanel : MonoBehaviour
    {
        /// <summary>
        /// The display drawn over the game in this panel's place (a HUD of the project's), or null:
        /// the panel, the player's bar, the plots and Tab are then its; this panel keeps the names
        /// over the picture and the picking of parts, and asks it where the pointer is its own.
        /// </summary>
        public IPlayDisplay DrawnBy { get; set; }

        /// <summary>Whether anything is drawn over the game at all: the panel, the player's bar, the plots.</summary>
        public bool Visible = true;

        private const string VisibleKey = "RootView.Play.Display";
        private float hiddenAt = -100f;
        private Rect area;
        private GUIStyle title, label, small, header;
        private Texture2D background;

        private void OnDestroy()
        {
            if (background != null) Destroy(background);
        }
        private Vector2 panelScroll, partsScroll;
        private float contentHeight = 420f;
        // Which parts of the panel are open.
        private bool openView = true, openEvents = true, openField, openGeometry, openPlots, openOutreach, openCollections;
        private Vector2 collectionsScroll;
        /// <summary>Whether the plots are drawn over the game, down its right side.</summary>
        public bool ShowPlots = true;
        private readonly Dictionary<object, PlotPainter> painters = new Dictionary<object, PlotPainter>();

        /// <summary>Where the panel is on screen, in pixels from the bottom left: where the pointer is the panel's.</summary>
        public Rect ScreenArea { get; private set; }
        /// <summary>The same for the event player's bar along the bottom.</summary>
        public Rect BarArea { get; private set; }
        /// <summary>The same for the plots down the right side.</summary>
        public Rect PlotsArea { get; private set; }

        private void Awake() => Visible = PlayerPrefs.GetInt(VisibleKey, 1) != 0;

        /// <summary>Shows or hides everything drawn over the game, and remembers which.</summary>
        public void SetVisible(bool visible)
        {
            if (Visible == visible) return;
            Visible = visible;
            if (!visible) hiddenAt = Time.unscaledTime;
            PlayerPrefs.SetInt(VisibleKey, visible ? 1 : 0);
        }

        /// <summary>True if a point of the screen (pixels from the bottom left) is on something drawn over the game.</summary>
        public bool Covers(Vector2 pointer) => DrawnBy != null ? DrawnBy.Covers(pointer) : Visible && (ScreenArea.Contains(pointer) || BarArea.Contains(pointer) || PlotsArea.Contains(pointer));

        private void Update()
        {
            PlayInput input = PlayInput.Read();
            if (input.TogglePanel && DrawnBy == null) SetVisible(!Visible);
            PlayDirector director = PlayDirector.Current;
            if (director != null && director.Human != null) director.Human.AcceptsPointer = !Covers(input.Pointer);
            Pointing(director, input);
        }

        // Sized against the picture, not the display: about a quarter of its width, whatever
        // resolution the game is rendered at (the editor's Game view may be showing a 4K frame
        // scaled down into a small window, where a size taken from the display's dots per inch
        // came out too small to read).
        private static float Scale => Mathf.Clamp(Screen.width * 0.26f / 330f, 1f, 5f);

        private void OnGUI()
        {
            PlayDirector director = PlayDirector.Current;
            if (director == null) return;
            if (title == null)
            {
                background = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                background.SetPixel(0, 0, new Color(0.06f, 0.06f, 0.08f, 0.86f));
                background.Apply();
                title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 13, normal = { textColor = Color.white } };
                label = new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = new Color(0.92f, 0.92f, 0.92f) } };
                small = new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true, normal = { textColor = new Color(0.72f, 0.72f, 0.74f) } };
                header = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 12, alignment = TextAnchor.MiddleLeft };
            }
            float scale = Scale;
            Matrix4x4 before = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (DrawnBy != null)
            {
                // Another display stands over the game: only what belongs to the picture is drawn here.
                ScreenArea = BarArea = PlotsArea = default;
                if (Visible) Names(director, scale);
                GUI.matrix = before;
                return;
            }

            float wide = Screen.width / scale, high = Screen.height / scale;
            if (!Visible)
            {
                // Nothing over the picture; how to get it back is said for a few seconds, then that goes too.
                if (Time.unscaledTime - hiddenAt < 4f) GUI.Label(new Rect(10, 8, 300, 20), "Tab: show the display", small);
                ScreenArea = BarArea = PlotsArea = default;
                OutreachDisplay.KeepClearOf = default;
                GUI.matrix = before;
                return;
            }
            GUI.Label(new Rect(wide * 0.5f - 200, high - 26, 400, 20), "Drag in the view to look around  ·  W A S D to walk  ·  Tab hides all this", new GUIStyle(small) { alignment = TextAnchor.MiddleCenter });

            Transport(wide, high, scale);

            const float width = 372f;
            // As tall as what is in it, up to the height of the picture; beyond that it scrolls.
            area = new Rect(10, 10, width, Mathf.Min(contentHeight + 22f, high - 20f));
            GUI.DrawTexture(area, background);
            GUILayout.BeginArea(new Rect(area.x + 10, area.y + 8, area.width - 14, area.height - 12));
            panelScroll = GUILayout.BeginScrollView(panelScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            GUILayout.BeginVertical(GUILayout.Width(width - 34f));
            DetectorView view = director.View;
            if (view == null || director.Detector == null)
            {
                GUILayout.Label("Detector view", title);
                GUILayout.Label("No detector is shown. Open a geometry in the editor (" + Where.ViewerGeometry + ") and play again.", small);
            }
            else
            {
                float reach = PlayControls.Reach(director.Detector);

                if (Header(ref openView, "Detector view", null)) Cuts(director, view, reach);
                PickedSection(director);
                Events(director);
                ParticlesSection();
                Collections();
                Field(director);
                Geometry(director);
                PlotsSection();
                OutreachSection(director);
                GUILayout.Space(4);
                GUILayout.Label("Drag in the view with the left button (or the right) to look around · W A S D walk · Space up · Shift down · Ctrl fast · V: first / third person · wheel: distance behind · H: back to the start · P: play or pause · [ ]: event before, after · Tab: hide or show all this", small);
            }
            GUILayout.EndVertical();
            if (UnityEngine.Event.current.type == EventType.Repaint) contentHeight = GUILayoutUtility.GetLastRect().height;
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            // In screen pixels, bottom-left origin, as the pointer is reported.
            ScreenArea = new Rect(area.x * scale, Screen.height - (area.y + area.height) * scale, area.width * scale, area.height * scale);
            OutreachDisplay.KeepClearOf = new Rect(area.x * scale, area.y * scale, area.width * scale, area.height * scale);
            Names(director, scale);
            Rect plots = ShowPlots ? DrawPlots(wide, high) : default;
            PlotsArea = plots.width > 0 ? new Rect(plots.x * scale, Screen.height - (plots.y + plots.height) * scale, plots.width * scale, plots.height * scale) : default;
            GUI.matrix = before;
        }

        // The event player, as a film player has its bar: back, step, play, step, on; the clock to
        // drag; how fast; round again or on to the next. Along the bottom, whenever there is an
        // event to play, whether the panel is shown or not.
        private void Transport(float wide, float high, float scale)
        {
            Physics.Event current = EventQueue.Current;
            int kept = EventPlayer.Events.Count;
            if (kept == 0 || current.IsEmpty)
            {
                BarArea = default;
                return;
            }
            const float barWidth = 640f, barHeight = 58f;
            var bar = new Rect(0.5f * (wide - barWidth), high - 30f - barHeight, barWidth, barHeight);
            if (bar.x < 4f) bar.x = 4f;
            GUI.DrawTexture(bar, background);
            GUILayout.BeginArea(new Rect(bar.x + 8, bar.y + 5, bar.width - 16, bar.height - 8));
            double span = current.TimeMax - current.TimeMin;
            using (new GUILayout.HorizontalScope())
            {
                GUI.enabled = EventPlayer.InItsList.Of > 1; // stepping stays within the list of the event shown
                if (GUILayout.Button("|◀", GUILayout.Width(32))) EventPlayer.Previous();
                GUI.enabled = span > 0;
                if (GUILayout.Button("◀", GUILayout.Width(26))) PlayControls.StepClock(-1);
                if (GUILayout.Button(EventPlayer.Playing ? "Pause" : "Play", GUILayout.Width(58))) PlayControls.PlayOrPause();
                if (GUILayout.Button("▶", GUILayout.Width(26))) PlayControls.StepClock(1);
                GUI.enabled = EventPlayer.InItsList.Of > 1; // stepping stays within the list of the event shown
                if (GUILayout.Button("▶|", GUILayout.Width(32))) EventPlayer.Next();
                GUI.enabled = span > 0;
                float clock = (float)EventQueue.Clock;
                GUILayout.Space(6);
                float moved = GUILayout.HorizontalSlider(clock, (float)current.TimeMin, (float)current.TimeMax, GUILayout.Width(280));
                if (!Mathf.Approximately(moved, clock)) PlayControls.ScrubTo(moved);
                GUI.enabled = true;
                GUILayout.Label(PlayControls.TimeText, label, GUILayout.Width(120));
            }
            using (new GUILayout.HorizontalScope())
            {
                var counter = new GUIContent(EventPlayer.Index >= 0 ? "event " + PlayControls.EventText : PlayControls.EventText);
                GUILayout.Label(counter, small, GUILayout.Width(Mathf.Max(88f, small.CalcSize(counter).x))); // on one line, as long as it is
                GUILayout.Space(6);
                // at the end: stop, again, or the next event; beside it, how long the event stays whole there first
                EndChoice(240);
                HoldChoice(78, false);
                bool keep = GUILayout.Toggle(EventPlayer.KeepTime, " keep time");
                if (keep != EventPlayer.KeepTime) EventPlayer.KeepTime = keep;
            }
            GUILayout.EndArea();
            BarArea = new Rect(bar.x * scale, Screen.height - (bar.y + bar.height) * scale, bar.width * scale, bar.height * scale);
        }

        // A part of the panel: its name, a word on its state, and whether it is open.
        private bool Header(ref bool open, string name, string state)
        {
            GUILayout.Space(3);
            if (GUILayout.Button((open ? "▾  " : "▸  ") + name + (string.IsNullOrEmpty(state) ? "" : "    " + state), header)) open = !open;
            return open;
        }

        // The cuts and the exploded view, as the Scene view's overlay has them.
        private void Cuts(PlayDirector director, DetectorView view, float reach)
        {
            bool on = view.Sectional;
            float value;
            if (view.SectionIsPlane)
            {
                view.PlaneRange(out float low, out float high);
                value = view.PlaneOffset;
                if (Row("Section", ref on, ref value, Mathf.Max(low, -reach), Mathf.Min(high, reach), "F2", " m")) { view.Sectional = on; view.PlaneOffset = value; }
            }
            else
            {
                value = view.OpeningDegrees;
                if (Row("Section", ref on, ref value, 0f, 360f, "F0", "°")) { view.Sectional = on; view.OpeningDegrees = value; }
            }
            using (new GUILayout.HorizontalScope())
            {
                // What it cuts along: one axis is a wedge about it, two are the plane they span.
                GUILayout.Space(24);
                GUI.enabled = view.Sectional;
                GUILayout.Label("along", small, GUILayout.Width(40));
                foreach (SectionAxes one in new[] { SectionAxes.X, SectionAxes.Y, SectionAxes.Z })
                {
                    bool was = (view.SectionAxes & one) != 0;
                    if (GUILayout.Toggle(was, one.ToString(), GUI.skin.button, GUILayout.Width(30)) != was) view.SectionAxes = DetectorView.ToggledAxes(view.SectionAxes, one);
                }
                GUILayout.Space(8);
                bool follow = GUILayout.Toggle(view.FollowCamera, " follow", GUILayout.Width(66));
                if (follow != view.FollowCamera) view.FollowCamera = follow;
                if (view.SectionIsPlane)
                {
                    bool flip = GUILayout.Toggle(view.PlaneFlip, " flip");
                    if (flip != view.PlaneFlip) view.PlaneFlip = flip;
                }
                GUI.enabled = true;
            }
            if (!view.SectionIsPlane)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24);
                    GUI.enabled = view.Sectional;
                    GUILayout.Label("turned", small, GUILayout.Width(40));
                    float rotation = GUILayout.HorizontalSlider(view.RotationDegrees, -180f, 180f, GUILayout.Width(150));
                    GUILayout.Label(rotation.ToString("F0") + "°", small, GUILayout.Width(36));
                    GUI.enabled = true;
                    if (!Mathf.Approximately(rotation, view.RotationDegrees)) view.RotationDegrees = rotation;
                }

            // The plane can be put anywhere from the eye to the far side of the detector: a slider that
            // ended ten metres out cut nothing whenever the camera stood further back than that.
            float through = reach;
            if (director.Camera != null) view.CameraCutRange(director.Camera, out _, out through);
            bool outlined = GUILayout.Toggle(view.OutlineRemoved, " dashed outline of what is cut away");
            if (outlined != view.OutlineRemoved) view.OutlineRemoved = outlined;
            if (view.OutlineRemoved)
            {
                bool inner = GUILayout.Toggle(view.OutlineInner, " and each subsystem inside it");
                if (inner != view.OutlineInner) view.OutlineInner = inner;
            }

            on = view.CameraCut; value = view.CameraCutDistance;
            if (Row("Camera cut", ref on, ref value, 0f, Mathf.Max(1f, Mathf.Ceil(through)), "F1", " m")) { view.CameraCut = on; view.CameraCutDistance = value; }

            DetectorCut cut = director.HumanCut;
            if (cut != null)
            {
                on = cut.enabled; value = cut.Radius;
                if (Row("Human figure", ref on, ref value, 0f, 0.5f * reach, "F1", " m")) { cut.enabled = on; cut.Radius = value; }
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24);
                    GUILayout.Label("shape", small, GUILayout.Width(44));
                    foreach (CutShape one in new[] { CutShape.Sphere, CutShape.Box, CutShape.Cylinder })
                        if (GUILayout.Toggle(cut.Shape == one, one.ToString(), GUI.skin.button, GUILayout.Width(78)) && cut.Shape != one) cut.Shape = one;
                }
            }

            on = view.Exploded; value = view.Separation;
            if (Row("Exploded view", ref on, ref value, 0f, DetectorView.MaxSeparation, "F2", "")) PlayControls.SetExploded(view, on, value);
            // What it is taken apart along: none chosen is the detector's longest extent, the beam line.
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(24);
                GUI.enabled = view.Exploded;
                GUILayout.Label("along", small, GUILayout.Width(40));
                for (int a = 0; a < 3; a++)
                {
                    ViewAxis mine = (ViewAxis)(a + 1);
                    bool was = view.ExplodeAxis == mine;
                    if (GUILayout.Toggle(was, "XYZ"[a].ToString(), GUI.skin.button, GUILayout.Width(30)) != was) view.ExplodeAxis = was ? ViewAxis.Auto : mine;
                }
                if (view.ExplodeAxis == ViewAxis.Auto) GUILayout.Label("  the beam line (" + "xyz"[view.ExplodeAxisResolved] + ")", small);
                GUI.enabled = true;
            }
            // How long the parts take to come apart.
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(24);
                GUILayout.Label("seconds", small, GUILayout.Width(52));
                view.ExplosionSeconds = GUILayout.HorizontalSlider(view.ExplosionSeconds, 0f, DetectorView.MaxExplosionSeconds, GUILayout.Width(120));
                GUILayout.Label(view.ExplosionSeconds.ToString("F1") + " s", small);
            }

            // The detector's grids, on fixed planes: the floor, across the beam, along it.
            DetectorGrid grid = view.GetComponent<DetectorGrid>();
            if (grid != null)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label("grid", small, GUILayout.Width(40));
                    bool floor = GUILayout.Toggle(grid.Floor, "floor", GUI.skin.button, GUILayout.Width(52));
                    bool across = GUILayout.Toggle(grid.Across, "Z", GUI.skin.button, GUILayout.Width(30));
                    bool along = GUILayout.Toggle(grid.Along, "X", GUI.skin.button, GUILayout.Width(30));
                    bool facing = GUILayout.Toggle(grid.FacingView, "facing", GUI.skin.button, GUILayout.Width(58));
                    if (facing != grid.FacingView) grid.FacingView = facing;
                    if (floor != grid.Floor) grid.Floor = floor;
                    if (across != grid.Across) grid.Across = across;
                    if (along != grid.Along) grid.Along = along;
                }

            GUILayout.Space(4);
            PlayableHuman human = director.Human;
            if (human == null) return;
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Origin")) PlayControls.Look(human, view, PlayControls.LookFrom.Origin);
                if (GUILayout.Button("End")) PlayControls.Look(human, view, PlayControls.LookFrom.End);
                if (GUILayout.Button("Side")) PlayControls.Look(human, view, PlayControls.LookFrom.Side);
                if (GUILayout.Button("Top")) PlayControls.Look(human, view, PlayControls.LookFrom.Top);
                if (GUILayout.Button("3/4")) PlayControls.Look(human, view, PlayControls.LookFrom.ThreeQuarter);
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("See", label, GUILayout.Width(34));
                if (GUILayout.Toggle(human.FirstPerson, " through its eyes", GUILayout.Width(128)) != human.FirstPerson) human.FirstPerson = !human.FirstPerson;
                if (GUILayout.Toggle(!human.FirstPerson, " from behind") == human.FirstPerson) human.FirstPerson = !human.FirstPerson;
            }
        }

        // The magnetic field: drawn or not, as isolines or a haze, and the one number of each.
        private void Field(PlayDirector director)
        {
            FieldVolume field = director.Detector != null ? director.Detector.GetComponent<FieldVolume>() : null;
            bool there = field != null && field.Field != null;
            if (!Header(ref openField, "Magnetic field", !there ? "none" : field.Visible ? field.Look.ToString().ToLowerInvariant() : "hidden")) return;
            if (!there)
            {
                GUILayout.Label("No field is chosen. Choose one in the editor (" + Where.ViewerField + "): what is chosen there is shown here.", small);
                return;
            }
            GUILayout.Label(field.Field.Description, small);
            FieldChoice(director, field);
            bool on = field.Visible;
            float value = field.Look == FieldLook.Haze ? field.Opacity : field.IsoStep;
            if (field.Look == FieldLook.Haze)
            {
                if (Row("Shown", ref on, ref value, 0f, 1f, "F2", "")) { field.Visible = on; field.Opacity = value; }
            }
            else if (Row("Shown", ref on, ref value, 0.02f, 1f, "F2", " T")) { field.Visible = on; field.IsoStep = value; }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(24);
                GUI.enabled = field.Visible;
                GUILayout.Label("as", small, GUILayout.Width(40));
                foreach (FieldLook one in new[] { FieldLook.Isolines, FieldLook.Haze, FieldLook.Both })
                    if (GUILayout.Toggle(field.Look == one, one.ToString(), GUI.skin.button, GUILayout.Width(72)) && field.Look != one) field.Look = one;
                GUI.enabled = true;
            }
            if (field.Look != FieldLook.Haze)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24);
                    GUI.enabled = field.Visible;
                    GUILayout.Label("slice", small, GUILayout.Width(40));
                    string[] planes = { "facing you", "x–z", "y–z" };
                    for (int k = 0; k < planes.Length; k++)
                        if (GUILayout.Toggle((int)field.SlicePlane == k, planes[k], GUI.skin.button, GUILayout.Width(72)) && (int)field.SlicePlane != k) field.SlicePlane = (FieldSlicePlane)k;
                    GUI.enabled = true;
                }
        }

        // The event's collections, grouped by the detector part their items lie in: each shown or
        // hidden, a part's line switching all of its own, "only" keeping it alone — as the Viewer's
        // Filter section has them. A step of the reconstruction or a repeat of another collection, as
        // the experiment declares them (CollectionRoles), is said so, off until switched on, and counted off.
        private void Collections()
        {
            Physics.Event current = EventQueue.Current;
            EventFilter filter = EventFilter.Current;
            if (current.IsEmpty) return;
            List<EventCollections.Group> groups = EventCollections.Groups(current, filter);
            if (groups.Count == 0) return;
            int off = EventCollections.Off(current, filter);
            if (!Header(ref openCollections, "Collections", off == 0 ? "all shown" : $"{off} off")) return;
            bool changed = false;
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("All on", "Every collection shown again, the steps and the repeats of the reconstruction too, in every event."), GUILayout.Width(90))) { EventCollections.AllOn(filter); changed = true; }
                if (GUILayout.Button(new GUIContent("All off", "Every collection hidden; the steps and the repeats off at first again."), GUILayout.Width(90))) { EventCollections.AllOff(filter, groups); changed = true; }
            }
            var smallToggle = new GUIStyle(GUI.skin.toggle) { fontSize = 10 };
            collectionsScroll = GUILayout.BeginScrollView(collectionsScroll, GUILayout.Height(200));
            foreach (EventCollections.Group group in groups)
            {
                bool grouped = group.Part.Length > 0 || group.Entries.Count > 1;
                if (grouped)
                    using (new GUILayout.HorizontalScope())
                    {
                        bool all = group.AllOn(filter);
                        bool now = GUILayout.Toggle(all, " " + group.Title + (group.AnyOn(filter) && !all ? "  (some)" : ""), GUI.skin.toggle);
                        if (now != all) { EventCollections.Set(filter, group, now); changed = true; }
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button("only", GUILayout.Width(44))) { EventCollections.Only(filter, groups, group); changed = true; }
                    }
                foreach (EventCollections.Entry entry in group.Entries)
                    using (new GUILayout.HorizontalScope())
                    {
                        if (grouped) GUILayout.Space(18);
                        bool on = filter.ShowsCollection(entry.Name);
                        bool now = GUILayout.Toggle(on, new GUIContent(" " + EventCollections.Describe(entry), EventCollections.Tip(entry)), smallToggle);
                        if (now != on) { EventCollections.Set(filter, entry.Name, now); changed = true; }
                    }
            }
            GUILayout.EndScrollView();
            if (changed) EventFilter.NotifyChanged();
        }

        // The detector's parts: each shown or hidden.
        private void Geometry(PlayDirector director)
        {
            DetectorRenderer detector = director.Detector;
            int drawnParts = 0, hiddenParts = 0;
            foreach (DetectorRenderer.Subsystem part in detector.Subsystems)
            {
                if (part.Solids > 0) drawnParts++;
                if (part.Hidden) hiddenParts++;
            }
            if (!Header(ref openGeometry, "Geometry", $"{drawnParts} parts" + (hiddenParts > 0 ? $", {hiddenParts} hidden" : ""))) return;
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show all", GUILayout.Width(90))) detector.ShowAllSubsystems();
                if (GUILayout.Button("Hide all", GUILayout.Width(90)))
                    for (int i = 0; i < detector.Subsystems.Count; i++) detector.SetSubsystemVisible(i, false);
            }
            partsScroll = GUILayout.BeginScrollView(partsScroll, GUILayout.Height(170));
            for (int i = 0; i < detector.Subsystems.Count; i++)
            {
                DetectorRenderer.Subsystem part = detector.Subsystems[i];
                if (part.Solids == 0) continue; // nothing of it is drawn at this level of detail
                bool shown = GUILayout.Toggle(!part.Hidden, " " + part.Name);
                if (shown == part.Hidden) detector.SetSubsystemVisible(i, shown);
            }
            GUILayout.EndScrollView();
        }

        // The plots: whether they are drawn over the game, and what there is.
        private void PlotsSection()
        {
            int count = PlotBook.Count;
            if (!Header(ref openPlots, "Plots", count == 0 ? "none" : ShowPlots ? count + " shown" : count + " hidden")) return;
            if (count == 0)
            {
                GUILayout.Label("No plots yet. Make one here, or in the editor (" + Where.ViewerPlots + "): they are drawn down the right side and fill as the event plays.", small);
                PlotMaker();
                return;
            }
            ShowPlots = GUILayout.Toggle(ShowPlots, " drawn over the view");
            PlotMaker();
            foreach (LiveHistogram plot in PlotBook.Histograms)
            {
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label(plot.Definition.Name, label, GUILayout.Width(200));
                    GUILayout.Label(plot.Histogram.Entries.ToString("0"), small, GUILayout.Width(50));
                    if (GUILayout.Button("reset", GUILayout.Width(50))) plot.Reset();
                }
            }
            foreach (SpiderPlot spider in PlotBook.Spiders) GUILayout.Label(spider.Definition.Name + "  (spider)", label);
        }

        // The outreach display, in little: on or off, the caption, towers and jets. Its full settings
        // are in the editor (ROOT > Viewer > Outreach); they are what is used here.
        private void OutreachSection(PlayDirector director)
        {
            OutreachDisplay display = director.Detector != null ? director.Detector.GetComponent<OutreachDisplay>() : null;
            if (!Header(ref openOutreach, "Outreach display", display == null ? "none" : display.On ? "on" : "off")) return;
            if (display == null)
            {
                GUILayout.Label("Not set up: switch it on once in the editor (" + Where.ViewerOutreach + ").", small);
                return;
            }
            OutreachLook look = display.Look;
            bool changed = false;
            bool on = GUILayout.Toggle(look.On, " the public's picture: glass, one colour, towers, cones");
            if (on != look.On) { look.On = on; changed = true; }
            GUI.enabled = look.On;
            bool caption = GUILayout.Toggle(look.Caption, " logo and caption");
            if (caption != look.Caption) { look.Caption = caption; changed = true; }
            using (new GUILayout.HorizontalScope())
            {
                bool towers = GUILayout.Toggle(look.Towers, " towers", GUILayout.Width(90));
                bool jets = GUILayout.Toggle(look.Jets, " jets", GUILayout.Width(70));
                bool neutrals = GUILayout.Toggle(look.Neutrals, " neutrals");
                if (towers != look.Towers || jets != look.Jets || neutrals != look.Neutrals) { look.Towers = towers; look.Jets = jets; look.Neutrals = neutrals; changed = true; }
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("glass", small, GUILayout.Width(40));
                float glass = GUILayout.HorizontalSlider(look.GlassOpacity, 0f, 1f, GUILayout.Width(150));
                GUILayout.Label(glass.ToString("F2"), small, GUILayout.Width(36));
                if (!Mathf.Approximately(glass, look.GlassOpacity)) { look.GlassOpacity = glass; changed = true; }
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("faces", small, GUILayout.Width(40));
                float faces = GUILayout.HorizontalSlider(look.FaceOpacity, 0f, 1f, GUILayout.Width(150));
                GUILayout.Label(faces.ToString("F2"), small, GUILayout.Width(36));
                if (!Mathf.Approximately(faces, look.FaceOpacity)) { look.FaceOpacity = faces; changed = true; }
            }
            using (new GUILayout.HorizontalScope())
            {
                // How much of the detector shows against what is behind it: 0 none, 0.5 as glass and faces make it, 1 nothing shows through.
                GUILayout.Label("solid", small, GUILayout.Width(40));
                float clear = GUILayout.HorizontalSlider(look.Opacity, 0f, 1f, GUILayout.Width(150));
                GUILayout.Label(clear.ToString("F2"), small, GUILayout.Width(36));
                if (!Mathf.Approximately(clear, look.Opacity)) { look.Opacity = clear; changed = true; }
            }
            GUI.enabled = true;
            GUILayout.Label("Tab hides this panel, the bar and the plots and leaves the picture with its caption.", small);
            if (changed) display.Apply();
        }

        // The plots themselves, down the right side of the picture: as many as fit.
        // Draws the plots down the right side; what it gives back is the part of the picture they cover.
        private Rect DrawPlots(float wide, float high)
        {
            if (PlotBook.Count == 0) return default;
            const float plotWidth = 330f, plotHeight = 190f, gap = 8f;
            float x = wide - plotWidth - 10f, y = 10f;
            if (x < area.xMax + 20f) return default; // no room beside the panel
            foreach (LiveHistogram plot in PlotBook.Histograms)
            {
                if (plot.Problem != null) continue;
                if (y + plotHeight > high - 10f) break;
                PlotPainter painter = Painter(plot);
                painter.LogY = plot.Definition.Dimensions == 1 && plot.Definition.Log;
                painter.LogZ = plot.Definition.Dimensions == 2 && plot.Definition.Log;
                painter.Draw(new Rect(x, y, plotWidth, plotHeight), plot.Histogram);
                y += plotHeight + gap;
            }
            foreach (SpiderPlot spider in PlotBook.Spiders)
            {
                if (spider.Problem != null) continue;
                if (y + plotHeight * 1.4f > high - 10f) break;
                Painter(spider).Draw(new Rect(x, y, plotWidth, plotHeight * 1.4f), spider);
                y += plotHeight * 1.4f + gap;
            }
            return y > 10f ? new Rect(x, 10f, plotWidth, y - gap - 10f) : default;
        }

        private PlotPainter Painter(object plot)
        {
            if (!painters.TryGetValue(plot, out PlotPainter painter))
            {
                // Over the game a plot is a pane of dark glass, not a sheet of white paper.
                painter = PlayControls.DarkPainter();
                painters[plot] = painter;
            }
            return painter;
        }

        // The event player and the filter, as the editor's Viewer has them, in little: which
        // event, play and pause, where in time, and which charges and momenta are shown.
        private void Events(PlayDirector director)
        {
            Physics.Event current = EventQueue.Current;
            int kept = EventPlayer.Events.Count;
            if (!Header(ref openEvents, "Events", EventPlayer.Counter)) return;
            if (kept == 0)
            {
                GUILayout.Label("None yet. Read an event file or fire the gun in the editor (" + Where.ReadOrFire + "): those events are played here.", small);
                return;
            }
            using (new GUILayout.HorizontalScope())
            {
                GUI.enabled = EventPlayer.InItsList.Of > 1; // stepping stays within the list of the event shown
                if (GUILayout.Button("◀", GUILayout.Width(30))) EventPlayer.Previous();
                GUI.enabled = current.TimeMax > current.TimeMin;
                if (GUILayout.Button(EventPlayer.Playing ? "Pause" : "Play", GUILayout.Width(60))) PlayControls.PlayOrPause();
                GUI.enabled = EventPlayer.InItsList.Of > 1; // stepping stays within the list of the event shown
                if (GUILayout.Button("▶", GUILayout.Width(30))) EventPlayer.Next();
                GUI.enabled = true;
                var counter = new GUIContent(PlayControls.EventText);
                GUILayout.Label(counter, label, GUILayout.Width(Mathf.Max(64f, label.CalcSize(counter).x))); // on one line, as long as it is
            }
            EndChoice(330);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("hold", EventPlayer.HoldTip), small, GUILayout.Width(40));
                HoldChoice(286, true);
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("time", small, GUILayout.Width(40));
                float clock = (float)EventQueue.Clock;
                float moved = GUILayout.HorizontalSlider(clock, (float)current.TimeMin, (float)current.TimeMax, GUILayout.Width(190));
                if (!Mathf.Approximately(moved, clock)) PlayControls.ScrubTo(moved);
                GUILayout.Label(clock.ToString("F1") + " ns", small, GUILayout.Width(60));
            }
            using (new GUILayout.HorizontalScope())
            {
                // The slow-down in steps of ten (the coarse factor; the editor's speed is the fine one): a step either way.
                int slowAt = EventPlayer.SlowDownIndex;
                bool tracksShown = GUILayout.Toggle(EventDrawing.ShowTracks, " tracks", GUILayout.Width(64));
                if (tracksShown != EventDrawing.ShowTracks) EventDrawing.ShowTracks = tracksShown;
                bool hitsShown = GUILayout.Toggle(EventDrawing.ShowHits, " hits", GUILayout.Width(52));
                if (hitsShown != EventDrawing.ShowHits) EventDrawing.ShowHits = hitsShown;
                GUILayout.Label("slow-down", small, GUILayout.Width(66));
                if (GUILayout.Button("−", GUILayout.Width(22)) && slowAt > 0) PlayControls.SlowDown(-1);
                GUILayout.Label(EventPlayer.SlowDownText(EventPlayer.SecondsPerNanosecond), small, GUILayout.Width(90));
                if (GUILayout.Button("+", GUILayout.Width(22)) && slowAt < EventPlayer.SlowDownsPerNs.Length - 1) PlayControls.SlowDown(1);
            }
            EventFilter filter = EventFilter.Current;
            bool changed = false;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("show", small, GUILayout.Width(40));
                bool positive = GUILayout.Toggle(filter.Positive, " +", GUILayout.Width(40));
                bool negative = GUILayout.Toggle(filter.Negative, " −", GUILayout.Width(40));
                bool neutral = GUILayout.Toggle(filter.Neutral, " neutral", GUILayout.Width(76));
                if (GUILayout.Button("end", GUILayout.Width(44))) EventPlayer.End(); // the whole event: the clock at its end, paused
                changed = positive != filter.Positive || negative != filter.Negative || neutral != filter.Neutral;
                filter.Positive = positive;
                filter.Negative = negative;
                filter.Neutral = neutral;
            }
            if (changed) EventFilter.NotifyChanged();
            // The categories, each off (left out), grey (under what is in colour) or on (in its colours), as the editor's
            // Player sets them; the reconstruction's segmentation colours under its own.
            LookRow("gen", Stage.Generator, current);
            LookRow("sim", Stage.Simulation, current);
            LookRow("reco", Stage.Reconstruction, current);
            if (PlayControls.HasSegmentation(current)) SegmentationRow(current);
            using (new GUILayout.HorizontalScope())
            {
                // What was merged into the event from other sources (the editor's Background row): left out, drawn, or
                // highlighted; for an event that holds known background, else greyed. All: every category in colour.
                bool merged = StageColours.HasBackground(current), was = GUI.enabled;
                GUI.enabled = was && merged;
                GUILayout.Label(new GUIContent("bkgd", merged ? "Background: what was merged into the event from other sources (beam gas, synchrotron radiation, other collisions)" : StageColours.NoBackgroundTip), small, GUILayout.Width(40));
                var looks = new[]
                {
                    new GUIContent("off", "Left out"),
                    new GUIContent("shown", "Drawn: its tracks, its hits, what was reconstructed of it alone"),
                    new GUIContent("lit", "In its own colour, everything else grey and faint"),
                };
                int at = (int)StageColours.BackgroundLookNow, chosen = GUILayout.Toolbar(at, looks, GUILayout.Width(230));
                if (chosen != at) StageColours.SetBackgroundLook((BackgroundLook)chosen);
                GUI.enabled = was && !(StageColours.Lit == 0 && !StageColours.HighlightBackground);
                if (GUILayout.Button(new GUIContent("all", "Every category shown in its own colours, the background and the noise in theirs: nothing greyed."), GUILayout.Width(52))) StageColours.AllInColour();
                GUI.enabled = was;
            }
            if (PlayControls.FilteringOffered(current)) Filtering(current);
            using (new GUILayout.HorizontalScope())
            {
                // The momentum below which particles are left out: the filter's range on p (in play its lower end alone).
                GUILayout.Label("p above", small, GUILayout.Width(40));
                float least = PlayControls.MomentumAbove;
                float asked = GUILayout.HorizontalSlider(least, 0f, PlayControls.LargestMomentum, GUILayout.Width(190));
                GUILayout.Label(asked.ToString("F2") + " GeV", small, GUILayout.Width(60));
                if (!Mathf.Approximately(asked, least)) PlayControls.MomentumAbove = asked;
            }
        }

        // A category's look: off, grey or on; grey refused while it is the last in colour.
        private void LookRow(string name, Stage stage, Physics.Event current)
        {
            using (new GUILayout.HorizontalScope())
            {
                bool held = StageColours.Holds(current, stage);
                GUILayout.Label(new GUIContent(name, held ? StageColours.LastInColourTip : "The event shown holds nothing of it."), small, GUILayout.Width(40));
                bool canGrey = StageColours.CanSetLook(stage, StageLook.Grey);
                var looks = new[]
                {
                    new GUIContent("off", "Left out"),
                    new GUIContent("grey", canGrey ? "Grey and faint under what is in colour" : StageColours.LastInColourTip),
                    new GUIContent("on", "In its colours"),
                };
                int at = (int)StageColours.LookOf(stage), chosen = GUILayout.Toolbar(at, looks, GUILayout.Width(286));
                if (chosen != at && (chosen != (int)StageLook.Grey || canGrey)) PlayControls.SetLook(stage, (StageLook)chosen);
            }
        }

        // What the colours of the reconstruction's segmentation into collisions show, while Reconstructed is On; Right /
        // wrong not on a frame overlay, which is not judged.
        private void SegmentationRow(Physics.Event current)
        {
            using (new GUILayout.HorizontalScope())
            {
                bool was = GUI.enabled;
                GUI.enabled = was && StageColours.On && StageColours.LookOf(Stage.Reconstruction) == StageLook.On;
                GUILayout.Label(new GUIContent("colours", "What the colours of the reconstruction's segmentation into collisions show, while Reconstructed is On"), small, GUILayout.Width(40));
                bool judged = !FrameOverlay.IsOverlay(current);
                var colourings = new[]
                {
                    new GUIContent("off", "The reconstruction's own colours"),
                    new GUIContent("coll.", "Each hit in the colour of the collision it was put in, what was rejected grey"),
                    new GUIContent("r/w", judged ? "Whether each was put in the right collision, held against the truth" : "Judge a candidate with Frame overlay off."),
                    new GUIContent("k/d", "What the segmentation kept and what it dropped"),
                };
                int at = !StageColours.SegmentationOn ? 0 : (int)StageColours.Segmentation + 1;
                int chosen = GUILayout.Toolbar(at, colourings, GUILayout.Width(286));
                if (chosen != at && (chosen != 2 || judged))
                {
                    StageColours.SegmentationOn = chosen != 0;
                    if (chosen != 0) StageColours.Segmentation = (SegmentationColouring)(chosen - 1);
                }
                GUI.enabled = was;
            }
        }

        // The Filtering, as the editor's Player has it: a time frame's candidates laid over one another, what the
        // classifier and the GNN rejected left out; a candidate lit, a collision lit.
        private void Filtering(Physics.Event current)
        {
            bool overlay = FrameOverlay.IsOverlay(current);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("frame", small, GUILayout.Width(40));
                if (PlayControls.OverlayOffered(current))
                {
                    bool on = GUILayout.Toggle(FrameOverlay.On, new GUIContent(" overlay", PlayControls.FrameOverlayTip), GUILayout.Width(72));
                    if (on != FrameOverlay.On) FrameOverlay.On = on;
                }
                bool hide = GUILayout.Toggle(PlayControls.HideRejected, new GUIContent(" rejected (" + PlayControls.Rejected(current) + ")", "Hide rejected. " + PlayControls.HideRejectedTip), GUILayout.Width(110));
                if (hide != PlayControls.HideRejected) PlayControls.HideRejected = hide;
                if (PlayControls.HasSegmentation(current))
                {
                    bool noise = GUILayout.Toggle(PlayControls.HideGnnNoise, new GUIContent(" GNN noise", "Hide GNN noise. " + PlayControls.HideGnnNoiseTip), GUILayout.Width(96));
                    if (noise != PlayControls.HideGnnNoise) PlayControls.HideGnnNoise = noise;
                }
            }
            if (overlay)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label("cand", small, GUILayout.Width(40));
                    if (GUILayout.Button("◀", GUILayout.Width(30))) FrameOverlay.StepCandidate(current, -1);
                    GUILayout.Label(new GUIContent(PlayControls.CandidateText(current), PlayControls.CandidateTip(current)), small, GUILayout.Width(180));
                    if (GUILayout.Button("▶", GUILayout.Width(30))) FrameOverlay.StepCandidate(current, 1);
                    bool was = GUI.enabled;
                    GUI.enabled = was && FrameOverlay.CandidateLitIn(current) >= 0;
                    if (GUILayout.Button(new GUIContent("all", "Every candidate in its colour, none greyed"), GUILayout.Width(40))) FrameOverlay.LightCandidate(current, -1);
                    GUI.enabled = was;
                }
            IReadOnlyList<FrameCollisions.Collision> collisions = PlayControls.CollisionsOffered(current);
            if (!overlay && collisions.Count < 1) return;
            using (new GUILayout.HorizontalScope())
            {
                bool canLight = !overlay || FrameOverlay.CandidateLitIn(current) >= 0, was = GUI.enabled;
                GUILayout.Label(new GUIContent("coll", canLight ? PlayControls.CollisionCursorTip : PlayControls.LightACandidateFirst), small, GUILayout.Width(40));
                GUI.enabled = was && canLight;
                var names = new GUIContent[collisions.Count + 1];
                names[0] = new GUIContent("all", "Every collision in its colours, none greyed");
                for (int k = 1; k <= collisions.Count; k++) names[k] = new GUIContent(PlayControls.CollisionName(collisions[k - 1], k), "Collision " + k + ". " + PlayControls.CollisionCursorTip);
                int at = FrameOverlay.CollisionLitIn(current), chosen = GUILayout.Toolbar(at, names, GUILayout.Width(Mathf.Min(286f, 36f * names.Length)));
                if (chosen != at) FrameOverlay.LightCollision(current, chosen);
                GUI.enabled = was;
                GUILayout.Label(canLight ? PlayControls.MultiplicityText(current) : PlayControls.LightACandidateFirst, small);
            }
        }

        // What happens at the end of the event: stop there, play it again, or the next; kept for next time.
        private void EndChoice(float width)
        {
            var choices = new GUIContent[PlayControls.EndNames.Length];
            for (int i = 0; i < choices.Length; i++) choices[i] = new GUIContent(PlayControls.EndNames[i], PlayControls.EndTips[i]);
            int end = GUILayout.Toolbar((int)PlayControls.EndChoice, choices, GUILayout.Width(width));
            if (end != (int)PlayControls.EndChoice) PlayControls.EndChoice = (EventPlayer.EndAction)end;
        }

        // How long the event stays whole at its end before it begins again or the next one does: a button that goes round
        // the choices (the bar), or the choices in a row (the panel). For Loop and Next (Stop holds the event there for
        // good); kept for next time.
        private void HoldChoice(float width, bool row)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && PlayControls.EndChoice != EventPlayer.EndAction.Stop;
            if (!row)
            {
                if (GUILayout.Button(new GUIContent(PlayControls.HoldButtonText, EventPlayer.HoldTip), GUILayout.Width(width))) PlayControls.NextHold();
            }
            else
            {
                var choices = new GUIContent[EventPlayer.HoldChoices.Length];
                for (int i = 0; i < choices.Length; i++) choices[i] = new GUIContent(EventPlayer.HoldText(EventPlayer.HoldChoices[i]), EventPlayer.HoldTip);
                int at = EventPlayer.HoldChoiceIndex, chosen = GUILayout.Toolbar(at, choices, GUILayout.Width(width));
                if (chosen != at) PlayControls.HoldChoice = EventPlayer.HoldChoices[chosen];
            }
            GUI.enabled = was;
        }

        // One line: a switch, a name, and the line's one setting. True if either was changed.
        private bool Row(string name, ref bool on, ref float value, float low, float high, string format, string unit)
        {
            bool wasOn = on; float was = value;
            using (new GUILayout.HorizontalScope())
            {
                on = GUILayout.Toggle(on, " " + name, GUILayout.Width(118));
                GUI.enabled = on;
                value = GUILayout.HorizontalSlider(value, low, high, GUILayout.Width(130));
                GUILayout.Label(value.ToString(format) + unit, label, GUILayout.Width(54));
                GUI.enabled = true;
            }
            return on != wasOn || !Mathf.Approximately(value, was);
        }
    }

    /// <summary>
    /// A display drawn over the game in the play panel's place (<see cref="PlayPanel.DrawnBy"/>): a
    /// project's HUD. The panel asks it where the pointer is its own, so that a click there picks no
    /// part and a drag there turns no view.
    /// </summary>
    public interface IPlayDisplay
    {
        /// <summary>True if a point of the screen (pixels from the bottom left) is on the display.</summary>
        bool Covers(Vector2 pointer);
    }
}
