using System;
using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    // Where events come from: the particle gun with its beams and scoring surfaces, the event file, the simulation (Geant4, or an npsim or ddsim), and Fire, which generates and simulates.
    public sealed partial class EventsWindow
    {
        // The gun: one kind of particle, aimed, through the field; the beams and scoring surfaces with it.
        internal void GunSection()
        {
            PanelStyle.Header("Particle gun", "The generator stage made by hand: what a particle of that momentum does in that field with nothing in its way.");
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
            else PanelStyle.Note(Toolchain.BridgeIsBuilt ? "No particle has that PDG code." : "Particles are not known until the bridge to ROOT is built.", Where.BuildBridge);
            momentum = EditorGUILayout.Slider("Momentum (GeV/c)", momentum, 0.05f, 20f);
            theta = EditorGUILayout.Slider(new GUIContent("Polar angle (°)", "From the +z axis. 90 is across the beam."), theta, 0f, 180f);
            phi = EditorGUILayout.Slider(new GUIContent("Azimuth (°)", "About the z axis, from +x toward +y."), phi, -180f, 180f);
            vertexCm = EditorGUILayout.Vector3Field("Vertex (cm)", vertexCm);
            count = EditorGUILayout.IntSlider(new GUIContent("How many", "How many particles an event has, each spread about the direction above."), count, 1, 60);
            spread = EditorGUILayout.Slider(new GUIContent("Spread (°)", "Half-width of the spread in both angles: every particle fired, a single one too, goes at random within it about the direction above. 0: exactly where it is aimed."), spread, 0f, 90f);

            BeamsSection();
            ScoringSection();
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
                pdg = EditorGUILayout.DelayedIntField(pdg, GUILayout.Width(70));
                ParticleInfo info = EventTools.Particle(pdg);
                GUILayout.Label(info != null ? info.Name : "unknown", EditorStyles.miniLabel, GUILayout.Width(64));
                if (info != null && (pdg != was || charge != info.Charge || mass != info.Mass))
                {
                    charge = info.Charge;
                    mass = info.Mass;
                }
                energy = EditorGUILayout.DoubleField(energy, GUILayout.MinWidth(50));
                GUILayout.Label("GeV", GUILayout.Width(28));
            }
        }

        // Surfaces that score where the gun's particles cross them: hits without a simulation.
        private void ScoringSection()
        {
            List<ScoringSurface> surfaces = EventTools.Gun.Surfaces;
            int on = 0;
            foreach (ScoringSurface surface in surfaces)
                if (surface != null && surface.On) on++;
            showScoring = EditorGUILayout.Foldout(showScoring, new GUIContent(surfaces.Count == 0 ? "Scoring surfaces: none" : $"Scoring surfaces: {on} of {surfaces.Count} on",
                "Cylinders about the beam and disks across it that record where the gun's particles cross them. Each crossing is a hit: position and time, no energy (there is no material). Applies to what is fired next."), true, PanelStyle.SubFoldout);
            if (!showScoring) return;
            int remove = -1;
            for (int i = 0; i < surfaces.Count; i++)
            {
                ScoringSurface surface = surfaces[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    surface.On = GUILayout.Toggle(surface.On, GUIContent.none, GUILayout.Width(16));
                    surface.Name = EditorGUILayout.TextField(surface.Name, GUILayout.Width(74));
                    surface.Shape = (ScoringShape)EditorGUILayout.EnumPopup(surface.Shape, GUILayout.Width(74));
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
                    GUILayout.Label("cm", EditorStyles.miniLabel, GUILayout.Width(18));
                    if (GUILayout.Button("−", EditorStyles.miniButton, GUILayout.Width(20))) remove = i;
                }
            }
            if (remove >= 0) surfaces.RemoveAt(remove);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(16);
                if (GUILayout.Button("+ cylinder", EditorStyles.miniButton, GUILayout.Width(74))) surfaces.Add(ScoringSurface.Cylinder("layer " + (surfaces.Count + 1), 50, 100));
                if (GUILayout.Button("+ disk", EditorStyles.miniButton, GUILayout.Width(56))) surfaces.Add(ScoringSurface.Disk("disk " + (surfaces.Count + 1), 120, 60));
                if (GUILayout.Button(new GUIContent("Example tracker", "Four barrel layers out to 70 cm and two disks each side: something to try hits and plots on."), EditorStyles.miniButton, GUILayout.Width(104)))
                {
                    surfaces.Clear();
                    surfaces.AddRange(ScoringSurface.Example());
                }
            }
        }


        // Geant4: the same particles sent through the detector as it stands, material and all.
        internal void Geant4Section()
        {
            PanelStyle.Header("Simulation", "Simulate the generator's particles in the detector that is shown — with the changes made to it — in the field in use. What comes back is played, filtered and plotted beside the theory.");
            // Which simulation: RootView's own Geant4 run, or the user's npsim (an option, never installed here).
            {
                ToolchainSettings.SavedGeant4 chosen = Geant4Tools.Settings;
                string[] simulators = { "Geant4", "npsim", "ddsim" };
                int was = chosen.Simulator == "ddsim" ? 2 : Geant4Tools.UsesNpsim ? 1 : 0;
                int now = EditorGUILayout.Popup(new GUIContent("Simulator", "RootView's own run of the discovered Geant4 on the geometry as it is shown (with your changes), or an npsim or ddsim you already have — on PATH, or given below. RootView installs none of them."), was, simulators);
                if (now != was)
                {
                    chosen.Simulator = now == 2 ? "ddsim" : now == 1 ? "npsim" : "geant4";
                    Geant4Tools.KeepSettings();
                    npsimPath = null;
                }
                if (Geant4Tools.UsesNpsim)
                {
                    NpsimSettings(chosen);
                    return;
                }
            }
            Tool tool = Geant4Tools.Geant4;
            string unavailable = Geant4Tools.Unavailable;
            if (unavailable != null)
            {
                EditorGUILayout.HelpBox(unavailable, MessageType.Info);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (geant4Config == null) geant4Config = tool != null && tool.Found ? tool.Path : string.Empty;
                    geant4Config = EditorGUILayout.TextField(new GUIContent("geant4-config", "The geant4-config of the Geant4 to use. Kept with your settings, not with the project."), geant4Config);
                    if (GUILayout.Button("Use", GUILayout.Width(40)))
                    {
                        Geant4Tools.UseGeant4(geant4Config);
                        geant4Config = null;
                    }
                }
                if (Geant4Tools.Building) PanelStyle.Note("Building the bridge to Geant4… (a few minutes; the editor stays usable)");
                else if (tool != null && tool.Found && Geant4Tools.HasGdml && GUILayout.Button($"Build the bridge to Geant4 {tool.Version}", GUILayout.Width(260)))
                    Geant4Tools.BuildBridgeInBackground();
                if (!Geant4Tools.Building && !string.IsNullOrEmpty(Geant4Tools.BuildFailure)) EditorGUILayout.HelpBox("The build failed; its output is in the Console.", MessageType.Warning);
                return;
            }

            if (Geant4Tools.Building) PanelStyle.Note("Building the bridge to Geant4… (a few minutes; the editor stays usable)");
            else if (Geant4Tools.BridgeIsStale)
                using (new EditorGUILayout.HorizontalScope())
                {
                    PanelStyle.Note("The bridge to Geant4 is older than the package.", "The package was updated since the bridge was built: what it now asks of the bridge may not be there. Build it again.");
                    if (GUILayout.Button("Rebuild", EditorStyles.miniButton, GUILayout.ExpandWidth(false))) Geant4Tools.BuildBridgeInBackground();
                }
            ToolchainSettings.SavedGeant4 g4 = Geant4Tools.Settings;
            EditorGUI.BeginChangeCheck();
            List<string> lists = Geant4Tools.PhysicsLists;
            int list = Mathf.Max(0, lists.IndexOf(g4.PhysicsList));
            g4.PhysicsList = lists[EditorGUILayout.Popup(new GUIContent("Physics list", "Geant4's reference physics lists, as this Geant4 offers them."), list, lists.ToArray())];
            g4.MinKineticMeV = EditorGUILayout.DoubleField(new GUIContent("Record above (MeV)", "Secondaries born with less kinetic energy than this are not kept as particles with tracks; what they deposit still is, under the particle they came from."), g4.MinKineticMeV);
            g4.MaxTimeNs = EditorGUILayout.DoubleField(new GUIContent("Follow up to (ns)", "Nothing is followed beyond this time: a neutron wandering for microseconds would stretch the event's clock a thousandfold. 0: no end."), g4.MaxTimeNs);
            g4.Seed = Math.Max(0L, EditorGUILayout.LongField(new GUIContent("Seed", "0: random, a seed drawn afresh for every run (and for the gun's spread). Otherwise the next run's seed: it moves on by one with every run, so the same particles fired again give another event. Put a seed back to have its events again: the same seed, geometry, field and particles give the same events."), g4.Seed));
            g4.Threads = EditorGUILayout.IntSlider(new GUIContent("Threads", $"Events run in parallel on this many threads (0: one for each core, {UnityEngine.SystemInfo.processorCount} here). Several events go at once; one event stays on one thread. Another number starts Geant4 afresh."), g4.Threads, 0, Mathf.Max(1, UnityEngine.SystemInfo.processorCount));
            g4.WithoutHidden = EditorGUILayout.Toggle(new GUIContent("Without hidden parts", "Parts hidden in the scene are left out of what is simulated: what you see is what is there."), g4.WithoutHidden);
            if (EditorGUI.EndChangeCheck()) Geant4Tools.KeepSettings();

            Physics.Event shown = EventQueue.Current;
            int primaries = Geant4Tools.Primaries(shown).Count;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(Geant4Tools.Running || primaries == 0))
                    if (GUILayout.Button(new GUIContent("Fire again", "The event shown fired again: its generator particles, through Geant4. The event then holds both — generation and simulation — drawn together."), GUILayout.ExpandWidth(false)))
                        Geant4Tools.Simulate(new[] { shown });
                var generatorOnly = new List<Physics.Event>();
                foreach (Physics.Event one in EventPlayer.Events)
                    if (one.Count(ItemKind.Particle, Stage.Simulation) == 0 && Geant4Tools.Primaries(one).Count > 0) generatorOnly.Add(one);
                using (new EditorGUI.DisabledScope(Geant4Tools.Running || generatorOnly.Count == 0))
                    if (GUILayout.Button(new GUIContent($"Fire {generatorOnly.Count} unsimulated", "Every kept event that has no simulation yet, in one run."), GUILayout.ExpandWidth(false)))
                        Geant4Tools.Simulate(generatorOnly);
            }
            if (Geant4Tools.Running)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect bar = EditorGUILayout.GetControlRect(false, 16f);
                    EditorGUI.ProgressBar(bar, (float)(Geant4Tools.RunningFor % 4.0 / 4.0), $"Geant4 running… {Geant4Tools.RunningFor:F0} s");
                    using (new EditorGUI.DisabledScope(!Geant4Tools.CanStop))
                        if (GUILayout.Button(new GUIContent("Stop", "Stop this run: its events stay as generated, without a simulation, and Geant4 starts afresh at the next."), EditorStyles.miniButton, GUILayout.Width(44))) Geant4Tools.Stop();
                }
                RootWindow.RepaintShown();
            }
            // the last run in a line (all of it on pointing at it, and in Generation's log); a failure in full
            string status = Geant4Tools.Status;
            if (!string.IsNullOrEmpty(status))
            {
                if (Geant4Tools.LastFailed) EditorGUILayout.HelpBox(status, MessageType.Warning);
                else
                {
                    int cut = status.IndexOf(';');
                    PanelStyle.Note("Last run: " + (cut > 0 ? status.Substring(0, cut) : status), $"{status}\n\nGeant4 {Geant4Tools.Geant4.Version} ({Geant4Tools.Geant4.FoundVia}). The generator's particles are sent as they are; the gun's scoring surfaces are not.");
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
        private static bool branchesOpen;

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
                float room = EditorGUIUtility.currentViewWidth - 40f, used = 0;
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

        internal void EventFileSection()
        {
            PanelStyle.Header("Event file", "Events from a podio file — EDM4hep (key4hep: npsim, ddsim, k4run…) and models built on it — read with ROOT alone, TTree or RNTuple. Generator and simulated particles, simulated and reconstructed hits, clusters, reconstructed tracks and the links between truth and reconstruction: each under its own stage.", first: true);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("File"), new GUIContent(string.IsNullOrEmpty(PodioTools.File) ? "none chosen" : System.IO.Path.GetFileName(PodioTools.File), PodioTools.File ?? string.Empty));
                if (GUILayout.Button("Choose…", GUILayout.Width(80)))
                {
                    string chosen = EditorUtility.OpenFilePanel("A podio file (EDM4hep)", string.IsNullOrEmpty(PodioTools.File) ? string.Empty : System.IO.Path.GetDirectoryName(PodioTools.File), "root");
                    if (!string.IsNullOrEmpty(chosen)) PodioTools.Choose(chosen);
                }
            }
            if (string.IsNullOrEmpty(PodioTools.File)) return;
            // What the file holds is asked as soon as it is named (once per file; after a reload too).
            if (PodioTools.Holds == null && !PodioTools.LastFailed && !PodioTools.Reading && askedWhatItHolds != PodioTools.File)
            {
                askedWhatItHolds = PodioTools.File;
                PodioTools.Choose(PodioTools.File);
            }
            if (PodioTools.Holds == null && PodioTools.LastFailed && GUILayout.Button("Ask again what it holds", GUILayout.Width(170))) PodioTools.Choose(PodioTools.File);
            long entries = PodioTools.Holds != null ? PodioTools.Holds.Value<long>("entries") : 0;
            BranchesByStage(PodioTools.Holds);
            // Types of the file's own data model that RootView does not know: the user says what each is read as.
            IReadOnlyList<string> unknown = PodioTools.UnknownTypes;
            if (unknown.Count > 0)
            {
                PanelStyle.Note($"{unknown.Count} type" + (unknown.Count == 1 ? "" : "s") + " of this file's data model RootView does not know — read each as:",
                    "An experiment's own types on top of EDM4hep. Choose the EDM4hep kind whose fields a type has, and it is read as that from now on (kept in UserSettings/RootView-podio-types.json, which can be shared). Other: left alone.");
                foreach (string type in unknown)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(16);
                        GUILayout.Label(type, EditorStyles.miniLabel, GUILayout.MinWidth(160));
                        var options = new List<string> { "—" };
                        options.AddRange(PodioTools.Kinds);
                        int at = Mathf.Max(0, options.IndexOf(PodioTools.KindOf(type) ?? "—"));
                        int chosen = EditorGUILayout.Popup(at, options.ToArray(), GUILayout.Width(170));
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
                    if (GUILayout.Button(new GUIContent("Count", "How many events the selection keeps (ROOT's RDataFrame over the whole file)."), GUILayout.Width(60))) PodioTools.Select();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("From event", "The first event read, counted from 0. With a selection, the first kept event from here on."));
                podioFirst = EditorGUILayout.LongField(podioFirst, GUILayout.MinWidth(40));
                GUILayout.Label(new GUIContent("how many", "Events read (kept by the selection, if there is one); each goes to the player. A time frame with pileup can hold tens of thousands of particles."), GUILayout.Width(64));
                podioCount = EditorGUILayout.IntField(podioCount, GUILayout.MinWidth(40));
                podioFirst = System.Math.Max(0, entries > 0 ? System.Math.Min(podioFirst, entries - 1) : podioFirst);
                podioCount = Mathf.Max(1, podioCount);
                using (new EditorGUI.DisabledScope(PodioTools.Reading))
                    if (GUILayout.Button("Read", GUILayout.Width(60))) PodioTools.Read(podioFirst, podioCount);
            }
            if (PodioTools.Reading) RootWindow.RepaintShown();
            if (!string.IsNullOrEmpty(PodioTools.Status))
            {
                // a failure in full; else what it says first, and all of it on pointing
                if (PodioTools.LastFailed) EditorGUILayout.HelpBox(PodioTools.Status, MessageType.Warning);
                else
                {
                    int cut = PodioTools.Status.IndexOf(':');
                    PanelStyle.Note(cut > 0 ? PodioTools.Status.Substring(0, cut) : PodioTools.Status, PodioTools.Status);
                }
            }
        }

        private string npsimPath;

        // npsim, as the user has it: where it is, what to source first, which detector description.
        private void NpsimSettings(ToolchainSettings.SavedGeant4 chosen)
        {
            Tool npsim = Geant4Tools.Npsim;
            string which = Geant4Tools.ExternalKey;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (npsimPath == null) npsimPath = npsim != null && npsim.Found ? npsim.Path : string.Empty;
                npsimPath = EditorGUILayout.TextField(new GUIContent(which, $"The {which} to run: found on PATH, or the path you give (kept with your settings, not the project). Empty and Use: back to what is on PATH."), npsimPath);
                if (GUILayout.Button("Use", GUILayout.Width(40)))
                {
                    Geant4Tools.UseNpsim(npsimPath);
                    npsimPath = null;
                }
            }
            EditorGUI.BeginChangeCheck();
            chosen.NpsimSetup = EditorGUILayout.TextField(new GUIContent("Setup script", $"Sourced before {which} runs, for its environment: the geometry's own setup script, or that of a container shell. Empty: {which}'s environment as found."), chosen.NpsimSetup ?? string.Empty);
            chosen.NpsimCompact = EditorGUILayout.TextField(new GUIContent("Detector (compact XML)", $"The DD4hep description {which} simulates. Empty: $DETECTOR_PATH/$DETECTOR_CONFIG.xml, as the setup script sets them."), chosen.NpsimCompact ?? string.Empty);
            if (EditorGUI.EndChangeCheck()) Geant4Tools.KeepSettings();
            string found = npsim != null && npsim.Found ? $"{which} found ({npsim.FoundVia})." : $"No {which} found on PATH, and none given above.";
            PanelStyle.Note(found + " Not run from here yet: read the file it writes as an event file.",
                $"{which} writes EDM4hep (podio) files, which the Event file section reads. Running it from here is not wired yet. {which} simulates your experiment's DD4hep description, not the geometry as shown here: moves, turns and material changes made in Unity do not apply to it.");
        }


        // ---- Fire: generation, simulation, reconstruction ------------------------------------------

        private static readonly Color Lit = new Color(0.45f, 1.1f, 0.6f);

        internal void FireSection()
        {
            PanelStyle.Header("Generation", "Fire: generation, then simulation (Geant4) in the geometry and field shown. What each step did is listed under the button, with its log. Reconstruction is an experiment's own: it is read from event files, not run here.");
            generateFrom = EditorGUILayout.Popup(new GUIContent("From", "What Fire generates from: the particle gun, or the generator particles of the event file, entry after entry (its simulation and reconstruction are left out: they are made again)."), generateFrom, new[] { "Particle gun", "Event file" });
            if (generateFrom == 1)
            {
                EditorGUILayout.LabelField("File", string.IsNullOrEmpty(PodioTools.File) ? "none chosen (Event file)" : System.IO.Path.GetFileName(PodioTools.File));
                generationEntry = Math.Max(0, EditorGUILayout.LongField(new GUIContent("Next entry", "The entry Fire takes next; it moves on by the events fired."), generationEntry));
            }
            events = EditorGUILayout.IntSlider(new GUIContent("Events per Fire", "How many events one Fire makes: each is kept and can be played again."), events, 1, 50);
            bool busy = FireRun.Running || Geant4Tools.Running || PodioTools.Reading;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(busy || !CanFire))
                    if (GUILayout.Button(FireContent("Generate, then simulate in the geometry and field shown: the steps and their logs below."), GUILayout.Width(90))) Fire();
                if (generateFrom == 0)
                    using (new EditorGUI.DisabledScope(busy || EventTools.Particles.Count == 0))
                        if (GUILayout.Button(new GUIContent("One of each", "One of each common particle, fanned in azimuth at this momentum and polar angle; then simulated as Fire is."), GUILayout.ExpandWidth(false)))
                            FireRun.Start("One of each", () => Collect(FireOneOfEach, replaceOnFire));
                replaceOnFire = GUILayout.Toggle(replaceOnFire, new GUIContent("Replace", "On: the events a Fire makes take the place of those kept (forgotten once the new ones are there). Off: they are added after them."), GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
            }
            FireLog();
        }

        /// <summary>Fire's label as the Physics page has it ("Fire", "Fire 5"): for the Physics overlay.</summary>
        internal string FireLabel => events > 1 ? $"Fire {events}" : "Fire";

        /// <summary>Whether Fire has something to generate from: the gun's particle, or an event file.</summary>
        internal bool CanFire => generateFrom == 1 ? !string.IsNullOrEmpty(PodioTools.File) : EventTools.Particle(pdg) != null;

        /// <summary>Why Fire cannot be pressed now, in a line for its tooltip; null when it can.</summary>
        internal string FireBlocked =>
            FireRun.Running || Geant4Tools.Running ? "A run is going on." :
            PodioTools.Reading ? "An event file is being read." :
            CanFire ? null :
            !Toolchain.BridgeIsBuilt ? "The bridge to ROOT is not built yet (" + Where.BuildBridge + ")." :
            generateFrom == 1 ? "No event file is chosen (" + Where.PhysicsSource + ")." : "The gun has no particle with that PDG code (" + Where.PhysicsSource + ").";

        // Fire's tooltip: what it does, or why it cannot be pressed.
        private GUIContent FireContent(string does) => new GUIContent(FireLabel, FireBlocked ?? does);

        /// <summary>Fire as the Physics page's button does, from its settings (the Physics overlay's Fire).</summary>
        internal void FireNow()
        {
            if (FireRun.Running || Geant4Tools.Running || PodioTools.Reading || !CanFire) return;
            Fire();
        }

        private void Fire()
        {
            if (generateFrom == 1)
            {
                long from = generationEntry;
                int n = events;
                string file = System.IO.Path.GetFileName(PodioTools.File);
                FireRun.Start(n > 1 ? $"{file}, entries {from}–{from + n - 1}" : $"{file}, entry {from}", () =>
                {
                    List<Physics.Event> made = PodioTools.ReadGeneration(from, n, out string problem);
                    if (made != null && made.Count > 0)
                    {
                        if (replaceOnFire) EventPlayer.Clear();
                        int at = EventPlayer.Events.Count;
                        foreach (Physics.Event one in made) EventPlayer.Add(one);
                        EventTools.LayerOnDetector();
                        EventTools.HitsOnDetector();
                        EventPlayer.Show(at);
                        EventTools.Play();
                        generationEntry = from + n;
                    }
                    return (made, problem);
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
            if (inPlace && made.Count > 0) EventPlayer.Remove(before);
            return (made, made.Count == 0 ? "The gun made no event." : null);
        }

        private static readonly HashSet<string> logsClosed = new HashSet<string>();
        private static Vector2[] logScrolls = new Vector2[3];

        // What the last Fire did, step by step, each in its stage's colour: what came of it and its log.
        private static void FireLog()
        {
            if (FireRun.Generation.State == FireRun.State.Idle) return;
            EditorGUILayout.Space(4);
            for (int k = 0; k < FireRun.Steps.Count; k++)
            {
                FireRun.Step step = FireRun.Steps[k];
                Color colour = PlotCard.StageColour(step.Stage);
                string mark, state;
                switch (step.State)
                {
                    case FireRun.State.Running: mark = "…"; state = "running"; break;
                    case FireRun.State.Done: mark = "✓"; state = "done"; break;
                    case FireRun.State.Failed: mark = "✗"; state = "failed"; break;
                    case FireRun.State.Skipped: mark = "–"; state = "not run"; break;
                    default: mark = "·"; state = "waiting"; break;
                }
                Rect box = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                if (UnityEngine.Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(box, new Color(colour.r, colour.g, colour.b, step.Stage == Stage.Reconstruction ? 0.16f : 0.08f));
                    EditorGUI.DrawRect(new Rect(box.x, box.y, 3f, box.height), colour);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(4);
                    var title = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.Lerp(colour, Color.white, EditorGUIUtility.isProSkin ? 0.45f : 0f) } };
                    GUILayout.Label($"{mark}  {step.Name}", title, GUILayout.ExpandWidth(false));
                    GUILayout.Label(state + (step.Seconds > 0.05 ? $", {step.Seconds:F1} s" : ""), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                }
                if (!string.IsNullOrEmpty(step.Summary))
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(8);
                        GUILayout.Label(step.Summary, EditorStyles.wordWrappedMiniLabel);
                    }
                if (!string.IsNullOrEmpty(step.Log))
                {
                    bool open = !logsClosed.Contains(step.Name);
                    bool now = EditorGUILayout.Foldout(open, "Log", true, PanelStyle.SubFoldout);
                    if (now != open) { if (now) logsClosed.Remove(step.Name); else logsClosed.Add(step.Name); }
                    if (now)
                    {
                        var text = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, richText = false };
                        float width = EditorGUIUtility.currentViewWidth - 60f;
                        float tall = text.CalcHeight(new GUIContent(step.Log), width);
                        logScrolls[k] = EditorGUILayout.BeginScrollView(logScrolls[k], GUILayout.Height(Mathf.Min(tall + 6f, 180f)));
                        EditorGUILayout.SelectableLabel(step.Log, text, GUILayout.Height(tall), GUILayout.Width(width));
                        EditorGUILayout.EndScrollView();
                    }
                }
                EditorGUILayout.EndVertical();
            }
            if (FireRun.Running) EditorWindow.focusedWindow?.Repaint();
        }

        // Attract mode: the events kept played at random, each in a few seconds; its switch and pace here.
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
