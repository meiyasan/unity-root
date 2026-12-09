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
    /// The plain look — an event as the windows draw it, the outreach look off: its colours are the ones
    /// its legend shows. The style's, the stages' and the palette's numbers are decoded by the shaders (the
    /// outreach look's are used as they are); what was simulated is one blue where the reconstruction is
    /// held against it; the detector's noise is out of the way of what is judged; the ground truth's
    /// collisions colour the hits only where there are several; a colour chosen for the hits is theirs. And
    /// the outreach look's one picture at a time is kept in a copy of the user's filter, never in it.
    /// </summary>
    public sealed class PlainLookTests
    {
        // The session, and everything else the colours are decided by, as a test wants them: the stages told
        // apart, every colour of the legend drawn, no verdict, no ground truth, no noise named, nothing picked.
        // Disposed: all as it was found, and the test's objects gone.
        private sealed class Plain : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly bool stages = StageColours.On, missed = StageColours.ShowMissed;
            private readonly bool[] shown = new bool[6], shownSegmented = new bool[4];
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            private readonly Func<string, bool> noise = RecoQuality.NoiseIn;
            private readonly int picked = EventSelection.Particle;
            private readonly List<GameObject> hosts = new List<GameObject>();

            public Plain()
            {
                for (int q = 0; q < shown.Length; q++) shown[q] = StageColours.Shows((Reconstructed)q);
                for (int j = 0; j < shownSegmented.Length; j++) shownSegmented[j] = StageColours.Shows((Segmented)j);
                StageColours.On = true;
                StageColours.ShowAll();
                Verdict.Layout = null;
                Truth.Code = null;
                RecoQuality.NoiseIn = null;
                EventSelection.Particle = -1;
            }

            public GameObject Host(string name)
            {
                var host = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
                hosts.Add(host);
                return host;
            }

            public void Dispose()
            {
                foreach (GameObject host in hosts)
                    if (host != null) UnityEngine.Object.DestroyImmediate(host);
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

        private static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        private static Mesh HitMesh(GameObject host)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == "Hits") return f.sharedMesh;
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

        // The colour and the line style of each line drawn, by the time its first point carries.
        private static Dictionary<int, (Color Colour, float Style)> Lines(GameObject host)
        {
            Mesh mesh = host.transform.Find("Tracks (generated)").GetComponent<MeshFilter>().sharedMesh;
            var when = new List<Vector2>();
            var style = new List<Vector2>();
            mesh.GetUVs(1, when);
            mesh.GetUVs(2, style);
            Color[] colours = mesh.colors;
            var lines = new Dictionary<int, (Color, float)>();
            for (int i = 0; i < colours.Length; i++) lines[(int)(when[i].x / 10f)] = (colours[i], style[i].x);
            return lines;
        }

        private static float Decoded(GameObject host, string material)
        {
            foreach (MeshRenderer r in host.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null && r.sharedMaterial.name == material) return r.sharedMaterial.GetFloat("_RVDecodeSRGB");
            Assert.Fail("nothing is drawn with a material named " + material);
            return -1f;
        }

        private static Particle Pion(Stage stage, double charge) => new Particle
        {
            Stage = stage, Collection = stage == Stage.Generator ? "MCParticles" : "Geant4", Pdg = charge > 0 ? 211 : -211, Charge = charge, Mass = 0.13957,
            Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1,
        };

        // What was generated (a pion), what the simulation made of it — a positive pion (particle 1) and a
        // negative one (particle 2), each a path (times 10 and 20) and three hits (hits 0-2 and 3-5) — and,
        // if asked for, a reconstruction held against it: a hit where the positive pion's first is (hit 6,
        // good), a hit where nothing is (hit 7, wrong), and a track (time 30) linked to the positive pion.
        // The negative pion left three hits and has no track: missed.
        private static Event Simulated(bool reconstructed)
        {
            var b = new EventBuilder();
            b.Add(Pion(Stage.Generator, 1));
            b.Add(Pion(Stage.Simulation, 1));
            b.Add(Pion(Stage.Simulation, -1));
            for (int p = 1; p <= 2; p++)
                for (int k = 0; k < 2; k++)
                    b.Add(new TrackPoint { Stage = Stage.Simulation, Collection = "Geant4", Position = new Vec3(50 * k, 100 * p, 0), Time = 10 * p + k, PathLength = 50 * k, Owner = new ItemRef(ItemKind.Particle, p) });
            for (int p = 1; p <= 2; p++)
                for (int k = 0; k < 3; k++)
                    b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSim", Id = 3 * (p - 1) + k, Position = new Vec3(10 * (k + 1), 100 * p, 0), Energy = 1e-4, Time = k, Particle = p });
            if (!reconstructed) return b.Build();
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Id = 0, Position = new Vec3(10, 100, 0), Energy = 2e-4, Time = 0, Particle = -1 });
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Id = 1, Position = new Vec3(-50, -50, -50), Energy = 4e-4, Time = 0, Particle = -1 });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", QOverP = 1, FirstPoint = -1 });
            for (int k = 0; k < 2; k++)
                b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Tracks", Position = new Vec3(50 * k, 300, 0), Time = 30 + k, PathLength = 50 * k, Owner = new ItemRef(ItemKind.Track, 0) });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, 0), To = new ItemRef(ItemKind.Particle, 1), Weight = 1 });
            return b.Build();
        }

        [Test]
        public void ThePlainLooksColoursAreDecodedByTheShadersAndTheOutreachLooksAreUsedAsTheyAre()
        {
            foreach (string name in new[] { "RootView/Hit", "RootView/Track", "RootView/MagnetField", "RootView/PlotBox" })
            {
                Shader shader = Resources.Load<Shader>(name);
                Assert.IsNotNull(shader, name);
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(shader), name + " compiles");
            }
            using (var plain = new Plain())
            {
                GameObject host = plain.Host("RootView test plain colours");
                host.AddComponent<TrackLayer>();
                host.AddComponent<HitLayer>().AllHits = true;
                ParticleStyleTable.Current.StepMarkers = true;
                Event e = Simulated(false);
                EventQueue.Push(e);

                // the style's own numbers are in the mesh, as its chips show them: it is the shader that decodes them
                Color positive = ParticleStyleTable.Current.Resolve(e, 1).Colour;
                Assert.AreEqual(positive, Hits(host)[0].Colour);
                Assert.AreEqual(positive, Lines(host)[1].Colour);
                Assert.AreEqual(1f, Decoded(host, "Hits"), "the plain look: sRGB numbers, decoded");
                Assert.AreEqual(1f, Decoded(host, "Tracks"));
                Assert.AreEqual(1f, Decoded(host, "Step markers"));

                // the outreach look's picture is drawn with its numbers as they are
                TrackLayer.StyleOverride = OutreachDisplay.Style(new OutreachLook());
                ParticleStyleTable.NotifyChanged();
                Assert.AreEqual(0f, Decoded(host, "Hits"), "the outreach look: as they are");
                Assert.AreEqual(0f, Decoded(host, "Tracks"));
                Assert.AreEqual(0f, Decoded(host, "Step markers"));

                TrackLayer.StyleOverride = null;
                ParticleStyleTable.NotifyChanged();
                Assert.AreEqual(1f, Decoded(host, "Hits"), "and decoded again when the look goes");
                Assert.AreEqual(1f, Decoded(host, "Tracks"));
            }
        }

        [Test]
        public void WhereTheReconstructionIsHeldAgainstItTheSimulationIsItsOneBlue()
        {
            using (var plain = new Plain())
            {
                GameObject host = plain.Host("RootView test key simulation");
                host.AddComponent<TrackLayer>();
                host.AddComponent<HitLayer>().AllHits = true;
                Event e = Simulated(true);
                RecoQuality q = RecoQuality.Of(e);
                Assert.IsTrue(q.Compared && q.HitsCompared && q.TracksLinked);
                Assert.IsTrue(q.ParticleMissed(2), "the negative pion left hits and has no track");
                Assert.IsTrue(StageColours.KeySimulation(q));
                EventQueue.Push(e);

                (Color Colour, float Size)[] hits = Hits(host);
                Assert.AreEqual(8, hits.Length);
                float alpha = ParticleStyleTable.Current.Resolve(e, 1).Colour.a;
                for (int i = 0; i < 6; i++)
                {
                    Assert.That(Same(hits[i].Colour, StageColours.Simulated), "simulated hit " + i + " in the simulation's blue, whatever its particle's charge: " + hits[i].Colour);
                    Assert.AreEqual(alpha, hits[i].Colour.a, 1e-6f, "as solid as its style has it");
                }
                Assert.Greater(hits[0].Size, 0f, "a reconstructed hit stands for it: a full mark");
                Assert.Less(hits[1].Size, 0f, "missed: a ring, in the same blue");
                Assert.That(Same(hits[6].Colour, StageColours.Good));
                Assert.That(Same(hits[7].Colour, StageColours.Wrong));

                Dictionary<int, (Color Colour, float Style)> lines = Lines(host);
                Assert.That(Same(lines[1].Colour, StageColours.Simulated), "the positive pion's path");
                Assert.AreEqual(1f, lines[1].Style, "found: solid");
                Assert.That(Same(lines[2].Colour, StageColours.Simulated), "the negative pion's path, not the style's red: " + lines[2].Colour);
                Assert.AreEqual((float)StageColours.MissedKeyLineStyle, lines[2].Style, "missed: dotted (dashed is a neutral's)");
                Assert.That(Same(lines[3].Colour, StageColours.Good), "the track linked to one particle");

                // a style that colours by a quantity keeps its palette
                ParticleStyleTable.Current.ColourBy = "p";
                ParticleStyleTable.NotifyChanged();
                Assert.IsFalse(Same(Hits(host)[0].Colour, StageColours.Simulated), "by momentum: the palette's");
                Assert.IsFalse(Same(Lines(host)[1].Colour, StageColours.Simulated));
                Assert.AreEqual((float)StageColours.MissedLineStyle, Lines(host)[2].Style, "and what was missed dashed, as ever");
                ParticleStyleTable.Current.ColourBy = "";
                ParticleStyleTable.NotifyChanged();

                // the stages not told apart: the style's colours
                StageColours.On = false;
                Color positive = ParticleStyleTable.Current.Resolve(e, 1).Colour, negative = ParticleStyleTable.Current.Resolve(e, 2).Colour;
                Assert.IsFalse(Same(positive, negative));
                Assert.That(Same(Hits(host)[0].Colour, positive));
                Assert.That(Same(Hits(host)[3].Colour, negative));
                Assert.That(Same(Lines(host)[2].Colour, negative));
                StageColours.On = true;
                Assert.That(Same(Hits(host)[3].Colour, StageColours.Simulated));

                // the outreach look's picture is as it was: its own colours, what was missed dashed
                ParticleStyleTable look = OutreachDisplay.Style(new OutreachLook());
                TrackLayer.StyleOverride = look;
                ParticleStyleTable.NotifyChanged();
                Assert.IsFalse(StageColours.KeySimulation(RecoQuality.Of(e)));
                Assert.That(Same(Hits(host)[0].Colour, look.Default.Colour), "the look's: " + Hits(host)[0].Colour);
                Assert.That(Same(Lines(host)[1].Colour, look.Default.Colour));
                Assert.AreEqual((float)StageColours.MissedLineStyle, Lines(host)[2].Style);
                TrackLayer.StyleOverride = null;
                ParticleStyleTable.NotifyChanged();

                // an event with nothing to hold against: the style's colours
                Event alone = Simulated(false);
                Assert.IsFalse(StageColours.KeySimulation(RecoQuality.Of(alone)));
                EventQueue.Push(alone);
                Assert.That(Same(Hits(host)[0].Colour, positive));
                Assert.That(Same(Hits(host)[3].Colour, negative));
                Assert.That(Same(Lines(host)[1].Colour, positive));
                Assert.That(Same(Lines(host)[2].Colour, negative));
            }
        }

        [Test]
        public void TheDetectorsNoiseIsDrawnSmallerFainterAndUnderWhatIsJudged()
        {
            using (var plain = new Plain())
            {
                RecoQuality.NoiseIn = name => name == "NoisyHits";
                GameObject host = plain.Host("RootView test noise");
                var layer = host.AddComponent<HitLayer>();
                layer.AllHits = true;
                var b = new EventBuilder();
                b.Add(Pion(Stage.Generator, 1));
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSim", Position = new Vec3(10, 0, 0), Particle = 0 });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Position = new Vec3(10, 0, 0), Particle = -1 });
                int noise = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "NoisyHits", Position = new Vec3(-60, 60, 0), Particle = -1 }); // the last of the event
                Event e = b.Build();
                Assert.AreEqual(Reconstructed.Noise, RecoQuality.Of(e).OfHit(noise));
                EventQueue.Push(e);

                (Color Colour, float Size)[] hits = Hits(host);
                Assert.AreEqual(3, hits.Length);
                float solid = ParticleStyleTable.Current.Default.Colour.a;
                Assert.That(Same(hits[2].Colour, StageColours.Noise));
                Assert.AreEqual(layer.Size * HitLayer.NoiseSize, hits[2].Size, 1e-4f, "smaller");
                Assert.AreEqual(solid * HitLayer.NoiseOpacity, hits[2].Colour.a, 1e-4f, "fainter");
                Assert.AreEqual(layer.Size, hits[0].Size, 1e-4f);
                Assert.AreEqual(layer.Size, hits[1].Size, 1e-4f, "what is judged: its full mark");
                Assert.That(Same(hits[1].Colour, StageColours.Good));
                int[] order = HitMesh(host).triangles;
                Assert.AreEqual(18, order.Length);
                Assert.GreaterOrEqual(order[0], 8, "the noise's mark is drawn first: under the others");
                Assert.Less(order[17], 8);

                // the outreach look draws its picture as it did
                TrackLayer.StyleOverride = OutreachDisplay.Style(new OutreachLook());
                ParticleStyleTable.NotifyChanged();
                hits = Hits(host);
                Assert.AreEqual(layer.Size, hits[2].Size, 1e-4f);
                Assert.AreEqual(TrackLayer.StyleOverride.Default.Colour.a, hits[2].Colour.a, 1e-4f);
                Assert.AreEqual(0, HitMesh(host).triangles[0], "in the event's order");
            }
        }

        // code + 100 × class + 10 000 × collision; background in bands of 10 within class 0
        private static GeneratorStatusCode Scheme() => new GeneratorStatusCode
        {
            ClassStep = 100, SlotStep = 10000, BandStep = 10, LargestCode = 9,
            ClassNames = new[] { "background", "alpha", "beta", "gamma" }, BandNames = new[] { "band one", "band two" },
        };

        // For each status a particle of the generator, what the simulation made of it, and a hit of that.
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
        public void TheGroundTruthsCollisionsColourTheHitsOnlyWhereThereAreSeveral()
        {
            using (var plain = new Plain())
            {
                Truth.Code = Scheme();
                GameObject host = plain.Host("RootView test truth collisions");
                host.AddComponent<HitLayer>().AllHits = true;

                // one collision: its colour over every hit would say nothing — the style's stay
                Event one = Frame(10101);
                Assert.AreEqual(1, Truth.Of(one).Processes.Count);
                Assert.AreEqual(1, Truth.Of(one).SlotOfHit(one, 0));
                EventQueue.Push(one);
                Color electron = ParticleStyleTable.Current.Resolve(one, 1).Colour;
                Assert.That(Same(Hits(host)[0].Colour, electron), "one collision: the style's colour, not the collision's: " + Hits(host)[0].Colour);

                // several, and background: each collision its colour, the background its sand
                Event several = Frame(10101, 20301, 11);
                Assert.AreEqual(2, Truth.Of(several).Processes.Count);
                EventQueue.Push(several);
                (Color Colour, float Size)[] hits = Hits(host);
                Assert.AreEqual(HitLayer.SlotColour(1), hits[0].Colour);
                Assert.AreEqual(HitLayer.SlotColour(2), hits[1].Colour);
                Assert.That(Same(hits[2].Colour, StageColours.Background), "of no collision: the background's own colour, not the grey of what a segmentation rejected: " + hits[2].Colour);

                // the stages not told apart: the collisions still, and what is of none in its style's colour
                StageColours.On = false;
                hits = Hits(host);
                Assert.AreEqual(HitLayer.SlotColour(1), hits[0].Colour);
                Assert.That(Same(hits[2].Colour, electron));
                StageColours.On = true;

                // the outreach look's picture is as it was: the collision's colour, one or several
                TrackLayer.StyleOverride = OutreachDisplay.Style(new OutreachLook());
                EventQueue.Push(one);
                Assert.AreEqual(HitLayer.SlotColour(1), Hits(host)[0].Colour);
                EventQueue.Push(several);
                Assert.AreEqual(HitLayer.SlotColour(0), Hits(host)[2].Colour);
            }
        }

        [Test]
        public void AColourChosenForTheHitsIsTheirsWhateverTheirStage()
        {
            using (var plain = new Plain())
            {
                GameObject host = plain.Host("RootView test hit colours");
                var layer = host.AddComponent<HitLayer>();
                layer.AllHits = true;
                Event e = Simulated(true);
                EventQueue.Push(e);
                Assert.That(Same(Hits(host)[6].Colour, StageColours.Good), "by particle: the stages' colours");
                Assert.That(Same(Hits(host)[0].Colour, StageColours.Simulated));

                layer.ColourBy = HitColour.Energy;
                (Color Colour, float Size)[] hits = Hits(host);
                Assert.AreEqual(4e-4, layer.EnergyHigh, 1e-12, "the largest energy drawn: the top of the colour bar");
                Assert.AreEqual(RootPalette.Sample(0.25f), hits[0].Colour, "simulated, 1e-4 of 4e-4");
                Assert.AreEqual(RootPalette.Sample(0.5f), hits[6].Colour, "reconstructed well: its energy's colour all the same");
                Assert.AreEqual(RootPalette.Sample(1f), hits[7].Colour);
                Assert.Less(hits[1].Size, 0f, "what was missed is still a ring");
                // the legend's switches still leave hits out
                StageColours.Show(Reconstructed.Wrong, false);
                Assert.AreEqual(7, layer.Hits);
                StageColours.Show(Reconstructed.Wrong, true);
                Assert.AreEqual(8, layer.Hits);

                layer.ColourBy = HitColour.Collection;
                hits = Hits(host);
                Assert.AreEqual(HitLayer.CollectionColour(e.Hits.Collection[0], e.Collections.Count), hits[0].Colour);
                Assert.AreEqual(HitLayer.CollectionColour(e.Hits.Collection[6], e.Collections.Count), hits[6].Colour);
                Assert.AreEqual(hits[6].Colour, hits[7].Colour, "one colour a collection");
                Assert.AreNotEqual(hits[0].Colour, hits[6].Colour);

                // under the outreach look the picture is the look's, as it was: the stages' colours over the hits' own
                layer.ColourBy = HitColour.Energy;
                TrackLayer.StyleOverride = OutreachDisplay.Style(new OutreachLook());
                ParticleStyleTable.NotifyChanged();
                Assert.That(Same(Hits(host)[6].Colour, StageColours.Good));
            }
        }

        [Test]
        public void TheLooksOnePictureAtATimeIsKeptInACopyOfTheUsersFilter()
        {
            using (var plain = new Plain())
            {
                Event e = Simulated(true);
                var mine = new EventFilter { Selection = "pT > 0.5" };
                EventFilter.Own = mine;
                Assert.AreEqual(3, mine.StagesShown);
                GameObject host = plain.Host("RootView test one picture");
                var display = host.AddComponent<OutreachDisplay>();
                display.Set(new OutreachLook { On = true, Majestic = false });
                Assert.IsNull(EventFilter.StandIn, "not the clean collision: the user's filter is in use");

                Assert.IsTrue(OutreachDisplay.KeepOneStage(e));
                Assert.IsNotNull(EventFilter.StandIn, "a copy stands in");
                Assert.AreNotSame(mine, EventFilter.Current);
                Assert.AreEqual("pT > 0.5", EventFilter.Current.Selection, "the user's filter, but for the stages");
                Assert.AreEqual(1, EventFilter.Current.StagesShown);
                Assert.IsTrue(EventFilter.Current.Reconstruction, "the event holds a reconstruction: that is the picture");
                Assert.AreEqual(3, mine.StagesShown, "the user's own is not narrowed");
                Assert.IsFalse(OutreachDisplay.KeepOneStage(e), "one picture already");
                display.Apply();
                Assert.AreEqual(1, EventFilter.Current.StagesShown, "it stays while the look is on");

                // the clean collision takes its place, and goes with it
                display.Look.Majestic = true;
                display.Apply();
                Assert.IsTrue(EventFilter.Current.PrimariesOnly, "the clean collision's filter");
                display.Look.Majestic = false;
                display.Apply();
                Assert.IsNull(EventFilter.StandIn);
                Assert.AreSame(mine, EventFilter.Current);
                Assert.AreEqual(3, mine.StagesShown);

                // the look switched off: the user's filter as it was, three stages and all
                Assert.IsTrue(OutreachDisplay.KeepOneStage(e));
                Assert.AreEqual(1, EventFilter.Current.StagesShown);
                display.Look.On = false;
                display.Apply();
                Assert.IsNull(EventFilter.StandIn, "nothing stands in without the look");
                Assert.AreSame(mine, EventFilter.Current);
                Assert.AreEqual(3, EventFilter.Current.StagesShown);

                // generator and simulation together are one picture: nothing to stand in for
                mine.Reconstruction = false;
                Assert.IsFalse(OutreachDisplay.KeepOneStage(e));
                Assert.IsNull(EventFilter.StandIn);
            }
        }

        [Test]
        public void ALegendsMarkHoldsTheColoursAStyleDrawsAStageIn()
        {
            ParticleStyleTable byCharge = ParticleStyleTable.ByCharge();
            Color[] bands = StageColours.BandsOf(byCharge, Stage.Simulation);
            Assert.AreEqual(3, bands.Length, "positive, negative, neutral");
            for (int i = 0; i < 3; i++)
            {
                Color rule = byCharge.Rules[i].Colour;
                Assert.AreEqual(new Color(rule.r, rule.g, rule.b, 1f), bands[i]);
            }

            // a rule of one stage is of that stage's mark alone
            var staged = new ParticleStyleTable
            {
                Rules = new List<StyleRule>
                {
                    new StyleRule { Name = "generator", OneStage = true, Stage = Stage.Generator, Colour = Color.white },
                    new StyleRule { Name = "hidden", Colour = Color.magenta, Visible = false },
                    new StyleRule { Name = "charged", Colour = Color.yellow },
                    new StyleRule { Name = "the same again", Colour = Color.yellow },
                },
            };
            CollectionAssert.AreEqual(new[] { Color.yellow }, StageColours.BandsOf(staged, Stage.Simulation), "not the generator's rule, not a hidden one, each colour once");
            CollectionAssert.AreEqual(new[] { Color.white, Color.yellow }, StageColours.BandsOf(staged, Stage.Generator));

            // four at most
            var many = new ParticleStyleTable { Rules = new List<StyleRule>() };
            for (int i = 0; i < 7; i++) many.Rules.Add(new StyleRule { Name = "rule " + i, Colour = new Color(0.1f * i, 0f, 0f) });
            Assert.AreEqual(4, StageColours.BandsOf(many, Stage.Simulation).Length);
            Assert.AreEqual(2, StageColours.BandsOf(many, Stage.Simulation, 2).Length);

            // no rule: the colour of everything else
            var bare = new ParticleStyleTable { Rules = new List<StyleRule>(), Default = new StyleRule { Colour = new Color(0.2f, 0.4f, 0.6f, 0.5f) } };
            CollectionAssert.AreEqual(new[] { new Color(0.2f, 0.4f, 0.6f, 1f) }, StageColours.BandsOf(bare, Stage.Simulation));

            // by a quantity: the palette's low end, middle and high end
            byCharge.ColourBy = "pT";
            CollectionAssert.AreEqual(new[] { RootPalette.Sample(0f), RootPalette.Sample(0.5f), RootPalette.Sample(1f) }, StageColours.BandsOf(byCharge, Stage.Simulation));
            Assert.AreEqual(0, StageColours.BandsOf(null, Stage.Simulation).Length);
        }

        [Test]
        public void ByParticleDrawsNoParticleInTheWhiteOfWhatWasGenerated()
        {
            ParticleStyleTable byParticle = ParticleStyleTable.ByParticle();
            var all = new List<StyleRule>(byParticle.Rules) { byParticle.Default };
            foreach (StyleRule rule in all)
            {
                if (rule == null || !rule.Visible) continue;
                Color c = rule.Colour, white = StageColours.Generated;
                float apart = Mathf.Max(Mathf.Abs(c.r - white.r), Mathf.Max(Mathf.Abs(c.g - white.g), Mathf.Abs(c.b - white.b)));
                Assert.Greater(apart, 0.2f, rule.Name + " would be taken for a generated path: " + c);
            }
            StyleRule proton = byParticle.Resolve(2212, 1, Stage.Simulation), antiproton = byParticle.Resolve(-2212, -1, Stage.Simulation);
            Assert.IsFalse(Same(proton.Colour, antiproton.Colour), "and the antiproton is told from the proton");
        }
    }
}
