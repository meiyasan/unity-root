using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // Playing the event shown: the play and speed rows, the events kept as a table, and how the event is drawn (stages, tracks, hits).
    public sealed partial class EventsWindow
    {
        // How hits are drawn: what colours them, and their size on screen.
        private static void HitsSection(Physics.Event current)
        {
            if (current.Hits.Count == 0) return;
            HitLayer hits = EventTools.HitsOnDetector();
            if (hits == null) return;
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                // the size in pixels is said in the tooltip: a "px" after the slider ran the row off a narrow window
                EditorGUILayout.PrefixLabel(new GUIContent("Hits", "A mark at each hit, appearing when the clock reaches its time: what colours it, and how large it is on screen, in pixels."));
                var by = (HitColour)EditorGUILayout.EnumPopup(hits.ColourBy, GUILayout.Width(84));
                float size = EditorGUILayout.Slider(hits.Size, 2f, 24f, GUILayout.MinWidth(40));
                if (by != hits.ColourBy) hits.ColourBy = by;
                if (!Mathf.Approximately(size, hits.Size)) hits.Size = size;
            }
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
        }


        // The event shown and playing it — which of its list, step, play, the clock: at the top of the
        // Event Display, outside what scrolls, so they stay in sight whatever section is open. What is set once
        // (what happens at the end, the pace) is PlayingOptions, on the Style tab.
        internal static void PlayControls(Physics.Event current)
        {
            if (EventPlayer.Events.Count == 0)
            {
                // nothing to play yet: where events come from, with the way there
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.InlineNote("No event yet.", GUILayout.ExpandWidth(false));
                    if (GUILayout.Button(new GUIContent("Read a file…", "An event file, read as it is: " + Where.ViewerEvents + "."), EditorStyles.miniButton, GUILayout.ExpandWidth(false))) RootWindow.Open(RootWindow.Tab.Events);
                    if (GUILayout.Button(new GUIContent("Fire the gun…", "The particle gun, and Geant4 on what it fires: " + Where.Geant4Gun + "."), EditorStyles.miniButton, GUILayout.ExpandWidth(false))) Geant4Window.Open(Geant4Window.Tab.Gun);
                    GUILayout.FlexibleSpace();
                }
                return;
            }
            EditorGUILayout.Space(3);
            // the event shown — which of how many, where it came from, what it holds — and whether it plays
            if (EventPlayer.Index >= 0 && current != null && !current.IsEmpty)
                using (new EditorGUILayout.HorizontalScope())
                {
                    string holds = $"{current.Particles.Count:N0} particles, {current.Hits.Count:N0} hits" + (current.Tracks.Count > 0 ? $", {current.Tracks.Count:N0} tracks" : "");
                    (int at, int of) = EventPlayer.InItsList;
                    bool gun = FireRun.OfTheGun(current);
                    GUILayout.Label(new GUIContent($"{at + 1} / {of}", (EventPlayer.Playing ? "Playing" : "Shown") + $": event {at + 1} of the {of} " + (gun ? "the particle gun fired (" + Where.Geant4Events + ")." : "read from the event file (" + Where.ViewerEvents + ").") + " Stepping stays within that list."), PanelStyle.HeaderStyle, GUILayout.ExpandWidth(false));
                    GUILayout.Label(new GUIContent(EventName(current), holds + "\n\n" + Describe(current)),
                        PanelStyle.Clipped, GUILayout.MinWidth(0));
                }
            // its process, as generated, and what the reconstruction took it for, when they are known
            string said = ProcessLine(current);
            if (said.Length > 0)
                GUILayout.Label(new GUIContent(said, "Process: the generator's, as the event file names it. Reconstructed as: the class the experiment's reconstruction gave the event, with its probability (" + Where.EventDisplay + ")."),
                    PanelStyle.Clipped, GUILayout.MinWidth(0));
            PlayRow(current);
        }

        // The events kept, where what was fired or read lands; a click shows one.
        // Forget all is in its title's line; a click picks one and shows it, Ctrl or Cmd adds or takes
        // one, Shift a run, and the × of a picked row forgets all those picked.
        // The events kept are two lists, never mixed: what a file holds, read as it is, and what the particle gun
        // fired (and Geant4 simulated here). Each is its window's: a click on a row shows the event.
        private List<int> Rows(bool ofTheGun, out IReadOnlyList<Physics.Event> kept)
        {
            kept = EventPlayer.Events;
            var rows = new List<int>();
            for (int i = 0; i < kept.Count; i++)
                if (FireRun.OfTheGun(kept[i]) == ofTheGun) rows.Add(i);
            var all = kept;
            fileList.Picked.RemoveWhere(one => !Contains(all, one));
            gunList.Picked.RemoveWhere(one => !Contains(all, one));
            return rows;
        }

        private static bool Busy => FireRun.Running || Geant4Tools.Running || PodioTools.Reading || EventDisplayRun.Running || PodioWriter.Writing;

        /// <summary>The event file's own list: Read for more of its entries, and the events read.</summary>
        internal void FileList()
        {
            List<int> rows = Rows(false, out IReadOnlyList<Physics.Event> kept);
            string file = string.IsNullOrEmpty(PodioTools.File) ? null : System.IO.Path.GetFileName(PodioTools.File);
            ListHead("Events read", rows.Count == 0 ? "none yet" : rows.Count.ToString(), "Events read from the file, as the file has them: its generation, its own simulation and its reconstruction. Nothing is run on them here.",
                new GUIContent(readEvents > 1 ? $"Read {readEvents}" : "Read", file == null ? "No event file is chosen." : $"The next {readEvents} entr" + (readEvents == 1 ? "y" : "ies") + $" of {file}, as the file has them. They are played in " + Where.EventDisplay + "."),
                !Busy && file != null && Toolchain.BridgeIsBuilt, () => FireFrom(1), rows, kept, false);
            if (rows.Count > 0)
            {
                EventTable(kept, rows, fileList);
                PlayedThere();
            }
        }

        /// <summary>The particle gun's line: Fire, what it is aimed with, Replace, Forget all.</summary>
        internal void GunHead()
        {
            List<int> rows = Rows(true, out IReadOnlyList<Physics.Event> kept);
            ParticleInfo aimed = EventTools.Particle(pdg);
            string simulated = FireRun.SimulationFrom.Here == GunSimulation ? "Geant4" : "no simulation";
            string fires = Collisions.On ? Collisions.What : (aimed != null ? (count > 1 ? count + " × " : "") + aimed.Name : pdg.ToString()) + $" at {momentum:G3} GeV/c";
            ListHead("Particle gun", fires + " · " + simulated, "Events the particle gun fires, and their simulation run here in the geometry and field shown (Geant4).",
                new GUIContent(events > 1 ? $"Fire {events}" : "Fire", Collisions.On ? Collisions.Unavailable ?? "Another of the experiment's collisions" + (GunSimulation == FireRun.SimulationFrom.Here ? ", then through Geant4." : ", as generated: no simulation is asked for (" + Where.Geant4Simulation + ").") : aimed == null ? "The gun has no particle with that PDG code (" + Where.Geant4Gun + ")." : "New events from the particle gun" + (GunSimulation == FireRun.SimulationFrom.Here ? ", then through Geant4." : ", as generated: no simulation is asked for (" + Where.Geant4Simulation + ").")),
                !Busy && (Collisions.On ? Collisions.Unavailable == null : aimed != null), () => FireFrom(0), rows, kept, true);
        }

        /// <summary>The events the particle gun fired.</summary>
        internal void GunList()
        {
            List<int> rows = Rows(true, out IReadOnlyList<Physics.Event> kept);
            if (rows.Count > 0)
            {
                EventTable(kept, rows, gunList);
                PlayedThere();
            }
            else PanelStyle.Note("None yet: Fire, above.");
        }

        // A list shows an event in the Scene view; playing it, its colours and its filter are the Event Display's.
        private static void PlayedThere()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                // the note gives way to the button: cut at its edge, all of it on pointing at it
                var button = new GUIContent("Event Display…", Where.EventDisplay);
                float buttonWidth = EditorStyles.miniButton.CalcSize(button).x;
                PanelStyle.InlineNote(new GUIContent("A click shows an event; it plays in", "A click shows an event; it plays in " + Where.EventDisplay + ". Playing it, its colours and its filter are the Event Display's."),
                    GUILayout.MinWidth(0), GUILayout.MaxWidth(Mathf.Max(0f, PanelStyle.LineWidth - buttonWidth - 8f)));
                if (GUILayout.Button(button, EditorStyles.miniButton, GUILayout.Width(buttonWidth))) EventDisplayWindow.Open(EventDisplayWindow.Tab.Event);
            }
        }

        // What the gun's events are simulated by, whatever Fire last ran from.
        private static FireRun.SimulationFrom GunSimulation =>
            (FireRun.SimulationFrom)Mathf.Clamp(EventTools.FireSettings.Simulate, 0, 2) == FireRun.SimulationFrom.None ? FireRun.SimulationFrom.None : FireRun.SimulationFrom.Here;

        // A list's line: its name and what it is of, its own button for more, Replace, and Forget all of that
        // list; in a narrow window Replace and Forget all on a line of their own, under it.
        private void ListHead(string title, string of, string tooltip, GUIContent more, bool can, System.Action fire, List<int> rows, IReadOnlyList<Physics.Event> kept, bool ofTheGun)
        {
            bool narrow = PanelStyle.LineWidth < 360f;
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!can))
                if (GUILayout.Button(more, GUILayout.Width(PanelStyle.ButtonWidth)))
                {
                    fire();
                    EventDisplayWindow.ShowOnce();
                    Shown();
                }
            GUILayout.Label(new GUIContent(title, tooltip), PanelStyle.HeaderStyle, GUILayout.ExpandWidth(false));
            GUILayout.Label(new GUIContent(of, of + "\n\n" + tooltip), PanelStyle.Value, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
            if (narrow)
            {
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
            }
            bool replace = GUILayout.Toggle(ofTheGun ? replaceOnFire : replaceOnRead, new GUIContent("Replace", "On: new events take the place of those of this list. Off: they are added after them."), GUILayout.ExpandWidth(false));
            if (ofTheGun) replaceOnFire = replace;
            else replaceOnRead = replace;
            using (new EditorGUI.DisabledScope(rows.Count == 0))
                if (PanelStyle.RowButton("Forget all", "Forget every event of this list."))
                {
                    var those = new HashSet<Physics.Event>();
                    foreach (int i in rows) those.Add(kept[i]);
                    EventPlayer.Remove(those);
                    (ofTheGun ? gunList : fileList).Picked.Clear();
                    Shown();
                    GUIUtility.ExitGUI();
                }
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>How the event is drawn, set once and seldom: stage colours, tail, tracks behind parts, hits, and the account of every hit.</summary>
        public static void DrawingMore() => MoreDrawing(EventQueue.Current, EventTools.LayerOnDetector());

        /// <summary>
        /// How the event plays, set once and seldom: what happens at its end, whether going to another
        /// event keeps the time, whether quiet stretches are skipped, and the pace.
        /// </summary>
        internal static void PlayingOptions(Physics.Event current)
        {
            bool playable = current != null && !current.IsEmpty && current.TimeMax > current.TimeMin;
            using (new EditorGUI.DisabledScope(!playable))
            {
                // at the end: stop there, play it again, or the next event — one choice
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("At end", "What happens when the event has played to its end. (Attract mode plays the events at random whatever is set here.)"), GUILayout.Width(PanelStyle.NameWidth));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        var choices = new[]
                        {
                            new GUIContent("Stop", "Stop at the end, the event whole."),
                            new GUIContent("Loop", "Play this event again and again."),
                            new GUIContent("Next", "Go on to the next event of the list; after the last, the first again."),
                        };
                        int now = (int)EventPlayer.AtTheEnd, chosen = PanelStyle.Segmented(now, choices);
                        if (chosen != now) EventPlayer.AtTheEnd = (EventPlayer.EndAction)chosen;
                    }
                }
                PanelStyle.Pills(new GUIContent("Clock", "How the clock goes from an event to another, and through an event."), new List<PanelStyle.Pill>
                {
                    PanelStyle.Pill.Switch("Keep time", "Before, after or picking an event keeps the time into it.", EventPlayer.KeepTime, () => EventPlayer.KeepTime = !EventPlayer.KeepTime),
                    PanelStyle.Pill.Switch("Skip quiet", "Stretches where nothing new appears are not waited through, and once 99 % of the event has appeared the rest is shown at once. While things happen, the pace is the one set here.", EventPlayer.SkipQuiet, () => EventPlayer.SkipQuiet = !EventPlayer.SkipQuiet),
                    // lit while held: every event gone to is shown at its end, until Play, a step or a scrub
                    PanelStyle.Pill.Switch("To end", "Every event at its end, whole: every track drawn, every hit shown — this one and any you go to next, until Play, a step or the slider.", EventPlayer.AtEnd, () => { EventPlayer.End(); SceneView.RepaintAll(); }),
                });
                // the slow-down: one number, how many milliseconds of play one nanosecond of the event takes
                using (new EditorGUILayout.HorizontalScope())
                {
                    const string SlowTip = "How many milliseconds of play one nanosecond of the event takes: a larger number plays slower. Type it, or step by ten. Every event plays in proportion to its own length.";
                    EditorGUILayout.PrefixLabel(new GUIContent("Slow-down", SlowTip));
                    double ms = EditorGUILayout.DoubleField(EventPlayer.SecondsPerNanosecond * 1000.0, GUILayout.MinWidth(40));
                    PanelStyle.InlineNote(new GUIContent("ms/ns", SlowTip), GUILayout.ExpandWidth(false));
                    if (Math.Abs(ms - EventPlayer.SecondsPerNanosecond * 1000.0) > 1e-9 && ms > 0) EventPlayer.SecondsPerNanosecond = ms / 1000.0;
                    if (GUILayout.Button(new GUIContent("÷10", "A tenth of the slow-down: ten times faster"), EditorStyles.miniButtonLeft, GUILayout.Width(32))) { EventPlayer.SecondsPerNanosecond = EventPlayer.SecondsPerNanosecond / 10.0; GUI.FocusControl(null); }
                    if (GUILayout.Button(new GUIContent("×10", "Ten times the slow-down: ten times slower"), EditorStyles.miniButtonRight, GUILayout.Width(32))) { EventPlayer.SecondsPerNanosecond = EventPlayer.SecondsPerNanosecond * 10.0; GUI.FocusControl(null); }
                }
                if (playable)
                {
                    double whole = EventPlayer.DurationOf(current), played = EventPlayer.PlayedSecondsOf(current);
                    PanelStyle.Note(EventPlayer.SkipQuiet && played < 0.95 * whole ? $"This event plays in {Seconds(played)} (of {Seconds(whole)}, the quiet stretches skipped)." : $"This event plays in {Seconds(whole)}.");
                }
            }
        }

        // A length of play in a few characters: 0.4 s, 12 s, 3 min, 2.5 h.
        private static string Seconds(double seconds) =>
            seconds < 10 ? $"{seconds:0.#} s" : seconds < 120 ? $"{seconds:0} s" : seconds < 7200 ? $"{seconds / 60:0} min" : $"{seconds / 3600:0.#} h";

        // What is set once and seldom: the tail, tracks seen through the detector, how hits are drawn,
        // and the account of every hit.
        private const string StageColoursPref = "RootView.StageColours";

        [InitializeOnLoadMethod]
        private static void RecallStageColours()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            StageColours.On = EditorPrefs.GetBool(StageColoursPref, true);
        }

        private static GUIStyle swatchOn, swatchOff;

        private static void SwatchStyles()
        {
            if (swatchOn != null) return;
            // the body's own size, as every other row of the window: the legend is read all the time
            swatchOn = new GUIStyle(EditorStyles.label) { padding = new RectOffset(17, 2, 1, 1), wordWrap = false };
            swatchOff = new GUIStyle(swatchOn);
            swatchOff.normal.textColor = swatchOff.hover.textColor = new Color(PanelStyle.Grey.r, PanelStyle.Grey.g, PanelStyle.Grey.b, 0.75f);
        }

        // A square of a colour and what it stands for, in a line of them: a click draws it or leaves it out
        // (off: the square hollow, the words greyed). True when it was clicked.
        private static bool Swatch(Color colour, string text, string tooltip, bool shown = true, bool ring = false)
        {
            SwatchStyles();
            var content = new GUIContent(text, tooltip + (shown ? "\n\nClick: leave these out." : "\n\nLeft out. Click: draw them again."));
            Rect r = GUILayoutUtility.GetRect(content, swatchOn, GUILayout.ExpandWidth(false));
            var square = new Rect(r.x + 2f, r.y + Mathf.Round((r.height - 11f) * 0.5f), 11f, 11f);
            if (UnityEngine.Event.current.type == EventType.Repaint)
            {
                Color c = shown ? colour : new Color(colour.r, colour.g, colour.b, 0.45f);
                if (shown && !ring) EditorGUI.DrawRect(square, c);
                else
                {
                    // hollow: left out; or, for what was missed, the ring it is drawn as
                    EditorGUI.DrawRect(new Rect(square.x, square.y, square.width, 2f), c);
                    EditorGUI.DrawRect(new Rect(square.x, square.yMax - 2f, square.width, 2f), c);
                    EditorGUI.DrawRect(new Rect(square.x, square.y, 2f, square.height), c);
                    EditorGUI.DrawRect(new Rect(square.xMax - 2f, square.y, 2f, square.height), c);
                }
                if (r.Contains(UnityEngine.Event.current.mousePosition)) EditorGUI.DrawRect(r, new Color(1f, 1f, 1f, 0.06f));
            }
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            bool clicked = GUI.Button(r, content, shown ? swatchOn : swatchOff);
            GUILayout.Space(4f);
            return clicked;
        }

        // A stage's switch of the filter, flipped from the legend.
        private static void FlipStage(Stage stage)
        {
            EventFilter filter = EventFilter.Current;
            if (stage == Stage.Generator) filter.Generator = !filter.Generator;
            else if (stage == Stage.Simulation) filter.Simulation = !filter.Simulation;
            else filter.Reconstruction = !filter.Reconstruction;
            EventFilter.NotifyChanged();
            SceneView.RepaintAll();
        }

        private static void FlipQuality(Reconstructed quality)
        {
            EventFilter filter = EventFilter.Current;
            if (!filter.Reconstruction)
            {
                // drawn off because its stage is off: the click draws this colour, stage and all
                filter.Reconstruction = true;
                StageColours.Show(quality, true);
                EventFilter.NotifyChanged();
            }
            else StageColours.Show(quality, !StageColours.Shows(quality));
            SceneView.RepaintAll();
        }

        private static void FlipBackground()
        {
            StageColours.ShowBackground = !StageColours.ShowBackground;
            SceneView.RepaintAll();
        }

        private static void FlipMissed()
        {
            EventFilter filter = EventFilter.Current;
            if (!filter.Simulation)
            {
                filter.Simulation = true;
                StageColours.ShowMissed = true;
                EventFilter.NotifyChanged();
            }
            else StageColours.ShowMissed = !StageColours.ShowMissed;
            SceneView.RepaintAll();
        }

        // How many of a legend's colour are tracks, said in its tooltip: the count on the chip holds hits and tracks together.
        private static string Tracks(RecoQuality q, Reconstructed quality)
        {
            int tracks = q.Tracks(quality);
            return tracks == 0 ? string.Empty : tracks == 1 ? "\n\n1 of them is a track." : $"\n\n{tracks:N0} of them are tracks.";
        }

        // One colour of the legend: its square, its words, whether it is drawn, what a click does.
        private struct Chip
        {
            public Color Colour;
            public string Text, Tooltip;
            public bool Shown, Ring;
            public Action Click;
        }

        /// <summary>
        /// The legend of the event shown: what each colour stands for, with how many there are, and a click on
        /// a colour draws it or leaves it out — a stage (the filter's own switch) or, of the reconstruction,
        /// how well it stands against the simulation.
        /// </summary>
        public static void ColourLegend(Physics.Event current)
        {
            RecoQuality q = RecoQuality.Of(current);
            EventFilter filter = EventFilter.Current;
            string near = RecoQuality.GoodCm.ToString("0.#") + " cm", far = RecoQuality.FarCm.ToString("0.#") + " cm";
            var chips = new List<Chip>
            {
                new Chip { Colour = StageColours.Generated, Text = "generated", Tooltip = "What the generator made: the collision itself, before any detector. White, unless the event holds nothing else or the style colours by a quantity. A path is solid, and dashed beside the same particle's simulated track where both are drawn.", Shown = filter.Generator, Click = () => FlipStage(Stage.Generator) },
                new Chip { Colour = StageColours.Simulated, Text = "simulated", Tooltip = "What the simulation made of it in the detector: in the particle style's own colours (" + Where.EventDisplayStyle + ").", Shown = filter.Simulation, Click = () => FlipStage(Stage.Simulation) },
            };
            bool r = filter.Reconstruction;
            if (!q.Compared)
                chips.Add(new Chip { Colour = StageColours.Good, Text = "reconstructed", Tooltip = "What the reconstruction concluded: its hits and tracks. This event holds no simulation to hold it against, so it is not judged.", Shown = r, Click = () => FlipStage(Stage.Reconstruction) });
            else
            {
                chips.Add(new Chip { Colour = StageColours.Good, Text = $"good {q.Good:N0}", Tooltip = "Reconstructed, and standing for one thing of the simulation. A hit: the same cell or the file's own links, else the hits of one particle within " + near + ". A track: the file links it to one particle." + Tracks(q, Reconstructed.Good), Shown = r && StageColours.Shows(Reconstructed.Good), Click = () => FlipQuality(Reconstructed.Good) });
                chips.Add(new Chip { Colour = StageColours.Ambiguous, Text = $"ambiguous {q.Ambiguous:N0}", Tooltip = "Reconstructed, but it could stand for several things of the simulation. A hit: several particles' hits, or only near one (within " + far + "). A track: the file links it to several particles." + Tracks(q, Reconstructed.Ambiguous), Shown = r && StageColours.Shows(Reconstructed.Ambiguous), Click = () => FlipQuality(Reconstructed.Ambiguous) });
                chips.Add(new Chip { Colour = StageColours.Wrong, Text = $"wrong {q.Wrong:N0}", Tooltip = "Reconstructed, and nothing of the simulation is there: a ghost, a wrong combination. A hit: the simulation left nothing within " + far + ", where other hits of its collection stand for something simulated. A track: the file links it to no particle, where it links other tracks of its collection." + Tracks(q, Reconstructed.Wrong), Shown = r && StageColours.Shows(Reconstructed.Wrong), Click = () => FlipQuality(Reconstructed.Wrong) });
                if (q.Noise > 0)
                    chips.Add(new Chip { Colour = StageColours.Noise, Text = $"noise {q.Noise:N0}", Tooltip = "Reconstructed hits with nothing simulated about them, in collections the experiment's event display says hold its detector's own noise: not a mistake of the reconstruction.", Shown = r && StageColours.Shows(Reconstructed.Noise), Click = () => FlipQuality(Reconstructed.Noise) });
                if (q.NotJudged > 0)
                    chips.Add(new Chip { Colour = StageColours.NotJudged, Text = $"not judged {q.NotJudged:N0}", Tooltip = "Reconstructed, with nothing in the file to hold it against the simulation, so neither good nor wrong. A hit: no hit of its collection stands for anything simulated (the file lacks that detector's simulation). A track: the file links no track of its collection to a particle." + Tracks(q, Reconstructed.Unknown), Shown = r && StageColours.Shows(Reconstructed.Unknown), Click = () => FlipQuality(Reconstructed.Unknown) });
                // (a ring in the simulation's colour: what was missed is drawn open, in the simulation's colours)
                chips.Add(new Chip { Colour = StageColours.Simulated, Text = $"missed {q.Missed:N0}", Tooltip = "Simulated, and nothing reconstructed stands for it: a hit drawn as a ring, a particle's path dashed, in the simulation's colours.", Shown = filter.Simulation && StageColours.ShowMissed, Ring = true, Click = FlipMissed });
            }
            // what was merged into the event from other sources, beside the judged colours (before "missed")
            if (q.HasBackground)
            {
                var background = new Chip
                {
                    Colour = StageColours.Background, Text = q.Compared ? $"background {q.Background:N0}" : "background",
                    Tooltip = $"What was merged into the event from other sources (beam gas, synchrotron radiation, other collisions): its {q.BackgroundParticles:N0} particles and {q.BackgroundHits:N0} simulated hits"
                              + (q.Compared ? $", and the {q.Background:N0} reconstructed hits and tracks that stand only for it" : "") + ", drawn in this colour. Never counted as wrong or missed." + Tracks(q, Reconstructed.Background),
                    Shown = StageColours.ShowBackground, Click = FlipBackground,
                };
                if (q.Compared) chips.Insert(chips.Count - 1, background);
                else chips.Add(background);
            }
            bool someOut = StageColours.AnyHidden || filter.StagesShown < 3;
            var showAll = new GUIContent("All colours", "Every stage and every colour of the legend drawn again.");
            // as many on a line as the window's width takes
            SwatchStyles();
            float room = PanelStyle.LineWidth - 4f, used = 0f;
            EditorGUILayout.BeginHorizontal();
            foreach (Chip chip in chips)
            {
                float width = swatchOn.CalcSize(new GUIContent(chip.Text)).x + swatchOn.margin.horizontal + 4f; // its margins and the gap after it
                if (used > 0f && used + width > room)
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                    used = 0f;
                }
                used += width;
                if (Swatch(chip.Colour, chip.Text, chip.Tooltip, chip.Shown, chip.Ring)) chip.Click();
            }
            if (someOut)
            {
                if (used + EditorStyles.miniButton.CalcSize(showAll).x > room)
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                }
                if (GUILayout.Button(showAll, EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    StageColours.ShowAll();
                    filter.Generator = filter.Simulation = filter.Reconstruction = true;
                    EventFilter.NotifyChanged();
                    SceneView.RepaintAll();
                }
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        // The stages told apart by colour: the switch, and what each colour says of the event shown.
        private static void StageColoursRow(Physics.Event current)
        {
            bool on = EditorGUILayout.Toggle(new GUIContent("Stage colours", "Tell the three stages apart whatever the particle style: generated in white, simulated in the style's colours, reconstructed hits and tracks by how they stand against the simulation of the same event. Off: every stage in the style's colours."), StageColours.On);
            if (on != StageColours.On)
            {
                StageColours.On = on;
                EditorPrefs.SetBool(StageColoursPref, on);
                SceneView.RepaintAll();
            }
        }

        /// <summary>
        /// What is drawn of the event shown, in a line or two that stay in sight: the colours' legend, each
        /// colour a switch; with the stage colours off, the three stages as plain switches.
        /// </summary>
        public static void StageSwitches(Physics.Event current)
        {
            if (StageColours.On) ColourLegend(current);
            else StagesRow(current);
        }

        /// <summary>What of the event is drawn besides its stages: tracks, hits, outside the detector, collections.</summary>
        public static void ShowSwitches() => ShowRow(EventQueue.Current, EventTools.LayerOnDetector());

        private static void MoreDrawing(Physics.Event current, TrackLayer layer)
        {
            PanelStyle.Header("Drawing", "How the event is drawn, whatever the particle style below.");
            StageColoursRow(current);
            if (layer != null)
            {
                EditorGUI.BeginChangeCheck();
                float tail = EditorGUILayout.Slider(new GUIContent("Tail", "Only the last part of each track is drawn, fading behind its particle: this fraction of the event. 0: the whole track stays."), layer.Tail, 0f, 1f);
                int percent = EditorGUILayout.IntSlider(new GUIContent("Behind parts (%)", "How opaque a track is drawn where a part of the detector is in front of it: 0 % hidden, 100 % as bright as in the open."), Mathf.RoundToInt(layer.HiddenOpacity * 100f), 0, 100);
                if (EditorGUI.EndChangeCheck())
                {
                    layer.Tail = tail;
                    layer.HiddenOpacity = percent / 100f;
                    SceneView.RepaintAll();
                }
            }
            else NoDetector("No detector is shown: tracks are drawn in one.");
            HitsSection(current);
            // where every hit of the event went, in one note: nothing is hidden without saying so
            HitLayer hits = EventTools.HitsOnDetector();
            if (hits != null && hits.Hits + hits.Filtered + hits.InNoPart + hits.InPassive > 0)
                PanelStyle.Note($"Hits: {current.Hits.Count:N0} in the event, in {current.Collections.Count} collections; {hits.Hits:N0} drawn, {hits.Reached:N0} of them reached by the clock" +
                    (hits.Filtered > 0 ? $"; {hits.Filtered:N0} left out by the filter" : "") +
                    (hits.InNoPart > 0 ? $"; {hits.InNoPart:N0} outside the detector " + (EventDrawing.OutsideDetector ? "(grey)" : "(not drawn)") : "") +
                    (hits.InPassive > 0 ? $"; {hits.InPassive:N0} in passive material " + (EventDrawing.PassiveMaterial ? "(drawn)" : "(not drawn)") : "") +
                    (layer != null && layer.Outside > 0 ? $". Tracks cut at the detector: {layer.Outside}" : ""));
        }

        /// <summary>No detector is shown: said in a line, with the way to open a geometry.</summary>
        internal static void NoDetector(string said)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                PanelStyle.Warning(said);
                if (PanelStyle.RowButton("Geometry…", Where.ViewerGeometry)) RootWindow.Open(RootWindow.Tab.Geometry);
            }
        }

        private static void Shown()
        {
            SceneView.RepaintAll();
            GUIUtility.ExitGUI(); // the list this was drawn from has changed
        }

        // What of the event is drawn: tracks, hits, what lies outside the detector, hits in passive
        // material; and which collections.
        private static void ShowRow(Physics.Event current, TrackLayer layer)
        {
            EventFilter filter = EventFilter.Current;
            HitLayer hits = EventTools.HitsOnDetector();
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Tracks", "The tracks, the incoming beams among them.", EventDrawing.ShowTracks, () => { EventDrawing.ShowTracks = !EventDrawing.ShowTracks; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Hits", "The hits. (Calorimeter towers, made of hits, are the outreach display's own switch.)", EventDrawing.ShowHits, () => { EventDrawing.ShowHits = !EventDrawing.ShowHits; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Outside detector", "What a simulation follows beyond the detector — escaping muons, neutrons, photons, through the world's air for tens of metres — and the energy it leaves there. Nothing measures it. Off: tracks end at the detector's box, hits in no part are left out; on: all of it, those hits grey.", EventDrawing.OutsideDetector, () => { EventDrawing.OutsideDetector = !EventDrawing.OutsideDetector; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Passive material", "Hits in parts that hold no sensitive detector (magnets, beam pipe, supports). A simulation that scores every volume, as RootView's Geant4 run does, leaves most of the energy there; no detector measures it.", EventDrawing.PassiveMaterial, () => { EventDrawing.PassiveMaterial = !EventDrawing.PassiveMaterial; SceneView.RepaintAll(); }),
                PanelStyle.Pill.MenuButton(filter.HiddenCollections.Count == 0 ? "All collections" : $"{filter.HiddenCollections.Count} collections hidden", "Show or hide the event's collections — one detector's hits, one algorithm's tracks — grouped by the part of the detector they lie in.", () => CollectionMenu.Of(current, filter).ShowAsContext(), !current.IsEmpty),
            };
            PanelStyle.Pills(new GUIContent("Show", "What of the event is drawn."), pills);
        }

        // The three stages, with what the event holds of each; the same switches as the player bar's.
        private static void StagesRow(Physics.Event current)
        {
            EventFilter filter = EventFilter.Current;
            var pills = new List<PanelStyle.Pill>();
            foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
            {
                Stage mine = stage;
                bool on = filter.Passes(stage);
                int particles = current.Count(ItemKind.Particle, stage), hits = current.Count(ItemKind.Hit, stage), tracks = current.Count(ItemKind.Track, stage);
                bool any = particles + hits + tracks > 0;
                string colour = stage == Stage.Generator ? "Drawn grey." : stage == Stage.Simulation ? "Drawn in the particle style's colours; what the reconstruction missed open (a ring, a dashed path)." : "Drawn green where it stands for one thing of the simulation, orange where that is ambiguous, red where nothing of the simulation is there.";
                string holds = (any ? $"{particles:N0} particles, {hits:N0} hits" + (tracks > 0 ? $", {tracks:N0} tracks" : "") : "Nothing in the event shown; the switch is for every event.") + (StageColours.On ? "\n\n" + colour : "");
                pills.Add(PanelStyle.Pill.Switch(stage.ToString(), holds, on, () =>
                {
                    if (mine == Stage.Generator) filter.Generator = !on;
                    else if (mine == Stage.Simulation) filter.Simulation = !on;
                    else filter.Reconstruction = !on;
                    EventFilter.NotifyChanged();
                    SceneView.RepaintAll();
                })); // always to press: greyed with an event that had none of the stage, it could not be switched for the next
            }
            PanelStyle.Pills(new GUIContent("Stages", "Generator: the initial interaction. Simulation: the transport through the detector (Geant4), which takes over from the generator. Reconstruction: what the algorithms concluded."), pills);
        }

        /// <summary>One list of events as it stands in the window: how far it is scrolled, how tall the user made it.</summary>
        [System.Serializable]
        private sealed class ListState
        {
            public Vector2 Scroll;
            public float Height; // 0: as many rows as fit, up to eight
            [System.NonSerialized] public int ShownBefore = -2, CountBefore = -1;
            // The events picked out in this list (to forget together), and where a Shift click's run begins.
            [System.NonSerialized] public HashSet<Physics.Event> Picked = new HashSet<Physics.Event>();
            [System.NonSerialized] public Physics.Event PickedFrom;
        }

        [SerializeField] private ListState fileList = new ListState(), gunList = new ListState();

        private const float RowHeight = 20f, HeaderHeight = 16f;

        private static bool Contains(IReadOnlyList<Physics.Event> kept, Physics.Event one)
        {
            for (int i = 0; i < kept.Count; i++)
                if (ReferenceEquals(kept[i], one)) return true;
            return false;
        }

        private static int IndexIn(IReadOnlyList<Physics.Event> kept, Physics.Event one)
        {
            for (int i = 0; i < kept.Count; i++)
                if (ReferenceEquals(kept[i], one)) return i;
            return -1;
        }
        private static GUIStyle cell, cellRight, cellIndex, badge, cellBold;

        // A stage's badge: the stage's key colour (StageColours.Key, as the legend has it), darkened for the white letter on it.
        private static Color BadgeColour(Stage stage)
        {
            Color key = StageColours.Key(stage);
            return new Color(key.r * 0.62f, key.g * 0.62f, key.b * 0.62f, 1f);
        }

        // The events kept as a table, newest at the bottom: number, where it came from, which stages it
        // holds, particles, hits, and × to forget it. A click shows one. Up to eight rows before it
        // scrolls (the grip beneath gives it more or less room); the one shown is kept in sight when
        // another is shown or more are added.
        private void EventTable(IReadOnlyList<Physics.Event> kept, List<int> rows, ListState list)
        {
            if (list.Picked == null) list.Picked = new HashSet<Physics.Event>(); // (not serialized: gone after a reload)
            HashSet<Physics.Event> picked = list.Picked;
            if (cell == null)
            {
                cell = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, padding = new RectOffset(2, 2, 0, 0) };
                cellBold = new GUIStyle(cell) { fontStyle = FontStyle.Bold };
                cellRight = new GUIStyle(cell) { alignment = TextAnchor.MiddleRight };
                cellIndex = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip };
                badge = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0) };
            }
            // (narrower, with a shorter title, in a narrow window: the event's name keeps most of the room)
            bool narrow = EditorGUIUtility.currentViewWidth < 400f;
            // the counts' columns as wide as their widest count, and a gap before it, so that two never run together
            int mostParticles = 0, mostHits = 0;
            foreach (int i in rows)
            {
                mostParticles = Mathf.Max(mostParticles, kept[i].Particles.Count);
                mostHits = Mathf.Max(mostHits, kept[i].Hits.Count);
            }
            const float Gap = 8f;
            float Wide(int most) => cellRight.CalcSize(new GUIContent(most.ToString("N0"))).x + Gap;
            float Index = narrow ? 20f : 30f, Particles = Mathf.Max(narrow ? 40f : 70f, Wide(mostParticles)), HitsWidth = Mathf.Max(narrow ? 40f : 62f, Wide(mostHits));
            const float Badges = 54f, Forget = 20f;
            // the columns, right to left, within a row's rect
            void Columns(Rect r, out Rect index, out Rect name, out Rect stages, out Rect particles, out Rect hits, out Rect forget)
            {
                forget = new Rect(r.xMax - Forget, r.y, Forget, r.height);
                hits = new Rect(forget.x - HitsWidth - 4f, r.y, HitsWidth, r.height);
                particles = new Rect(hits.x - Particles, r.y, Particles, r.height);
                stages = new Rect(particles.x - Badges - 6f, r.y, Badges, r.height);
                index = new Rect(r.x, r.y, Index, r.height);
                name = Rect.MinMaxRect(index.xMax + 4f, r.y, stages.x - 4f, r.yMax);
            }

            // titles over the columns
            Rect head = EditorGUILayout.GetControlRect(false, HeaderHeight);
            head.xMin += 4f; head.xMax -= 4f + 14f; // the box's edge and its scrollbar
            Columns(head, out Rect hIndex, out Rect hName, out Rect hStages, out Rect hParticles, out Rect hHits, out _);
            GUI.Label(hIndex, "#", PanelStyle.ColumnTitleRight);
            GUI.Label(hName, "Event", PanelStyle.ColumnTitle);
            GUI.Label(hStages, new GUIContent("Stages", "G generator, S simulation, R reconstruction: what the event holds."), PanelStyle.ColumnTitle);
            GUI.Label(hParticles, new GUIContent(narrow ? "Part." : "Particles", "Particles"), PanelStyle.ColumnTitleRight);
            GUI.Label(hHits, "Hits", PanelStyle.ColumnTitleRight);

            float content = rows.Count * RowHeight;
            float height = list.Height > 0 ? list.Height : Mathf.Min(rows.Count, 8) * RowHeight + EditorStyles.helpBox.padding.vertical + 2f;
            // keep the one shown in sight when it changes or more come
            float view = height - EditorStyles.helpBox.padding.vertical - 2f;
            if (EventPlayer.Index != list.ShownBefore || rows.Count != list.CountBefore)
            {
                int at = rows.IndexOf(EventPlayer.Index);
                if (at >= 0)
                {
                    float top = at * RowHeight;
                    if (top < list.Scroll.y) list.Scroll.y = top;
                    else if (top + RowHeight > list.Scroll.y + view) list.Scroll.y = top + RowHeight - view;
                }
                list.ShownBefore = EventPlayer.Index;
                list.CountBefore = rows.Count;
            }
            list.Scroll = EditorGUILayout.BeginScrollView(list.Scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, EditorStyles.helpBox, GUILayout.Height(height));
            UnityEngine.Event e = UnityEngine.Event.current;
            Color selected = PanelStyle.SelectedRow, stripe = PanelStyle.StripeRow, hover = PanelStyle.HoverRow;
            Color pickedColour = new Color(selected.r, selected.g, selected.b, 0.45f);
            int forget = -1, show = -1;
            for (int row = 0; row < rows.Count; row++)
            {
                int i = rows[row];
                Rect r = GUILayoutUtility.GetRect(10f, RowHeight, GUILayout.ExpandWidth(true));
                // rows out of sight are laid out but not drawn: told by the row's number, the same in every
                // pass (a layout pass has no rects yet, and would count other controls than the passes after it)
                float rowTop = row * RowHeight;
                if (rowTop + RowHeight < list.Scroll.y || rowTop > list.Scroll.y + view) continue;
                Physics.Event one = kept[i];
                bool isShown = i == EventPlayer.Index;
                Columns(r, out Rect index, out Rect name, out Rect stages, out Rect particles, out Rect hits, out Rect cross);
                if (e.type == EventType.Repaint)
                {
                    if (isShown) EditorGUI.DrawRect(r, selected);
                    else if (picked.Contains(one)) EditorGUI.DrawRect(r, pickedColour);
                    else if (r.Contains(e.mousePosition)) EditorGUI.DrawRect(r, hover);
                    else if (row % 2 == 1) EditorGUI.DrawRect(r, stripe);
                }
                GUI.Label(index, (row + 1).ToString(), cellIndex);
                GUI.Label(name, new GUIContent(EventName(one), Describe(one)), isShown ? cellBold : cell);
                // a badge per stage: lit in the stage's colour when the event holds some of it
                float x = stages.x;
                foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                {
                    var b = new Rect(x, r.y + 3f, 16f, r.height - 6f);
                    x += 19f;
                    int n = one.Count(ItemKind.Particle, stage) + one.Count(ItemKind.Hit, stage) + one.Count(ItemKind.Track, stage) + one.Count(ItemKind.Cluster, stage);
                    // a reconstruction beside a simulation run here is not that simulation's: said, not passed over
                    bool apart = stage == Stage.Reconstruction && n > 0 && (one.Header.Source ?? string.Empty).Contains(" + ") && !EventDisplayRun.IsReconstructedHere(one);
                    string letter = stage == Stage.Generator ? "G" : stage == Stage.Simulation ? "S" : "R";
                    if (e.type == EventType.Repaint)
                    {
                        Color c = BadgeColour(stage);
                        EditorGUI.DrawRect(b, n > 0 && !apart ? c : new Color(c.r, c.g, c.b, apart ? 0.4f : 0.12f));
                    }
                    Color was = GUI.contentColor;
                    GUI.contentColor = n > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                    string holds = $"{stage}: " + (n > 0 ? $"{one.Count(ItemKind.Particle, stage):N0} particles, {one.Count(ItemKind.Hit, stage):N0} hits" : "none");
                    if (stage == Stage.Simulation)
                    {
                        // the one stage RootView runs itself: a click simulates the event (again) in the geometry and field shown
                        string cannot = FireRun.CannotSimulate(one);
                        bool can = cannot == null && !Geant4Tools.Running;
                        string tip = holds + "\n\n" + (can ? (n > 0 ? "Click: simulate the gun's event again in the geometry and field shown (Geant4); the new simulation takes the place of this one, in this row." : "Click: simulate it in the geometry and field shown (Geant4).")
                            : Geant4Tools.Running ? "Geant4 is running." : cannot);
                        GUI.Label(b, new GUIContent(letter, tip), badge);
                        if (can) EditorGUIUtility.AddCursorRect(b, MouseCursor.Link);
                        if (can && e.type == EventType.MouseDown && e.button == 0 && b.Contains(e.mousePosition))
                        {
                            e.Use();
                            Geant4Tools.Simulate(new[] { one });
                        }
                    }
                    else if (stage == Stage.Reconstruction && FireRun.OfTheGun(one))
                    {
                        // an event of the gun simulated here: a click reconstructs it with the experiment's command
                        string cannot = EventDisplayRun.CannotReconstruct(one, EventDisplay.OfActiveScene());
                        bool can = cannot == null && !Busy;
                        string tip = holds + "\n\n" + (can
                            ? (n > 0 && !apart ? "Click: reconstruct it again" : "Click: reconstruct it") + " with the experiment's command (" + Where.EventDisplaySetup + "), on this event written as an EDM4hep file; the result takes its place, in this row.\n\n" + PodioWriter.NamesNote
                            : cannot ?? (EventDisplayRun.Running ? "A reconstruction is running." : "Something else is running."));
                        if (apart) tip += "\n\nThe reconstruction it holds is not this simulation's: it came with the file, and this event was simulated again here.";
                        GUI.Label(b, new GUIContent(letter, tip), badge);
                        if (can) EditorGUIUtility.AddCursorRect(b, MouseCursor.Link);
                        if (can && e.type == EventType.MouseDown && e.button == 0 && b.Contains(e.mousePosition))
                        {
                            e.Use();
                            EventDisplayRun.Reconstruct(EventDisplay.OfActiveScene(), one);
                            RootViewWindow.RepaintAll();
                        }
                    }
                    else GUI.Label(b, new GUIContent(letter, holds + (stage == Stage.Reconstruction ? (apart ? "\n\nNot this simulation's: it was made from the file's own simulation, and this event was simulated again here. Read the entry again to have the three together." : "\n\nAn experiment's own algorithms, not run here: it comes with an event file, beside the file's own simulation.") : "")), badge);
                    GUI.contentColor = was;
                }
                GUI.Label(particles, one.Particles.Count.ToString("N0"), cellRight);
                GUI.Label(hits, one.Hits.Count.ToString("N0"), cellRight);
                if (GUI.Button(new Rect(cross.x + 2f, r.y + 2f, cross.width - 2f, r.height - 4f), new GUIContent("×", picked.Count > 1 && picked.Contains(one) ? $"Forget the {picked.Count} events picked." : "Forget this event."), EditorStyles.miniButton)) forget = i;
                else if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                {
                    if (e.shift && list.PickedFrom != null && IndexIn(kept, list.PickedFrom) >= 0)
                    {
                        // a run, from the one last clicked to this one
                        int from = IndexIn(kept, list.PickedFrom);
                        if (!(e.control || e.command)) picked.Clear();
                        for (int k = Mathf.Min(from, i); k <= Mathf.Max(from, i); k++)
                            if (rows.Contains(k)) picked.Add(kept[k]); // a run stays within its list
                    }
                    else if (e.control || e.command)
                    {
                        // one more, or one fewer; the one shown counts as picked from the start
                        if (picked.Count == 0 && rows.Contains(EventPlayer.Index) && EventPlayer.Index != i) picked.Add(kept[EventPlayer.Index]);
                        if (!picked.Remove(one)) picked.Add(one);
                        list.PickedFrom = one;
                    }
                    else
                    {
                        picked.Clear();
                        picked.Add(one);
                        list.PickedFrom = one;
                        show = i;
                    }
                    e.Use();
                    RootViewWindow.RepaintAll();
                }
            }
            EditorGUILayout.EndScrollView();
            list.Height = ListGrip(list.Height, height, this);
            if (forget >= 0)
            {
                if (picked.Count > 1 && picked.Contains(kept[forget])) EventPlayer.Remove(new HashSet<Physics.Event>(picked));
                else EventPlayer.Remove(forget);
                picked.Clear();
                Shown();
            }
            if (show >= 0 && show != EventPlayer.Index && EventPlayer.Show(show)) Shown();
            if (e.type == EventType.MouseMove) RootViewWindow.RepaintAll(); // the hover follows the pointer
        }

        // "Process: DIS  ·  Reconstructed as: DIS (p = 0.87)": what is known of the two, empty if neither.
        internal static string ProcessLine(Physics.Event one)
        {
            if (one == null || one.IsEmpty) return string.Empty;
            var parts = new List<string>();
            string process = Truth.ProcessLine(one);
            if (process.Length > 0) parts.Add(process);
            string verdict = Verdict.Of(one)?.Line ?? string.Empty;
            if (verdict.Length > 0) parts.Add(verdict);
            return string.Join("  ·  ", parts);
        }

        // An event's name in a line: where it came from and its number there; RootView's own Geant4 runs
        // as "Geant4" (the version and physics list are in the tooltip, with everything else).
        private static string EventName(Physics.Event one)
        {
            string source = string.IsNullOrEmpty(one.Header.Source) ? "event" : one.Header.Source;
            source = System.Text.RegularExpressions.Regex.Replace(source, @"Geant4 \d[\d.]*( \S+)?", "Geant4");
            return $"{source} #{one.Header.Entry}";
        }

        /// <summary>
        /// A grip under a list: dragged, it gives the list more or less room. Returns the list's height
        /// (<paramref name="height"/> until it is first dragged, from <paramref name="heightNow"/> then).
        /// </summary>
        private static readonly int GripHint = "RootViewListGrip".GetHashCode();

        internal static float ListGrip(float height, float heightNow, EditorWindow window)
        {
            Rect grip = EditorGUILayout.GetControlRect(false, 7f);
            var handle = new Rect(grip.center.x - 18f, grip.y + 2f, 36f, 3f);
            EditorGUI.DrawRect(handle, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.3f) : new Color(0f, 0f, 0f, 0.3f));
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeVertical);
            int id = GUIUtility.GetControlID(GripHint, FocusType.Passive, grip);
            UnityEngine.Event e = UnityEngine.Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (grip.Contains(e.mousePosition)) { GUIUtility.hotControl = id; height = heightNow; e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { height = Mathf.Clamp(height + e.delta.y, 32f, 1200f); e.Use(); window.Repaint(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
            }
            return height;
        }

        // One of the editor's own icons (its dark-skin form in the dark skin), with a tooltip.
        private static GUIContent Icon(string name, string tooltip)
        {
            Texture image = EditorGUIUtility.FindTexture(EditorGUIUtility.isProSkin ? "d_" + name : name) ?? EditorGUIUtility.FindTexture(name);
            return image != null ? new GUIContent(image, tooltip) : new GUIContent(name, tooltip);
        }

        // Playing the event shown, as the player bar along the Scene view does it: the event before and
        // after, a step back and on, play, the clock. The same EventPlayer behind both.
        private static GUIStyle rightLabel;
        private static GUIStyle RightLabel => rightLabel ?? (rightLabel = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip });

        private static void PlayRow(Physics.Event current)
        {
            bool playable = current != null && !current.IsEmpty && current.TimeMax > current.TimeMin;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!playable))
                {
                    // the event before and after on the outside, a step back and on beside play
                    using (new EditorGUI.DisabledScope(EventPlayer.Events.Count < 2))
                        if (GUILayout.Button(Icon("Animation.FirstKey", "The event before (from the first, the last)"), EditorStyles.miniButtonLeft, GUILayout.Width(26), GUILayout.Height(20)) && EventPlayer.Previous()) Shown();
                    if (GUILayout.Button(Icon("Animation.PrevKey", "A step back: a fiftieth of the event"), EditorStyles.miniButtonMid, GUILayout.Width(26), GUILayout.Height(20))) { EventPlayer.Step(-0.02); SceneView.RepaintAll(); }
                    if (GUILayout.Button(Icon(EventPlayer.Playing ? "PauseButton" : "PlayButton", EventPlayer.Playing ? "Pause" : "Play"), EditorStyles.miniButtonMid, GUILayout.Width(30), GUILayout.Height(20)))
                    {
                        if (EventPlayer.Playing) EventTools.Pause(); else EventTools.Play();
                        SceneView.RepaintAll();
                    }
                    if (GUILayout.Button(Icon("Animation.NextKey", "A step on: a fiftieth of the event"), EditorStyles.miniButtonMid, GUILayout.Width(26), GUILayout.Height(20))) { EventPlayer.Step(0.02); SceneView.RepaintAll(); }
                    using (new EditorGUI.DisabledScope(EventPlayer.Events.Count < 2))
                        if (GUILayout.Button(Icon("Animation.LastKey", "The event after (from the last, the first)"), EditorStyles.miniButtonRight, GUILayout.Width(26), GUILayout.Height(20)) && EventPlayer.Next()) Shown();
                    // The clock, even along the slider at the pace set; the reading in ns.
                    EditorGUI.BeginChangeCheck();
                    float progress = GUILayout.HorizontalSlider((float)EventPlayer.Progress, 0f, 1f, GUILayout.MinWidth(40), GUILayout.ExpandWidth(true));
                    if (EditorGUI.EndChangeCheck())
                    {
                        EventPlayer.Pause();
                        EventPlayer.SeekProgress(progress);
                        SceneView.RepaintAll();
                    }
                    double clock = EventQueue.Clock, span = playable ? current.TimeMax - current.TimeMin : 0;
                    // in the unit the event's length is best read in, and as wide as that length written twice
                    double unit = span >= 1e9 ? 1e9 : span >= 1e6 ? 1e6 : span >= 1e3 ? 1e3 : 1;
                    string unitName = unit == 1e9 ? "s" : unit == 1e6 ? "ms" : unit == 1e3 ? "µs" : "ns";
                    string digits = span / unit >= 100 ? "F1" : "F2";
                    string whole = (span / unit).ToString(digits);
                    // in a narrow window the clock alone, the event's length in the tooltip: the slider keeps some room
                    bool both = PanelStyle.LineWidth >= 320f;
                    string longest = both ? $"{whole} / {whole} {unitName}" : $"{whole} {unitName}";
                    float reading = playable ? RightLabel.CalcSize(new GUIContent(longest)).x + 4f : 0f;
                    string now = ((clock - current.TimeMin) / unit).ToString(digits);
                    GUILayout.Label(new GUIContent(playable ? (both ? $"{now} / {whole} {unitName}" : $"{now} {unitName}") : "", $"The clock, of the event's length: {whole} {unitName} ({span:N1} ns)."), RightLabel, GUILayout.Width(reading));
                }
            }
            if (EventPlayer.Playing) EditorWindow.focusedWindow?.Repaint();
        }

        // An event in a line: its source and number, and what it is made of.
        private static string Describe(Physics.Event one)
        {
            var counts = new SortedDictionary<int, int>();
            for (int i = 0; i < one.Particles.Count; i++)
            {
                counts.TryGetValue(one.Particles.Pdg[i], out int n);
                counts[one.Particles.Pdg[i]] = n + 1;
            }
            var parts = new List<string>();
            foreach (KeyValuePair<int, int> kind in counts)
            {
                if (parts.Count == 4)
                {
                    parts.Add("…");
                    break;
                }
                parts.Add((kind.Value > 1 ? kind.Value + " " : "") + NameOf(kind.Key));
            }
            return EventPlayer.Describe(one) + (parts.Count > 0 ? "  (" + string.Join(", ", parts) + ")" : "")
                   + (one.HasBackground ? $"\n{one.BackgroundParticles:N0} of its particles are background, merged from other sources." : "");
        }

        private static string askedWhatItHolds;
    }
}
