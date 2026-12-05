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
            "ROOT > Viewer > Player", "ROOT > Viewer > Physics", "ROOT > Viewer > Display", "ROOT > Viewer > Camera", "ROOT > Viewer > Detector", "Window > ROOT > Plot", "Player's Stages row", "ROOT > Data Display", "Data Display",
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
            // the viewer's own menu item is the one every "ROOT > Viewer > …" starts from
            Assert.That(UnityEditor.Menu.GetEnabled("ROOT/Viewer"), Is.True);
            // each window named has its item under the ROOT menu
            var items = new HashSet<string>();
            foreach (MethodInfo method in UnityEditor.TypeCache.GetMethodsWithAttribute<UnityEditor.MenuItem>())
                foreach (UnityEditor.MenuItem item in method.GetCustomAttributes<UnityEditor.MenuItem>()) items.Add(item.menuItem);
            foreach (string window in new[] { "ROOT/Viewer", "ROOT/Event Display", "ROOT/Geant4 Viewer", "ROOT/Plot" })
                Assert.That(items, Has.Member(window), "no menu item " + window);
            foreach (FieldInfo place in typeof(Where).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!place.IsLiteral || place.Name == nameof(Where.EventSources)) continue;
                string[] parts = ((string)place.GetRawConstantValue()).Split(new[] { " > " }, System.StringSplitOptions.None);
                string under = parts[0] + "/" + parts[1];
                Assert.That(items.Contains(under) || System.Linq.Enumerable.Any(items, item => item.StartsWith(under + "/")), Is.True, place.Name + ": nothing under the menu " + under);
            }
        }

        [Test]
        public void EachWindowHasAMenuAndAtMostFiveTabs()
        {
            int windows = 0;
            foreach (System.Type type in UnityEditor.TypeCache.GetTypesDerivedFrom<RootViewWindow>())
            {
                if (type.IsAbstract) continue;
                windows++;
                var window = (RootViewWindow)UnityEngine.ScriptableObject.CreateInstance(type);
                try
                {
                    var names = (UnityEngine.GUIContent[])type.GetProperty("TabNames", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
                    Assert.That(names.Length, Is.InRange(1, 5), type.Name + ": tabs");
                    foreach (UnityEngine.GUIContent name in names)
                    {
                        Assert.That(name.text.Split(' ').Length, Is.LessThanOrEqualTo(2), type.Name + ": a tab's name is a word or two: " + name.text);
                        Assert.That(name.tooltip, Is.Not.Empty, type.Name + " > " + name.text + ": says what it holds");
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(window);
                }
            }
            Assert.That(windows, Is.EqualTo(3), "ROOT Viewer, Event Display, Geant4 Viewer");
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
            // one object for the editor's session: what the Physics page sets is what is kept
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
                StageColours.On = false;
                Assert.That(StageColours.Over(style, Stage.Generator), Is.EqualTo(style));
            }
            finally { StageColours.On = was; }
        }
    }
}
