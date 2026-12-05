using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Tests
{
    /// <summary>
    /// What an experiment's event display rests on: the contract every experiment adapts (which files
    /// it declares, what is still to be provided), the events kept as two lists the player never
    /// mixes, the legend's colours as switches, and a reconstructed hit held against the simulation
    /// by its cell before its place.
    /// </summary>
    public sealed class EventDisplayContractTests
    {
        private sealed class TestDisplay : EventDisplay
        {
            [EventInput("Simulation", Required = true)] public string Simulation;
            [EventInput("Noise")] public string Noise;
            public int Frames = 3; // a setting, not a file

            public override string Experiment => "TEST";
            public override string EventFile => Simulation;
            public override bool HoldsNoise(string collection) => collection == "NoisyHits";
        }

        private static TestDisplay Make(out GameObject holder)
        {
            holder = new GameObject("test display") { hideFlags = HideFlags.HideAndDontSave };
            return holder.AddComponent<TestDisplay>();
        }

        [Test]
        public void ADisplayDeclaresItsFilesAndSaysWhatIsMissing()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(holder.GetComponent<ExperimentScene>(), Is.Not.Null, "a display stands beside the scene's experiment");
                Assert.That(display.Title, Is.EqualTo("TEST Event Display"));
                List<EventDisplay.InputFile> inputs = display.Inputs();
                Assert.That(inputs.Count, Is.EqualTo(2), "the two files, not the setting");
                Assert.That((inputs[0].Is.Label, inputs[0].Is.Required), Is.EqualTo(("Simulation", true)));
                Assert.That((inputs[1].Is.Label, inputs[1].Is.Required), Is.EqualTo(("Noise", false)));

                Assert.That(display.Missing(), Does.StartWith("Simulation"), "the required file is asked for");
                display.Simulation = "var/data/no-such-file.edm4hep.root";
                Assert.That(display.Missing(), Does.Contain("not on this computer"));
                Assert.That(display.Inputs()[0].There, Is.False);
                // an optional file left unset is not missed; set and absent, it is
                display.Noise = "var/data/no-such-noise.root";
                display.Simulation = Application.dataPath; // there, whatever it is
                Assert.That(display.Inputs()[0].Set, Is.True);

                display.Simulation = "var/data/sim/pions.edm4hep.root";
                Assert.That(System.IO.Path.GetFileName(display.ReconstructionOutput), Is.EqualTo("pions.reconstructed.root"));
                Assert.That(display.Reconstruction(display.ReconstructionOutput), Is.Null, "none unless the experiment gives one");
                Assert.That(display.NoReconstruction, Is.Not.Empty);
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheDisplaySaysWhichCollectionsHoldNoise()
        {
            var was = RecoQuality.NoiseIn;
            TestDisplay display = Make(out GameObject holder);
            try
            {
                RecoQuality.NoiseIn = display.HoldsNoise;
                var b = new EventBuilder();
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(10, 0, 0), Particle = 0 });
                int noise = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "NoisyHits", Position = new Vec3(-60, -60, -60), Particle = -1 });
                int ghost = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(-70, -70, -70), Particle = -1 });
                RecoQuality q = RecoQuality.Compare(b.Build());
                Assert.That(q.OfHit(noise), Is.EqualTo(Reconstructed.Noise), "nothing simulated about it, in a collection that holds noise");
                Assert.That(q.OfHit(ghost), Is.EqualTo(Reconstructed.Wrong), "elsewhere, the same is a mistake");
                Assert.That((q.Noise, q.Wrong), Is.EqualTo((1, 1)));
            }
            finally
            {
                RecoQuality.NoiseIn = was;
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void AReconstructedHitStandsForTheSimulatedHitOfItsCellWhereverItsCentreIs()
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            // a calorimeter cell: the deposit at its edge, the reconstructed hit at its centre, metres apart
            int deposit = b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(100, 0, 0), Particle = 0, CellId = 42 });
            int cell = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(100, 30, 30), Particle = -1, CellId = 42 });
            int other = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(100, 30, 30), Particle = -1, CellId = 43 });
            RecoQuality q = RecoQuality.Compare(b.Build());
            Assert.That(q.OfHit(cell), Is.EqualTo(Reconstructed.Good), "the same cell");
            Assert.That(q.OfHit(other), Is.EqualTo(Reconstructed.Wrong), "another cell, and nothing simulated near");
            Assert.That(q.HitMissed(deposit), Is.False);
        }

        [Test]
        public void EachColourOfTheLegendIsASwitch()
        {
            try
            {
                StageColours.ShowAll();
                Assert.That(StageColours.AnyHidden, Is.False);
                StageColours.Show(Reconstructed.Noise, false);
                Assert.That(StageColours.Shows(Reconstructed.Noise), Is.False);
                Assert.That(StageColours.Shows(Reconstructed.Good), Is.True, "one colour out, the others stay");
                Assert.That(StageColours.AnyHidden, Is.True);
                StageColours.Show(Reconstructed.Noise, true);
                Assert.That(StageColours.AnyHidden, Is.False);
                StageColours.ShowMissed = false;
                StageColours.Show(Reconstructed.Wrong, false);
                Assert.That(StageColours.AnyHidden, Is.True);
                StageColours.ShowAll();
                Assert.That((StageColours.ShowMissed, StageColours.Shows(Reconstructed.Wrong)), Is.EqualTo((true, true)));
            }
            finally
            {
                StageColours.ShowAll();
            }
        }

        private static Physics.Event From(string source, long entry)
        {
            var b = new EventBuilder();
            b.Header = new EventHeader { Entry = entry, Source = source };
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            return b.Build();
        }

        [Test]
        public void ThePlayerStepsWithinTheListOfTheEventShown()
        {
            var sameWas = EventPlayer.SameList;
            using (new KeptSession())
            {
                try
                {
                    EventPlayer.SameList = (a, b) => a.Header.Source == b.Header.Source;
                    EventPlayer.Listen();
                    EventPlayer.Clear();
                    // two lists, as they come: a file's events and a gun's, one among the other
                    EventPlayer.Add(From("file.root", 0)); // 0
                    EventPlayer.Add(From("gun", 0));       // 1
                    EventPlayer.Add(From("file.root", 1)); // 2
                    EventPlayer.Add(From("gun", 1));       // 3
                    EventPlayer.Add(From("file.root", 2)); // 4

                    EventPlayer.Show(0);
                    Assert.That(EventPlayer.InItsList, Is.EqualTo((0, 3)), "the first of the file's three");
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(2), "over the gun's event");
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(4));
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(0), "after the last of the list, its first");
                    Assert.That(EventPlayer.Previous());
                    Assert.That(EventPlayer.Index, Is.EqualTo(4), "before the first, the last");

                    EventPlayer.Show(1);
                    Assert.That(EventPlayer.InItsList, Is.EqualTo((0, 2)));
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(3));
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(1));

                    // alone in its list, an event has no other to go to
                    EventPlayer.Add(From("another.root", 0)); // 5
                    EventPlayer.Show(5);
                    Assert.That(EventPlayer.Next(), Is.False);
                    Assert.That(EventPlayer.Previous(), Is.False);
                    Assert.That(EventPlayer.Index, Is.EqualTo(5));

                    EventPlayer.SameList = null;
                    EventPlayer.Show(0);
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(1), "with no lists told apart, the one after");
                }
                finally
                {
                    EventPlayer.SameList = sameWas;
                }
            }
        }
    }
}
