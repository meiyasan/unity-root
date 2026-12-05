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
    /// The Event Display's Event tab shows these tables (<see cref="DrawContent"/>); events are
    /// read and fired elsewhere, and filtered on the Event Display's Filter tab. A particle the
    /// filter leaves out is listed greyed.
    /// </summary>
    public sealed class EventBrowserWindow : EditorWindow
    {
        // Words capitalised, symbols as physics writes them.
        private static readonly string[] Columns = { "#", "Particle", "PDG", "q", "p", "pT", "eta", "phi", "t", "Hits" };
        private static readonly float[] Widths = { 28, 82, 52, 26, 56, 56, 52, 52, 50, 36 };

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
        [SerializeField] private int tab;
        private long builtFor = -1;
        private int[] order = Array.Empty<int>(), hitCount = Array.Empty<int>();
        private int sortedBy = -1;
        private bool sortedDescending;

        /// <summary>The Event Display, on its Event tab: the browser is a part of it.</summary>
        public static void ShowWindow() => EventsWindow.ShowWindow(EventsWindow.ParticlesTab);

        private void OnInspectorUpdate() => Repaint();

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

        private static readonly GUIContent[] TableNames = { new GUIContent("Particles", "The particles of the event shown."), new GUIContent("Hits", "The hits of the event shown, by collection.") };

        // On its own (an instance left from before it joined the Event Display): the same two tables.
        private void OnGUI()
        {
            tab = PanelStyle.Segmented(Mathf.Clamp(tab, 0, 1), TableNames);
            DrawContent(tab == 0 ? Table.Particles : Table.Hits);
        }

        public enum Table { Particles, Hits }

        /// <summary>One of the tables of the event shown; the Event Display draws them on its Event tab.</summary>
        public void DrawContent(Table table) => DrawContent(table, 0f);

        // The list's own height inside a window that scrolls as a whole (the ROOT window); 0: all the window has.
        private float listHeight;

        /// <summary>A table with a list <paramref name="height"/> points tall (0: as tall as the window).</summary>
        public void DrawContent(Table table, float height)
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
                PanelStyle.Note("No event is shown: read an event file, or fire the particle gun.", "Read a file in " + Where.ViewerEvents + "; fire the gun from " + Where.Geant4Gun + ". The event comes here.");
                return;
            }
            if (table == Table.Particles) Particles(current);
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

        private void Particles(Physics.Event current)
        {
            ParticleTable particles = current.Particles;
            if (builtFor != EventQueue.Version || order.Length != particles.Count)
            {
                builtFor = EventQueue.Version;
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
            if (sortedBy != sortBy || sortedDescending != descending)
            {
                Physics.Event e = current;
                int column = sortBy;
                bool down = descending;
                Array.Sort(order, (a, b) =>
                {
                    int compared = Value(e, column, a).CompareTo(Value(e, column, b));
                    if (compared == 0) compared = a.CompareTo(b);
                    return down ? -compared : compared;
                });
                sortedBy = sortBy;
                sortedDescending = descending;
            }

            // The headings slide sideways with the rows (the list has its scrollbar always), a click on one sorts by it.
            float at = BeginTitles(true);
            for (int c = 0; c < Columns.Length; c++)
            {
                string heading = Columns[c] + (sortBy == c ? (descending ? " ▼" : " ▲") : "");
                bool pressed = GUI.Button(new Rect(at, 0f, Widths[c], EditorStyles.toolbar.fixedHeight), heading, EditorStyles.toolbarButton);
                at += Widths[c];
                if (!pressed) continue;
                if (sortBy == c) descending = !descending;
                else
                {
                    sortBy = c;
                    descending = false;
                }
            }
            GUI.EndGroup();

            EventFilter filter = EventFilter.Current;
            bool filtering = !filter.IsOpen;
            ParticleStyleTable look = ParticleStyleTable.Current;
            // the rows as wide as their columns: a window narrower than the table scrolls sideways to the last
            float total = Sum(Widths);
            scroll = listHeight > 0 ? EditorGUILayout.BeginScrollView(scroll, false, true, GUILayout.Height(listHeight)) : EditorGUILayout.BeginScrollView(scroll, false, true);
            // Only the rows in view are drawn: an event of a hundred thousand particles is still a list.
            const float rowHeight = 18f;
            if (UnityEngine.Event.current.type == EventType.Layout)
            {
                rowsFirst = Mathf.Max(0, (int)(scroll.y / rowHeight) - 2);
                rowsLast = Mathf.Min(order.Length, rowsFirst + (int)((listHeight > 0 ? listHeight : position.height) / rowHeight) + 6);
            }
            int first = Mathf.Min(rowsFirst, order.Length), last = Mathf.Min(rowsLast, order.Length);
            GUILayout.Space(first * rowHeight);
            for (int r = first; r < last; r++)
            {
                int i = order[r];
                bool background = StageColours.On && particles.IsBackground(i);
                // greyed when the filter leaves it out, or when the legend's background colour is off
                bool passes = (!filtering || filter.PassesParticle(current, i)) && !(background && !StageColours.ShowBackground);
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
                for (int c = 0; c < cells.Length; c++)
                {
                    var cell = new Rect(x + 2, line.y, Widths[c] - 4, line.height);
                    if (c == 1)
                    {
                        // The colour its track is drawn in (background: the background's own).
                        Color colour = background ? StageColours.Background : look.Resolve(current, i).Colour;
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
            GUILayout.Space(Mathf.Max(0, order.Length - last) * rowHeight);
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

            int shown = filtering ? filter.CountPassing(current) : particles.Count;
            PanelStyle.Note($"{particles.Count} particles" + (current.HasBackground ? $" ({current.BackgroundParticles:N0} background)" : "") + (filtering ? $", {shown} shown by the filter" : "") + $"; {current.Hits.Count} hits; {current.TimeMin:F2} to {current.TimeMax:F2} ns.",
                "Units: GeV/c, rad, ns. Greyed: left out by the filter (" + Where.EventDisplayFilter + ") or the legend." + (current.HasBackground ? " A square in the background's colour: merged into the event from another source." : ""));
            if (laidOutPick >= 0 && laidOutPick < particles.Count) Details(current, laidOutPick);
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
            if (p.Source[index] > 0) stage += $"; background (source {p.Source[index]})";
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
                // the one thing to do next: the gun's hits come from scoring surfaces, set in their own section
                if (PanelStyle.Callout("This event has no hits. The particle gun leaves hits only on scoring surfaces.", "Scoring…",
                        "Add scoring surfaces in " + Where.Geant4Scoring + " (or press Example there for a tracker to try), then Fire again."))
                    Geant4Window.Open(Geant4Window.Tab.Scoring);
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
