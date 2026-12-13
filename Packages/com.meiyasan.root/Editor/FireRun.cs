using System;
using System.Collections.Generic;
using RootView.Physics;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What Fire does, step by step, and where each step's part of an event comes from (the chain):
    ///
    ///   generation      the particles of the collision itself, before any detector — the particle gun,
    ///                   or the generator particles of an event file;
    ///   simulation      those particles taken through the detector's material and field, and what it
    ///                   scored — none, the event file's own, or a run here (Geant4 in the geometry and
    ///                   field shown);
    ///   reconstruction  what an experiment's algorithms conclude from the simulation's hits — never made
    ///                   by Fire: the event file's own, and only beside the file's own simulation, which it
    ///                   was made from. Beside a simulation run here it would describe another event. The
    ///                   Reconstruct of a fired event (EventDisplayRun.EventReconstructWhere) makes it afterwards, on the event shown, by the experiment's
    ///                   own programs: for an experiment that declares its pipeline, its simulation of the
    ///                   event's generation, then its reconstruction, into the event's row.
    ///
    /// Each step has its state, a line saying what came of it, and its log, kept until the next Fire and
    /// shown on its page of ROOT Viewer > Physics. A step that does not run says why instead.
    /// </summary>
    [InitializeOnLoad]
    public static class FireRun
    {
        public enum State { Idle, Running, Done, Skipped, Failed }

        public sealed class Step
        {
            public string Name;
            public Stage Stage;
            public State State;
            public string Summary = string.Empty;
            public string Log = string.Empty;
            public double Seconds;
        }

        public static readonly Step Generation = new Step { Name = "Generation", Stage = Stage.Generator };
        public static readonly Step Simulation = new Step { Name = "Simulation", Stage = Stage.Simulation };
        public static readonly Step Reconstruction = new Step { Name = "Reconstruction", Stage = Stage.Reconstruction };
        public static IReadOnlyList<Step> Steps { get; } = new[] { Generation, Simulation, Reconstruction };

        /// <summary>True from Fire until the last step that can run has run.</summary>
        public static bool Running => Generation.State == State.Running || Simulation.State == State.Running;

        /// <summary>How many Fires and Reads were started (this session of scripts): each is looked at once it has ended.</summary>
        internal static int Runs { get; private set; }

        // ---- the chain: where each stage of what Fire makes comes from ---------------------------

        public enum SimulationFrom { None = 0, File = 1, Here = 2 }

        /// <summary>Whether Fire generates from the event file (else from the particle gun).</summary>
        public static bool FromFile => EventTools.FireSettings.GenerateFrom == 1;

        /// <summary>
        /// Where the simulation of what Fire makes comes from. An event file is read as it is — its own
        /// simulation, never one run here on top of its generation: that made another event than the
        /// file's, beside the file's reconstruction. A simulation is run here only on what the particle
        /// gun fires (or not at all).
        /// </summary>
        public static SimulationFrom SimulatedFrom
        {
            get
            {
                if (FromFile) return SimulationFrom.File;
                return (SimulationFrom)Mathf.Clamp(EventTools.FireSettings.Simulate, 0, 2) == SimulationFrom.None ? SimulationFrom.None : SimulationFrom.Here;
            }
            set => EventTools.FireSettings.Simulate = (int)value;
        }

        /// <summary>Whether an event was made by the particle gun (a collision it fired among them): the only events a simulation is run on here.</summary>
        public static bool OfTheGun(Physics.Event e) =>
            e != null && !e.IsEmpty && ((e.Header.Source ?? string.Empty).StartsWith("Particle gun", StringComparison.Ordinal)
                                        || (e.Header.Source ?? string.Empty).StartsWith(Collisions.SourcePrefix, StringComparison.Ordinal));

        /// <summary>Why an event cannot be simulated here, in a line; null if it can.</summary>
        public static string CannotSimulate(Physics.Event e) =>
            e == null || e.IsEmpty ? "No event is shown."
            : !OfTheGun(e) ? "An event of a file is shown as the file has it: a simulation is run here only on what the particle gun fires."
            : !Geant4Tools.HasPrimary(e) ? "No generator particles to simulate."
            : SimulationUnavailable;

        /// <summary>Whether Fire's events come with the event file's reconstruction: only with the file's own simulation.</summary>
        public static bool ReconstructionFromFile => FromFile && SimulatedFrom == SimulationFrom.File;

        /// <summary>Why the events Fire makes have no reconstruction, in a line: for an experiment that declares its pipeline, where it is made.</summary>
        public static string NoReconstruction
        {
            get
            {
                RootView.Rendering.EventDisplay display = RootView.Rendering.EventDisplay.OfActiveScene();
                return display != null && display.Steps != null
                    ? "Not made yet: " + EventDisplayRun.EventReconstructWhere + " runs the experiment's pipeline on it."
                    : "Not made: reconstruction is an experiment's own algorithms, read with its event files and not run here.";
            }
        }

        /// <summary>The chain in a line: "Particle gun → Geant4 → no reconstruction".</summary>
        public static string Chain
        {
            get
            {
                string file = string.IsNullOrEmpty(PodioTools.File) ? "event file" : System.IO.Path.GetFileName(PodioTools.File);
                string generation = FromFile ? file : "Particle gun";
                string simulation = SimulatedFrom == SimulationFrom.None ? "no simulation" : SimulatedFrom == SimulationFrom.File ? "its simulation" : "Geant4";
                return generation + " → " + simulation + " → " + (ReconstructionFromFile ? "its reconstruction" : "no reconstruction");
            }
        }

        private static double simulationStarted;

        static FireRun()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
        }

        /// <summary>Why the simulation step cannot run now, or null if it can: what runs here is RootView's own Geant4.</summary>
        public static string SimulationUnavailable => Geant4Tools.Unavailable;

        /// <summary>
        /// Fires: <paramref name="generate"/> makes the events (null and a reason if it cannot), then
        /// they are simulated, as far as that can be done here.
        /// </summary>
        public static void Start(string what, Func<(List<Physics.Event> Made, string Problem)> generate)
        {
            Begin();
            Reconstruction.State = State.Skipped;
            Reconstruction.Summary = NoReconstruction;
            double t0 = EditorApplication.timeSinceStartup;
            Generation.State = State.Running;
            List<Physics.Event> made;
            string problem;
            try { (made, problem) = generate(); }
            catch (Exception failure) { made = null; problem = failure.Message; }
            Generation.Seconds = EditorApplication.timeSinceStartup - t0;
            if (made == null || made.Count == 0)
            {
                Generation.State = State.Failed;
                Generation.Summary = problem ?? "Nothing was generated.";
                Simulation.State = State.Skipped;
                Simulation.Summary = "Nothing to simulate: the generation failed.";
                return;
            }
            int primaries = 0;
            var log = new System.Text.StringBuilder();
            foreach (Physics.Event one in made)
            {
                List<int> theirs = Geant4Tools.Primaries(one);
                primaries += theirs.Count;
                log.AppendLine(EventPlayer.Describe(one));
                foreach (int i in theirs)
                {
                    Vec3 p = one.Particles.Momentum[i];
                    log.AppendLine($"  {(EventTools.Particle(one.Particles.Pdg[i])?.Name ?? one.Particles.Pdg[i].ToString())}  p = {p.Magnitude:G4} GeV/c  ({p.X:G3}, {p.Y:G3}, {p.Z:G3})  at ({one.Particles.Vertex[i].X:G3}, {one.Particles.Vertex[i].Y:G3}, {one.Particles.Vertex[i].Z:G3}) cm");
                }
            }
            Generation.State = State.Done;
            Generation.Summary = $"{what}: {made.Count} event" + (made.Count == 1 ? "" : "s") + $", {primaries} primar" + (primaries == 1 ? "y" : "ies") + $" ({Generation.Seconds:F1} s)";
            Generation.Log = log.ToString();

            if (SimulatedFrom == SimulationFrom.None)
            {
                Simulation.State = State.Skipped;
                Simulation.Summary = "Not asked for (" + RootView.Rendering.Where.ViewerGun + "): the events are their generation alone.";
                return;
            }
            string cannot = SimulationUnavailable;
            if (cannot != null)
            {
                Simulation.State = State.Skipped;
                Simulation.Summary = cannot;
                return;
            }
            simulationStarted = EditorApplication.timeSinceStartup;
            if (!Geant4Tools.Simulate(made))
            {
                Simulation.State = State.Failed;
                Simulation.Summary = Geant4Tools.Status;
                return;
            }
            Simulation.State = State.Running;
            Simulation.Summary = Geant4Tools.Status;
        }

        private static void Begin()
        {
            Runs++;
            foreach (Step step in Steps) { step.State = State.Idle; step.Summary = string.Empty; step.Log = string.Empty; step.Seconds = 0; }
            reading = false;
        }

        private static bool reading;
        private static double readStarted;
        private static Action<IReadOnlyList<Physics.Event>> afterRead;

        /// <summary>
        /// Fires from the event file as it is: its entries read with all they hold — generation, the
        /// file's own simulation and the reconstruction made from it — and nothing run here.
        /// False if the file cannot be read now.
        /// </summary>
        public static bool StartFromFile(long first, int count, bool inPlace, Action<IReadOnlyList<Physics.Event>> then = null)
        {
            Begin();
            Generation.State = State.Running;
            readStarted = EditorApplication.timeSinceStartup;
            if (!PodioTools.Read(first, count, inPlace))
            {
                Generation.State = State.Failed;
                Generation.Summary = string.IsNullOrEmpty(PodioTools.Status) ? "The event file cannot be read now." : PodioTools.Status;
                Simulation.State = Reconstruction.State = State.Skipped;
                Simulation.Summary = Reconstruction.Summary = "Nothing was read.";
                return false;
            }
            Generation.Summary = PodioTools.Status;
            reading = true;
            afterRead = then;
            return true;
        }

        // What a stage of the events read holds, for its step's line.
        private static void Account(Step step, IReadOnlyList<Physics.Event> read, string file)
        {
            long particles = 0, hits = 0, tracks = 0, clusters = 0;
            foreach (Physics.Event e in read)
            {
                particles += e.Count(ItemKind.Particle, step.Stage);
                hits += e.Count(ItemKind.Hit, step.Stage);
                tracks += e.Count(ItemKind.Track, step.Stage);
                clusters += e.Count(ItemKind.Cluster, step.Stage);
            }
            if (particles + hits + tracks + clusters == 0)
            {
                step.State = State.Skipped;
                step.Summary = $"{file} holds none in these entries.";
                return;
            }
            var said = new List<string>();
            if (particles > 0) said.Add($"{particles:N0} particles");
            if (hits > 0) said.Add($"{hits:N0} hits");
            if (tracks > 0) said.Add($"{tracks:N0} tracks");
            if (clusters > 0) said.Add($"{clusters:N0} clusters");
            step.State = State.Done;
            step.Summary = $"{file}'s own, as read: " + string.Join(", ", said) + ".";
        }

        private static void ReadEnded()
        {
            reading = false;
            Generation.Seconds = EditorApplication.timeSinceStartup - readStarted;
            IReadOnlyList<Physics.Event> read = PodioTools.LastRead;
            if (PodioTools.LastFailed || read.Count == 0)
            {
                Generation.State = State.Failed;
                Generation.Summary = PodioTools.LastFailed ? PodioTools.Status : "No event was read.";
                Simulation.State = Reconstruction.State = State.Skipped;
                Simulation.Summary = Reconstruction.Summary = "Nothing was read.";
            }
            else
            {
                string file = System.IO.Path.GetFileName(PodioTools.File);
                foreach (Step step in Steps) Account(step, read, file);
                // The file as it is was asked for: every stage it holds is shown, the reconstruction too
                // (its switch stays off after events simulated here, which have none).
                EventFilter filter = EventFilter.Current;
                bool g = Generation.State == State.Done, sim = Simulation.State == State.Done, r = Reconstruction.State == State.Done;
                if ((g && !filter.Generator) || (sim && !filter.Simulation) || (r && !filter.Reconstruction))
                {
                    filter.Generator |= g;
                    filter.Simulation |= sim;
                    filter.Reconstruction |= r;
                    EventFilter.NotifyChanged();
                    SceneView.RepaintAll();
                }
                Generation.Log = PodioTools.Status;
                afterRead?.Invoke(read);
            }
            afterRead = null;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        private static void Update()
        {
            if (reading && !PodioTools.Reading) ReadEnded();
            if (Simulation.State != State.Running) return;
            Simulation.Seconds = EditorApplication.timeSinceStartup - simulationStarted;
            if (Geant4Tools.Running) { Simulation.Summary = Geant4Tools.Status; return; }
            Simulation.State = Geant4Tools.LastFailed ? State.Failed : State.Done;
            Simulation.Summary = Geant4Tools.Status;
            Simulation.Log = Geant4Tools.LastLog;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }
}

namespace RootView.EditorTools
{
    /// <summary>The player steps within the list of the event shown: the file's events, or the gun's.</summary>
    [UnityEditor.InitializeOnLoad]
    internal static class EventLists
    {
        static EventLists()
        {
            RootView.Physics.EventPlayer.SameList = (a, b) => FireRun.OfTheGun(a) == FireRun.OfTheGun(b);
            RootView.Physics.EventPlayer.ListWord = e => FireRun.OfTheGun(e) ? "fired" : "read";
        }
    }
}
