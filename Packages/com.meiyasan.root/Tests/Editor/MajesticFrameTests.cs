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
    /// The outreach look's clean collision ("Majestic") of a time frame whose reconstruction is read alone, as an event
    /// builder writes them: the generator's record and the reconstruction's hits, nothing simulated, the class a classifier
    /// took the frame for and the collision it put each hit in. Its stages follow each event shown, in its own filter (the
    /// generator and the reconstruction for such a frame, the generator and the simulation for a simulated event), the
    /// user's untouched; the reconstruction's tracks are left out where the generator's primaries draw the collision; its
    /// hits and towers take the colours of their collisions, what was rejected quieter and what was not scored left out;
    /// the caption and the legend say the colours, under the class. A simulated event is drawn as it was.
    /// </summary>
    public sealed class MajesticFrameTests
    {
        private static readonly Vec3 Vertex = new Vec3(0.5, -0.2, 3.0);
        private const string Tracker = "TrackerHits", Calorimeter = "EcalHits";
        private const string ClassLine = "Classified by the GNN as dvcs (p = 0.80)";

        // The scene's layout: what classifies, the class and its probability, and the collision of each hit.
        private static VerdictLayout Layout(string classifier = "GNN") => new VerdictLayout
        {
            Classifier = classifier, ClassCollection = "Classes", ClassField = "physicsClass", ProbabilityField = "probability",
            ClassNames = new[] { "dis", "dvcs" }, SegmentationCollection = "Segmentation", SlotField = "slot",
        };

        private static Particle Made(Stage stage, int pdg, double charge, Vec3 momentum, double time = 0, byte source = 0) => new Particle
        {
            Stage = stage, Collection = stage == Stage.Generator ? "MCParticles" : "SimParticles", Pdg = pdg, Charge = charge, Mass = 0.13957,
            Status = ParticleStatus.Primary, Vertex = Vertex, Momentum = momentum, Time = time, Parent = -1, Source = source,
        };

        // The reconstruction of a frame: a particle and a track, hits of a tracker and of a calorimeter; with the class
        // the classifier took it for (the second, p = 0.8) and the collision it put each hit in: two collisions, a hit of
        // each detector rejected, and hits it did not score. The numbers its file holds beside them.
        private static List<ValueColumn> Reconstruction(EventBuilder b)
        {
            b.Add(new Particle { Stage = Stage.Reconstruction, Collection = "ReconstructedParticles", Pdg = 211, Charge = 1, Mass = 0.13957, Vertex = Vertex, Momentum = new Vec3(1, 0, 0.5), Parent = -1 });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", QOverP = 1, FirstPoint = -1 });
            for (int k = 0; k < 2; k++)
                b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Tracks", Position = Vertex + new Vec3(100 * k, 0, 50 * k), Time = k, PathLength = 110 * k, Owner = new ItemRef(ItemKind.Track, 0) });
            var keys = new List<ItemKey>();
            var slots = new List<double>();
            long id = 0;
            // slot: the collision the classifier put the hit in, 0 rejected; below 0 not scored (not in its segmentation)
            void Hit(string collection, Vec3 at, double energy, int slot, double time)
            {
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = at, Energy = energy, Time = time, Particle = -1 });
                if (slot >= 0)
                {
                    keys.Add(new ItemKey(ItemKind.Hit, collection, id));
                    slots.Add(slot);
                }
                id++;
            }
            Hit(Tracker, new Vec3(100, 0, 50), 1e-4, 1, 4);
            Hit(Tracker, new Vec3(200, 0, 100), 1e-4, 1, 5);
            Hit(Tracker, new Vec3(0, 150, -80), 1e-4, 2, 6);
            Hit(Tracker, new Vec3(-120, -40, 30), 1e-4, 0, 7);
            Hit(Tracker, new Vec3(60, 60, 300), 1e-4, -1, 8);
            Hit(Tracker, new Vec3(-60, 90, -300), 1e-4, -1, 9);
            Hit(Calorimeter, new Vec3(1500, 0, 600), 1.2, 1, 10);
            Hit(Calorimeter, new Vec3(0, 1500, -700), 0.9, 2, 11);
            Hit(Calorimeter, new Vec3(-1500, 0, 0), 2.0, -1, 12);
            Hit(Calorimeter, new Vec3(0, -1500, 200), 0.6, 0, 13);
            return new List<ValueColumn>
            {
                new ValueColumn { Collection = "Classes", Field = "physicsClass", Values = new double[] { 1 } },
                new ValueColumn { Collection = "Classes", Field = "probability", Values = new[] { 0.8 } },
                new ValueColumn { Collection = "Segmentation", Field = "slot", Values = slots.ToArray(), Of = keys.ToArray() },
            };
        }

        // A time frame as an event builder writes it, its reconstruction read alone: the generator's record (the
        // collision's primaries from its vertex at 0 ns, and a particle of the background merged into the frame 300 ns
        // later), nothing simulated, and its reconstruction. Without primaries: no generator's record.
        private static Event Frame(bool primaries = true)
        {
            var b = new EventBuilder();
            if (primaries)
            {
                b.Add(Made(Stage.Generator, 211, 1, new Vec3(1, 0, 0.5)));
                b.Add(Made(Stage.Generator, -211, -1, new Vec3(0, 2, -1)));
                b.Add(Made(Stage.Generator, 11, -1, new Vec3(0, 0.5, -3), 300, 1));
            }
            List<ValueColumn> values = Reconstruction(b);
            b.Header = new EventHeader { Source = "frame.root", Entry = 7, Number = 7, Values = new EventValues(values) };
            return b.Build();
        }

        // An ordinary simulated event: the generator's collision at the vertex, what the simulation made of its primaries
        // and their hits in a tracker and a calorimeter. With a reconstruction: the frame's beside it, segmented.
        private static Event Simulated(bool reconstruction = false)
        {
            var b = new EventBuilder();
            b.Add(Made(Stage.Generator, 211, 1, new Vec3(1, 0, 0.5)));
            b.Add(Made(Stage.Generator, -211, -1, new Vec3(0, 2, -1)));
            int pion = b.Add(Made(Stage.Simulation, 211, 1, new Vec3(1, 0, 0.5)));
            int other = b.Add(Made(Stage.Simulation, -211, -1, new Vec3(0, 2, -1)));
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 0, Position = new Vec3(100, 0, 50), Energy = 1e-4, Time = 1, Particle = pion });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 1, Position = new Vec3(0, 150, -80), Energy = 1e-4, Time = 1.5, Particle = other });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "EcalSimHits", Id = 0, Position = new Vec3(1500, 0, 600), Energy = 1.0, Time = 5, Particle = pion });
            List<ValueColumn> values = reconstruction ? Reconstruction(b) : new List<ValueColumn>();
            b.Header = new EventHeader { Source = "simulation.root", Entry = 1, Number = 1, Values = new EventValues(values) };
            return b.Build();
        }

        // Reconstructed tracker hits alone, each in the collision given (below 0 not scored).
        private static Event Segmented(params int[] slots)
        {
            var b = new EventBuilder();
            var keys = new List<ItemKey>();
            var held = new List<double>();
            for (int i = 0; i < slots.Length; i++)
            {
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = Tracker, Id = i, Position = new Vec3(10 * (i + 1), 0, 0), Energy = 1e-4, Particle = -1 });
                if (slots[i] < 0) continue;
                keys.Add(new ItemKey(ItemKind.Hit, Tracker, i));
                held.Add(slots[i]);
            }
            b.Header = new EventHeader { Source = "segmented.root", Values = new EventValues(new List<ValueColumn> { new ValueColumn { Collection = "Segmentation", Field = "slot", Values = held.ToArray(), Of = keys.ToArray() } }) };
            return b.Build();
        }

        // The session and everything the picture is decided by, as the tests want them, all given back; a host for the
        // look and the layers, destroyed first.
        private sealed class Shown : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            private readonly Func<Vec3, int> calorimeterAt = OutreachLayer.CalorimeterAt, partAt = OutreachLayer.PartAt;
            private readonly string[] skipped = HitLayer.SkipCollections;
            private readonly int picked = EventSelection.Particle;
            // the legend's colours, each drawn (the user may have some left out)
            private readonly bool stages = StageColours.On, judge = StageColours.JudgeSegmentation, missed = StageColours.ShowMissed;
            private readonly bool[] shownQualities = new bool[6], shownJudgements = new bool[4];
            public readonly GameObject Host = new GameObject("RootView test Majestic frame") { hideFlags = HideFlags.HideAndDontSave };

            public Shown()
            {
                for (int q = 0; q < shownQualities.Length; q++) shownQualities[q] = StageColours.Shows((Reconstructed)q);
                for (int j = 0; j < shownJudgements.Length; j++) shownJudgements[j] = StageColours.Shows((Segmented)j);
                StageColours.On = true;
                StageColours.JudgeSegmentation = true;
                StageColours.ShowAll();
                Verdict.Layout = Layout();
                Truth.Code = null;
                // the calorimeters by their names, not by the user's detector
                OutreachLayer.CalorimeterAt = null;
                OutreachLayer.PartAt = null;
                EventSelection.Particle = -1;
            }

            // The outreach look on, with its clean collision (the default).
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
                HitLayer.SkipCollections = skipped;
                OutreachLayer.PartAt = partAt;
                OutreachLayer.CalorimeterAt = calorimeterAt;
                Truth.Code = code;
                Verdict.Layout = layout;
                for (int q = 0; q < shownQualities.Length; q++) StageColours.Show((Reconstructed)q, shownQualities[q]);
                for (int j = 0; j < shownJudgements.Length; j++) StageColours.Show((Segmented)j, shownJudgements[j]);
                StageColours.ShowMissed = missed;
                StageColours.JudgeSegmentation = judge;
                StageColours.On = stages;
                session.Dispose();
            }
        }

        private static bool Same(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 1e-4f && Mathf.Abs(a.g - b.g) < 1e-4f && Mathf.Abs(a.b - b.b) < 1e-4f && Mathf.Abs(a.a - b.a) < 1e-4f;

        private static Mesh MeshNamed(GameObject host, string name)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == name) return f.sharedMesh;
            Assert.Fail("nothing drawn as " + name);
            return null;
        }

        // Each hit's colour, in the order drawn (its four corners carry the one).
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

        // Each tower's colour, in the order of the layer's records (a box is six faces of four corners, the towers first).
        private static Color[] TowerColours(GameObject host, int towers)
        {
            Color[] corners = MeshNamed(host, "Outreach").colors;
            var each = new Color[towers];
            for (int k = 0; k < towers; k++) each[k] = corners[24 * k];
            return each;
        }

        // The towers as drawn: each one's collision, energy and hits.
        private static List<string> Towers(OutreachLayer layer)
        {
            var said = new List<string>();
            foreach (OutreachLayer.TowerRecord tower in layer.TowerRecords) said.Add(tower.Slot + " " + tower.Energy.ToString("R") + " " + string.Join(",", tower.Hits));
            return said;
        }

        [Test]
        public void ItsStagesFollowTheEventShownInItsOwnFilterAndTheUsersIsLeftAlone()
        {
            using (var shown = new Shown())
            {
                var mine = new EventFilter { Selection = "pT > 0.5" };
                mine.ShowOnly(Stage.Simulation);
                EventFilter.Own = mine;
                string asItWas = JsonUtility.ToJson(mine);
                Event frame = Frame(), simulated = Simulated();
                Assert.IsTrue(OutreachDisplay.MeasuredOnly(frame), "reconstructed hits and nothing simulated: shown by what was measured");
                Assert.IsFalse(OutreachDisplay.MeasuredOnly(simulated));
                Assert.IsFalse(OutreachDisplay.MeasuredOnly(Simulated(reconstruction: true)), "simulated hits beside its reconstruction: what happened");
                Assert.IsFalse(OutreachDisplay.MeasuredOnly(Event.Empty));

                // the clean collision's filter for each: its stages alone differ
                string today = JsonUtility.ToJson(OutreachDisplay.CleanCollision());
                EventFilter forFrame = OutreachDisplay.CleanCollision(frame);
                Assert.IsTrue(forFrame.Generator && forFrame.Reconstruction && !forFrame.Simulation, "the generator's collision and the hits measured");
                forFrame.ShowWhatHappened();
                Assert.AreEqual(today, JsonUtility.ToJson(forFrame), "nothing else of it changes");
                Assert.AreEqual(today, JsonUtility.ToJson(OutreachDisplay.CleanCollision(simulated)), "a simulated event's: as it was");

                OutreachDisplay display = shown.Display();
                EventFilter clean = EventFilter.StandIn;
                Assert.IsNotNull(clean, "the clean collision's filter stands in");
                Assert.IsTrue(clean.Generator && clean.Simulation && !clean.Reconstruction, "nothing shown yet: what happened");
                clean.Neutral = false; // changed in the filter in use (the Filter page edits it)

                EventQueue.Push(frame);
                Assert.AreSame(clean, EventFilter.Current, "the same filter stands in");
                Assert.IsTrue(clean.Generator && clean.Reconstruction && !clean.Simulation, "a frame: its reconstruction, with the generator's collision");
                Assert.IsFalse(OutreachDisplay.KeepOneStage(frame), "one picture already: not kept to the reconstruction alone");
                Assert.IsTrue(clean.Generator && clean.Reconstruction && !clean.Simulation);
                clean.Simulation = true; // switched on by hand: the three stages
                Assert.IsTrue(OutreachDisplay.KeepOneStage(frame), "one picture at a time");
                Assert.IsTrue(clean.Generator && clean.Reconstruction && !clean.Simulation, "the frame's picture again, not its reconstruction alone");

                EventQueue.Push(simulated);
                Assert.AreSame(clean, EventFilter.Current);
                Assert.IsTrue(clean.Generator && clean.Simulation && !clean.Reconstruction, "a simulated event: what happened, as before");
                Assert.IsFalse(OutreachDisplay.KeepOneStage(simulated));

                EventQueue.Push(frame);
                Assert.IsTrue(clean.Generator && clean.Reconstruction && !clean.Simulation, "and the frame's again");
                Assert.IsFalse(clean.Neutral, "what was changed in it stays: only its stages follow the event");

                Assert.AreSame(mine, EventFilter.Own);
                Assert.AreEqual(asItWas, JsonUtility.ToJson(EventFilter.Own), "the user's own filter untouched");

                display.Look.Majestic = false;
                display.Apply();
                Assert.AreSame(mine, EventFilter.Current, "off: the user's own in use again");
                EventQueue.Push(simulated);
                EventQueue.Push(frame);
                Assert.AreEqual(asItWas, JsonUtility.ToJson(mine), "events shown without the clean collision leave it alone too");
            }
        }

        [Test]
        public void TheReconstructionsTracksAreLeftOutWhereTheGeneratorsPrimariesDrawTheCollision()
        {
            var look = new OutreachLook { On = true };
            Event frame = Frame(), alone = Frame(primaries: false), simulated = Simulated();
            int reconstructed = -1, generated = -1;
            for (int i = 0; i < frame.Particles.Count; i++)
            {
                if (frame.Particles.Stage[i] == Stage.Reconstruction) reconstructed = i;
                else if (generated < 0 && frame.Particles.Stage[i] == Stage.Generator) generated = i;
            }
            ParticleStyleTable style = OutreachDisplay.Style(look, frame);
            Assert.IsFalse(style.Resolve(frame, reconstructed).Visible, "a reconstructed particle: the generator's primary draws it, from the vertex and at its time");
            Assert.IsFalse(style.Resolve(0, 1, Stage.Reconstruction).Visible, "a reconstructed track");
            Assert.IsFalse(style.Resolve(0, 0, Stage.Reconstruction).Visible, "neutral or charged");
            Assert.IsTrue(style.Resolve(frame, generated).Visible, "the generator's primaries draw the collision");
            Assert.AreEqual("generator", style.Resolve(frame, generated).Name);

            string today = JsonUtility.ToJson(OutreachDisplay.Style(look));
            Assert.AreEqual(today, JsonUtility.ToJson(OutreachDisplay.Style(look, alone)), "no primaries of its own: the reconstructed tracks are the only ones, drawn");
            Assert.AreEqual(today, JsonUtility.ToJson(OutreachDisplay.Style(look, simulated)), "a simulated event: the style as it was");
            var plain = new OutreachLook { On = true, Majestic = false };
            Assert.AreEqual(JsonUtility.ToJson(OutreachDisplay.Style(plain)), JsonUtility.ToJson(OutreachDisplay.Style(plain, frame)), "the look without its clean collision: as it was");

            // the look's style follows the event shown; one something else stands in is left alone
            using (var shown = new Shown())
            {
                shown.Display();
                EventQueue.Push(frame);
                Assert.IsFalse(TrackLayer.StyleOverride.Resolve(0, 1, Stage.Reconstruction).Visible);
                EventQueue.Push(simulated);
                Assert.AreEqual(today, JsonUtility.ToJson(TrackLayer.StyleOverride));
                EventQueue.Push(frame);
                Assert.IsFalse(TrackLayer.StyleOverride.Resolve(0, 1, Stage.Reconstruction).Visible);
                ParticleStyleTable someoneElses = ParticleStyleTable.ByCharge();
                TrackLayer.StyleOverride = someoneElses;
                EventQueue.Push(simulated);
                Assert.AreSame(someoneElses, TrackLayer.StyleOverride, "a style something else stands in is not replaced");
            }
        }

        [Test]
        public void ItsHitsAndTowersTakeTheColoursOfTheirCollisionsWhatWasRejectedQuieterAndWhatWasNotScoredLeftOut()
        {
            using (var shown = new Shown())
            {
                var hits = shown.Host.AddComponent<HitLayer>();
                hits.AllHits = true;
                OutreachDisplay display = shown.Display();
                OutreachLayer towers = shown.Host.GetComponent<OutreachLayer>();
                EventQueue.Push(Frame());

                // the tracker's hits (the calorimeter's are its towers): those of the two collisions and the rejected one
                Assert.AreEqual(4, hits.Hits);
                Assert.AreEqual(2, hits.Filtered, "not scored: left out, counted with what the filter leaves out");
                Color[] colours = Colours(shown.Host);
                float[] sizes = Sizes(shown.Host);
                Color grey = HitLayer.SlotColour(0);
                int first = 0, second = 0, rejected = -1;
                for (int k = 0; k < colours.Length; k++)
                {
                    if (Same(colours[k], HitLayer.SlotColour(1))) first++;
                    else if (Same(colours[k], HitLayer.SlotColour(2))) second++;
                    else rejected = k;
                }
                Assert.AreEqual((2, 1), (first, second), "the first collision's in its colour, the second's in its own");
                Assert.GreaterOrEqual(rejected, 0);
                Assert.That(Same(colours[rejected], new Color(grey.r, grey.g, grey.b, grey.a * HitLayer.NoiseOpacity)), "rejected: grey, and fainter: " + colours[rejected]);
                Assert.AreEqual(hits.Size * HitLayer.NoiseSize, sizes[rejected], 1e-4f, "and smaller");
                for (int k = 0; k < sizes.Length; k++)
                    if (k != rejected) Assert.AreEqual(hits.Size, sizes[k], 1e-4f, "in a collision: its full mark");
                Assert.AreEqual(4 * rejected, MeshNamed(shown.Host, "Hits").triangles[0], "the rejected hit's mark first: under the others");

                // a tower for each collision of a cell, in its colour (the towers' opacity); the rejected one grey and fainter;
                // none of what was not scored
                var slots = new List<int>();
                foreach (OutreachLayer.TowerRecord tower in towers.TowerRecords) slots.Add(tower.Slot);
                CollectionAssert.AreEquivalent(new[] { 1, 2, 0 }, slots);
                Color[] towerColours = TowerColours(shown.Host, slots.Count);
                for (int k = 0; k < slots.Count; k++)
                {
                    Color of = HitLayer.SlotColour(slots[k]);
                    Color expected = slots[k] >= 1 ? new Color(of.r, of.g, of.b, display.Look.TowerColour.a) : new Color(of.r, of.g, of.b, of.a * HitLayer.NoiseOpacity);
                    Assert.That(Same(expected, towerColours[k]), "tower of collision " + slots[k] + ": " + towerColours[k]);
                    Assert.That(Same(expected, towers.TowerColourOf(slots[k], true)));
                }

                // what leaves them out is the clean collision's alone
                HitLayer.CleanSegmentation = false;
                towers.CleanSegmentation = false;
                hits.Rebuild();
                towers.Rebuild();
                Assert.AreEqual((6, 0), (hits.Hits, hits.Filtered), "without it every hit of the tracker is drawn");
                Assert.IsFalse(Array.Exists(Sizes(shown.Host), size => Mathf.Abs(size - hits.Size * HitLayer.NoiseSize) < 1e-4f), "the rejected one with its full mark");
                Assert.IsTrue(towers.TowerRecords.Exists(tower => tower.Slot == -1), "and the calorimeter's hit not scored makes a tower");
                HitLayer.CleanSegmentation = true;
                towers.CleanSegmentation = true;

                // the plain look's picture of the frame is its own, whatever the clean collision says
                display.Look.On = false;
                display.Apply();
                Assert.IsNull(TrackLayer.StyleOverride);
                Assert.IsFalse(HitLayer.CleanSegmentation, "off with the look");
                hits.Rebuild();
                int plainHits = hits.Hits;
                Color[] plainColours = Colours(shown.Host);
                HitLayer.CleanSegmentation = true;
                hits.Rebuild();
                Assert.AreEqual(plainHits, hits.Hits);
                CollectionAssert.AreEqual(plainColours, Colours(shown.Host));
            }
        }

        [Test]
        public void ASimulatedEventIsDrawnAsItWas()
        {
            using (var shown = new Shown())
            {
                var hits = shown.Host.AddComponent<HitLayer>();
                hits.AllHits = true;
                OutreachDisplay display = shown.Display();
                OutreachLayer towers = shown.Host.GetComponent<OutreachLayer>();
                Event simulated = Simulated(), both = Simulated(reconstruction: true);

                EventQueue.Push(simulated);
                Assert.IsTrue(EventFilter.Current.Generator && EventFilter.Current.Simulation && !EventFilter.Current.Reconstruction);
                Assert.AreEqual(2, hits.Hits, "the tracker's simulated hits");
                Assert.AreEqual(1, towers.TowerRecords.Count);
                Assert.AreEqual(-1, towers.TowerRecords[0].Slot, "of no collision");
                Assert.That(Same(display.Look.TowerColour, TowerColours(shown.Host, 1)[0]), "in the towers' colour");

                foreach (Event e in new[] { simulated, both })
                {
                    if (e != simulated)
                    {
                        EventQueue.Push(e);
                        Assert.IsTrue(EventFilter.Current.Simulation && !EventFilter.Current.Reconstruction, "simulated hits beside its reconstruction: what happened");
                        EventFilter.Current.Reconstruction = true; // its reconstruction switched on by hand
                        hits.Rebuild();
                        towers.Rebuild();
                        Assert.AreEqual(8, hits.Hits, "its reconstructed hits too, each one");
                    }
                    int drawn = hits.Hits, filtered = hits.Filtered;
                    Color[] colours = Colours(shown.Host);
                    float[] sizes = Sizes(shown.Host);
                    List<string> made = Towers(towers);
                    HitLayer.CleanSegmentation = false;
                    towers.CleanSegmentation = false;
                    hits.Rebuild();
                    towers.Rebuild();
                    Assert.AreEqual((drawn, filtered), (hits.Hits, hits.Filtered), "the same hits as without the clean collision of what was measured");
                    CollectionAssert.AreEqual(colours, Colours(shown.Host));
                    CollectionAssert.AreEqual(sizes, Sizes(shown.Host));
                    CollectionAssert.AreEqual(made, Towers(towers));
                    HitLayer.CleanSegmentation = true;
                    towers.CleanSegmentation = true;
                }
            }
        }

        [Test]
        public void TheCaptionAndTheLegendSayTheCollisionsColoursUnderTheClass()
        {
            using (var shown = new Shown())
            {
                OutreachDisplay display = shown.Display();
                Event frame = Frame();
                EventQueue.Push(frame);

                List<OutreachDisplay.CollisionColour> colours = OutreachDisplay.CollisionColours(frame);
                Assert.AreEqual(3, colours.Count);
                Assert.AreEqual(("1", 1, 3), (colours[0].Name, colours[0].Slot, colours[0].Hits), "two of the tracker and one of the calorimeter");
                Assert.AreEqual(("2", 2, 2), (colours[1].Name, colours[1].Slot, colours[1].Hits));
                Assert.AreEqual(("rejected", 0, 2), (colours[2].Name, colours[2].Slot, colours[2].Hits));
                for (int k = 0; k < colours.Count; k++) Assert.AreEqual(HitLayer.SlotColour(colours[k].Slot), colours[k].Colour);
                const string Said = "The GNN's collisions: 1  ·  2  ·  rejected";
                Assert.AreEqual(Said, OutreachDisplay.CollisionsLine(frame));

                // under the class, the look's own lines or lines written before there were colours to say
                List<string> lines = OutreachDisplay.CaptionLines(display.Look, frame, EventQueue.Clock);
                int at = lines.IndexOf(ClassLine);
                Assert.GreaterOrEqual(at, 0, string.Join(" | ", lines));
                Assert.AreEqual(Said, lines[at + 1], string.Join(" | ", lines));
                var older = new OutreachLook { On = true, Lines = "{process}\n{reconstructed}\n{runevent}" };
                lines = OutreachDisplay.CaptionLines(older, frame, EventQueue.Clock);
                at = lines.IndexOf(ClassLine);
                Assert.GreaterOrEqual(at, 0, string.Join(" | ", lines));
                Assert.AreEqual(Said, lines[at + 1], string.Join(" | ", lines));
                Assert.IsFalse(OutreachDisplay.CaptionLines(new OutreachLook(), frame, EventQueue.Clock).Exists(line => line.Contains("collisions:")),
                    "a look that is off draws neither the colours nor its caption: nothing said of them");

                // what classifies, as the experiment's layout names it; none named: the reconstruction
                Verdict.Layout = Layout(classifier: "");
                lines = OutreachDisplay.CaptionLines(display.Look, frame, EventQueue.Clock);
                at = lines.IndexOf("Reconstructed as: dvcs (p = 0.80)");
                Assert.GreaterOrEqual(at, 0, string.Join(" | ", lines));
                Assert.AreEqual("The reconstruction's collisions: 1  ·  2  ·  rejected", lines[at + 1]);
                Verdict.Layout = Layout();

                // the third and later collisions share a colour
                Assert.AreEqual("The GNN's collisions: 1  ·  3+", OutreachDisplay.CollisionsLine(Segmented(1, 3, 5, -1)));
                Assert.AreEqual("The GNN's collisions: 1  ·  3", OutreachDisplay.CollisionsLine(Segmented(1, 3)));
                Assert.AreEqual(HitLayer.SlotColour(3), OutreachDisplay.CollisionColours(Segmented(1, 3, 5))[1].Colour);
                Assert.AreEqual(HitLayer.SlotColour(3), HitLayer.SlotColour(5));

                // the legend under the look: a colour for each, with its hits
                Type chip = typeof(EventsWindow).GetNestedType("Chip", BindingFlags.NonPublic);
                var chips = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(chip));
                typeof(EventsWindow).GetMethod("CollisionChips", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { frame, chips });
                var texts = new List<string>();
                foreach (object one in chips)
                {
                    texts.Add((string)chip.GetField("Text").GetValue(one));
                    Assert.IsTrue((bool)chip.GetField("Shown").GetValue(one));
                }
                CollectionAssert.AreEqual(new[] { "collision 1 3", "collision 2 2", "rejected 2" }, texts);

                // said only where the hits are drawn so: not with the reconstruction switched off, nor of a simulated event
                EventFilter.Current.Reconstruction = false;
                Assert.IsEmpty(OutreachDisplay.CollisionColours(frame));
                Assert.IsFalse(OutreachDisplay.CaptionLines(display.Look, frame, EventQueue.Clock).Exists(line => line.Contains("collisions:")));
                EventQueue.Push(Simulated(reconstruction: true));
                Assert.AreEqual(string.Empty, OutreachDisplay.CollisionsLine(EventQueue.Current), "a simulated event: what happened, its reconstruction not drawn");
                EventQueue.Push(Simulated());
                Assert.AreEqual(string.Empty, OutreachDisplay.CollisionsLine(EventQueue.Current));
                Assert.IsFalse(OutreachDisplay.CaptionLines(display.Look, EventQueue.Current, EventQueue.Clock).Exists(line => line.Contains("collisions:")));
            }
        }
    }
}
