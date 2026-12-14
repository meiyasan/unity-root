using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The size of a hit's mark and its flare. A mark is a size in the detector, larger as the view comes closer, within a
    /// least and a most on screen, that the shader is given with the detector's own scale (or pixels whatever the zoom); its
    /// flare as its hit arrives lasts a moment of play at the pace set, and none while the event stands still (a 7 µs frame
    /// paused after its collision kept every hit of it flared, twice its size and half white). One size rule for every hit,
    /// in both looks: the detector's noise and a step of the reconstruction quiet, smaller, fainter and under the rest.
    /// </summary>
    public sealed class HitSizeTests
    {
        // The session and everything a mark's size and colour are decided by, as the tests want them — the stages told apart,
        // every colour of the legend drawn, no verdict, no ground truth, no noise named, nothing picked, the flare as it
        // comes — all given back; a host for the layer.
        private sealed class Drawn : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly bool stages = StageColours.On, missed = StageColours.ShowMissed;
            private readonly bool[] shown = new bool[6], shownSegmented = new bool[4];
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            private readonly Func<string, bool> noise = RecoQuality.NoiseIn;
            private readonly int picked = EventSelection.Particle;
            private readonly float flareSeconds = HitLayer.FlareSeconds, flareGrow = HitLayer.FlareGrow;
            public readonly GameObject Host = new GameObject("RootView test hit sizes") { hideFlags = HideFlags.HideAndDontSave };

            public Drawn()
            {
                for (int q = 0; q < shown.Length; q++) shown[q] = StageColours.Shows((Reconstructed)q);
                for (int j = 0; j < shownSegmented.Length; j++) shownSegmented[j] = StageColours.Shows((Segmented)j);
                StageColours.On = true;
                StageColours.ShowAll();
                Verdict.Layout = null;
                Truth.Code = null;
                RecoQuality.NoiseIn = null;
                EventSelection.Particle = -1;
                HitLayer.FlareSeconds = 0.3f;
                HitLayer.FlareGrow = 0.6f;
            }

            // A hit layer: every hit shown whatever the clock says, or as the clock reaches them.
            public HitLayer Layer(bool allHits = true)
            {
                var layer = Host.AddComponent<HitLayer>();
                layer.AllHits = allHits;
                return layer;
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Host);
                HitLayer.FlareSeconds = flareSeconds;
                HitLayer.FlareGrow = flareGrow;
                EventSelection.Particle = picked;
                RecoQuality.NoiseIn = noise;
                Truth.Code = code;
                Verdict.Layout = layout;
                for (int q = 0; q < shown.Length; q++) StageColours.Show((Reconstructed)q, shown[q]);
                for (int j = 0; j < shownSegmented.Length; j++) StageColours.Show((Segmented)j, shownSegmented[j]);
                StageColours.ShowMissed = missed;
                StageColours.On = stages;
                session.Dispose();
            }
        }

        private static Mesh HitMesh(GameObject host)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == "Hits") return f.sharedMesh;
            Assert.Fail("no hits drawn");
            return null;
        }

        private static Material HitMaterial(GameObject host)
        {
            foreach (MeshRenderer r in host.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null && r.sharedMaterial.name == "Hits") return r.sharedMaterial;
            Assert.Fail("no hits drawn");
            return null;
        }

        // The colour of each hit drawn (its four corners carry the one), and its mark's size (below zero: a ring).
        private static (Color Colour, float Size)[] Hits(GameObject host)
        {
            Mesh mesh = HitMesh(host);
            Color[] colours = mesh.colors;
            var when = new List<Vector2>();
            mesh.GetUVs(1, when);
            var hits = new (Color, float)[colours.Length / 4];
            for (int i = 0; i < hits.Length; i++) hits[i] = (colours[4 * i], when[4 * i].y);
            return hits;
        }

        // The hits whose marks are drawn first (under the others), as many as asked.
        private static HashSet<int> DrawnFirst(GameObject host, int count)
        {
            int[] order = HitMesh(host).triangles;
            var first = new HashSet<int>();
            for (int k = 0; k < count; k++) first.Add(order[6 * k] / 4);
            return first;
        }

        private static Particle Pion() => new Particle
        {
            Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Mass = 0.13957,
            Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1,
        };

        // A pion and its simulated hits at the times given, ns: the event's clock runs from the first to the last.
        private static Event Timed(params double[] times)
        {
            var b = new EventBuilder();
            int pion = b.Add(Pion());
            for (int i = 0; i < times.Length; i++)
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSim", Id = i, Position = new Vec3(10 * (i + 1), 0, 0), Energy = 1e-4, Time = times[i], Particle = pion });
            return b.Build();
        }

        [Test]
        public void TheFlareLastsAMomentOfPlayAtThePaceSetAndNoneWhileTheEventStandsStill()
        {
            using (var drawn = new Drawn())
            {
                drawn.Layer(allHits: false);
                Assert.AreEqual(EventPlayer.DefaultSecondsPerMicrosecond, EventPlayer.SecondsPerMicrosecond, "a nanosecond a tenth of a second");
                Assert.AreEqual(1.0, EventPlayer.Speed);
                Event frame = Timed(0, 10, 7000); // a time frame of 7 µs
                EventQueue.Push(frame);
                Assert.AreEqual(7000.0, frame.TimeMax - frame.TimeMin, 1e-9);
                Material material = HitMaterial(drawn.Host);
                Assert.IsFalse(EventPlayer.Playing);
                Assert.LessOrEqual(material.GetFloat("_RVHitFlare"), 1e-6f, "shown, not playing: no flare");

                EventPlayer.Play();
                Assert.IsTrue(EventPlayer.Playing);
                Assert.AreEqual(10.0, EventPlayer.NsPerSecondOf(frame), 1e-9, "10 ns of the frame a second of play");
                float flare = material.GetFloat("_RVHitFlare");
                Assert.AreEqual(HitLayer.FlareSeconds * 10f, flare, 1e-4f, "0.3 s of play: 3 ns");
                Assert.LessOrEqual(flare, 5f, "half a second of play at most, not a fiftieth of the frame (140 ns, 14 s of play)");
                Assert.Greater(flare, 0f);

                EventPlayer.Pause();
                Assert.LessOrEqual(material.GetFloat("_RVHitFlare"), 1e-6f, "paused: settled at once, though the clock did not move");
                EventPlayer.Play();
                Assert.AreEqual(flare, material.GetFloat("_RVHitFlare"), 1e-6f, "playing again: the flare again");

                // faster: the same moment of play is more of the frame's clock
                EventPlayer.Speed = 4;
                EventQueue.SetClock(100);
                Assert.AreEqual(HitLayer.FlareSeconds * 40f, material.GetFloat("_RVHitFlare"), 1e-3f, "at 4×: 12 ns");
                EventPlayer.Speed = 1;

                // stepped, or at the end: the event stands still, nothing flares
                EventPlayer.Step(0.01);
                Assert.IsFalse(EventPlayer.Playing);
                Assert.LessOrEqual(material.GetFloat("_RVHitFlare"), 1e-6f, "stepped: no flare");
                EventPlayer.Play();
                Assert.Greater(material.GetFloat("_RVHitFlare"), 0f);
                EventPlayer.End();
                Assert.LessOrEqual(material.GetFloat("_RVHitFlare"), 1e-6f, "at its end: no flare");
            }
        }

        [Test]
        public void AShortEventStillFlaresWithinAFiftiethOfIt()
        {
            using (var drawn = new Drawn())
            {
                drawn.Layer(allHits: false);
                Event gun = Timed(0, 12, 29); // the particle gun's 29 ns
                Assert.AreEqual(29f / 50f, HitLayer.FlareNs(gun, true), 1e-5f, "0.3 s of play would be 3 ns: within a fiftieth of the event");
                Assert.AreEqual(0f, HitLayer.FlareNs(gun, false), "not playing: none");
                Assert.AreEqual(0f, HitLayer.FlareNs(null, true));

                EventQueue.Push(gun);
                EventPlayer.Play();
                Assert.Greater(HitMaterial(drawn.Host).GetFloat("_RVHitFlare"), 0f, "playing: a flare, seen");
                Assert.AreEqual(29f / 50f, HitMaterial(drawn.Host).GetFloat("_RVHitFlare"), 1e-5f);
                EventPlayer.Pause();
            }
        }

        [Test]
        public void TheShaderIsGivenTheMarksSizeInTheDetectorWithItsScaleOrNone()
        {
            using (var drawn = new Drawn())
            {
                HitLayer layer = drawn.Layer();
                EventQueue.Push(Timed(0, 1, 2));
                Material material = HitMaterial(drawn.Host);
                Assert.IsTrue(layer.ScaleWithZoom, "on unless chosen off");
                Assert.AreEqual(HitLayer.DefaultWorldSize, layer.WorldSize);
                Assert.IsTrue(layer.ScalesWithZoom);
                Assert.AreEqual(layer.WorldSize * 0.01f * drawn.Host.transform.lossyScale.x, material.GetFloat("_RVHitWorld"), 1e-6f, "7 cm: 0.07 m");
                Assert.AreEqual(layer.Size, material.GetFloat("_RVHitAsked"), 1e-6f, "the size the marks' own sizes are shares of");
                Assert.AreEqual(layer.LeastPixels, material.GetFloat("_RVHitLeast"), 1e-6f);
                Assert.AreEqual(layer.MostPixels, material.GetFloat("_RVHitMost"), 1e-6f);
                Assert.AreEqual(2f, layer.LeastPixels);
                Assert.AreEqual(24f, layer.MostPixels);
                Assert.AreEqual(HitLayer.FlareGrow, material.GetFloat("_RVHitFlareGrow"), 1e-6f);
                Assert.LessOrEqual(HitLayer.FlareGrow, 0.6f + 1e-6f, "flaring, 1.6 times its size at most");
                Assert.AreEqual(0f, material.GetFloat("_RVHitFlare"), "every hit shown whatever the clock: none flares");

                // the detector scaled down: its marks with it
                drawn.Host.transform.localScale = Vector3.one * 0.1f;
                layer.WorldSize = 12f;
                Assert.AreEqual(12f * 0.01f * drawn.Host.transform.lossyScale.x, material.GetFloat("_RVHitWorld"), 1e-7f, "12 cm of a detector drawn at a tenth");

                // the mesh's sizes keep their meaning: the size asked (a quiet mark's and a picked one's are shares of it)
                layer.Size = 10f;
                Assert.AreEqual(10f, material.GetFloat("_RVHitAsked"), 1e-6f);
                foreach ((Color Colour, float Size) hit in Hits(drawn.Host)) Assert.AreEqual(10f, Math.Abs(hit.Size), 1e-4f);

                // off: pixels whatever the zoom; and so with no world size
                layer.ScaleWithZoom = false;
                Assert.IsFalse(layer.ScalesWithZoom);
                Assert.AreEqual(0f, material.GetFloat("_RVHitWorld"), "off: none");
                layer.ScaleWithZoom = true;
                Assert.Greater(material.GetFloat("_RVHitWorld"), 0f);
                layer.WorldSize = 0f;
                Assert.IsFalse(layer.ScalesWithZoom);
                Assert.AreEqual(0f, material.GetFloat("_RVHitWorld"), "no world size: pixels whatever the zoom");

                // the most on screen never below the least
                layer.LeastPixels = 3f;
                layer.MostPixels = 2f;
                Assert.AreEqual(3f, material.GetFloat("_RVHitLeast"), 1e-6f);
                Assert.AreEqual(3f, material.GetFloat("_RVHitMost"), 1e-6f);
            }
        }

        [Test]
        public void TheMarksBoundsLeaveRoomForTheLargestMark()
        {
            using (var drawn = new Drawn())
            {
                HitLayer layer = drawn.Layer();
                EventQueue.Push(Timed(0)); // one hit: its marks' places a point
                Mesh mesh = HitMesh(drawn.Host);
                Assert.AreEqual(0.25f, mesh.bounds.extents.x, 1e-4f, "a quarter of a metre round it for a mark of 7 cm");
                layer.WorldSize = HitLayer.MostWorldSize;
                Assert.AreEqual(0.5f * HitLayer.MostWorldSize * 0.01f * HitLayer.PickedSize * (1f + HitLayer.FlareGrow), mesh.bounds.extents.x, 1e-4f,
                    "a 50 cm mark picked out at the height of its flare");
                layer.ScaleWithZoom = false;
                Assert.AreEqual(0.25f, mesh.bounds.extents.x, 1e-4f, "pixels whatever the zoom: as before");
            }
        }

        [Test]
        public void AStepOfTheReconstructionAndTheDetectorsNoiseAreQuietInBothLooks()
        {
            using (var drawn = new Drawn())
            {
                RecoQuality.NoiseIn = name => name == "NoisyHits";
                CollectionRoles.RoleOf = name => name == "TrackerStepHits" ? CollectionRole.Step : CollectionRole.Own;
                HitLayer layer = drawn.Layer();
                var b = new EventBuilder();
                int pion = b.Add(Pion());
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSim", Position = new Vec3(10, 0, 0), Energy = 1e-4, Particle = pion });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Position = new Vec3(10, 0, 0), Energy = 1e-4, Particle = -1 });
                int step = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerStepHits", Position = new Vec3(10, 0, 0), Energy = 1e-4, Particle = -1 });
                int noise = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "NoisyHits", Position = new Vec3(-60, 60, 0), Energy = 1e-4, Particle = -1 });
                Event e = b.Build();
                Assert.AreEqual(CollectionRole.Step, CollectionRoles.In(e)[e.Hits.Collection[step]]);
                Assert.AreEqual(Reconstructed.Noise, RecoQuality.Of(e).OfHit(noise));
                EventQueue.Push(e);
                Assert.AreEqual(3, layer.Hits, "the step off at first");
                EventCollections.Set(EventFilter.Current, "TrackerStepHits", true);
                layer.Rebuild();
                Assert.AreEqual(4, layer.Hits, "switched on");
                Assert.IsFalse(StageColours.LitIn(e).Any, "nothing highlighted: nothing grey");

                void Quiet(string said, float solid)
                {
                    (Color Colour, float Size)[] hits = Hits(drawn.Host);
                    foreach (int i in new[] { step, noise })
                    {
                        string which = said + (i == step ? ", the step" : ", the noise");
                        Assert.AreEqual(layer.Size * HitLayer.NoiseSize, hits[i].Size, 1e-4f, which + ": smaller");
                        Assert.AreEqual(solid * HitLayer.NoiseOpacity, hits[i].Colour.a, 1e-4f, which + ": fainter");
                    }
                    Assert.AreEqual(layer.Size, hits[0].Size, 1e-4f, said + ", the simulated hit: its full mark");
                    Assert.AreEqual(layer.Size, hits[1].Size, 1e-4f, said + ", the reconstructed hit: its full mark");
                    CollectionAssert.AreEquivalent(new[] { step, noise }, DrawnFirst(drawn.Host, 2), said + ": the quiet drawn first, under the others");
                }

                Quiet("the plain look", ParticleStyleTable.Current.Default.Colour.a);

                // the outreach look: the same rule for every hit (its noise was drawn full size and solid, 4,010 marks of a frame)
                var look = new OutreachLook();
                TrackLayer.StyleOverride = OutreachDisplay.Style(look);
                HitLayer.ColourOverride = look.HitColour;
                layer.Rebuild();
                Quiet("the outreach look", look.HitColour.a);

                // under a highlight they are grey and faint, as before, and as small
                StageColours.Highlight = Stage.Reconstruction;
                (Color Colour, float Size)[] under = Hits(drawn.Host);
                Assert.AreEqual(layer.Size * HitLayer.NoiseSize, under[step].Size, 1e-4f);
                Assert.That(Mathf.Abs(under[step].Colour.r - StageColours.Faint.r) < 0.01f && under[step].Colour.a <= StageColours.FaintOpacity + 1e-4f,
                    "the step under the reconstruction highlighted: grey and faint: " + under[step].Colour);
            }
        }
    }
}
