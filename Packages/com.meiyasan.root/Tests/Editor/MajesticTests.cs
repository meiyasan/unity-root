using System;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The outreach look's clean collision ("Majestic"): its filter stands in for the user's and gives
    /// it back, it draws a point where the collision happens (and no light), and it leaves out what
    /// is not the collision — background laid over it, showers, curling tracks.
    /// </summary>
    public sealed class MajesticTests
    {
        private static readonly Vec3 Point = new Vec3(0.5, -0.2, 3.0);

        private static Particle Make(Stage stage, ParticleStatus status, int pdg, double charge, Vec3 vertex, Vec3 momentum, double time = 0, int parent = -1) => new Particle
        {
            Stage = stage, Collection = stage == Stage.Generator ? "MCParticles" : "Geant4", Pdg = pdg, Charge = charge, Mass = 0.13957,
            Status = status, Vertex = vertex, Momentum = momentum, Time = time, Parent = parent,
        };

        // A collision at Point with its two beams, and what a time frame lays over it: a synchrotron
        // photon from far up the beamline, another collision 40 cm away; and its simulation: the
        // primaries again, a shower particle, a soft one that would curl up, hits of each and of noise.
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
            // the simulation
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
        public void ItsFilterKeepsThePrimariesAndLeavesOutShowersCurlingTracksAndNoise()
        {
            Event frame = Frame();
            EventFilter clean = OutreachDisplay.CleanCollision();
            Assert.IsFalse(clean.Reconstruction, "the event as it happened, not its reconstruction");
            Assert.IsTrue(clean.Generator && clean.Simulation);
            ParticleTable p = frame.Particles;
            int pion = -1, soft = -1, shower = -1;
            for (int i = 0; i < p.Count; i++)
            {
                if (p.Stage[i] != Stage.Simulation) continue;
                if (p.Status[i] == ParticleStatus.Secondary) shower = i;
                else if (p.Momentum[i].Magnitude < 0.5) soft = i;
                else if (pion < 0) pion = i;
            }
            Assert.IsTrue(clean.PassesParticle(frame, pion), "a primary leaving the point");
            Assert.IsFalse(clean.PassesParticle(frame, shower), "a shower's particle");
            Assert.IsFalse(clean.PassesParticle(frame, soft), "a primary too soft to leave the point: it curls up");
            HitTable h = frame.Hits;
            Assert.IsTrue(clean.PassesHit(frame, 0), "a hit of the primary");
            Assert.IsFalse(clean.PassesHit(frame, 1), "a hit of the shower");
            Assert.IsFalse(clean.PassesHit(frame, 2), "a hit of the curling one");
            Assert.IsFalse(clean.PassesHit(frame, 3), "noise long after the collision");
            for (int i = 0; i < p.Count; i++)
                if (Paths.IsBeam(frame, i)) Assert.IsTrue(clean.Passes(frame, new ItemRef(ItemKind.Particle, i), Stage.Generator), "the beams stay");
        }

        [Test]
        public void ItStandsInForTheUsersFilterAndGivesItBack()
        {
            EventFilter usersOwn = EventFilter.Own, standing = EventFilter.StandIn;
            var mine = new EventFilter { Selection = "pT > 0.5" };
            EventFilter.StandIn = null;
            EventFilter.Own = mine;
            var host = new GameObject("majestic test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var display = host.AddComponent<OutreachDisplay>();
                var look = new OutreachLook { On = true };
                Assert.IsTrue(look.Majestic, "on by default in the outreach look");
                display.Set(look);
                Assert.IsNotNull(EventFilter.StandIn, "the clean collision's filter stands in");
                Assert.AreSame(EventFilter.StandIn, EventFilter.Current);
                Assert.IsTrue(EventFilter.Current.PrimariesOnly);
                Assert.AreSame(mine, EventFilter.Own, "the user's own is kept");
                Assert.AreEqual("pT > 0.5", EventFilter.Own.Selection);
                Assert.Greater(TrackLayer.StyleOverride.Default.Width, look.TrackWidth, "its tracks wider");
                OutreachLayer layer = host.GetComponent<OutreachLayer>();
                Assert.IsTrue(layer.ShowVertex && layer.TowersOfEveryParticle);

                // changed in the stand-in (the Filter page edits what is in use): the user's own is untouched
                EventFilter.Current.Neutral = false;
                Assert.IsTrue(mine.Neutral);

                look.Majestic = false;
                display.Apply();
                Assert.IsNull(EventFilter.StandIn, "off: nothing stands in");
                Assert.AreSame(mine, EventFilter.Current, "the user's filter in use again, as it was");
                Assert.IsFalse(layer.ShowVertex);

                look.Majestic = true;
                display.Apply();
                Assert.IsNotNull(EventFilter.StandIn);
                look.On = false;
                display.Apply();
                Assert.IsNull(EventFilter.StandIn, "the look switched off takes it away too");
                Assert.AreSame(mine, EventFilter.Current);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                EventFilter.Own = usersOwn;
                EventFilter.StandIn = standing;
            }
        }

        [Test]
        public void ThePointIsDrawnWhereTheCollisionHappensAndIsNoLight()
        {
            using (new KeptSession())
            {
                var host = new GameObject("majestic point test") { hideFlags = HideFlags.HideAndDontSave };
                EventFilter standing = EventFilter.StandIn;
                try
                {
                    EventQueue.Push(InteractionPoint.Collision(Frame()));
                    var display = host.AddComponent<OutreachDisplay>();
                    display.Set(new OutreachLook { On = true });
                    Transform point = host.transform.Find("Vertex point (generated)");
                    Assert.IsNotNull(point, "a point is drawn");
                    Assert.IsTrue(point.gameObject.activeSelf);
                    Mesh mesh = point.GetComponent<MeshFilter>().sharedMesh;
                    Assert.Less((point.TransformPoint(mesh.vertices[0]) - host.transform.TransformPoint(DetectorFrame.Point(Point))).magnitude, 1e-4f, "at the interaction point");
                    Assert.AreEqual("RootView/VertexGlow", point.GetComponent<MeshRenderer>().sharedMaterial.shader.name);
                    Assert.AreEqual(0, host.GetComponentsInChildren<Light>(true).Length, "not a light: its bulb would cover the point in the Scene view");
                    Assert.IsTrue((point.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0, "kept out of the Hierarchy");

                    display.Look.Majestic = false;
                    display.Apply();
                    Assert.IsFalse(point.gameObject.activeSelf, "off: no point");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(host);
                    EventFilter.StandIn = standing;
                }
            }
        }
    }
}
