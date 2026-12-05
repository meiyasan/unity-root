using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // How an event is made (FireRun says what each stage is): generation — the particle gun, or an event
    // file's generator particles — simulation — none, the file's own, or a run here — and reconstruction,
    // which is only ever a file's own. Read (Viewer > Events) takes a file's entries as they are; Fire
    // (Geant4 Viewer) runs the gun and, if chosen, Geant4 on what it fired.
    public sealed partial class EventsWindow
    {
        /// <summary>The event file: which one, what it holds, which entries; and the events read from it.</summary>
        internal void EventFilePage()
        {
            EventFileSection();
            EditorGUILayout.Space(4);
            readEvents = EditorGUILayout.IntSlider(new GUIContent("Entries per Read", "How many of the file's entries one Read takes."), readEvents, 1, 50);
            EditorGUILayout.Space(6);
            FileList();
            if (!FireRun.FromFile) return;
            StepLog(FireRun.Generation, 0);
            StepLog(FireRun.Simulation, 1, false);
            StepLog(FireRun.Reconstruction, 2, false);
        }

        /// <summary>The particle gun: what it fires, how many, and the beams drawn with it.</summary>
        internal void GunPage()
        {
            GunSection();
            EditorGUILayout.Space(4);
            events = EditorGUILayout.IntSlider(new GUIContent("Events per Fire", "How many events one Fire makes: each is kept and can be played again."), events, 1, 50);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(Busy || EventTools.Particles.Count == 0))
                    if (GUILayout.Button(new GUIContent("Fire one of each", "One event with one of each common particle, fanned in azimuth at this momentum and polar angle; then simulated as Fire is."), GUILayout.ExpandWidth(false)))
                    {
                        generateFrom = 0;
                        FireRun.Start("One of each", () => Collect(FireOneOfEach, replaceOnFire));
                    }
                GUILayout.FlexibleSpace();
            }
            BeamsSection();
        }

        /// <summary>The surfaces that score hits without a simulation.</summary>
        internal void ScoringPage() => ScoringSection();

        /// <summary>The gun's events, with what simulating again offers and what the last Fire did.</summary>
        internal void GunEventsPage()
        {
            GunList();
            WriteRow();
            ReconstructionRow();
            EditorGUILayout.Space(4);
            AgainRow(Rows(true, out _).Count > 0);
            if (FireRun.FromFile) return;
            StepLog(FireRun.Generation, 0);
            StepLog(FireRun.Simulation, 1, false);
        }

        // The gun's events written as an EDM4hep file: those picked in the list, else all; then how it went.
        private void WriteRow()
        {
            List<int> rows = Rows(true, out IReadOnlyList<Physics.Event> kept);
            if (rows.Count == 0) return;
            var those = new List<Physics.Event>();
            foreach (int i in rows)
                if (gunList.Picked.Contains(kept[i])) those.Add(kept[i]);
            bool picked = those.Count > 1;
            if (!picked)
            {
                those.Clear();
                foreach (int i in rows) those.Add(kept[i]);
            }
            string unavailable = PodioWriter.Unavailable();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(Busy || unavailable != null))
                    if (PanelStyle.RowButton("Write…", unavailable ?? ((picked ? $"Write the {those.Count} events picked" : $"Write the {those.Count} event" + (those.Count == 1 ? "" : "s") + " of the list") +
                            " as an EDM4hep file, for any EDM4hep reader. " + PodioWriter.NamesNote)))
                    {
                        PodioWriter.WriteAsked(those);
                        GUIUtility.ExitGUI();
                    }
                if (PodioWriter.Writing) PanelStyle.InlineNote("Writing…", GUILayout.MinWidth(0));
                else if (!string.IsNullOrEmpty(PodioWriter.Status) && !PodioWriter.LastFailed)
                {
                    PanelStyle.InlineNote(new GUIContent(PodioWriter.Status, PodioWriter.Status + "\n\nNot written: the paths (they are traced again on reading) and the background merged into an event.\n\n" + PodioWriter.NamesNote), GUILayout.MinWidth(0));
                    using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(PodioWriter.LastFile)))
                        if (PanelStyle.RowButton("Open", "Read it in " + Where.ViewerEvents + ".")) PodioWriter.Open();
                }
                else PanelStyle.InlineNote(picked ? $"{those.Count} picked" : "all listed", GUILayout.MinWidth(0));
            }
            if (unavailable != null) PanelStyle.Note(unavailable);
            else if (PodioWriter.LastFailed && !string.IsNullOrEmpty(PodioWriter.Status)) PanelStyle.Warning(PodioWriter.Status);
        }

        // A reconstruction of one of the gun's events (the R of its row): running, or how it ended.
        private static void ReconstructionRow()
        {
            if (!EventDisplayRun.OfAnEvent) return;
            if (EventDisplayRun.Running)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect bar = EditorGUILayout.GetControlRect(false, 16f);
                    EditorGUI.ProgressBar(bar, (float)(EventDisplayRun.RunningFor % 4.0 / 4.0), $"Reconstructing… {EventDisplayRun.RunningFor:F0} s");
                    if (PanelStyle.RowButton("Stop", "Stop the reconstruction: the event stays as it is.")) EventDisplayRun.Stop();
                }
                RootViewWindow.RepaintAll();
                return;
            }
            if (string.IsNullOrEmpty(EventDisplayRun.Status)) return;
            string more = string.IsNullOrEmpty(EventDisplayRun.StatusMore) ? null : EventDisplayRun.StatusMore;
            if (EventDisplayRun.LastFailed) PanelStyle.Warning(EventDisplayRun.Status, more);
            else PanelStyle.Note(EventDisplayRun.Status, more);
        }

        // The gun: one of the experiment's collisions, or one kind of particle, aimed, through the field.
        private void GunSection()
        {
            if (Collisions.File != null)
            {
                int fires = EditorGUILayout.Popup(new GUIContent("Fires", "A collision: one of the experiment's generated collisions (" + System.IO.Path.GetFileName(Collisions.File) +
                        "), the particles leaving the vertex and the beams arriving, simulated as the gun's particles are; each Fire another (with a seed, the seed's, which moves on with every run; with 0, any). Particles: what is set below."),
                    Collisions.Chosen ? 0 : 1, new[] { "A collision", "Particles" });
                Collisions.Chosen = fires == 0;
                if (Collisions.Chosen)
                {
                    PanelStyle.Note(Collisions.Unavailable ?? "Each Fire: another collision of " + System.IO.Path.GetFileName(Collisions.File) + ", turned about the beam.",
                        "Which of the file's collisions, and how far it is turned about the beam axis, follow the seed of " + Where.Geant4Simulation + ": with a seed the same Fire again gives the same collision, and Geant4 moves the seed on after every run; with 0, drawn afresh every time.");
                    return;
                }
            }
            var names = new List<string>();
            var codes = new List<int>();
            foreach (int code in Common)
            {
                ParticleInfo info = EventTools.Particle(code);
                if (info == null) continue;
                codes.Add(code);
                names.Add($"{info.Name}   ({code})");
            }
            if (codes.Count > 0)
            {
                int chosen = Mathf.Max(0, codes.IndexOf(pdg));
                int picked = EditorGUILayout.Popup("Particle", chosen, names.ToArray());
                if (picked != chosen || !codes.Contains(pdg)) pdg = codes[picked];
            }
            pdg = EditorGUILayout.IntField(new GUIContent("PDG code", "Any code ROOT's particle table knows."), pdg);
            ParticleInfo particle = EventTools.Particle(pdg);
            if (particle != null)
            {
                // In the field where the particle starts, taken as along z there (as a solenoid's is).
                double tesla = Math.Abs(Field.At(new Vec3(vertexCm.x, vertexCm.y, vertexCm.z)).Z);
                double radius = Math.Abs(particle.Charge) > 0 && tesla > 1e-6
                    ? LorentzStepper.Radius(momentum * Math.Sin(theta * Mathf.Deg2Rad), tesla, particle.Charge) / 100
                    : double.PositiveInfinity;
                PanelStyle.Note($"{particle.Name}: charge {particle.Charge:+0;-0;0}, mass {particle.Mass:G5} GeV" +
                                (double.IsInfinity(radius) ? "; straight" : $"; starts turning with R = {radius:F3} m"));
            }
            else if (Toolchain.BridgeIsBuilt) PanelStyle.Warning("No particle has that PDG code.");
            else PanelStyle.Warning("Particles are not known until the bridge to ROOT is built.", "Built with " + Where.BuildBridge + ".");
            momentum = EditorGUILayout.Slider(new GUIContent("Momentum (GeV)", "Of each particle fired, in GeV/c."), momentum, 0.05f, 20f);
            theta = EditorGUILayout.Slider(new GUIContent("Polar angle (°)", "From the +z axis. 90 is across the beam."), theta, 0f, 180f);
            phi = EditorGUILayout.Slider(new GUIContent("Azimuth (°)", "About the z axis, from +x toward +y."), phi, -180f, 180f);
            vertexCm = EditorGUILayout.Vector3Field("Vertex (cm)", vertexCm);
            count = EditorGUILayout.IntSlider(new GUIContent("How many", "How many particles an event has, each spread about the direction above."), count, 1, 60);
            spread = EditorGUILayout.Slider(new GUIContent("Spread (°)", "Half-width of the spread in both angles: every particle fired, a single one too, goes at random within it about the direction above. 0: exactly where it is aimed."), spread, 0f, 90f);
        }


        // The two beams shown coming in to the vertex before the event's particles leave it.
        private void BeamsSection()
        {
            BeamSetup beams = EventTools.Gun.Beams;
            showBeams = EditorGUILayout.Foldout(showBeams, new GUIContent(beams.On ? $"Beams: {NameOf(beams.LeptonPdg)} {beams.LeptonGeV:G4} GeV on {NameOf(beams.HadronPdg)} {beams.HadronGeV:G4} GeV" : "Beams: not shown",
                "The two beams drawn coming in and meeting at the vertex as the event begins. They are drawn, not simulated: what leaves the vertex is what the gun was asked for. Applies to what is fired next."), true, PanelStyle.SubFoldout);
            if (!showBeams) return;
            beams.On = EditorGUILayout.Toggle(new GUIContent("Show the beams", "Each event then begins with the beams arriving."), beams.On);
            using (new EditorGUI.DisabledScope(!beams.On))
            {
                Beam("Toward −z", ref beams.LeptonPdg, ref beams.LeptonCharge, ref beams.LeptonMass, ref beams.LeptonGeV);
                Beam("Toward +z", ref beams.HadronPdg, ref beams.HadronCharge, ref beams.HadronMass, ref beams.HadronGeV);
                beams.CrossingMrad = EditorGUILayout.DoubleField(new GUIContent("Crossing angle (mrad)", "Between the two beams; the sign chooses the side."), beams.CrossingMrad);
                beams.CrossingVertical = EditorGUILayout.Popup(new GUIContent("Crossing plane", "The plane the beams cross in: an interaction region's own choice."), beams.CrossingVertical ? 1 : 0, new[] { "Horizontal (x, z)", "Vertical (y, z)" }) == 1;
                beams.CrossingShared = EditorGUILayout.Toggle(new GUIContent("Both beams tilted", "On: each beam by half the angle, opposite ways (a symmetric crossing, as at the LHC). Off: the beam toward +z by the whole angle, the other along the axis (as at a lepton-hadron collider laid out along the lepton beam)."), beams.CrossingShared);
                beams.LeadCm = EditorGUILayout.Slider(new GUIContent("Seen from (cm)", "How far before the vertex the beams are first drawn."), (float)beams.LeadCm, 50f, 2000f);
            }
        }

        // One beam: its particle (anything ROOT's table knows) and its energy.
        private static void Beam(string label, ref int pdg, ref double charge, ref double mass, ref double energy)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                int was = pdg;
                pdg = EditorGUILayout.DelayedIntField(pdg, GUILayout.Width(56));
                ParticleInfo info = EventTools.Particle(pdg);
                string name = info != null ? info.Name : "unknown";
                GUILayout.Label(new GUIContent(name, name), PanelStyle.Value, GUILayout.MinWidth(0), GUILayout.MaxWidth(64));
                if (info != null && (pdg != was || charge != info.Charge || mass != info.Mass))
                {
                    charge = info.Charge;
                    mass = info.Mass;
                }
                energy = EditorGUILayout.DoubleField(energy, GUILayout.MinWidth(40));
                PanelStyle.InlineNote("GeV", GUILayout.Width(26));
            }
        }

        // Surfaces that score where the gun's particles cross them: hits without a simulation.
        private void ScoringSection()
        {
            List<ScoringSurface> surfaces = EventTools.Gun.Surfaces;
            int on = 0;
            foreach (ScoringSurface surface in surfaces)
                if (surface != null && surface.On) on++;
            // the section is the surfaces: shown at once, no fold to open first
            PanelStyle.Note(surfaces.Count == 0 ? "None yet: add a cylinder or a disk, or try the example." : $"{on} of {surfaces.Count} on.",
                "Cylinders about the beam and disks across it that record where the gun's particles cross them. Each crossing is a hit: position and time, no energy (there is no material). Applies to what is fired next.");
            int remove = -1;
            for (int i = 0; i < surfaces.Count; i++)
            {
                ScoringSurface surface = surfaces[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    surface.On = GUILayout.Toggle(surface.On, new GUIContent(string.Empty, "Scores what is fired next."), GUILayout.Width(16));
                    // the name gives way first when the window is narrow
                    surface.Name = EditorGUILayout.TextField(surface.Name, GUILayout.MinWidth(36));
                    surface.Shape = (ScoringShape)EditorGUILayout.EnumPopup(surface.Shape, GUILayout.Width(64));
                    if (surface.Shape == ScoringShape.Cylinder)
                    {
                        GUILayout.Label(new GUIContent("r", "Radius, cm"), GUILayout.Width(10));
                        surface.Radius = EditorGUILayout.DoubleField(surface.Radius, GUILayout.MinWidth(34));
                        GUILayout.Label(new GUIContent("±z", "Half length, cm"), GUILayout.Width(18));
                        surface.HalfLength = EditorGUILayout.DoubleField(surface.HalfLength, GUILayout.MinWidth(34));
                    }
                    else
                    {
                        GUILayout.Label(new GUIContent("z", "Where it stands along the beam, cm"), GUILayout.Width(10));
                        surface.Z = EditorGUILayout.DoubleField(surface.Z, GUILayout.MinWidth(34));
                        GUILayout.Label(new GUIContent("r", "Inner and outer radius, cm"), GUILayout.Width(10));
                        surface.InnerRadius = EditorGUILayout.DoubleField(surface.InnerRadius, GUILayout.MinWidth(28));
                        surface.Radius = EditorGUILayout.DoubleField(surface.Radius, GUILayout.MinWidth(28));
                    }
                    PanelStyle.InlineNote("cm", GUILayout.Width(18));
                    if (PanelStyle.IconButton(null, "×", "Remove this surface.")) remove = i;
                }
            }
            if (remove >= 0) surfaces.RemoveAt(remove);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (PanelStyle.RowButton("Cylinder", "Adds a cylinder about the beam.")) surfaces.Add(ScoringSurface.Cylinder("layer " + (surfaces.Count + 1), 50, 100));
                if (PanelStyle.RowButton("Disk", "Adds a disk across the beam.")) surfaces.Add(ScoringSurface.Disk("disk " + (surfaces.Count + 1), 120, 60));
                if (PanelStyle.RowButton("Example", "In place of these: an example tracker, four barrel layers out to 70 cm and two disks each side, to try hits and plots on."))
                {
                    surfaces.Clear();
                    surfaces.AddRange(ScoringSurface.Example());
                }
            }
        }


        /// <summary>Geant4 Viewer > Simulation: whether Geant4 takes the gun's particles through the detector, and how.</summary>
        // Drawing it leaves Fire's source alone: Read and Fire each set theirs when pressed, and this
        // page shows the gun's choice whatever was read last.
        internal void SimulationPage()
        {
            {
                // the gun's own choice, whatever was read last (SimulatedFrom says the file's own after a Read)
                int was = GunSimulatesNot ? 0 : 1;
                int now = EditorGUILayout.Popup(new GUIContent("Simulated by", "None: the gun's particles as generated. Geant4: run here, on the geometry as shown. Files of other simulators are read in " + Where.ViewerEvents + "."), was, new[] { "None", "Geant4" });
                if (now != was) FireRun.SimulatedFrom = now == 0 ? FireRun.SimulationFrom.None : FireRun.SimulationFrom.Here;
                if (GunSimulatesNot)
                {
                    PanelStyle.Note("Fire's events are their generation alone.", "The particles as generated, traced through the field with nothing in their way. An event of the gun that is kept can still be simulated: Simulate shown, or the S on its row, in " + Where.Geant4Events + ".");
                    // after a Read the last run is the file's: the Events tab shows it, not this one
                    if (!FireRun.FromFile) StepLog(FireRun.Simulation, 1);
                    return;
                }
            }
            Tool tool = Geant4Tools.Geant4;
            string unavailable = Geant4Tools.Unavailable;
            if (unavailable != null)
            {
                PanelStyle.Warning(unavailable);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (geant4Config == null) geant4Config = tool != null && tool.Found ? tool.Path : string.Empty;
                    geant4Config = EditorGUILayout.TextField(new GUIContent("geant4-config", "The geant4-config of the Geant4 to use. Kept with your settings, not with the project."), geant4Config, GUILayout.MinWidth(0));
                    if (PanelStyle.RowButton("Use", "Use the Geant4 of this geant4-config. Empty: back to what is found."))
                    {
                        Geant4Tools.UseGeant4(geant4Config);
                        geant4Config = null;
                    }
                }
                if (Geant4Tools.Building) PanelStyle.Note("Building the bridge to Geant4…", "A few minutes; the editor stays usable.");
                // one callout a window: with no geometry the Geant4 Viewer's head already has one, so a warning here
                else if (tool != null && tool.Found && Geant4Tools.HasGdml && DetectorImport.Shown != null)
                {
                    if (PanelStyle.Callout($"Geant4 {tool.Version} needs its bridge built.", "Build", "Build the bridge to this Geant4: a few minutes, the editor stays usable."))
                        Geant4Tools.BuildBridgeInBackground();
                }
                else if (tool != null && tool.Found && Geant4Tools.HasGdml)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        PanelStyle.Warning($"Geant4 {tool.Version} needs its bridge built.");
                        if (PanelStyle.RowButton("Build", "Build the bridge to this Geant4: a few minutes, the editor stays usable.")) Geant4Tools.BuildBridgeInBackground();
                    }
                if (!Geant4Tools.Building && !string.IsNullOrEmpty(Geant4Tools.BuildFailure)) PanelStyle.Warning("The build failed: its output is in the Console.", Geant4Tools.BuildFailure);
                return;
            }

            if (Geant4Tools.Building) PanelStyle.Note("Building the bridge to Geant4…", "A few minutes; the editor stays usable.");
            else if (Geant4Tools.BridgeIsStale)
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.Warning("The bridge to Geant4 is older than the package.", "The package was updated since the bridge was built: what it now asks of the bridge may not be there. Build it again.");
                    if (PanelStyle.RowButton("Rebuild", "Build the bridge to Geant4 again: a few minutes, the editor stays usable.")) Geant4Tools.BuildBridgeInBackground();
                }
            ToolchainSettings.SavedGeant4 g4 = Geant4Tools.Settings;
            EditorGUI.BeginChangeCheck();
            List<string> lists = Geant4Tools.PhysicsLists;
            int list = Mathf.Max(0, lists.IndexOf(g4.PhysicsList));
            g4.PhysicsList = lists[EditorGUILayout.Popup(new GUIContent("Physics list", "Geant4's reference physics lists, as this Geant4 offers them."), list, lists.ToArray())];
            g4.MinKineticMeV = EditorGUILayout.DoubleField(new GUIContent("Threshold (MeV)", "Secondaries born with less kinetic energy than this are not kept as particles with tracks; what they deposit still is, under the particle they came from."), g4.MinKineticMeV);
            g4.MaxTimeNs = EditorGUILayout.DoubleField(new GUIContent("Follow up to (ns)", "Nothing is followed beyond this time: a neutron wandering for microseconds would stretch the event's clock a thousandfold. 0: no end."), g4.MaxTimeNs);
            g4.Seed = Math.Max(0L, EditorGUILayout.LongField(new GUIContent("Seed", "0: random, a seed drawn afresh for every run (and for the gun's spread). Otherwise the next run's seed: it moves on by one with every run, so the same particles fired again give another event. Put a seed back to have its events again: the same seed, geometry, field and particles give the same events."), g4.Seed));
            g4.Threads = EditorGUILayout.IntSlider(new GUIContent("Threads", $"Events run in parallel on this many threads (0: one for each core, {UnityEngine.SystemInfo.processorCount} here). Several events go at once; one event stays on one thread. Another number starts Geant4 afresh."), g4.Threads, 0, Mathf.Max(1, UnityEngine.SystemInfo.processorCount));
            g4.WithoutHidden = EditorGUILayout.Toggle(new GUIContent("Skip hidden parts", "Parts hidden in the scene are left out of what is simulated: what you see is what is there."), g4.WithoutHidden);
            if (EditorGUI.EndChangeCheck()) Geant4Tools.KeepSettings();

            if (!FireRun.FromFile) StepLog(FireRun.Simulation, 1);
        }

        // Whether the gun's events are left unsimulated: its own setting, not FireRun.SimulatedFrom, which
        // answers "the file's own" for as long as a file was the last source.
        private static bool GunSimulatesNot =>
            (FireRun.SimulationFrom)Mathf.Clamp(EventTools.FireSettings.Simulate, 0, 2) == FireRun.SimulationFrom.None;

        // Simulating here what is already kept: the event shown, or every one that has no simulation
        // (the buttons only once the gun has events); a run going on, and how the last one went.
        private static void AgainRow(bool anyKept)
        {
            Physics.Event shown = EventQueue.Current;
            string cannot = FireRun.SimulationUnavailable, cannotThis = FireRun.CannotSimulate(shown);
            if (anyKept)
            {
                // in a narrow window each button on a line of its own
                bool narrow = PanelStyle.LineWidth < 360f;
                EditorGUILayout.BeginHorizontal();
                {
                    bool had = PodioTools.HasStage(shown, Stage.Simulation);
                    using (new EditorGUI.DisabledScope(cannotThis != null || Geant4Tools.Running))
                        if (GUILayout.Button(new GUIContent(had ? "Simulate shown again" : "Simulate shown", cannotThis ?? ("The gun's event shown, through Geant4 in the geometry and field shown. " +
                                (had ? "Its row is refreshed: the new simulation takes the place of the one it has." : "The event then holds both, generation and simulation, drawn together."))), GUILayout.ExpandWidth(false)))
                            Geant4Tools.Simulate(new[] { shown });
                    if (narrow)
                    {
                        GUILayout.FlexibleSpace();
                        EditorGUILayout.EndHorizontal();
                        EditorGUILayout.BeginHorizontal();
                    }
                    var generatorOnly = new List<Physics.Event>();
                    foreach (Physics.Event one in EventPlayer.Events)
                        if (FireRun.OfTheGun(one) && one.Count(ItemKind.Particle, Stage.Simulation) == 0 && Geant4Tools.Primaries(one).Count > 0) generatorOnly.Add(one);
                    using (new EditorGUI.DisabledScope(cannot != null || Geant4Tools.Running || generatorOnly.Count == 0))
                        if (GUILayout.Button(new GUIContent($"Simulate {generatorOnly.Count} unsimulated", cannot ?? "Every kept gun event not yet simulated, in one run."), GUILayout.ExpandWidth(false)))
                            Geant4Tools.Simulate(generatorOnly);
                    GUILayout.FlexibleSpace();
                }
                EditorGUILayout.EndHorizontal();
            }
            if (Geant4Tools.Running)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect bar = EditorGUILayout.GetControlRect(false, 16f);
                    EditorGUI.ProgressBar(bar, (float)(Geant4Tools.RunningFor % 4.0 / 4.0), $"Geant4 running… {Geant4Tools.RunningFor:F0} s");
                    using (new EditorGUI.DisabledScope(!Geant4Tools.CanStop))
                        if (PanelStyle.RowButton("Stop", "Stop this run: its events stay as generated, without a simulation, and Geant4 starts afresh at the next.")) Geant4Tools.Stop();
                }
                RootViewWindow.RepaintAll();
            }
            // the last run in a line (all of it on pointing at it, and in the last Fire's log); a failure in full
            string status = Geant4Tools.Status;
            if (!string.IsNullOrEmpty(status))
            {
                if (Geant4Tools.LastFailed) PanelStyle.Warning(status);
                else
                {
                    int cut = status.IndexOf(';');
                    PanelStyle.Note("Last run: " + (cut > 0 ? status.Substring(0, cut) : status), $"{status}\n\nGeant4 {Geant4Tools.Geant4?.Version} ({Geant4Tools.Geant4?.FoundVia}). The generator's particles are sent as they are; the gun's scoring surfaces are not.");
                }
            }
        }


        // Events from a podio file (EDM4hep and models built on it): a simulation's or a reconstruction's output.
        // The stage each way of reading a collection puts it in. Particles carry both: the generator's
        // (generator status) and those the simulation added.
        private static string StageOfKind(string kind)
        {
            switch (kind)
            {
                case "particles": return "Generation and simulation";
                case "simTrackerHits":
                case "simCalorimeterHits":
                case "calorimeterContributions": return "Simulation";
                case "trackerHits":
                case "calorimeterHits":
                case "clusters":
                case "reconstructedParticles":
                case "helixTracks":
                case "tracks":
                case "trackSegments": return "Reconstruction";
                case "associations": return "Truth ↔ reconstruction links";
                default: return "Not read";
            }
        }

        private static readonly string[] StageOrder = { "Generation and simulation", "Simulation", "Reconstruction", "Truth ↔ reconstruction links", "Not read" };
        private static bool branchesOpen, typesOpen;

        // A file's branches spread out by stage: what each collection is read as, decided by its data
        // type (EDM4hep's, or the types file's for an experiment's own), never by its name.
        private static void BranchesByStage(Newtonsoft.Json.Linq.JObject holds)
        {
            if (!(holds?["collections"] is Newtonsoft.Json.Linq.JArray list) || list.Count == 0) return;
            var byStage = new Dictionary<string, List<(string Name, string Type)>>();
            foreach (Newtonsoft.Json.Linq.JToken c in list)
            {
                string stage = StageOfKind(c.Value<string>("kind"));
                if (!byStage.TryGetValue(stage, out List<(string Name, string Type)> of)) byStage[stage] = of = new List<(string Name, string Type)>();
                of.Add((c.Value<string>("name"), c.Value<string>("type")));
            }
            var said = new List<string>();
            foreach (string stage in StageOrder)
                if (byStage.TryGetValue(stage, out List<(string Name, string Type)> of)) said.Add($"{stage.ToLowerInvariant()} {of.Count}");
            branchesOpen = EditorGUILayout.Foldout(branchesOpen, new GUIContent($"Branches: {list.Count}",
                string.Join(", ", said) + ".\n\n" + "Every collection of the file, by the stage it is read into. Decided by its data type — EDM4hep's own, or the types file's for an experiment's model — not by its name: any file of any experiment is spread out the same way. A simulation's output holds generation and simulation; a reconstruction's usually all three."), true, PanelStyle.SubFoldout);
            if (!branchesOpen) return;
            foreach (string stage in StageOrder)
            {
                if (!byStage.TryGetValue(stage, out List<(string Name, string Type)> of)) continue;
                PanelStyle.Group($"{stage} ({of.Count})");
                // the names in a flowing line each, the type on pointing
                float room = PanelStyle.LineWidth - 16f, used = 0;
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(12);
                foreach ((string name, string type) in of)
                {
                    var content = new GUIContent(name, type);
                    float width = EditorStyles.miniLabel.CalcSize(content).x + 10f;
                    if (used > 0 && used + width > room)
                    {
                        EditorGUILayout.EndHorizontal();
                        EditorGUILayout.BeginHorizontal();
                        GUILayout.Space(12);
                        used = 0;
                    }
                    GUILayout.Label(content, EditorStyles.miniLabel, GUILayout.Width(width));
                    used += width;
                }
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }
        }

        private void EventFileSection()
        {
            PanelStyle.Header("Event file", "Events from a podio file, read as the file has them: its generation, its own simulation and its reconstruction.", first: true);
            bool named = !string.IsNullOrEmpty(PodioTools.File);
            if (PanelStyle.FileRow(new GUIContent("File", "A podio file — EDM4hep (key4hep: npsim, ddsim, k4run…) and models built on it — read with ROOT alone, TTree or RNTuple. Each of its collections is read into its own stage."),
                    PodioTools.File ?? string.Empty, named, named && System.IO.File.Exists(PodioTools.File), true) == PanelStyle.FileAsked.Choose)
            {
                string chosen = EditorUtility.OpenFilePanel("A podio file (EDM4hep)", named ? System.IO.Path.GetDirectoryName(PodioTools.File) : string.Empty, "root");
                if (!string.IsNullOrEmpty(chosen)) PodioTools.Choose(chosen);
            }
            if (string.IsNullOrEmpty(PodioTools.File)) return;
            // What the file holds is asked as soon as it is named (once per file; after a reload too).
            if (PodioTools.Holds == null && !PodioTools.LastFailed && !PodioTools.Reading && askedWhatItHolds != PodioTools.File)
            {
                askedWhatItHolds = PodioTools.File;
                PodioTools.Choose(PodioTools.File);
            }
            if (PodioTools.Holds == null && PodioTools.LastFailed && GUILayout.Button(new GUIContent("Ask again what it holds", "Read the list of its collections again."), GUILayout.ExpandWidth(false))) PodioTools.Choose(PodioTools.File);
            long entries = PodioTools.Holds != null ? PodioTools.Holds.Value<long>("entries") : 0;
            BranchesByStage(PodioTools.Holds);
            // Types of the file's own data model that RootView does not know: the user says what each is read as.
            IReadOnlyList<string> unknown = PodioTools.UnknownTypes;
            if (unknown.Count > 0)
            {
                typesOpen = EditorGUILayout.Foldout(typesOpen, new GUIContent($"Types not known: {unknown.Count}",
                    "Types of this file's data model that neither RootView nor the experiment's event display knows. " + "An experiment's own types on top of EDM4hep. Choose the EDM4hep kind whose fields a type has, and it is read as that from now on (kept in UserSettings/RootView-podio-types.json, which can be shared). Other: left alone."), true, PanelStyle.SubFoldout);
                if (typesOpen)
                foreach (string type in unknown)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(16);
                        GUILayout.Label(new GUIContent(type, type), PanelStyle.Clipped, GUILayout.MinWidth(0));
                        var options = new List<string> { "—" };
                        options.AddRange(PodioTools.Kinds);
                        int at = Mathf.Max(0, options.IndexOf(PodioTools.KindOf(type) ?? "—"));
                        int chosen = EditorGUILayout.Popup(at, options.ToArray(), GUILayout.Width(120));
                        if (chosen != at)
                        {
                            PodioTools.AssignType(type, chosen == 0 ? null : options[chosen]);
                            GUIUtility.ExitGUI();
                        }
                    }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                string example = PodioTools.ExampleSelection();
                string where = EditorGUILayout.DelayedTextField(new GUIContent("Selection",
                    "Which events to read: an RDataFrame expression on the file's own columns — a collection's field is an array per event. " +
                    (example.Length > 0 ? "For example  " + example + "  . " : "") +
                    "Sum(), Max(), abs(), size() and the rest of ROOT's RVec functions are there. Empty: every event."), PodioTools.Where);
                if (where != PodioTools.Where) PodioTools.Where = where;
                using (new EditorGUI.DisabledScope(PodioTools.Reading || string.IsNullOrWhiteSpace(PodioTools.Where)))
                    if (PanelStyle.RowButton("Count", "How many events the selection keeps (ROOT's RDataFrame over the whole file).")) PodioTools.Select();
            }
            generationEntry = Math.Max(0, EditorGUILayout.LongField(new GUIContent("Next entry", "The entry Read takes next, counted from 0 (with a selection, the first kept entry from here on); it moves on by the entries read."), generationEntry));
            if (entries > 0) generationEntry = Math.Min(generationEntry, entries - 1);
            if (PodioTools.Reading) RootViewWindow.RepaintAll();
            if (!string.IsNullOrEmpty(PodioTools.Status))
            {
                // a failure in full; else what it says first, and all of it on pointing
                if (PodioTools.LastFailed) PanelStyle.Warning(PodioTools.Status);
                else
                {
                    int cut = PodioTools.Status.IndexOf(':');
                    PanelStyle.Note(cut > 0 ? PodioTools.Status.Substring(0, cut) : PodioTools.Status, PodioTools.Status);
                }
            }
        }

        // ---- Fire: generation, simulation, reconstruction ------------------------------------------


        /// <summary>The button's label for the Scene view's overlay: Read ("Read", "Read 5") for an event file, Fire ("Fire", "Fire 5") for the gun.</summary>
        internal string FireLabel => generateFrom == 1 ? (readEvents > 1 ? $"Read {readEvents}" : "Read") : (events > 1 ? $"Fire {events}" : "Fire");

        /// <summary>Whether Fire has something to generate from: the gun's particle, or an event file.</summary>
        internal bool CanFire => generateFrom == 1 ? !string.IsNullOrEmpty(PodioTools.File) : Collisions.On ? Collisions.Unavailable == null : EventTools.Particle(pdg) != null;

        /// <summary>Why Fire cannot be pressed now, in a line for its tooltip; null when it can.</summary>
        internal string FireBlocked =>
            FireRun.Running || Geant4Tools.Running ? "A run is going on." :
            PodioTools.Reading ? "An event file is being read." :
            CanFire ? null :
            !Toolchain.BridgeIsBuilt ? "The bridge to ROOT is not built yet (" + Where.BuildBridge + ")." :
            generateFrom == 1 ? "No event file is chosen (" + Where.ViewerEvents + ")." : Collisions.On ? Collisions.Unavailable : "The gun has no particle with that PDG code (" + Where.Geant4Gun + ").";

        // Fire's tooltip: what it does, or why it cannot be pressed.
        private GUIContent FireContent(string does) => new GUIContent(FireLabel, FireBlocked ?? does);

        /// <summary>Fire from its settings, from the last source used (the Scene view overlay's Fire).</summary>
        internal void FireNow()
        {
            if (FireRun.Running || Geant4Tools.Running || PodioTools.Reading || !CanFire) return;
            Fire();
        }

        // Fire from one of the two sources, whichever page is open: the event file (1) or the particle gun (0).
        private void FireFrom(int source)
        {
            if (FireRun.Running || Geant4Tools.Running || PodioTools.Reading) return;
            generateFrom = source;
            if (!CanFire) return;
            Fire();
        }

        private void Fire()
        {
            if (generateFrom == 1)
            {
                // the file as it is: its generation, its own simulation and the reconstruction made from it
                long first = generationEntry;
                int asked = readEvents;
                FireRun.StartFromFile(first, asked, replaceOnRead, read =>
                {
                    long last = first + asked - 1;
                    foreach (Physics.Event one in read) last = Math.Max(last, one.Header.Entry);
                    EventTools.FireSettings.GenerationEntry = last + 1;
                    EventTools.Play();
                });
                return;
            }
            if (Collisions.On)
            {
                // one of the experiment's collisions, simulated as the gun's particles are
                int asked = events;
                FireRun.Start(Collisions.What, () =>
                {
                    List<Physics.Event> collisions = Collisions.Next(asked, out string problem);
                    if (collisions == null) return (null, problem);
                    return Collect(() =>
                    {
                        int first = EventPlayer.Events.Count;
                        foreach (Physics.Event one in collisions) EventPlayer.Add(one);
                        EventPlayer.Show(Mathf.Min(first, EventPlayer.Events.Count - 1));
                        EventTools.Play();
                    }, replaceOnFire);
                });
                return;
            }
            ParticleInfo info = EventTools.Particle(pdg);
            string what = $"Particle gun, {(count > 1 ? count + " × " : "")}{info?.Name ?? pdg.ToString()} at {momentum:G3} GeV/c";
            FireRun.Start(what, () => Collect(FireGun, replaceOnFire));
        }

        // The events a firing added to the player.
        // (<paramref name="inPlace"/>: those kept before are forgotten once the new ones are there.)
        private static (List<Physics.Event> Made, string Problem) Collect(Action fire, bool inPlace = false)
        {
            var before = new HashSet<Physics.Event>(EventPlayer.Events);
            fire();
            var made = new List<Physics.Event>();
            foreach (Physics.Event one in EventPlayer.Events)
                if (!before.Contains(one)) made.Add(one);
            // in place of the gun's own events: what was read from a file is another list
            before.RemoveWhere(one => !FireRun.OfTheGun(one));
            if (inPlace && made.Count > 0 && before.Count > 0) EventPlayer.Remove(before);
            return (made, made.Count == 0 ? "The gun made no event." : null);
        }

        private static readonly HashSet<string> logsClosed = new HashSet<string>();
        private static Vector2[] logScrolls = new Vector2[3];
        // made once (a style is an object the editor then has to collect); the title's colour is set per stage
        private static GUIStyle stepTitle, logText;

        // What the last Fire or Read did at one step, in its stage's colour (the one of the legend and of
        // the events' badges): what came of it and its log. The heading is drawn over the first step only.
        private static void StepLog(FireRun.Step step, int k, bool heading = true)
        {
            if (FireRun.Generation.State == FireRun.State.Idle) return;
            EditorGUILayout.Space(4);
            bool read = FireRun.FromFile;
            if (heading) PanelStyle.Group(read ? "The last read" : "The last Fire");
            {
                // a stage that did not come (not run, none in the file) is grey: only what was made has its colour
                bool skipped = step.State == FireRun.State.Skipped;
                Color colour = skipped ? PanelStyle.Grey : StageColours.Key(step.Stage);
                Color text = PanelStyle.Readable(colour);
                string mark, state;
                switch (step.State)
                {
                    case FireRun.State.Running: mark = "…"; state = read ? "reading" : "running"; break;
                    case FireRun.State.Done: mark = "✓"; state = read ? "read" : "done"; break;
                    case FireRun.State.Failed: mark = "✗"; state = "failed"; break;
                    case FireRun.State.Skipped: mark = "–"; state = !read ? "not run" : FireRun.Generation.State == FireRun.State.Done ? "none in the file" : "not read"; break;
                    default: mark = "·"; state = "waiting"; break;
                }
                Rect box = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                if (UnityEngine.Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(box, new Color(colour.r, colour.g, colour.b, step.Stage == Stage.Reconstruction && !skipped ? 0.16f : 0.08f));
                    EditorGUI.DrawRect(new Rect(box.x, box.y, 3f, box.height), colour);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(4);
                    if (stepTitle == null) stepTitle = new GUIStyle(EditorStyles.boldLabel);
                    stepTitle.normal.textColor = text;
                    GUILayout.Label($"{mark}  {step.Name}", stepTitle, GUILayout.ExpandWidth(false));
                    // a read's time is the one its own line gives (the file's events read in so long): said once
                    string took = state + (step.Seconds > 0.05 && !read ? $", {step.Seconds:F1} s" : "");
                    if (step.State == FireRun.State.Failed) PanelStyle.Status(took, PanelStyle.Red, null, GUILayout.ExpandWidth(false));
                    else PanelStyle.InlineNote(took, GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                }
                if (!string.IsNullOrEmpty(step.Summary))
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(8);
                        PanelStyle.Note(step.Summary);
                    }
                if (!string.IsNullOrEmpty(step.Log))
                {
                    bool open = !logsClosed.Contains(step.Name);
                    bool now = EditorGUILayout.Foldout(open, "Log", true, PanelStyle.SubFoldout);
                    if (now != open) { if (now) logsClosed.Remove(step.Name); else logsClosed.Add(step.Name); }
                    if (now)
                    {
                        if (logText == null) logText = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, richText = false };
                        float width = PanelStyle.LineWidth - 30f;
                        float tall = logText.CalcHeight(new GUIContent(step.Log), width);
                        logScrolls[k] = EditorGUILayout.BeginScrollView(logScrolls[k], GUILayout.Height(Mathf.Min(tall + 6f, 180f)));
                        EditorGUILayout.SelectableLabel(step.Log, logText, GUILayout.Height(tall), GUILayout.Width(width));
                        EditorGUILayout.EndScrollView();
                    }
                }
                EditorGUILayout.EndVertical();
            }
            if (FireRun.Running) RootViewWindow.RepaintAll();
        }

        // The gun's Fire: as many events as asked, each of its particles spread about where it is aimed.
        private void FireGun()
        {
            // (with the simulation's seed at 0, random: the spread is drawn afresh too)
            var random = Geant4Tools.Settings.Seed == 0 ? new System.Random() : new System.Random(seed++);
            var vertex = new Vec3(vertexCm.x, vertexCm.y, vertexCm.z);
            int first = EventPlayer.Events.Count;
            for (int n = 0; n < events; n++)
            {
                var shots = new List<Shot>();
                // Every particle, a single one too, is spread about where it is aimed (not at all with a spread of 0).
                bool spreading = spread > 0f;
                for (int i = 0; i < count; i++)
                {
                    double dTheta = spreading ? (random.NextDouble() * 2 - 1) * spread : 0;
                    double dPhi = spreading ? (random.NextDouble() * 2 - 1) * spread : 0;
                    shots.Add(EventTools.ShotOf(pdg, momentum, Mathf.Clamp((float)(theta + dTheta), 0.5f, 179.5f), phi + dPhi, vertex));
                }
                EventTools.Fire(shots, Field, false);
            }
            // Several were made: begin with the first of them.
            if (events > 1) EventPlayer.Show(Mathf.Min(first, EventPlayer.Events.Count - 1));
            EventTools.Play();
        }

        private void FireOneOfEach()
        {
            var shots = new List<Shot>();
            var vertex = new Vec3(vertexCm.x, vertexCm.y, vertexCm.z);
            int n = 0;
            foreach (int code in Common)
                if (EventTools.Particle(code) != null) n++;
            int k = 0;
            foreach (int code in Common)
            {
                if (EventTools.Particle(code) == null) continue;
                shots.Add(EventTools.ShotOf(code, momentum, theta, -180.0 + 360.0 * k / n, vertex));
                k++;
            }
            EventTools.Fire(shots, Field);
        }
    }
}
