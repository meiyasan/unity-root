using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// An event's name in a list (<see cref="EventNames"/>): its kind — the process its file names, else what its statuses
    /// say, else the experiment's classes its true Q² falls in, else its process in short — its Q² in two figures, what
    /// simulated it, the most telling first; a candidate's verdict in short; the truth's classes a classifier's is held
    /// against; the statuses read for a name without changing what the event's particles are; and what a layout says of its
    /// classes.
    /// </summary>
    public sealed class EventNamesTests
    {
        // An electron of 10 GeV on a proton of 100 GeV (massless), the electron coming out with 8 GeV at the angle that gives
        // it a Q² of q2: Q² = 2 E E′ (1 − cos θ), θ from the electron beam.
        private static Event Collision(double q2, string source = "Collision from collisions.root + fastsim + reconstruction", string process = null)
        {
            double cos = 1 - q2 / (2 * 10 * 8), sin = Math.Sqrt(1 - cos * cos);
            var b = new EventBuilder();
            b.Add(Generated(11, ParticleStatus.Intermediate, new Vec3(0, 0, -10)));
            b.Add(Generated(2212, ParticleStatus.Intermediate, new Vec3(0, 0, 100)));
            Particle lepton = Generated(11, ParticleStatus.Primary, new Vec3(8 * sin, 0, -8 * cos));
            lepton.Parent = 0;
            b.Add(lepton);
            b.Header = new EventHeader { Number = 6, Entry = 6, Source = source, Process = process };
            return b.Build();
        }

        private static Particle Generated(int pdg, ParticleStatus status, Vec3 momentum) =>
            new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = pdg, Status = status, Momentum = momentum, Parent = -1 };

        // An experiment's classes by Q², as samples of it might be made: those from 1 and from 10 GeV² overlap; under 1, photoproduction.
        private static IReadOnlyList<string> Samples(Kinematics k)
        {
            var classes = new List<string>();
            if (k.Q2 < 1) classes.Add("photoprod");
            if (k.Q2 >= 1) classes.Add("dis1");
            if (k.Q2 >= 10) classes.Add("dis10");
            return classes;
        }

        // The name a row of a fired collision gets, as the list makes it.
        private static string RowName(Event e)
        {
            Kinematics k = Kinematics.Compute(e);
            return EventNames.Named(EventNames.KindOf(e.Header.Process, Array.Empty<string>(), k), k, EventNames.SimulatorOf(e.Header.Source));
        }

        [Test]
        public void ARowIsNamedByItsKindItsQ2AndWhatSimulatedItTheMostTellingFirst()
        {
            Func<Kinematics, IReadOnlyList<string>> users = Kinematics.ClassesOf;
            try
            {
                Kinematics.ClassesOf = Samples;
                Assert.That(Kinematics.Compute(Collision(7.46)).Q2, Is.EqualTo(7.46).Within(1e-9), "the collision built");
                Assert.That(RowName(Collision(7.46)), Is.EqualTo("dis1 · Q² 7.5 · fastsim"), "the reconstruction is the R's to say");
                Assert.That(RowName(Collision(1.12, "Collision from collisions.root + Geant4 11.4.3 FTFP_BERT")), Is.EqualTo("dis1 · Q² 1.1 · G4"));
                Assert.That(RowName(Collision(50, "Collision from collisions.root")), Is.EqualTo("dis1/10 · Q² 50"), "overlapping samples: both, the second short");
                Assert.That(RowName(Collision(0.5, "plain.root")), Is.EqualTo("photoprod · Q² 0.5"));
                Assert.That(RowName(Collision(7.46, process: "DIS, Q² > 1 GeV²")), Is.EqualTo("DIS, Q² > 1 GeV² · Q² 7.5 · fastsim"), "the process the file names comes first");
                Kinematics.ClassesOf = null;
                Assert.That(RowName(Collision(7.46)), Is.EqualTo("NC DIS · Q² 7.5 · fastsim"), "an experiment without classes: the process in short");
            }
            finally
            {
                Kinematics.ClassesOf = users;
            }

            // the statuses' processes, collision by collision, one of several collisions once with how many
            Assert.That(EventNames.KindOf(null, new[] { "dis10", "jpsi" }, null), Is.EqualTo("dis10 + jpsi"));
            Assert.That(EventNames.KindOf(null, new[] { "dis1", "jpsi", "dis1" }, null), Is.EqualTo("dis1 ×2 + jpsi"));
            Assert.That(EventNames.KindOf("  ", null, null), Is.Empty, "nothing says it");
            // the gun's particles, and nothing at all
            Assert.That(EventNames.Named("10 × pi+ at 1 GeV/c", null, EventNames.SimulatorOf("Particle gun + Geant4 11.4.3 FTFP_BERT")), Is.EqualTo("10 × pi+ at 1 GeV/c · G4"));
            Assert.That(EventNames.Named("", null, ""), Is.EqualTo("event"));
        }

        [Test]
        public void SomeClassesAreOneWordEachAfterTheFirstWithoutWhatItShares()
        {
            Assert.That(EventNames.Classes(new[] { "dis1", "dis10" }), Is.EqualTo("dis1/10"));
            Assert.That(EventNames.Classes(new[] { "dis1", "dis10", "dis100", "dis1000" }), Is.EqualTo("dis1/10/100/1000"));
            Assert.That(EventNames.Classes(new[] { "cc100", "cc1000" }), Is.EqualTo("cc100/1000"));
            Assert.That(EventNames.Classes(new[] { "photoprod", "dis1" }), Is.EqualTo("photoprod/dis1"), "nothing shared before a number");
            Assert.That(EventNames.Classes(new[] { "q3to10", "q10to20" }), Is.EqualTo("q3to10/q10to20"), "more than the number differs");
            Assert.That(EventNames.Classes(Array.Empty<string>()), Is.Empty);
        }

        [Test]
        public void TheSourceSaysWhatSimulatedItTheReconstructionMadeHereLeftOut()
        {
            Assert.That(EventNames.MadeBy("Collision from collisions.root + fastsim + reconstruction"), Is.EqualTo(new[] { "fastsim" }));
            Assert.That(EventNames.MadeBy("Particle gun + Geant4 11.4.3 FTFP_BERT"), Is.EqualTo(new[] { "Geant4 11.4.3 FTFP_BERT" }));
            Assert.That(EventNames.SimulatorOf("Particle gun + Geant4 11.4.3 FTFP_BERT + reconstruction"), Is.EqualTo("G4"), "Geant4 in short, whatever its version and physics list");
            Assert.That(EventNames.SimulatorOf("/data/pions.edm4hep.root"), Is.Empty, "a source of one part");
            Assert.That(EventNames.SimulatorOf(null), Is.Empty);
        }

        [Test]
        public void KinematicsSayTheirProcessInShortAndQ2InTwoFigures()
        {
            Assert.That(new Kinematics { Q2 = 7.4 }.ShortName, Is.EqualTo("NC DIS"));
            Assert.That(new Kinematics { Q2 = 500, ChargedCurrent = true }.ShortName, Is.EqualTo("CC DIS"));
            Assert.That(new Kinematics { Q2 = 0.3 }.ShortName, Is.EqualTo("γp"));
            Assert.That(new Kinematics { Q2 = 5, HadronWhole = true }.ShortName, Is.EqualTo("excl./diffr."));
            Assert.That(new Kinematics { Q2 = 0.1, HadronWhole = true }.ShortName, Is.EqualTo("excl./diffr. γp"));

            Assert.That(Kinematics.Brief(7.46), Is.EqualTo("7.5"));
            Assert.That(Kinematics.Brief(1.12), Is.EqualTo("1.1"));
            Assert.That(Kinematics.Brief(9.96), Is.EqualTo("10"));
            Assert.That(Kinematics.Brief(50), Is.EqualTo("50"));
            Assert.That(Kinematics.Brief(230.4), Is.EqualTo("230"));
            Assert.That(Kinematics.Brief(0.523), Is.EqualTo("0.52"));
            Assert.That(Kinematics.Brief(0.0114), Is.EqualTo("0.011"));
            Assert.That(Kinematics.Brief(250000), Is.EqualTo("2.5 × 10⁵"), "beyond 10⁵ as Number writes it");

            Func<Kinematics, IReadOnlyList<string>> users = Kinematics.ClassesOf;
            try
            {
                Kinematics.ClassesOf = Samples;
                Assert.That(EventNames.ProcessSaid(Kinematics.Compute(Collision(7.46))), Is.EqualTo("dis1 (NC DIS, Q² 7.5)"));
                Kinematics.ClassesOf = null;
                Assert.That(EventNames.ProcessSaid(Kinematics.Compute(Collision(7.46))), Is.EqualTo("neutral-current DIS (Q² 7.5)"));
                Assert.That(EventNames.ProcessSaid(null), Is.Empty);
            }
            finally
            {
                Kinematics.ClassesOf = users;
            }
        }

        [Test]
        public void ACandidatesVerdictIsSaidShortItsClassAndProbabilityOrRejected()
        {
            Assert.That(EventNames.Found("dis10", 0.8147, true), Is.EqualTo("dis10 .81"));
            Assert.That(EventNames.Found("jpsi", 1.0, true), Is.EqualTo("jpsi 1.00"));
            Assert.That(EventNames.Found("rho", 0.00002, false), Is.EqualTo("✕ rho"), "rejected: the class it gave up on, faint");
            Assert.That(EventNames.Found("dis", double.NaN, null), Is.EqualTo("dis"));
            Assert.That(EventNames.Found("", 0.5, true), Is.Empty);
            Assert.That(EventNames.Probability(0.07), Is.EqualTo(".07"));
            Assert.That(EventNames.Probability(double.NaN), Is.Empty);

            Assert.That(EventNames.Odds(0.89161), Is.EqualTo("0.89"));
            Assert.That(EventNames.Odds(0.00039), Is.EqualTo("0.0004"));
            Assert.That(EventNames.Odds(0.00008), Is.EqualTo("8 × 10⁻⁵"));
            Assert.That(EventNames.Odds(double.NaN), Is.EqualTo("?"));
        }

        [Test]
        public void WhatAClassifierFoundIsHeldAgainstTheClassesTheTruthSays()
        {
            Func<Kinematics, IReadOnlyList<string>> users = Kinematics.ClassesOf;
            try
            {
                Kinematics.ClassesOf = Samples;
                Kinematics k = Kinematics.Compute(Collision(7.46));
                string[] known = { "dis1", "dis10", "jpsi", "rho" };
                List<string> truth = EventNames.TrueClasses("neutral-current DIS in words", new[] { "dis10" }, k, known);
                Assert.That(truth, Is.EqualTo(new[] { "dis10", "dis1" }), "the statuses' and the kinematics' classes, each once; a process in words is no class");
                Assert.That(EventNames.TrueClasses(null, null, k, known), Is.EqualTo(new[] { "dis1" }));
                Assert.That(EventNames.TrueClasses("dis", null, null, null), Is.EqualTo(new[] { "dis" }), "no classes known: none left out");
            }
            finally
            {
                Kinematics.ClassesOf = users;
            }
            Assert.That(EventNames.Agreement("dis10", new[] { "dis1" }), Is.EqualTo(-1), "Q² 7.46 is no sample of dis10's");
            Assert.That(EventNames.Agreement("dis10", new[] { "dis1", "dis10" }), Is.EqualTo(1), "the samples overlap: one of the truth's classes is enough");
            Assert.That(EventNames.Agreement("jpsi", Array.Empty<string>()), Is.EqualTo(0), "the truth names none");
            Assert.That(EventNames.Agreement(null, new[] { "dis1" }), Is.EqualTo(0), "nothing found");
        }

        // code + 100 × class + 10 000 × slot; background in bands of 10 within class 0
        private static GeneratorStatusCode Small() => new GeneratorStatusCode
        {
            ClassStep = 100, SlotStep = 10000, BandStep = 10, LargestCode = 9,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "band one", "band two" },
        };

        // A frame of particles with the statuses given (and one the simulation made of each), the statuses as a file gives them.
        private static Event Frame(params int[] statuses)
        {
            var b = new EventBuilder();
            var of = new List<ItemKey>();
            var values = new List<double>();
            for (int i = 0; i < statuses.Length; i++)
            {
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = 2 * i, Pdg = 211, Charge = 1, Status = ParticleStatus.Intermediate, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = 2 * i + 1, Pdg = 11, Charge = -1, Status = ParticleStatus.Secondary, Momentum = new Vec3(0, 1, 0), Parent = 2 * i });
                of.Add(new ItemKey(ItemKind.Particle, "MCParticles", 2 * i));
                of.Add(new ItemKey(ItemKind.Particle, "MCParticles", 2 * i + 1));
                values.Add(statuses[i]);
                values.Add(0);
            }
            b.Header = new EventHeader { Source = "frame.root", Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = values.ToArray(), Of = of.ToArray() } }) };
            return b.Build();
        }

        [Test]
        public void TheStatusesAreReadForANameWithoutChangingWhatTheParticlesAre()
        {
            Event e = Frame(10101, 20301, 11);
            ParticleStatus[] statuses = e.Particles.Status.ToArray();
            byte[] sources = e.Particles.Source.ToArray();
            Assert.That(Truth.ProcessesOf(e, Small()), Is.EqualTo(new[] { "alpha", "gamma" }));
            Assert.That(e.Particles.Status.ToArray(), Is.EqualTo(statuses), "a row's name does not change its particles");
            Assert.That(e.Particles.Source.ToArray(), Is.EqualTo(sources));
            Assert.That(e.BackgroundParticles, Is.Zero);
            Assert.That(Truth.ProcessesOf(e, null), Is.Empty, "no scheme");
            Assert.That(Truth.ProcessesOf(Frame(11), Small()), Is.Empty, "background alone: no process");

            // the truth of the event shown does set them
            Truth.Of(e, Small());
            Assert.That(e.BackgroundParticles, Is.EqualTo(2));
            Assert.That(e.Particles.Status[0], Is.EqualTo(ParticleStatus.Primary), "code 1: the final state");
        }

        [Test]
        public void ARowsKinematicsAreThoseItsStatusesSayWhetherOrNotItWasShown()
        {
            // a collision of class alpha (code + 100 × class) as a file gives it: the beams code 4, the lepton coming out code 1,
            // and a particle of background (band one); the reader, which knows no scheme, takes every status but 1 for history
            const double q2 = 7.46;
            double cos = 1 - q2 / (2 * 10 * 8), sin = Math.Sqrt(1 - cos * cos);
            var b = new EventBuilder();
            Particle AsRead(int id, int pdg, Vec3 momentum, int parent) =>
                new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = id, Pdg = pdg, Status = ParticleStatus.Intermediate, Momentum = momentum, Parent = parent };
            b.Add(AsRead(0, 11, new Vec3(0, 0, -10), -1));
            b.Add(AsRead(1, 2212, new Vec3(0, 0, 100), -1));
            b.Add(AsRead(2, 11, new Vec3(8 * sin, 0, -8 * cos), 0));
            b.Add(AsRead(3, 11, new Vec3(0, 0, -12), -1)); // the background's: no beam of the collision, however energetic
            int[] statuses = { 104, 104, 101, 11 };
            var of = new ItemKey[statuses.Length];
            var values = new double[statuses.Length];
            for (int i = 0; i < statuses.Length; i++)
            {
                of[i] = new ItemKey(ItemKind.Particle, "MCParticles", i);
                values[i] = statuses[i];
            }
            b.Header = new EventHeader { Source = "frame.root", Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = values, Of = of } }) };
            Event e = b.Build();

            Assert.That(Kinematics.Compute(e), Is.Null, "as read: no final state, so no lepton coming out");
            IReadOnlyList<string> processes = Truth.ProcessesOf(e, Small(), out Kinematics k);
            Assert.That(processes, Is.EqualTo(new[] { "alpha" }));
            Assert.That(k, Is.Not.Null, "the statuses say the final state");
            Assert.That(k.Q2, Is.EqualTo(q2).Within(1e-9));
            Assert.That(k.LeptonBeam, Is.EqualTo(0), "the background's electron is no beam");
            Assert.That(e.Particles.Status[2], Is.EqualTo(ParticleStatus.Intermediate), "nothing of the event set");
            Assert.That(e.BackgroundParticles, Is.Zero);

            // once shown, the event's own kinematics are the same
            Truth.Of(e, Small());
            Assert.That(Kinematics.Compute(e).Q2, Is.EqualTo(k.Q2).Within(1e-12));
            Truth.ProcessesOf(e, Small(), out Kinematics again);
            Assert.That(again.Q2, Is.EqualTo(k.Q2).Within(1e-12));
            Truth.ProcessesOf(e, null, out Kinematics without);
            Assert.That(without.Q2, Is.EqualTo(k.Q2).Within(1e-12), "no scheme: the event's statuses as they stand");
        }

        [Test]
        public void ALayoutSaysWhatItsClassesAreAndNamesThemByNumber()
        {
            var layout = new VerdictLayout
            {
                Classifier = "GNN", ClassCollection = "Label", ClassField = "weights[0]", ProbabilityField = "weights[1]", FakeField = "weights[2]",
                MultiplicityField = "weights[3]", AcceptedField = "weights[4]",
                ClassNames = new[] { "dis1", "dis10", "rho" }, ClassTitles = new[] { "NC DIS, Q² ≥ 1 GeV²", "NC DIS, Q² ≥ 10 GeV²" },
            };
            Assert.That(layout.TitleOf("dis10"), Is.EqualTo("NC DIS, Q² ≥ 10 GeV²"));
            Assert.That(layout.TitleOf("rho"), Is.Empty, "fewer titles than names: none said");
            Assert.That(layout.TitleOf("jpsi"), Is.Empty);
            Assert.That(layout.NameOf(1), Is.EqualTo("dis10"));
            Assert.That(layout.NameOf(7), Is.EqualTo("class 7"));
            Assert.That(new VerdictLayout { ClassNames = new[] { "a", "b" }, ClassesFromOne = true }.NameOf(1), Is.EqualTo("a"));

            // the class alone, from the label's numbers: no hit looked at
            var b = new EventBuilder();
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = 0, Energy = 1e-3, Particle = -1 });
            b.Header = new EventHeader { Number = 8, Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Label", Field = "weights", Values = new[] { 1, 0.8147, 0.00039, 1, 1 } } }) };
            Verdict v = Verdict.ClassOf(b.Build(), layout);
            Assert.That(v, Is.Not.Null);
            Assert.That((v.Class, v.ClassNumber, v.Accepted, v.Multiplicity), Is.EqualTo(("dis10", 1, (bool?)true, 1)));
            Assert.That(v.Probability, Is.EqualTo(0.8147).Within(1e-12));
            Assert.That(v.Fake, Is.EqualTo(0.00039).Within(1e-12));
            Assert.That(v.Slots, Is.Empty);
            var none = new EventBuilder();
            none.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = 0, Energy = 1e-3, Particle = -1 });
            Assert.That(Verdict.ClassOf(none.Build(), layout), Is.Null, "no label: no class");
        }
    }
}
