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
    // which is a file's own or the experiment's, run here. Read takes a file's entries as they are; Fire
    // runs the gun and what simulates it. Both stay at the top of the ROOT Viewer; what they take from is
    // set in its Sources: Event file, Gun, Geant4.
    public sealed partial class EventsWindow
    {
        /// <summary>Viewer > Event file: the file Read takes from and which of its entries; what it holds, behind Expand.</summary>
        internal void EventFilePage()
        {
            if (RootViewWindow.Everyday) EventFileRows();
            if (RootViewWindow.More) EventFileMore();
        }

        /// <summary>Viewer > Gun: what Fire shoots, how many events, what simulates them; the rest of its aim behind Expand.</summary>
        internal void GunPage()
        {
            if (RootViewWindow.Everyday)
            {
                GunSection();
                events = EditorGUILayout.IntSlider(new GUIContent("Events per Fire", "How many events one Fire makes: each is kept and can be played again."), events, 1, 50);
                SimulatedByRow();
                if (GunSimulatedBy == SimulatedBy.ScoringSurfaces) ScoringSection();
            }
            if (RootViewWindow.More)
            {
                if (!Collisions.On) GunMore();
                BeamsSection(); // drawn for collisions and files read too
            }
        }

        /// <summary>The gun's aim besides its everyday rows: any PDG code, the vertex, the spread, one of each.</summary>
        private void GunMore()
        {
            pdg = EditorGUILayout.IntField(new GUIContent("PDG code", "Any code ROOT's particle table knows: the Particle list holds the common ones."), pdg);
            vertexCm = EditorGUILayout.Vector3Field("Vertex (cm)", vertexCm);
            spread = EditorGUILayout.Slider(new GUIContent("Spread (°)", "Half-width of the spread in both angles: every particle fired, a single one too, goes at random within it about the direction set. 0: exactly where it is aimed."), spread, 0f, 90f);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(BusyWith != null || EventTools.Particles.Count == 0))
                    if (GUILayout.Button(new GUIContent("Fire one of each", "One event with one of each common particle, fanned in azimuth at this momentum and polar angle; then simulated as Fire is."), GUILayout.ExpandWidth(false)))
                    {
                        generateFrom = 0;
                        TopLine.Clear();
                        AimGun();
                        FireRun.Start("One of each", () => Collect(FireOneOfEach, replaceOnFire));
                    }
                GUILayout.FlexibleSpace();
            }
        }

        /// <summary>What makes the hits of what the gun fires: Geant4, the gun's own scoring surfaces, or nothing.</summary>
        internal enum SimulatedBy { Geant4, ScoringSurfaces, Nothing }

        /// <summary>The gun's choice of what simulates what it fires (kept with Fire's settings).</summary>
        internal static SimulatedBy GunSimulatedBy
        {
            get => GunSimulatesNot ? (Kept.ScoreSurfaces ? SimulatedBy.ScoringSurfaces : SimulatedBy.Nothing) : SimulatedBy.Geant4;
            set
            {
                Kept.Simulate = (int)(value == SimulatedBy.Geant4 ? FireRun.SimulationFrom.Here : FireRun.SimulationFrom.None);
                if (value != SimulatedBy.Geant4) Kept.ScoreSurfaces = value == SimulatedBy.ScoringSurfaces;
            }
        }

        /// <summary>That choice in a word or two, for the summaries: "Geant4", "scoring surfaces", "nothing".</summary>
        internal static string SimulatedByWord => GunSimulatedBy == SimulatedBy.Geant4 ? "Geant4" : GunSimulatedBy == SimulatedBy.ScoringSurfaces ? "scoring surfaces" : "nothing";

        // The gun scores its surfaces only when they are what simulates it (with Geant4 they are not used).
        private static void AimGun() => EventTools.Gun.Score = GunSimulatedBy == SimulatedBy.ScoringSurfaces;

        private static void SimulatedByRow()
        {
            SimulatedBy now = GunSimulatedBy;
            PanelStyle.Pills(new GUIContent("Simulated by", "What makes the hits of what the gun fires. (Files of other simulators are read: " + Where.ViewerEventFile + ".)"), new List<PanelStyle.Pill>
            {
                PanelStyle.Pill.Switch("Geant4", "Run here: Geant4 takes what the gun fires through the geometry and field shown, and its hits come back with it (" + Where.ViewerGeant4 + ").", now == SimulatedBy.Geant4, () => GunSimulatedBy = SimulatedBy.Geant4),
                PanelStyle.Pill.Switch("Scoring surfaces", "No simulation: cylinders and disks of your own record where the particles cross them, each crossing a hit (position and time, no energy). Quick, and no Geant4 needed.", now == SimulatedBy.ScoringSurfaces, () => GunSimulatedBy = SimulatedBy.ScoringSurfaces),
                PanelStyle.Pill.Switch("Nothing", "The particles as generated, traced through the field with nothing in their way: no hits.", now == SimulatedBy.Nothing, () => GunSimulatedBy = SimulatedBy.Nothing),
            });
            if (now == SimulatedBy.Geant4)
            {
                string cannot = FireRun.SimulationUnavailable;
                if (cannot != null) PanelStyle.Warning("Geant4 is not ready: " + Where.ViewerGeant4 + ".", cannot);
                else if (EventTools.Gun.Surfaces.Exists(surface => surface != null && surface.On))
                    PanelStyle.Note("Scoring surfaces are not used with Geant4.", "Geant4 leaves its own hits in the detector's parts; the surfaces score only what is fired with Scoring surfaces chosen.");
            }
            else if (now == SimulatedBy.Nothing)
                PanelStyle.Note("Fire's events are their generation alone: no hits.", "The particles as generated, traced through the field with nothing in their way. A fired event that is kept can still be simulated: pick it in " + Where.ViewerEvents + ", then Simulate.");
        }

        /// <summary>Viewer > Geant4: whether it is ready, its physics list, seed and threads; the rest behind Expand.</summary>
        internal void Geant4Page()
        {
            Tool tool = Geant4Tools.Geant4;
            string unavailable = Geant4Tools.Unavailable;
            bool buildable = tool != null && tool.Found && Geant4Tools.HasGdml;
            if (RootViewWindow.Everyday)
            {
                if (GunSimulatedBy != SimulatedBy.Geant4)
                    PanelStyle.Note("Not used now: the gun's events are simulated by " + SimulatedByWord + " (" + Where.ViewerGun + ").");
                ReadyRow(tool, unavailable, buildable);
            }
            if (unavailable != null)
            {
                // nothing to set before Geant4 can run, but where it is found: every day when none usable is,
                // behind Expand when only its bridge is missing
                if (buildable ? RootViewWindow.More : RootViewWindow.Everyday) Geant4ConfigRow(tool);
                return;
            }
            ToolchainSettings.SavedGeant4 g4 = Geant4Tools.Settings;
            EditorGUI.BeginChangeCheck();
            if (RootViewWindow.Everyday)
            {
                List<string> lists = Geant4Tools.PhysicsLists;
                int list = Mathf.Max(0, lists.IndexOf(g4.PhysicsList));
                g4.PhysicsList = lists[EditorGUILayout.Popup(new GUIContent("Physics list", "Geant4's reference physics lists, as this Geant4 offers them."), list, lists.ToArray())];
                g4.Seed = Math.Max(0L, EditorGUILayout.LongField(new GUIContent("Seed", "0: random, a seed drawn afresh for every run (and for the gun's spread). Otherwise the next run's seed: it moves on by one with every run, so the same particles fired again give another event. Put a seed back to have its events again: the same seed, geometry, field and particles give the same events."), g4.Seed));
                g4.Threads = EditorGUILayout.Popup(new GUIContent("Threads", "How many events run at once, each on a thread of its own: all the cores, or so many. Another number starts Geant4 afresh."), Mathf.Clamp(g4.Threads, 0, ThreadChoices.Length - 1), ThreadChoices);
            }
            if (RootViewWindow.More)
            {
                g4.MinKineticMeV = EditorGUILayout.DoubleField(new GUIContent("Threshold (MeV)", "Secondaries born with less kinetic energy than this are not kept as particles with tracks; what they deposit still is, under the particle they came from."), g4.MinKineticMeV);
                g4.MaxTimeNs = EditorGUILayout.DoubleField(new GUIContent("Follow up to (ns)", "Nothing is followed beyond this time: a neutron wandering for microseconds would stretch the event's clock a thousandfold. 0: no end."), g4.MaxTimeNs);
                g4.WithoutHidden = EditorGUILayout.Toggle(new GUIContent("Skip hidden parts", "Parts hidden in the scene are left out of what is simulated: what you see is what is there."), g4.WithoutHidden);
            }
            if (EditorGUI.EndChangeCheck()) Geant4Tools.KeepSettings();
            if (RootViewWindow.More) Geant4ConfigRow(tool);
        }

        private static string[] threadChoices;

        // "All cores (10)", then 1, 2, … as many as there are cores: the setting's 0 is the first.
        private static string[] ThreadChoices
        {
            get
            {
                int cores = Mathf.Max(1, UnityEngine.SystemInfo.processorCount);
                if (threadChoices != null && threadChoices.Length == cores + 1) return threadChoices;
                threadChoices = new string[cores + 1];
                threadChoices[0] = $"All cores ({cores})";
                for (int n = 1; n <= cores; n++) threadChoices[n] = n.ToString();
                return threadChoices;
            }
        }

        // Whether Geant4 can run, in one row, with the one button that gets it there.
        private static void ReadyRow(Tool tool, string unavailable, bool buildable)
        {
            string version = tool != null && tool.Found ? "Geant4 " + tool.Version : "Geant4";
            if (Geant4Tools.Building)
            {
                PanelStyle.Note("Building the bridge to " + version + "…", "A few minutes; the editor stays usable.");
                return;
            }
            if (unavailable != null)
            {
                if (buildable)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        PanelStyle.Warning(version + " needs its bridge built.", unavailable);
                        if (PanelStyle.RowButton("Build", "Build the bridge to this Geant4: a few minutes, the editor stays usable (" + Where.BuildGeant4Bridge + ").")) Geant4Tools.BuildBridgeInBackground();
                    }
                else PanelStyle.Warning(unavailable);
                if (!string.IsNullOrEmpty(Geant4Tools.BuildFailure)) PanelStyle.Warning("The build failed: its output is in the Console.", Geant4Tools.BuildFailure);
                return;
            }
            if (Geant4Tools.BridgeIsStale)
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.Warning("The bridge to Geant4 is older than the package.", "The package was updated since the bridge was built: what it now asks of the bridge may not be there. Build it again.");
                    if (PanelStyle.RowButton("Rebuild", "Build the bridge to Geant4 again: a few minutes, the editor stays usable.")) Geant4Tools.BuildBridgeInBackground();
                }
            else PanelStyle.Note(version + " ready.", tool != null ? "Found " + tool.FoundVia + ": " + tool.Path : null);
        }

        // Which Geant4: its geant4-config, to use another than the one found.
        private void Geant4ConfigRow(Tool tool)
        {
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
        }

        // The gun: one of the experiment's collisions, or particles of one kind, aimed; how many in an event.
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
                    if (Collisions.Unavailable != null) PanelStyle.Warning(Collisions.Unavailable);
                    else PanelStyle.Note("Each Fire: another collision of " + System.IO.Path.GetFileName(Collisions.File) + ", turned about the beam.",
                        "Which of the file's collisions, and how far it is turned about the beam axis, follow the seed of " + Where.ViewerGeant4 + ": with a seed the same Fire again gives the same collision, and Geant4 moves the seed on after every run; with 0, drawn afresh every time.");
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
                int chosen = codes.IndexOf(pdg);
                // another code, set behind Expand: said in the list as it is
                if (chosen < 0)
                {
                    names.Insert(0, $"{EventTools.Particle(pdg)?.Name ?? "PDG"}   ({pdg})");
                    codes.Insert(0, pdg);
                    chosen = 0;
                }
                int picked = EditorGUILayout.Popup(new GUIContent("Particle", "What the gun fires: the common particles here; any PDG code behind Expand."), chosen, names.ToArray());
                if (picked != chosen) pdg = codes[picked];
            }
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
            else if (Toolchain.BridgeIsBuilt && EventTools.Particles.Count == 0) PanelStyle.Warning(NoParticleTable);
            else if (Toolchain.BridgeIsBuilt) PanelStyle.Warning("No particle has that PDG code.", "Set behind Expand.");
            else PanelStyle.Warning("Particles are not known until the bridge to ROOT is built.", "Built with " + Where.BuildBridge + ".");
            momentum = EditorGUILayout.Slider(new GUIContent("Momentum (GeV/c)", "Of each particle fired."), momentum, 0.05f, 20f);
            theta = EditorGUILayout.Slider(new GUIContent("Polar angle (°)", "From the +z axis. 90 is across the beam."), theta, 0f, 180f);
            phi = EditorGUILayout.Slider(new GUIContent("Azimuth (°)", "About the z axis, from +x toward +y."), phi, -180f, 180f);
            count = EditorGUILayout.IntSlider(new GUIContent("Particles per event", "How many particles an event has, each spread about the direction above (the spread is behind Expand)."), count, 1, 60);
        }


        // The two beams shown coming in to the vertex before the event's particles leave it.
        private void BeamsSection()
        {
            BeamSetup beams = EventTools.Gun.Beams;
            if (Collisions.On)
            {
                // a collision comes with its own beams: how far back they are drawn is all there is to set
                LeadRow(beams);
                return;
            }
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
            }
            LeadRow(beams);
        }

        // How far back the beams are first drawn: those of every event, the gun's, a collision's, a file's.
        private static void LeadRow(BeamSetup beams) =>
            beams.LeadCm = EditorGUILayout.Slider(new GUIContent("Seen from (cm)", "How far before the vertex the beams are first drawn: those of every event, fired, a collision's or read from a file."), (float)beams.LeadCm, 50f, 2000f);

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


        // Whether the gun's events are left unsimulated: its own setting, not FireRun.SimulatedFrom, which
        // answers "the file's own" for as long as a file was the last source.
        private static bool GunSimulatesNot =>
            (FireRun.SimulationFrom)Mathf.Clamp(EventTools.FireSettings.Simulate, 0, 2) == FireRun.SimulationFrom.None;

        /// <summary>Every fired event not yet simulated, in one run: a button, while there are any.</summary>
        private static void SimulateTheRestRow()
        {
            var generatorOnly = new List<Physics.Event>();
            foreach (Physics.Event one in EventPlayer.Events)
                if (FireRun.OfTheGun(one) && CountOf(one, ItemKind.Particle, Stage.Simulation) == 0 && Geant4Tools.HasPrimary(one)) generatorOnly.Add(one);
            if (generatorOnly.Count == 0) return;
            string cannot = FireRun.SimulationUnavailable;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(cannot != null || BusyWith != null))
                    if (GUILayout.Button(new GUIContent($"Simulate {generatorOnly.Count} unsimulated", cannot ?? "Every fired event not yet simulated, in one run of Geant4."), GUILayout.ExpandWidth(false)))
                    {
                        TopLine.Clear();
                        Geant4Tools.Simulate(generatorOnly);
                    }
                GUILayout.FlexibleSpace();
            }
        }

        // The last Geant4 run in a line, all of it on pointing at it. (A failure is said at the top of the Viewer.)
        private static void LastGeant4Line()
        {
            string status = Geant4Tools.Status;
            if (string.IsNullOrEmpty(status) || Geant4Tools.Running || Geant4Tools.LastFailed) return;
            int cut = status.IndexOf(';');
            PanelStyle.Note("Last Geant4 run: " + (cut > 0 ? status.Substring(0, cut) : status), $"{status}\n\nGeant4 {Geant4Tools.Geant4?.Version} ({Geant4Tools.Geant4?.FoundVia}). The generator's particles are sent as they are; the gun's scoring surfaces are not.");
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
            branchesOpen = EditorGUILayout.Foldout(branchesOpen, new GUIContent($"Collections: {list.Count}",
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

        // The file Read takes from: which one, how many of its entries a Read takes and from which, how the last read went.
        private void EventFileRows()
        {
            bool named = !string.IsNullOrEmpty(PodioTools.File);
            switch (PanelStyle.FileRow(new GUIContent("File", "A podio file — EDM4hep (key4hep: ddsim, k4run…) and models built on it — read with ROOT alone, TTree or RNTuple. Each of its collections is read into its own stage."),
                        PodioTools.File ?? string.Empty, named, named && System.IO.File.Exists(PodioTools.File), true, clearable: true))
            {
                case PanelStyle.FileAsked.Choose:
                    string chosen = EditorUtility.OpenFilePanel("A podio file (EDM4hep)", named ? System.IO.Path.GetDirectoryName(PodioTools.File) : string.Empty, "root");
                    if (!string.IsNullOrEmpty(chosen)) ChooseEventFile(chosen);
                    GUIUtility.ExitGUI();
                    break;
                case PanelStyle.FileAsked.Clear:
                    PodioTools.Choose(null);
                    GUIUtility.ExitGUI();
                    break;
            }
            if (!named) return;
            // What the file holds is asked as soon as it is named (once per file; after a reload too).
            if (PodioTools.Holds == null && !PodioTools.LastFailed && !PodioTools.Reading && askedWhatItHolds != PodioTools.File)
            {
                askedWhatItHolds = PodioTools.File;
                PodioTools.Choose(PodioTools.File);
            }
            long entries = Entries;
            const string ReadTip = "One Read takes this many entries of the file, from this one on (counted from 0; with a selection, the first kept entry from there). It moves on by the entries read.";
            using (new EditorGUILayout.HorizontalScope())
            {
                if (entries > 0 && generationEntry >= entries)
                {
                    PanelStyle.InlineNote(new GUIContent($"All {entries:N0} entries read.", "Read takes the next entries of the file: there are none after the last."), GUILayout.MinWidth(0));
                    GUILayout.FlexibleSpace();
                    if (PanelStyle.RowButton("From 0", "Read the file again from its first entry.")) generationEntry = 0;
                }
                else
                {
                    GUILayout.Label(new GUIContent("Next", ReadTip), GUILayout.ExpandWidth(false));
                    readEvents = Mathf.Clamp(EditorGUILayout.IntField(readEvents, GUILayout.Width(34)), 1, 50);
                    GUILayout.Label(new GUIContent(readEvents == 1 ? "entry from" : "entries from", ReadTip), GUILayout.ExpandWidth(false));
                    long from = Math.Max(0, EditorGUILayout.LongField(generationEntry, GUILayout.Width(52)));
                    generationEntry = entries > 0 ? Math.Min(from, entries - 1) : from;
                    if (entries > 0) GUILayout.Label(new GUIContent($"of {entries:N0}", ReadTip), GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                }
            }
            if (PodioTools.Reading)
            {
                RootViewWindow.RepaintAll(); // (what is read is said at the top of the Viewer)
                return;
            }
            if (string.IsNullOrEmpty(PodioTools.Status)) return;
            if (PodioTools.LastFailed)
            {
                PanelStyle.Warning(PodioTools.Status);
                if (PodioTools.Holds == null && GUILayout.Button(new GUIContent("Ask again what it holds", "Read the list of its collections again."), GUILayout.ExpandWidth(false))) PodioTools.Choose(PodioTools.File);
                return;
            }
            // what it says first, and all of it on pointing
            int cut = PodioTools.Status.IndexOf(':');
            PanelStyle.Note(cut > 0 ? PodioTools.Status.Substring(0, cut) : PodioTools.Status, PodioTools.Status);
        }

        /// <summary>How many entries the event file holds, as it says; 0 before that is known.</summary>
        internal static long Entries => PodioTools.Holds != null ? PodioTools.Holds.Value<long>("entries") : 0;

        /// <summary>Another event file to read from: what it holds is asked, and Read begins at its first entry.</summary>
        internal void ChooseEventFile(string path)
        {
            PodioTools.Choose(path);
            generationEntry = 0;
        }

        // What the file holds besides: which of its entries are read, its collections by stage, types it does not know.
        private void EventFileMore()
        {
            if (string.IsNullOrEmpty(PodioTools.File)) return;
            string example = PodioTools.ExampleSelection();
            string whereTip = "Which entries Read takes: an RDataFrame expression on the file's own columns — a collection's field is an array per event. " +
                (example.Length > 0 ? "For example  " + example + "  . " : "") +
                "Sum(), Max(), abs(), size() and the rest of ROOT's RVec functions are there. Empty: every entry.";
            // its words on a line of their own: in the labels' column they were cut at a docked window's width
            EditorGUILayout.LabelField(new GUIContent("Read only entries where", whereTip));
            using (new EditorGUILayout.HorizontalScope())
            {
                string where = EditorGUILayout.DelayedTextField(GUIContent.none, PodioTools.Where, GUILayout.MinWidth(40));
                if (where != PodioTools.Where) PodioTools.Where = where;
                using (new EditorGUI.DisabledScope(PodioTools.Reading || string.IsNullOrWhiteSpace(PodioTools.Where)))
                    if (PanelStyle.RowButton("Count", "How many entries the selection keeps (ROOT's RDataFrame over the whole file).")) PodioTools.Select();
            }
            BranchesByStage(PodioTools.Holds);
            // Types of the file's own data model that RootView does not know: the user says what each is read as.
            IReadOnlyList<string> unknown = PodioTools.UnknownTypes;
            if (unknown.Count == 0) return;
            typesOpen = EditorGUILayout.Foldout(typesOpen, new GUIContent($"Types not known: {unknown.Count}",
                "Types of this file's data model that neither RootView nor the experiment's event display knows. " + "An experiment's own types on top of EDM4hep. Choose the EDM4hep kind whose fields a type has, and it is read as that from now on (kept in UserSettings/RootView-podio-types.json, which can be shared). Other: left alone."), true, PanelStyle.SubFoldout);
            if (!typesOpen) return;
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

        // ---- Fire: generation, simulation, reconstruction ------------------------------------------


        /// <summary>Read… with no event file chosen: one is asked for, then its first entries are read.</summary>
        internal void ReadAsked()
        {
            string chosen = EditorUtility.OpenFilePanel("A podio file (EDM4hep)", string.Empty, "root");
            if (string.IsNullOrEmpty(chosen)) return;
            ChooseEventFile(chosen);
            if (PodioTools.Holds != null) ReadNow();
            else RootWindow.Open(RootWindow.Section.EventFile); // why it cannot be read, under the file
        }

        /// <summary>What Read does now, for its tooltip.</summary>
        internal string ReadTip
        {
            get
            {
                if (string.IsNullOrEmpty(PodioTools.File)) return "Choose an event file (podio: EDM4hep and models built on it), then read its first entries.";
                return $"The next {readEvents} entr" + (readEvents == 1 ? "y" : "ies") + $" of {System.IO.Path.GetFileName(PodioTools.File)}, from entry {generationEntry}, as the file has them (" + Where.ViewerEventFile + ").";
            }
        }

        /// <summary>Read's label: "Read", "Read 5"; "Read…" with no event file, when it asks for one first.</summary>
        internal string ReadLabel => string.IsNullOrEmpty(PodioTools.File) ? "Read…" : readEvents > 1 ? $"Read {readEvents}" : "Read";

        /// <summary>Fire's label: "Fire", "Fire 10".</summary>
        internal string FireGunLabel => events > 1 ? $"Fire {events}" : "Fire";

        /// <summary>The label of the button of the Scene view's Events panel: Read or Fire, from the last source used.</summary>
        internal string FireLabel => generateFrom == 1 ? ReadLabel : FireGunLabel;

        /// <summary>Whether there is something to generate from: an event file, or the gun's particle (or a collision).</summary>
        internal bool CanFire => generateFrom == 1 ? !string.IsNullOrEmpty(PodioTools.File) : Collisions.On ? Collisions.Unavailable == null : EventTools.Particle(pdg) != null;

        /// <summary>What Read and Fire wait for, in a few words ("a run is going on."); null when nothing runs.</summary>
        internal static string BusyWith =>
            FireRun.Running || Geant4Tools.Running ? "a run is going on." :
            PodioTools.Reading ? "an event file is being read." :
            EventDisplayRun.Running ? "a reconstruction is running." :
            PodioWriter.Writing ? "events are being written." : null;

        /// <summary>
        /// Why Read (source 1) or Fire (source 0) cannot be pressed now, in a line for its tooltip; null when
        /// it can. (Read with no event file chosen can: it asks for one.)
        /// </summary>
        internal string Blocked(int source)
        {
            string busy = BusyWith;
            if (busy != null) return "Busy: " + busy;
            if (!Toolchain.BridgeIsBuilt) return "The bridge to ROOT is not built yet (" + Where.BuildBridge + ").";
            if (source == 1)
            {
                if (string.IsNullOrEmpty(PodioTools.File)) return null;
                long entries = Entries;
                return entries > 0 && generationEntry >= entries ? $"Every entry of {System.IO.Path.GetFileName(PodioTools.File)} is read: From 0, in " + Where.ViewerEventFile + ", reads it again." : null;
            }
            if (Collisions.On) return Collisions.Unavailable;
            // A particle known without ROOT's table (a nucleus, the optical photon) is fired all the same.
            if (EventTools.Particle(pdg) != null) return null;
            return EventTools.Particles.Count == 0 ? NoParticleTable : "The gun has no particle with that PDG code (" + Where.ViewerGun + ").";
        }

        // Why the gun knows no particle while the bridge is built: the bridge gave no particle table, and why.
        private static string NoParticleTable =>
            !Toolchain.BridgeSupports("pdg")
                ? "The bridge to ROOT does not answer, or was built before it could give the particle table: " + Where.BuildBridge + "."
                : Toolchain.BridgeHas("pdg")
                    ? "The bridge gave no particle table: " + (EventTools.ParticlesFailure ?? "the table it gave was empty").TrimEnd('.') + ". It is asked again after " + Where.ReportToConsole + "."
                    : "This ROOT has no particle table (its EG library): the gun knows nuclei and the optical photon only.";

        /// <summary>Why the Scene view's Read or Fire (the last source used) cannot be pressed now; null when it can.</summary>
        internal string FireBlocked =>
            generateFrom == 1 && string.IsNullOrEmpty(PodioTools.File) ? (BusyWith != null ? "Busy: " + BusyWith : "No event file is chosen (" + Where.ViewerEventFile + ").") : Blocked(generateFrom);

        /// <summary>Read or Fire from the last source used (the Scene view's Events panel).</summary>
        internal void FireNow()
        {
            if (FireBlocked != null || !CanFire) return;
            FireFrom(generateFrom);
        }

        /// <summary>Read: the next entries of the event file, as the file has them.</summary>
        internal void ReadNow() => FireFrom(1);

        /// <summary>Fire: new events from the particle gun, simulated as the Gun section says.</summary>
        internal void FireNowFromGun() => FireFrom(0);

        // Read (1) or Fire (0).
        private void FireFrom(int source)
        {
            if (Blocked(source) != null) return;
            generateFrom = source;
            if (!CanFire) return;
            TopLine.Clear();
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
            AimGun();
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
            // (While a Fire runs the windows are repainted ten times a second by RootViewRepaints: not from each pass.)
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
