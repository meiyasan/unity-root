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
        // How hits are drawn.
        private static void HitsSection(Physics.Event current)
        {
            if (current.Hits.Count == 0) return;
            HitLayer hits = EventTools.HitsOnDetector();
            if (hits == null) return;
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Hits: colour by, size", "A mark at each hit, appearing when the clock reaches its time: what colours it, and how large it is on screen (pixels)."));
                var by = (HitColour)EditorGUILayout.EnumPopup(hits.ColourBy, GUILayout.Width(84));
                float size = EditorGUILayout.Slider(hits.Size, 2f, 24f);
                GUILayout.Label("px", GUILayout.Width(16));
                if (by != hits.ColourBy) hits.ColourBy = by;
                if (!Mathf.Approximately(size, hits.Size)) hits.Size = size;
            }
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
            PanelStyle.Note($"{hits.Reached} of {hits.Hits} hits reached by the clock" + (hits.Filtered > 0 ? $"; {hits.Filtered} filtered out" : "") +
                            (hits.InNoPart > 0 ? $"; {hits.InNoPart} in no part of the detector " + (EventDrawing.OutsideDetector ? "(grey)" : "(not drawn)") : "") + $"; {current.Collections.Count} collections");
        }


        // The events kept and which of them is shown. Playing — the clock, speed, loop, in turn, end,
        // tail — is the player bar's, along the bottom of the Scene view; it is not repeated here.
        // Playing the event shown — step, play, the clock, loop, end — its speed and attract mode: at the
        // top of the window, outside what scrolls, so they stay in sight on every tab.
        internal static void PlayControls(Physics.Event current)
        {
            if (EventPlayer.Events.Count == 0) { PanelStyle.Note("No event yet: Fire makes one, or read an event file under Physics > Source."); return; }
            EditorGUILayout.Space(3);
            // the event shown — which of how many, where it came from, what it holds — and whether it plays
            if (EventPlayer.Index >= 0 && current != null && !current.IsEmpty)
                using (new EditorGUILayout.HorizontalScope())
                {
                    string holds = $"{current.Particles.Count:N0} particles, {current.Hits.Count:N0} hits" + (current.Tracks.Count > 0 ? $", {current.Tracks.Count:N0} tracks" : "");
                    GUILayout.Label(new GUIContent($"{EventPlayer.Index + 1} / {EventPlayer.Events.Count}", (EventPlayer.Playing ? "Playing" : "Shown") + $": event {EventPlayer.Index + 1} of the {EventPlayer.Events.Count} kept."), EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
                    GUILayout.Label(new GUIContent(EventName(current), holds + "\n\n" + Describe(current)),
                        new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip }, GUILayout.MinWidth(0));
                }
            PlayRow(current);
            PlaybackRow(current);
        }

        // The events kept, where what was fired or read lands; a click shows one.
        // Forget all is in its title's line; a click picks one and shows it, Ctrl or Cmd adds or takes
        // one, Shift a run, and the × of a picked row forgets all those picked.
        internal void EventList(bool titled = false)
        {
            IReadOnlyList<Physics.Event> kept = EventPlayer.Events;
            bool forgetAll = false;
            void ForgetAll()
            {
                using (new EditorGUI.DisabledScope(kept.Count == 0))
                    forgetAll = GUILayout.Button(new GUIContent("Forget all", "Forget every event kept."), EditorStyles.miniButton, GUILayout.ExpandWidth(false));
            }
            if (titled) PanelStyle.Header("Events", "The events kept: what was fired or read lands here. A click shows one; Ctrl/Cmd and Shift pick out several, and the × of one of them forgets them all.", ForgetAll);
            else
            {
                EditorGUILayout.Space(6);
                // Fire here too (the Player's own list): new events as Generation's settings have them
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(FireRun.Running || Geant4Tools.Running || PodioTools.Reading || !CanFire))
                        if (GUILayout.Button(FireContent("New events, as " + Where.PhysicsSource + " has them set: generated, then simulated in the geometry and field shown."), GUILayout.Width(90)))
                        {
                            FireNow();
                            Shown();
                        }
                    replaceOnFire = GUILayout.Toggle(replaceOnFire, new GUIContent("Replace", "On: the events a Fire makes take the place of those kept. Off: they are added after them."), GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    ForgetAll();
                }
            }
            if (forgetAll)
            {
                EventPlayer.Clear();
                picked.Clear();
                Shown();
            }
            picked.RemoveWhere(one => !Contains(kept, one));
            if (kept.Count > 0) EventTable(kept);
            else if (titled) PanelStyle.Note("None yet.");
            // How the event is drawn: the top of the Detectors window (StagesAndShow, DrawingMore)
        }

        /// <summary>The event's stages and what of it is shown, as rows of switches: the Detectors window's top.</summary>
        public static void StagesAndShow()
        {
            Physics.Event current = EventQueue.Current;
            StagesRow(current);
            ShowRow(current, EventTools.LayerOnDetector());
        }

        /// <summary>What is set once and seldom (the Detectors window's More): tail, tracks behind parts, hits, and the account of every hit.</summary>
        public static void DrawingMore() => MoreDrawing(EventQueue.Current, EventTools.LayerOnDetector());

        // The slow-down: one number, how many milliseconds of play one nanosecond of the event takes.
        private static void PlaybackRow(Physics.Event current)
        {
            using (new EditorGUI.DisabledScope(!(current.TimeMax > current.TimeMin)))
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Slow-down", "How many milliseconds of play one nanosecond of the event takes: a larger number plays slower. Type it, or step by ten with − and +. Every event plays in proportion to its own length."), GUILayout.ExpandWidth(false));
                GUILayout.Label("1 ns =", GUILayout.ExpandWidth(false));
                double ms = EditorGUILayout.DoubleField(EventPlayer.SecondsPerNanosecond * 1000.0, GUILayout.Width(48));
                if (Math.Abs(ms - EventPlayer.SecondsPerNanosecond * 1000.0) > 1e-9 && ms > 0) EventPlayer.SecondsPerNanosecond = ms / 1000.0;
                GUILayout.Label("ms", GUILayout.ExpandWidth(false));
                if (GUILayout.Button(new GUIContent("÷10", "A tenth of the slow-down: ten times faster"), EditorStyles.miniButtonLeft, GUILayout.Width(32))) { EventPlayer.SecondsPerNanosecond = EventPlayer.SecondsPerNanosecond / 10.0; GUI.FocusControl(null); }
                if (GUILayout.Button(new GUIContent("×10", "Ten times the slow-down: ten times slower"), EditorStyles.miniButtonRight, GUILayout.Width(32))) { EventPlayer.SecondsPerNanosecond = EventPlayer.SecondsPerNanosecond * 10.0; GUI.FocusControl(null); }
                GUILayout.Space(4);
                EventPlayer.SkipQuiet = GUILayout.Toggle(EventPlayer.SkipQuiet, new GUIContent(" Skip", "Skip quiet: stretches where nothing new appears are not waited through, and once 99 % of the event has appeared the rest is shown at once. While things happen, the pace is the one set here."), GUILayout.ExpandWidth(false));
                double whole = EventPlayer.DurationOf(current), played = EventPlayer.PlayedSecondsOf(current);
                PanelStyle.InlineNote(EventPlayer.SkipQuiet && played < 0.95 * whole ? $" {Seconds(played)} of {Seconds(whole)}" : $" {Seconds(whole)}", GUILayout.MinWidth(0));
            }
        }

        // A length of play in a few characters: 0.4 s, 12 s, 3 min, 2.5 h.
        private static string Seconds(double seconds) =>
            seconds < 10 ? $"{seconds:0.#} s" : seconds < 120 ? $"{seconds:0} s" : seconds < 7200 ? $"{seconds / 60:0} min" : $"{seconds / 3600:0.#} h";

        // What is set once and seldom: the tail, tracks seen through the detector, how hits are drawn,
        // and the account of every hit.
        private static void MoreDrawing(Physics.Event current, TrackLayer layer)
        {
            EditorGUI.indentLevel++;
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
            else EditorGUILayout.HelpBox("No detector is shown: open a geometry (" + Where.DetectorGeometry + ") to see tracks in it.", MessageType.Info);
            HitsSection(current);
            // where every hit of the event went: nothing is hidden without saying so
            HitLayer hits = EventTools.HitsOnDetector();
            if (hits != null && hits.Hits + hits.Filtered + hits.InNoPart + hits.InPassive > 0)
                PanelStyle.Note($"Hits: {current.Hits.Count:N0} in the event; {hits.Hits:N0} drawn" +
                    (hits.Filtered > 0 ? $"; {hits.Filtered:N0} left out by the filter" : "") +
                    (hits.InNoPart > 0 ? $"; {hits.InNoPart:N0} outside the detector " + (EventDrawing.OutsideDetector ? "(grey)" : "(not drawn)") : "") +
                    (hits.InPassive > 0 ? $"; {hits.InPassive:N0} in passive material " + (EventDrawing.PassiveMaterial ? "(drawn)" : "(not drawn)") : "") +
                    (layer != null && layer.Outside > 0 ? $". Tracks cut at the detector: {layer.Outside}" : ""));
            EditorGUI.indentLevel--;
        }

        private static void Shown()
        {
            SceneView.RepaintAll();
            GUIUtility.ExitGUI(); // the list this was drawn from has changed
        }

        // What of the event is drawn: tracks, hits, what lies outside the detector, hits in passive
        // material; the parts' labels; and which collections.
        private static void ShowRow(Physics.Event current, TrackLayer layer)
        {
            EventFilter filter = EventFilter.Current;
            HitLayer hits = EventTools.HitsOnDetector();
            var pills = new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Tracks", "The tracks, the incoming beams among them.", EventDrawing.ShowTracks, () => { EventDrawing.ShowTracks = !EventDrawing.ShowTracks; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Hits", "The hits. (Calorimeter towers, made of hits, are the outreach display's own switch.)", EventDrawing.ShowHits, () => { EventDrawing.ShowHits = !EventDrawing.ShowHits; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Part names", "The parts' names in the Scene view. Off: only the part picked out is named.", DetectorLabels.Enabled, () => { DetectorLabels.Enabled = !DetectorLabels.Enabled; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Outside detector", "What a simulation follows beyond the detector — escaping muons, neutrons, photons, through the world's air for tens of metres — and the energy it leaves there. Nothing measures it. Off: tracks end at the detector's box, hits in no part are left out; on: all of it, those hits grey.", EventDrawing.OutsideDetector, () => { EventDrawing.OutsideDetector = !EventDrawing.OutsideDetector; SceneView.RepaintAll(); }),
                PanelStyle.Pill.Switch("Passive material", "Hits in parts that hold no sensitive detector (magnets, beam pipe, supports). A simulation that scores every volume, as RootView's Geant4 run does, leaves most of the energy there; no detector measures it.", EventDrawing.PassiveMaterial, () => { EventDrawing.PassiveMaterial = !EventDrawing.PassiveMaterial; SceneView.RepaintAll(); }),
                PanelStyle.Pill.MenuButton(filter.HiddenCollections.Count == 0 ? "All collections" : $"{filter.HiddenCollections.Count} collections hidden", "Show or hide the event's collections — one detector's hits, one algorithm's tracks — grouped by the part of the detector they lie in.", () => CollectionMenu.Of(current, filter).ShowAsContext(), !current.IsEmpty),
            };
            PanelStyle.Pills(new GUIContent("Show", "What is drawn. Green is on."), pills);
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
                string holds = any ? $"{particles:N0} particles, {hits:N0} hits" + (tracks > 0 ? $", {tracks:N0} tracks" : "") : "nothing in this event";
                pills.Add(PanelStyle.Pill.Switch(stage.ToString(), holds, on, () =>
                {
                    if (mine == Stage.Generator) filter.Generator = !on;
                    else if (mine == Stage.Simulation) filter.Simulation = !on;
                    else filter.Reconstruction = !on;
                    EventFilter.NotifyChanged();
                    SceneView.RepaintAll();
                }, any));
            }
            PanelStyle.Pills(new GUIContent("Stages", "Generator: the initial interaction. Simulation: the transport through the detector (Geant4), which takes over from the generator. Reconstruction: what the algorithms concluded."), pills);
        }

        [SerializeField] private float listHeight; // 0: as many rows as fit, up to eight

        private const float RowHeight = 20f, HeaderHeight = 16f;
        private int listShownBefore = -2, listCountBefore = -1;
        // The events picked out in the list (to forget together), and where a Shift click's run begins.
        private readonly HashSet<Physics.Event> picked = new HashSet<Physics.Event>();
        private Physics.Event pickedFrom;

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
        private static GUIStyle cell, cellRight, cellIndex, badge;

        // The events kept as a table, newest at the bottom: number, where it came from, which stages it
        // holds, particles, hits, and × to forget it. A click shows one. Up to eight rows before it
        // scrolls (the grip beneath gives it more or less room); the one shown is kept in sight when
        // another is shown or more are added.
        private void EventTable(IReadOnlyList<Physics.Event> kept)
        {
            if (cell == null)
            {
                cell = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, padding = new RectOffset(2, 2, 0, 0) };
                cellRight = new GUIStyle(cell) { alignment = TextAnchor.MiddleRight };
                cellIndex = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip };
                badge = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0) };
            }
            // (narrower, with a shorter title, in a narrow window: the event's name keeps most of the room)
            bool narrow = EditorGUIUtility.currentViewWidth < 400f;
            float Index = narrow ? 20f : 30f, Particles = narrow ? 40f : 70f, HitsWidth = narrow ? 40f : 62f;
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
            GUI.Label(hIndex, "#", cellIndex);
            GUI.Label(hName, "Event", EditorStyles.miniLabel);
            GUI.Label(hStages, new GUIContent("Stages", "G generator, S simulation, R reconstruction: what the event holds."), EditorStyles.centeredGreyMiniLabel);
            GUI.Label(hParticles, new GUIContent(narrow ? "Part." : "Particles", "Particles"), new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight });
            GUI.Label(hHits, "Hits", new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight });

            float content = kept.Count * RowHeight;
            float height = listHeight > 0 ? listHeight : Mathf.Min(kept.Count, 8) * RowHeight + EditorStyles.helpBox.padding.vertical + 2f;
            // keep the one shown in sight when it changes or more come
            float view = height - EditorStyles.helpBox.padding.vertical - 2f;
            if (EventPlayer.Index != listShownBefore || kept.Count != listCountBefore)
            {
                if (EventPlayer.Index >= 0)
                {
                    float top = EventPlayer.Index * RowHeight;
                    if (top < listScroll.y) listScroll.y = top;
                    else if (top + RowHeight > listScroll.y + view) listScroll.y = top + RowHeight - view;
                }
                listShownBefore = EventPlayer.Index;
                listCountBefore = kept.Count;
            }
            listScroll = EditorGUILayout.BeginScrollView(listScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, EditorStyles.helpBox, GUILayout.Height(height));
            UnityEngine.Event e = UnityEngine.Event.current;
            Color selected = EditorGUIUtility.isProSkin ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.24f, 0.49f, 0.91f, 0.45f);
            Color stripe = EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.03f) : new Color(0f, 0f, 0f, 0.04f);
            Color hover = EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.07f) : new Color(0f, 0f, 0f, 0.07f);
            Color pickedColour = new Color(selected.r, selected.g, selected.b, 0.45f);
            int forget = -1, show = -1;
            for (int i = 0; i < kept.Count; i++)
            {
                Rect r = GUILayoutUtility.GetRect(10f, RowHeight, GUILayout.ExpandWidth(true));
                // rows out of sight are laid out but not drawn
                if (r.yMax < listScroll.y || r.y > listScroll.y + view) continue;
                Physics.Event one = kept[i];
                bool isShown = i == EventPlayer.Index;
                Columns(r, out Rect index, out Rect name, out Rect stages, out Rect particles, out Rect hits, out Rect cross);
                if (e.type == EventType.Repaint)
                {
                    if (isShown) EditorGUI.DrawRect(r, selected);
                    else if (picked.Contains(one)) EditorGUI.DrawRect(r, pickedColour);
                    else if (r.Contains(e.mousePosition)) EditorGUI.DrawRect(r, hover);
                    else if (i % 2 == 1) EditorGUI.DrawRect(r, stripe);
                }
                GUI.Label(index, (i + 1).ToString(), cellIndex);
                GUI.Label(name, new GUIContent(EventName(one), Describe(one)), isShown ? new GUIStyle(cell) { fontStyle = FontStyle.Bold } : cell);
                // a badge per stage: lit in the stage's colour when the event holds some of it
                float x = stages.x;
                foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                {
                    var b = new Rect(x, r.y + 3f, 16f, r.height - 6f);
                    x += 19f;
                    int n = one.Count(ItemKind.Particle, stage) + one.Count(ItemKind.Hit, stage) + one.Count(ItemKind.Track, stage);
                    string letter = stage == Stage.Generator ? "G" : stage == Stage.Simulation ? "S" : "R";
                    if (e.type == EventType.Repaint)
                    {
                        Color c = PlotCard.StageColour(stage);
                        EditorGUI.DrawRect(b, n > 0 ? c : new Color(c.r, c.g, c.b, 0.12f));
                    }
                    Color was = GUI.contentColor;
                    GUI.contentColor = n > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                    string holds = $"{stage}: " + (n > 0 ? $"{one.Count(ItemKind.Particle, stage):N0} particles, {one.Count(ItemKind.Hit, stage):N0} hits" : "none");
                    if (stage == Stage.Simulation)
                    {
                        // the one stage RootView runs itself: a click simulates the event (again) in the geometry and field shown
                        bool can = Geant4Tools.Primaries(one).Count > 0 && FireRun.SimulationUnavailable == null && !Geant4Tools.Running;
                        string tip = holds + "\n\n" + (can ? (n > 0 ? "Click: simulate it again in the geometry and field shown (Geant4); the new simulation takes this one's place." : "Click: simulate it in the geometry and field shown (Geant4).")
                            : Geant4Tools.Running ? "Geant4 is running." : Geant4Tools.Primaries(one).Count == 0 ? "No generator particles to simulate." : FireRun.SimulationUnavailable);
                        GUI.Label(b, new GUIContent(letter, tip), badge);
                        if (can) EditorGUIUtility.AddCursorRect(b, MouseCursor.Link);
                        if (can && e.type == EventType.MouseDown && e.button == 0 && b.Contains(e.mousePosition))
                        {
                            e.Use();
                            Geant4Tools.Simulate(new[] { one });
                        }
                    }
                    else GUI.Label(b, new GUIContent(letter, holds + (stage == Stage.Reconstruction ? "\n\nRead from event files: an experiment's own algorithms, not run here." : "")), badge);
                    GUI.contentColor = was;
                }
                GUI.Label(particles, one.Particles.Count.ToString("N0"), cellRight);
                GUI.Label(hits, one.Hits.Count.ToString("N0"), cellRight);
                if (GUI.Button(new Rect(cross.x + 2f, r.y + 2f, cross.width - 2f, r.height - 4f), new GUIContent("×", picked.Count > 1 && picked.Contains(one) ? $"Forget the {picked.Count} events picked." : "Forget this event."), EditorStyles.miniButton)) forget = i;
                else if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                {
                    if (e.shift && pickedFrom != null && IndexIn(kept, pickedFrom) >= 0)
                    {
                        // a run, from the one last clicked to this one
                        int from = IndexIn(kept, pickedFrom);
                        if (!(e.control || e.command)) picked.Clear();
                        for (int k = Mathf.Min(from, i); k <= Mathf.Max(from, i); k++) picked.Add(kept[k]);
                    }
                    else if (e.control || e.command)
                    {
                        // one more, or one fewer; the one shown counts as picked from the start
                        if (picked.Count == 0 && EventPlayer.Index >= 0 && EventPlayer.Index < kept.Count && EventPlayer.Index != i) picked.Add(kept[EventPlayer.Index]);
                        if (!picked.Remove(one)) picked.Add(one);
                        pickedFrom = one;
                    }
                    else
                    {
                        picked.Clear();
                        picked.Add(one);
                        pickedFrom = one;
                        show = i;
                    }
                    e.Use();
                    Repaint();
                }
            }
            EditorGUILayout.EndScrollView();
            listHeight = ListGrip(listHeight, height, this);
            if (forget >= 0)
            {
                if (picked.Count > 1 && picked.Contains(kept[forget])) EventPlayer.Remove(new HashSet<Physics.Event>(picked));
                else EventPlayer.Remove(forget);
                picked.Clear();
                Shown();
            }
            if (show >= 0 && show != EventPlayer.Index && EventPlayer.Show(show)) Shown();
            if (e.type == EventType.MouseMove) Repaint(); // the hover follows the pointer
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
        internal static float ListGrip(float height, float heightNow, EditorWindow window)
        {
            Rect grip = EditorGUILayout.GetControlRect(false, 7f);
            var handle = new Rect(grip.center.x - 18f, grip.y + 2f, 36f, 3f);
            EditorGUI.DrawRect(handle, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.3f) : new Color(0f, 0f, 0f, 0.3f));
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeVertical);
            int id = GUIUtility.GetControlID(FocusType.Passive);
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

        // Playing the event shown, as the player bar along the Scene view does it: step, play,
        // the clock, speed, loop, end. The same EventPlayer behind both.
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
                    float progress = GUILayout.HorizontalSlider((float)EventPlayer.Progress, 0f, 1f, GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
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
                    float reading = playable ? RightLabel.CalcSize(new GUIContent($"{whole} / {whole} {unitName}")).x + 4f : 0f;
                    GUILayout.Label(new GUIContent(playable ? $"{((clock - current.TimeMin) / unit).ToString(digits)} / {whole} {unitName}" : "", $"The clock, of the event's length ({span:N1} ns)."), RightLabel, GUILayout.Width(reading));
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!playable))
                {
                    // at the end: stop there, play it again, or the next event — one choice
                    GUILayout.Label(new GUIContent("At end", "What happens when the event has played to its end. (Attract mode plays the events at random whatever is set here.)"), GUILayout.ExpandWidth(false));
                    string[] tips = { "Stop at the end, the event whole.", "Play this event again and again.", "Go on to the next event; after the last, the first again." };
                    EventPlayer.EndAction now = EventPlayer.AtTheEnd;
                    Color was = GUI.backgroundColor;
                    for (int k = 0; k < 3; k++)
                    {
                        var choice = (EventPlayer.EndAction)k;
                        GUI.backgroundColor = choice == now ? new Color(0.55f, 0.75f, 1.25f) : was;
                        GUIStyle style = k == 0 ? EditorStyles.miniButtonLeft : k == 2 ? EditorStyles.miniButtonRight : EditorStyles.miniButtonMid;
                        if (GUILayout.Toggle(choice == now, new GUIContent(k == 2 ? "Next" : EventPlayer.EndActionNames[k], tips[k]), style, GUILayout.ExpandWidth(false)) && choice != now) EventPlayer.AtTheEnd = choice;
                    }
                    GUI.backgroundColor = was;
                    GUILayout.Space(4);
                    EventPlayer.KeepTime = GUILayout.Toggle(EventPlayer.KeepTime, new GUIContent(" Keep time", "Before, after or picking an event keeps the time into it."), GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    // lit while held: every event gone to is shown at its end, until Play, a step or a scrub
                    Color before = GUI.backgroundColor;
                    if (EventPlayer.AtEnd) GUI.backgroundColor = Lit;
                    if (GUILayout.Button(new GUIContent("To end", "Every event at its end, whole: every track drawn, every hit shown — this one and any you go to next, until Play, a step or the slider."), EditorStyles.miniButton, GUILayout.Width(50))) { EventPlayer.End(); SceneView.RepaintAll(); }
                    GUI.backgroundColor = before;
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
            return EventPlayer.Describe(one) + (parts.Count > 0 ? "  (" + string.Join(", ", parts) + ")" : "");
        }

        private long podioFirst;
        private int podioCount = 5;
        private static string askedWhatItHolds;
    }
}
