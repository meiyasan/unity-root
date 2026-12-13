using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What is in the event shown, as a table: its particles, each with the quantities one asks
    /// about first, and its hits by collection. A click on a particle picks it out in the scene —
    /// its track heavier, its hits larger, the rest fainter — and lists everything known about it;
    /// a click on a column's heading sorts by it.
    ///
    /// The ROOT Viewer's Particles &amp; hits section shows these tables (<see cref="DrawContent"/>):
    /// the particles' everyday columns, and every column once the section is expanded. Events are
    /// read and fired at the Viewer's top, and filtered in its Filter section. A particle the filter,
    /// the legend or the Background row leaves out of the scene is listed greyed, or not listed with
    /// Drawn only. (A <see cref="HostedPage"/>, not a window, whatever its name says.)
    /// </summary>
    public sealed class EventBrowserWindow : HostedPage
    {
        // Words capitalised, symbols as physics writes them.
        private static readonly string[] Columns = { "#", "Particle", "PDG", "q", "p", "pT", "eta", "phi", "t", "Hits" };
        private static readonly float[] Widths = { 28, 82, 52, 26, 56, 56, 52, 52, 50, 36 };
        // What each column holds, for its heading's tooltip; a click on the heading sorts by it.
        private static readonly string[] ColumnTips =
        {
            "Its number in the event.",
            "Its name, from its PDG code (which it sorts by); the square is the colour its path is drawn in.",
            "Its PDG code.",
            "Its charge, in units of the proton's.",
            "Its momentum where it was made, GeV/c.",
            "Its momentum across the beam, GeV/c.",
            "Its pseudorapidity: 0 is across the beam, and the further from 0, the nearer the beam it goes.",
            "Its angle round the beam, rad.",
            "When it was made, ns.",
            "How many hits it left.",
        };
        private const string SortTip = "\n\nClick: sort by it. Click again: the other way round.";

        // The columns drawn, by their place in Columns: every one, or the everyday few, which a window docked
        // beside the scene has room for (the Viewer's Particles & hits until it is expanded).
        private static readonly int[] EveryColumn = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 };
        private static readonly int[] EverydayColumns = { 0, 1, 4, 5, 6 };

        // Drawn only: the particles the scene leaves out are not listed, instead of listed greyed. Kept for the
        // editor's session (a script reload keeps it); off when the editor starts.
        private const string DrawnOnlyKey = "RootView.Particles.DrawnOnly";
        private static bool DrawnOnly
        {
            get => SessionState.GetBool(DrawnOnlyKey, false);
            set => SessionState.SetBool(DrawnOnlyKey, value);
        }

        // The height of the Drawn only row above the particle table: the list leaves it room in the height it is given.
        private const float DrawnOnlyRowHeight = 22f;

        // The hits' columns: the collection's colour, its name, then the numbers.
        private static readonly string[] HitColumns = { "", "Collection", "Hits", "From (ns)", "To (ns)", "Energy (GeV)" };
        private static readonly float[] HitWidths = { 14, 136, 48, 64, 64, 80 };
        // with background merged into the event: how many hits of each collection are of it
        private static readonly string[] HitColumnsBackground = { "", "Collection", "Hits", "From (ns)", "To (ns)", "Energy (GeV)", "Background" };
        private static readonly float[] HitWidthsBackground = { 14, 136, 48, 64, 64, 80, 80 };

        private static float Sum(float[] widths)
        {
            float total = 0f;
            foreach (float width in widths) total += width;
            return total;
        }

        // The width of a list's vertical scrollbar: kept beside the titles over a list that has one, so
        // that titles and columns end together.
        private static float BarWidth => GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.horizontal;

        /// <summary>
        /// Opens the titles' line over a list that scrolls sideways: as wide as the list less its scrollbar,
        /// the titles cut at its edges and moved as far left as the rows are scrolled. Returns where the first
        /// column starts, inside the line; <see cref="GUI.EndGroup"/> closes it.
        /// </summary>
        private float BeginTitles(bool listHasBar)
        {
            float tall = EditorStyles.toolbar.fixedHeight;
            Rect line = GUILayoutUtility.GetRect(10f, tall, GUILayout.ExpandWidth(true));
            if (listHasBar) line.width = Mathf.Max(10f, line.width - BarWidth);
            GUI.BeginGroup(line);
            if (UnityEngine.Event.current.type == EventType.Repaint) EditorStyles.toolbar.Draw(new Rect(0f, 0f, line.width, tall), false, false, false, false);
            return -scroll.x;
        }

        private Vector2 scroll, detailScroll;
        [SerializeField] private int sortBy;
        [SerializeField] private bool descending;
        private long builtFor = -1;
        private Physics.Event builtOf; // the event the order and the hit counts are of
        private int[] order = Array.Empty<int>(), hitCount = Array.Empty<int>();
        private int sortedBy = -1;
        private bool sortedDescending;

        // What the filter and the legend leave out of the event laid out, worked out at each layout pass and kept
        // for the passes that follow it (the particles of a large event are walked once, not at every pass): how
        // many the filter shows, how many are left out, and, with Drawn only, the rows listed, in the table's order.
        private Physics.Event countedIn;
        private int byFilter, leftOut;
        private bool listedDrawnOnly;
        private readonly List<int> drawnRows = new List<int>();

        /// <summary>The ROOT Viewer, on its Particles &amp; hits section: the tables are a part of it.</summary>
        public static void ShowWindow() => RootWindow.OpenTable(false);

        private static string NameOf(int code)
        {
            ParticleInfo info = EventTools.Particle(code);
            return info != null ? info.Name : code.ToString();
        }

        // What a layout pass drew with, kept for the passes that follow it until the next one: the
        // event, the rows in view, the particle picked. IMGUI lays a window out, then draws it, and
        // the two must make the same controls; an event replaced by the player, a scroll, or a click
        // that opens the details between them made Unity abort the window ("Invalid GUILayout state").
        private Physics.Event laidOut;
        private int rowsFirst, rowsLast, laidOutPick = -1;

        public enum Table { Particles, Hits }

        /// <summary>One of the tables of the event shown, with every column, its list as tall as the window.</summary>
        public void DrawContent(Table table) => DrawContent(table, 0f);

        // The list's own height inside a window that scrolls as a whole (the ROOT Viewer); 0: all the window has.
        private float listHeight;

        /// <summary>
        /// A table with a list <paramref name="height"/> points tall (0: as tall as the window); with
        /// <paramref name="everyColumn"/> false, the everyday columns alone (the Viewer's Particles &amp; hits
        /// before its Expand).
        /// </summary>
        public void DrawContent(Table table, float height, bool everyColumn = true)
        {
            listHeight = height;
            if (UnityEngine.Event.current.type == EventType.Layout || laidOut == null)
            {
                laidOut = EventQueue.Current;
                laidOutPick = EventSelection.Particle;
            }
            Physics.Event current = laidOut;
            if (current.IsEmpty)
            {
                PanelStyle.Note("No event shown: click one in Events, or Read or Fire at the top.", "The events kept are listed in " + Where.ViewerEvents + "; more come with " + Where.ReadOrFire + ".");
                return;
            }
            if (table == Table.Particles) Particles(current, everyColumn ? EveryColumn : EverydayColumns);
            else Hits(current);
        }

        private double Value(Physics.Event e, int column, int i)
        {
            ParticleTable p = e.Particles;
            switch (column)
            {
                case 0: return i;
                case 1: return p.Pdg[i];
                case 2: return p.Pdg[i];
                case 3: return p.Charge[i];
                case 4: return p.Momentum[i].Magnitude;
                case 5: return p.Momentum[i].Perp;
                case 6: return p.Momentum[i].Eta;
                case 7: return p.Momentum[i].Phi;
                case 8: return p.Time[i];
                default: return i < hitCount.Length ? hitCount[i] : 0;
            }
        }

        // The particle table, in the columns given (their places in Columns).
        private void Particles(Physics.Event current, int[] columns)
        {
            ParticleTable particles = current.Particles;
            // built again for another event: the version alone missed one shown half way through a pass, with as many particles
            if (builtFor != EventQueue.Version || !ReferenceEquals(builtOf, current) || order.Length != particles.Count)
            {
                builtFor = EventQueue.Version;
                builtOf = current;
                order = new int[particles.Count];
                for (int i = 0; i < order.Length; i++) order[i] = i;
                hitCount = new int[particles.Count];
                for (int h = 0; h < current.Hits.Count; h++)
                {
                    int owner = current.Hits.Particle[h];
                    if (owner >= 0 && owner < hitCount.Length) hitCount[owner]++;
                }
                sortedBy = -1;
            }
            // sorted by a column drawn: one kept behind Expand gives way to "#" until it is drawn again
            int by = Array.IndexOf(columns, sortBy) >= 0 ? sortBy : 0;
            bool down = by == sortBy && descending;
            if (sortedBy != by || sortedDescending != down)
            {
                Physics.Event e = current;
                int column = by;
                bool reversed = down;
                Array.Sort(order, (a, b) =>
                {
                    int compared = Value(e, column, a).CompareTo(Value(e, column, b));
                    if (compared == 0) compared = a.CompareTo(b);
                    return reversed ? -compared : compared;
                });
                sortedBy = by;
                sortedDescending = down;
            }

            EventFilter filter = EventFilter.Current;
            // as the scene asks (TrackLayer): what the filter leaves out of this event, the generator's simulated primaries
            // included while the simulation takes over from them (EventFilter.TakesOverIn)
            bool filtering = !filter.IsOpenFor(current);
            // the stages told apart: the missed particles the legend can leave out, and the colours of the marks below
            // (the background is left out by its switch either way)
            RecoQuality quality = StageColours.On ? RecoQuality.Of(current) : null;
            if (UnityEngine.Event.current.type == EventType.Layout || !ReferenceEquals(countedIn, current))
                CountLeftOut(current, filter, filtering, quality);
            // the rows listed: every particle, or with Drawn only those the scene draws
            IReadOnlyList<int> rows = listedDrawnOnly && leftOut > 0 ? (IReadOnlyList<int>)drawnRows : order;
            DrawnOnlyRow(particles.Count, filter.TakesOverIn(current));

            // The headings slide sideways with the rows (the list has its scrollbar always), a click on one sorts by it.
            float at = BeginTitles(true);
            foreach (int c in columns)
            {
                string heading = Columns[c] + (by == c ? (down ? " ▼" : " ▲") : "");
                bool pressed = GUI.Button(new Rect(at, 0f, Widths[c], EditorStyles.toolbar.fixedHeight), new GUIContent(heading, ColumnTips[c] + SortTip), EditorStyles.toolbarButton);
                at += Widths[c];
                if (!pressed) continue;
                // a second click on the column sorted by turns the order round; another column sorts from its lowest
                descending = by == c && !down;
                sortBy = c;
            }
            GUI.EndGroup();

            // the mark beside a particle's name: the colour its path is drawn in — the style's, a quantity's
            // through the palette, or its stage's where the stages are told apart
            ParticleStyleTable look = TrackLayer.StyleOverride ?? ParticleStyleTable.Current;
            look.ColourRange(current, out Quantity colourBy, out double colourLow, out double colourHigh);
            bool keySimulation = StageColours.KeySimulation(quality) && colourBy == null;
            // the rows as wide as their columns: a window narrower than the table scrolls sideways to the last
            float total = 0f;
            foreach (int c in columns) total += Widths[c];
            // Only the rows in view are drawn: an event of a hundred thousand particles is still a list.
            const float rowHeight = 18f;
            // the room given, less the Drawn only row: the table keeps to it
            float tall = listHeight > 0 ? Mathf.Max(3f * rowHeight, listHeight - DrawnOnlyRowHeight) : 0f;
            scroll = tall > 0 ? EditorGUILayout.BeginScrollView(scroll, false, true, GUILayout.Height(tall)) : EditorGUILayout.BeginScrollView(scroll, false, true);
            if (UnityEngine.Event.current.type == EventType.Layout)
            {
                rowsFirst = Mathf.Max(0, (int)(scroll.y / rowHeight) - 2);
                rowsLast = Mathf.Min(rows.Count, rowsFirst + (int)((tall > 0 ? tall : 600f) / rowHeight) + 6);
            }
            int first = Mathf.Min(rowsFirst, rows.Count), last = Mathf.Min(rowsLast, rows.Count);
            GUILayout.Space(first * rowHeight);
            for (int r = first; r < last; r++)
            {
                int i = rows[r];
                bool background = StageColours.On && particles.IsBackground(i);
                // greyed when the filter leaves it out of the scene, or a colour of the legend that is off does
                // (listed with Drawn only, it is drawn)
                bool passes = ReferenceEquals(rows, drawnRows) || ((!filtering || filter.PassesParticle(current, i)) && !LegendLeavesOut(current, i, quality));
                bool picked = EventSelection.Particle == i;
                Rect line = EditorGUILayout.GetControlRect(false, rowHeight - 2f, GUILayout.MinWidth(total));
                if (picked) EditorGUI.DrawRect(line, PanelStyle.SelectedRow);
                Color was = GUI.color;
                if (!passes) GUI.color = new Color(1f, 1f, 1f, 0.4f);
                float x = line.x;
                Vec3 momentum = particles.Momentum[i];
                string[] cells =
                {
                    i.ToString(), NameOf(particles.Pdg[i]), particles.Pdg[i].ToString(), particles.Charge[i].ToString("+0;-0;0"),
                    momentum.Magnitude.ToString("F3"), momentum.Perp.ToString("F3"), momentum.Eta.ToString("F2"), momentum.Phi.ToString("F2"),
                    particles.Time[i].ToString("F2"), hitCount[i].ToString(),
                };
                foreach (int c in columns)
                {
                    var cell = new Rect(x + 2, line.y, Widths[c] - 4, line.height);
                    if (c == 1)
                    {
                        Color colour = look.ColourOf(current, i, look.Resolve(current, i), colourBy, colourLow, colourHigh);
                        if (quality != null) colour = StageColours.Over(colour, particles.Stage[i], Reconstructed.Unknown, quality.HasSimulation && colourBy == null, quality.TracksLinked, background, keySimulation);
                        EditorGUI.DrawRect(new Rect(cell.x, cell.y + 4, 8, 8), new Color(colour.r, colour.g, colour.b, passes ? 1f : 0.4f));
                        cell.xMin += 12;
                    }
                    GUI.Label(cell, cells[c], c <= 1 ? EditorStyles.label : RightAligned);
                    x += Widths[c];
                }
                GUI.color = was;
                if (UnityEngine.Event.current.type == EventType.MouseDown && line.Contains(UnityEngine.Event.current.mousePosition))
                {
                    EventSelection.Particle = picked ? -1 : i;
                    SceneView.RepaintAll();
                    UnityEngine.Event.current.Use();
                    RootViewWindow.RepaintAll();
                    GUIUtility.ExitGUI(); // the details open at the next layout, not half way through this pass
                }
            }
            GUILayout.Space(Mathf.Max(0, rows.Count - last) * rowHeight);
            EditorGUILayout.EndScrollView();
            // a click in the list that no row took (below the last, beside them): the particle is let go
            Rect list = GUILayoutUtility.GetLastRect();
            if (UnityEngine.Event.current.type == EventType.MouseDown && list.Contains(UnityEngine.Event.current.mousePosition) && EventSelection.Particle >= 0)
            {
                EventSelection.Particle = -1;
                SceneView.RepaintAll();
                UnityEngine.Event.current.Use();
                RootViewWindow.RepaintAll();
            }

            PanelStyle.Note($"{particles.Count:N0} particles" + (current.HasBackground ? $" ({current.BackgroundParticles:N0} background)" : "") + (filtering ? $", {byFilter:N0} shown by the filter" : "") + $"; {current.Hits.Count:N0} hits; {current.TimeMin:F2} to {current.TimeMax:F2} ns.",
                "Units: GeV/c, rad, ns. " + (listedDrawnOnly ? "Drawn only: what the filter (" + Where.ViewerFilter + "), the legend or the Background row leaves out is not listed." : "Greyed: left out by the filter (" + Where.ViewerFilter + "), the legend or the Background row.")
                + (current.HasBackground ? " A square in the background's colour: merged into the event from another source, or made by the simulation of something the file does not hold." : ""));
            if (laidOutPick >= 0 && laidOutPick < particles.Count) Details(current, laidOutPick);
        }

        // Whether a colour of the legend that is off leaves a particle out of the scene, as its path is drawn
        // (TrackLayer): the background's (the legend's chip, the Background row), the stages told apart by colour or
        // not; or the missed particles', only where they are (quality not null).
        private static bool LegendLeavesOut(Physics.Event e, int i, RecoQuality quality) =>
            (!StageColours.ShowBackground && e.Particles.IsBackground(i)) || (quality != null && !StageColours.ShowMissed && quality.ParticleMissed(i));

        // Counts what the filter and the legend leave out of the event laid out, and keeps, with Drawn only, the
        // rows that stay, in the table's order. Nothing to walk when neither leaves anything out.
        private void CountLeftOut(Physics.Event current, EventFilter filter, bool filtering, RecoQuality quality)
        {
            countedIn = current;
            listedDrawnOnly = DrawnOnly;
            drawnRows.Clear();
            byFilter = current.Particles.Count;
            leftOut = 0;
            bool legendOff = (!StageColours.ShowBackground && current.HasBackground) || (quality != null && !StageColours.ShowMissed);
            if (!filtering && !legendOff) return;
            byFilter = 0;
            foreach (int i in order)
            {
                bool passes = !filtering || filter.PassesParticle(current, i);
                if (passes) byFilter++;
                if (passes && !LegendLeavesOut(current, i, quality))
                {
                    if (listedDrawnOnly) drawnRows.Add(i);
                }
                else leftOut++;
            }
        }

        // The switch above the particle table, and at its right how many particles it leaves out or greys.
        // onePath: the simulation takes over from the generator in this event (One path each), whose simulated primaries are
        // then left out as the generator's, and drawn as the simulation's.
        private void DrawnOnlyRow(int count, bool onePath)
        {
            bool on = DrawnOnly;
            string left = leftOut == 0
                ? "The filter (" + Where.ViewerFilter + "), the legend and the Background row leave none of this event's particles out."
                : $"{leftOut:N0} of {count:N0} particles are left out by the filter (" + Where.ViewerFilter + "), the legend or the Background row: " + (listedDrawnOnly ? "not listed." : "listed greyed.")
                  + (onePath ? " With One path each (" + Where.ViewerFilter + ", Particles, behind Expand), the generator's particles that were simulated are among them: drawn as the simulation transported them." : string.Empty);
            using (new EditorGUILayout.HorizontalScope())
            {
                var content = new GUIContent("Drawn only", "List only the particles drawn in the scene: those the filter (" + Where.ViewerFilter + "), the legend or the Background row leaves out are not listed. Off: they are listed greyed.");
                if (PanelStyle.Switch(on, content, GUILayout.Width(EditorStyles.miniButton.CalcSize(content).x + 8f)))
                {
                    DrawnOnly = !on;
                    RootViewWindow.RepaintAll();
                    GUIUtility.ExitGUI(); // the list is laid out again with its new rows, not half way through this pass
                }
                PanelStyle.InlineNote(new GUIContent(leftOut == 0 ? "none left out" : $"{leftOut:N0} " + (listedDrawnOnly ? "not listed" : "greyed"), left), GUILayout.MinWidth(0));
            }
        }

        private static GUIStyle rightAligned;
        private static GUIStyle RightAligned => rightAligned ?? (rightAligned = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight });

        // Everything the contract's quantities say about one particle, and where it left hits.
        private void Details(Physics.Event current, int index)
        {
            ParticleTable p = current.Particles;
            ParticleInfo info = EventTools.Particle(p.Pdg[index]);
            PanelStyle.Header($"Particle {index}: {NameOf(p.Pdg[index])}" + (info != null && !string.IsNullOrEmpty(info.Class) ? $"  ({info.Class})" : ""), "The particle picked in the list or in the scene; a click on it again lets it go.");
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll, GUILayout.Height(150));
            string stage = $"{p.Stage[index]}, {p.Status[index]}; collection {current.CollectionName(ItemKind.Particle, index)}" + (p.Parent[index] >= 0 ? $"; parent {p.Parent[index]}" : "");
            if (p.Source[index] > 0) stage += p.Source[index] == Truth.NoCollision ? "; of no collision the file names (its ancestry cut off)" : $"; background (source {p.Source[index]})";
            PanelStyle.ValueRow("Stage, status", stage);
            var values = new List<string>();
            foreach (Quantity quantity in Quantities.For(ItemKind.Particle))
                values.Add($"{quantity.Name} = {quantity.Evaluate(current, index):G5}" + (quantity.Unit.Length > 0 ? " " + quantity.Unit : ""));
            PanelStyle.Note(string.Join("    ", values));
            if (p.HasEndpoint[index])
            {
                Vec3 end = p.Endpoint[index];
                PanelStyle.ValueRow("Followed to", $"({end.X:F1}, {end.Y:F1}, {end.Z:F1}) cm");
            }
            var crossed = new List<string>();
            for (int h = 0; h < current.Hits.Count && crossed.Count < 40; h++)
                if (current.Hits.Particle[h] == index)
                    crossed.Add($"{current.CollectionName(ItemKind.Hit, h)} at {current.Hits.Time[h]:F2} ns (r {current.Hits.Position[h].Perp:F1}, z {current.Hits.Position[h].Z:F1} cm)");
            if (crossed.Count > 0) PanelStyle.Note("Hits: " + string.Join(";  ", crossed));
            EditorGUILayout.EndScrollView();
        }

        // The hits, by collection: how many, when, how much energy.
        private void Hits(Physics.Event current)
        {
            HitTable hits = current.Hits;
            if (hits.Count == 0)
            {
                // why, by where the event came from; and, where something can be done about it, the way there.
                // A fired event Geant4 simulated is named for it too ("Particle gun + Geant4 11.4.3 FTFP_BERT").
                bool gun = false;
                if (!FireRun.OfTheGun(current)) PanelStyle.Callout("This event of the file holds no hits.");
                else if ((current.Header.Source ?? string.Empty).IndexOf(" + Geant4", StringComparison.Ordinal) >= 0) PanelStyle.Callout("Geant4 left no hits in this event.");
                else if (EventsWindow.GunSimulatedBy == EventsWindow.SimulatedBy.ScoringSurfaces)
                    gun = PanelStyle.Callout("No particle crossed a scoring surface that is on.", "Gun…", "The scoring surfaces: " + Where.ViewerGun + ".");
                else gun = PanelStyle.Callout("Fired with nothing to simulate it: no hits. Choose Geant4 or Scoring surfaces under Simulated by.", "Gun…", "What simulates what the gun fires: " + Where.ViewerGun + ".");
                // opened once this pass is over: the section may be further down the window being drawn
                if (gun) EditorApplication.delayCall += () => RootWindow.Open(RootWindow.Section.Gun);
                return;
            }
            var count = new int[current.Collections.Count];
            var energy = new double[count.Length];
            var earliest = new double[count.Length];
            var latest = new double[count.Length];
            bool merged = current.HasBackground;
            var background = new int[count.Length];
            RecoQuality quality = merged ? RecoQuality.Of(current) : null;
            string[] columns = merged ? HitColumnsBackground : HitColumns;
            float[] widths = merged ? HitWidthsBackground : HitWidths;
            for (int c = 0; c < count.Length; c++)
            {
                earliest[c] = double.PositiveInfinity;
                latest[c] = double.NegativeInfinity;
            }
            for (int h = 0; h < hits.Count; h++)
            {
                int c = hits.Collection[h];
                count[c]++;
                energy[c] += hits.Energy[h];
                earliest[c] = Math.Min(earliest[c], hits.Time[h]);
                latest[c] = Math.Max(latest[c], hits.Time[h]);
                // of the background: a simulated hit of its particles, or a reconstructed one that stands only for it
                if (merged && (current.Particles.IsBackground(hits.Particle[h]) || quality.OfHit(h) == Reconstructed.Background)) background[c]++;
            }
            // As many lines as collections, up to the room given: a short list leaves no gap under it.
            const float rowHeight = 18f;
            int lines = 0;
            for (int c = 0; c < count.Length; c++) if (count[c] > 0) lines++;
            float total = Sum(widths);
            bool across = total > PanelStyle.LineWidth;
            float tall = lines * rowHeight + 4f + (across ? BarWidth : 0f);
            float height = listHeight > 0 ? Mathf.Min(listHeight, tall) : 0f;
            bool down = height > 0 && tall > height;

            // the titles over the columns, the numbers' set right, sliding sideways with the rows
            float at = BeginTitles(down);
            for (int k = 0; k < columns.Length; k++)
            {
                GUI.Label(new Rect(at + 2f, 0f, widths[k] - 4f, EditorStyles.toolbar.fixedHeight), columns[k], k <= 1 ? PanelStyle.ColumnTitle : PanelStyle.ColumnTitleRight);
                at += widths[k];
            }
            GUI.EndGroup();
            scroll = height > 0 ? EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(height)) : EditorGUILayout.BeginScrollView(scroll);
            for (int c = 0; c < count.Length; c++)
            {
                if (count[c] == 0) continue;
                Rect line = GUILayoutUtility.GetRect(total, rowHeight, GUILayout.ExpandWidth(true));
                float x = line.x;
                if (UnityEngine.Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(new Rect(x + 2f, line.y + 4f, 10f, 10f), HitLayer.CollectionColour(c, count.Length));
                x += widths[0];
                string[] cells = merged
                    ? new[] { current.Collections[c], count[c].ToString(), earliest[c].ToString("F3"), latest[c].ToString("F3"), energy[c].ToString("G4"), background[c].ToString() }
                    : new[] { current.Collections[c], count[c].ToString(), earliest[c].ToString("F3"), latest[c].ToString("F3"), energy[c].ToString("G4") };
                for (int k = 0; k < cells.Length; k++)
                {
                    float width = widths[k + 1];
                    var cell = new Rect(x + 2f, line.y, width - 4f, line.height);
                    if (k == 0) GUI.Label(cell, new GUIContent(cells[k], cells[k]), PanelStyle.Clipped);
                    else GUI.Label(cell, cells[k], RightAligned);
                    x += width;
                }
            }
            EditorGUILayout.EndScrollView();
            int inBackground = 0;
            foreach (int b in background) inBackground += b;
            PanelStyle.Note($"{hits.Count} hits in all" + (merged ? $", {inBackground:N0} of them background." : "."),
                "The swatch is a collection's colour when hits are coloured by collection." + (merged ? " Background: simulated hits of what was merged into the event from other sources, and reconstructed hits that stand only for it." : ""));
        }
    }
}
