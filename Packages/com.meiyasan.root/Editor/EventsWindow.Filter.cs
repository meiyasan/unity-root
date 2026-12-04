using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // What of the event is left out: charges, kinds, ranges, a selection, collections, a time window.
    public sealed partial class EventsWindow
    {
        private static string NameOf(int code)
        {
            ParticleInfo info = EventTools.Particle(code);
            return info != null ? info.Name : code.ToString();
        }

        // How many of an event's particles one range keeps by itself.
        private static string KeptBy(Physics.Event current, QuantityRange range, Quantity quantity)
        {
            if (quantity == null || current.Particles.Count == 0) return string.Empty;
            int kept = 0, valued = 0;
            for (int i = 0; i < current.Particles.Count; i++)
            {
                double value = quantity.Evaluate(current, i);
                if (double.IsNaN(value)) continue;
                valued++;
                if (value >= range.Min && value <= range.Max) kept++;
            }
            return $"keeps {kept} of {valued}";
        }

        // Which particles are shown: switches, the kinds present, quantities kept in a range, and a
        // written selection. All of it is one EventFilter, which the track layer asks.
        internal void Filter(Physics.Event current, TrackLayer layer)
        {
            EventFilter filter = EventFilter.Current;
            bool reset = false;
            PanelStyle.Header("Filter", "Which particles are shown: by charge, stage, kind, collection, a quantity's range or a written selection. One filter, for every event, the plots too.", () =>
            {
                int passing = filter.CountPassing(current);
                PanelStyle.InlineNote(current.Particles.Count == 0 ? "" : filter.IsOpen ? $"all {current.Particles.Count:N0} particles shown" : $"{passing:N0} of {current.Particles.Count:N0} particles shown");
                using (new EditorGUI.DisabledScope(filter.IsOpen))
                    if (GUILayout.Button(new GUIContent("Show all", "Take every filter off."), EditorStyles.miniButton, GUILayout.Width(64))) reset = true;
            }, first: true);
            if (reset)
            {
                EventFilter.Current = new EventFilter();
                SceneView.RepaintAll();
                return;
            }

            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Charge");
                filter.Positive = GUILayout.Toggle(filter.Positive, " positive", GUILayout.Width(74));
                filter.Negative = GUILayout.Toggle(filter.Negative, " negative", GUILayout.Width(78));
                filter.Neutral = GUILayout.Toggle(filter.Neutral, " neutral");
            }
            // the stages are switched at the top of the Detectors window, with what else is drawn
            filter.PrimariesOnly = EditorGUILayout.Toggle(new GUIContent("Primaries only", "Only what the generator made: nothing produced in the detector."), filter.PrimariesOnly);
            filter.GeneratorOnlyWhereNotSimulated = EditorGUILayout.Toggle(new GUIContent("Simulation takes over", "The generator shows the initial interaction — the incoming beams and what leaves the vertex — and the simulation takes over from there: a generator particle that was simulated is drawn as Geant4 transported it, not again as the generator's ideal path. Off: both paths, the theory's beside Geant4's."), filter.GeneratorOnlyWhereNotSimulated);

            // A window of time about the impact (or a time given): what is outside is not shown, and the clock runs over it alone.
            filter.TimeWindow = EditorGUILayout.Toggle(new GUIContent("Time window", "Only what happens within a window of time is shown — particles born in it, hits made in it — and the clock runs over that window alone. For a time frame, it keeps the collision and leaves out the background around it. A scene of an experiment keeps it too (its Experiment Scene component, in the Inspector)."), filter.TimeWindow);
            if (filter.TimeWindow)
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(16);
                    GUILayout.Label("±", GUILayout.ExpandWidth(false));
                    filter.TimeHalfWidth = Math.Max(0.1, EditorGUILayout.DoubleField(filter.TimeHalfWidth, GUILayout.Width(52)));
                    GUILayout.Label("ns about", GUILayout.ExpandWidth(false));
                    filter.TimeAtImpact = EditorGUILayout.Popup(filter.TimeAtImpact ? 0 : 1, new[] { "the impact", "a time" }, GUILayout.Width(92)) == 0;
                    if (filter.TimeAtImpact) GUILayout.Label(new GUIContent($"{EventFilter.ImpactTime(current):F0} ns", "This event's impact: when its simulated primaries start, else where its hits are densest."), GUILayout.ExpandWidth(false));
                    else filter.TimeCentre = EditorGUILayout.DoubleField(filter.TimeCentre, GUILayout.MinWidth(40));
                    GUILayout.FlexibleSpace();
                }

            // The kinds of particle in this event, each with a switch.
            var kinds = new SortedDictionary<int, int>();
            for (int i = 0; i < current.Particles.Count; i++)
            {
                kinds.TryGetValue(current.Particles.Pdg[i], out int n);
                kinds[current.Particles.Pdg[i]] = n + 1;
            }
            foreach (int hiddenCode in filter.HiddenPdg)
                if (!kinds.ContainsKey(hiddenCode)) kinds[hiddenCode] = 0;
            if (kinds.Count > 0)
            {
                EditorGUILayout.LabelField(new GUIContent("Particles", "The kinds in the event shown. Switch one off to hide it in every event."));
                const int perLine = 3;
                int column = 0;
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(16);
                foreach (KeyValuePair<int, int> kind in kinds)
                {
                    if (column == perLine)
                    {
                        EditorGUILayout.EndHorizontal();
                        EditorGUILayout.BeginHorizontal();
                        GUILayout.Space(16);
                        column = 0;
                    }
                    bool was = !filter.HiddenPdg.Contains(kind.Key);
                    bool now = GUILayout.Toggle(was, $" {NameOf(kind.Key)}" + (kind.Value > 1 ? $" ×{kind.Value}" : ""), GUILayout.Width(124));
                    if (now != was)
                    {
                        if (now) filter.HiddenPdg.Remove(kind.Key);
                        else filter.HiddenPdg.Add(kind.Key);
                    }
                    column++;
                }
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }

            // The event's collections, grouped by the detector part their items lie in: each a switch, each
            // part a switch for all of its own and an "only". The same list as the player bar's menu.
            List<EventCollections.Group> groups = EventCollections.Groups(current, filter);
            if (groups.Count > 0)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    showCollections = EditorGUILayout.Foldout(showCollections, new GUIContent($"Collections ({filter.HiddenCollections.Count} off)",
                        "Show or hide the event's collections — one detector's hits, one algorithm's tracks — grouped by the part of the detector they lie in (found from where they are, not from their names). Hidden collections are hidden in every event, and in the plots."), true, PanelStyle.SubFoldout);
                    GUILayout.FlexibleSpace();
                    if (filter.HiddenCollections.Count > 0 && GUILayout.Button("All on", EditorStyles.miniButton, GUILayout.Width(52))) filter.HiddenCollections.Clear();
                }
                if (showCollections)
                    foreach (EventCollections.Group group in groups)
                    {
                        EditorGUI.indentLevel++;
                        // a part holding one collection of its own name is one line, not a heading over itself
                        bool single = group.Entries.Count == 1 && group.Entries[0].Name == group.Title;
                        if (single)
                        {
                            EventCollections.Entry entry = group.Entries[0];
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                bool on = !filter.HiddenCollections.Contains(entry.Name);
                                bool now = EditorGUILayout.ToggleLeft(new GUIContent(EventCollections.Describe(entry), entry.Name), on);
                                if (now != on) EventCollections.Set(filter, entry.Name, now);
                                if (GUILayout.Button(new GUIContent("only", "This collection alone; every other off."), EditorStyles.miniButton, GUILayout.Width(40))) EventCollections.Only(filter, groups, group);
                            }
                            EditorGUI.indentLevel--;
                            continue;
                        }
                        bool grouped = group.Part.Length > 0 || group.Entries.Count > 1;
                        if (grouped)
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                bool all = group.AllOn(filter), any = group.AnyOn(filter);
                                EditorGUI.showMixedValue = any && !all;
                                bool now = EditorGUILayout.ToggleLeft(new GUIContent(group.Title, "All of this part's collections."), all, EditorStyles.boldLabel);
                                EditorGUI.showMixedValue = false;
                                if (now != all) EventCollections.Set(filter, group, now);
                                if (GUILayout.Button(new GUIContent("only", "This part's collections alone; every other off."), EditorStyles.miniButton, GUILayout.Width(40))) EventCollections.Only(filter, groups, group);
                            }
                        if (grouped) EditorGUI.indentLevel++;
                        foreach (EventCollections.Entry entry in group.Entries)
                        {
                            bool on = !filter.HiddenCollections.Contains(entry.Name);
                            bool now = EditorGUILayout.ToggleLeft(new GUIContent(EventCollections.Describe(entry), entry.Name), on);
                            if (now != on) EventCollections.Set(filter, entry.Name, now);
                        }
                        if (grouped) EditorGUI.indentLevel--;
                        EditorGUI.indentLevel--;
                    }
            }

            // Quantities kept in a range.
            if (filter.Ranges.Count > 0)
                EditorGUILayout.LabelField(new GUIContent("Keep only particles whose", "Each line, when ticked, keeps the particles whose quantity lies between its two values; the lines all apply together. Touching a line's values ticks it. The bar spans the event's own smallest and largest values."));
            var names = new List<string>();
            foreach (Quantity quantity in Quantities.For(ItemKind.Particle)) names.Add(quantity.Name);
            string[] nameArray = names.ToArray();
            int remove = -1;
            for (int r = 0; r < filter.Ranges.Count; r++)
            {
                QuantityRange range = filter.Ranges[r];
                if (range == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    range.On = GUILayout.Toggle(range.On, GUIContent.none, GUILayout.Width(16));
                    int which = Mathf.Max(0, names.IndexOf(range.Quantity));
                    int chosen = EditorGUILayout.Popup(which, nameArray, GUILayout.Width(64));
                    if (chosen != which || names[chosen] != range.Quantity)
                    {
                        range.Quantity = names[chosen];
                        Limits(current, range.Quantity, out double low, out double high);
                        range.Min = low;
                        range.Max = high;
                    }
                    Limits(current, range.Quantity, out double least, out double most);
                    least = Math.Min(least, range.Min);
                    most = Math.Max(most, range.Max);
                    // An unticked line is faded, not locked: moving its values ticks it (a locked slider looked broken).
                    Color was = GUI.color;
                    if (!range.On) GUI.color = new Color(was.r, was.g, was.b, was.a * 0.5f);
                    float min = (float)range.Min, max = (float)range.Max;
                    // Only an edit by hand counts (a change check, not a comparison of values, which
                    // drawing the window could trip and so switch lines on that nobody touched).
                    EditorGUI.BeginChangeCheck();
                    min = EditorGUILayout.FloatField(min, GUILayout.Width(52));
                    EditorGUILayout.MinMaxSlider(ref min, ref max, (float)least, (float)most, GUILayout.MinWidth(60));
                    max = EditorGUILayout.FloatField(max, GUILayout.Width(52));
                    bool edited = EditorGUI.EndChangeCheck();
                    GUI.color = was;
                    if (edited)
                    {
                        range.Min = min;
                        range.Max = max;
                        range.On = true;
                    }
                    Quantities.TryGet(ItemKind.Particle, range.Quantity, out Quantity described);
                    GUILayout.Label(described != null ? described.Unit : "", EditorStyles.miniLabel, GUILayout.Width(30));
                    GUILayout.Label(new GUIContent(range.On ? KeptBy(current, range, described) : "off", "How many of the event's particles this line keeps on its own."), EditorStyles.miniLabel, GUILayout.Width(70));
                    if (GUILayout.Button(new GUIContent("−", "Remove this line"), EditorStyles.miniButton, GUILayout.Width(20))) remove = r;
                }
            }
            if (remove >= 0) filter.Ranges.RemoveAt(remove);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(16);
                if (GUILayout.Button(new GUIContent("+ a quantity in a range", "p, pT, eta, theta, phi, E, vertex position ..."), EditorStyles.miniButton, GUILayout.Width(150)))
                {
                    Limits(current, "theta", out double low, out double high);
                    filter.Ranges.Add(new QuantityRange("theta", low, high, true));
                }
            }

            filter.Selection = EditorGUILayout.DelayedTextField(new GUIContent("Selection", "Written out, over the same quantities: pT > 0.2 && abs(eta) < 1. Functions: abs sqrt log exp sin cos atan2 min max pow ..."), filter.Selection ?? string.Empty);
            bool changed = EditorGUI.EndChangeCheck();
            if (!string.IsNullOrEmpty(filter.SelectionError))
                EditorGUILayout.HelpBox(filter.SelectionError + ". Nothing is selected by it until it reads.\nQuantities: " + string.Join(", ", nameArray), MessageType.Warning);
            if (changed)
            {
                EventFilter.NotifyChanged();
                // the scene's own time window follows (its Experiment Scene component, in the Inspector)
                ExperimentScene scene = ExperimentScene.OfActiveScene();
                if (scene != null && (scene.TimeWindow != filter.TimeWindow || scene.TimeWindowNs != filter.TimeHalfWidth))
                {
                    Undo.RecordObject(scene, "Time window");
                    scene.TimeWindow = filter.TimeWindow;
                    scene.TimeWindowNs = filter.TimeHalfWidth;
                    EditorUtility.SetDirty(scene);
                }
                SceneView.RepaintAll();
            }
            if (layer != null)
                PanelStyle.Note($"{layer.Tracks} tracks, {layer.Points:N0} points drawn" + (layer.Filtered > 0 ? $"; {layer.Filtered} filtered out" : "") +
                                (layer.Hidden > 0 ? $"; {layer.Hidden} hidden by the style" : "") + $"; {current.TimeMin:F2} to {current.TimeMax:F2} ns");
        }

        // The span a quantity has in the event shown, with a little room: what a range slider runs over.
        private static void Limits(Physics.Event current, string name, out double low, out double high)
        {
            low = double.PositiveInfinity;
            high = double.NegativeInfinity;
            if (Quantities.TryGet(ItemKind.Particle, name, out Quantity quantity))
                for (int i = 0; i < current.Particles.Count; i++)
                {
                    double value = quantity.Evaluate(current, i);
                    if (double.IsNaN(value) || double.IsInfinity(value)) continue;
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
            if (low > high)
            {
                low = 0;
                high = 1;
            }
            double room = Math.Max(0.05 * (high - low), 1e-3 * Math.Max(Math.Abs(low), Math.Abs(high)));
            if (room <= 0) room = 0.5;
            // A quantity that cannot be negative starts its slider at zero.
            low = low >= 0 ? Math.Max(0, low - room) : low - room;
            high += room;
        }
    }
}
