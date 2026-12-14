using System;
using System.Collections.Generic;

namespace RootView.Rendering
{
    /// <summary>
    /// What simulates an experiment's events in its detector: what was generated made into what the detector scored. The
    /// contract an experiment's event display gives (<see cref="EventDisplay.SimulatedWith"/>).
    ///
    /// By default it is RootView's own Geant4 (<see cref="Geant4Simulator"/>): run here, in the editor, through the Geant4
    /// bridge on the geometry shown, as Fire does; an event of the gun is then reconstructed from the simulation made here.
    /// An experiment whose software has a simulator of its own (a program run on its own description of the detector) gives
    /// it as an EventSimulator of its own, kept with the experiment's code, whose step (<see cref="StepId"/>) is the first
    /// of the experiment's chain (<see cref="EventDisplay.Steps"/>): a fired event's generation goes through that step, in
    /// place of the simulation made here, before the rest of the chain.
    /// </summary>
    public abstract class EventSimulator
    {
        /// <summary>Its name in a word, as the events' rows and the status lines say it: "G4" for RootView's Geant4.</summary>
        public abstract string Name { get; }

        /// <summary>What it is, in a line, for the tooltips.</summary>
        public abstract string Does { get; }

        /// <summary>The id of the display's step that runs it (<see cref="PipelineStep.Id"/>); null: it runs here, in the editor.</summary>
        public virtual string StepId => null;

        /// <summary>True when it runs here, in the editor (RootView's Geant4), not as a step of the experiment's chain.</summary>
        public bool RunsHere => string.IsNullOrEmpty(StepId);

        /// <summary>
        /// The step of a display's chain that runs it, as the display declares it (the same object as in its
        /// <see cref="EventDisplay.Steps"/>); null when it runs here, or the display declares no step of that id.
        /// </summary>
        public PipelineStep StepIn(EventDisplay display)
        {
            if (RunsHere || display == null) return null;
            IReadOnlyList<PipelineStep> declared = display.Steps;
            if (declared == null) return null;
            foreach (PipelineStep step in declared)
                if (step != null && string.Equals(step.Id, StepId, StringComparison.Ordinal)) return step;
            return null;
        }

        public override string ToString() => Name;
    }

    /// <summary>
    /// RootView's own Geant4, the simulator every experiment has unless it gives one of its own: run here, in the editor,
    /// through the Geant4 bridge, on the geometry the scene shows, with the physics list chosen in the Viewer.
    /// </summary>
    public sealed class Geant4Simulator : EventSimulator
    {
        /// <summary>The one there is.</summary>
        public static readonly Geant4Simulator Default = new Geant4Simulator();

        private Geant4Simulator() { }

        public override string Name => "G4";

        public override string Does => "RootView's Geant4, here in the editor through its Geant4 bridge, on the geometry shown (what Fire simulates with).";
    }

    /// <summary>
    /// The simulator of a display that declares a step that simulates (it takes the generation, makes the simulation) and
    /// names no simulator of its own: that step, named after its program. So a display made before the contract keeps the
    /// simulator its steps say.
    /// </summary>
    public sealed class StepSimulator : EventSimulator
    {
        private readonly string stepId, name, does;

        public StepSimulator(PipelineStep step)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));
            stepId = step.Id;
            name = string.IsNullOrEmpty(step.Program) ? step.Title : step.Program;
            does = string.IsNullOrEmpty(step.Does) ? "The experiment's step " + step.Title + "." : step.Does;
        }

        public override string Name => name;

        public override string Does => does;

        public override string StepId => stepId;
    }
}
