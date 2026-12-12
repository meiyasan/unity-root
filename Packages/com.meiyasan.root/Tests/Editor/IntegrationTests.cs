using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// How RootView sits in the editor: what its texts send the user to exists, the settings a caller
    /// loads are its own, and what can be asked for at any time (a stop with nothing running) is harmless.
    /// </summary>
    public class IntegrationTests
    {
        // Windows, tabs and menus that were once there and are not: a text naming one sends the user nowhere.
        private static readonly string[] GonePlaces =
        {
            "ROOT > Detectors", "ROOT > Detector,", "ROOT > Physics", "ROOT > Plots", "Detectors window", "Detector window", "Physics window",
            "Events window", "Physics > Source", "Physics > Filter", "Physics > Style", "Gun tab", "Magnets tab", "Fields tab", "Detector view overlay", "Magnet section", "speed slider", "Window > ROOT > Viewer",
            "ROOT > Viewer > Player", "ROOT > Viewer > Physics", "ROOT > Viewer > Display", "ROOT > Viewer > Detector", "Window > ROOT > Plot", "Player's Stages row", "ROOT > Data Display", "Data Display", "Geant4 Viewer > Geant4",
            "ROOT > Event Display", "Event Display >", "ROOT > Geant4 Viewer", "Geant4 Viewer >", "ROOT > Plot", "ROOT Plot", "ROOT > View >", "ROOT > Viewer > View",
            "ROOT > Write Events", "ROOT > Experiments", "ROOT > Outreach >", "ROOT > Player >", "ROOT > Geometry >",
        };

        [Test]
        public void NoTextSendsToAPlaceThatIsGone()
        {
            string package = Toolchain.PackageDirectory;
            Assert.That(package, Is.Not.Null);
            var literal = new Regex("\"(?:[^\"\\\\]|\\\\.)*\"");
            var offences = new List<string>();
            foreach (string folder in new[] { "Runtime", "Editor" })
                foreach (string file in Directory.GetFiles(Path.Combine(package, folder), "*.cs", SearchOption.AllDirectories))
                {
                    string[] lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (line.TrimStart().StartsWith("//")) continue;
                        foreach (Match text in literal.Matches(line))
                            foreach (string gone in GonePlaces)
                                if (text.Value.Contains(gone)) offences.Add($"{Path.GetFileName(file)}:{i + 1}: \"{gone}\"");
                    }
                }
            Assert.That(offences, Is.Empty, "texts naming places that no longer exist (use RootView.Rendering.Where):\n" + string.Join("\n", offences));
        }

        [Test]
        public void EveryPlaceNamedIsUnderAMenuThatExists()
        {
            int seen = 0;
            foreach (FieldInfo place in typeof(Where).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!place.IsLiteral) continue;
                string said = (string)place.GetRawConstantValue();
                Assert.That(said.StartsWith("ROOT > ") || said.StartsWith("Window > ROOT > "), Is.True, place.Name + ": " + said);
                seen++;
            }
            Assert.That(seen, Is.GreaterThan(10));
            // (the viewer's own menu item, the one every "ROOT > Viewer > …" starts from, is among the items below; the
            // menu bar's enabled state is not asked: Unity leaves it stale after a domain reload until the menu is used)
            // each window named has its item under the ROOT menu
            var items = new HashSet<string>();
            foreach (MethodInfo method in UnityEditor.TypeCache.GetMethodsWithAttribute<UnityEditor.MenuItem>())
                foreach (UnityEditor.MenuItem item in method.GetCustomAttributes<UnityEditor.MenuItem>()) items.Add(item.menuItem);
            foreach (string window in new[] { "ROOT/Viewer", "ROOT/Writer" })
                Assert.That(items, Has.Member(window), "no menu item " + window);
            var sections = new Dictionary<string, HashSet<string>> { { "Viewer", Titles(typeof(RootWindow)) }, { "Writer", Titles(typeof(WriterWindow)) } };
            foreach (FieldInfo place in typeof(Where).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!place.IsLiteral) continue;
                // "ROOT > Viewer: Read or Fire, at its top": a place in the window, said after its name
                string said = (string)place.GetRawConstantValue();
                int colon = said.IndexOf(':');
                string[] parts = (colon >= 0 ? said.Substring(0, colon) : said).Split(new[] { " > " }, System.StringSplitOptions.None);
                string under = parts[0] + "/" + parts[1];
                Assert.That(items.Contains(under) || System.Linq.Enumerable.Any(items, item => item.StartsWith(under + "/")), Is.True, place.Name + ": nothing under the menu " + under);
                // "ROOT > Viewer > Event file": a section of that window has that title
                if (parts.Length == 3 && sections.TryGetValue(parts[1], out HashSet<string> titles))
                    Assert.That(titles, Has.Member(parts[2]), place.Name + ": no section " + parts[2] + " in ROOT " + parts[1]);
            }
        }

        // The titles of a window's sections, as its bars show them.
        private static HashSet<string> Titles(System.Type type)
        {
            var window = (RootViewWindow)UnityEngine.ScriptableObject.CreateInstance(type);
            try
            {
                var names = (UnityEngine.GUIContent[])type.GetProperty("Sections", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
                var titles = new HashSet<string>();
                foreach (UnityEngine.GUIContent name in names) titles.Add(name.text);
                return titles;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void EachWindowHasAMenuAndItsSectionsAreShort()
        {
            int windows = 0;
            foreach (System.Type type in UnityEditor.TypeCache.GetTypesDerivedFrom<RootViewWindow>())
            {
                if (type.IsAbstract) continue;
                windows++;
                var window = (RootViewWindow)UnityEngine.ScriptableObject.CreateInstance(type);
                try
                {
                    var names = (UnityEngine.GUIContent[])type.GetProperty("Sections", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
                    Assert.That(names.Length, Is.InRange(1, 14), type.Name + ": sections");
                    foreach (UnityEngine.GUIContent name in names)
                    {
                        Assert.That(name.text.Split(' ').Length, Is.LessThanOrEqualTo(3), type.Name + ": a section's title is a word or three: " + name.text);
                        Assert.That(name.tooltip, Is.Not.Empty, type.Name + " > " + name.text + ": says what it holds");
                    }
                    // where a window groups its sections, no group is long: four sections at most under a label
                    MethodInfo groupBefore = type.GetMethod("GroupBefore", BindingFlags.NonPublic | BindingFlags.Instance);
                    int run = 0;
                    bool grouped = false;
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (!string.IsNullOrEmpty((string)groupBefore.Invoke(window, new object[] { i })))
                        {
                            grouped = true;
                            run = 0;
                        }
                        run++;
                        if (grouped) Assert.That(run, Is.LessThanOrEqualTo(4), type.Name + ": the group that ends with " + names[i].text + " is long");
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(window);
                }
            }
            Assert.That(windows, Is.EqualTo(2), "ROOT Viewer, ROOT Writer");
        }

        [Test]
        public void SettingsLoadedAreTheCallersOwn()
        {
            // The file is read once and then only when it changes; what a caller does to the settings it
            // was given, without saving, is not what the next caller is given.
            ToolchainSettings first = ToolchainSettings.Load();
            string marker = "/not/a/real/geometry-" + System.Guid.NewGuid().ToString("N");
            first.RecentGeometry.Add(marker);
            first.LastBundle = marker;
            ToolchainSettings second = ToolchainSettings.Load();
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(second.RecentGeometry, Has.No.Member(marker));
            Assert.That(second.LastBundle, Is.Not.EqualTo(marker));
        }

        [Test]
        public void StoppingWithNothingRunningDoesNothing()
        {
            if (Geant4Tools.Running) Assert.Inconclusive("A Geant4 run is going on.");
            Assert.That(Geant4Tools.CanStop, Is.False);
            string status = Geant4Tools.Status;
            Geant4Tools.Stop();
            Assert.That(Geant4Tools.Running, Is.False);
            Assert.That(Geant4Tools.Status, Is.EqualTo(status));
        }

        [Test]
        public void TheGunsSettingsAreTheSessions()
        {
            // one object for the editor's session: what the Gun section sets is what is kept
            Assert.That(EventTools.FireSettings, Is.Not.Null);
            Assert.That(EventTools.FireSettings, Is.SameAs(EventTools.FireSettings));
            Assert.That(EventTools.FireSettings.Count, Is.GreaterThan(0));
            Assert.That(EventTools.FireSettings.Events, Is.GreaterThan(0));
        }

        // ---- the chain an event is made by -----------------------------------------------------

        [Test]
        public void AFilesReconstructionComesOnlyWithTheFilesOwnSimulation()
        {
            EventTools.FireSetup fire = EventTools.FireSettings;
            int from = fire.GenerateFrom, simulate = fire.Simulate;
            try
            {
                // the gun has no file to take a simulation from: asked for, it is the one run here
                fire.GenerateFrom = 0;
                fire.Simulate = (int)FireRun.SimulationFrom.File;
                Assert.That(FireRun.SimulatedFrom, Is.EqualTo(FireRun.SimulationFrom.Here));
                Assert.That(FireRun.ReconstructionFromFile, Is.False);
                Assert.That(FireRun.Chain, Does.EndWith("no reconstruction"));
                fire.Simulate = (int)FireRun.SimulationFrom.None;
                Assert.That(FireRun.SimulatedFrom, Is.EqualTo(FireRun.SimulationFrom.None));
                Assert.That(FireRun.Chain, Does.Contain("no simulation"));

                // an event file is read as it is, whatever was asked of the gun: nothing is run on top of it
                fire.GenerateFrom = 1;
                foreach (FireRun.SimulationFrom asked in new[] { FireRun.SimulationFrom.None, FireRun.SimulationFrom.Here, FireRun.SimulationFrom.File })
                {
                    fire.Simulate = (int)asked;
                    Assert.That(FireRun.SimulatedFrom, Is.EqualTo(FireRun.SimulationFrom.File));
                    Assert.That(FireRun.ReconstructionFromFile, Is.True, "the file as it is: its three stages are one event");
                    Assert.That(FireRun.Chain, Does.EndWith("its reconstruction"));
                }

                // and an event of a file that is kept is not simulated here either; the gun's is
                var file = new EventBuilder { Header = new EventHeader { Source = "some.edm4hep.root" } };
                file.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                Assert.That(FireRun.OfTheGun(file.Build()), Is.False);
                Assert.That(FireRun.CannotSimulate(file.Build()), Does.Contain("particle gun"));
                var gun = new EventBuilder { Header = new EventHeader { Source = "Particle gun + Geant4 11" } };
                gun.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                Assert.That(FireRun.OfTheGun(gun.Build()), Is.True);
            }
            finally
            {
                fire.GenerateFrom = from;
                fire.Simulate = simulate;
            }
        }

        private static Event WithStages(bool reconstruction)
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "SiBarrelHits", Position = new Vec3(30, 0, 0), Particle = 0 });
            if (reconstruction) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "SiBarrelTrackerRecHits", Position = new Vec3(30, 0, 0), Particle = -1 });
            return b.Build();
        }

        [Test]
        public void AStageThatFirstAppearsIsShownAndOneAlreadyThereIsLeftAsSet()
        {
            using (new KeptSession())
            {
                EventFilter filter = EventFilter.Current;
                filter.Generator = filter.Simulation = true;
                filter.Reconstruction = false;
                Event fired = WithStages(false), read = WithStages(true);
                Assert.That(PodioTools.HasStage(read, Stage.Reconstruction), Is.True);
                Assert.That(PodioTools.HasStage(fired, Stage.Reconstruction), Is.False);

                // after events that had no reconstruction, a file's is shown: its switch was off for want of any
                PodioTools.ShowStagesNew(new[] { read }, new[] { fired });
                Assert.That(filter.Reconstruction, Is.True);

                // switched off while events with a reconstruction are kept: the user's choice, kept
                filter.Reconstruction = false;
                PodioTools.ShowStagesNew(new[] { read }, new[] { read });
                Assert.That(filter.Reconstruction, Is.False);
            }
        }

        [Test]
        public void TheGenerationOfAnEventIsWithoutItsSimulationAndItsReconstruction()
        {
            // what is simulated again here starts from this: nothing of the stages made from the old simulation
            Event generation = EventMerge.StageOnly(WithStages(true), Stage.Generator);
            Assert.That(PodioTools.HasStage(generation, Stage.Generator), Is.True);
            Assert.That(PodioTools.HasStage(generation, Stage.Simulation), Is.False);
            Assert.That(PodioTools.HasStage(generation, Stage.Reconstruction), Is.False);
        }

        // ---- the reconstruction held against the simulation of the same event ---------------------

        [Test]
        public void AReconstructedHitIsGoodAmbiguousOrWrongByTheSimulatedHitsAboutIt()
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = -211, Charge = -1, Status = ParticleStatus.Primary, Momentum = new Vec3(0, 1, 0), Parent = -1 });
            // simulated: one particle's hit alone, two particles' hits together, one that nothing reconstructs
            int alone = b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(10, 0, 0), Particle = 0 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 20, 0), Particle = 0 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 20.2, 0), Particle = 1 });
            int unseen = b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 0, 90), Particle = 1 });
            // reconstructed: on the first, between the two, near (not on) the first, and where nothing is
            int good = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(10.1, 0, 0), Particle = -1 });
            int shared = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(0, 20.1, 0), Particle = -1 });
            int near = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(12, 0, 0), Particle = -1 });
            int ghost = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(-50, -50, -50), Particle = -1 });
            RecoQuality q = RecoQuality.Compare(b.Build());

            Assert.That(q.Compared, Is.True);
            Assert.That(q.OfHit(good), Is.EqualTo(Reconstructed.Good));
            Assert.That(q.OfHit(shared), Is.EqualTo(Reconstructed.Ambiguous), "two particles' hits within reach");
            Assert.That(q.OfHit(near), Is.EqualTo(Reconstructed.Ambiguous), "only near what it should stand for");
            Assert.That(q.OfHit(ghost), Is.EqualTo(Reconstructed.Wrong));
            Assert.That(q.HitMissed(unseen), Is.True);
            Assert.That(q.HitMissed(alone), Is.False);
            Assert.That(q.Missed, Is.EqualTo(1));
            Assert.That((q.Good, q.Ambiguous, q.Wrong), Is.EqualTo((1, 2, 1)));
        }

        [Test]
        public void AReconstructedHitIsNotJudgedWhereNoHitOfItsCollectionStandsForAnythingSimulated()
        {
            var was = RecoQuality.NoiseIn;
            try
            {
                RecoQuality.NoiseIn = name => name == "NoisyHits";
                var b = new EventBuilder();
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                // the tracker's simulation is in the file; the calorimeter's is not (only its reconstruction was kept)
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSim", Position = new Vec3(10, 0, 0), Particle = 0, CellId = 7 });
                int onTrack = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Position = new Vec3(10, 0, 0), Particle = -1 });
                int ghost = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Position = new Vec3(-50, -50, -50), Particle = -1 });
                int[] calorimeter =
                {
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "CaloRec", Position = new Vec3(200, 0, 0), Particle = -1, CellId = 8 }),
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "CaloRec", Position = new Vec3(0, 200, 0), Particle = -1, CellId = 9 }),
                };
                int noise = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "NoisyHits", Position = new Vec3(-60, 60, 0), Particle = -1 });
                RecoQuality q = RecoQuality.Compare(b.Build());

                Assert.That(q.Compared, Is.True);
                Assert.That(q.OfHit(onTrack), Is.EqualTo(Reconstructed.Good));
                Assert.That(q.OfHit(ghost), Is.EqualTo(Reconstructed.Wrong), "its collection's other hit stands for something simulated");
                foreach (int h in calorimeter)
                    Assert.That(q.OfHit(h), Is.EqualTo(Reconstructed.Unknown), "nothing of its detector's simulation in the event to compare it with");
                Assert.That(q.OfHit(noise), Is.EqualTo(Reconstructed.Noise), "a collection that holds noise keeps it");
                Assert.That((q.Good, q.Ambiguous, q.Wrong, q.Noise, q.NotJudged), Is.EqualTo((1, 0, 1, 1, 2)), "what is not judged is counted apart");
                Assert.That(q.Tracks(Reconstructed.Unknown), Is.Zero, "hits, not tracks");
                UnityEngine.Color shown = RootView.Rendering.StageColours.Of(q.OfHit(calorimeter[0]), q.HitsCompared);
                Assert.That(shown, Is.EqualTo(RootView.Rendering.StageColours.NotJudged), "drawn in the colour of what is not judged, not in the wrong one");
            }
            finally
            {
                RecoQuality.NoiseIn = was;
            }
        }

        [Test]
        public void AReconstructedTrackIsJudgedByItsLinksAndNotJudgedWhereItsCollectionHasNone()
        {
            RecoQuality q = RecoQuality.Compare(JudgedTracks());
            Assert.That(q.Compared, Is.True);
            Assert.That(q.OfTrack(0), Is.EqualTo(Reconstructed.Good), "linked to one particle");
            Assert.That(q.OfTrack(1), Is.EqualTo(Reconstructed.Ambiguous), "linked to two");
            Assert.That(q.OfTrack(2), Is.EqualTo(Reconstructed.Wrong), "linked to none, where its collection's other tracks are");
            Assert.That(q.OfTrack(3), Is.EqualTo(Reconstructed.Unknown), "a collection the file links none of: nothing to compare it with");
            Assert.That((q.Tracks(Reconstructed.Good), q.Tracks(Reconstructed.Ambiguous), q.Tracks(Reconstructed.Wrong), q.Tracks(Reconstructed.Unknown)), Is.EqualTo((1, 1, 1, 1)));
            Assert.That((q.Good, q.Ambiguous, q.Wrong, q.NotJudged), Is.EqualTo((1, 1, 1, 1)), "what is not judged is counted apart");
        }

        [Test]
        public void ATrackWithNoLinkAndNoPointOfItsOwnIsNotJudged()
        {
            // in one collection: a track linked to the particle, with its points; one with no link and its points (a ghost);
            // one with no link and no point (a segment that draws nothing); one linked with no point (a track its segments
            // draw), and one with no link whose count says no point though a point names it (a reader that gives none)
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            int[] firstPoint = { 0, 2, -1, -1, -1 }, pointCount = { 2, 2, 0, 0, 0 };
            for (int t = 0; t < 5; t++) b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Segments", QOverP = 1, FirstPoint = firstPoint[t], PointCount = pointCount[t] });
            foreach (int t in new[] { 0, 1, 4 })
                for (int k = 0; k < 2; k++)
                    b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Segments", Position = new Vec3(10 * t, 20 * k, 0), Time = k, PathLength = 20 * k, Owner = new ItemRef(ItemKind.Track, t) });
            foreach (int t in new[] { 0, 3 })
                b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, t), To = new ItemRef(ItemKind.Particle, 0), Weight = 1 });
            RecoQuality q = RecoQuality.Compare(b.Build());
            Assert.That(q.OfTrack(0), Is.EqualTo(Reconstructed.Good));
            Assert.That(q.OfTrack(1), Is.EqualTo(Reconstructed.Wrong), "drawn, and nothing of the simulation is what it stands for");
            Assert.That(q.OfTrack(2), Is.EqualTo(Reconstructed.Unknown), "nothing of it is drawn: not a ghost");
            Assert.That(q.OfTrack(3), Is.EqualTo(Reconstructed.Good), "judged by its links, drawn or not");
            Assert.That(q.OfTrack(4), Is.EqualTo(Reconstructed.Wrong), "its points name it");
            Assert.That((q.Tracks(Reconstructed.Good), q.Tracks(Reconstructed.Wrong), q.Tracks(Reconstructed.Unknown)), Is.EqualTo((2, 2, 1)));
        }

        /// <summary>
        /// Two particles and four reconstructed tracks, each with a line of two points: one linked to a particle,
        /// one to both, one to none in the same collection, and one in a collection with no links at all.
        /// </summary>
        internal static Event JudgedTracks()
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = -211, Charge = -1, Status = ParticleStatus.Primary, Momentum = new Vec3(0, 1, 0), Parent = -1 });
            string[] collections = { "Tracks", "Tracks", "Tracks", "Projections" };
            for (int t = 0; t < collections.Length; t++)
            {
                b.Add(new Track { Stage = Stage.Reconstruction, Collection = collections[t], QOverP = 1, FirstPoint = -1 });
                for (int k = 0; k < 2; k++)
                    b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = collections[t], Position = new Vec3(10 * t, 20 * k, 0), Time = 10 * t + k, PathLength = 20 * k, Owner = new ItemRef(ItemKind.Track, t) });
            }
            void Link(int track, int particle) => b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, track), To = new ItemRef(ItemKind.Particle, particle), Weight = 1 });
            Link(0, 0);
            Link(1, 0);
            Link(1, 1);
            return b.Build();
        }

        [Test]
        public void WithNoSimulationAReconstructionIsNotJudged()
        {
            var b = new EventBuilder();
            int only = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(1, 2, 3), Particle = -1 });
            RecoQuality q = RecoQuality.Compare(b.Build());
            Assert.That(q.Compared, Is.False);
            Assert.That(q.OfHit(only), Is.EqualTo(Reconstructed.Unknown));
            Assert.That(q.Missed, Is.Zero);
        }

        [Test]
        public void TheStagesAreToldApartByColourAndTheSimulationKeepsTheStylesOwn()
        {
            bool was = StageColours.On;
            try
            {
                var style = new UnityEngine.Color(0.2f, 0.4f, 0.9f, 0.5f);
                StageColours.On = true;
                Assert.That(StageColours.Over(style, Stage.Simulation), Is.EqualTo(style));
                UnityEngine.Color generated = StageColours.Over(style, Stage.Generator);
                Assert.That((generated.r, generated.g, generated.b), Is.EqualTo((StageColours.Generated.r, StageColours.Generated.g, StageColours.Generated.b)));
                Assert.That(generated.a, Is.EqualTo(style.a), "the style's opacity is kept");
                Assert.That(StageColours.Over(style, Stage.Reconstruction, Reconstructed.Wrong).r, Is.EqualTo(StageColours.Wrong.r));
                Assert.That(StageColours.Over(style, Stage.Reconstruction, Reconstructed.Ambiguous).g, Is.EqualTo(StageColours.Ambiguous.g));
                Assert.That(StageColours.Over(style, Stage.Reconstruction, Reconstructed.Good).g, Is.EqualTo(StageColours.Good.g));
                Assert.That(StageColours.Over(style, Stage.Reconstruction, Reconstructed.Unknown, true, true).b, Is.EqualTo(StageColours.NotJudged.b), "not judged, in an event held against its simulation: its own colour, hits and tracks alike");
                Assert.That(StageColours.Over(style, Stage.Reconstruction, Reconstructed.Unknown).g, Is.EqualTo(StageColours.Good.g), "with nothing to hold it against: the reconstruction's plain colour");
                StageColours.On = false;
                Assert.That(StageColours.Over(style, Stage.Generator), Is.EqualTo(style));
            }
            finally { StageColours.On = was; }
        }

        // ---- background merged into an event, apart from the event's own ----------------------------

        [Test]
        public void WhatStandsOnlyForBackgroundIsBackgroundNeitherGoodNorWrongNorMissed()
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 11, Charge = -1, Status = ParticleStatus.Primary, Momentum = new Vec3(0, 1, 0), Parent = -1, Source = 1 });
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = -211, Charge = -1, Status = ParticleStatus.Primary, Momentum = new Vec3(0, 0, 1), Parent = -1 });
            b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Pdg = 11, Charge = -1, Status = ParticleStatus.Secondary, Momentum = new Vec3(0, 0, -1), Parent = 1, Source = 1 });
            // simulated: the event's own, the background's, both together, and some of each nothing reconstructs
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(10, 0, 0), Particle = 0 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 30, 0), Particle = 1 });
            int backgroundUnseen = b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 60, 0), Particle = 1 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 90, 0), Particle = 2 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 90.2, 0), Particle = 1 });
            int ownUnseen = b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 0, 120), Particle = 0 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "CaloSim", Position = new Vec3(200, 0, 0), Particle = 1, CellId = 5 });
            // a background particle with hits enough for a track, and none
            for (int k = 0; k < 3; k++) b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(0, 0, -200 - 10 * k), Particle = 3 });
            // reconstructed: on the event's own, on the background's, where both are, only near the background's, in the background's cell, and where nothing is
            int good = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(10.1, 0, 0), Particle = -1 });
            int onBackground = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(0, 30.1, 0), Particle = -1 });
            int shared = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(0, 90.1, 0), Particle = -1 });
            int nearBackground = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(0, 32, 0), Particle = -1 });
            int inCell = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "CaloRec", Position = new Vec3(205, 0, 0), Particle = -1, CellId = 5 });
            int ghost = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(-50, -50, -50), Particle = -1 });
            // tracks: one of the background alone, one of the event's own, one of both
            for (int t = 0; t < 3; t++) b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", QOverP = 1, FirstPoint = -1 });
            void Link(int track, int particle) => b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, track), To = new ItemRef(ItemKind.Particle, particle), Weight = 1 });
            Link(0, 1);
            Link(1, 0);
            Link(2, 0);
            Link(2, 1);
            Event e = b.Build();
            Assert.That((e.HasBackground, e.BackgroundParticles), Is.EqualTo((true, 2)));
            RecoQuality q = RecoQuality.Compare(e);

            Assert.That(q.OfHit(good), Is.EqualTo(Reconstructed.Good));
            Assert.That(q.OfHit(onBackground), Is.EqualTo(Reconstructed.Background), "it stands only for the background");
            Assert.That(q.OfHit(shared), Is.EqualTo(Reconstructed.Ambiguous), "the event's own is there too");
            Assert.That(q.OfHit(nearBackground), Is.EqualTo(Reconstructed.Background), "only near the background's, and nothing of the event's own");
            Assert.That(q.OfHit(inCell), Is.EqualTo(Reconstructed.Background), "the background's cell");
            Assert.That(q.OfHit(ghost), Is.EqualTo(Reconstructed.Wrong), "nothing at all there: still a mistake");
            Assert.That(q.HitMissed(backgroundUnseen), Is.False, "what the background left is never missed");
            Assert.That(q.HitMissed(ownUnseen), Is.True);
            Assert.That(q.ParticleMissed(3), Is.False, "a background particle without a track is not missed");
            Assert.That(q.Missed, Is.EqualTo(1));
            Assert.That((q.OfTrack(0), q.OfTrack(1), q.OfTrack(2)), Is.EqualTo((Reconstructed.Background, Reconstructed.Good, Reconstructed.Ambiguous)));
            Assert.That(q.Tracks(Reconstructed.Background), Is.EqualTo(1));
            Assert.That((q.Good, q.Ambiguous, q.Wrong, q.Background), Is.EqualTo((2, 2, 1, 4)), "hits and tracks together");
            Assert.That((q.HasBackground, q.BackgroundParticles, q.BackgroundHits), Is.EqualTo((true, 2, 7)));
        }

        [Test]
        public void TheBackgroundHasAColourOfItsOwnAtEveryStageAndOneSwitch()
        {
            bool was = StageColours.On, missed = StageColours.ShowMissed;
            var shown = new bool[6];
            var shownSegmented = new bool[4];
            for (int q = 0; q < shown.Length; q++) shown[q] = StageColours.Shows((Reconstructed)q);
            for (int j = 0; j < shownSegmented.Length; j++) shownSegmented[j] = StageColours.Shows((Segmented)j);
            try
            {
                var style = new UnityEngine.Color(0.2f, 0.4f, 0.9f, 0.5f);
                StageColours.On = true;
                foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                {
                    UnityEngine.Color c = StageColours.Over(style, stage, Reconstructed.Unknown, true, false, background: true);
                    Assert.That((c.r, c.g, c.b, c.a), Is.EqualTo((StageColours.Background.r, StageColours.Background.g, StageColours.Background.b, style.a)), stage + ": the background's colour, the style's opacity");
                }
                Assert.That(StageColours.Of(Reconstructed.Background, true), Is.EqualTo(StageColours.Background));
                Assert.That(StageColours.Over(style, Stage.Simulation), Is.EqualTo(style), "the event's own simulation keeps the style's");
                StageColours.On = false;
                Assert.That(StageColours.Over(style, Stage.Simulation, background: true), Is.EqualTo(style), "stages not told apart: the style's");

                StageColours.ShowAll();
                StageColours.ShowBackground = false;
                Assert.That((StageColours.Shows(Reconstructed.Background), StageColours.AnyHidden), Is.EqualTo((false, true)));
                Assert.That(StageColours.Shows(Reconstructed.Unknown), Is.True, "not judged stays");
                StageColours.ShowAll();
                Assert.That(StageColours.ShowBackground, Is.True);
            }
            finally
            {
                StageColours.On = was;
                // the legend's colours as the user left them
                for (int q = 0; q < shown.Length; q++) StageColours.Show((Reconstructed)q, shown[q]);
                for (int j = 0; j < shownSegmented.Length; j++) StageColours.Show((Segmented)j, shownSegmented[j]);
                StageColours.ShowMissed = missed;
            }
        }
    }
}
