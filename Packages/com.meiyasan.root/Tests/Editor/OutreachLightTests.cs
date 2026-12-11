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
    /// The outreach look's light where the collision happens: a slider from none to the strongest, clearly seen by
    /// default, brighter and larger as it goes up; a glow drawn over the picture, not a lamp of the scene; at the
    /// interaction point unless something says where it stands (a collision picked). And the collision alone, as
    /// the interaction point is found from it.
    /// </summary>
    public sealed class OutreachLightTests
    {
        private static readonly Vec3 Point = new Vec3(0.5, -0.2, 3.0);

        private static Particle Make(Stage stage, ParticleStatus status, int pdg, double charge, Vec3 vertex, Vec3 momentum, double time = 0, int parent = -1) => new Particle
        {
            Stage = stage, Collection = stage == Stage.Generator ? "MCParticles" : "Geant4", Pdg = pdg, Charge = charge, Mass = 0.13957,
            Status = status, Vertex = vertex, Momentum = momentum, Time = time, Parent = parent,
        };

        // A collision at Point with its two beams, and what a time frame lays over it: a synchrotron photon from far up
        // the beamline, another collision 40 cm away; and its simulation: the primaries again, a shower particle, a soft
        // one that curls up, hits of each and of noise.
        private static Event Frame()
        {
            var b = new EventBuilder { Header = new EventHeader { Source = "frame.root", Entry = 3, Number = 3 } };
            b.Add(Make(Stage.Generator, ParticleStatus.Intermediate, 2212, 1, new Vec3(0, 0, -450), new Vec3(0, 0, 100)));
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 11, Charge = -1, Mass = 0.000511, Status = ParticleStatus.Intermediate, Vertex = new Vec3(0, 0, 450), Momentum = new Vec3(0, 0, -10), Endpoint = Point, HasEndpoint = true, Parent = -1 });
            Particle hadronBeam = Make(Stage.Generator, ParticleStatus.Intermediate, 2212, 1, new Vec3(0, 0, -450), new Vec3(0, 0, 100));
            hadronBeam.Endpoint = Point;
            hadronBeam.HasEndpoint = true;
            b.Add(hadronBeam);
            b.Add(Make(Stage.Generator, ParticleStatus.Primary, 211, 1, Point, new Vec3(1, 0, 0.5), 0, 6)); // its parent the photon, left out
            b.Add(Make(Stage.Generator, ParticleStatus.Primary, -211, -1, Point, new Vec3(0, 2, -1)));
            b.Add(Make(Stage.Generator, ParticleStatus.Primary, 211, 1, Point, new Vec3(0.03, 0.03, 0.2))); // soft: curls up
            b.Add(Make(Stage.Generator, ParticleStatus.Intermediate, 22, 0, new Vec3(0.1, 0, 900), new Vec3(0, 0, -0.00001))); // synchrotron photon
            b.Add(Make(Stage.Generator, ParticleStatus.Primary, 211, 1, Point + new Vec3(0, 0, 40), new Vec3(0, 1, 0), 300)); // another collision
            int pion = b.Add(Make(Stage.Simulation, ParticleStatus.Primary, 211, 1, Point, new Vec3(1, 0, 0.5)));
            b.Add(Make(Stage.Simulation, ParticleStatus.Primary, -211, -1, Point, new Vec3(0, 2, -1)));
            int soft = b.Add(Make(Stage.Simulation, ParticleStatus.Primary, 211, 1, Point, new Vec3(0.03, 0.03, 0.2)));
            int shower = b.Add(Make(Stage.Simulation, ParticleStatus.Secondary, 11, -1, new Vec3(80, 0, 40), new Vec3(0.05, 0, 0), 3, pion));
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Tracker", Position = new Vec3(40, 0, 20), Energy = 1e-4, Time = 1.5, Particle = pion });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Tracker", Position = new Vec3(80, 1, 40), Energy = 1e-4, Time = 3.2, Particle = shower });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Tracker", Position = new Vec3(5, 5, 20), Energy = 1e-4, Time = 1, Particle = soft });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "Tracker", Position = new Vec3(30, 30, 0), Energy = 1e-4, Time = 400, Particle = -1 }); // noise, long after
            return b.Build();
        }

        [Test]
        public void TheCollisionAloneIsItsPrimariesAndItsBeamsTurnedAboutTheBeam()
        {
            Event frame = Frame();
            Event alone = InteractionPoint.Collision(frame);
            ParticleTable p = alone.Particles;
            Assert.AreEqual(5, p.Count, "two beams ending at the point and its three primaries; not the photon, the other collision, the first proton (it ends nowhere) or the simulation");
            int beams = 0, primaries = 0;
            for (int i = 0; i < p.Count; i++)
            {
                Assert.AreEqual(Stage.Generator, p.Stage[i]);
                if (p.Status[i] == ParticleStatus.Primary)
                {
                    primaries++;
                    Assert.Less((p.Vertex[i] - Point).Magnitude, 1e-9, "from the point");
                    Assert.AreEqual(-1, p.Parent[i], "a parent left out is none");
                }
                else beams++;
            }
            Assert.AreEqual(2, beams);
            Assert.AreEqual(3, primaries);
            Assert.AreEqual(3, alone.Header.Entry, "the entry it came from is kept");

            // turned a quarter about the beam: (1, 0, 0.5) becomes (0, 1, 0.5); the beams stay as they were
            Event turned = InteractionPoint.Collision(frame, Math.PI / 2);
            Vec3 first = default;
            for (int i = 0; i < turned.Particles.Count; i++)
                if (turned.Particles.Status[i] == ParticleStatus.Primary) { first = turned.Particles.Momentum[i]; break; }
            Assert.AreEqual(0, first.X, 1e-12);
            Assert.AreEqual(1, first.Y, 1e-12);
            Assert.AreEqual(0.5, first.Z, 1e-12);
            for (int i = 0; i < turned.Particles.Count; i++)
                if (turned.Particles.Status[i] != ParticleStatus.Primary) Assert.AreEqual(0, turned.Particles.Momentum[i].X, 1e-12, "a beam is not turned");
            Assert.IsTrue(InteractionPoint.Collision(Event.Empty).IsEmpty);
        }

        [Test]
        public void TheLightIsASliderFromNoneToTheStrongestClearlySeenByDefault()
        {
            var look = new OutreachLook();
            Assert.AreEqual(OutreachLayer.DefaultLight, look.Light, "the look's light at its default");
            Assert.That(OutreachLayer.DefaultLight, Is.GreaterThan(0.4f).And.LessThan(0.8f), "clearly seen, with room above it");
            Assert.IsNull(typeof(OutreachLook).GetField("Majestic"), "the switch of old is gone: a light, set with a slider");
            var range = (UnityEngine.RangeAttribute)Attribute.GetCustomAttribute(typeof(OutreachLook).GetField("Light"), typeof(UnityEngine.RangeAttribute));
            Assert.IsNotNull(range, "a slider in the Inspector");
            Assert.AreEqual((0f, 1f), (range.min, range.max), "0 none, 1 the strongest");

            // larger as it goes up, much larger at the strongest
            Assert.AreEqual(OutreachLayer.LeastLightPixels, OutreachLayer.LightPixels(0f), 1e-4f);
            Assert.AreEqual(OutreachLayer.MostLightPixels, OutreachLayer.LightPixels(1f), 1e-4f);
            float before = 0f;
            for (int k = 0; k <= 10; k++)
            {
                float pixels = OutreachLayer.LightPixels(k / 10f);
                Assert.Greater(pixels, before, "larger with the slider");
                before = pixels;
            }
            Assert.Greater(OutreachLayer.LightPixels(OutreachLayer.DefaultLight), 2f * OutreachLayer.LeastLightPixels, "the default clearly larger than the faintest");
            Assert.Greater(OutreachLayer.LightPixels(1f), 1.4f * OutreachLayer.LightPixels(OutreachLayer.DefaultLight), "the strongest larger again");
            Assert.AreEqual(OutreachLayer.MostLightPixels, OutreachLayer.LightPixels(3f), 1e-4f, "kept between none and the strongest");
        }

        [Test]
        public void ALookKeptWithTheSwitchOfOldTakesTheLightsDefault()
        {
            // a look the user kept before (UserSettings/RootView-Outreach.json), or a scene's saved with the switch
            var look = new OutreachLook { Light = 0.2f };
            JsonUtility.FromJsonOverwrite("{\"On\":true,\"Majestic\":true,\"Towers\":false}", look);
            Assert.IsTrue(look.On);
            Assert.IsFalse(look.Towers, "what it knows is read");
            Assert.AreEqual(0.2f, look.Light, "the old switch is left out: it changes nothing");
            var fresh = new OutreachLook();
            JsonUtility.FromJsonOverwrite("{\"Majestic\":false}", fresh);
            Assert.AreEqual(OutreachLayer.DefaultLight, fresh.Light, "a look without a light takes the default");
            StringAssert.DoesNotContain("Majestic", JsonUtility.ToJson(new OutreachLook()), "nor written again");
        }

        [Test]
        public void TheLightStandsWhereTheCollisionHappensAndIsNoLamp()
        {
            using (new KeptSession())
            {
                var host = new GameObject("RootView test light") { hideFlags = HideFlags.HideAndDontSave };
                try
                {
                    EventQueue.Push(InteractionPoint.Collision(Frame()));
                    var display = host.AddComponent<OutreachDisplay>();
                    display.Set(new OutreachLook { On = true });
                    Transform point = host.transform.Find("Vertex point (generated)");
                    Assert.IsNotNull(point, "a light is drawn");
                    Assert.IsTrue(point.gameObject.activeSelf);
                    OutreachLayer layer = host.GetComponent<OutreachLayer>();
                    Assert.IsTrue(layer.LightShown);
                    Assert.AreEqual(OutreachLayer.DefaultLight, layer.Light, 1e-6f, "the look's strength, its default");
                    Mesh mesh = point.GetComponent<MeshFilter>().sharedMesh;
                    Assert.Less((point.TransformPoint(mesh.vertices[0]) - host.transform.TransformPoint(DetectorFrame.Point(Point))).magnitude, 1e-4f, "at the interaction point");
                    Material material = point.GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.AreEqual("RootView/VertexGlow", material.shader.name);
                    Assert.AreEqual(OutreachLayer.DefaultLight, material.GetFloat("_RVGlowLight"), 1e-6f, "the shader told its strength: a steady glow of it after the flash");
                    Assert.AreEqual(0, host.GetComponentsInChildren<Light>(true).Length, "not a lamp: its bulb would cover the point in the Scene view");
                    Assert.IsTrue((point.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0, "kept out of the Hierarchy");
                    float Pixels()
                    {
                        var when = new List<Vector2>();
                        point.GetComponent<MeshFilter>().sharedMesh.GetUVs(1, when);
                        return when[0].y;
                    }
                    Assert.AreEqual(OutreachLayer.LightPixels(OutreachLayer.DefaultLight), Pixels(), 1e-3f);

                    // the slider: brighter and larger, the rest of the picture as it was; at none, no light
                    int towers = layer.Towers;
                    display.SetLight(1f);
                    Assert.AreEqual(1f, display.Look.Light);
                    Assert.AreEqual(1f, material.GetFloat("_RVGlowLight"), 1e-6f);
                    Assert.AreEqual(OutreachLayer.MostLightPixels, Pixels(), 1e-3f);
                    Assert.AreEqual(towers, layer.Towers);
                    display.SetLight(0f);
                    Assert.IsFalse(point.gameObject.activeSelf, "none: no light");
                    Assert.IsFalse(layer.LightShown);
                    display.SetLight(0.5f);
                    Assert.IsTrue(point.gameObject.activeSelf);

                    // kept when the whole look is applied again
                    display.Apply();
                    Assert.AreEqual(0.5f, layer.Light, 1e-6f);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
        }

        [Test]
        public void TheLightCanBeToldWhereAndWhenToStand()
        {
            using (new KeptSession())
            {
                var host = new GameObject("RootView test light placed") { hideFlags = HideFlags.HideAndDontSave };
                try
                {
                    Event collision = InteractionPoint.Collision(Frame());
                    EventQueue.Push(collision);
                    var display = host.AddComponent<OutreachDisplay>();
                    display.Set(new OutreachLook { On = true });
                    OutreachLayer layer = host.GetComponent<OutreachLayer>();
                    Transform point = host.transform.Find("Vertex point (generated)");
                    Vector3 At() => point.TransformPoint(point.GetComponent<MeshFilter>().sharedMesh.vertices[0]);
                    float When()
                    {
                        var when = new List<Vector2>();
                        point.GetComponent<MeshFilter>().sharedMesh.GetUVs(1, when);
                        return when[0].x;
                    }
                    Assert.IsTrue(OutreachLayer.DefaultLightPlace(collision, out OutreachLayer.LightPlace found));
                    Assert.Less((found.Point - Point).Magnitude, 1e-9, "by default at the interaction point");
                    Assert.AreEqual(EventFilter.ImpactTime(collision), found.Time, 1e-9, "when the collision happens");

                    // a collision picked among several of a frame, say: there, then
                    var picked = new Vec3(10, 20, 30);
                    OutreachLayer.LightAt = e => ReferenceEquals(e, collision) ? new OutreachLayer.LightPlace(picked, 42) : (OutreachLayer.LightPlace?)null;
                    OutreachLayer.RebuildLights();
                    Assert.Less((At() - host.transform.TransformPoint(DetectorFrame.Point(picked))).magnitude, 1e-4f, "where it is told");
                    Assert.AreEqual(42f, When(), 1e-4f, "lit when it is told");
                    Assert.AreEqual(42.0, layer.LightShownAt.Time, 1e-9);
                    Assert.IsTrue(OutreachLayer.LightPlaceOf(collision, out OutreachLayer.LightPlace told));
                    Assert.AreEqual(42.0, told.Time, 1e-9);

                    // nothing said for an event: the interaction point again
                    OutreachLayer.LightAt = e => null;
                    OutreachLayer.RebuildLights();
                    Assert.Less((At() - host.transform.TransformPoint(DetectorFrame.Point(Point))).magnitude, 1e-4f);
                    Assert.AreEqual((float)found.Time, When(), 1e-4f);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
        }
    }
}
