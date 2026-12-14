using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;

namespace EIC
{
    /// <summary>
    /// The EIC's simulator: npsim, DD4hep's Geant4 in ePIC's own description of the detector, the first step of the EIC's
    /// chain (Simulate: {generation} → {input}). RootView's own Geant4 is the package's default; an event of the gun
    /// reconstructed in the EIC's chain has its generation simulated again by npsim, in place of the simulation made here.
    /// </summary>
    public sealed class NpsimSimulator : EventSimulator
    {
        /// <summary>The one there is.</summary>
        public static readonly NpsimSimulator Instance = new NpsimSimulator();

        private NpsimSimulator() { }

        /// <summary>The id of its step in the EIC's chain.</summary>
        public const string Id = "simulate";

        public override string Name => "npsim";

        public override string Does => "npsim: DD4hep's Geant4 in ePIC's geometry, the first step of the EIC's chain (Simulate).";

        public override string StepId => Id;

        /// <summary>
        /// npsim's step, as the settings make it: on with a Generation file, and for a fired event, whose generation RootView
        /// writes; in the detector configuration given (empty: the one the shell has, DETECTOR_CONFIG); with the user's own
        /// options on its line when there are some ({simulation_options}).
        /// </summary>
        public static PipelineStep StepOf(string detectorConfig, bool simulationOptions)
        {
            bool configured = !string.IsNullOrWhiteSpace(detectorConfig);
            var simulation = new List<string>
            {
                "--compactFile \"${DETECTOR_PATH}/" + (configured ? "{detector_config}" : "${DETECTOR_CONFIG}") + ".xml\"",
                "--inputFiles {generation}",
                "--outputFile {input}",
                "--numberOfEvents {events}",
            };
            // the user's own options, as written, on npsim's line
            if (simulationOptions) simulation.Add("{simulation_options}");
            return new PipelineStep(Id, "Simulate", "npsim")
            {
                Does = "Simulates the generated events in ePIC (npsim: DD4hep's Geant4), into what the detector scored (EDM4hep).",
                Line = CommandTemplate.Continued("npsim", simulation),
                Reads = { "generation" },
                Writes = { { "input", ".simulated.edm4hep.root", "the generated events simulated in ePIC" } },
                Takes = Stage.Generator,
                Makes = Stage.Simulation,
                OnlyWith = { "generation" },
                OffWhy = "No Generation file: the Simulation chosen above is used as it is (npsim runs for a fired event).",
                TimeoutSeconds = 6 * 3600,
            };
        }
    }
}
