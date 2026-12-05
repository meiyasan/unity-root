using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// From a shot to a line on screen: the gun makes an event to the contract, the style table
    /// decides how each particle looks, and the layer draws what the event and the style say.
    /// </summary>
    public sealed class EventDisplayTests
    {
        private static Shot Pion(double charge, double phiDegrees) => new Shot
        {
            Pdg = charge > 0 ? 211 : -211, Charge = charge, Mass = 0.13957,
            Momentum = Shot.Direction(1.0, System.Math.PI / 2, phiDegrees * System.Math.PI / 180),
        };

        private static StepperOptions Short
        {
            get
            {
                StepperOptions options = StepperOptions.Default;
                options.MaxPathCm = 300;
                return options;
            }
        }

        [Test]
        public void TheGunMakesAnEventToTheContract()
        {
            var gun = new ParticleGun();
            Event heard = null;
            gun.EventReady += e => heard = e;
            var shots = new List<Shot> { Pion(+1, 0), Pion(-1, 90), new Shot { Pdg = 22, Momentum = new Vec3(0, 0, 2) } };
            Event made = gun.Fire(shots, new UniformField(new Vec3(0, 0, 1.7)), Short);

            Assert.That(heard, Is.SameAs(made), "firing hands the event to whoever listens");
            Assert.That(made.Particles.Count, Is.EqualTo(3));
            Assert.That(made.Count(ItemKind.Particle, Stage.Generator), Is.EqualTo(3), "a gun's particles are the generator stage");
            Assert.That(made.TrackPoints.Count, Is.GreaterThan(300));

            // Each particle's points are together, in order along it, and say whose they are.
            int owners = 0, previous = -1;
            double lastPath = -1;
            for (int i = 0; i < made.TrackPoints.Count; i++)
            {
                ItemRef owner = made.TrackPoints.Owner[i];
                Assert.That(owner.Kind, Is.EqualTo(ItemKind.Particle));
                if (owner.Index != previous)
                {
                    Assert.That(owner.Index, Is.EqualTo(previous + 1), "one particle after another, never interleaved");
                    previous = owner.Index;
                    owners++;
                    lastPath = -1;
                }
                Assert.That(made.TrackPoints.PathLength[i], Is.GreaterThan(lastPath));
                lastPath = made.TrackPoints.PathLength[i];
            }
            Assert.That(owners, Is.EqualTo(3));
            Assert.That(made.Particles.HasEndpoint[0] && made.Particles.HasEndpoint[2]);
            Assert.That(made.Particles.Endpoint[2].Z, Is.EqualTo(300).Within(1e-6), "the photon went straight for the whole path");
            Assert.That(made.TimeMax, Is.GreaterThan(made.TimeMin));
        }

        [Test]
        public void TheFirstRuleThatMatchesDecidesTheLook()
        {
            ParticleStyleTable byCharge = ParticleStyleTable.ByCharge();
            Assert.That(byCharge.Resolve(211, +1, Stage.Generator).Name, Is.EqualTo("positive"));
            Assert.That(byCharge.Resolve(11, -1, Stage.Simulation).Name, Is.EqualTo("negative"));
            Assert.That(byCharge.Resolve(22, 0, Stage.Generator).Name, Is.EqualTo("neutral"));

            ParticleStyleTable byParticle = ParticleStyleTable.ByParticle();
            Assert.That(byParticle.Resolve(-211, -1, Stage.Generator).Name, Is.EqualTo("pi-"));
            Assert.That(byParticle.Resolve(3122, 0, Stage.Generator), Is.SameAs(byParticle.Default), "what no rule names gets the default");

            // Order is the rule: a rule put first wins over one that would also match.
            byCharge.Rules.Insert(0, new StyleRule { Name = "reconstructed", OneStage = true, Stage = Stage.Reconstruction });
            Assert.That(byCharge.Resolve(211, +1, Stage.Reconstruction).Name, Is.EqualTo("reconstructed"));
            Assert.That(byCharge.Resolve(211, +1, Stage.Generator).Name, Is.EqualTo("positive"));
        }

        [Test]
        public void LineStylesAreReadFromRootsStrings()
        {
            // Not a ROOT style: a slot of our own, so that what the editor loaded is left alone.
            float[] before = new List<float>(RootLineStyles.Pattern(10)).ToArray();
            try
            {
                RootLineStyles.Set(10, "20 12 4 12");
                Assert.That(RootLineStyles.Pattern(10), Is.EqualTo(new[] { 20f, 12f, 4f, 12f }));
                Assert.That(RootLineStyles.Period(10), Is.EqualTo(48f));
                RootLineStyles.Set(10, "");
                Assert.That(RootLineStyles.Pattern(10), Is.Empty, "an empty string is a solid line");
                Assert.That(RootLineStyles.Period(10), Is.EqualTo(0f));
            }
            finally
            {
                RootLineStyles.Set(10, string.Join(" ", before));
            }
        }

        [Test]
        public void AThinLinesDashesStayDashes()
        {
            float[] before = new List<float>(RootLineStyles.Pattern(2)).ToArray();
            try
            {
                RootLineStyles.Set(2, "12 12"); // ROOT's own dashed style
                Assert.That(RootLineStyles.UnitPixels(1f) * 12f, Is.EqualTo(RootLineStyles.LeastDashPixels).Within(1e-4f), "1 px wide: the dash is the least, not 3 px");
                Assert.That(RootLineStyles.UnitPixels(2f) * 12f, Is.EqualTo(RootLineStyles.LeastDashPixels).Within(1e-4f), "2 px wide: the same, not 6 px");
                Assert.That(RootLineStyles.UnitPixels(8f), Is.EqualTo(2f).Within(1e-6f), "a wide line: ROOT's own unit, a quarter of its width");
            }
            finally
            {
                RootLineStyles.Set(2, string.Join(" ", before));
            }
        }

        // The line style and the colour of every vertex of the lines drawn, and its width, by the time it carries.
        private static List<(float Time, float Style, float Width, UnityEngine.Color Colour)> Drawn(UnityEngine.GameObject host)
        {
            UnityEngine.Mesh mesh = host.transform.Find("Tracks (generated)").GetComponent<UnityEngine.MeshFilter>().sharedMesh;
            var when = new List<UnityEngine.Vector2>();
            var style = new List<UnityEngine.Vector2>();
            mesh.GetUVs(1, when);
            mesh.GetUVs(2, style);
            UnityEngine.Color[] colours = mesh.colors;
            var drawn = new List<(float, float, float, UnityEngine.Color)>();
            for (int i = 0; i < colours.Length; i++) drawn.Add((when[i].x, style[i].x, when[i].y, colours[i]));
            return drawn;
        }

        private static bool Same(UnityEngine.Color a, UnityEngine.Color b) =>
            UnityEngine.Mathf.Abs(a.r - b.r) < 0.01f && UnityEngine.Mathf.Abs(a.g - b.g) < 0.01f && UnityEngine.Mathf.Abs(a.b - b.b) < 0.01f;

        // A generated pion with a line of its own (times 0 to 1), and either its simulated copy (times 10 to 11)
        // or a secondary of the simulation that is not it: the event holds a simulation either way.
        private static Event GeneratedPion(bool simulatedCopy)
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            if (simulatedCopy) b.Add(new Particle { Stage = Stage.Simulation, Collection = "Geant4", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            else b.Add(new Particle { Stage = Stage.Simulation, Collection = "Geant4", Pdg = 11, Charge = -1, Status = ParticleStatus.Secondary, Momentum = new Vec3(0, 0.01, 0), Parent = 0 });
            for (int p = 0; p < 2; p++)
                for (int k = 0; k < 2; k++)
                    b.Add(new TrackPoint { Stage = p == 0 ? Stage.Generator : Stage.Simulation, Collection = p == 0 ? "MCParticles" : "Geant4", Position = new Vec3(50 * k, p, 0), Time = 10 * p + k, PathLength = 50 * k, Owner = new ItemRef(ItemKind.Particle, p) });
            return b.Build();
        }

        [Test]
        public void AGeneratedPathIsSolidAloneAndDashedBesideItsSimulatedTrack()
        {
            var kept = new KeptSession();
            bool stagesWere = StageColours.On;
            var host = new UnityEngine.GameObject("RootView test generated paths") { hideFlags = UnityEngine.HideFlags.HideAndDontSave };
            try
            {
                StageColours.On = true;
                host.AddComponent<TrackLayer>();
                List<float> GeneratedStyles()
                {
                    var styles = new List<float>();
                    foreach (var v in Drawn(host))
                        if (v.Time < 5f && !styles.Contains(v.Style))
                        {
                            Assert.That(Same(v.Colour, StageColours.Generated), "a generated path: white");
                            styles.Add(v.Style);
                        }
                    return styles;
                }

                // its only line: solid
                EventQueue.Push(GeneratedPion(false));
                Assert.That(StageColours.LineStyleOf(EventQueue.Current, 0, 1, EventFilter.Current), Is.EqualTo(1));
                Assert.That(GeneratedStyles(), Is.EqualTo(new[] { 1f }));

                // beside Geant4's track of the same particle, both drawn: dashed, so that the two are told apart
                EventFilter.Current.GeneratorOnlyWhereNotSimulated = false;
                EventFilter.NotifyChanged();
                EventQueue.Push(GeneratedPion(true));
                Assert.That(StageColours.LineStyleOf(EventQueue.Current, 0, 1, EventFilter.Current), Is.EqualTo(StageColours.BesideSimulationLineStyle));
                Assert.That(StageColours.LineStyleOf(EventQueue.Current, 1, 1, EventFilter.Current), Is.EqualTo(1), "the simulated track itself: its rule's");
                Assert.That(GeneratedStyles(), Is.EqualTo(new[] { (float)StageColours.BesideSimulationLineStyle }));
                Assert.That(StageColours.LineStyleOf(EventQueue.Current, 0, 3, EventFilter.Current), Is.EqualTo(3), "a rule with a style of its own keeps it");

                // the simulation not shown: the generated path is the only line again
                EventFilter.Current.Simulation = false;
                EventFilter.NotifyChanged();
                Assert.That(GeneratedStyles(), Is.EqualTo(new[] { 1f }));
                EventFilter.Current.Simulation = true;
                EventFilter.NotifyChanged();

                // the outreach look: white and solid as well, at the look's track width (its clean collision, off, draws them wider)
                var look = new OutreachLook { TrackWidth = 3f, Majestic = false };
                TrackLayer.StyleOverride = OutreachDisplay.Style(look);
                EventQueue.Push(GeneratedPion(false));
                Assert.That(GeneratedStyles(), Is.EqualTo(new[] { 1f }));
                foreach (var v in Drawn(host))
                    if (v.Time < 5f) Assert.That(v.Width, Is.EqualTo(3f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                StageColours.On = stagesWere;
                kept.Dispose();
            }
        }

        [Test]
        public void AReconstructedTrackIsDrawnInTheColourOfHowItStands()
        {
            var kept = new KeptSession();
            bool stagesWere = StageColours.On, goodWas = StageColours.Shows(Reconstructed.Good), notJudgedWas = StageColours.Shows(Reconstructed.Unknown);
            var host = new UnityEngine.GameObject("RootView test reconstructed tracks") { hideFlags = UnityEngine.HideFlags.HideAndDontSave };
            try
            {
                StageColours.On = true;
                StageColours.Show(Reconstructed.Good, true);
                StageColours.Show(Reconstructed.Unknown, true);
                var layer = host.AddComponent<TrackLayer>();
                // good, ambiguous, wrong, and not judged (a colour of its own), by the time each carries
                UnityEngine.Color[] expected = { StageColours.Good, StageColours.Ambiguous, StageColours.Wrong, StageColours.NotJudged };
                Assert.That(Same(StageColours.NotJudged, StageColours.Good), Is.False, "not judged is told apart from good");
                void Check(string look)
                {
                    Assert.That(layer.Tracks, Is.EqualTo(4), look);
                    foreach (var v in Drawn(host))
                        Assert.That(Same(v.Colour, expected[(int)(v.Time / 10f)]), look + ": track " + (int)(v.Time / 10f) + " is " + v.Colour);
                }

                EventQueue.Push(IntegrationTests.JudgedTracks());
                Check("the style's");
                TrackLayer.StyleOverride = OutreachDisplay.Style(new OutreachLook());
                ParticleStyleTable.NotifyChanged();
                Check("the outreach look");

                // each colour of the legend has its own switch: the good off leaves what is not judged drawn
                StageColours.Show(Reconstructed.Good, false);
                Assert.That(layer.Tracks, Is.EqualTo(3));
                Assert.That(layer.Hidden, Is.EqualTo(1));
                StageColours.Show(Reconstructed.Unknown, false);
                Assert.That(layer.Tracks, Is.EqualTo(2));
                Assert.That(layer.Hidden, Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                StageColours.Show(Reconstructed.Good, goodWas);
                StageColours.Show(Reconstructed.Unknown, notJudgedWas);
                StageColours.On = stagesWere;
                kept.Dispose();
            }
        }

        [Test]
        public void TracksOfAFileWithNoTrackLinksKeepThePlainColourAndAreNeverHiddenAsNotJudged()
        {
            var kept = new KeptSession();
            bool stagesWere = StageColours.On, notJudgedWas = StageColours.Shows(Reconstructed.Unknown);
            var host = new UnityEngine.GameObject("RootView test unlinked tracks") { hideFlags = UnityEngine.HideFlags.HideAndDontSave };
            try
            {
                // hits held against the simulation, tracks linked to nothing: the hits are compared, the tracks are not
                var b = new EventBuilder();
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(10, 0, 0), Particle = 0 });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(10.1, 0, 0), Particle = -1 });
                for (int t = 0; t < 2; t++)
                {
                    b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", QOverP = 1, FirstPoint = -1 });
                    for (int k = 0; k < 2; k++)
                        b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Tracks", Position = new Vec3(10 * t, 20 * k, 0), Time = 10 * t + k, PathLength = 20 * k, Owner = new ItemRef(ItemKind.Track, t) });
                }
                Event e = b.Build();
                RecoQuality q = RecoQuality.Compare(e);
                Assert.That((q.Compared, q.HitsCompared, q.TracksLinked), Is.EqualTo((true, true, false)));
                Assert.That(q.NotJudged, Is.Zero, "nothing counted as not judged");

                StageColours.On = true;
                StageColours.Show(Reconstructed.Unknown, true);
                var layer = host.AddComponent<TrackLayer>();
                EventQueue.Push(e);
                int drawn = layer.Tracks;
                Assert.That(drawn, Is.GreaterThanOrEqualTo(2), "the two tracks");
                foreach (var v in Drawn(host))
                    if (v.Time >= 0f && v.Time < 20f && !Same(v.Colour, StageColours.Generated))
                        Assert.That(Same(v.Colour, StageColours.Of(Reconstructed.Unknown, false)), "the reconstruction's plain colour, not that of what is not judged: " + v.Colour);
                StageColours.Show(Reconstructed.Unknown, false);
                Assert.That((layer.Tracks, layer.Hidden), Is.EqualTo((drawn, 0)), "not judged switched off: the tracks are not of it");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                StageColours.Show(Reconstructed.Unknown, notJudgedWas);
                StageColours.On = stagesWere;
                kept.Dispose();
            }
        }

        [Test]
        public void TheLayerDrawsWhatTheEventAndTheStyleSay()
        {
            var kept = new KeptSession();
            var host = new UnityEngine.GameObject("RootView test tracks") { hideFlags = UnityEngine.HideFlags.HideAndDontSave };
            try
            {
                var layer = host.AddComponent<TrackLayer>();
                var gun = new ParticleGun();
                var shots = new List<Shot> { Pion(+1, 0), Pion(-1, 0), new Shot { Pdg = 22, Momentum = new Vec3(1, 1, 0) } };
                EventQueue.Push(gun.Build(shots, new UniformField(new Vec3(0, 0, 1.7)), Short));
                Assert.That(layer.Tracks, Is.EqualTo(3), "a line for each particle");
                Assert.That(layer.Points, Is.EqualTo(EventQueue.Current.TrackPoints.Count));
                Assert.That(layer.WorldBounds.size.magnitude, Is.GreaterThan(1f), "metres of track");

                // A rule that hides is a filter.
                ParticleStyleTable style = ParticleStyleTable.ByCharge();
                style.Rules[2].Visible = false; // neutral
                ParticleStyleTable.Current = style;
                Assert.That(layer.Tracks, Is.EqualTo(2));
                Assert.That(layer.Hidden, Is.EqualTo(1));

                // Coloured by a quantity: each track in the palette's colour for its value, between
                // the event's smallest and largest; the rules still decide what is shown.
                style.Rules[2].Visible = true;
                style.ColourBy = "py";
                ParticleStyleTable.Current = style;
                Assert.That(layer.Tracks, Is.EqualTo(3));
                UnityEngine.Mesh drawn = host.transform.Find("Tracks (generated)").GetComponent<UnityEngine.MeshFilter>().sharedMesh;
                UnityEngine.Color[] colours = drawn.colors;
                // The pions go along x (py = 0), the photon has py = 1: the two ends of the scale.
                UnityEngine.Color low = RootPalette.Sample(0f), high = RootPalette.Sample(1f);
                Assert.That(((UnityEngine.Vector4)colours[0] - (UnityEngine.Vector4)low).magnitude, Is.LessThan(0.02f), "the first pion: the scale's low end");
                Assert.That(((UnityEngine.Vector4)colours[colours.Length - 1] - (UnityEngine.Vector4)high).magnitude, Is.LessThan(0.02f), "the photon: its top");
                style.ColourBy = string.Empty;
                ParticleStyleTable.Current = style;

                // A tail is a fraction of the event's length, and whole tracks have none.
                layer.Tail = 0.25f;
                Assert.That(layer.Tail, Is.EqualTo(0.25f));

                EventQueue.Clear();
                Assert.That(layer.Tracks, Is.EqualTo(0), "no event, nothing drawn");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                kept.Dispose();
            }
        }
    }
}
