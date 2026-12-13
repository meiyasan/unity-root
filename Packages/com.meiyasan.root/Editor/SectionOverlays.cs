using System.Collections.Generic;
using RootView.Physics;
using RootView.Player;
using RootView.Rendering;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace RootView.EditorTools
{
    /// <summary>
    /// What is drawn, in the Scene view: the event's categories (each Off, Grey or On), its background, the
    /// Filtering, what of it is shown, the magnetic field, the outreach look, its light and attract mode (as the
    /// Viewer's Filter, Style, Outreach and Field sections and the Player have them).
    /// </summary>
    // Opened from the ROOT band (RootBand): no longer an overlay of its own.
    public sealed class DisplayOverlay : Overlay
    {
        public const float WidestPx = 520f;

        // The categories as their lines name them, and their three looks.
        private static readonly string[] CategoryWords = { "generated", "simulated", "reconstructed" };
        private static readonly string[] CategoryTips =
        {
            "Generated: what the generator made, the collision itself before any detector.",
            "Simulated: what the simulation made of it in the detector, its particles and the hits they left.",
            "Reconstructed: what the reconstruction concluded, its hits, tracks and clusters.",
        };
        private static readonly string[] LookNames = { "Off", "Grey", "On" };
        private static readonly string[] LookTips = { "Left out: not drawn.", "Drawn grey and faint, under the categories in colour.", "In its own colours." };
        private const int CollisionPills = 6;
        private const string RightOrWrongTip = "Whether each segmented hit was put in the right collision, held against the truth: right green, shared orange, wrong red; noise rejected rightly grey.";

        public override VisualElement CreatePanelContent()
        {
            VisualElement root = OverlayRows.Root(this, WidestPx, out VisualElement controls, out Label nothing, "Nothing to draw yet: open a geometry or show an event (" + Where.Viewer + ").");
            var rows = new OverlayRows(controls);

            // Three sections: the event, the field, the outreach look.
            // The categories, each Off, Grey or On, as the Player's rows set them (every click through EventsWindow's setters).
            VisualElement coloursRow = rows.Row("Event", "The event drawn: its categories, each Off, Grey or On, its background, the Filtering, and what of it and of the detector is shown.");
            OverlayRows.SubWord(coloursRow, "colours", "Which categories are in their colours: each one's On.");
            Button allInColour = OverlayRows.Pill(coloursRow, "All", EventsWindow.AllInColourTip, EventsWindow.SetAllInColour);
            var lookButtons = new Button[3][];
            var segmentationPills = new List<VisualElement>();
            Button segmentationOff = null, byCollision = null, rightOrWrong = null, keptOrDropped = null;
            for (int k = 0; k < 3; k++)
            {
                var stage = (Stage)k;
                VisualElement row = rows.SubRow(CategoryWords[k], CategoryTips[k] + " Off: left out. Grey: grey and faint under what is in colour. On: in its own colours.");
                lookButtons[k] = new Button[3];
                for (int l = 0; l < 3; l++)
                {
                    var look = (StageLook)l;
                    lookButtons[k][l] = OverlayRows.Pill(row, LookNames[l], LookTips[l], () => EventsWindow.SetLook(stage, look));
                }
                if (stage != Stage.Reconstruction) continue;
                // what the colours of a reconstruction's segmentation into collisions show, while Reconstructed is On
                var gap = new Label("· colours") { tooltip = "What the colours of the reconstruction's segmentation into collisions show, hits and towers alike, while Reconstructed is On.", style = { opacity = 0.55f, unityTextAlign = TextAnchor.MiddleLeft } };
                row.Add(gap);
                segmentationOff = OverlayRows.Pill(row, "Off", "The segmented hits and towers in their stage's own colours.", () => EventsWindow.SetSegmentation(null));
                byCollision = OverlayRows.Pill(row, "Collisions", "Each segmented hit in the colour of the collision it was put in; what was rejected grey.", () => EventsWindow.SetSegmentation(SegmentationColouring.Collisions));
                rightOrWrong = OverlayRows.Pill(row, "Right / wrong", RightOrWrongTip, () => EventsWindow.SetSegmentation(SegmentationColouring.RightOrWrong));
                keptOrDropped = OverlayRows.Pill(row, "Kept / dropped", "The segmentation's filtering: what it kept in a collision, and what it dropped.", () => EventsWindow.SetSegmentation(SegmentationColouring.KeptOrDropped));
                segmentationPills.AddRange(new VisualElement[] { gap, segmentationOff, byCollision, rightOrWrong, keptOrDropped });
            }

            // the background, for an event that holds some: left out, shown, or highlighted
            VisualElement backgroundRow = rows.SubRow("background", EventsWindow.BackgroundTip);
            var backgroundButtons = new Button[3];
            for (int l = 0; l < 3; l++)
            {
                var look = (BackgroundLook)l;
                backgroundButtons[l] = OverlayRows.Pill(backgroundRow, EventsWindow.BackgroundLookNames[l], EventsWindow.BackgroundLookTips[l], () => EventsWindow.SetBackgroundLook(look));
            }

            // the Filtering: a time frame's candidates laid over one another, what was rejected left out, the cursors
            VisualElement filteringRow = rows.SubRow("filtering", EventsWindow.FilteringTip);
            Button frameOverlay = OverlayRows.Pill(filteringRow, "Overlay", PlayControls.FrameOverlayTip, () => EventsWindow.SetFrameOverlay(!FrameOverlay.On));
            Button hideRejected = OverlayRows.Pill(filteringRow, "Hide rejected", PlayControls.HideRejectedTip, () => EventsWindow.SetHideRejected(!PlayControls.HideRejected));
            Button gnnNoise = OverlayRows.Pill(filteringRow, "GNN noise", "Hide GNN noise. " + PlayControls.HideGnnNoiseTip, () => EventsWindow.SetHideGnnRejected(!PlayControls.HideGnnNoise));
            VisualElement candidateRow = rows.SubRow("candidate", "The candidate of the frame overlay lit, the others grey; All: each in its own colour.");
            OverlayRows.Pill(candidateRow, "◀", "The candidate before: from All the last, from the first All.", () => EventsWindow.StepCandidate(-1));
            Label candidateNote = OverlayRows.Note(candidateRow);
            OverlayRows.Pill(candidateRow, "▶", "The candidate after: from All the first, from the last All.", () => EventsWindow.StepCandidate(1));
            Button allCandidates = OverlayRows.Pill(candidateRow, "All", "Every candidate lit, each one's reconstruction in its own colour.", () => EventsWindow.LightCandidate(-1));
            VisualElement collisionRow = rows.SubRow("collision", "One collision highlighted, the rest grey. " + PlayControls.CollisionCursorTip);
            Button allCollisions = OverlayRows.Pill(collisionRow, "All", "Every collision in its colours, none greyed.", () => EventsWindow.LightCollision(0));
            var collisionButtons = new Button[CollisionPills];
            for (int k = 0; k < CollisionPills; k++)
            {
                int mine = k + 1;
                collisionButtons[k] = OverlayRows.Pill(collisionRow, mine.ToString(System.Globalization.CultureInfo.InvariantCulture), PlayControls.CollisionCursorTip, () => EventsWindow.LightCollision(mine));
            }
            Label multiplicity = OverlayRows.Note(collisionRow);

            // what of it is shown
            VisualElement showRow = rows.SubRow("draw", "What of the event and the detector is drawn.");
            Button tracks = OverlayRows.Pill(showRow, "Tracks", "Draw the tracks, the incoming beams among them.", () => EventDrawing.ShowTracks = !EventDrawing.ShowTracks);
            Button hits = OverlayRows.Pill(showRow, "Hits", "Draw the hits. (Calorimeter towers are the outreach look's.)", () => EventDrawing.ShowHits = !EventDrawing.ShowHits);
            Button passive = OverlayRows.Pill(showRow, "Passive material", "Hits in passive material: parts that hold no sensitive detector (magnets, beam pipe, supports). Off: only hits in parts that measure.", () => EventDrawing.PassiveMaterial = !EventDrawing.PassiveMaterial);
            Button outside = OverlayRows.Pill(showRow, "Outside detector", "What a simulation follows beyond the detector, and the energy left in the air round it. Off: tracks end at the detector's box, hits in no part are left out.", () => EventDrawing.OutsideDetector = !EventDrawing.OutsideDetector);
            Button smooth = OverlayRows.Pill(showRow, "Smooth edges", "Anti-aliasing of the Scene view's picture (FXAA): no stairs on edges, no shimmer of fine detail as one zooms.", () => EdgeSmoothingPreference.On = !EdgeSmoothingPreference.On);
            var collections = OverlayRows.Pill(showRow, "Collections ▾", "Show or hide the event's collections, grouped by the part of the detector they lie in.", () => CollectionMenu.Of(EventQueue.Current, EventFilter.Current).ShowAsContext());
            var tailLabel = new Label("Tail") { tooltip = "Only the last part of each track is drawn, fading behind its particle: this fraction of the event. 0: the whole track stays.", style = { unityTextAlign = TextAnchor.MiddleLeft } };
            showRow.Add(tailLabel);
            var tail = new Slider(0f, 1f) { tooltip = tailLabel.tooltip, style = { width = 70 } };
            tail.RegisterValueChangedCallback(e =>
            {
                TrackLayer layer = EventTools.LayerOnDetector();
                if (layer != null) layer.Tail = e.newValue;
                SceneView.RepaintAll();
            });
            showRow.Add(tail);

            // the magnetic field drawn
            // What is drawn of it in one place, as the Viewer's Field section has it: shown, isolines, their values, haze.
            VisualElement fieldRow = rows.Row("Field", "The magnetic field drawn in the scene: its isolines, their values, its haze. Which field it is, and the magnets: " + Where.ViewerField + ".");
            OverlayRows.StartsSection(fieldRow);
            // a word of its own, as the Event lines have: the pills start where theirs do
            OverlayRows.SubWord(fieldRow, "drawn", "What of the magnetic field is drawn.");
            Button fieldShown = OverlayRows.Pill(fieldRow, "Shown", "Draw the magnetic field.", () => { FieldTools.Settings.Show = !FieldTools.Settings.Show; FieldTools.ApplyLook(); });
            // One switch for every isoline of the field: the map's (the solenoid's) and the magnets' own, at one step.
            Button isolines = OverlayRows.Pill(fieldRow, "Isolines", "Lines of equal |B|: the field map's on its slice, and each magnet's on its own planes (none in a dipole's even field, rings in a quadrupole's), all at one step.", () =>
            {
                FieldTools.Settings.Isolines = !FieldTools.Settings.Isolines;
                FieldTools.ApplyLook();
            });
            Button isoValues = OverlayRows.Pill(fieldRow, "Values", "Each isoline's value (\"0.75 T\") written beside it.", () => { FieldTools.Settings.IsoLabels = !FieldTools.Settings.IsoLabels; FieldTools.ApplyLook(); });
            Button haze = OverlayRows.Pill(fieldRow, "Haze", "A faint volume, brighter where the field is stronger.", () =>
            {
                ToolchainSettings.SavedField f = FieldTools.Settings;
                f.Look = f.Look != (int)FieldLook.Isolines ? (int)FieldLook.Isolines : (int)FieldLook.Both;
                FieldTools.ApplyLook();
            });
            VisualElement isolineRow = rows.SubRow("isolines", "Tesla between one isoline and the next.");
            var every = new Label("every") { tooltip = "Tesla between one isoline and the next.", style = { unityTextAlign = TextAnchor.MiddleLeft, marginLeft = 4 } };
            isolineRow.Add(every);
            var step = new FloatField { tooltip = "Tesla between one isoline and the next.", isDelayed = true, style = { width = 52 } };
            step.RegisterValueChangedCallback(e => { if (e.newValue > 0) { FieldTools.Settings.IsoStep = e.newValue; FieldTools.ApplyLook(); } });
            isolineRow.Add(step);
            var tesla = new Label("T") { style = { unityTextAlign = TextAnchor.MiddleLeft } };
            isolineRow.Add(tesla);

            // the public's picture
            VisualElement outreachRow = rows.Row("Outreach", "The events as experiments show them to the public: the detector as glass, tracks in one colour, towers, cones, a logo and a caption. Attract mode plays the events in it by themselves.");
            OverlayRows.StartsSection(outreachRow);
            OverlayRows.SubWord(outreachRow, "look", "The outreach look, and what it adds: towers, cones, attract mode.");
            void LookChanged(System.Action<OutreachLook> change)
            {
                OutreachDisplay shown = OutreachTools.Current;
                if (shown == null) return;
                change(shown.Look);
                OutreachTools.Changed(shown);
            }
            Button outreach = OverlayRows.Pill(outreachRow, "On", "Show the events as experiments show them to the public.", () => { OutreachDisplay d = OutreachTools.Current; OutreachTools.Switch(!(d != null && d.On)); });
            Button towers = OverlayRows.Pill(outreachRow, "Towers", "Calorimeter towers: the calorimeters' hits summed in cells of η and φ, pointing away from the vertex, as long as their energy.", () => LookChanged(l => l.Towers = !l.Towers));
            Button cones = OverlayRows.Pill(outreachRow, "Jets", "Jet cones from a simple cone finder on the stage shown — a picture, not an analysis.", () => LookChanged(l => l.Jets = !l.Jets));
            Button attract = OverlayRows.Pill(outreachRow, "Attract", "Attract mode: the simulated events one after another in a random order, in the outreach look. A pause, End or a choice of what happens at the end ends it.", () => AttractMode.Switch(!AttractMode.On));
            // the light at the collision: dragged, it alone is drawn again
            VisualElement lightRow = rows.SubRow("light", GeometryWindow.LightTip);
            var light = new Slider(0f, 1f) { tooltip = GeometryWindow.LightTip, style = { width = 140 } };
            light.RegisterValueChangedCallback(e =>
            {
                OutreachTools.LightChanged(OutreachTools.Current, e.newValue);
                SceneView.RepaintAll();
            });
            lightRow.Add(light);
            var lightValue = new Label { tooltip = GeometryWindow.LightTip, style = { unityTextAlign = TextAnchor.MiddleLeft, opacity = 0.8f } };
            lightRow.Add(lightValue);

            rows.EvenSpacing();

            root.schedule.Execute(() =>
            {
                OverlayRows.Fit(this, root, WidestPx);
                Physics.Event current = EventQueue.Current;
                bool anything = !current.IsEmpty || DetectorRenderer.All.Count > 0;
                nothing.style.display = anything ? DisplayStyle.None : DisplayStyle.Flex;
                controls.style.display = anything ? DisplayStyle.Flex : DisplayStyle.None;
                if (!anything) return;

                EventFilter f = EventFilter.Current;
                // the categories, lit and greyed as the Player's rows are
                OverlayRows.Light(allInColour, StageColours.Lit == 0 && !StageColours.HighlightBackground);
                for (int k = 0; k < 3; k++)
                {
                    var stage = (Stage)k;
                    StageLook look = StageColours.LookOf(stage, f);
                    string holds = StageColours.Holds(current, stage) ? string.Empty : " The event shown holds nothing of it.";
                    for (int l = 0; l < 3; l++)
                    {
                        bool can = StageColours.CanSetLook(stage, (StageLook)l, f);
                        OverlayRows.Light(lookButtons[k][l], (int)look == l, can);
                        lookButtons[k][l].tooltip = (can ? LookTips[l] : StageColours.LastInColourTip) + holds;
                    }
                }
                Verdict verdict = current.IsEmpty ? null : Verdict.Of(current);
                bool segmented = verdict != null && verdict.HasSegmentation;
                foreach (VisualElement one in segmentationPills) one.style.display = segmented ? DisplayStyle.Flex : DisplayStyle.None;
                if (segmented)
                {
                    // usable while Reconstructed is On (and not greyed under the background highlighted)
                    bool open = StageColours.LookOf(Stage.Reconstruction, f) == StageLook.On && !StageColours.BackgroundHighlightedIn(current);
                    bool coloured = StageColours.SegmentationOn;
                    string wait = open ? string.Empty : " " + EventsWindow.ReconstructedNotOnTip;
                    OverlayRows.Light(segmentationOff, !coloured, open);
                    OverlayRows.Light(byCollision, coloured && StageColours.Segmentation == SegmentationColouring.Collisions, open);
                    bool canJudge = StageColours.CanJudgeSegmentation(current);
                    OverlayRows.Light(rightOrWrong, coloured && StageColours.Segmentation == SegmentationColouring.RightOrWrong, open && canJudge);
                    rightOrWrong.tooltip = (canJudge ? RightOrWrongTip : FrameOverlay.IsOverlay(current) ? EventsWindow.JudgeWithOverlayOffTip : RightOrWrongTip + " Not for this event: it holds no truth to hold the segmentation against.") + wait;
                    OverlayRows.Light(keptOrDropped, coloured && StageColours.Segmentation == SegmentationColouring.KeptOrDropped, open);
                }
                // the background's row: only for an event that holds known background
                bool merged = StageColours.HasBackground(current);
                backgroundRow.parent.style.display = merged ? DisplayStyle.Flex : DisplayStyle.None;
                BackgroundLook background = StageColours.BackgroundLookNow;
                for (int l = 0; l < 3; l++) OverlayRows.Light(backgroundButtons[l], (int)background == l);
                // the Filtering, under the Player's conditions
                bool filtering = PlayControls.FilteringOffered(current);
                FrameOverlay overlay = FrameOverlay.Of(current);
                filteringRow.parent.style.display = filtering ? DisplayStyle.Flex : DisplayStyle.None;
                if (filtering)
                {
                    frameOverlay.style.display = PlayControls.OverlayOffered(current) ? DisplayStyle.Flex : DisplayStyle.None;
                    OverlayRows.Light(frameOverlay, FrameOverlay.On);
                    hideRejected.text = $"Hide rejected ({PlayControls.Rejected(current)})";
                    OverlayRows.Light(hideRejected, PlayControls.HideRejected);
                    gnnNoise.style.display = PlayControls.HasSegmentation(current) ? DisplayStyle.Flex : DisplayStyle.None;
                    OverlayRows.Light(gnnNoise, PlayControls.HideGnnNoise);
                }
                candidateRow.parent.style.display = filtering && overlay != null ? DisplayStyle.Flex : DisplayStyle.None;
                int litCandidate = FrameOverlay.CandidateLitIn(current);
                if (filtering && overlay != null)
                {
                    int shown = overlay.Visible.Count;
                    candidateNote.text = litCandidate < 0 ? $"All {shown}" : $"c{overlay.CandidateNumber(litCandidate)} / {shown}";
                    candidateNote.tooltip = PlayControls.CandidateText(current) + "\n" + PlayControls.CandidateTip(current);
                    OverlayRows.Light(allCandidates, litCandidate < 0);
                }
                IReadOnlyList<FrameCollisions.Collision> collisionsOffered = filtering ? PlayControls.CollisionsOffered(current) : System.Array.Empty<FrameCollisions.Collision>();
                bool collisionsShown = filtering && (overlay != null || collisionsOffered.Count >= 1);
                collisionRow.parent.style.display = collisionsShown ? DisplayStyle.Flex : DisplayStyle.None;
                if (collisionsShown)
                {
                    bool canLight = overlay == null || litCandidate >= 0;
                    int litCollision = FrameOverlay.CollisionLitIn(current);
                    OverlayRows.Light(allCollisions, litCollision < 1, canLight);
                    allCollisions.tooltip = canLight ? "Every collision in its colours, none greyed." : PlayControls.LightACandidateFirst;
                    for (int k = 0; k < CollisionPills; k++)
                    {
                        bool used = k < collisionsOffered.Count;
                        collisionButtons[k].style.display = used ? DisplayStyle.Flex : DisplayStyle.None;
                        if (!used) continue;
                        collisionButtons[k].text = PlayControls.CollisionName(collisionsOffered[k], k + 1);
                        OverlayRows.Light(collisionButtons[k], litCollision == k + 1, canLight);
                    }
                    multiplicity.text = canLight ? PlayControls.MultiplicityText(current) : PlayControls.LightACandidateFirst;
                    multiplicity.tooltip = canLight ? "The collisions the classifier predicted, held against those found (N+: that many or more). ⚠: the two disagree." : string.Empty;
                }
                OverlayRows.Light(tracks, EventDrawing.ShowTracks);
                OverlayRows.Light(hits, EventDrawing.ShowHits);
                OverlayRows.Light(passive, EventDrawing.PassiveMaterial);
                OverlayRows.Light(outside, EventDrawing.OutsideDetector);
                OverlayRows.Light(smooth, EdgeSmoothingPreference.On);
                // what is off: switched off, and the steps and repeats of the reconstruction off at first
                int off = EventCollections.Off(current, f);
                collections.text = off == 0 ? "Collections ▾" : $"Collections ({off} off) ▾";
                TrackLayer layer = null;
                foreach (TrackLayer one in TrackLayer.All) if (one != null) layer = one;
                tail.SetEnabled(layer != null);
                if (layer != null) tail.SetValueWithoutNotify(layer.Tail);

                ToolchainSettings.SavedField field = FieldTools.Settings;
                bool any = field.Source != FieldSource.None;
                bool drawn = any && field.Show;
                OverlayRows.Light(fieldShown, drawn, any);
                OverlayRows.Light(isolines, drawn && field.Isolines, drawn);
                OverlayRows.Light(isoValues, drawn && field.Isolines && field.IsoLabels, drawn && field.Isolines);
                OverlayRows.Light(haze, drawn && field.Look != (int)FieldLook.Isolines, drawn);
                // the step stays in its place, usable only with the isolines shown: the line does not jump
                bool stepShown = drawn && field.Isolines;
                every.SetEnabled(stepShown);
                step.SetEnabled(stepShown);
                tesla.SetEnabled(stepShown);
                if (step.focusController?.focusedElement != step) step.SetValueWithoutNotify(field.IsoStep);

                OutreachDisplay display = OutreachTools.Current;
                bool showing = display != null && display.On;
                OutreachLayer energy = display != null ? display.GetComponent<OutreachLayer>() : null;
                OverlayRows.Light(outreach, showing, display != null);
                OverlayRows.Light(towers, showing && display.Look.Towers, showing);
                OverlayRows.Light(cones, showing && display.Look.Jets, showing);
                towers.text = showing && display.Look.Towers && energy != null ? $"Towers ({energy.Towers})" : "Towers";
                cones.text = showing && display.Look.Jets && energy != null ? $"Jets ({energy.Jets})" : "Jets";
                OverlayRows.Light(attract, AttractMode.On, EventPlayer.Events.Count > 0);
                light.SetEnabled(display != null);
                lightValue.SetEnabled(display != null);
                float strength = display != null ? display.Look.Light : OutreachLayer.DefaultLight;
                light.SetValueWithoutNotify(strength);
                lightValue.text = strength <= 0f ? "none" : strength.ToString("0.00");
            }).Every(100);
            return root;
        }
    }

    /// <summary>
    /// The Events panel in the Scene view: more events from the last source (the event file read, or
    /// the particle gun fired: <see cref="Where.ReadOrFire"/>), what the filter leaves out, and the plots.
    /// </summary>
    // Opened from the ROOT band (RootBand): no longer an overlay of its own.
    public sealed class PhysicsOverlay : Overlay
    {
        public const float WidestPx = 460f;

        public override VisualElement CreatePanelContent()
        {
            VisualElement root = OverlayRows.Root(this, WidestPx, out VisualElement controls, out Label nothing, string.Empty);
            nothing.style.display = DisplayStyle.None;
            var rows = new OverlayRows(controls);

            // What this panel can open: where events come from, the filter, then the plots.
            const string FireTip = "More events from the last source: the next entries of the event file, or new ones from the particle gun.";
            VisualElement fireRow = rows.Row("Events", FireTip);
            // the source's own page: the event file's or the gun's, whichever was used last
            Button source = OverlayRows.Pill(fireRow, "Gun…", "The particle gun: " + Where.ViewerGun + ".", () =>
            {
                if (FireRun.FromFile) RootWindow.Open(RootWindow.Section.EventFile);
                else RootWindow.Open(RootWindow.Section.Gun);
            });
            Button fire = OverlayRows.Pill(fireRow, "Fire", FireTip, () => HostedPages.Instance<EventsWindow>().FireNow());
            Label fireNote = OverlayRows.Note(fireRow);

            VisualElement filterRow = rows.Row("Filter", "What of the event the filter leaves out — so that a picture with little in it is never a mystery — and the way back.");
            OverlayRows.StartsSection(filterRow);
            Label filterNote = OverlayRows.Note(filterRow);
            Button showAll = OverlayRows.Pill(filterRow, "Show all", "Everything drawn: no filter, every colour of the legend, tracks and hits. Back, in its place then, leaves out again what was left out.", () =>
            {
                if (EventsWindow.CanGoBack) EventsWindow.Back();
                else EventsWindow.ShowEverything();
            });
            Button filterOpen = OverlayRows.Pill(filterRow, "Filter…", "The filter: " + Where.ViewerFilter + ".", () => RootWindow.Open(RootWindow.Section.Filter));

            VisualElement plotsRow = rows.Row("Plots", "Histograms and spider plots of the event, filling as it plays (" + Where.ViewerPlots + ").");
            OverlayRows.StartsSection(plotsRow);
            Label plotsNote = OverlayRows.Note(plotsRow);
            OverlayRows.Pill(plotsRow, "Canvas", "The plots on their canvas, a window of its own (" + Where.ViewerPlots + " opens it too).", () => PlotsWindow.OpenCanvas());

            rows.EvenSpacing();

            root.schedule.Execute(() =>
            {
                OverlayRows.Fit(this, root, WidestPx);
                EventsWindow physics = HostedPages.Instance<EventsWindow>();
                bool busy = FireRun.Running || Geant4Tools.Running || PodioTools.Reading;
                bool fromFile = FireRun.FromFile;
                source.text = fromFile ? "File…" : "Gun…";
                source.tooltip = fromFile ? "The event file: " + Where.ViewerEventFile + "." : "The particle gun: " + Where.ViewerGun + ".";
                // a file is read, the gun is fired: the Viewer's own button says Read. The count of a
                // "Fire N" is the gun's events, not the file's entries per read: not borrowed for Read.
                string label = physics.FireLabel;
                fire.text = fromFile && label.StartsWith("Fire") ? "Read" : label;
                fire.tooltip = physics.FireBlocked ?? FireTip;
                fire.SetEnabled(!busy && physics.CanFire);
                fireNote.text = FireRun.Running ? "running…" : PodioTools.Reading ? "reading…" : string.Empty;

                Physics.Event current = EventQueue.Current;
                EventFilter f = EventFilter.Current;
                // a colour of the legend switched off leaves things out too; a step or a repeat off at first does not
                bool open = f.LeavesNothingOut && !StageColours.AnyHidden;
                bool back = EventsWindow.CanGoBack;
                showAll.text = back ? "Back" : "Show all";
                showAll.style.display = back || EventsWindow.SomethingLeftOut ? DisplayStyle.Flex : DisplayStyle.None;
                bool nothingLeft = false; // everything filtered out: amber, the one thing to look at
                if (current.IsEmpty) filterNote.text = "no event shown";
                else if (open) filterNote.text = "nothing left out";
                else
                {
                    HitLayer hitLayer = null;
                    foreach (HitLayer one in HitLayer.All) if (one != null) hitLayer = one;
                    int hitsShown = hitLayer != null ? hitLayer.Hits : 0, hitsAll = current.Hits.Count;
                    filterNote.text = !f.Generator && !f.Simulation && !f.Reconstruction ? "every stage off"
                        : hitsAll > 0 ? $"{hitsShown:N0} of {hitsAll:N0} hits" : $"{f.CountPassing(current):N0} of {current.Particles.Count:N0} particles";
                    nothingLeft = (hitsAll > 0 && hitsShown == 0) || f.CountPassing(current) == 0;
                }
                filterNote.style.color = nothingLeft ? new StyleColor(PanelStyle.Amber) : new StyleColor(StyleKeyword.Null);
                int histograms = PlotTools.Plots.Count, spiders = PlotTools.Spiders.Count;
                plotsNote.text = histograms + spiders == 0 ? "none yet" : $"{histograms} histogram" + (histograms == 1 ? "" : "s") + (spiders > 0 ? $", {spiders} spider" + (spiders == 1 ? "" : "s") : "");
            }).Every(200);
            return root;
        }
    }

    /// <summary>
    /// The detector in the Scene view, as the Viewer's Geometry, Field and Maps tabs have it: the geometry shown, its parts drawn and
    /// hidden, and its systems, each shown or not; the magnetic field it is in and the magnets of its
    /// description; the map scored on it (dose, fluence), painted or not. How the field is drawn is
    /// the Display panel's.
    /// </summary>
    // Opened from the ROOT band (RootBand): no longer an overlay of its own.
    public sealed class DetectorOverlay : Overlay
    {
        public const float WidestPx = 520f;
        private static DetectorRenderer Shown => DetectorImport.Shown;

        // The field in a few words: the map's name (shortened), a uniform field's strength, or none.
        internal static string FieldSaid(ToolchainSettings.SavedField field)
        {
            switch (field.Source)
            {
                case FieldSource.Map:
                    string name = System.IO.Path.GetFileNameWithoutExtension(field.MapPath ?? string.Empty);
                    if (name.Length > 40) name = name.Substring(0, 39) + "…"; // a line of its own: room for most of the name
                    return name + (field.Scale != 1 ? $" × {field.Scale:G3}" : "");
                case FieldSource.Uniform:
                    return $"uniform {field.Tesla:G3} T";
                default:
                    return "no field";
            }
        }

        // The magnets of a description by kind, from the first multipole each has: 15 magnets: 4 dipoles, 11 quadrupoles.
        private static string MagnetsSaid(MagnetFields described)
        {
            string[] kinds = { "dipole", "quadrupole", "sextupole", "octupole" };
            var counts = new int[kinds.Length + 1];
            foreach (IField one in described.Magnets)
            {
                int order = kinds.Length;
                if (one is MultipoleField multipole)
                    for (int k = 0; k < multipole.Coefficients.Length; k++)
                        if (multipole.Coefficients[k] != 0 || (multipole.Skews != null && k < multipole.Skews.Length && multipole.Skews[k] != 0)) { order = Mathf.Min(k, kinds.Length); break; }
                counts[order]++;
            }
            var said = new List<string>();
            for (int k = 0; k < kinds.Length; k++)
                if (counts[k] > 0) said.Add($"{counts[k]} {kinds[k]}" + (counts[k] == 1 ? "" : "s"));
            if (counts[kinds.Length] > 0) said.Add($"{counts[kinds.Length]} other");
            return $"{described.Magnets.Count} magnet" + (described.Magnets.Count == 1 ? "" : "s") + (said.Count > 0 ? ": " + string.Join(", ", said) : "");
        }

        public override VisualElement CreatePanelContent()
        {
            VisualElement root = OverlayRows.Root(this, WidestPx, out VisualElement controls, out Label nothing, "No geometry is open: " + Where.ViewerGeometry + ".");
            var rows = new OverlayRows(controls);

            VisualElement geometryRow = rows.Row("Geometry", "The geometry shown and its parts.");
            Label geometryNote = OverlayRows.Note(geometryRow);
            Button showAll = OverlayRows.Pill(geometryRow, "Show all", "Show every part again.", () =>
            {
                DetectorRenderer d = Shown;
                if (d == null) return;
                DetectorKinds.ShowEvery();
                d.ShowAllSubsystems();
            });
            Button partNames = OverlayRows.Pill(geometryRow, "Labels", "The name of each part of the detector written on it: faint, solid for the part under the pointer.", () => DetectorLabels.Enabled = !DetectorLabels.Enabled);
            OverlayRows.Pill(geometryRow, "Geometry…", "The geometry: its file, its parts and systems, materials, changes: " + Where.ViewerGeometry + ".", () => RootWindow.Open(RootWindow.Section.Geometry));
            OverlayRows.OneLine(geometryRow, geometryNote);

            VisualElement systemsRow = rows.SubRow("systems", "The detector's systems (from its description and your systems file): each drawn or not. All: every one; when all are on, none.");
            Button all = OverlayRows.Pill(systemsRow, "All", "Every system; when all are on, none: no part of the detector is drawn.", () =>
            {
                DetectorRenderer d = Shown;
                if (d != null) DetectorKinds.ToggleAll(d);
            });
            var systemButtons = new Dictionary<string, Button>();
            string systemsMade = null;

            // Three sections: Geometry, Magnet, Scoring (the Viewer's Geometry, Field and Maps tabs).
            // Within the Magnet section a line for each thing — the field, the magnets.
            VisualElement fieldRow = rows.Row("Magnet", "The magnetic field the detector is in — a field map, a uniform field or none — and its magnets. How the field is drawn — its isolines, their values, its haze: the Display panel.");
            OverlayRows.StartsSection(fieldRow);
            OverlayRows.SubWord(fieldRow, "field", "The magnetic field the detector is in: a field map, a uniform field or none.");
            Label fieldNote = OverlayRows.Note(fieldRow);
            OverlayRows.Pill(fieldRow, "Field…", "Which field, its scale, the magnets file, further maps: " + Where.ViewerField + ".", () => RootWindow.Open(RootWindow.Section.Field));
            OverlayRows.OneLine(fieldRow, fieldNote);

            // The magnets: the solenoid (the field map's) and the description's beamline magnets.
            VisualElement magnetRow = rows.SubRow("magnets", "The solenoid (its field is the field map) and the beamline magnets of the detector's description (its fields file): their own fields in the field tracks follow and the simulation uses, their regions drawn, their names. (The Systems line's Magnets draws their iron.)");
            Label magnetNote = OverlayRows.Note(magnetRow);
            Button magnets = OverlayRows.Pill(magnetRow, "In the field", "The description's magnets' own fields: in the field tracks follow, their regions drawn.", () =>
            {
                ToolchainSettings.SavedField f = FieldTools.Settings;
                bool now = !(f.Magnets && f.ShowMagnets);
                f.Magnets = now;
                f.ShowMagnets = now;
                FieldTools.Apply();
            });
            Button magnetLabels = OverlayRows.Pill(magnetRow, "Magnet names", "Each magnet's name and kind written beside it: the solenoid (its field at the centre, from the field map) and the description's magnets.", () =>
            {
                FieldTools.Settings.MagnetLabels = !FieldTools.Settings.MagnetLabels;
                FieldTools.ApplyLook();
            });

            // The map scored on the detector: what it is, painted or not, which of the file's maps.
            VisualElement scoringRow = rows.Row("Maps", "A map scored on the detector — dose, 1 MeV-neutron-equivalent fluence, hadron fluence, energy deposited (FLUKA, Geant4 scoring, ROOT) — painted on its surfaces and cut faces, read out under the pointer.");
            OverlayRows.StartsSection(scoringRow);
            Label scoringNote = OverlayRows.Note(scoringRow);
            Button painted = OverlayRows.Pill(scoringRow, "Painted", "The map painted on the detector; off, the detector as it is (the map stays read).", () => ScoredMapsPanel.Painted = !ScoredMapsPanel.Painted);
            Button whichMap = null;
            whichMap = OverlayRows.Pill(scoringRow, "Map ▾", "Which of the file's maps is shown.", () =>
            {
                var menu = new GenericMenu();
                List<string> names = ScoredMapsPanel.MapNames;
                for (int k = 0; k < names.Count; k++)
                {
                    int mine = k;
                    menu.AddItem(new GUIContent(names[k].Replace("/", "∕")), ScoredMapsPanel.Which == k, () => ScoredMapsPanel.Which = mine);
                }
                menu.DropDown(whichMap.worldBound);
            });
            OverlayRows.Pill(scoringRow, "Maps…", "The file, its scale and unit, the colour bar, per-part values, slices: " + Where.ViewerMaps + ".", () => RootWindow.Open(RootWindow.Section.Maps));

            rows.EvenSpacing();

            root.schedule.Execute(() =>
            {
                OverlayRows.Fit(this, root, WidestPx);
                DetectorRenderer shown = Shown;
                nothing.style.display = shown == null ? DisplayStyle.Flex : DisplayStyle.None;
                controls.style.display = shown == null ? DisplayStyle.None : DisplayStyle.Flex;
                if (shown == null) return;
                int drawn = 0, hidden = 0;
                foreach (DetectorRenderer.Subsystem part in shown.Subsystems)
                {
                    if (part.Solids > 0) drawn++;
                    if (part.Hidden) hidden++;
                }
                geometryNote.text = $"{System.IO.Path.GetFileNameWithoutExtension(shown.Bundle.Source)} · {drawn} parts"; // how many are hidden: on the button that shows them
                showAll.text = $"Show {hidden} hidden";
                geometryNote.tooltip = shown.Bundle.Source + $"\n{drawn} parts drawn" + (hidden > 0 ? $", {hidden} hidden" : "");
                showAll.style.display = hidden > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                OverlayRows.Light(partNames, DetectorLabels.Enabled);
                OverlayRows.Light(all, DetectorKinds.AllShown);
                string now = string.Join("|", DetectorKinds.Tops);
                if (now != systemsMade)
                {
                    systemsMade = now;
                    foreach (Button old in systemButtons.Values) old.RemoveFromHierarchy();
                    systemButtons.Clear();
                    foreach (string system in DetectorKinds.Tops)
                    {
                        string mine = system;
                        Button button = OverlayRows.Pill(systemsRow, system, null, () =>
                        {
                            DetectorRenderer d = Shown;
                            if (d != null) DetectorKinds.Toggle(d, mine);
                        });
                        button.style.marginLeft = 0;
                        button.style.marginRight = 6;
                        button.style.marginTop = button.style.marginBottom = 1;
                        systemButtons[system] = button;
                    }
                }
                foreach (KeyValuePair<string, Button> pair in systemButtons)
                {
                    int count = DetectorKinds.Count(shown, pair.Key);
                    bool on = DetectorKinds.IsShown(pair.Key);
                    pair.Value.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    pair.Value.tooltip = $"{count} parts. " + (on ? "Drawn: click to hide them." : "Hidden: click to draw them.");
                    OverlayRows.Light(pair.Value, on);
                }

                ToolchainSettings.SavedField field = FieldTools.Settings;
                MagnetFields described = !string.IsNullOrEmpty(field.MagnetsPath) ? FieldTools.Magnets : null;
                int magnetCount = described != null ? described.Magnets.Count : 0;
                fieldNote.text = FieldSaid(field);
                fieldNote.tooltip = field.Source == FieldSource.Map ? field.MapPath : FieldSaid(field);
                magnetNote.text = (field.Source == FieldSource.Map ? "solenoid" : "") + (magnetCount > 0 ? (field.Source == FieldSource.Map ? " + " : "") + $"{magnetCount} beamline" : "");
                if (magnetNote.text.Length == 0) magnetNote.text = "none";
                magnetNote.tooltip = magnetCount > 0 ? MagnetsSaid(described) : "No fields file of the description: " + Where.ViewerField + ".";
                OverlayRows.Light(magnets, magnetCount > 0 && field.Magnets && field.ShowMagnets, magnetCount > 0);
                magnets.style.display = magnetCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                // what the magnets show: only while they are drawn
                bool magnetsDrawn = magnetCount > 0 && field.ShowMagnets;
                bool anyNamed = magnetsDrawn || field.Source != FieldSource.None; // the solenoid is named from the field map
                OverlayRows.Light(magnetLabels, anyNamed && field.MagnetLabels, anyNamed);
                magnetLabels.style.display = anyNamed ? DisplayStyle.Flex : DisplayStyle.None;

                ScoredField map = ScoredMapsPanel.Current;
                int maps = ScoredMapsPanel.MapNames.Count;
                bool unread = map == null && !string.IsNullOrEmpty(ScoredMapsPanel.MapFile); // a file chosen that did not read: amber
                scoringNote.style.color = unread ? new StyleColor(PanelStyle.Amber) : new StyleColor(StyleKeyword.Null);
                scoringNote.text = map == null
                    ? (string.IsNullOrEmpty(ScoredMapsPanel.MapFile) ? "no map read" : "not read: " + System.IO.Path.GetFileName(ScoredMapsPanel.MapFile))
                    : map.Name + (map.Quantity.Length > 0 ? " · " + map.Quantity : "") + (ScoredMapsPanel.Unit.Length > 0 ? " · " + ScoredMapsPanel.Unit : "");
                OverlayRows.Light(painted, map != null && ScoredMapsPanel.Painted, map != null);
                painted.style.display = map != null ? DisplayStyle.Flex : DisplayStyle.None;
                whichMap.style.display = maps > 1 ? DisplayStyle.Flex : DisplayStyle.None;
                if (maps > 1) whichMap.text = $"Map {Mathf.Clamp(ScoredMapsPanel.Which, 0, maps - 1) + 1} of {maps} ▾";
            }).Every(200);
            return root;
        }
    }
}
