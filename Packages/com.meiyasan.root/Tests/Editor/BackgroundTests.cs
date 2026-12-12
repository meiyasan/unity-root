using System;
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
    /// What was merged into an event from other sources — its background: beam gas, synchrotron radiation, other
    /// collisions (<see cref="Particle.Source"/>) — left out and drawn again by one switch (Show's Background, the
    /// legend's chip: <see cref="StageColours.ShowBackground"/>), whether the stages are told apart by colour or not,
    /// and highlighted on its own (<see cref="StageColours.HighlightBackground"/>): in its colour, everything else grey
    /// and faint, the caption saying so. Both are offered only where the event holds known background: a fired Geant4
    /// event holds none, and is shown meanwhile as by default. The stage's highlight keeps its meaning: a stage chosen,
    /// or none, lets the background's go.
    /// </summary>
    public sealed class BackgroundTests
    {
        private static readonly Vec3 Vertex = new Vec3(0.5, -0.2, 3.0);
        // where the event's own pion left its hit, and the background's electron its own; each reconstructed where it is
        private static readonly Vec3 OwnPlace = new Vec3(100, 0, 50), MergedPlace = new Vec3(0, 40, -300);
        // the background comes late: its path from 300 ns, its hits at 301 and 302 ns (the event's own from 10 ns, at 11 and 12)
        private const float BackgroundFrom = 299f;

        private static Particle Simulated(int pdg, double charge, double mass, Vec3 momentum, double time, byte source) => new Particle
        {
            Stage = Stage.Simulation, Collection = "MCParticles", Pdg = pdg, Charge = charge, Mass = mass,
            Status = ParticleStatus.Primary, Vertex = Vertex, Momentum = momentum, Time = time, Parent = -1, Source = source,
        };

        // A path of two points from the vertex, from a time on.
        private static void Path(EventBuilder b, int particle, double from)
        {
            for (int k = 0; k < 2; k++)
                b.Add(new TrackPoint
                {
                    Stage = Stage.Simulation, Collection = "MCParticles", Position = Vertex + new Vec3(100 * k, 10 * particle, 50 * k),
                    Time = from + k, PathLength = 110 * k, Owner = new ItemRef(ItemKind.Particle, particle),
                });
        }

        // An event with background merged into it, as a merged file holds it: the collision's pion, simulated, its path
        // from 10 ns and its hit in the tracker; an electron of the background (from source 1), its path from 300 ns and
        // its hit; and, reconstructed, a hit where each of the two is. merged false: the electron is the event's own,
        // nothing is known to be background. segmented: the reconstruction's segmentation into collisions too, both hits
        // in the first (read with SegmentationLayout).
        private static Event Merged(bool merged = true, bool reconstructed = true, bool segmented = false)
        {
            var b = new EventBuilder();
            int pion = b.Add(Simulated(211, 1, 0.13957, new Vec3(1, 0, 0.5), 0, 0));
            int electron = b.Add(Simulated(11, -1, 0.000511, new Vec3(0, 0.5, -3), 300, merged ? (byte)1 : (byte)0));
            Path(b, pion, 10);
            Path(b, electron, 300);
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 0, Position = OwnPlace, Energy = 1e-4, Time = 11, Particle = pion });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 1, Position = MergedPlace, Energy = 1e-4, Time = 301, Particle = electron });
            if (reconstructed)
            {
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = 0, Position = OwnPlace, Energy = 1e-4, Time = 12, Particle = -1 });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerHits", Id = 1, Position = MergedPlace, Energy = 1e-4, Time = 302, Particle = -1 });
            }
            var header = new EventHeader { Source = merged ? "merged.root" : "Geant4 (RootView)", Entry = 1, Number = 1 };
            if (segmented)
                header.Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn
                    {
                        Collection = "Segmentation", Field = "slot", Values = new double[] { 1, 1 },
                        Of = new[] { new ItemKey(ItemKind.Hit, "TrackerHits", 0), new ItemKey(ItemKind.Hit, "TrackerHits", 1) },
                    },
                });
            b.Header = header;
            return b.Build();
        }

        // A fired Geant4 event: the same particles and their hits, simulated, nothing reconstructed, nothing known to be background.
        private static Event Fired() => Merged(merged: false, reconstructed: false);

        // How the segmentation of Merged(segmented: true) is read.
        private static VerdictLayout SegmentationLayout() => new VerdictLayout { SegmentationCollection = "Segmentation", SlotField = "slot" };

        // Whether a hit of Merged is the background's: its simulated hit, and the one reconstructed of it alone.
        private static bool OfBackground(Event e, int hit) => e.Hits.Time[hit] > BackgroundFrom;

        // ---- offered, and its own highlight (no engine) ----

        [Test]
        public void TheBackgroundIsOfferedOnlyWhereTheEventHoldsSomeAndItsHighlightIsItsOwn()
        {
            Stage? highlight = StageColours.Highlight;
            bool highlightBackground = StageColours.HighlightBackground, showBackground = StageColours.ShowBackground;
            bool segmentationOn = StageColours.SegmentationOn;
            VerdictLayout layout = Verdict.Layout;
            try
            {
                Verdict.Layout = SegmentationLayout();
                StageColours.SegmentationOn = true;
                var shows = new EventFilter();
                Event merged = Merged(segmented: true), fired = Fired();

                // offered where the event holds known background: what every place offering the switch and the highlight asks
                Assert.IsTrue(StageColours.HasBackground(merged), "a merged event: its background known");
                Assert.IsFalse(StageColours.HasBackground(fired), "a fired Geant4 event: nothing known to be background, neither offered");
                Assert.IsFalse(StageColours.HasBackground(Merged(merged: false)), "reconstructed too, nothing merged");
                Assert.IsFalse(StageColours.HasBackground(Event.Empty));
                Assert.IsFalse(StageColours.HasBackground(null));
                Assert.IsFalse(string.IsNullOrEmpty(StageColours.NoBackgroundTip), "and why not, for the tooltip");

                // highlighted: its own state; no stage is highlighted beside it, and the background, left out, is drawn
                StageColours.Highlight = Stage.Reconstruction;
                Assert.IsNotNull(StageColours.SegmentationOf(merged, StageColours.HighlightOf(merged, shows)), "the reconstruction highlighted: its segmentation's colours");
                StageColours.ShowBackground = false;
                StageColours.HighlightBackground = true;
                Assert.IsTrue(StageColours.HighlightBackground);
                Assert.IsNull(StageColours.Highlight, "no stage highlighted beside the background");
                Assert.IsNull(EventFilter.StageHighlighted, "nor for the filter");
                Assert.IsTrue(StageColours.ShowBackground, "what is highlighted is drawn");
                Assert.IsTrue(StageColours.BackgroundHighlightedIn(merged));
                Assert.IsNull(StageColours.HighlightOf(merged, shows), "no stage of the merged event highlighted: its background is");
                Assert.IsNull(StageColours.HighlightPickedFor(merged), "nor picked for it");
                Assert.IsNull(StageColours.SegmentationOf(merged, StageColours.HighlightOf(merged, shows)), "the reconstruction grey under it, not in its collisions' colours");

                // an event that holds none, meanwhile: shown as by default, by its latest stage
                Assert.IsFalse(StageColours.BackgroundHighlightedIn(fired));
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(fired, shows), "a fired Geant4 event: its simulation, its latest stage");
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(Merged(merged: false), shows), "nothing merged, reconstructed: its reconstruction");
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightPickedFor(fired),
                    "picked for it: the reconstruction, the default, which an event read is shown by (switched on where it holds one and the filter hides it)");

                // the background left out afterwards: the highlight kept, the merged event shown by its latest stage meanwhile
                StageColours.ShowBackground = false;
                Assert.IsTrue(StageColours.HighlightBackground, "kept, for when the background is drawn again");
                Assert.IsFalse(StageColours.BackgroundHighlightedIn(merged));
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(merged, shows));
                StageColours.HighlightBackground = true;
                Assert.IsTrue(StageColours.ShowBackground, "highlighted again: drawn again");
                Assert.IsTrue(StageColours.BackgroundHighlightedIn(merged));

                // a stage chosen lets it go, and the stage is highlighted as before
                StageColours.Highlight = Stage.Simulation;
                Assert.IsFalse(StageColours.HighlightBackground, "a stage chosen: the background no longer highlighted");
                Assert.AreEqual(Stage.Simulation, StageColours.Highlight);
                Assert.AreEqual(Stage.Simulation, EventFilter.StageHighlighted);
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(merged, shows));
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightPickedFor(merged), "the stage picked, for every event");
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightPickedFor(fired));
                Assert.IsFalse(StageColours.BackgroundHighlightedIn(merged));

                // none chosen lets it go too (none was the stage's highlight meanwhile): every stage in its own colours
                StageColours.HighlightBackground = true;
                StageColours.Highlight = null;
                Assert.IsFalse(StageColours.HighlightBackground, "none chosen: the background no longer highlighted");
                Assert.IsNull(StageColours.HighlightOf(merged, shows));
                Assert.IsNull(StageColours.HighlightPickedFor(fired), "nothing picked, for any event");
                Assert.IsNotNull(StageColours.SegmentationOf(merged, StageColours.HighlightOf(merged, shows)), "the segmentation's colours again");

                // let go of by hand: nothing highlighted, the stage's highlight none as it was
                StageColours.HighlightBackground = true;
                StageColours.HighlightBackground = false;
                Assert.IsFalse(StageColours.BackgroundHighlightedIn(merged));
                Assert.IsNull(StageColours.Highlight);
            }
            finally
            {
                StageColours.Highlight = highlight;
                if (highlightBackground) StageColours.HighlightBackground = true;
                StageColours.ShowBackground = showBackground;
                StageColours.SegmentationOn = segmentationOn;
                Verdict.Layout = layout;
            }
        }

        [Test]
        public void AnEventReadWithTheBackgroundHighlightedAndNoneInItIsShownByItsReconstructionAsByDefault()
        {
            // An event builder's frame that marks nothing as background, read while the filter is left at the generator and
            // the simulation (by a Geant4 event shown before): as with the default highlight, its reconstruction is shown
            // again and highlights it (what PodioTools does for each event shown). With background in it, the background is
            // highlighted, and the stages stay as they were.
            using (new KeptSession())
            {
                StageColours.HighlightBackground = true;
                Event frame = Merged(merged: false), merged = Merged();
                EventFilter.Current.Reconstruction = false;
                PodioTools.ShowHighlightHeld(frame);
                Assert.IsTrue(EventFilter.Current.Reconstruction, "the frame's reconstruction shown again");
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(frame), "and it highlighted, the latest stage the frame holds");

                EventFilter.Current.Reconstruction = false;
                PodioTools.ShowHighlightHeld(merged);
                Assert.IsFalse(EventFilter.Current.Reconstruction, "a merged event: its background highlighted, the stages left as they were");
                Assert.IsTrue(StageColours.BackgroundHighlightedIn(merged));
            }
        }

        // ---- drawn ----

        // The session and what the picture is decided by, as the tests want them — the stages told apart, every colour of
        // the legend drawn, no classifier's layout, no ground truth of statuses, nothing picked, the reconstruction
        // highlighted (the default) — all given back; a host for the layers.
        private sealed class Shown : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly VerdictLayout layout = Verdict.Layout;
            private readonly GeneratorStatusCode code = Truth.Code;
            private readonly Func<string, bool> noise = RecoQuality.NoiseIn;
            private readonly int picked = EventSelection.Particle;
            private readonly bool stages = StageColours.On, missed = StageColours.ShowMissed;
            private readonly Reconstructed[] qualities = (Reconstructed[])Enum.GetValues(typeof(Reconstructed));
            private readonly Segmented[] judgements = (Segmented[])Enum.GetValues(typeof(Segmented));
            private readonly bool[] shownQualities, shownJudgements;
            public readonly GameObject Host = new GameObject("RootView test background") { hideFlags = HideFlags.HideAndDontSave };

            public Shown()
            {
                shownQualities = Array.ConvertAll(qualities, q => StageColours.Shows(q));
                shownJudgements = Array.ConvertAll(judgements, j => StageColours.Shows(j));
                StageColours.On = true;
                StageColours.ShowAll();
                Verdict.Layout = null;
                Truth.Code = null;
                RecoQuality.NoiseIn = null;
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

            public TrackLayer Tracks() => Host.AddComponent<TrackLayer>();

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Host);
                EventSelection.Particle = picked;
                RecoQuality.NoiseIn = noise;
                Truth.Code = code;
                Verdict.Layout = layout;
                for (int q = 0; q < qualities.Length; q++) StageColours.Show(qualities[q], shownQualities[q]);
                for (int j = 0; j < judgements.Length; j++) StageColours.Show(judgements[j], shownJudgements[j]);
                StageColours.ShowMissed = missed;
                StageColours.On = stages;
                session.Dispose();
            }
        }

        private static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        private static bool Faint(Color c) => Same(c, StageColours.Faint) && c.a <= StageColours.FaintOpacity + 1e-4f;

        private static Mesh MeshNamed(GameObject host, string name)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == name) return f.sharedMesh;
            Assert.Fail("nothing drawn as " + name);
            return null;
        }

        // Each hit's colour, in the event's order (its four corners carry the one), every hit drawn.
        private static Color[] Colours(GameObject host)
        {
            Color[] corners = MeshNamed(host, "Hits").colors;
            var hits = new Color[corners.Length / 4];
            for (int i = 0; i < hits.Length; i++) hits[i] = corners[4 * i];
            return hits;
        }

        // The colour of every corner of the paths drawn, by the time it carries.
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

        [Test]
        public void TheSwitchLeavesTheBackgroundOutAndDrawsItAgainTheStagesToldApartOrNot()
        {
            using (var shown = new Shown())
            {
                HitLayer hits = shown.Hits();
                TrackLayer tracks = shown.Tracks();
                Event merged = Merged();
                EventQueue.Push(merged);
                Assert.IsTrue(StageColours.HasBackground(merged), "a merged event: the switch offered");
                for (int i = 0; i < merged.Hits.Count; i++)
                    if (merged.Hits.Stage[i] == Stage.Reconstruction)
                        Assert.AreEqual(OfBackground(merged, i), RecoQuality.Of(merged).OfHit(i) == Reconstructed.Background,
                            "hit " + i + ": what was reconstructed of the background alone stands for it, and only that");

                foreach (bool stages in new[] { true, false })
                {
                    StageColours.On = stages;
                    string said = stages ? "the stages told apart" : "the stages not told apart";
                    Assert.IsTrue(StageColours.ShowBackground);
                    Assert.AreEqual(merged.Hits.Count, hits.Hits, said + ": every hit drawn");
                    Assert.AreEqual(2, tracks.Tracks, said + ": both paths drawn");
                    Assert.IsTrue(TrackCorners(shown.Host).Exists(c => c.Time > BackgroundFrom), said + ": the background's among them");

                    StageColours.ShowBackground = false;
                    Assert.AreEqual(merged.Hits.Count - 2, hits.Hits, said + ": the background's simulated hit, and the one reconstructed of it alone, left out");
                    Assert.AreEqual(1, tracks.Tracks, said + ": its path too");
                    Assert.AreEqual(1, tracks.Hidden, said + ": counted as left out");
                    List<(float Time, Color Colour)> corners = TrackCorners(shown.Host);
                    Assert.IsFalse(corners.Exists(c => c.Time > BackgroundFrom), said + ": nothing of the background's path");
                    Assert.IsTrue(corners.Exists(c => c.Time < BackgroundFrom), said + ": the event's own path still drawn");

                    StageColours.ShowBackground = true;
                    Assert.AreEqual(merged.Hits.Count, hits.Hits, said + ": drawn again");
                    Assert.AreEqual(2, tracks.Tracks, said + ": its path too");
                }
            }
        }

        [Test]
        public void TheParticlesTableLeavesTheBackgroundOutAsTheSceneDoesTheStagesToldApartOrNot()
        {
            // The table's own rule (Viewer > Particles & hits): greyed, or not listed with Drawn only, is what the scene
            // leaves out of what it draws (the test above): with the stages told apart or not, the background's particle.
            MethodInfo leavesOut = typeof(EventBrowserWindow).GetMethod("LegendLeavesOut", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(leavesOut, "what the table asks of a particle");
            bool stages = StageColours.On, showBackground = StageColours.ShowBackground, missed = StageColours.ShowMissed;
            try
            {
                Event merged = Merged();
                const int own = 0, ofBackground = 1; // the event's pion, the background's electron
                Assert.IsTrue(merged.Particles.IsBackground(ofBackground) && !merged.Particles.IsBackground(own));
                StageColours.ShowMissed = true;
                foreach (bool on in new[] { true, false })
                {
                    StageColours.On = on;
                    RecoQuality quality = on ? RecoQuality.Of(merged) : null; // as the table has it
                    bool LeftOut(int i) => (bool)leavesOut.Invoke(null, new object[] { merged, i, quality });
                    string said = on ? "the stages told apart" : "the stages not told apart";
                    StageColours.ShowBackground = true;
                    Assert.IsFalse(LeftOut(own) || LeftOut(ofBackground), said + ": both drawn, both listed");
                    StageColours.ShowBackground = false;
                    Assert.IsTrue(LeftOut(ofBackground), said + ": the background's left out, as its path is");
                    Assert.IsFalse(LeftOut(own), said + ": the event's own drawn");
                }
            }
            finally
            {
                StageColours.On = stages;
                StageColours.ShowBackground = showBackground;
                StageColours.ShowMissed = missed;
            }
        }

        [Test]
        public void HighlightedTheBackgroundIsInItsColourAndEverythingElseGreyAndFaint()
        {
            using (var shown = new Shown())
            {
                shown.Hits();
                shown.Tracks();
                Event merged = Merged();
                EventQueue.Push(merged);
                Assert.AreEqual(Stage.Reconstruction, StageColours.HighlightOf(merged), "the default: its latest stage");

                StageColours.ShowBackground = false; // left out before: highlighted, drawn
                StageColours.HighlightBackground = true;
                Assert.IsTrue(StageColours.ShowBackground, "what is highlighted is drawn");
                Assert.IsNull(StageColours.Highlight, "no stage highlighted beside it");
                Assert.IsTrue(StageColours.BackgroundHighlightedIn(merged));
                Assert.AreEqual(OutreachDisplay.BackgroundHighlighted, OutreachDisplay.StageDescription(merged), "the caption says what is highlighted");

                foreach (bool stages in new[] { true, false })
                {
                    StageColours.On = stages;
                    string said = stages ? "the stages told apart" : "the stages not told apart";
                    Color[] colours = Colours(shown.Host);
                    Assert.AreEqual(merged.Hits.Count, colours.Length, said + ": every hit drawn");
                    int lit = 0;
                    for (int i = 0; i < colours.Length; i++)
                    {
                        if (OfBackground(merged, i))
                        {
                            Assert.That(Same(colours[i], StageColours.Background) && !Faint(colours[i]), said + ", hit " + i + ", the background's: in its colour: " + colours[i]);
                            lit++;
                        }
                        else Assert.That(Faint(colours[i]), said + ", hit " + i + ", the event's own: grey and faint: " + colours[i]);
                    }
                    Assert.AreEqual(2, lit, said + ": the background's simulated hit and the one reconstructed of it alone lit, nothing else");
                    List<(float Time, Color Colour)> corners = TrackCorners(shown.Host);
                    Assert.IsTrue(corners.Exists(c => c.Time > BackgroundFrom) && corners.Exists(c => c.Time < BackgroundFrom), said + ": both paths drawn");
                    foreach ((float time, Color colour) in corners)
                    {
                        if (time > BackgroundFrom) Assert.That(Same(colour, StageColours.Background) && !Faint(colour), said + ", the background's path: in its colour: " + colour);
                        else Assert.That(Faint(colour), said + ", the event's own path: grey and faint: " + colour);
                    }
                    Mesh trackMesh = MeshNamed(shown.Host, "Tracks");
                    Assert.That(Faint(trackMesh.colors[trackMesh.triangles[0]]), said + ": what is grey drawn first, under the background");
                }

                // a stage chosen lets it go: under the simulation, the background grey with the rest of what is not simulated
                StageColours.On = true;
                StageColours.Highlight = Stage.Simulation;
                Assert.IsFalse(StageColours.HighlightBackground);
                Assert.AreNotEqual(OutreachDisplay.BackgroundHighlighted, OutreachDisplay.StageDescription(merged));
                Color[] under = Colours(shown.Host);
                for (int i = 0; i < under.Length; i++)
                {
                    bool own = merged.Hits.Stage[i] == Stage.Simulation && !OfBackground(merged, i);
                    Assert.AreEqual(!own, Faint(under[i]), "under the simulation, hit " + i + ": " + under[i]);
                }

                // highlighted again, then none chosen: let go of, every stage in its own colours, the background in its own
                StageColours.HighlightBackground = true;
                StageColours.Highlight = null;
                Assert.IsFalse(StageColours.HighlightBackground);
                Color[] plain = Colours(shown.Host);
                for (int i = 0; i < plain.Length; i++)
                    Assert.IsFalse(Faint(plain[i]), "nothing highlighted, hit " + i + ": " + plain[i]);
                foreach ((float time, Color colour) in TrackCorners(shown.Host))
                    if (time > BackgroundFrom) Assert.That(Same(colour, StageColours.Background), "the background's path in its own colour: " + colour);
            }
        }

        [Test]
        public void WithNothingKnownToBeBackgroundNeitherIsOfferedAndTheEventIsShownAsByDefault()
        {
            using (var shown = new Shown())
            {
                HitLayer hits = shown.Hits();
                Event fired = Fired();
                EventQueue.Push(fired);
                Assert.IsFalse(StageColours.HasBackground(fired), "a fired Geant4 event: neither the switch nor the highlight offered");
                Assert.IsFalse(StageColours.HasBackground(EventQueue.Current), "for the event shown");

                // the background highlighted for another event: this one shown by its latest stage meanwhile
                StageColours.HighlightBackground = true;
                Assert.IsFalse(StageColours.BackgroundHighlightedIn(fired));
                Assert.AreEqual(Stage.Simulation, StageColours.HighlightOf(fired), "its latest stage, as by default");
                Assert.AreNotEqual(OutreachDisplay.BackgroundHighlighted, OutreachDisplay.StageDescription(fired));
                Color[] colours = Colours(shown.Host);
                Assert.AreEqual(fired.Hits.Count, colours.Length);
                foreach (Color colour in colours) Assert.IsFalse(Faint(colour), "its simulation in its colours: " + colour);

                // the switch off: nothing of it to leave out
                StageColours.ShowBackground = false;
                Assert.AreEqual(fired.Hits.Count, hits.Hits, "every hit drawn: none is background");

                // a merged event shown next: the background highlighted in it, once drawn again
                StageColours.HighlightBackground = true;
                Event merged = Merged();
                EventQueue.Push(merged);
                Assert.IsTrue(StageColours.HasBackground(merged));
                Assert.IsTrue(StageColours.BackgroundHighlightedIn(merged));
                Assert.IsNull(StageColours.HighlightOf(merged));
            }
        }
    }
}
