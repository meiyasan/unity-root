using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Tests
{
    /// <summary>
    /// What an experiment's events are simulated with (EventDisplay.SimulatedWith): RootView's own Geant4 by default, run
    /// here; a display whose steps hold one that simulates, that step; an experiment's own simulator, its step in the chain.
    /// </summary>
    public sealed class SimulatorContractTests
    {
        // A display with no steps: what it shows is simulated here, by RootView's Geant4.
        private sealed class PlainDisplay : EventDisplay
        {
            public override string Experiment => "TEST";
            public override string EventFile => string.Empty;
        }

        // A display whose chain starts with a step that simulates, and names no simulator of its own.
        private sealed class StepsDisplay : EventDisplay
        {
            public static readonly PipelineStep Simulate = new PipelineStep("simulate", "Simulate", "fastsim")
            {
                Does = "Simulates the generated events in the test detector.",
                Line = "fastsim --in {generation} -o {input} -n {events}",
                Takes = Stage.Generator,
                Makes = Stage.Simulation,
                Reads = { "generation" },
                Writes = { { "input", ".simulated.root" } },
            };

            public static readonly PipelineStep Reconstruct = new PipelineStep("reconstruct", "Reconstruct", "reco")
            {
                Line = "reco -n {events} -o {output} {input}",
                Reads = { "input" },
                Writes = { { "output", ".reconstructed.root" } },
                CanSwitch = false,
            };

            private static readonly PipelineStep[] steps = { Simulate, Reconstruct };

            public override string Experiment => "TEST";
            public override string EventFile => string.Empty;
            public override IReadOnlyList<PipelineStep> Steps => steps;
        }

        // An experiment's simulator of its own, its step the chain's first.
        private sealed class OwnSimulator : EventSimulator
        {
            public static readonly OwnSimulator Instance = new OwnSimulator();
            public override string Name => "oursim";
            public override string Does => "The experiment's own simulator.";
            public override string StepId => "simulate";
        }

        private sealed class OwnDisplay : EventDisplay
        {
            private static readonly PipelineStep[] steps = { StepsDisplay.Simulate, StepsDisplay.Reconstruct };
            public override string Experiment => "TEST";
            public override string EventFile => string.Empty;
            public override IReadOnlyList<PipelineStep> Steps => steps;
            public override EventSimulator SimulatedWith => OwnSimulator.Instance;
        }

        private static T Made<T>(List<GameObject> made) where T : EventDisplay
        {
            var holder = new GameObject(typeof(T).Name) { hideFlags = HideFlags.HideAndDontSave };
            made.Add(holder);
            return holder.AddComponent<T>();
        }

        [Test]
        public void TheDefaultIsRootViewsGeant4RunHere()
        {
            var made = new List<GameObject>();
            try
            {
                PlainDisplay display = Made<PlainDisplay>(made);
                Assert.That(display.SimulatedWith, Is.SameAs(Geant4Simulator.Default));
                Assert.That((display.SimulatedWith.Name, display.SimulatedWith.RunsHere, display.SimulatedWith.StepId), Is.EqualTo(("G4", true, (string)null)));
                Assert.That(Geant4Simulator.Default.StepIn(display), Is.Null, "it is no step of a chain");
                Assert.That(display.Simulator, Is.Null, "no step simulates: the simulation is made here");
            }
            finally { foreach (GameObject one in made) Object.DestroyImmediate(one); }
        }

        [Test]
        public void AStepThatSimulatesIsTheSimulatorOfADisplayThatNamesNone()
        {
            var made = new List<GameObject>();
            try
            {
                StepsDisplay display = Made<StepsDisplay>(made);
                EventSimulator with = display.SimulatedWith;
                Assert.That(with, Is.InstanceOf<StepSimulator>());
                Assert.That((with.Name, with.StepId, with.RunsHere, with.Does), Is.EqualTo(("fastsim", "simulate", false, StepsDisplay.Simulate.Does)), "named after its program");
                Assert.That(display.SimulatedWith, Is.SameAs(with), "the same while the step is the same");
                Assert.That(with.StepIn(display), Is.SameAs(StepsDisplay.Simulate));
            }
            finally { foreach (GameObject one in made) Object.DestroyImmediate(one); }
        }

        [Test]
        public void AnExperimentsOwnSimulatorIsItsStepInTheChain()
        {
            var made = new List<GameObject>();
            try
            {
                OwnDisplay display = Made<OwnDisplay>(made);
                Assert.That(display.SimulatedWith, Is.SameAs(OwnSimulator.Instance));
                Assert.That(OwnSimulator.Instance.StepIn(display), Is.SameAs(StepsDisplay.Simulate), "its step, as the display declares it");
                Assert.That(OwnSimulator.Instance.StepIn(Made<PlainDisplay>(made)), Is.Null, "a display without that step: none");
                Assert.That(OwnSimulator.Instance.StepIn(null), Is.Null);
            }
            finally { foreach (GameObject one in made) Object.DestroyImmediate(one); }
        }
    }
}
