using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The ground truth an experiment writes into its particles' generator statuses: the process and the
    /// collision of each particle, the background's bands (below the first class, where a scheme starts its
    /// classes above them), recovered when the status went through a 16-bit field; the event's processes, its
    /// background, and its hits' collisions; and what the simulation made of something the file does not hold,
    /// of no collision it names.
    /// </summary>
    public sealed class TruthTests
    {
        // code + 100 × class + 10 000 × slot; background in bands of 10 within class 0; three classes of physics
        private static GeneratorStatusCode Small(bool through16Bits = false) => new GeneratorStatusCode
        {
            ClassStep = 100, SlotStep = 10000, BandStep = 10, LargestCode = 9, Through16Bits = through16Bits,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "band one", "band two" },
        };

        // A scheme as wide as a real one: codes to 200 and 999, class × 10 000 up to 26, bands of 1000.
        private static GeneratorStatusCode Wide()
        {
            var names = new string[27];
            for (int i = 0; i < names.Length; i++) names[i] = "c" + i;
            return new GeneratorStatusCode
            {
                ClassStep = 10000, SlotStep = 1000000, BandStep = 1000, LargestCode = 200, MoreCodes = new[] { 999 }, Through16Bits = true,
                ClassNames = names, BandNames = new[] { "b1", "b2", "b3", "b4", "b5", "b6" },
            };
        }

        [Test]
        public void AStatusSaysItsClassBandSlotAndCode()
        {
            GeneratorStatusCode code = Small();
            GeneratorStatusCode.Origin o = code.Decode(20201);
            Assert.That((o.Slot, o.Class, o.Band, o.Code), Is.EqualTo((2, 2, 0, 1)));
            Assert.That(code.Name(o), Is.EqualTo("beta"));
            o = code.Decode(21);
            Assert.That((o.Class, o.Band, o.Code, o.IsBackground), Is.EqualTo((0, 2, 1, true)));
            Assert.That(code.Name(o), Is.EqualTo("band two"));
            o = code.Decode(4);
            Assert.That((o.Known, code.Name(o)), Is.EqualTo((false, "")), "the generator's own code: nothing said");
            Assert.That(code.Decode(0).Known, Is.False, "made by the simulation");
        }

        [Test]
        public void AStatusThatLostItsHighBitsIsRecoveredAsTheOneValueItCanComeFrom()
        {
            GeneratorStatusCode code = Wide();
            // 200001 % 65536 = 3393: not band 3's code 393, but class 20's code 1
            GeneratorStatusCode.Origin o = code.Decode(200001 % 65536);
            Assert.That((o.Class, o.Code, o.Recovered), Is.EqualTo((20, 1, true)));
            Assert.That(code.Decode(70001 % 65536).Class, Is.EqualTo(7));
            Assert.That(code.Decode(260001 % 65536).Class, Is.EqualTo(26));
            Assert.That(code.Decode(260999 % 65536).Class, Is.EqualTo(26), "the largest value of the scheme");
            Assert.That(code.Decode(70999 % 65536).Class, Is.EqualTo(7), "5463: band 5 would leave 463, no generator's code");
            // what never went over stays as it is
            o = code.Decode(3001);
            Assert.That((o.Class, o.Band, o.Code, o.Recovered), Is.EqualTo((0, 3, 1, false)));
            Assert.That(code.Decode(10001).Class, Is.EqualTo(1));
            Assert.That(code.Decode(1).Known, Is.False);
            Assert.That(code.Decode(999).Known, Is.False, "a generator's large code of its own");
            // every value of the scheme comes back as itself
            for (int c = 1; c <= 26; c++)
                for (int s = 0; s <= 1000; s++)
                {
                    if (s > 200 && s != 999) continue;
                    if (s == 0 && c == 0) continue;
                    GeneratorStatusCode.Origin back = code.Decode((10000 * c + s) % 65536);
                    Assert.That((back.Class, back.Code), Is.EqualTo((c, s)), $"class {c}, code {s}");
                }
            for (int b = 1; b <= 6; b++)
                for (int s = 0; s <= 1000; s++)
                {
                    if (s > 200 && s != 999) continue;
                    GeneratorStatusCode.Origin back = code.Decode(1000 * b + s);
                    Assert.That((back.Class, back.Band, back.Code), Is.EqualTo((0, b, s)), $"band {b}, code {s}");
                }
            // a status written whole keeps its collision
            o = code.Decode(2 * 1000000 + 140001);
            Assert.That((o.Slot, o.Class, o.Code), Is.EqualTo((2, 14, 1)));
        }

        // Streams of 1000: the background's bands 1 to 9 below 10 000, then a class every 1000 from there; a
        // collision of the frame every 1 000 000.
        private static GeneratorStatusCode Streams(int classes = 26, int largestCode = 999, bool through16Bits = false)
        {
            var names = new string[classes + 1];
            names[0] = "background";
            for (int i = 1; i < names.Length; i++) names[i] = "c" + i;
            return new GeneratorStatusCode
            {
                ClassStep = 1000, FirstClassAt = 10000, BandStep = 1000, SlotStep = 1000000, LargestCode = largestCode, Through16Bits = through16Bits,
                ClassNames = names, BandNames = new[] { "b1", "b2", "b3", "b4", "b5", "b6" },
            };
        }

        [Test]
        public void AClassesFirstStatusAboveTheBandsSaysWhereTheClassesStart()
        {
            GeneratorStatusCode code = Streams();
            GeneratorStatusCode.Origin o = code.Decode(10001);
            Assert.That((o.Class, o.Band, o.Code, code.Name(o)), Is.EqualTo((1, 0, 1, "c1")), "the first class at 10 000");
            Assert.That((code.Decode(10999).Class, code.Decode(10999).Code), Is.EqualTo((1, 999)));
            Assert.That((code.Decode(11000).Class, code.Decode(11000).Code), Is.EqualTo((2, 0)), "the next class 1000 on");
            Assert.That(code.Name(code.Decode(35001)), Is.EqualTo("c26"), "the last");
            Assert.That(code.Name(code.Decode(36001)), Is.EqualTo("class 27"), "a class without a name");
            // below the first class: the background's bands, named or not, and the generator's own codes
            o = code.Decode(2001);
            Assert.That((o.Class, o.Band, o.Code, o.IsBackground, code.Name(o)), Is.EqualTo((0, 2, 1, true, "b2")));
            o = code.Decode(9001);
            Assert.That((o.Class, o.Band, code.Name(o)), Is.EqualTo((0, 9, "background 9")), "a band without a name, still below the classes");
            Assert.That(code.Decode(999).Known, Is.False, "the generator's own code");
            // a collision of the frame above them all
            o = code.Decode(2 * 1000000 + 17001);
            Assert.That((o.Slot, o.Class, o.Code), Is.EqualTo((2, 8, 1)));
            // without a first class of its own the classes start at one step, as ever
            code.FirstClassAt = 0;
            Assert.That((code.Decode(2001).Class, code.Decode(2001).Code), Is.EqualTo((2, 1)));
        }

        [Test]
        public void AStatusThatLostItsHighBitsIsRecoveredUpToTheLastClassAfterTheFirst()
        {
            // 100 classes from 10 000: the largest status, 109 200 (class 100's code 200), is over 16 bits
            GeneratorStatusCode code = Streams(100, 200, true);
            // 105001 % 65536 = 39465: not class 30's code 465, no generator's, but class 96's code 1
            GeneratorStatusCode.Origin o = code.Decode(105001 % 65536);
            Assert.That((o.Class, o.Code, o.Recovered), Is.EqualTo((96, 1, true)));
            o = code.Decode(39001);
            Assert.That((o.Class, o.Code, o.Recovered), Is.EqualTo((30, 1, false)), "what never went over stays as it is");
            // a scheme whose statuses all fit in 16 bits (to 35 200) has nothing to recover: a status it cannot
            // write is not taken for another
            code = Streams(26, 200, true);
            Assert.That(code.Name(code.Decode(35001)), Is.EqualTo("c26"));
            Assert.That(code.Decode(39465).Known, Is.False, "class 30's code 465: no value of the scheme");
        }

        // Two collisions of the frame and a band of background, each a particle and what the simulation
        // made of it (status 0), and a hit of each.
        private static Event Frame(params int[] statuses)
        {
            var b = new EventBuilder();
            var of = new List<ItemKey>();
            var values = new List<double>();
            for (int i = 0; i < statuses.Length; i++)
            {
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Id = 2 * i, Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = 2 * i + 1, Pdg = 11, Charge = -1, Status = ParticleStatus.Secondary, Momentum = new Vec3(0, 1, 0), Parent = 2 * i });
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerHits", Id = i, Position = new Vec3(10, i, 0), Energy = 1e-4, Particle = 2 * i + 1 });
                of.Add(new ItemKey(ItemKind.Particle, "MCParticles", 2 * i));
                of.Add(new ItemKey(ItemKind.Particle, "MCParticles", 2 * i + 1));
                values.Add(statuses[i]);
                values.Add(0);
            }
            b.Header = new EventHeader { Source = "frame.root", Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = values.ToArray(), Of = of.ToArray() } }) };
            return b.Build();
        }

        [Test]
        public void TheEventsProcessesAreItsCollisionsAndItsBackgroundIsToldApart()
        {
            GeneratorStatusCode code = Small();
            Event e = Frame(10101, 20301, 11);
            Truth truth = Truth.Of(e, code);
            Assert.That(truth.Processes, Is.EqualTo(new[] { "alpha", "gamma" }));
            Assert.That(truth.Line, Is.EqualTo("Processes: alpha · gamma"));
            Assert.That(truth.Slots, Is.EqualTo(new[] { 1, 1, 2, 2, 0, 0 }), "what the simulation made is its parent's");
            Assert.That(e.Particles.Source.ToArray(), Is.EqualTo(new byte[] { 0, 0, 0, 0, 1, 1 }), "the band of background is its source");
            Assert.That(e.BackgroundParticles, Is.EqualTo(2));
            Assert.That(new[] { truth.SlotOfHit(e, 0), truth.SlotOfHit(e, 1), truth.SlotOfHit(e, 2) }, Is.EqualTo(new[] { 1, 2, 0 }));

            // without collisions said, each process is one
            e = Frame(201, 301, 201);
            truth = Truth.Of(e, code);
            Assert.That(truth.Line, Is.EqualTo("Processes: beta · gamma"));
            Assert.That(truth.Slots, Is.EqualTo(new[] { 1, 1, 2, 2, 1, 1 }));
            Assert.That(Truth.Of(Frame(201), code).Line, Is.EqualTo("Process: beta"));
        }

        // Particles with the statuses a file gives them, each with its parent's index (status 0: what the
        // simulation made), and a hit of each.
        private static Event WithStatuses(params (int Status, int Parent)[] particles)
        {
            var b = new EventBuilder();
            var of = new ItemKey[particles.Length];
            var values = new double[particles.Length];
            for (int i = 0; i < particles.Length; i++)
            {
                bool generated = particles[i].Status != 0;
                b.Add(new Particle
                {
                    Stage = generated ? Stage.Generator : Stage.Simulation, Collection = "MCParticles", Id = i, Pdg = generated ? 211 : 11, Charge = 1,
                    Status = generated ? ParticleStatus.Primary : ParticleStatus.Secondary, Momentum = new Vec3(1, 0, 0), Time = i, Parent = particles[i].Parent,
                });
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerHits", Id = i, Position = new Vec3(10, i, 0), Energy = 1e-4, Particle = i });
                of[i] = new ItemKey(ItemKind.Particle, "MCParticles", i);
                values[i] = particles[i].Status;
            }
            b.Header = new EventHeader { Source = "frame.root", Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "MCParticles", Field = Truth.StatusField, Values = values, Of = of } }) };
            return b.Build();
        }

        [Test]
        public void WhatTheSimulationMadeOfWhatTheFileDoesNotHoldIsOfNoCollision()
        {
            // A frame: collision 1's particle and what the simulation made of it; the background's likewise; a line of
            // what the simulation made whose first has no parent (a frame keeps what was made in its time, not always
            // what made it), listed after its children as a file may, and a second child of it; and a particle whose
            // status says no process, with its child.
            Event e = WithStatuses((10101, -1), (0, 0), (11, -1), (0, 2), (0, 5), (0, 6), (0, -1), (0, 5), (1, -1), (0, 8));
            Truth truth = Truth.Of(e, Small());
            Assert.That(truth.Processes, Is.EqualTo(new[] { "alpha" }));
            const byte none = Truth.NoCollision;
            Assert.That(e.Particles.Source.ToArray(), Is.EqualTo(new byte[] { 0, 0, 1, 1, none, none, none, none, 0, 0 }),
                "the line without an ancestor that has a status is of no collision the file names; a status that names no process is still an ancestor");
            Assert.That(truth.CutOff, Is.EqualTo(4));
            Assert.That(truth.Slots, Is.EqualTo(new[] { 1, 1, 0, 0, 0, 0, 0, 0, 0, 0 }), "none of it is the collision's");
            Assert.That(truth.SlotOfHit(e, 7), Is.EqualTo(0), "nor are its hits");
            Assert.That(truth.Origins[6].Known, Is.False, "and no band of background names it");
            Assert.That(e.Particles.IsBackground(4) && e.Particles.IsBackground(7), Is.True, "drawn as the background is, and hidden with it");
            Assert.That(e.BackgroundParticles, Is.EqualTo(6), "counted with the background, out of the collision's counts");
            Assert.That(e.Particles.Status.ToArray(), Is.EqualTo(new[]
            {
                ParticleStatus.Primary, ParticleStatus.Secondary, ParticleStatus.Primary, ParticleStatus.Secondary, ParticleStatus.Secondary,
                ParticleStatus.Secondary, ParticleStatus.Secondary, ParticleStatus.Secondary, ParticleStatus.Primary, ParticleStatus.Secondary,
            }), "what each is stays as read");

            // processes said without a background: the same
            e = WithStatuses((10101, -1), (0, -1));
            Assert.That(Truth.Of(e, Small()).CutOff, Is.EqualTo(1));
            Assert.That(e.Particles.Source.ToArray(), Is.EqualTo(new byte[] { 0, none }));

            // statuses that say nothing: no truth, and nothing told apart
            e = WithStatuses((1, -1), (0, -1));
            Assert.That(Truth.Of(e, Small()), Is.Null);
            Assert.That(e.Particles.Source.ToArray(), Is.EqualTo(new byte[] { 0, 0 }));
            Assert.That(e.HasBackground, Is.False);
        }

        [Test]
        public void AnEventWhoseStatusesSayNothingHasNoTruth()
        {
            Event plain = Frame(1, 2);
            Assert.That(Truth.Of(plain, Small()), Is.Null, "the generator's own codes");
            Assert.That(plain.Particles.Status.ToArray(), Is.EqualTo(new[] { ParticleStatus.Primary, ParticleStatus.Secondary, ParticleStatus.Primary, ParticleStatus.Secondary }),
                "the statuses stay as read (a truth would make status 2 the generator's history)");
            Assert.That(plain.Particles.Source.ToArray(), Is.EqualTo(new byte[4]), "and nothing is taken for background");
            Event unread = Frame(201);
            Assert.That(Truth.Of(unread, null), Is.Null, "no scheme");
            Assert.That(unread.Particles.Status.ToArray(), Is.EqualTo(new[] { ParticleStatus.Primary, ParticleStatus.Secondary }), "the statuses stay as read");
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Status = ParticleStatus.Primary, Parent = -1 });
            Assert.That(Truth.Of(b.Build(), Small()), Is.Null, "no statuses read");
        }

        [Test]
        public void TheProcessLineIsTheFilesElseTheStatuses()
        {
            GeneratorStatusCode before = Truth.Code;
            try
            {
                Truth.Code = Small();
                Assert.That(Truth.ProcessLine(Frame(201)), Is.EqualTo("Process: beta"));
                Event named = Frame(201);
                var header = named.Header;
                Assert.That(Truth.ProcessLine(new EventBuilder { Header = new EventHeader { Process = "DIS" } }.Build()), Is.EqualTo("Process: DIS"));
                Truth.Code = null;
                Assert.That(Truth.ProcessLine(Frame(201)), Is.Empty);
            }
            finally
            {
                Truth.Code = before;
            }
        }
    }
}
