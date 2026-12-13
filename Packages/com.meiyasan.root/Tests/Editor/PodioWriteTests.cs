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
    /// experiment's command and its result taken into its row; a fired event simulated and reconstructed by an
    /// experiment's steps (stand-ins), what they made taken into its row whole, with its statuses and header.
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

        private static IEnumerator Reconstructed(string command, Event one, Ended ended) =>
            Ran(holder =>
            {
                StandInDisplay display = holder.AddComponent<StandInDisplay>();
                display.Default = command;
                return display;
            }, one, ended, null, null);

        // A reconstruction of the test's own of one event, run to its end with a display made on an object of the test's.
        // With a folder of the test's (fired events through an experiment's steps), it stands in for var/cache/reconstruction,
        // where the files and records of its run go, Run in is as nobody set it, and the fired event's Reconstruction step is
        // given back after; look reads what the test needs of the run before all of it goes.
        private static IEnumerator Ran(System.Func<GameObject, EventDisplay> make, Event one, Ended ended, string folder, System.Action<EventDisplay> look)
        {
            // the scene's own display's settings, which a display enabled takes over: given back after
            System.Func<string, bool> noise = RecoQuality.NoiseIn;
            VerdictLayout layout = Verdict.Layout;
            EventDisplayRun.Said said = EventDisplayRun.Now;
            PipelineRunner.Chain last = PipelineRunner.Last;
            System.Func<string, (string RunIn, string SetUp)> runner = PipelineRunner.RunnerOf;
            FireRun.State reconstruction = FireRun.Reconstruction.State;
            double reconstructionSeconds = FireRun.Reconstruction.Seconds;
            string reconstructionSummary = FireRun.Reconstruction.Summary, reconstructionLog = FireRun.Reconstruction.Log;
            if (folder != null)
            {
                EventDisplayRun.FiredFolder = folder;
                PipelineRunner.RunnerOf = experiment => (string.Empty, string.Empty);
            }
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
                       PipelineRunnerTests.PutBackLast(last); // and their last run: a test's failed step is not opened in their Pipeline block
                       foreach (string file in made) if (File.Exists(file)) File.Delete(file);
                       Object.DestroyImmediate(holder);
                       RecoQuality.NoiseIn = noise;
                       Verdict.Layout = layout;
                       if (folder == null) return;
                       EventDisplayRun.FiredFolder = null;
                       PipelineRunner.RunnerOf = runner;
                       FireRun.Reconstruction.State = reconstruction;
                       FireRun.Reconstruction.Seconds = reconstructionSeconds;
                       FireRun.Reconstruction.Summary = reconstructionSummary;
                       FireRun.Reconstruction.Log = reconstructionLog;
                       Gone(folder);
                   }))
            {
                EventDisplay display = make(holder);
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
                look?.Invoke(display);
            }
        }

        // A folder of the test's, gone with all it holds.
        private static void Gone(string folder)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException)
            {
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

        // ---- a fired event through an experiment's steps: stand-ins for its programs ----

        // The programs the stand-in steps are said to run (their lines run the shell's own test and cp).
        private const string SimulatorProgram = "stand_in_simulate", ReconstructorProgram = "stand_in_reconstruct";

        // An experiment's display that declares steps, their lines the test's: Simulate makes {input} from the generation a
        // fired event's run gives it; Reconstruct makes {output} of {input}.
        private sealed class PipelineDisplay : EventDisplay
        {
            [EventInput("Generation", Placeholder = "generation", Extension = "")]
            public string GenerationFile = string.Empty;

            [System.NonSerialized] public string SimulateLine, ReconstructLine;
            public override string Experiment => "TEST";
            public override string EventFile => string.Empty;

            public override IReadOnlyList<PipelineStep> Steps
            {
                get
                {
                    var simulate = new PipelineStep("simulate", "Simulate", SimulatorProgram)
                    {
                        Line = SimulateLine,
                        Does = "Simulates the generation: the test's stand-in.",
                        Takes = Stage.Generator,
                        Makes = Stage.Simulation,
                        OffWhy = "No Generation file.",
                    };
                    simulate.Reads.Add("generation");
                    simulate.Writes.Add("input", ".simulated.edm4hep.root");
                    simulate.OnlyWith.Add("generation");
                    var reconstruct = new PipelineStep("reconstruct", "Reconstruct", ReconstructorProgram)
                    {
                        Line = ReconstructLine,
                        Does = "Reconstructs the simulation: the test's stand-in.",
                        CanSwitch = false,
                        InCommand = true,
                    };
                    reconstruct.Reads.Add("input");
                    reconstruct.Writes.Add("output", ".reconstructed.root");
                    return new[] { simulate, reconstruct };
                }
            }
        }

        // A folder of the test's for the files and records of its fired events (in place of var/cache/reconstruction).
        private static string FiredFolderOfTheTest() => Path.Combine(Path.GetTempPath(), "rootview-fired-test-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));

        // A fired event through the stand-in display's steps, run to its end (see Ran).
        private static IEnumerator Fired(string simulate, string reconstruct, Event one, Ended ended, string folder, System.Action<EventDisplay> look) =>
            Ran(holder =>
            {
                PipelineDisplay display = holder.AddComponent<PipelineDisplay>();
                display.SimulateLine = simulate;
                display.ReconstructLine = reconstruct;
                return display;
            }, one, ended, folder, look);

        // The sample's first event (PodioTests.TreeSample), its generation alone, as an event the gun fired: what the stand-in
        // steps give back (the sample itself) holds its particles. Null, and why, when the sample cannot be read.
        private static Event FiredOfTheSample(long entry, out string problem)
        {
            List<Event> read = PodioTools.ReadEntries(PodioTests.TreeSample, 0, 1, out problem);
            if (read == null || read.Count == 0) return null;
            Event generation = EventMerge.StageOnly(read[0], Stage.Generator);
            EventHeader header = generation.Header;
            header.Run = 7;
            header.Number = entry;
            header.Entry = entry;
            header.Timestamp = 1700000000 + entry;
            header.Source = "Particle gun + Geant4 11.4.3 FTFP_BERT";
            return EventMerge.Combine(generation, Event.Empty, header);
        }

        [UnityTest]
        public IEnumerator AFiredEventIsSimulatedAndReconstructedByThePipelineInItsOwnRow()
        {
            Writable();
            string sample = PodioTests.MakeSamples();
            Assume.That(sample, Is.Null, sample);
            KeptSession.NoRunOfTheUsers();
            using (new KeptSession())
            {
                Event one = FiredOfTheSample(13, out string problem);
                Assert.That(one, Is.Not.Null, problem);
                Assert.That(one.Count(ItemKind.Particle, Stage.Generator), Is.GreaterThan(0));
                Assert.That(one.Count(ItemKind.Particle, Stage.Simulation) + one.Count(ItemKind.Hit, Stage.Simulation), Is.EqualTo(0), "fired, not simulated here: none is asked for");
                EventPlayer.Add(one);
                // stand-ins: Simulate checks it was given the generation written, then writes the sample as its simulation;
                // Reconstruct checks it was given that, then writes the sample as its reconstruction
                string copy = "cp " + CommandTemplate.Quote(PodioTests.TreeSample);
                string folder = FiredFolderOfTheTest();
                var states = new Dictionary<string, string>();
                bool generationWritten = false, logsKept = false;
                FireRun.State reconstruction = FireRun.State.Idle;
                var ended = new Ended();
                yield return Fired("test -s {generation} && " + copy + " {input}", "test -s {input} && " + copy + " {output}", one, ended, folder, display =>
                {
                    Pipeline plan = display.PlanFor(EventDisplayRun.FiredRun(display, one));
                    logsKept = true;
                    foreach (PlannedStep step in plan.Steps)
                    {
                        states[step.Step.Id] = StepRecord.Read(step.RecordFile)?.State ?? "none";
                        logsKept &= File.Exists(step.LogFile);
                    }
                    generationWritten = File.Exists(EventDisplayRun.GenerationOf(EventDisplayRun.FiredName(one)));
                    reconstruction = FireRun.Reconstruction.State;
                });
                ended.AssertRan();
                Assert.That(ended.Failed, Is.False, ended.Status + "\n" + ended.Log);
                Event shown = ended.Shown;
                Assert.That(EventPlayer.Events.Count, Is.EqualTo(1), "in its own row, not beside it");
                Assert.That(shown, Is.Not.SameAs(one));
                Assert.That(shown.Count(ItemKind.Particle, Stage.Generator), Is.GreaterThan(0), "its generation");
                Assert.That(shown.Count(ItemKind.Hit, Stage.Simulation), Is.GreaterThan(0), "the simulation its steps made");
                Assert.That(shown.Count(ItemKind.Track, Stage.Reconstruction), Is.GreaterThan(0), "and their reconstruction");
                Assert.That(shown.Header.Source, Is.EqualTo("Particle gun + " + SimulatorProgram + EventDisplayRun.ReconstructedHere));
                Assert.That(shown.Header.Entry, Is.EqualTo(13), "the fired event's header");
                Assert.That(shown.Header.Run, Is.EqualTo(7));
                Assert.That(EventDisplayRun.IsReconstructedHere(shown), Is.True);
                Assert.That(FireRun.OfTheGun(shown), Is.True, "still the gun's");
                Assert.That(ended.Status, Does.StartWith("Reconstructed in ").And.Contain("simulated by " + SimulatorProgram).And.EndWith("in its row."));
                Assert.That(generationWritten, Is.True, "its generation, written for Simulate");
                Assert.That(states, Is.EqualTo(new Dictionary<string, string> { ["simulate"] = StepRecord.Done, ["reconstruct"] = StepRecord.Done }), "each step's record, beside the files");
                Assert.That(logsKept, Is.True, "and its log");
                Assert.That(reconstruction, Is.EqualTo(FireRun.State.Done), "the event's Reconstruction step is done");
            }
        }

        [UnityTest]
        public IEnumerator AFiredEventWhoseStepFailsKeepsItsRow()
        {
            Writable();
            KeptSession.NoRunOfTheUsers();
            using (new KeptSession())
            {
                Event one = GunEvent(6);
                EventPlayer.Add(one);
                string folder = FiredFolderOfTheTest();
                string simulated = null, notRun = null;
                bool output = true;
                var ended = new Ended();
                // its simulation fails: Reconstruct is not run
                yield return Fired("test -s {generation} && false", "cp {input} {output}", one, ended, folder, display =>
                {
                    Pipeline plan = display.PlanFor(EventDisplayRun.FiredRun(display, one));
                    simulated = StepRecord.Read(plan["simulate"].RecordFile)?.State;
                    notRun = PipelineRunner.NotRunSaid(plan["reconstruct"]);
                    output = File.Exists(plan.Value("output"));
                });
                ended.AssertRan();
                Assert.That(ended.Failed, Is.True);
                Assert.That(ended.Status, Does.StartWith("Simulate failed (exit 1) after "));
                Assert.That(ended.Shown, Is.SameAs(one), "the row is left as it was");
                Assert.That(EventPlayer.Events.Count, Is.EqualTo(1));
                Assert.That(simulated, Is.EqualTo(StepRecord.Failed));
                Assert.That(notRun, Is.EqualTo("Not run: Simulate failed."));
                Assert.That(output, Is.False);
                Assert.That(KeptSession.TopLineSays() ?? string.Empty, Does.Not.Contain("Simulate failed"), "a test's run is not the user's");
            }
        }

        [UnityTest]
        public IEnumerator AFiredEventWhoseProgramIsNotFoundSaysHowItComesBack()
        {
            Writable();
            KeptSession.NoRunOfTheUsers();
            using (new KeptSession())
            {
                Event one = GunEvent(9);
                EventPlayer.Add(one);
                string folder = FiredFolderOfTheTest();
                var ended = new Ended();
                // its simulation's program not found: run where it is, what its lines write comes back through Read back
                // (Read result reads the event file's reconstruction)
                yield return Fired("rootview_no_such_program {generation} {input}", "cp {input} {output}", one, ended, folder, null);
                ended.AssertRan();
                Assert.That(ended.Failed, Is.True);
                Assert.That(ended.Status, Does.Contain("was not found by your login shell (exit code 127)."));
                Assert.That(ended.Status, Does.Contain("or copy the lines (Copy all), run them where ").And.Contain($" is, then press Read back into the gun's event #9 ({PipelineRunner.PipelineWhere}, For: Fired event, with it shown)."));
                Assert.That(ended.Status, Does.Not.Contain("Read result"));
                Assert.That(ended.Shown, Is.SameAs(one), "the row is left as it was");
            }
        }

        [Test]
        public void AReadBackEventWithoutTheFiredParticlesIsSaid()
        {
            Writable();
            string sample = PodioTests.MakeSamples();
            Assume.That(sample, Is.Null, sample);
            KeptSession.NoRunOfTheUsers();
            string folder = FiredFolderOfTheTest();
            EventDisplayRun.Said said = EventDisplayRun.Now;
            System.Func<string, (string RunIn, string SetUp)> runner = PipelineRunner.RunnerOf;
            // the scene's own display's settings, which a display enabled takes over: given back after
            System.Func<string, bool> noise = RecoQuality.NoiseIn;
            VerdictLayout layout = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            var holder = new GameObject("stand-in display") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                using (new KeptSession())
                {
                    EventDisplayRun.FiredFolder = folder;
                    PipelineRunner.RunnerOf = experiment => (string.Empty, string.Empty);
                    PipelineDisplay display = holder.AddComponent<PipelineDisplay>();
                    display.SimulateLine = "test -s {generation} && cp {generation} {input}";
                    display.ReconstructLine = "cp {input} {output}";
                    // a gun's event: none of its particles is the sample's
                    Event one = GunEvent(8);
                    EventPlayer.Add(one);
                    string output = display.PlanFor(EventDisplayRun.FiredRun(display, one)).Value("output");
                    string generation = EventDisplayRun.GenerationOf(EventDisplayRun.FiredName(one));
                    Assert.That(Path.GetFileName(output), Is.EqualTo("fired-8.reconstructed.root"));
                    Assert.That(EventDisplayRun.CannotReadBack(display, one), Does.StartWith("Nothing to read back: fired-8.reconstructed.root is not there yet."));

                    // the lines run elsewhere: its generation written, then what they wrote copied back, newer
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(generation, "its generation\n");
                    File.SetLastWriteTimeUtc(generation, System.DateTime.UtcNow.AddMinutes(-5));
                    File.Copy(PodioTests.TreeSample, output);
                    File.SetLastWriteTimeUtc(output, System.DateTime.UtcNow);
                    Assert.That(EventDisplayRun.CannotReadBack(display, one), Is.Null);
                    bool read = KeptSession.TestsOwn(() => EventDisplayRun.ReadBack(display, one));
                    Assert.That(read, Is.False);
                    Assert.That(EventDisplayRun.LastFailed, Is.True);
                    Assert.That(EventDisplayRun.Status, Is.EqualTo($"What {ReconstructorProgram} wrote holds no event with the particles fired in the gun's event #8."));
                    Assert.That(EventPlayer.Events.Count, Is.EqualTo(1));
                    Assert.That(EventPlayer.Events[0], Is.SameAs(one), "the row is left as it was");

                    // older than its generation: run again first
                    File.SetLastWriteTimeUtc(output, System.DateTime.UtcNow.AddMinutes(-10));
                    Assert.That(EventDisplayRun.CannotReadBack(display, one), Does.Contain("is older than the generation written for the gun's event #8"));
                }
            }
            finally
            {
                EventDisplayRun.FiredFolder = null;
                PipelineRunner.RunnerOf = runner;
                EventDisplayRun.PutBack(said);
                Object.DestroyImmediate(holder);
                RecoQuality.NoiseIn = noise;
                Verdict.Layout = layout;
                Truth.Code = code;
                Gone(folder);
            }
        }

        // ---- a fired event's row: what its steps made, with its statuses and header (events built here) ----

        private const string Mc = "MCParticles";
        private static readonly Vec3 ElectronMomentum = new Vec3(0.2, -0.1, -9.5), KaonMomentum = new Vec3(-0.5, 0.1, 2.0), BeamMomentum = new Vec3(0, 0, -10);

        // A generatorStatus column of a particles collection, as the reader gives it beside the particles.
        private static EventValues Statuses(long[] ids, double[] statuses, params ValueColumn[] more)
        {
            var of = new ItemKey[ids.Length];
            for (int i = 0; i < ids.Length; i++) of[i] = new ItemKey(ItemKind.Particle, Mc, ids[i]);
            var columns = new List<ValueColumn> { new ValueColumn { Collection = Mc, Field = Truth.StatusField, Values = statuses, Of = of } };
            columns.AddRange(more);
            return new EventValues(columns);
        }

        // An event's generator statuses, by particle, as its header keeps them.
        private static double[] StatusesOf(Event e) => e.Header.Values.Find(Mc, Truth.StatusField).Values;

        // A collision fired from a file: its generation (the beam's electron, the scattered electron, a pion and a kaon, its
        // campaign's statuses beside them) and a simulation made here.
        private static Event FiredCollision()
        {
            var b = new EventBuilder
            {
                Header = new EventHeader
                {
                    Run = 5, Number = 13, Entry = 13, Process = "ncdisq10", Timestamp = 1700000013, TimeOrigin = 2.5,
                    Source = Collisions.SourcePrefix + "gun.edm4hep.root + Geant4 11.4.3 FTFP_BERT",
                    Values = Statuses(new long[] { 0, 1, 2, 3 }, new double[] { 10004, 10001, 20001, 30001 }),
                },
            };
            b.Add(new Particle { Stage = Stage.Generator, Collection = Mc, Id = 0, Pdg = 11, Charge = -1, Status = ParticleStatus.Intermediate, Momentum = BeamMomentum, Parent = -1 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = Mc, Id = 1, Pdg = 11, Charge = -1, Status = ParticleStatus.Primary, Momentum = ElectronMomentum, Parent = 0 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = Mc, Id = 2, Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = PionMomentum, Parent = 0 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = Mc, Id = 3, Pdg = -321, Charge = -1, Status = ParticleStatus.Primary, Momentum = KaonMomentum, Parent = 0 });
            // the simulation made here, which the experiment's takes the place of
            int g4 = b.Add(new Particle { Stage = Stage.Simulation, Collection = "Geant4", Id = 0, Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = PionMomentum, Parent = -1 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Calorimeter", Id = 0, Position = new Vec3(10, 20, 30), Energy = 0.25, Particle = g4 });
            return b.Build();
        }

        // What the steps made of it, as read back: its generation as the simulator took it (the writer's statuses 4 and 1,
        // momenta as floats keep them; in another order when inOrder is false), a particle of the noise merged in that is the
        // kaon's twin (source 1, status + 1000), the simulation (a secondary, hits) and the reconstruction (a track, a hit, a
        // link from the pion to the track). kaonScale: the kaon's momentum scaled; withKaon false: no kaon came back.
        private static Event MadeOf(bool withGeneration, bool inOrder, double kaonScale = 1, bool withKaon = true)
        {
            var b = new EventBuilder { Header = new EventHeader { Source = "fired-13.reconstructed.root" } };
            var ids = new List<long>();
            var statuses = new List<double>();
            int Generated(int pdg, ParticleStatus status, Vec3 momentum, double written, byte source = 0)
            {
                ids.Add(ids.Count);
                statuses.Add(written);
                return b.Add(new Particle { Stage = Stage.Generator, Collection = Mc, Id = ids.Count - 1, Pdg = pdg, Status = status, Momentum = momentum, Parent = -1, Source = source });
            }
            int pion = -1;
            if (withGeneration)
            {
                Generated(11, ParticleStatus.Intermediate, BeamMomentum, 4);
                System.Action electron = () => Generated(11, ParticleStatus.Primary, ElectronMomentum * (1 + 3e-8), 1);
                System.Action pionMade = () => pion = Generated(211, ParticleStatus.Primary, PionMomentum * (1 - 2e-8), 1);
                System.Action kaon = () => { if (withKaon) Generated(-321, ParticleStatus.Primary, KaonMomentum * kaonScale, 1); };
                if (inOrder)
                {
                    electron();
                    pionMade();
                    kaon();
                }
                else
                {
                    kaon();
                    electron();
                    pionMade();
                }
                Generated(-321, ParticleStatus.Primary, KaonMomentum, 1001, 1);
            }
            ids.Add(ids.Count);
            statuses.Add(0);
            int secondary = b.Add(new Particle { Stage = Stage.Simulation, Collection = Mc, Id = ids.Count - 1, Pdg = 11, Charge = -1, Status = ParticleStatus.Secondary, Momentum = new Vec3(0.01, 0, 0), Parent = pion });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "BarrelHits", Id = 0, Position = new Vec3(30, 40, 120), Energy = 1e-4, Particle = pion >= 0 ? pion : secondary });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "BarrelHits", Id = 1, Position = new Vec3(31, 41, 121), Energy = 2e-4, Particle = secondary });
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "BarrelRecHits", Id = 0, Position = new Vec3(30, 40, 120), Energy = 1e-4, Particle = -1 });
            int track = b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", Id = 0, QOverP = 0.7, Theta = 0.4, FirstPoint = -1 });
            if (pion >= 0) b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackLinks", Id = 0, From = new ItemRef(ItemKind.Particle, pion), To = new ItemRef(ItemKind.Track, track), Weight = 1 });
            var scores = new ValueColumn { Collection = "Scores", Values = new[] { 0.5, 0.25 } };
            EventHeader header = b.Header;
            header.Values = Statuses(ids.ToArray(), statuses.ToArray(), scores);
            b.Header = header;
            return b.Build();
        }

        [Test]
        public void TheRowKeepsItsStatusesAndHeader()
        {
            Event fired = FiredCollision(), read = MadeOf(true, true);
            Assert.That(PipelineRunner.HoldsFired(fired, read), Is.True);
            Event row = PipelineRunner.WithExperimentsChain(fired, read, "sim");

            // the fired event's header, its source naming the simulator and the reconstruction made here
            Assert.That(row.Header.Run, Is.EqualTo(5));
            Assert.That(row.Header.Number, Is.EqualTo(13));
            Assert.That(row.Header.Entry, Is.EqualTo(13));
            Assert.That(row.Header.Process, Is.EqualTo("ncdisq10"));
            Assert.That(row.Header.Timestamp, Is.EqualTo(1700000013));
            Assert.That(row.Header.TimeOrigin, Is.EqualTo(2.5));
            Assert.That(row.Header.Source, Is.EqualTo(Collisions.SourcePrefix + "gun.edm4hep.root + sim" + PipelineRunner.ReconstructedHere));

            // every stage of what was read, item for item, so that its links hold; the simulation made here is gone
            foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                foreach (ItemKind kind in new[] { ItemKind.Particle, ItemKind.Hit, ItemKind.Track, ItemKind.Link })
                    Assert.That(row.Count(kind, stage), Is.EqualTo(read.Count(kind, stage)), $"{kind} of the {stage}");
            Assert.That(Enumerable.Range(0, row.Hits.Count).Select(i => row.Hits.Particle[i]), Is.EqualTo(Enumerable.Range(0, read.Hits.Count).Select(i => read.Hits.Particle[i])), "each hit's particle, as read");
            Assert.That(row.Links.From[0], Is.EqualTo(read.Links.From[0]), "the link from the pion to its track");
            Assert.That(Enumerable.Range(0, row.Particles.Count).Count(i => row.CollectionName(ItemKind.Particle, i) == "Geant4"), Is.EqualTo(0), "the simulation made here");
            Assert.That(row.BackgroundParticles, Is.EqualTo(1), "the noise merged in, as background");

            // the fired event's statuses back on the particles paired with its own; the noise's and the simulation's as read
            Assert.That(StatusesOf(row), Is.EqualTo(new double[] { 10004, 10001, 20001, 30001, 1001, 0 }));
            Assert.That(StatusesOf(read), Is.EqualTo(new double[] { 4, 1, 1, 1, 1001, 0 }), "what was read is left as it was");
            Assert.That(row.Header.Values.Find("Scores").Values, Is.EqualTo(new[] { 0.5, 0.25 }), "the other numbers its file keeps");

            // paired by code and momentum when the order is not the fired event's, never with a particle of the noise
            Assert.That(StatusesOf(PipelineRunner.WithExperimentsChain(fired, MadeOf(true, false), "sim")), Is.EqualTo(new double[] { 10004, 30001, 10001, 20001, 1001, 0 }));

            // what holds the fired event: each particle of its final state has its pair
            Assert.That(PipelineRunner.HoldsFired(fired, MadeOf(true, false)), Is.True);
            Assert.That(PipelineRunner.HoldsFired(fired, MadeOf(true, true, withKaon: false)), Is.False, "the kaon did not come back (its twin of the noise is not it)");
            Assert.That(PipelineRunner.HoldsFired(fired, MadeOf(true, true, 1.01)), Is.False, "a kaon of another momentum is another");
            Assert.That(StatusesOf(PipelineRunner.WithExperimentsChain(fired, MadeOf(true, true, 1.01), "sim")), Is.EqualTo(new double[] { 10004, 10001, 20001, 1, 1001, 0 }), "a particle without its pair keeps what the writer wrote");

            // reconstructed again: the source names the simulator once
            Assert.That(PipelineRunner.WithExperimentsChain(row, read, "sim").Header.Source, Is.EqualTo(row.Header.Source));

            // what came back holds no generation: the row keeps the fired event's, and takes the simulation and reconstruction
            Event without = MadeOf(false, true);
            Event kept = PipelineRunner.WithExperimentsChain(fired, without, "sim");
            Assert.That(kept.Count(ItemKind.Particle, Stage.Generator), Is.EqualTo(fired.Count(ItemKind.Particle, Stage.Generator)));
            Assert.That(kept.Count(ItemKind.Hit, Stage.Simulation), Is.EqualTo(without.Count(ItemKind.Hit, Stage.Simulation)), "the simulation that came back, not the one made here");
            Assert.That(kept.Count(ItemKind.Track, Stage.Reconstruction), Is.EqualTo(1));
            Assert.That(kept.Header.Source, Is.EqualTo(row.Header.Source));
            Assert.That(kept.Header.Entry, Is.EqualTo(13));
        }
    }
}
