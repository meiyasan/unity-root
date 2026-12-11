using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The true kinematics of a lepton–hadron collision from the generator's record: the beams, the
    /// lepton coming out, Q², x, y; neutral or charged current; a hadron come out whole; the beams in
    /// words; the experiment's classes; and the caption that says them when nothing else does.
    /// </summary>
    public sealed class KinematicsTests
    {
        // An electron of 10 GeV against a proton of 100 GeV (massless, for round numbers), and the lepton
        // coming out with 8 GeV at pz = −7: q = (2, −√15, 0, −3), Q² = 20, P·q = 500, P·k = 2000:
        // y = 0.25, x = 0.02, W² = 980.
        private static Event Collision(int outPdg = 11, bool protonWhole = false, int hadronPdg = 2212, int nucleons = 1, bool withPion = false)
        {
            var b = new EventBuilder();
            b.Add(Generated(11, ParticleStatus.Intermediate, new Vec3(0, 0, -10)));
            b.Add(Generated(hadronPdg, ParticleStatus.Intermediate, new Vec3(0, 0, 100 * nucleons)));
            Particle lepton = Generated(outPdg, ParticleStatus.Primary, new Vec3(Math.Sqrt(15), 0, -7));
            lepton.Parent = 0;
            b.Add(lepton);
            if (withPion) b.Add(Generated(211, ParticleStatus.Primary, new Vec3(-Math.Sqrt(15), 0, 30)));
            if (protonWhole) b.Add(Generated(2212, ParticleStatus.Primary, new Vec3(0, 0, 97)));
            b.Header = new EventHeader { Number = 4, Entry = 4, Source = "collisions.root" };
            return b.Build();
        }

        private static Particle Generated(int pdg, ParticleStatus status, Vec3 momentum) =>
            new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = pdg, Status = status, Momentum = momentum, Parent = -1 };

        [Test]
        public void TheCollisionsQ2XAndYAreWorkedOutFromItsBeamsAndItsScatteredLepton()
        {
            Kinematics k = Kinematics.Compute(Collision(withPion: true));
            Assert.That(k, Is.Not.Null);
            Assert.That((k.LeptonBeam, k.HadronBeam, k.Scattered), Is.EqualTo((0, 1, 2)));
            Assert.That(k.Q2, Is.EqualTo(20).Within(1e-9));
            Assert.That(k.X, Is.EqualTo(0.02).Within(1e-12));
            Assert.That(k.Y, Is.EqualTo(0.25).Within(1e-12));
            Assert.That(k.W, Is.EqualTo(Math.Sqrt(980)).Within(1e-9));
            Assert.That((k.ChargedCurrent, k.HadronWhole), Is.EqualTo((false, false)));
            Assert.That(k.Line, Is.EqualTo("Q² = 20 GeV²  ·  x = 0.02  ·  y = 0.25"));
            Assert.That(k.Beams, Is.EqualTo("e⁻ 10 GeV × p 100 GeV"));
            Assert.That(k.ProcessName, Is.EqualTo("neutral-current DIS"));
        }

        [Test]
        public void ANeutrinoComingOutIsAChargedCurrentAndAWholeProtonAnExclusiveOrDiffractiveScattering()
        {
            Kinematics cc = Kinematics.Compute(Collision(outPdg: 12));
            Assert.That((cc.ChargedCurrent, cc.ProcessName), Is.EqualTo((true, "charged-current DIS")));
            Assert.That(cc.Q2, Is.EqualTo(20).Within(1e-9));
            Kinematics whole = Kinematics.Compute(Collision(protonWhole: true));
            Assert.That((whole.HadronWhole, whole.ProcessName), Is.EqualTo((true, "exclusive or diffractive scattering")));
        }

        [Test]
        public void ANucleusBeamIsTakenPerNucleon()
        {
            Kinematics k = Kinematics.Compute(Collision(hadronPdg: 1000791970, nucleons: 197));
            Assert.That(k.Nucleons, Is.EqualTo(197));
            Assert.That(k.Beams, Is.EqualTo("e⁻ 10 GeV × Au197 100 GeV/u"));
            Assert.That(k.X, Is.EqualTo(0.02).Within(1e-12), "x per nucleon");
        }

        [Test]
        public void TheLeptonComingFromTheBeamIsTheScatteredOneEvenIfAnotherHasMoreEnergy()
        {
            var b = new EventBuilder();
            b.Add(Generated(11, ParticleStatus.Intermediate, new Vec3(0, 0, -10)));
            b.Add(Generated(2212, ParticleStatus.Intermediate, new Vec3(0, 0, 100)));
            Particle scattered = Generated(11, ParticleStatus.Primary, new Vec3(Math.Sqrt(15), 0, -7));
            scattered.Parent = 0;
            b.Add(scattered);
            Particle decay = Generated(11, ParticleStatus.Primary, new Vec3(0, 1, 30)); // of a J/ψ, say: more energy
            decay.Parent = 1;
            b.Add(decay);
            Assert.That(Kinematics.Compute(b.Build()).Scattered, Is.EqualTo(2));
        }

        [Test]
        public void AParticleGunHasNoKinematics()
        {
            var b = new EventBuilder();
            b.Add(Generated(11, ParticleStatus.Primary, new Vec3(0, 1, 5)));
            b.Add(Generated(211, ParticleStatus.Primary, new Vec3(1, 0, 5)));
            Assert.That(Kinematics.Compute(b.Build()), Is.Null);
            Assert.That(Kinematics.Compute(null), Is.Null);
        }

        [Test]
        public void NumbersKeepTheFiguresThatMeanSomething()
        {
            Assert.That(Kinematics.Number(7.43), Is.EqualTo("7.43"));
            Assert.That(Kinematics.Number(23.46), Is.EqualTo("23.5"));
            Assert.That(Kinematics.Number(1234), Is.EqualTo("1234"));
            Assert.That(Kinematics.Number(0.0021), Is.EqualTo("0.0021"));
            Assert.That(Kinematics.Number(0.37), Is.EqualTo("0.37"));
            Assert.That(Kinematics.Number(0.000034), Is.EqualTo("3.4 × 10⁻⁵"));
            Assert.That(Kinematics.Number(250000), Is.EqualTo("2.5 × 10⁵"));
        }

        [Test]
        public void TheCaptionSaysWhereAnEventComesFromInShort()
        {
            Assert.That(OutreachDisplay.SourceInShort("Collision from plain.reconstructed.root + Geant4 11.4.3 FTFP_BERT"), Is.EqualTo("plain.reconstructed.root  ·  Geant4"));
            Assert.That(OutreachDisplay.SourceInShort("Particle gun + Geant4 11.4.3 FTFP_BERT + reconstruction"), Is.EqualTo("Particle gun  ·  Geant4  ·  reconstruction"));
            Assert.That(OutreachDisplay.SourceInShort("Geant4 11.4.3"), Is.EqualTo("Geant4"));
            Assert.That(OutreachDisplay.SourceInShort("/Users/someone/My Project/var/pions.edm4hep.root"), Is.EqualTo("pions.edm4hep.root"));
            Assert.That(OutreachDisplay.SourceInShort("builder.root"), Is.EqualTo("builder.root"));
            Assert.That(OutreachDisplay.SourceInShort(null), Is.Empty);
        }

        [Test]
        public void WithoutAProcessNamedTheCaptionSaysTheKinematicsAndTheExperimentsClasses()
        {
            Func<Kinematics, IReadOnlyList<string>> users = Kinematics.ClassesOf;
            GeneratorStatusCode usersCode = Truth.Code;
            VerdictLayout usersLayout = Verdict.Layout;
            EventFilter usersFilter = EventFilter.Current;
            EventFilter.Current = new EventFilter();
            try
            {
                Truth.Code = null;
                Verdict.Layout = null;
                Kinematics.ClassesOf = k => k.Q2 >= 10 ? new[] { "q1", "q10" } : new[] { "q1" };
                string view = OutreachDisplay.ViewDescription();
                List<string> Lines(OutreachLook look, Event e)
                {
                    List<string> lines = OutreachDisplay.CaptionLines(look, e, 0);
                    string stage = OutreachDisplay.StageDescription(e);
                    lines.RemoveAll(line => (view.Length > 0 && line.Contains(view)) || (stage.Length > 0 && line.Contains(stage)));
                    return lines;
                }
                Assert.That(Truth.ProcessLine(Collision()), Is.EqualTo("Process: neutral-current DIS (q1 or q10)"));
                CollectionAssert.AreEqual(new[] { "Process: neutral-current DIS (q1 or q10)", "Q² = 20 GeV²  ·  x = 0.02  ·  y = 0.25", "e⁻ 10 GeV × p 100 GeV", "Event 4", "collisions.root" },
                    Lines(new OutreachLook(), Collision()));
                var old = new OutreachLook { Lines = "{process}\n{runevent}" }; // written before the kinematics were worked out
                CollectionAssert.AreEqual(new[] { "Process: neutral-current DIS (q1 or q10)", "Q² = 20 GeV²  ·  x = 0.02  ·  y = 0.25", "e⁻ 10 GeV × p 100 GeV", "Event 4" },
                    Lines(old, Collision()));
                Kinematics.ClassesOf = null;
                Assert.That(Truth.ProcessLine(Collision()), Is.EqualTo("Process: neutral-current DIS"), "an experiment without classes: the process alone");
                var gun = new EventBuilder();
                gun.Add(Generated(211, ParticleStatus.Primary, new Vec3(1, 0, 5)));
                gun.Header = new EventHeader { Entry = 2, Source = "Particle gun" };
                CollectionAssert.AreEqual(new[] { "Event 2", "Particle gun" }, Lines(new OutreachLook(), gun.Build()), "a particle gun: no kinematics, no line for them");
            }
            finally
            {
                Kinematics.ClassesOf = users;
                Truth.Code = usersCode;
                Verdict.Layout = usersLayout;
                EventFilter.Current = usersFilter;
            }
        }
    }
}
