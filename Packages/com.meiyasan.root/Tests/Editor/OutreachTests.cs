using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The outreach display: the jets it draws as cones, what its caption says, the event header it
    /// reads that from, and that switching it off leaves the user's own look as it was.
    /// </summary>
    public sealed class OutreachTests
    {
        private static Particle Primary(int pdg, double charge, double mass, Vec3 momentum) => new Particle
        {
            Stage = Stage.Generator, Collection = "MCParticles", Pdg = pdg, Charge = charge, Mass = mass,
            Status = ParticleStatus.Primary, Momentum = momentum, Parent = -1,
        };

        private static Vec3 Along(double p, double eta, double phi)
        {
            double theta = 2 * Math.Atan(Math.Exp(-eta));
            return new Vec3(p * Math.Sin(theta) * Math.Cos(phi), p * Math.Sin(theta) * Math.Sin(phi), p * Math.Cos(theta));
        }

        [Test]
        public void TwoSpraysAreTwoJetsAndTheElectronStaysItself()
        {
            var builder = new EventBuilder();
            // A spray of three pions about (eta 0.5, phi 0.3), one of two about (eta -0.8, phi 3.0).
            builder.Add(Primary(211, 1, 0.13957, Along(5, 0.50, 0.30)));
            builder.Add(Primary(-211, -1, 0.13957, Along(3, 0.62, 0.21)));
            builder.Add(Primary(22, 0, 0, Along(2, 0.41, 0.42)));
            builder.Add(Primary(321, 1, 0.493677, Along(4, -0.80, 3.00)));
            builder.Add(Primary(-211, -1, 0.13957, Along(1.5, -0.95, 2.85)));
            // The scattered electron, between them; a neutrino, never seen.
            builder.Add(Primary(11, -1, 0.000511, Along(10, 0.45, 0.35)));
            builder.Add(Primary(12, 0, 0, Along(8, 0.0, 1.5)));
            Event e = builder.Build();

            List<Jet> jets = ConeJets.Find(e, 0.7, 2.0);
            Assert.AreEqual(2, jets.Count, "two sprays, two jets");
            double first = Math.Sqrt(25 + 0.13957 * 0.13957) + Math.Sqrt(9 + 0.13957 * 0.13957) + 2;
            double second = Math.Sqrt(16 + 0.493677 * 0.493677) + Math.Sqrt(2.25 + 0.13957 * 0.13957);
            Assert.AreEqual(first, jets[0].Energy, 1e-9, "the larger: its three particles' energies, and not the electron's beside it");
            Assert.AreEqual(3, jets[0].Particles);
            Assert.AreEqual(second, jets[1].Energy, 1e-9);
            Assert.AreEqual(0.5, jets[0].Eta, 0.1);
            Assert.AreEqual(-0.85, jets[1].Eta, 0.1);

            List<Jet> withLeptons = ConeJets.Find(e, 0.7, 2.0, withLeptons: true);
            Assert.AreEqual(2, withLeptons.Count, "the electron falls in the first spray's cone");
            Assert.AreEqual(first + Math.Sqrt(100 + 0.000511 * 0.000511), withLeptons[0].Energy, 1e-9, "and is then part of it");
            Assert.AreEqual(1, ConeJets.Find(e, 0.7, 7.0).Count, "a jet below the least energy is left out");

            // the opening: nearest first until 90 % of the energy is in — here all three of the first
            // jet's particles (the first two hold 8.0 of 10.0 GeV), so the farthest one's angle
            Vec3 axis = jets[0].Momentum;
            double Angle(Vec3 p) => Math.Acos(Vec3.Dot(p, axis) / Math.Sqrt(p.SqrMagnitude * axis.SqrMagnitude));
            double widest = Math.Max(Angle(Along(5, 0.50, 0.30)), Math.Max(Angle(Along(3, 0.62, 0.21)), Angle(Along(2, 0.41, 0.42))));
            Assert.AreEqual(widest, jets[0].Opening, 1e-9);
            // the same jet forward: the same ΔR spread, about cosh η times narrower in space
            var forward = new EventBuilder();
            forward.Add(Primary(211, 1, 0.13957, Along(5, 3.50, 0.30)));
            forward.Add(Primary(-211, -1, 0.13957, Along(3, 3.62, 0.21)));
            forward.Add(Primary(22, 0, 0, Along(2, 3.41, 0.42)));
            Jet ahead = ConeJets.Find(forward.Build(), 0.7, 2.0)[0];
            Assert.Less(ahead.Opening, jets[0].Opening / 10, "at η 3.5 the same spread in η, φ is over ten times narrower in angle");
        }

        [Test]
        public void OneTrackIsNotAJetAndAHardJetIsNarrowerWithAVariableSize()
        {
            // a lone 20 GeV pion far from anything, and a 100 GeV spray: a 90 GeV pion with a 10 GeV
            // photon 0.5 away in η
            var builder = new EventBuilder();
            builder.Add(Primary(211, 1, 0.13957, Along(20, -1.0, 2.5)));
            builder.Add(Primary(211, 1, 0.13957, Along(90, 0.0, 0.0)));
            builder.Add(Primary(22, 0, 0, Along(10, 0.5, 0.0)));
            Event e = builder.Build();

            Assert.AreEqual(2, ConeJets.Find(e, 0.7, 2.0).Count, "one particle each is a jet when one is enough");
            List<Jet> two = ConeJets.Find(e, 0.7, 2.0, leastParticles: 2);
            Assert.AreEqual(1, two.Count, "the lone pion is one track, not a jet");
            Assert.AreEqual(2, two[0].Particles);

            // ρ / pT: 30 GeV over the spray's ~100 GeV of pT is 0.3 — the photon 0.5 away is no longer in it
            List<Jet> variable = ConeJets.Find(e, 0.7, 2.0, rho: 30);
            Jet hard = variable[0];
            Assert.AreEqual(1, hard.Particles, "the hard jet gathers within 0.3, not 0.7");
            Assert.AreEqual(30.0 / 90, hard.Radius, 0.01);
            Assert.AreEqual(0.7, ConeJets.RadiusFor(10, 0.7, 30), 1e-12, "a soft jet is held at the largest size");
            Assert.AreEqual(ConeJets.SmallestRadius, ConeJets.RadiusFor(1000, 0.7, 30), 1e-12, "a very hard one at the smallest");
            Assert.AreEqual(0.7, ConeJets.RadiusFor(1000, 0.7, 0), 1e-12, "no ρ: the fixed size");
        }

        [Test]
        public void TheProcessAndTheTimeAreKeptWithTheEventAndOldFilesStillRead()
        {
            var builder = new EventBuilder { Header = new EventHeader { Run = 12, Number = 345, Source = "/data/dis.root", Entry = 7, Process = "J/ψ photoproduction", Timestamp = 1700000000 } };
            builder.Add(Primary(211, 1, 0.13957, Along(1, 0, 0)));
            var stream = new MemoryStream();
            EventIO.Write(stream, new[] { builder.Build() });
            stream.Position = 0;
            EventHeader back = EventIO.Read(stream)[0].Header;
            Assert.AreEqual("J/ψ photoproduction", back.Process);
            Assert.AreEqual(1700000000, back.Timestamp);
            Assert.AreEqual(345, back.Number);

            // Layout 1, as the Geant4 bridge writes it: no process, no time.
            var old = new MemoryStream();
            using (var w = new BinaryWriter(old, Encoding.UTF8, true))
            {
                w.Write(0x56455652u);
                w.Write(1);
                w.Write(1);
                w.Write(3L); w.Write(4L); w.Write("old"); w.Write(5L); w.Write(0.0);
                w.Write(0); // collections
                for (int table = 0; table < 6; table++) w.Write(0);
            }
            old.Position = 0;
            EventHeader read = EventIO.Read(old)[0].Header;
            Assert.AreEqual(4, read.Number);
            Assert.AreEqual("old", read.Source);
            Assert.IsTrue(string.IsNullOrEmpty(read.Process));
            Assert.AreEqual(0, read.Timestamp);
        }

        [Test]
        public void EachParticlesSourceIsKeptAndALayoutWithoutItIsTheEventsOwn()
        {
            var builder = new EventBuilder();
            builder.Add(Primary(211, 1, 0.13957, Along(1, 0, 0)));
            Particle merged = Primary(11, -1, 0.000511, Along(0, 1, 0));
            merged.Source = 3;
            builder.Add(merged);
            var stream = new MemoryStream();
            EventIO.Write(stream, new[] { builder.Build() });
            stream.Position = 0;
            Event back = EventIO.Read(stream)[0];
            Assert.That((back.Particles.Source[0], back.Particles.Source[1]), Is.EqualTo(((byte)0, (byte)3)));
            Assert.That((back.HasBackground, back.BackgroundParticles), Is.EqualTo((true, 1)));

            // Layout 3, as the bridge wrote it before: no source; every particle the event's own.
            var old = new MemoryStream();
            using (var w = new BinaryWriter(old, Encoding.UTF8, true))
            {
                w.Write(0x56455652u);
                w.Write(3);
                w.Write(1);
                w.Write(3L); w.Write(4L); w.Write("old"); w.Write(5L); w.Write(0.0); w.Write("dis"); w.Write(6L);
                w.Write(1); w.Write("MCParticles");
                w.Write(1); // one particle
                w.Write((byte)Stage.Generator); w.Write(0); w.Write(0L);
                w.Write(1001); w.Write(-1.0); w.Write(0.000511); w.Write((byte)ParticleStatus.Primary);
                for (int k = 0; k < 6; k++) w.Write(0.0); // vertex, momentum
                w.Write(0.0); // time
                for (int k = 0; k < 3; k++) w.Write(0.0); // endpoint
                w.Write(false); w.Write(-1);
                for (int table = 0; table < 5; table++) w.Write(0);
                w.Write(0); // values
            }
            old.Position = 0;
            Event read = EventIO.Read(old)[0];
            Assert.That(read.Particles.Count, Is.EqualTo(1));
            Assert.That(read.Particles.Pdg[0], Is.EqualTo(1001));
            Assert.That(read.Particles.Source[0], Is.EqualTo(0));
            Assert.That(read.HasBackground, Is.False);
        }

        [Test]
        public void TheCaptionSaysWhatIsKnownAndLeavesOutTheRest()
        {
            // The caption names the stage when the filter shows one alone; with every stage on (a fresh
            // filter) it does not — the user's filter, which may show one, is put back afterwards.
            EventFilter usersFilter = EventFilter.Current;
            EventFilter.Current = new EventFilter();
            try
            {
                // The line about the view (a section open, the detector taken apart) is the user's
                // Scene view's, whatever it is at the time: left out of the comparison.
                string view = OutreachDisplay.ViewDescription();
                List<string> Lines(OutreachLook of, Event e)
                {
                    List<string> lines = OutreachDisplay.CaptionLines(of, e, 0);
                    if (view.Length > 0) lines.RemoveAll(line => line == view);
                    return lines;
                }
                var look = new OutreachLook { Process = "DIS, Q² > 10 GeV²" };
                var gun = new EventBuilder { Header = new EventHeader { Source = "Particle gun", Entry = 7 } };
                gun.Add(Primary(211, 1, 0.13957, Along(1, 0, 0)));
                CollectionAssert.AreEqual(new[] { "Process: DIS, Q² > 10 GeV²", "Event 7", "Particle gun" }, Lines(look, gun.Build()),
                    "the process from the panel, no run, no date: their lines are left out");

                var file = new EventBuilder { Header = new EventHeader { Run = 12, Number = 345, Source = "/data/collider/dis_18x275.root", Entry = 2, Process = "J/ψ photoproduction", Timestamp = 1700000000 } };
                file.Add(Primary(211, 1, 0.13957, Along(1, 0, 0)));
                CollectionAssert.AreEqual(new[] { "Process: J/ψ photoproduction", "Run 12  ·  Event 345", "2023-11-14  22:13:20 UTC", "dis_18x275.root" }, Lines(look, file.Build()),
                    "the event's own process wins; the file by its name");

                CollectionAssert.IsEmpty(Lines(new OutreachLook(), Event.Empty), "nothing shown, nothing said");

                EventFilter.Current.ShowOnly(Stage.Simulation);
                List<string> oneStage = OutreachDisplay.CaptionLines(look, gun.Build(), 0);
                Assert.IsTrue(oneStage.Exists(line => line.StartsWith("Simulated event")), "one stage shown: the caption says which; got " + string.Join(" | ", oneStage));
            }
            finally
            {
                EventFilter.Current = usersFilter;
            }
        }

        [Test]
        public void SwitchedOffEverythingIsAsTheUserHadIt()
        {
            ParticleStyleTable userStyle = ParticleStyleTable.Current;
            var host = new GameObject("outreach test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var stage = host.AddComponent<DetectorStage>();
                var own = new Color(0.3f, 0.2f, 0.1f, 1f);
                stage.Background = own;
                var display = host.AddComponent<OutreachDisplay>();
                Assert.IsNull(TrackLayer.StyleOverride, "off: the user's style");

                display.Set(new OutreachLook { On = true });
                Assert.IsNotNull(TrackLayer.StyleOverride, "on: the outreach look stands in");
                Assert.IsTrue(TrackLayer.Glow);
                Assert.AreEqual(display.Look.Background, stage.Background);
                Assert.Greater(HitLayer.ColourOverride.a, 0f);
                Assert.Greater(Shader.GetGlobalVector("_RVGlass").x, 0.5f);
                Assert.AreSame(userStyle, ParticleStyleTable.Current, "the user's table is not replaced, only stood in for");

                display.Look.On = false;
                display.Apply();
                Assert.IsNull(TrackLayer.StyleOverride);
                Assert.IsFalse(TrackLayer.Glow);
                Assert.AreEqual(0f, HitLayer.ColourOverride.a);
                Assert.AreEqual(0, HitLayer.SkipCollections.Length);
                Assert.AreEqual(own, stage.Background, "the stage's own background back");
                Assert.AreEqual(0f, Shader.GetGlobalVector("_RVGlass").x);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
            Assert.IsNull(TrackLayer.StyleOverride, "and nothing left behind");
        }

        // The detectors of the scene the tests run in, drawn again with their own numbers: a test's detector set the shaders'.
        private static void DetectorsAsTheyWere()
        {
            foreach (DetectorRenderer one in DetectorRenderer.All)
                if (one != null) one.ApplyOpacity();
        }

        [Test]
        public void TheLookHasItsOwnOpacityLuminosityAndSaturationAndThePlainDetectorKeepsItsOwn()
        {
            var host = new GameObject("outreach grade test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var detector = host.AddComponent<DetectorRenderer>();
                detector.Opacity = 0.8f;
                detector.Luminosity = 1.2f;
                var display = host.AddComponent<OutreachDisplay>();
                display.Set(new OutreachLook { On = true, OwnGrade = true, Opacity = 0.9f, Luminosity = 2.5f, Saturation = 1.75f });
                Assert.AreEqual(0.9f, detector.OpacityDrawn, 1e-6f, "on: drawn with the look's own");
                Assert.AreEqual(2.5f, detector.LuminosityDrawn, 1e-6f);
                Assert.AreEqual(1.75f, detector.SaturationDrawn, 1e-6f);
                Assert.AreEqual(0.8f, Shader.GetGlobalFloat("_RVGlassSolid"), 1e-5f, "the shaders have the look's");
                Assert.AreEqual(1.5f, Shader.GetGlobalVector("_RVGlassGrade").x, 1e-5f);
                Assert.AreEqual(0.75f, Shader.GetGlobalVector("_RVGlassGrade").y, 1e-5f);
                Assert.AreEqual(0.8f, detector.Opacity, 1e-6f, "the detector's own are left as they are");
                Assert.AreEqual(1.2f, detector.Luminosity, 1e-6f);

                display.Look.On = false;
                display.Apply();
                Assert.AreEqual(0.8f, detector.OpacityDrawn, 1e-6f, "off: drawn with the detector's own again");
                Assert.AreEqual(0.6f, Shader.GetGlobalFloat("_RVGlassSolid"), 1e-5f);
                Assert.AreEqual(0.2f, Shader.GetGlobalVector("_RVGlassGrade").x, 1e-5f);
                Assert.AreEqual(0f, Shader.GetGlobalVector("_RVGlassGrade").y, 1e-5f, "and none of the look's colour on the plain detector");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                DetectorsAsTheyWere();
            }
        }

        // A detector and its outreach display as a scene kept before the look had its own numbers gives them back:
        // the detector's, set for the glass, and a look with none of its own.
        private static OutreachDisplay KeptBefore(GameObject host, bool on, float opacity, float luminosity, float saturation, out DetectorRenderer detector)
        {
            host.SetActive(false);
            detector = host.AddComponent<DetectorRenderer>();
            detector.Opacity = opacity;
            detector.Luminosity = luminosity;
            detector.Saturation = saturation;
            var display = host.AddComponent<OutreachDisplay>();
            display.Look.OwnGrade = false;
            display.Look.On = on;
            // read back, as from its scene: one made here and now would have its numbers as its own
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(display), display);
            Assert.IsFalse(display.Look.OwnGrade, "as it was kept");
            host.SetActive(true);
            return display;
        }

        [Test]
        public void ALookKeptBeforeItHadItsOwnTakesTheDetectorsOnce()
        {
            var host = new GameObject("outreach grade test") { hideFlags = HideFlags.HideAndDontSave };
            var off = new GameObject("outreach grade test, off") { hideFlags = HideFlags.HideAndDontSave };
            var made = new GameObject("outreach grade test, as made") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                // kept with the look on: the detector's numbers had been set for its glass
                OutreachDisplay display = KeptBefore(host, true, 0.971f, 2.47f, 1.75f, out DetectorRenderer detector);
                Assert.IsTrue(display.Look.OwnGrade);
                Assert.AreEqual(0.971f, display.Look.Opacity, 1e-6f, "the look keeps the picture it gave");
                Assert.AreEqual(2.47f, display.Look.Luminosity, 1e-6f);
                Assert.AreEqual(1.75f, display.Look.Saturation, 1e-6f);
                Assert.AreEqual(0.971f, detector.OpacityDrawn, 1e-6f);
                Assert.AreEqual(2.47f, detector.LuminosityDrawn, 1e-6f);
                Assert.IsTrue(detector.GradeIsAsMade, "and the plain detector is as it is made again");
                Assert.AreEqual(DetectorRenderer.OpacityAsMade, detector.Opacity, 1e-6f);

                // once: what is set from then on is each look's own
                detector.Luminosity = 1.3f;
                display.Apply();
                Assert.AreEqual(2.47f, display.Look.Luminosity, 1e-6f);
                Assert.AreEqual(1.3f, detector.Luminosity, 1e-6f);

                // kept with the look off: the numbers had been set for the glass all the same (the rows that set
                // them worked only while it was on), and the plain detector was drawn with them
                OutreachDisplay other = KeptBefore(off, false, 0.9f, 2f, 1.5f, out DetectorRenderer second);
                Assert.AreEqual(0.9f, other.Look.Opacity, 1e-6f);
                Assert.AreEqual(2f, other.Look.Luminosity, 1e-6f);
                Assert.AreEqual(1.5f, other.Look.Saturation, 1e-6f);
                Assert.IsTrue(second.GradeIsAsMade, "the plain detector as it is made, whether the look was on or off");
                Assert.AreEqual(DetectorRenderer.OpacityAsMade, second.OpacityDrawn, 1e-6f, "off: drawn with the detector's own");

                // a detector as it is made: the look takes that, and nothing is changed
                OutreachDisplay third = KeptBefore(made, true, DetectorRenderer.OpacityAsMade, DetectorRenderer.LuminosityAsMade, DetectorRenderer.SaturationAsMade, out DetectorRenderer plain);
                Assert.IsTrue(third.Look.OwnGrade);
                Assert.AreEqual(DetectorRenderer.OpacityAsMade, third.Look.Opacity, 1e-6f);
                Assert.IsTrue(plain.GradeIsAsMade);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(off);
                UnityEngine.Object.DestroyImmediate(made);
                DetectorsAsTheyWere();
            }
        }

        [Test]
        public void ALookKeptBeforeInPlaceOfOneWithItsOwnKeepsThePicture()
        {
            var host = new GameObject("outreach grade test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var detector = host.AddComponent<DetectorRenderer>();
                var display = host.AddComponent<OutreachDisplay>();
                display.Set(new OutreachLook { On = true, OwnGrade = true, Opacity = 0.9f, Luminosity = 2.5f, Saturation = 1.75f });
                // as the look kept for the user before it had its own gives it: the detector's are no longer the glass's
                display.Set(new OutreachLook { On = true });
                Assert.IsTrue(display.Look.OwnGrade);
                Assert.AreEqual(0.9f, display.Look.Opacity, 1e-6f);
                Assert.AreEqual(2.5f, display.Look.Luminosity, 1e-6f);
                Assert.AreEqual(1.75f, display.Look.Saturation, 1e-6f);
                Assert.AreEqual(0.9f, detector.OpacityDrawn, 1e-6f);
                Assert.IsTrue(detector.GradeIsAsMade);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                DetectorsAsTheyWere();
            }
        }

        [Test]
        public void ADisplayNewlyPutOnADetectorLeavesTheDetectorsNumbersAlone()
        {
            var host = new GameObject("outreach grade test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var detector = host.AddComponent<DetectorRenderer>();
                detector.Opacity = 0.3f; // set by the user for the plain look
                var display = host.AddComponent<OutreachDisplay>();
                Assert.IsTrue(display.Look.OwnGrade, "a new look's numbers are its own from the start");
                display.Look.On = true;
                display.Apply();
                Assert.AreEqual(0.3f, detector.Opacity, 1e-6f, "the plain detector's stay");
                Assert.AreEqual(DetectorRenderer.OpacityAsMade, detector.OpacityDrawn, 1e-6f, "and the look draws with its own");
                display.Look.On = false;
                display.Apply();
                Assert.AreEqual(0.3f, detector.OpacityDrawn, 1e-6f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                DetectorsAsTheyWere();
            }
        }

        [Test]
        public void TheScenesLogoIsDrawnWhenTheUserChoseNone()
        {
            var holder = new GameObject("experiment");
            try
            {
                ExperimentScene experiment = holder.AddComponent<ExperimentScene>();
                experiment.CaptionLogo = "Assets/Some/logo.png";
                var look = new OutreachLook();
                Assert.AreEqual("Assets/Some/logo.png", OutreachDisplay.LogoOf(look, experiment), "none chosen: the scene's");
                look.LogoPath = "/elsewhere/own.png";
                Assert.AreEqual("/elsewhere/own.png", OutreachDisplay.LogoOf(look, experiment), "the user's own first");
                Assert.AreEqual(string.Empty, OutreachDisplay.LogoOf(new OutreachLook(), null), "neither: none");
                experiment.CaptionLogo = string.Empty;
                Assert.AreEqual(string.Empty, OutreachDisplay.LogoOf(new OutreachLook(), experiment), "a scene that names none");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }
    }
}
