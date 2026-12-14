using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The stage highlighted (<see cref="StageColours.Highlight"/>) and the colours of a reconstruction's segmentation
    /// into collisions (<see cref="StageColours.Segmentation"/>), on time frames as an event builder writes them — the
    /// generator's primaries and a particle of the background merged in, nothing simulated, the reconstruction's hits
    /// with the collision a classifier put each in and, where the file has it, the true one — and on an event simulated
    /// by Geant4. The highlight is each event's latest stage unless one it holds is picked; the other stages, the
    /// background and what was not scored are grey and faint under it, in both looks; the segmentation's colours are
    /// the collisions', right or wrong, or kept and dropped, or off; the towers follow them; the legend and the
    /// caption's key name only what is drawn. The look draws what the user's own filter shows. Under the generator, its
    /// primaries are drawn though they were simulated, in the colours and lines the look gives a particle of their kind;
    /// under any other stage the simulation takes over from them (one path each).
    /// </summary>
    public sealed class HighlightTests
    {
        private static readonly Vec3 Vertex = new Vec3(0.5, -0.2, 3.0);
        private const string Tracker = "TrackerHits", Calorimeter = "EcalHits";

        // Each reconstructed hit of a frame: in the tracker (the first six) or in a calorimeter (the rest); the collision
        // the classifier put it in (0 rejected, below 0 not scored); the collision its file says it truly belongs to (0
        // none of the event's); its energy and its place. The third collision is one calorimeter hit of little energy.
        private static readonly int[] Slots = { 1, 1, 2, 0, -1, -1, 1, 2, -1, 0, 3 };
        private static readonly int[] TrueSlots = { 1, 2, 2, 0, 1, 0, 1, 2, 1, 1, 0 };
        private static readonly double[] Energies = { 1e-4, 1e-4, 1e-4, 1e-4, 1e-4, 1e-4, 1.2, 0.9, 2.0, 0.6, 0.05 };
        private static readonly Vec3[] Places =
        {
            new Vec3(100, 0, 50), new Vec3(200, 0, 100), new Vec3(0, 150, -80), new Vec3(-120, -40, 30), new Vec3(60, 60, 300), new Vec3(-60, 90, -300),
            new Vec3(1500, 0, 600), new Vec3(0, 1500, -700), new Vec3(-1500, 0, 0), new Vec3(0, -1500, 200), new Vec3(0, -1500, -900),
        };
        private const int TrackerHits = 6;

        // The scene's layout: what classifies, the class and its probability, the collision of each hit and, with the
        // truth, the true one the file gives.
        private static VerdictLayout Layout(bool truth = true) => new VerdictLayout
        {
            Classifier = "GNN", ClassCollection = "Classes", ClassField = "physicsClass", ProbabilityField = "probability",
            ClassNames = new[] { "dis", "dvcs" }, SegmentationCollection = "Segmentation", SlotField = "slot",
            TruthCollection = truth ? "Truth" : string.Empty, TruthSlotField = truth ? "trueSlot" : string.Empty,
        };

        private static Particle Made(Stage stage, int pdg, double charge, Vec3 momentum, double time = 0, byte source = 0) => new Particle
        {
            Stage = stage, Collection = stage == Stage.Generator ? "MCParticles" : "SimParticles", Pdg = pdg, Charge = charge, Mass = 0.13957,
            Status = ParticleStatus.Primary, Vertex = Vertex, Momentum = momentum, Time = time, Parent = -1, Source = source,
        };

        // A path of two points from the vertex, from a time on.
        private static void Path(EventBuilder b, Stage stage, string collection, ItemRef owner, double from)
        {
            for (int k = 0; k < 2; k++)
                b.Add(new TrackPoint { Stage = stage, Collection = collection, Position = Vertex + new Vec3(100 * k, 10 * owner.Index, 50 * k), Time = from + k, PathLength = 110 * k, Owner = owner });
        }

        // A time frame as an event builder writes it, its reconstruction read alone: the generator's record (the
        // collision's two primaries from the vertex at 0 ns, the first with its path from 0 to 1 ns; a particle of the
        // background merged into the frame, its path from 300 ns), nothing simulated, and the reconstruction: a particle,
        // a track (its path from 2 to 3 ns) and the hits, with the class, the segmentation and, with the truth, the file's
        // true collision of each hit. simulated: what the simulation made of the pion too, in the generator's collection
        // (status 0, as the real frames hold thousands of them), with no simulated hit.
        // trueSlots: the file's true collision of each hit, if not TrueSlots.
        private static Event Frame(bool truth = true, bool simulated = false, int[] trueSlots = null)
        {
            int[] trueOf = trueSlots ?? TrueSlots;
            var b = new EventBuilder();
            int pion = b.Add(Made(Stage.Generator, 211, 1, new Vec3(1, 0, 0.5)));
            b.Add(Made(Stage.Generator, -211, -1, new Vec3(0, 2, -1)));
            int merged = b.Add(Made(Stage.Generator, 11, -1, new Vec3(0, 0.5, -3), 300, 1));
            b.Add(new Particle { Stage = Stage.Reconstruction, Collection = "ReconstructedParticles", Pdg = 211, Charge = 1, Mass = 0.13957, Vertex = Vertex, Momentum = new Vec3(1, 0, 0.5), Parent = -1 });
            if (simulated)
                for (int k = 0; k < 2; k++)
                    b.Add(new Particle
                    {
                        Stage = Stage.Simulation, Collection = "MCParticles", Pdg = 11, Charge = -1, Mass = 0.000511, Status = ParticleStatus.Secondary,
                        Vertex = Vertex + new Vec3(10 + k, 0, 5), Momentum = new Vec3(0.01, 0.002, 0), Time = 0.4, Parent = pion,
                    });
            int track = b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", QOverP = 1, FirstPoint = -1 });
            Path(b, Stage.Generator, "MCParticles", new ItemRef(ItemKind.Particle, pion), 0);
            Path(b, Stage.Generator, "MCParticles", new ItemRef(ItemKind.Particle, merged), 300);
            Path(b, Stage.Reconstruction, "Tracks", new ItemRef(ItemKind.Track, track), 2);
            var keys = new List<ItemKey>();
            var slots = new List<double>();
            var trueKeys = new List<ItemKey>();
            var trueSlotsRead = new List<double>();
            for (int i = 0; i < Slots.Length; i++)
            {
                string collection = i < TrackerHits ? Tracker : Calorimeter;
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = i, Position = Places[i], Energy = Energies[i], Time = 4 + i, Particle = -1 });
                var key = new ItemKey(ItemKind.Hit, collection, i);
                if (Slots[i] >= 0)
                {
                    keys.Add(key);
                    slots.Add(Slots[i]);
                }
                trueKeys.Add(key);
                trueSlotsRead.Add(trueOf[i]);
            }
            var values = new List<ValueColumn>
            {
                new ValueColumn { Collection = "Classes", Field = "physicsClass", Values = new double[] { 1 } },
                new ValueColumn { Collection = "Classes", Field = "probability", Values = new[] { 0.8 } },
                new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = keys.ToArray() },
            };
            if (truth) values.Add(new ValueColumn { Collection = "Truth", Field = "trueSlot", Values = trueSlotsRead.ToArray(), Of = trueKeys.ToArray() });
            b.Header = new EventHeader { Source = "frame.root", Entry = 7, Number = 7, Values = new EventValues(values) };
            return b.Build();
        }

        // An event simulated by Geant4: the generator's collision, the simulation's particles and their hits in a tracker
        // and a calorimeter, and a particle of the background merged in with its hit; nothing reconstructed. paths: each
        // particle's path too, the generator's from 0 and 2 ns, the simulation's from 10 and 12 ns, the background's from
        // 300 ns.
        private static Event Geant4(bool paths = false)
        {
            var b = new EventBuilder();
            int generated = b.Add(Made(Stage.Generator, 211, 1, new Vec3(1, 0, 0.5)));
            int generatedOther = b.Add(Made(Stage.Generator, -211, -1, new Vec3(0, 2, -1)));
            int pion = b.Add(Made(Stage.Simulation, 211, 1, new Vec3(1, 0, 0.5)));
            int other = b.Add(Made(Stage.Simulation, -211, -1, new Vec3(0, 2, -1)));
            int merged = b.Add(Made(Stage.Simulation, 11, -1, new Vec3(0, 0.5, -3), 300, 1));
            if (paths)
            {
                Path(b, Stage.Generator, "MCParticles", new ItemRef(ItemKind.Particle, generated), 0);
                Path(b, Stage.Generator, "MCParticles", new ItemRef(ItemKind.Particle, generatedOther), 2);
                Path(b, Stage.Simulation, "SimParticles", new ItemRef(ItemKind.Particle, pion), 10);
                Path(b, Stage.Simulation, "SimParticles", new ItemRef(ItemKind.Particle, other), 12);
                Path(b, Stage.Simulation, "SimParticles", new ItemRef(ItemKind.Particle, merged), 300);
            }
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 0, Position = new Vec3(100, 0, 50), Energy = 1e-4, Time = 1, Particle = pion });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 1, Position = new Vec3(0, 150, -80), Energy = 1e-4, Time = 1.5, Particle = other });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 2, Position = new Vec3(0, 40, -300), Energy = 1e-4, Time = 301, Particle = merged });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "EcalSimHits", Id = 0, Position = new Vec3(1500, 0, 600), Energy = 1.0, Time = 5, Particle = pion });
            b.Header = new EventHeader { Source = "Geant4 (RootView)", Entry = 1, Number = 1 };
            return b.Build();
        }

        // The particle gun's: the generator's alone.
        private static Event Gun()
        {
            var b = new EventBuilder();
            b.Add(Made(Stage.Generator, 211, 1, new Vec3(1, 0, 0.5)));
            return b.Build();
        }

        // The session and everything the picture is decided by, as the tests want them — the stages told apart, every
        // colour of the legend drawn, the frame's layout, no ground truth of statuses, the calorimeters by their names,
        // nothing picked, the reconstruction highlighted (the default) — all given back; a host for the layers.
        private sealed class Shown : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            private readonly Func<string, bool> noise = RecoQuality.NoiseIn;
            private readonly Func<Vec3, int> calorimeterAt = OutreachLayer.CalorimeterAt, partAt = OutreachLayer.PartAt;
            private readonly int picked = EventSelection.Particle;
            private readonly bool stages = StageColours.On, missed = StageColours.ShowMissed;
            private readonly bool[] shownQualities = new bool[6], shownJudgements = new bool[4];
            public readonly GameObject Host = new GameObject("RootView test highlight") { hideFlags = HideFlags.HideAndDontSave };

            public Shown()
            {
                for (int q = 0; q < shownQualities.Length; q++) shownQualities[q] = StageColours.Shows((Reconstructed)q);
                for (int j = 0; j < shownJudgements.Length; j++) shownJudgements[j] = StageColours.Shows((Segmented)j);
                StageColours.On = true;
                StageColours.ShowAll();
                Verdict.Layout = Layout();
                Truth.Code = null;
                RecoQuality.NoiseIn = null;
                OutreachLayer.CalorimeterAt = null;
                OutreachLayer.PartAt = null;
                EventSelection.Particle = -1;
                StageColours.Highlight = Stage.Reconstruction;
            }

            // A hit layer showing every hit whatever the clock says.
            public HitLayer Hits()
            {
                var layer = Host.AddComponent<HitLayer>();
                layer.AllHits = true;
                return layer;
            }

            // The outreach look on, as it comes.
            public OutreachDisplay Display()
            {
                var display = Host.AddComponent<OutreachDisplay>();
                display.Set(new OutreachLook { On = true });
                return display;
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Host);
                EventSelection.Particle = picked;
                OutreachLayer.PartAt = partAt;
                OutreachLayer.CalorimeterAt = calorimeterAt;
                RecoQuality.NoiseIn = noise;
                Truth.Code = code;
                Verdict.Layout = layout;
                for (int q = 0; q < shownQualities.Length; q++) StageColours.Show((Reconstructed)q, shownQualities[q]);
                for (int j = 0; j < shownJudgements.Length; j++) StageColours.Show((Segmented)j, shownJudgements[j]);
                StageColours.ShowMissed = missed;
                StageColours.On = stages;
                session.Dispose();
            }
        }

        private static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        private static Mesh MeshNamed(GameObject host, string name)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == name) return f.sharedMesh;
            Assert.Fail("nothing drawn as " + name);
            return null;
        }

        // Each hit's colour, in the event's order (its four corners carry the one).
        private static Color[] Colours(GameObject host)
        {
            Color[] corners = MeshNamed(host, "Hits").colors;
            var hits = new Color[corners.Length / 4];
            for (int i = 0; i < hits.Length; i++) hits[i] = corners[4 * i];
            return hits;
        }

        // The size of each hit's mark.
        private static float[] Sizes(GameObject host)
        {
            var when = new List<Vector2>();
            MeshNamed(host, "Hits").GetUVs(1, when);
            var sizes = new float[when.Count / 4];
            for (int i = 0; i < sizes.Length; i++) sizes[i] = when[4 * i].y;
            return sizes;
        }

        // The colour of every corner of the tracks drawn, by the time it carries.
        private static List<(float Time, Color Colour)> TrackCorners(GameObject host)
        {
            Mesh mesh = MeshNamed(host, "Tracks");
            var when = new List<Vector2>();
            mesh.GetUVs(1, when);
            Color[] colours = mesh.colors;
            var drawn = new List<(float, Color)>();
            for (int i = 0; i < colours.Length; i++) drawn.Add((when[i].x, colours[i]));
            return drawn;
        }

        // Every corner of the tracks drawn: its time, colour, width and line style.
        private static List<(float Time, Color Colour, float Width, float LineStyle)> TrackStyles(GameObject host)
        {
            Mesh mesh = MeshNamed(host, "Tracks");
            var when = new List<Vector2>();
            var style = new List<Vector2>();
            mesh.GetUVs(1, when);
            mesh.GetUVs(2, style);
            Color[] colours = mesh.colors;
            var drawn = new List<(float, Color, float, float)>();
            for (int i = 0; i < colours.Length; i++) drawn.Add((when[i].x, colours[i], when[i].y, style[i].x));
            return drawn;
        }

        private static bool Faint(Color c) => Same(c, StageColours.Faint) && c.a <= StageColours.FaintOpacity + 1e-4f;

        // The towers of the event shown by the collision of their hits (one tower each in the frame).
        private static Dictionary<int, OutreachLayer.TowerRecord> TowersBySlot(OutreachLayer layer)
        {
            var by = new Dictionary<int, OutreachLayer.TowerRecord>();
            foreach (OutreachLayer.TowerRecord tower in layer.TowerRecords)
            {
                Assert.IsFalse(by.ContainsKey(tower.Slot), "one tower of collision " + tower.Slot);
                by[tower.Slot] = tower;
            }
            return by;
        }

        // ---- the highlight, the segmentation's choice (no engine) ----

        [Test]
        public void TheHighlightIsEachEventsLatestStageUnlessOnePickedByHandIsHeld()
        {
            var shows = new EventFilter();
            Event frame = Frame(), simulated = Geant4(), gun = Gun();
            Stage? latest = Stage.Reconstruction; // the default: the latest stage each event holds
            Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame, shows, latest), "an event builder's frame: its reconstruction");
            Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(simulated, shows, latest), "a Geant4 event with nothing reconstructed: its simulation");
            Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(gun, shows, latest), "the gun's: its generator");
            Assert.IsNull(StageColours.HighlightOf(Event.Empty, shows, latest));

            // picked by hand: kept for the events that hold it, the latest each holds for the others
            Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(simulated, shows, Stage.Simulation));
            Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame, shows, Stage.Simulation), "a frame holds nothing simulated: its latest");
            Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(frame, shows, Stage.Generator));
            Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(simulated, shows, Stage.Generator));
            Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(gun, shows, Stage.Reconstruction));

            // a stage the filter does not show is not highlighted: the latest one shown is
            shows.Reconstruction = false;
            Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(frame, shows, latest));
            shows.ShowOnly(Stage.Simulation);
            Assert.IsNull(StageColours.HighlightOf(frame, shows, latest), "nothing of it shown: nothing highlighted");
            Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(simulated, shows, Stage.Generator));

            // none: every stage in its own colours
            Assert.IsNull(StageColours.HighlightOf(frame, new EventFilter(), null));
            Assert.IsNull(StageColours.HighlightOf(simulated, new EventFilter(), null));
        }

        [Test]
        public void TheSegmentationsColoursAreChosenTheJudgementWhereATruthJudgesIt()
        {
            VerdictLayout layout = Verdict.Layout;
            GeneratorStatusCode code = Truth.Code;
            try
            {
                Truth.Code = null;
                Verdict.Layout = Layout();
                Event frame = Frame();
                Assert.IsNotNull(SegmentationQuality.Of(frame), "the true collision of each hit in its file: the segmentation can be judged");
                foreach (SegmentationColouring chosen in new[] { SegmentationColouring.Collisions, SegmentationColouring.RightOrWrong, SegmentationColouring.KeptOrDropped })
                {
                    Assert.AreEqual(chosen, StageColours.SegmentationOf(frame, Stage.Reconstruction, chosen), "the reconstruction highlighted: as chosen");
                    Assert.AreEqual(chosen, StageColours.SegmentationOf(frame, null, chosen), "nothing highlighted: as chosen");
                    Assert.IsNull(StageColours.SegmentationOf(frame, Stage.Generator, chosen), "another stage highlighted: the reconstruction is drawn grey");
                    Assert.IsNull(StageColours.SegmentationOf(frame, Stage.Simulation, chosen));
                }
                Assert.IsNull(StageColours.SegmentationOf(frame, Stage.Reconstruction, null), "off: the stage's own colours");

                // nothing to judge it by: its collisions' colours in place of the judgement
                Verdict.Layout = Layout(truth: false);
                Event untold = Frame(truth: false);
                Assert.IsNull(SegmentationQuality.Of(untold));
                Assert.AreEqual(SegmentationColouring.Collisions, StageColours.SegmentationOf(untold, Stage.Reconstruction, SegmentationColouring.RightOrWrong));
                Assert.AreEqual(SegmentationColouring.KeptOrDropped, StageColours.SegmentationOf(untold, Stage.Reconstruction, SegmentationColouring.KeptOrDropped));

                // no segmentation: none of its colours
                Assert.IsNull(StageColours.SegmentationOf(Geant4(), Stage.Simulation, SegmentationColouring.Collisions));
                Assert.IsNull(StageColours.SegmentationOf(Gun(), null, SegmentationColouring.Collisions));
                Assert.IsNull(StageColours.SegmentationOf(Event.Empty, null, SegmentationColouring.Collisions));
            }
            finally
            {
                Verdict.Layout = layout;
                Truth.Code = code;
            }
        }

        [Test]
        public void WhatIsDrawnIsCountedByTheColourItIsDrawnIn()
        {
            Event e = Gun();
            var drawn = new ColoursDrawn();
            drawn.Clear(e);
            Assert.AreSame(e, drawn.Of);
            drawn.AddSegmented(SegmentationColouring.Collisions, 1, Segmented.Unknown);
            drawn.AddSegmented(SegmentationColouring.Collisions, 5, Segmented.Unknown);
            drawn.AddSegmented(SegmentationColouring.Collisions, 0, Segmented.Unknown);
            drawn.AddSegmented(SegmentationColouring.RightOrWrong, 2, Segmented.Wrong);
            drawn.AddSegmented(SegmentationColouring.RightOrWrong, 0, Segmented.Right);
            drawn.AddSegmented(SegmentationColouring.KeptOrDropped, 2, Segmented.Wrong);
            drawn.AddSegmented(SegmentationColouring.KeptOrDropped, 0, Segmented.Right);
            CollectionAssert.AreEqual(new[] { 1, 1, 0, 1 }, drawn.Collisions, "rejected, the first, the second, the third and later");
            Assert.AreEqual(1, drawn.Judged[(int)Segmented.Right]);
            Assert.AreEqual(1, drawn.Judged[(int)Segmented.Wrong]);
            Assert.AreEqual((1, 1), (drawn.Kept, drawn.Dropped));

            var all = new ColoursDrawn();
            all.Clear(e);
            all.Add(drawn);
            all.Add(drawn);
            Assert.AreEqual(2, all.Collisions[3]);
            Assert.AreEqual((2, 2), (all.Kept, all.Dropped));

            // a tower counts the hits it holds
            drawn.AddSegmented(SegmentationColouring.KeptOrDropped, 1, Segmented.Unknown, 4);
            Assert.AreEqual(5, drawn.Kept);
            drawn.Clear(null);
            Assert.IsNull(drawn.Of);
            Assert.AreEqual(0, drawn.Collisions[1] + drawn.Judged[(int)Segmented.Wrong] + drawn.Kept + drawn.Faint + drawn.NotScored);
        }

        [Test]
        public void TheStagesLitAddUpTheOthersGreyAndAllThreeLitGreyNothing()
        {
            int was = StageColours.Lit;
            bool background = StageColours.HighlightBackground;
            try
            {
                var shows = new EventFilter();
                Event simulated = Geant4(); // the generator's and the simulation's, nothing reconstructed

                StageColours.Highlight = Stage.Simulation;
                LitStages lit = StageColours.LitIn(simulated, shows);
                Assert.IsTrue(lit.Any && lit.Has(Stage.Simulation) && lit.Greys(Stage.Generator), "one stage lit: the other grey");

                Assert.IsTrue(StageColours.SwitchLit(Stage.Generator));
                lit = StageColours.LitIn(simulated, shows);
                Assert.IsTrue(lit.Has(Stage.Generator) && lit.Has(Stage.Simulation), "the generator lit too: both in their colours");
                Assert.IsFalse(lit.Greys(Stage.Generator) || lit.Greys(Stage.Simulation));
                Assert.IsTrue(lit.Any, "a highlight still on: the reconstruction, the background and the noise grey");
                Assert.IsNull(lit.Single);
                Assert.IsNull(StageColours.Highlight, "no one stage highlighted");
                Assert.IsNull(EventFilter.StageHighlighted, "the generator lit beside the simulation: one path each holds");
                Assert.IsTrue(shows.TakesOverIn(simulated));

                Assert.IsTrue(StageColours.SwitchLit(Stage.Simulation));
                Assert.AreEqual(Stage.Generator, StageColours.Highlight, "the simulation greyed again: the generator alone");
                Assert.AreEqual(Stage.Generator, EventFilter.StageHighlighted, "its paths drawn though simulated");
                Assert.IsFalse(StageColours.SwitchLit(Stage.Generator), "the last stage lit stays lit");
                Assert.AreEqual(Stage.Generator, StageColours.Highlight);

                StageColours.SwitchLit(Stage.Simulation);
                StageColours.SwitchLit(Stage.Reconstruction);
                Assert.AreEqual(0, StageColours.Lit, "all three lit: nothing highlighted");
                Assert.IsFalse(StageColours.LitIn(simulated, shows).Any, "nothing greyed");
                Assert.IsTrue(StageColours.IsLit(Stage.Generator) && StageColours.IsLit(Stage.Reconstruction));

                // from nothing highlighted, a stage greyed leaves the two others lit
                Assert.IsTrue(StageColours.SwitchLit(Stage.Reconstruction));
                Assert.AreEqual((1 << (int)Stage.Generator) | (1 << (int)Stage.Simulation), StageColours.Lit);

                // the reconstruction lit with another keeps the segmentation's colours; without it, none
                Assert.IsTrue(new LitStages(6).Has(Stage.Reconstruction) && !new LitStages(3).Has(Stage.Reconstruction));
            }
            finally
            {
                StageColours.Lit = was;
                if (background) StageColours.HighlightBackground = true;
            }
        }

        [Test]
        public void UnderTheGeneratorItsSimulatedPrimariesAreShownUnderAnyOtherStageTheSimulationTakesOver()
        {
            Stage? highlight = StageColours.Highlight;
            try
            {
                var shows = new EventFilter();
                Assert.IsTrue(shows.GeneratorOnlyWhereNotSimulated, "one path each: the default");
                Event simulated = Geant4();
                const int generated = 0, copy = 2; // the generator's pi+, and what the simulation made of it
                Assert.IsTrue(shows.WasSimulated(simulated, generated));

                StageColours.Highlight = Stage.Generator;
                Assert.AreEqual(Stage.Generator, EventFilter.StageHighlighted, "the highlight, kept for the filter");
                Assert.IsTrue(shows.PassesParticle(simulated, generated), "the generator highlighted: its primary shown, though simulated");
                Assert.IsTrue(shows.PassesParticle(simulated, copy), "and the simulation's copy of it");
                Assert.IsTrue(shows.IsOpenFor(simulated), "the generator highlighted: nothing of the event left out, drawn whole");

                foreach (Stage? other in new Stage?[] { Stage.Simulation, Stage.Reconstruction, null })
                {
                    StageColours.Highlight = other;
                    string said = (other?.ToString() ?? "nothing") + " highlighted";
                    Assert.AreEqual(other, EventFilter.StageHighlighted, said);
                    Assert.IsFalse(shows.PassesParticle(simulated, generated), said + ": the simulation takes over from the generator");
                    Assert.IsTrue(shows.PassesParticle(simulated, copy), said);
                    // the filter leaves nothing else out, yet a path of the event is left out: what draws or counts it filters
                    Assert.IsTrue(shows.TakesOverIn(simulated), said);
                    Assert.IsFalse(shows.IsOpenFor(simulated), said + ": the layers filter the event, though the filter is open");
                    Assert.IsTrue(shows.LeavesNothingOut, said + ": one path each is how an event is shown, not a cut");
                }

                // both paths asked for: the generator's shown whatever is highlighted
                shows.GeneratorOnlyWhereNotSimulated = false;
                Assert.IsTrue(shows.PassesParticle(simulated, generated));
                Assert.IsFalse(shows.TakesOverIn(simulated));
                Assert.IsTrue(shows.IsOpenFor(simulated), "both paths: nothing of the event left out");
            }
            finally
            {
                StageColours.Highlight = highlight;
            }
        }

        // ---- drawn ----

        [Test]
        public void UnderTheReconstructionTheOtherStagesTheBackgroundAndWhatWasNotScoredAreGrey()
        {
            using (var shown = new Shown())
            {
                HitLayer hits = shown.Hits();
                shown.Host.AddComponent<TrackLayer>();
                Event frame = Frame();
                EventQueue.Push(frame);
                SegmentationQuality s = SegmentationQuality.Of(frame);
                Assert.IsNotNull(s);
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame), "the latest stage it holds");
                Assert.AreEqual(frame.Hits.Count, hits.Hits, "every hit drawn");

                // its hits by whether each was put in the right collision; what was not scored, and what was rejected rightly
                // (noise), grey, faint and small
                Color[] colours = Colours(shown.Host);
                float[] sizes = Sizes(shown.Host);
                Assert.AreEqual(Segmented.Right, s.OfHit(3), "hit 3: rejected, and of no collision: rightly");
                for (int i = 0; i < Slots.Length; i++)
                {
                    if (Slots[i] < 0 || s.OfHit(i) == Segmented.Unknown || (Slots[i] == 0 && s.OfHit(i) == Segmented.Right))
                    {
                        Assert.That(Faint(colours[i]), "hit " + i + ", not scored, not judged, or rejected rightly: grey and faint: " + colours[i]);
                        Assert.AreEqual(hits.Size * HitLayer.NoiseSize, sizes[i], 1e-4f, "and smaller");
                        continue;
                    }
                    Assert.That(Same(colours[i], StageColours.Of(s.OfHit(i))), "hit " + i + ", " + s.OfHit(i) + ": " + colours[i]);
                    Assert.AreEqual(Slots[i] == 0 ? hits.Size * HitLayer.NoiseSize : hits.Size, sizes[i], 1e-4f, Slots[i] == 0 ? "rejected: smaller" : "in a collision: its full mark");
                }
                int under = MeshNamed(shown.Host, "Hits").triangles[0] / 4;
                Assert.That(Faint(colours[under]), "what is grey is drawn first, under the rest");

                // the generator's primary and the background's particle grey and faint, under the reconstruction's track
                List<(float Time, Color Colour)> tracks = TrackCorners(shown.Host);
                Assert.IsNotEmpty(tracks);
                foreach ((float time, Color colour) in tracks)
                {
                    if (time < 1.5f) Assert.That(Faint(colour), "the generator's primary: " + colour);
                    else if (time < 10f) Assert.That(Same(colour, StageColours.Good), "the reconstruction's track: " + colour);
                    else Assert.That(Faint(colour), "the background's particle: " + colour);
                }
                Mesh trackMesh = MeshNamed(shown.Host, "Tracks");
                Assert.That(Faint(trackMesh.colors[trackMesh.triangles[0]]), "the grey tracks drawn first");

                // the generator picked: the reconstruction grey, the generator's primary in its colours, the background still grey
                StageColours.Highlight = Stage.Generator;
                colours = Colours(shown.Host);
                for (int i = 0; i < Slots.Length; i++) Assert.That(Faint(colours[i]), "the reconstruction under the generator, hit " + i + ": " + colours[i]);
                foreach ((float time, Color colour) in TrackCorners(shown.Host))
                {
                    if (time < 1.5f) Assert.IsFalse(Faint(colour), "the generator's primary, highlighted");
                    else Assert.That(Faint(colour), "the reconstruction's track and the background's: " + colour);
                }

                // nothing highlighted: every stage in its own colours; what was not scored, and not judged, quiet in the judgement's
                // colour of it; what was rejected rightly grey still (noise is never the right collision's green)
                StageColours.Highlight = null;
                colours = Colours(shown.Host);
                sizes = Sizes(shown.Host);
                int greyDrawn = hits.Drew.Faint;
                for (int i = 0; i < Slots.Length; i++)
                {
                    bool rightly = Slots[i] == 0 && s.OfHit(i) == Segmented.Right;
                    Assert.AreEqual(rightly, Faint(colours[i]), "hit " + i + ": " + colours[i]);
                    if (!rightly) Assert.That(Same(colours[i], StageColours.Of(s.OfHit(i))), "hit " + i + ": " + colours[i]);
                    if (Slots[i] <= 0) Assert.AreEqual(hits.Size * HitLayer.NoiseSize, sizes[i], 1e-4f, "rejected, or not scored: quiet");
                }
                Assert.AreEqual(1, greyDrawn, "the hit rejected rightly counted with the grey, for the legend");
                foreach ((float time, Color colour) in TrackCorners(shown.Host))
                    if (time > 10f) Assert.That(Same(colour, StageColours.Background), "the background in its own colour: " + colour);
            }
        }

        [Test]
        public void TheSegmentationsColoursAreTheCollisionsRightOrWrongOrKeptAndDroppedOrOff()
        {
            using (var shown = new Shown())
            {
                HitLayer hits = shown.Hits();
                Event frame = Frame();
                EventQueue.Push(frame);
                SegmentationQuality s = SegmentationQuality.Of(frame);

                // each choice: a colour for each kept hit; what was rejected quiet where it is judged or filtered (by
                // collision, plain grey); what was not scored grey and faint
                void Drawn(string said, Func<int, Color> expected)
                {
                    Color[] colours = Colours(shown.Host);
                    float[] sizes = Sizes(shown.Host);
                    for (int i = 0; i < Slots.Length; i++)
                    {
                        if (Slots[i] < 0)
                        {
                            Assert.That(Faint(colours[i]), said + ", hit " + i + " not scored: grey: " + colours[i]);
                            continue;
                        }
                        if (said == "right or wrong" && s.OfHit(i) == Segmented.Unknown) continue;
                        if (said == "right or wrong" && Slots[i] == 0 && s.OfHit(i) == Segmented.Right)
                        {
                            Assert.That(Faint(colours[i]), said + ", hit " + i + " rejected rightly (noise): grey, not green: " + colours[i]);
                            Assert.AreEqual(hits.Size * HitLayer.NoiseSize, sizes[i], 1e-4f, said + ", hit " + i);
                            continue;
                        }
                        Assert.That(Same(colours[i], expected(i)), said + ", hit " + i + ": " + colours[i] + " for " + expected(i));
                        bool quiet = Slots[i] == 0 && said != "collisions";
                        Assert.AreEqual(quiet ? hits.Size * HitLayer.NoiseSize : hits.Size, sizes[i], 1e-4f, said + ", hit " + i);
                        if (quiet) Assert.AreEqual(HitLayer.NoiseOpacity, colours[i].a / expected(i).a, 1e-3f, said + ": what was rejected fainter");
                        else if (Slots[i] == 0) Assert.AreEqual(expected(i).a, colours[i].a, 1e-3f, said + ": what was rejected, plain grey");
                    }
                }

                Assert.AreEqual(SegmentationColouring.RightOrWrong, StageColours.Segmentation, "the default with the truth there: right or wrong");
                Drawn("right or wrong", i => StageColours.Of(s.OfHit(i)));
                StageColours.Segmentation = SegmentationColouring.Collisions;
                Drawn("collisions", i => HitLayer.SlotColour(Slots[i]));
                StageColours.Segmentation = SegmentationColouring.KeptOrDropped;
                Drawn("kept or dropped", i => Slots[i] >= 1 ? StageColours.Kept : StageColours.Dropped);
                Assert.IsFalse(Same(StageColours.Kept, StageColours.Dropped));

                // off: the reconstruction's own colour, each hit its full mark, nothing grey
                StageColours.SegmentationOn = false;
                Color[] plain = Colours(shown.Host);
                float[] full = Sizes(shown.Host);
                for (int i = 0; i < Slots.Length; i++)
                {
                    Assert.That(Same(plain[i], StageColours.Good), "off, hit " + i + ": " + plain[i]);
                    Assert.AreEqual(hits.Size, full[i], 1e-4f);
                }
                StageColours.SegmentationOn = true;

                // the plain look's switch of old and the choice agree: on, the judgement; off, the collisions
                StageColours.Segmentation = SegmentationColouring.RightOrWrong;
                StageColours.JudgeSegmentation = false;
                Assert.AreEqual(SegmentationColouring.Collisions, StageColours.Segmentation);
                StageColours.JudgeSegmentation = true;
                Assert.AreEqual(SegmentationColouring.RightOrWrong, StageColours.Segmentation);
                StageColours.Segmentation = SegmentationColouring.KeptOrDropped;
                StageColours.JudgeSegmentation = false;
                Assert.AreEqual(SegmentationColouring.KeptOrDropped, StageColours.Segmentation, "another choice is left as it is");
                StageColours.Segmentation = SegmentationColouring.RightOrWrong;

                // the outreach look draws the same choice
                TrackLayer.StyleOverride = OutreachDisplay.Style(new OutreachLook());
                ParticleStyleTable.NotifyChanged();
                Drawn("right or wrong", i => StageColours.Of(s.OfHit(i)));
                TrackLayer.StyleOverride = null;
                ParticleStyleTable.NotifyChanged();

                // a frame without the truth: right or wrong cannot be, the collisions' colours instead
                Verdict.Layout = Layout(truth: false);
                Event untold = Frame(truth: false);
                EventQueue.Push(untold);
                Assert.AreEqual(SegmentationColouring.Collisions, StageColours.SegmentationOf(untold, StageColours.HighlightOf(untold)));
                Drawn("collisions", i => HitLayer.SlotColour(Slots[i]));
            }
        }

        [Test]
        public void TheTowersFollowTheSegmentationsColoursAndTheHighlight()
        {
            using (var shown = new Shown())
            {
                OutreachDisplay display = shown.Display();
                OutreachLayer towers = shown.Host.GetComponent<OutreachLayer>();
                Event frame = Frame();
                EventQueue.Push(frame);
                SegmentationQuality s = SegmentationQuality.Of(frame);
                Color towerColour = display.Look.TowerColour;

                // a tower for each collision of a cell: the calorimeter's hits of collisions 1, 2 and 3, rejected and not scored
                // (each hit in a cell of its own: one piece each, a record each)
                Dictionary<int, OutreachLayer.TowerRecord> bySlot = TowersBySlot(towers);
                CollectionAssert.AreEquivalent(new[] { -1, 0, 1, 2, 3 }, bySlot.Keys);
                foreach (OutreachLayer.TowerRecord tower in bySlot.Values) Assert.AreEqual(1, tower.Pieces, "collision " + tower.Slot);
                void Painted(string said, Func<OutreachLayer.TowerRecord, Color> expected)
                {
                    foreach (OutreachLayer.TowerRecord tower in TowersBySlot(towers).Values)
                    {
                        if (tower.Slot < 0 || (said == "right or wrong" && s.OfHit(tower.Hits[0]) == Segmented.Unknown))
                        {
                            Assert.IsTrue(tower.Faint, said + ": not scored (or not judged), grey and faint, collision " + tower.Slot);
                            Assert.That(Same(tower.Colour, StageColours.Faint));
                            Assert.AreEqual(towerColour.a * StageColours.FaintOpacity, tower.Colour.a, 1e-4f);
                            continue;
                        }
                        Assert.IsFalse(tower.Faint, said + ", collision " + tower.Slot);
                        // the legend's colour, darker on a tower (its opacity kept)
                        Color of = expected(tower);
                        Assert.That(Same(tower.Colour, StageColours.Shaded(of)), said + ", collision " + tower.Slot + ": " + tower.Colour + " for " + of + " darker");
                        bool quiet = tower.Slot == 0 && said != "collisions"; // by collision, what was rejected is plain grey
                        Assert.AreEqual(quiet, tower.Quiet, said + ": what was rejected, quiet where it is judged or filtered");
                        Assert.AreEqual(quiet ? of.a * HitLayer.NoiseOpacity : towerColour.a, tower.Colour.a, 1e-4f, said + ", collision " + tower.Slot);
                    }
                }
                Painted("right or wrong", tower => StageColours.Of(s.OfHit(tower.Hits[0])));
                StageColours.Segmentation = SegmentationColouring.Collisions;
                Painted("collisions", tower => HitLayer.SlotColour(tower.Slot));
                StageColours.Segmentation = SegmentationColouring.KeptOrDropped;
                Painted("kept or dropped", tower => tower.Slot >= 1 ? StageColours.Kept : StageColours.Dropped);

                // off: as the hits, the reconstruction's own colour (nothing simulated judges these hits), darker; with the
                // stages not told apart by colour, the towers' own colour; still split by collision
                StageColours.SegmentationOn = false;
                CollectionAssert.AreEquivalent(new[] { -1, 0, 1, 2, 3 }, TowersBySlot(towers).Keys);
                foreach (OutreachLayer.TowerRecord tower in towers.TowerRecords)
                {
                    Assert.IsFalse(tower.Faint);
                    Assert.That(Same(tower.Colour, StageColours.Shaded(StageColours.Of(Reconstructed.Unknown))), "off, collision " + tower.Slot + ": " + tower.Colour);
                    Assert.AreEqual(towerColour.a, tower.Colour.a, 1e-4f);
                }
                StageColours.On = false;
                foreach (OutreachLayer.TowerRecord tower in towers.TowerRecords)
                    Assert.That(Same(tower.Colour, towerColour) && Mathf.Abs(tower.Colour.a - towerColour.a) < 1e-4f, "the stages not told apart, collision " + tower.Slot + ": " + tower.Colour);
                StageColours.On = true;
                StageColours.SegmentationOn = true;

                // the generator highlighted: every tower of the reconstruction grey and faint, drawn first
                StageColours.Highlight = Stage.Generator;
                Assert.IsNotEmpty(towers.TowerRecords);
                foreach (OutreachLayer.TowerRecord tower in towers.TowerRecords) Assert.IsTrue(tower.Faint && Same(tower.Colour, StageColours.Faint), "collision " + tower.Slot);

                // the calorimeter's rejected hit of no collision (noise, rejected rightly): its tower grey and faint under
                // right or wrong, whatever is highlighted, and counted with the grey
                StageColours.Segmentation = SegmentationColouring.RightOrWrong;
                int[] noise = (int[])TrueSlots.Clone();
                noise[9] = 0;
                Event noisy = Frame(trueSlots: noise);
                EventQueue.Push(noisy);
                Assert.AreEqual(Segmented.Right, SegmentationQuality.Of(noisy).OfHit(9));
                foreach (Stage? lit in new Stage?[] { Stage.Reconstruction, null })
                {
                    StageColours.Highlight = lit;
                    OutreachLayer.TowerRecord rejected = TowersBySlot(towers)[0];
                    Assert.IsTrue(rejected.Faint && Same(rejected.Colour, StageColours.Faint), "rejected rightly, highlight " + lit + ": " + rejected.Colour);
                    Assert.IsTrue(TowersBySlot(towers)[1].Faint == false, "collision 1's in its judgement's colour");
                    Assert.That(towers.Drew.Faint, Is.GreaterThanOrEqualTo(1));
                }
            }
        }

        [Test]
        public void TheCaptionsKeyNamesOnlyTheColoursDrawnTheLegendWhatTheEventHolds()
        {
            using (var shown = new Shown())
            {
                shown.Hits();
                OutreachDisplay display = shown.Display();
                Event frame = Frame();
                EventQueue.Push(frame);
                StageColours.Segmentation = SegmentationColouring.Collisions;
                List<string> Names()
                {
                    var names = new List<string>();
                    foreach (OutreachDisplay.KeyColour c in OutreachDisplay.SegmentationKey(frame)) names.Add(c.Name + " " + c.Hits);
                    return names;
                }
                CollectionAssert.AreEqual(new[] { "1 3", "2 2", "3 1", "rejected 2" }, Names(), "each collision with its hits: the tracker's drawn as hits, the calorimeter's as towers");
                Assert.AreEqual("The GNN's collisions: 1  ·  2  ·  3  ·  rejected", OutreachDisplay.SegmentationLine(frame));

                // the third collision is a calorimeter hit of 0.05 GeV: under a higher threshold no tower is drawn of it, nor is it named
                display.Look.TowerMinimumGeV = 0.1f;
                display.Apply();
                CollectionAssert.AreEqual(new[] { "1 3", "2 2", "rejected 2" }, Names());
                const string Said = "The GNN's collisions: 1  ·  2  ·  rejected";
                Assert.AreEqual(Said, OutreachDisplay.SegmentationLine(frame));
                Assert.Contains(Said, OutreachDisplay.CaptionLines(display.Look, frame, EventQueue.Clock), "said in the caption");

                // the legend's colours: each the event holds hits of, drawn or not (the third collision's too: what the legend
                // counts stays whatever is drawn), and the hits not scored, grey (two tracker hits and a calorimeter's)
                Type chip = typeof(EventsWindow).GetNestedType("Chip", BindingFlags.NonPublic);
                List<string> Chips()
                {
                    var chips = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(chip));
                    typeof(EventsWindow).GetMethod("SegmentationChips", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { frame, chips, StageColours.LitIn(frame) });
                    var texts = new List<string>();
                    foreach (object one in chips) texts.Add((string)chip.GetField("Text").GetValue(one));
                    return texts;
                }
                CollectionAssert.AreEqual(new[] { "collision 1 3", "collision 2 2", "collision 3 1", "rejected 2", "not scored 3" }, Chips());

                // right or wrong: what is drawn of the judgement; kept and dropped: the filtering
                StageColours.Segmentation = SegmentationColouring.RightOrWrong;
                Assert.AreEqual("The GNN's collisions against the truth: right  ·  wrong", OutreachDisplay.SegmentationLine(frame));
                StageColours.Segmentation = SegmentationColouring.KeptOrDropped;
                Assert.AreEqual("The GNN's filtering: kept  ·  dropped", OutreachDisplay.SegmentationLine(frame));
                List<string> filtering = Chips();
                Assert.AreEqual(3, filtering.Count, string.Join(" | ", filtering));
                StringAssert.StartsWith("kept ", filtering[0]);
                StringAssert.StartsWith("dropped ", filtering[1]);

                // the caption says nothing where the reconstruction is grey or its colours are off; the legend says the same,
                // grey: a category greyed or off leaves its counts as they are
                StageColours.Highlight = Stage.Generator;
                Assert.IsEmpty(OutreachDisplay.SegmentationKey(frame));
                CollectionAssert.AreEqual(filtering, Chips(), "the reconstruction grey");
                Assert.IsFalse(OutreachDisplay.CaptionLines(display.Look, frame, EventQueue.Clock).Exists(line => line.Contains("filtering:")));
                StageColours.Highlight = Stage.Reconstruction;
                StageColours.SegmentationOn = false;
                Assert.AreEqual(string.Empty, OutreachDisplay.SegmentationLine(frame));
                StageColours.SegmentationOn = true;
                EventFilter.Current.Reconstruction = false;
                Assert.AreEqual(string.Empty, OutreachDisplay.SegmentationLine(frame), "the reconstruction not shown");
                CollectionAssert.AreEqual(filtering, Chips(), "the reconstruction off");
            }
        }

        [Test]
        public void AGeant4EventIsShownByItsSimulationTheGeneratorAndTheBackgroundGrey()
        {
            using (var shown = new Shown())
            {
                shown.Hits();
                Event simulated = Geant4();
                EventQueue.Push(simulated);
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(simulated), "nothing reconstructed: its simulation");
                Assert.AreEqual("Simulated event (Geant4), the generated in grey", OutreachDisplay.StageDescription(simulated));
                Color[] colours = Colours(shown.Host);
                Assert.AreEqual(simulated.Hits.Count, colours.Length);
                for (int i = 0; i < colours.Length; i++)
                {
                    bool merged = simulated.Particles.IsBackground(simulated.Hits.Particle[i]);
                    Assert.AreEqual(merged, Faint(colours[i]), "hit " + i + (merged ? ", the background's: grey" : ", the simulation's: its colours") + ": " + colours[i]);
                }

                // the generator picked: the simulation grey; a frame shown next keeps it, its reconstruction grey
                StageColours.Highlight = Stage.Generator;
                foreach (Color colour in Colours(shown.Host)) Assert.That(Faint(colour), "under the generator: " + colour);
                Assert.AreEqual("Generated event (before the detector), the simulated in grey", OutreachDisplay.StageDescription(simulated));
                Event frame = Frame();
                EventQueue.Push(frame);
                Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(frame));

                // the reconstruction picked: the frame by it, the Geant4 event, which holds none, by its latest
                StageColours.Highlight = Stage.Reconstruction;
                Assert.AreEqual("Reconstructed event, the generated in grey", OutreachDisplay.StageDescription(frame));
                EventQueue.Push(simulated);
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(simulated));
                Assert.IsFalse(Faint(Colours(shown.Host)[0]), "its simulation in its colours");

                // nothing highlighted: no grey, and the stages said as before
                StageColours.Highlight = null;
                foreach (Color colour in Colours(shown.Host)) Assert.IsFalse(Faint(colour));
            }
        }

        [Test]
        public void UnderTheGeneratorItsSimulatedPrimariesAreDrawnInTheirKindsColoursAndTheSimulationFaint()
        {
            using (var shown = new Shown())
            {
                shown.Host.AddComponent<TrackLayer>();
                Assert.IsTrue(EventFilter.Current.GeneratorOnlyWhereNotSimulated, "one path each: the default");
                Event simulated = Geant4(paths: true);
                StageColours.Highlight = Stage.Generator;
                EventQueue.Push(simulated);
                Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(simulated));
                ParticleStyleTable look = TrackLayer.StyleOverride ?? ParticleStyleTable.Current;
                StyleRule positive = look.Resolve(211, 1, Stage.Simulation), negative = look.Resolve(-211, -1, Stage.Simulation);
                List<(float Time, Color Colour, float Width, float LineStyle)> drawn = TrackStyles(shown.Host);
                Assert.IsTrue(drawn.Exists(c => c.Time < 1.5f) && drawn.Exists(c => c.Time > 1.5f && c.Time < 5f), "the generator's two primaries drawn, though simulated");
                foreach ((float time, Color colour, float width, float lineStyle) in drawn)
                {
                    if (time < 5f)
                    {
                        // the generator's pi+ (from 0 ns) and pi- (from 2 ns): solid, in the colour and width of their kind
                        StyleRule kind = time < 1.5f ? positive : negative;
                        Assert.That(Same(colour, kind.Colour) && !Faint(colour), "the generator's primary in its kind's colour: " + colour + " for " + kind.Colour);
                        Assert.AreEqual(kind.LineStyle, lineStyle, 1e-4f, "drawn as its kind is, not dashed beside the simulation");
                        Assert.AreEqual(kind.Width * look.WidthScale, width, 1e-4f);
                    }
                    else Assert.That(Faint(colour), "what the simulation made of them, and the background, under the generator: grey: " + colour);
                }

                // another stage highlighted: the simulation takes over from the generator, in its own colours
                foreach (Stage other in new[] { Stage.Simulation, Stage.Reconstruction })
                {
                    StageColours.Highlight = other;
                    drawn = TrackStyles(shown.Host);
                    Assert.IsFalse(drawn.Exists(c => c.Time < 5f), other + " highlighted: the generator's primaries not drawn beside their simulation");
                    Assert.IsTrue(drawn.Exists(c => c.Time >= 10f && c.Time < 20f && !Faint(c.Colour)), other + " highlighted: the simulation in its colours");
                }
            }
        }

        [Test]
        public void ShowingTheStagesAnEventHoldsAgreesWithTheHighlight()
        {
            using (new KeptSession())
            {
                StageColours.Highlight = Stage.Reconstruction;
                Event frame = Frame(), simulated = Geant4();
                EventFilter shows = EventFilter.Current;

                // a frame read under a choice that shows nothing of it: every stage it holds, its reconstruction highlighted
                shows.ShowOnly(Stage.Simulation);
                PodioTools.ShowStagesHeld(new[] { frame });
                Assert.IsTrue(shows.Generator && shows.Reconstruction && !shows.Simulation, "the generator's collision and the reconstruction, not the reconstruction alone");
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame, shows));

                // a Geant4 event: the generator and the simulation, the simulation highlighted
                shows.ShowOnly(Stage.Reconstruction);
                PodioTools.ShowStagesHeld(new[] { simulated });
                Assert.IsTrue(shows.Generator && shows.Simulation && !shows.Reconstruction);
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(simulated, shows));

                // a choice that shows something of the event is the user's: left as it is
                shows.ShowOnly(Stage.Generator);
                PodioTools.ShowStagesHeld(new[] { frame });
                Assert.AreEqual(1, shows.StagesShown);
                Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(frame, shows));
            }
        }

        [Test]
        public void AFramesReconstructionIsShownAndHighlightedThoughItsFileHoldsWhatTheSimulationMade()
        {
            using (new KeptSession())
            {
                StageColours.Highlight = Stage.Reconstruction; // the default: each event's latest stage
                Event frame = Frame(simulated: true), simulated = Geant4();
                EventFilter shows = EventFilter.Current;
                Assert.IsTrue(StageColours.Holds(frame, Stage.Simulation), "what the simulation made, with no hit of its own, is the simulation's: held");

                // after a Geant4 event: the generator and the simulation shown, the reconstruction not
                shows.ShowWhatHappened();
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(frame, shows), "before: highlighted by its simulation, its reconstruction hidden");
                PodioTools.ShowStagesOf(frame);
                Assert.IsTrue(shows.Generator && shows.Simulation && shows.Reconstruction, "its reconstruction shown, the rest as it was");
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame, shows));
                Assert.AreEqual("Reconstructed event, the generated and simulated in grey", OutreachDisplay.StageDescription(frame));

                // the simulation alone shown: the reconstruction too
                shows.ShowOnly(Stage.Simulation);
                PodioTools.ShowStagesOf(frame);
                Assert.IsTrue(shows.Simulation && shows.Reconstruction && !shows.Generator);
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame, shows));

                // published: the same, as each event shown goes through it
                shows.ShowWhatHappened();
                EventQueue.Push(frame);
                Assert.IsTrue(shows.Reconstruction, "shown as the frame is shown");
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame));

                // a Geant4 event holds no reconstruction: nothing to show, its simulation highlighted
                shows.ShowWhatHappened();
                PodioTools.ShowStagesOf(simulated);
                Assert.IsFalse(shows.Reconstruction);
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(simulated, shows));

                // a stage picked by hand that the event holds and the filter hides: shown
                StageColours.Highlight = Stage.Generator;
                shows.ShowOnly(Stage.Reconstruction);
                PodioTools.ShowStagesOf(frame);
                Assert.IsTrue(shows.Generator && shows.Reconstruction && !shows.Simulation);
                Assert.AreEqual(Stage.Generator, StageColours.HighlightOf(frame, shows));

                // nothing highlighted, or every stage switched off: the user's choice, kept
                StageColours.Highlight = null;
                shows.ShowWhatHappened();
                PodioTools.ShowStagesOf(frame);
                Assert.IsFalse(shows.Reconstruction);
                StageColours.Highlight = Stage.Reconstruction;
                shows.Generator = shows.Simulation = shows.Reconstruction = false;
                PodioTools.ShowStagesOf(frame);
                Assert.AreEqual(0, shows.StagesShown);
            }
        }

        [Test]
        public void TheLookDrawsWhatTheUsersOwnFilterShows()
        {
            using (var shown = new Shown())
            {
                var mine = new EventFilter { Selection = "pT > 0.5" };
                EventFilter.Own = mine;
                string asItWas = JsonUtility.ToJson(mine);
                OutreachDisplay display = shown.Display();
                Assert.AreSame(mine, EventFilter.Current, "the look on: the user's own filter is the one in use, nothing stands in");
                EventQueue.Push(Frame());
                EventQueue.Push(Geant4());
                EventQueue.Push(Frame());
                Assert.AreSame(mine, EventFilter.Current);
                Assert.AreEqual(3, mine.StagesShown, "every stage the user shows: the highlight, not the filter, makes one picture of them");
                Assert.AreEqual(asItWas, JsonUtility.ToJson(mine), "the look and the events shown change nothing of it");
                Assert.IsTrue(TrackLayer.StyleOverride.Resolve(0, 1, Stage.Reconstruction).Visible, "the reconstruction's tracks drawn");
                Assert.AreEqual(display.Look.TrackWidth, TrackLayer.StyleOverride.Default.Width, 1e-6f, "at the look's own width");
                Assert.AreEqual(display.Look.TowerMinimumGeV, shown.Host.GetComponent<OutreachLayer>().TowerMinimumGeV, 1e-6f, "the towers at the look's own threshold");

                display.Look.On = false;
                display.Apply();
                Assert.AreSame(mine, EventFilter.Current);
                Assert.AreEqual(asItWas, JsonUtility.ToJson(mine));
            }
        }

        [Test]
        public void ASecondAltClickOnAColourOfTheLegendBringsEveryColourBack()
        {
            using (new KeptSession())
            {
                Type chip = typeof(EventsWindow).GetNestedType("Chip", BindingFlags.NonPublic);
                MethodInfo solo = typeof(EventsWindow).GetMethod("Solo", BindingFlags.NonPublic | BindingFlags.Static);
                var drawn = new Dictionary<string, bool> { { "generated", true }, { "simulated", true }, { "reconstructed", true }, { "good", true }, { "wrong", true } };
                // the legend as it stands: the stages' switches, two colours of the reconstruction's, and a colour of a key
                IList Chips()
                {
                    var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(chip));
                    void Add(string name, Stage? of, Stage? under, bool isSwitch)
                    {
                        object one = Activator.CreateInstance(chip);
                        chip.GetField("Text").SetValue(one, name);
                        chip.GetField("Shown").SetValue(one, !isSwitch || drawn[name]);
                        chip.GetField("Of").SetValue(one, of);
                        chip.GetField("Under").SetValue(one, under);
                        chip.GetField("Click").SetValue(one, (Action)(() => { }));
                        if (isSwitch) chip.GetField("Set").SetValue(one, (Action<bool>)(on => drawn[name] = on));
                        list.Add(one);
                    }
                    Add("generated", Stage.Generator, null, true);
                    Add("simulated", Stage.Simulation, null, true);
                    Add("reconstructed", Stage.Reconstruction, null, true);
                    Add("good", null, Stage.Reconstruction, true);
                    Add("wrong", null, Stage.Reconstruction, true);
                    Add("collision 1", null, Stage.Reconstruction, false);
                    return list;
                }

                // the good ones alone: with the reconstruction they are drawn with
                solo.Invoke(null, new object[] { Chips(), 3 });
                Assert.AreEqual((false, false, true, true, false), (drawn["generated"], drawn["simulated"], drawn["reconstructed"], drawn["good"], drawn["wrong"]));

                // again: every colour back (neither the key's colour nor the reconstruction's own switch keeps them out)
                solo.Invoke(null, new object[] { Chips(), 3 });
                foreach (KeyValuePair<string, bool> one in drawn) Assert.IsTrue(one.Value, one.Key + " drawn again");

                // a stage alone, and back
                solo.Invoke(null, new object[] { Chips(), 1 });
                Assert.AreEqual((false, true, false, false, false), (drawn["generated"], drawn["simulated"], drawn["reconstructed"], drawn["good"], drawn["wrong"]));
                solo.Invoke(null, new object[] { Chips(), 1 });
                foreach (KeyValuePair<string, bool> one in drawn) Assert.IsTrue(one.Value, one.Key + " drawn again");
            }
        }

        // ---- the categories' looks: Off, Grey or On (no engine) ----

        // Each stage's look, generator, simulation, reconstruction.
        private static (StageLook, StageLook, StageLook) Looks(EventFilter f) =>
            (StageColours.LookOf(Stage.Generator, f), StageColours.LookOf(Stage.Simulation, f), StageColours.LookOf(Stage.Reconstruction, f));

        private const StageLook Off = StageLook.Off, Grey = StageLook.Grey, On = StageLook.On;
        private const int Gen = 1 << (int)Stage.Generator, Sim = 1 << (int)Stage.Simulation, Reco = 1 << (int)Stage.Reconstruction;

        [Test]
        public void EachCategoryIsOffGreyOrOnAndOneControlSetsBothModels()
        {
            using (new KeptSession())
            {
                EventFilter f = EventFilter.Current;
                Assert.AreEqual((On, On, On), Looks(f), "nothing highlighted: every stage in its colours");

                Assert.IsTrue(StageColours.SetLook(Stage.Generator, Grey, f, out bool changed));
                Assert.IsFalse(changed, "greyed, still shown");
                Assert.AreEqual((Grey, On, On), Looks(f));
                Assert.AreEqual(Sim | Reco, StageColours.Lit, "the stages lit");
                Assert.IsTrue(f.Generator);
                Assert.IsFalse(StageColours.IsLit(Stage.Generator));

                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, Off, f, out changed));
                Assert.IsTrue(changed, "off: the filter leaves it out");
                Assert.IsFalse(f.Simulation);
                Assert.AreEqual((Grey, Off, On), Looks(f));

                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, On, f, out changed));
                Assert.IsTrue(changed && f.Simulation);
                Assert.AreEqual((Grey, On, On), Looks(f));

                Assert.IsTrue(StageColours.SetLook(Stage.Generator, On, f, out changed));
                Assert.IsFalse(changed);
                Assert.AreEqual(0, StageColours.Lit, "every stage in colour: nothing highlighted");
                Assert.AreEqual((On, On, On), Looks(f));

                // a look picked lets the background's highlight go
                StageColours.HighlightBackground = true;
                Assert.IsTrue(StageColours.SetLook(Stage.Reconstruction, On, f, out _));
                Assert.IsFalse(StageColours.HighlightBackground);
            }
        }

        [Test]
        public void TheLastCategoryInColourCannotBeGreyed()
        {
            using (new KeptSession())
            {
                EventFilter f = EventFilter.Current;
                StageColours.Highlight = Stage.Reconstruction;
                Assert.AreEqual((Grey, Grey, On), Looks(f));
                Assert.IsFalse(StageColours.CanSetLook(Stage.Reconstruction, Grey, f));
                Assert.IsFalse(StageColours.SetLook(Stage.Reconstruction, Grey, f, out bool changed), "refused");
                Assert.IsFalse(changed);
                Assert.AreEqual(Reco, StageColours.Lit, "nothing changed");
                Assert.AreEqual((Grey, Grey, On), Looks(f));
                Assert.IsTrue(StageColours.CanSetLook(Stage.Generator, Grey, f) && StageColours.CanSetLook(Stage.Reconstruction, Off, f));

                // another On first: then it can
                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, On, f, out _));
                Assert.IsTrue(StageColours.CanSetLook(Stage.Reconstruction, Grey, f));
                Assert.IsTrue(StageColours.SetLook(Stage.Reconstruction, Grey, f, out _));
                Assert.AreEqual((Grey, On, Grey), Looks(f));
                Assert.AreEqual(Sim, StageColours.Lit);
            }
        }

        [Test]
        public void SwitchingOffTheLastInColourLightsTheLatestShown()
        {
            using (new KeptSession())
            {
                EventFilter f = EventFilter.Current;
                StageColours.Highlight = Stage.Reconstruction;
                Assert.IsTrue(StageColours.SetLook(Stage.Reconstruction, Off, f, out bool changed));
                Assert.IsTrue(changed && !f.Reconstruction);
                Assert.AreEqual((Grey, On, Off), Looks(f), "the simulation, the latest shown, in colour");

                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, Off, f, out _));
                Assert.AreEqual((On, Off, Off), Looks(f), "then the generator");
                Assert.AreEqual(0, StageColours.Lit, "every stage shown in colour: nothing highlighted");
            }
        }

        [Test]
        public void ShowingACategoryWithNoneInColourLightsIt()
        {
            using (new KeptSession())
            {
                EventFilter f = EventFilter.Current;
                StageColours.Highlight = Stage.Reconstruction;
                f.Reconstruction = f.Simulation = false; // the filter's own switches: the generator shown, none in colour
                Assert.AreEqual((Grey, Off, Off), Looks(f));
                Assert.IsTrue(StageColours.CanSetLook(Stage.Simulation, Grey, f), "a stage off can be shown grey");
                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, Grey, f, out bool changed));
                Assert.IsTrue(changed);
                Assert.AreEqual((Grey, On, Off), Looks(f), "shown grey with none in colour: in colour");

                // every stage off, nothing highlighted: the first shown again is in colour
                f.Generator = f.Simulation = f.Reconstruction = false;
                StageColours.Highlight = null;
                Assert.IsTrue(StageColours.SetLook(Stage.Generator, Grey, f, out _));
                Assert.AreEqual((On, Off, Off), Looks(f));
            }
        }

        [Test]
        public void AllCategoriesOffDrawsNothing()
        {
            using (new KeptSession())
            {
                EventFilter f = EventFilter.Current;
                StageColours.Highlight = Stage.Reconstruction;
                foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
                    Assert.IsTrue(StageColours.SetLook(stage, Off, f, out bool changed) && changed, stage + " off");
                Assert.AreEqual((Off, Off, Off), Looks(f));
                Assert.AreEqual(0, f.StagesShown);
                Event frame = Frame();
                for (int i = 0; i < frame.Hits.Count; i++) Assert.IsFalse(f.PassesHit(frame, i), "hit " + i);
                for (int i = 0; i < frame.Particles.Count; i++) Assert.IsFalse(f.PassesParticle(frame, i), "particle " + i);
                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, On, f, out _));
                Assert.AreEqual((Off, On, Off), Looks(f));
            }
        }

        [Test]
        public void EveryShownCategoryOnIsAllAndGreysNothing()
        {
            using (new KeptSession())
            {
                EventFilter f = EventFilter.Current;
                StageColours.Highlight = Stage.Reconstruction;
                Assert.IsTrue(StageColours.SetLook(Stage.Generator, On, f, out _));
                Assert.AreEqual(Gen | Reco, StageColours.Lit);
                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, On, f, out _));
                Assert.AreEqual(0, StageColours.Lit);
                Assert.IsFalse(StageColours.LitIn(Frame(simulated: true), f).Any, "nothing greyed");

                // the simulation off, the two others in colour: all of what is shown, nothing greyed
                StageColours.Highlight = Stage.Reconstruction;
                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, Off, f, out _));
                Assert.AreEqual(Reco, StageColours.Lit);
                Assert.IsTrue(StageColours.SetLook(Stage.Generator, On, f, out _));
                Assert.AreEqual(0, StageColours.Lit);
                Assert.IsFalse(StageColours.LitIn(Frame(simulated: true), f).Any);
                Assert.AreEqual((On, Off, On), Looks(f));
            }
        }

        [Test]
        public void AllInColourLeavesOffCategoriesOffAndLetsTheBackgroundGo()
        {
            using (new KeptSession())
            {
                EventFilter f = EventFilter.Current;
                StageColours.Highlight = Stage.Reconstruction;
                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, Off, f, out _));
                StageColours.HighlightBackground = true;
                StageColours.AllInColour();
                Assert.AreEqual(0, StageColours.Lit);
                Assert.IsFalse(StageColours.HighlightBackground, "the background's highlight let go");
                Assert.IsFalse(f.Simulation, "what is drawn is not its business");
                Assert.AreEqual((On, Off, On), Looks(f));
            }
        }

        [Test]
        public void TheBackgroundIsOffShownOrHighlighted()
        {
            using (new KeptSession())
            {
                StageColours.Highlight = Stage.Reconstruction;
                Assert.AreEqual(BackgroundLook.Shown, StageColours.BackgroundLookNow);

                StageColours.SetBackgroundLook(BackgroundLook.Highlight);
                Assert.IsTrue(StageColours.HighlightBackground && StageColours.ShowBackground);
                Assert.AreEqual(BackgroundLook.Highlight, StageColours.BackgroundLookNow);

                StageColours.SetBackgroundLook(BackgroundLook.Off);
                Assert.IsFalse(StageColours.HighlightBackground || StageColours.ShowBackground);
                Assert.AreEqual(BackgroundLook.Off, StageColours.BackgroundLookNow);
                Assert.AreEqual(Reco, StageColours.Lit, "the stages lit as they were");

                StageColours.SetBackgroundLook(BackgroundLook.Highlight);
                Assert.AreEqual(BackgroundLook.Highlight, StageColours.BackgroundLookNow, "highlighted: drawn too");
                StageColours.SetBackgroundLook(BackgroundLook.Shown);
                Assert.IsFalse(StageColours.HighlightBackground);
                Assert.AreEqual(BackgroundLook.Shown, StageColours.BackgroundLookNow);
                Assert.AreEqual(Reco, StageColours.Lit);

                // a category's look lets the highlight go, the background still shown
                StageColours.SetBackgroundLook(BackgroundLook.Highlight);
                Assert.IsTrue(StageColours.SetLook(Stage.Simulation, On, EventFilter.Current, out _));
                Assert.AreEqual(BackgroundLook.Shown, StageColours.BackgroundLookNow);
            }
        }

        [Test]
        public void HidingTheGnnsRejectedHitsLeavesThemOutOfHitsTowersAndCounts()
        {
            using (var shown = new Shown())
            {
                shown.Display();
                OutreachLayer towers = shown.Host.GetComponent<OutreachLayer>();
                EventFilter f = EventFilter.Current;
                Event frame = Frame(), simulated = Geant4();
                // the frame with a simulation to hold its reconstruction against: what the legend counts
                Event compared = EventMerge.Combine(frame, simulated, frame.Header);
                int rejected = 0;
                for (int i = 0; i < compared.Hits.Count; i++)
                    if (compared.Hits.Stage[i] == Stage.Reconstruction && Verdict.Of(compared).SlotOf(compared, i) == 0) rejected++;
                Assert.That(rejected, Is.GreaterThan(0));
                LegendCounts before = LegendCounts.Of(compared, f);
                (int counted, int leftOut) = ReconstructedCounted(before);
                Assert.That(counted, Is.GreaterThan(0), "the reconstructed hits counted");
                EventQueue.Push(frame);
                CollectionAssert.Contains(TowersBySlot(towers).Keys, 0, "the calorimeter's rejected hit has its tower");

                f.HideGnnRejected = true;
                EventFilter.NotifyChanged();
                Assert.IsFalse(f.IsOpenFor(frame) || f.IsOpenFor(simulated), "something is left out");
                for (int i = 0; i < frame.Hits.Count; i++)
                    Assert.AreEqual(Slots[i] != 0, f.PassesHit(frame, i), "hit " + i + " of slot " + Slots[i] + ": rejected left out, not scored kept");
                for (int i = 0; i < simulated.Hits.Count; i++) Assert.IsTrue(f.PassesHit(simulated, i), "a simulated hit, of no segmentation");
                CollectionAssert.AreEquivalent(new[] { -1, 1, 2, 3 }, TowersBySlot(towers).Keys, "the rejected hit's tower gone");

                // the legend's counts as they were: a colour switched off hides what it holds, still counted
                Assert.AreEqual((counted, leftOut), ReconstructedCounted(LegendCounts.Of(compared, f)), "the rejected hits hidden, counted still");

                // kept with the filter
                var again = JsonUtility.FromJson<EventFilter>(JsonUtility.ToJson(f));
                Assert.IsTrue(again.HideGnnRejected);

                // Show all lets the switch go, and Back sets it again (the filter as it was)
                const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;
                FieldInfo backCopy = typeof(EventsWindow).GetField("beforeShowAll", HiddenStatic);
                object backBefore = backCopy.GetValue(null);
                try
                {
                    int rejectedHit = Array.IndexOf(Slots, 0);
                    Assert.IsTrue((bool)typeof(EventsWindow).GetProperty("SomethingLeftOut", HiddenStatic).GetValue(null), "something is left out: Show all is offered");
                    typeof(EventsWindow).GetMethod("ShowEverything", HiddenStatic).Invoke(null, null);
                    Assert.IsFalse(EventFilter.Current.HideGnnRejected, "Show all shows the rejected hits");
                    Assert.IsTrue(EventFilter.Current.PassesHit(frame, rejectedHit));
                    typeof(EventsWindow).GetMethod("Back", HiddenStatic).Invoke(null, null);
                    Assert.IsTrue(EventFilter.Current.HideGnnRejected, "Back leaves them out again");
                    Assert.IsFalse(EventFilter.Current.PassesHit(frame, rejectedHit));
                }
                finally
                {
                    backCopy.SetValue(null, backBefore);
                }
                f = EventFilter.Current; // Back's own filter, as it was

                f.HideGnnRejected = false;
                EventFilter.NotifyChanged();
                for (int i = 0; i < frame.Hits.Count; i++) Assert.IsTrue(f.PassesHit(frame, i), "hit " + i + " back");
                CollectionAssert.Contains(TowersBySlot(towers).Keys, 0);
                Assert.AreEqual((counted, leftOut), ReconstructedCounted(LegendCounts.Of(compared, f)), "counted back");
            }
        }

        // The reconstructed hits a legend counts, of every quality, and those the filter leaves out.
        private static (int Counted, int LeftOut) ReconstructedCounted(LegendCounts counts)
        {
            int counted = 0, leftOut = 0;
            foreach (Reconstructed q in Enum.GetValues(typeof(Reconstructed)))
            {
                counted += counts.Hits(q);
                leftOut += counts.LeftOut(q);
            }
            return (counted, leftOut);
        }
    }
}
