using System;
using NUnit.Framework;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The reconstruction judged where the experiment says what its collections are (<see cref="CollectionRoles"/>): a
    /// step's hits are not the simulation and never missed; a reconstructed hit made through a step is judged by the
    /// step's particles and stands for the simulated hits of its readout cell (<see cref="CollectionRoles.ReadoutMask"/>),
    /// never for those of another detector near it whose cells can be compared; with no link, a step's hits of its cell
    /// still say what made it, where no simulated hit is there; a repeat is judged as any collection; and another
    /// declaration has the event judged again.
    /// </summary>
    public sealed class StepJudgementTests
    {
        private Func<string, CollectionRole> roles;
        private Func<string, double> fractions;
        private Func<string, ulong> masks;

        [SetUp]
        public void Keep()
        {
            roles = CollectionRoles.RoleOf;
            fractions = CollectionRoles.SamplingFractionOf;
            masks = CollectionRoles.ReadoutMaskOf;
            CollectionRoles.RoleOf = Declared;
            CollectionRoles.SamplingFractionOf = null;
            CollectionRoles.ReadoutMaskOf = Mask;
        }

        [TearDown]
        public void GiveBack()
        {
            CollectionRoles.RoleOf = roles;
            CollectionRoles.SamplingFractionOf = fractions;
            CollectionRoles.ReadoutMaskOf = masks;
        }

        // FibreLight and LayerProcessed are steps (the light of the fibres, counted at their ends; a layer's hits processed
        // before they are digitised), MergedHits a repeat; any other its own.
        private static CollectionRole Declared(string collection) =>
            collection == "FibreLight" || collection == "LayerProcessed" ? CollectionRole.Step
            : collection == "MergedHits" ? CollectionRole.Repeat : CollectionRole.Own;

        // FibreHits name the fibre in the upper 32 bits of their cell ids, which the readout leaves out.
        private static ulong Mask(string collection) => collection == "FibreHits" ? 0x00000000FFFFFFFFUL : ulong.MaxValue;

        private const ulong CellA = 0x100, CellB = 0x200, CellC = 0x300, CellD = 0x400, CellE = 0x500;

        // Two particles. Readout cell A: two fibres' simulated hits of particle 0 (one 5 cm from the reconstructed hit,
        // beyond FarCm), the step's hit, and a reconstructed hit linked to the step's hit only. Cell B, far away: a fibre's
        // simulated hit and the step's, nothing reconstructed. Cell C: the step's hit of particle 1 alone, and a
        // reconstructed hit with no link (a file that kept the step and not the simulated hits). A repeat's hit linked to
        // a fibre's simulated hit.
        private static Event Made(out int fibreNear, out int fibreFar, out int fibreAlone, out int light, out int lightAlone, out int recA, out int recC, out int merged)
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Pdg = 211, Charge = 1, Mass = 0.1396, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Pdg = 22, Mass = 0, Momentum = new Vec3(1, 1, 0), Parent = -1 });
            fibreNear = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreHits", Position = new Vec3(100, 0, 0), Energy = 0.01, CellId = (1UL << 32) | CellA, Particle = 0 });
            fibreFar = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreHits", Position = new Vec3(100, 6, 0), Energy = 0.01, CellId = (2UL << 32) | CellA, Particle = 0 });
            fibreAlone = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreHits", Position = new Vec3(100, 50, 0), Energy = 0.01, CellId = (3UL << 32) | CellB, Particle = 0 });
            light = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreLight", Position = new Vec3(100, 1, 0), Energy = 20, CellId = CellA, Particle = 0 });
            lightAlone = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreLight", Position = new Vec3(100, 50, 0), Energy = 3, CellId = CellB, Particle = 0 });
            int lightC = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreLight", Position = new Vec3(100, -80, 0), Energy = 7, CellId = CellC, Particle = 1 });
            recA = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "FibreRecHits", Position = new Vec3(100, 1, 0), Energy = 0.3, CellId = CellA, Particle = -1 });
            recC = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "FibreRecHits", Position = new Vec3(100, -80, 0), Energy = 0.1, CellId = CellC, Particle = -1 });
            merged = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "MergedHits", Position = new Vec3(100, 0, 0), Energy = 0.3, CellId = 0x9999, Particle = -1 });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "FibreRawHitLinks", Id = 0, From = new ItemRef(ItemKind.Hit, recA), To = new ItemRef(ItemKind.Hit, light), Weight = 1 });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "MergedHitLinks", Id = 1, From = new ItemRef(ItemKind.Hit, merged), To = new ItemRef(ItemKind.Hit, fibreNear), Weight = 1 });
            _ = lightC;
            return b.Build();
        }

        [Test]
        public void AStepsHitsAreNeverMissedAndWhatWasMadeThroughThemStandsForItsReadoutCell()
        {
            Event e = Made(out int fibreNear, out int fibreFar, out int fibreAlone, out int light, out int lightAlone, out int recA, out _, out _);
            RecoQuality q = RecoQuality.Compare(e);
            Assert.That(q.OfHit(recA), Is.EqualTo(Reconstructed.Good), "judged by the particle of the step's hit its link names");
            Assert.That(q.ParticlesOf(recA), Is.EqualTo(new[] { 0 }));
            Assert.That((q.HitMissed(fibreNear), q.HitMissed(fibreFar)), Is.EqualTo((false, false)), "the fibres of its readout cell, the far one too");
            Assert.That(q.HitMissed(fibreAlone), Is.True, "a fibre in a cell nothing was reconstructed in");
            Assert.That((q.HitMissed(light), q.HitMissed(lightAlone)), Is.EqualTo((false, false)), "a step's hits are never missed");
            Assert.That(q.Missed, Is.EqualTo(1));
            Assert.That((q.HasSimulation, q.HitsCompared), Is.EqualTo((true, true)));

            // the cell ids compared whole: the fibre beyond FarCm is no longer the reconstructed hit's
            CollectionRoles.ReadoutMaskOf = null;
            q = RecoQuality.Compare(e);
            Assert.That((q.HitMissed(fibreNear), q.HitMissed(fibreFar)), Is.EqualTo((false, true)), "only the fibre within FarCm, of the particle its link names");
        }

        // A file that kept the fibres' simulated hits and not those of a layer beside them. The layer's reconstructed hit,
        // made through its step, has no simulated hit in its cell (E); a fibre's simulated hit of the same particle lies
        // 2 cm from it, in a cell nothing was reconstructed in (D), and the fibres' cells are compared (A).
        [Test]
        public void WhatWasMadeThroughAStepStandsForNoHitOfAnotherDetectorWhoseCellsCanBeCompared()
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Pdg = 211, Charge = 1, Mass = 0.1396, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            int fibre = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreHits", Position = new Vec3(100, 0, 0), Energy = 0.01, CellId = (1UL << 32) | CellA, Particle = 0 });
            int fibreBeside = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreHits", Position = new Vec3(100, 40, 2), Energy = 0.01, CellId = (2UL << 32) | CellD, Particle = 0 });
            int light = b.Add(new Hit { Stage = Stage.Simulation, Collection = "FibreLight", Position = new Vec3(100, 0, 0), Energy = 20, CellId = CellA, Particle = 0 });
            int processed = b.Add(new Hit { Stage = Stage.Simulation, Collection = "LayerProcessed", Position = new Vec3(100, 40, 0), Energy = 0.002, CellId = CellE, Particle = 0 });
            int fibreRec = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "FibreRecHits", Position = new Vec3(100, 0, 0), Energy = 0.3, CellId = CellA, Particle = -1 });
            int layerRec = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "LayerRecHits", Position = new Vec3(100, 40, 0), Energy = 0.4, CellId = CellE, Particle = -1 });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "FibreRawHitLinks", Id = 0, From = new ItemRef(ItemKind.Hit, fibreRec), To = new ItemRef(ItemKind.Hit, light), Weight = 1 });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "LayerRawHitLinks", Id = 1, From = new ItemRef(ItemKind.Hit, layerRec), To = new ItemRef(ItemKind.Hit, processed), Weight = 1 });
            RecoQuality q = RecoQuality.Compare(b.Build());
            Assert.That(q.OfHit(layerRec), Is.EqualTo(Reconstructed.Good), "judged by the particle of its step's hit");
            Assert.That(q.ParticlesOf(layerRec), Is.EqualTo(new[] { 0 }));
            Assert.That(q.HitMissed(fibre), Is.False, "the fibre of the cell reconstructed");
            Assert.That(q.HitMissed(fibreBeside), Is.True, "of the same particle, 2 cm from the layer's hit, but in a cell nothing was reconstructed in");
            Assert.That(q.Missed, Is.EqualTo(1));
        }

        [Test]
        public void WithNoLinkAStepsHitsOfItsCellSayWhatMadeIt()
        {
            Event e = Made(out _, out _, out _, out _, out _, out _, out int recC, out _);
            RecoQuality q = RecoQuality.Compare(e);
            Assert.That(q.OfHit(recC), Is.EqualTo(Reconstructed.Good), "no simulated hit in its cell: the step's of its cell");
            Assert.That(q.ParticlesOf(recC), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void ARepeatIsJudgedAsAnyCollection()
        {
            Event e = Made(out int fibreNear, out _, out _, out _, out _, out _, out _, out int merged);
            RecoQuality q = RecoQuality.Compare(e);
            Assert.That(q.OfHit(merged), Is.EqualTo(Reconstructed.Good), "by its link to a fibre's simulated hit");
            Assert.That(q.HitMissed(fibreNear), Is.False);
        }

        [Test]
        public void AnotherDeclarationHasTheEventJudgedAgain()
        {
            Event e = Made(out _, out int fibreFar, out _, out _, out int lightAlone, out _, out _, out _);
            RecoQuality kept = RecoQuality.Of(e);
            Assert.That(RecoQuality.Of(e), Is.SameAs(kept), "worked out once");
            Assert.That(kept.HitMissed(lightAlone), Is.False);

            // no roles: the step's hits are simulated hits like any, the one nothing was reconstructed near missed
            CollectionRoles.RoleOf = null;
            RecoQuality judged = RecoQuality.Of(e);
            Assert.That(judged, Is.Not.SameAs(kept), "judged again");
            Assert.That(judged.HitMissed(lightAlone), Is.True);

            // no readout cells: judged again, the fibre beyond FarCm missed
            CollectionRoles.RoleOf = Declared;
            RecoQuality withCells = RecoQuality.Of(e);
            Assert.That(withCells.HitMissed(fibreFar), Is.False);
            CollectionRoles.ReadoutMaskOf = null;
            Assert.That(RecoQuality.Of(e).HitMissed(fibreFar), Is.True);
        }
    }
}
