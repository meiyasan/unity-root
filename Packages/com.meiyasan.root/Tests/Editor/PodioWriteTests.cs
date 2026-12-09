using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RootView.Bridge;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// Events written as an EDM4hep file (root-bridge write-podio) and read back by the bridge's own reader;
    /// each primary of a gun's event simulated here written once; one event of the gun reconstructed by an
    /// experiment's command and its result taken into its row.
    /// </summary>
    public sealed class PodioWriteTests
    {
        // The bridge as it is now, not a failure kept from earlier in the editor's session (a timeout that has passed).
        [OneTimeSetUp]
        public void AskTheBridgeAgain() => Toolchain.AskBridgeAgain();

        private static readonly Vec3 PionMomentum = new Vec3(0.3, 0.4, 1.2), MuonMomentum = new Vec3(-0.5, 0.1, 2.0);

        // A gun's event as Geant4Tools makes it: the gun's primaries (and the beams), then what Geant4 made of
        // them, its own copy of each primary first. Muon dropped by the simulation when muonSimulated is false.
        private static Event GunEvent(long number, bool muonSimulated = true, bool withDisk = true)
        {
            var b = new EventBuilder { Header = new EventHeader { Run = 7, Number = number, Entry = number, Source = "Particle gun + Geant4 11.4.3 FTFP_BERT", Timestamp = 1700000000 + number } };
            int pion = b.Add(new Particle { Stage = Stage.Generator, Collection = ParticleGun.Collection, Id = 0, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Primary, Vertex = new Vec3(0.1, 0, 0), Momentum = PionMomentum, Time = 0.5, Parent = -1 });
            int muon = b.Add(new Particle { Stage = Stage.Generator, Collection = ParticleGun.Collection, Id = 1, Pdg = 13, Charge = -1, Mass = 0.10566, Status = ParticleStatus.Primary, Momentum = MuonMomentum, Parent = -1 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = ParticleGun.BeamCollection, Id = -11, Pdg = 11, Charge = -1, Mass = 0.000511, Status = ParticleStatus.Intermediate, Vertex = new Vec3(0, 0, -500), Momentum = new Vec3(0, 0, 10), Parent = -1 });
            // a background particle merged in: not the event's own
            b.Add(new Particle { Stage = Stage.Generator, Collection = "Background", Id = 0, Pdg = 22, Status = ParticleStatus.Primary, Momentum = new Vec3(0, 1, 0), Parent = -1, Source = 1 });
            b.Add(new TrackPoint { Stage = Stage.Generator, Collection = ParticleGun.Collection, Position = new Vec3(0.1, 0, 0), Momentum = PionMomentum, HasMomentum = true, Owner = new ItemRef(ItemKind.Particle, pion) });
            int g4Pion = b.Add(new Particle { Stage = Stage.Simulation, Collection = "Geant4", Id = 0, Pdg = 211, Charge = 1, Mass = 0.13957, Status = ParticleStatus.Primary, Vertex = new Vec3(0.1, 0, 0), Momentum = PionMomentum, Time = 0.5, Endpoint = new Vec3(30, 40, 120), HasEndpoint = true, Parent = -1 });
            int g4Muon = -1;
            if (muonSimulated)
                g4Muon = b.Add(new Particle { Stage = Stage.Simulation, Collection = "Geant4", Id = 1, Pdg = 13, Charge = -1, Mass = 0.10566, Status = ParticleStatus.Primary, Momentum = MuonMomentum, Endpoint = new Vec3(-50, 10, 200), HasEndpoint = true, Parent = -1 });
            int electron = b.Add(new Particle { Stage = Stage.Simulation, Collection = "Geant4", Id = 2, Pdg = 11, Charge = -1, Mass = 0.000511, Status = ParticleStatus.Secondary, Vertex = new Vec3(3, 4, 12), Momentum = new Vec3(0.01, 0, 0), Time = 1.5, Endpoint = new Vec3(3.2, 4, 12), HasEndpoint = true, Parent = g4Pion });
            b.Add(new TrackPoint { Stage = Stage.Simulation, Collection = "Geant4", Position = new Vec3(30, 40, 120), Momentum = new Vec3(0.1, 0.1, 0.4), HasMomentum = true, Owner = new ItemRef(ItemKind.Particle, g4Pion) });
            // two particles in one cell; a deposit in the world's air; scoring surfaces (no energy)
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Calorimeter", Position = new Vec3(10, 20, 30), Energy = 0.25, Time = 2.0, CellId = 12345678901234UL, Particle = g4Pion });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Calorimeter", Position = new Vec3(10.1, 20, 30), Energy = 0.05, Time = 2.5, CellId = 12345678901234UL, Particle = electron });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Air (world)", Position = new Vec3(1, 2, 3), Energy = 0.001, Time = 0.7, CellId = 5, Particle = g4Muon >= 0 ? g4Muon : muon });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "barrel 1", Position = new Vec3(5, 6, 7), Energy = 0, Time = 0.9, CellId = 1, Particle = g4Pion });
            if (withDisk) b.Add(new Hit { Stage = Stage.Simulation, Collection = "disk −1", Position = new Vec3(0, 1, -50), Energy = 0, Time = 1.9, CellId = 2, Particle = g4Muon >= 0 ? g4Muon : muon });
            b.Add(new Link { Stage = Stage.Simulation, Collection = "links", From = new ItemRef(ItemKind.Particle, electron), To = new ItemRef(ItemKind.Particle, g4Pion), Weight = 1 });
            return b.Build();
        }

        private static int Find(Event e, Stage stage, int pdg)
        {
            for (int i = 0; i < e.Particles.Count; i++)
                if (e.Particles.Stage[i] == stage && e.Particles.Pdg[i] == pdg) return i;
            return -1;
        }

        [Test]
        public void FoldingKeepsTheGunsPrimariesWithWhereGeant4EndedThem()
        {
            Event e = GunEvent(1);
            Event folded = EventMerge.FoldPrimaries(e);
            Assert.That(folded.Particles.Count, Is.EqualTo(e.Particles.Count - 2), "each Geant4 copy of a primary goes");
            Assert.That(folded.Count(ItemKind.Particle, Stage.Simulation), Is.EqualTo(1), "the secondary alone stays of the simulation");
            int pion = Find(folded, Stage.Generator, 211), muon = Find(folded, Stage.Generator, 13), electron = Find(folded, Stage.Simulation, 11);
            Assert.That(folded.Particles.HasEndpoint[pion], Is.True);
            Assert.That((folded.Particles.Endpoint[pion] - new Vec3(30, 40, 120)).Magnitude, Is.LessThan(1e-12), "where Geant4 ended it");
            Assert.That((folded.Particles.Endpoint[muon] - new Vec3(-50, 10, 200)).Magnitude, Is.LessThan(1e-12));
            Assert.That(folded.Particles.Parent[electron], Is.EqualTo(pion), "the secondary's parent is the gun's pion now");
            Assert.That(folded.Hits.Particle[0], Is.EqualTo(pion), "and so is the hit's particle");
            Assert.That(folded.Hits.Particle[2], Is.EqualTo(muon));
            Assert.That(folded.TrackPoints.Owner.ToArray().All(o => o.Index == pion), "every point of the pion is the pion's");
            Assert.That(folded.Links.To[0], Is.EqualTo(new ItemRef(ItemKind.Particle, pion)), "a link too");
            int beam = Find(folded, Stage.Generator, 11);
            Assert.That(folded.CollectionName(ItemKind.Particle, beam), Is.EqualTo(ParticleGun.BeamCollection), "the beam is left alone");
            Assert.That(folded.Particles.HasEndpoint[beam], Is.False);
            Assert.That(folded.BackgroundParticles, Is.EqualTo(1), "the background stays for the writer to leave out");
            Assert.That(EventMerge.FoldPrimaries(folded).Particles.Count, Is.EqualTo(folded.Particles.Count), "folding twice changes nothing");
        }

        [Test]
        public void APrimaryGeant4DidNotSimulateIsPairedByItsPdgAndMomentum()
        {
            Event e = GunEvent(1, muonSimulated: false);
            Event folded = EventMerge.FoldPrimaries(e);
            int pion = Find(folded, Stage.Generator, 211), muon = Find(folded, Stage.Generator, 13);
            Assert.That(Find(folded, Stage.Simulation, 211), Is.EqualTo(-1), "the pion's copy is found without the order");
            Assert.That(folded.Particles.HasEndpoint[pion], Is.True);
            Assert.That(folded.Particles.HasEndpoint[muon], Is.False, "the muon was not simulated: it keeps what it had");
            Assert.That(folded.Particles.Parent[Find(folded, Stage.Simulation, 11)], Is.EqualTo(pion));
        }

        private static string Writable()
        {
            // Each test sees the bridge as it is: a query that failed once in an earlier test is not kept for this one.
            Toolchain.AskBridgeAgain();
            string why = PodioWriter.Unavailable();
            Assume.That(why, Is.Null, why);
            return Path.Combine(Path.GetTempPath(), "rootview-write-test-" + System.Guid.NewGuid().ToString("N"));
        }

        [Test]
        public void EventsWrittenAsEDM4hepAreReadBackAsTheyWere()
        {
            string work = Writable(), file = work + ".edm4hep.root", back = work + ".rve";
            try
            {
                Event first = GunEvent(1), second = GunEvent(2, withDisk: false);
                BridgeResult written = PodioWriter.WriteNow(new[] { first, second }, file, out string problem);
                Assert.That(problem, Is.Null, problem + "\n" + written?.Stderr);
                Assert.That(written.Json.Value<long>("events"), Is.EqualTo(2));
                Assert.That(written.Json["notWritten"].Value<long>("backgroundParticles"), Is.EqualTo(2), "one background particle an event, left out");
                Assert.That(written.Json["notWritten"].Value<long>("trackPoints"), Is.EqualTo(4));
                Assert.That(written.Json["names"].Value<string>("disk −1"), Is.EqualTo("disk_m1Hits"));
                Assert.That(written.Json["names"].Value<string>("Air (world)"), Is.EqualTo("Air_worldHits"));

                BridgeResult read = Toolchain.RunBridge("podio", file, "--count", "0", "--out", back);
                Assert.That(read.Ok, read.Error + "\n" + read.Stderr);
                List<Event> events = EventIO.Load(back);
                Assert.That(events.Count, Is.EqualTo(2));
                Event e = events[0];
                Assert.That(e.Header.Run, Is.EqualTo(7));
                Assert.That(e.Header.Number, Is.EqualTo(1));
                Assert.That(e.Header.Timestamp, Is.EqualTo(1700000001));
                Assert.That(events[1].Header.Number, Is.EqualTo(2));

                Event folded = EventMerge.FoldPrimaries(first);
                Assert.That(e.Particles.Count, Is.EqualTo(folded.Particles.Count - 1), "the gun's two primaries, the beam, the secondary: not the background");
                int pion = Find(e, Stage.Generator, 211), beam = Find(e, Stage.Generator, 11), electron = Find(e, Stage.Simulation, 11);
                Assert.That(pion, Is.GreaterThanOrEqualTo(0));
                Assert.That(e.Particles.Status[pion], Is.EqualTo(ParticleStatus.Primary));
                Assert.That(e.Particles.Charge[pion], Is.EqualTo(1));
                Assert.That(e.Particles.Mass[pion], Is.EqualTo(0.13957).Within(1e-12));
                Assert.That((e.Particles.Vertex[pion] - new Vec3(0.1, 0, 0)).Magnitude, Is.LessThan(1e-9), "cm, through mm");
                Assert.That((e.Particles.Endpoint[pion] - new Vec3(30, 40, 120)).Magnitude, Is.LessThan(1e-9));
                Assert.That((e.Particles.Momentum[pion] - PionMomentum).Magnitude, Is.LessThan(1e-12));
                Assert.That(e.Particles.Time[pion], Is.EqualTo(0.5).Within(1e-6));
                Assert.That(e.Particles.Status[beam], Is.EqualTo(ParticleStatus.Intermediate), "the beam is not final state");
                Assert.That(e.Particles.Status[electron], Is.EqualTo(ParticleStatus.Secondary));
                Assert.That(e.Particles.Parent[electron], Is.EqualTo(pion), "the secondary's parent is the gun's pion");
                Assert.That(e.Particles.Source.ToArray().All(s => s == 0), "nothing of the background");

                List<int> Of(Event one, string name) => Enumerable.Range(0, one.Hits.Count).Where(i => one.CollectionName(ItemKind.Hit, i) == name).ToList();
                List<int> calorimeter = Of(e, "CalorimeterHits");
                Assert.That(calorimeter.Count, Is.EqualTo(2), "two particles in one cell: two hits");
                int big = calorimeter.First(i => e.Hits.Energy[i] > 0.1), small = calorimeter.First(i => e.Hits.Energy[i] < 0.1);
                Assert.That(e.Hits.Energy[big], Is.EqualTo(0.25).Within(1e-6));
                Assert.That(e.Hits.CellId[big], Is.EqualTo(12345678901234UL));
                Assert.That((e.Hits.Position[big] - new Vec3(10, 20, 30)).Magnitude, Is.LessThan(1e-4));
                Assert.That(e.Hits.Time[big], Is.EqualTo(2.0).Within(1e-6));
                Assert.That(e.Hits.Particle[big], Is.EqualTo(pion));
                Assert.That(e.Hits.Particle[small], Is.EqualTo(electron));
                Assert.That(Of(e, "Air_worldHits").Count, Is.EqualTo(1));
                List<int> barrel = Of(e, "barrel_1Hits"), disk = Of(e, "disk_m1Hits");
                Assert.That(barrel.Count, Is.EqualTo(1));
                Assert.That(e.Hits.Energy[barrel[0]], Is.EqualTo(0), "a scoring surface's hit has no energy");
                Assert.That((e.Hits.Position[barrel[0]] - new Vec3(5, 6, 7)).Magnitude, Is.LessThan(1e-9));
                Assert.That(e.Hits.Time[barrel[0]], Is.EqualTo(0.9).Within(1e-6));
                Assert.That(e.Hits.Particle[disk[0]], Is.EqualTo(Find(e, Stage.Generator, 13)));
                Assert.That(Of(events[1], "disk_m1Hits").Count, Is.EqualTo(0), "the second event has none of the disk");
                Assert.That(events[1].Particles.Count, Is.EqualTo(e.Particles.Count));
            }
            finally
            {
                foreach (string one in new[] { file, back }) if (File.Exists(one)) File.Delete(one);
            }
        }

        [Test]
        public void NothingToWriteIsSaid()
        {
            string work = Writable();
            Assert.That(PodioWriter.WriteNow(new Event[0], work + ".edm4hep.root", out string problem), Is.Null);
            Assert.That(problem, Is.EqualTo("There are no events to write."));
            Assert.That(File.Exists(work + ".edm4hep.root"), Is.False);
        }

        // ---- one event of the gun reconstructed by a display's command, a stand-in for an experiment's ----

        private sealed class StandInDisplay : EventDisplay
        {
            [System.NonSerialized] public string Default;
            public override string Experiment => "TEST";
            public override string EventFile => string.Empty;
            public override string DefaultCommand => Default;
        }

        // How a reconstruction went: whether it could start, the event in the row, and what was said. (Asserted by
        // the test itself: an exception thrown in the run below would not let the test's KeptSession go.)
        private sealed class Ended
        {
            public string Cannot, NotStarted;
            public bool OfAnEvent, TimedOut;
            public Event Shown;
            public bool Failed;
            public string Status = string.Empty, Log = string.Empty;

            public void AssertRan()
            {
                Assert.That(Cannot, Is.Null);
                Assert.That(NotStarted, Is.Null);
                Assert.That(OfAnEvent, Is.True);
                Assert.That(TimedOut, Is.False, "the stand-in reconstruction took more than a minute");
            }
        }

        private static IEnumerator Reconstructed(string command, Event one, Ended ended)
        {
            // the scene's own display's settings, which a display enabled takes over: given back after
            System.Func<string, bool> noise = RecoQuality.NoiseIn;
            VerdictLayout layout = Verdict.Layout;
            EventDisplayRun.Said said = EventDisplayRun.Now;
            // the files the run writes, gone again unless they were there before
            var made = new List<string>();
            foreach (string file in new[] { EventDisplayRun.EventInput, EventDisplayRun.EventOutput })
                if (!File.Exists(file)) made.Add(file);
            var holder = new GameObject("stand-in display") { hideFlags = HideFlags.HideAndDontSave };
            bool started = false;
            int ours = -1; // which reconstruction is the test's: a later one is not the test's to stop
            bool OursGoesOn() => started && EventDisplayRun.Running && KeptSession.Reconstructions() == ours;
            // Undone as the test ends — or, the tests cancelled while it waits, by the safety net, before the session:
            // the test's run stopped first, so that what it ends with does not fall into the user's events.
            using (KeptSession.Beside(OursGoesOn, () => { if (OursGoesOn()) EventDisplayRun.Stop(); }, () =>
                   {
                       EventDisplayRun.PutBack(said); // what the user's last run said, theirs again
                       foreach (string file in made) if (File.Exists(file)) File.Delete(file);
                       Object.DestroyImmediate(holder);
                       RecoQuality.NoiseIn = noise;
                       Verdict.Layout = layout;
                   }))
            {
                StandInDisplay display = holder.AddComponent<StandInDisplay>();
                display.Default = command;
                ended.Cannot = EventDisplayRun.CannotReconstruct(one, display);
                if (ended.Cannot != null) yield break;
                // the test's own run: the Viewer's top line says nothing of it
                started = KeptSession.TestsOwn(() => EventDisplayRun.Reconstruct(display, one));
                if (!started)
                {
                    ended.NotStarted = EventDisplayRun.Status ?? "not started";
                    yield break;
                }
                ours = KeptSession.Reconstructions();
                ended.OfAnEvent = EventDisplayRun.OfAnEvent;
                double until = EditorApplication.timeSinceStartup + 60;
                while (EventDisplayRun.Running && EditorApplication.timeSinceStartup < until) yield return null;
                if (EventDisplayRun.Running)
                {
                    // stopped, and its end taken up before what the user's last run said is given back
                    ended.TimedOut = true;
                    EventDisplayRun.Stop();
                    double stopping = EditorApplication.timeSinceStartup + 10;
                    while (EventDisplayRun.Running && EditorApplication.timeSinceStartup < stopping) yield return null;
                }
                if (!EventDisplayRun.Running) started = false; // the test's run is over: a run going on later is not the test's to stop
                yield return null; // the run's end taken up
                yield return null; // and looked at by the Viewer's top line, which says nothing of it
                ended.Shown = EventPlayer.Events.Count > 0 ? EventPlayer.Events[0] : null;
                ended.Failed = EventDisplayRun.LastFailed;
                ended.Status = EventDisplayRun.Status;
                ended.Log = EventDisplayRun.LastLog;
            }
        }

        [UnityTest]
        public IEnumerator AGunEventIsReconstructedInItsOwnRow()
        {
            Writable();
            string sample = PodioTests.MakeSamples();
            Assume.That(sample, Is.Null, sample);
            KeptSession.NoRunOfTheUsers();
            using (new KeptSession())
            {
                Event one = GunEvent(3);
                EventPlayer.Add(one);
                // a stand-in for the experiment's reconstruction: it checks it was given the event written, then
                // writes a file of reconstructed items (the podio sample's)
                string command = "test -s {input} && cp " + CommandTemplate.Quote(PodioTests.TreeSample) + " {output}";
                var ended = new Ended();
                yield return Reconstructed(command, one, ended);
                ended.AssertRan();
                Event shown = ended.Shown;
                Assert.That(ended.Failed, Is.False, ended.Status + "\n" + ended.Log);
                Assert.That(EventPlayer.Events.Count, Is.EqualTo(1), "in its own row, not beside it");
                Assert.That(shown, Is.Not.SameAs(one));
                Assert.That(EventDisplayRun.IsReconstructedHere(shown), Is.True);
                Assert.That(shown.Count(ItemKind.Track, Stage.Reconstruction), Is.GreaterThan(0), "the sample's tracks, as the reconstruction");
                Assert.That(shown.Count(ItemKind.Particle, Stage.Simulation), Is.EqualTo(one.Count(ItemKind.Particle, Stage.Simulation)), "its simulation as it was");
                Assert.That(shown.Count(ItemKind.Hit, Stage.Simulation), Is.EqualTo(one.Count(ItemKind.Hit, Stage.Simulation)));
                Assert.That(shown.Count(ItemKind.Particle, Stage.Generator), Is.EqualTo(one.Count(ItemKind.Particle, Stage.Generator)));
                Assert.That(FireRun.OfTheGun(shown), Is.True, "still the gun's");
                Assert.That(EventDisplayRun.CannotReconstruct(shown, null), Does.Contain("no experiment's event display"));

                // reconstructed again: the reconstruction before gives way, the source is marked once
                Event twice = EventDisplayRun.WithReconstruction(shown, shown);
                Assert.That(twice.Header.Source, Is.EqualTo(one.Header.Source + EventDisplayRun.ReconstructedHere));
                Assert.That(twice.Count(ItemKind.Track, Stage.Reconstruction), Is.EqualTo(shown.Count(ItemKind.Track, Stage.Reconstruction)));
            }
        }

        [UnityTest]
        public IEnumerator ACommandThatWritesNothingReconstructedLeavesTheRowAsItIs()
        {
            Writable();
            KeptSession.NoRunOfTheUsers();
            using (new KeptSession())
            {
                Event one = GunEvent(4);
                EventPlayer.Add(one);
                // the simplest stand-in: its input copied to its output, generation and simulation alone
                var ended = new Ended();
                yield return Reconstructed("cp {input} {output}", one, ended);
                ended.AssertRan();
                Assert.That(ended.Failed, Is.True);
                Assert.That(ended.Status, Does.Contain("holds nothing reconstructed"));
                Assert.That(ended.Shown, Is.SameAs(one), "the row is left as it was");
            }
        }

        [UnityTest]
        public IEnumerator AProgramNotFoundIsSaid()
        {
            Writable();
            KeptSession.NoRunOfTheUsers();
            using (new KeptSession())
            {
                Event one = GunEvent(5);
                EventPlayer.Add(one);
                var ended = new Ended();
                yield return Reconstructed("rootview_no_such_program {input} {output}", one, ended);
                ended.AssertRan();
                Assert.That(ended.Failed, Is.True);
                Assert.That(ended.Status, Does.StartWith("rootview_no_such_program was not found (exit code 127)"));
                Assert.That(ended.Shown, Is.SameAs(one));
                // said by the run, not by the Viewer's top line: a test's run is not the user's
                Assert.That(KeptSession.TopLineSays() ?? string.Empty, Does.Not.Contain("rootview_no_such_program"));
            }
        }
    }
}
