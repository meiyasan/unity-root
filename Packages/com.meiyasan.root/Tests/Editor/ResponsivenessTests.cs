using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// What keeps the windows quick, kept right. The judgement of an event's reconstruction and the legend's counts are
    /// kept for each event, so that going back to one just seen works nothing out again, and are worked out again when
    /// what they were worked out with changes. A change said of the filter is counted. A text cut to its room is cut as
    /// before, once for the same text, style and room, and the texts kept are never more than a few hundred. The tracks'
    /// lists are kept from one build to the next, and a build draws the same whatever was built before it; the step
    /// markers never flare.
    /// </summary>
    public sealed class ResponsivenessTests
    {
        private static Particle Pion(Stage stage, double charge) => new Particle
        {
            Stage = stage, Collection = stage == Stage.Generator ? "MCParticles" : "Geant4", Pdg = charge > 0 ? 211 : -211, Charge = charge, Mass = 0.13957,
            Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1,
        };

        // A pion generated, two simulated (each a path and three hits), and a reconstruction held against them: a hit where
        // the first's first hit is, a hit where nothing is, a track linked to the first. Each call another event.
        private static Event Simulated()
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
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Id = 0, Position = new Vec3(10, 100, 0), Energy = 2e-4, Time = 0, Particle = -1 });
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRec", Id = 1, Position = new Vec3(-50, -50, -50), Energy = 4e-4, Time = 0, Particle = -1 });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "Tracks", QOverP = 1, FirstPoint = -1 });
            for (int k = 0; k < 2; k++)
                b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = "Tracks", Position = new Vec3(50 * k, 300, 0), Time = 30 + k, PathLength = 50 * k, Owner = new ItemRef(ItemKind.Track, 0) });
            b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, 0), To = new ItemRef(ItemKind.Particle, 1), Weight = 1 });
            return b.Build();
        }

        [Test]
        public void TheJudgementOfAReconstructionIsKeptForEachEventAndWorkedOutAgainWhenItsMeasuresChange()
        {
            double good = RecoQuality.GoodCm, far = RecoQuality.FarCm;
            using (new KeptSession())
                try
                {
                    Event a = Simulated(), b = Simulated();
                    Assert.IsFalse(RecoQuality.IsWorkedOut(a), "not asked yet");
                    RecoQuality ofA = RecoQuality.Of(a);
                    Assert.IsTrue(ofA.Compared, "a reconstruction held against its simulation");
                    Assert.IsTrue(RecoQuality.IsWorkedOut(a));
                    RecoQuality ofB = RecoQuality.Of(b);
                    Assert.AreNotSame(ofA, ofB, "each event its own");
                    Assert.AreSame(ofA, RecoQuality.Of(a), "going back to an event just seen works nothing out again");
                    Assert.AreSame(ofB, RecoQuality.Of(b));

                    // other distances: judged again, and kept again
                    RecoQuality.GoodCm = good + 1.0;
                    Assert.IsFalse(RecoQuality.IsWorkedOut(a));
                    RecoQuality again = RecoQuality.Of(a);
                    Assert.AreNotSame(ofA, again, "judged again with other distances");
                    Assert.AreSame(again, RecoQuality.Of(a));
                    RecoQuality.GoodCm = good;

                    // the experiment says otherwise of its collections: every event judged again
                    RecoQuality kept = RecoQuality.Of(b);
                    CollectionRoles.RoleOf = name => CollectionRole.Own;
                    Assert.IsFalse(RecoQuality.IsWorkedOut(b), "forgotten when the roles change");
                    Assert.AreNotSame(kept, RecoQuality.Of(b));
                }
                finally
                {
                    RecoQuality.GoodCm = good;
                    RecoQuality.FarCm = far;
                }
        }

        [Test]
        public void TheLegendsCountsAreKeptForEachEvent()
        {
            using (new KeptSession())
            {
                Event a = Simulated(), b = Simulated();
                EventFilter filter = EventFilter.Current;
                LegendCounts ofA = LegendCounts.Of(a, filter);
                LegendCounts ofB = LegendCounts.Of(b, filter);
                Assert.AreNotSame(ofA, ofB);
                Assert.AreSame(ofA, LegendCounts.Of(a, filter), "going back to an event just seen counts nothing again");
                Assert.AreEqual(1, ofA.Hits(Reconstructed.Good), "the hit where the pion's is");
                Assert.AreEqual(1, ofA.Hits(Reconstructed.Wrong), "the hit where nothing is");

                // a collection switched off: counted again, without it
                filter.HiddenCollections.Add("TrackerRec");
                LegendCounts without = LegendCounts.Of(a, filter);
                Assert.AreNotSame(ofA, without);
                Assert.AreEqual(0, without.Hits(Reconstructed.Good));
                Assert.AreSame(without, LegendCounts.Of(a, filter), "and kept so");
            }
        }

        [Test]
        public void AChangeSaidOfTheFilterIsCounted()
        {
            using (new KeptSession())
            {
                long before = EventFilter.Changes;
                EventFilter.NotifyChanged();
                Assert.AreEqual(before + 1, EventFilter.Changes, "edited in place and said");
                EventFilter.Current = new EventFilter();
                Assert.AreEqual(before + 2, EventFilter.Changes, "another put in its place");
                EventFilter.Current.Positive = false;
                Assert.AreEqual(before + 2, EventFilter.Changes, "a field set without a word is not counted");
            }
        }

        // A style of a font of its own (the editor's skin is not needed to measure with it), and how wide a text is in it.
        private static GUIStyle Style(int size)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Assume.That(font, Is.Not.Null, "the built-in font");
            return new GUIStyle { font = font, fontSize = size, wordWrap = false, clipping = TextClipping.Clip };
        }

        private static float Width(string text, GUIStyle style) => style.CalcSize(new GUIContent(text)).x;

        [Test]
        public void ATextCutToItsRoomIsCutAsBeforeAndOnceForTheSameRoom()
        {
            const string text = "No file chosen for the step: pick one under Files, then run the steps again from here.";
            GUIStyle style = Style(12);
            float whole = Width(text, style);
            Assert.That(whole, Is.GreaterThan(100f), "measured");

            // in its room as it is
            Assert.AreEqual(text, PanelStyle.CutAtEnd(text, style, whole + 1f));
            Assert.AreEqual(text, PanelStyle.Elided(text, style, whole + 1f));
            Assert.AreEqual(string.Empty, PanelStyle.CutAtEnd(null, style, 50f));

            // cut at its end: its beginning, "…", within the room; the most of it that fits
            float room = whole / 2f;
            string cut = PanelStyle.CutAtEnd(text, style, room);
            Assert.That(cut, Does.EndWith("…"));
            Assert.That(text, Does.StartWith(cut.Substring(0, cut.Length - 1).TrimEnd()));
            Assert.That(Width(cut, style), Is.LessThanOrEqualTo(room));
            // as it was cut before it was kept: the most of its beginning that fits with "…"
            string most = "…";
            for (int k = 0; k < text.Length; k++)
            {
                string tried = text.Substring(0, k).TrimEnd() + "…";
                if (Width(tried, style) <= room) most = tried;
            }
            Assert.AreEqual(most, cut);
            Assert.AreSame(cut, PanelStyle.CutAtEnd(text, style, room), "the same text in the same style and room: cut once");

            // cut in its middle: both its ends
            string elided = PanelStyle.Elided(text, style, room);
            Assert.That(elided, Does.Contain("…"));
            Assert.That(elided, Does.StartWith(text.Substring(0, 3)));
            Assert.That(elided, Does.EndWith(text.Substring(text.Length - 3)));
            Assert.That(Width(elided, style), Is.LessThanOrEqualTo(room));
            Assert.AreSame(elided, PanelStyle.Elided(text, style, room));
            string kept = PanelStyle.Elided(text, style, room, true);
            Assert.That(kept, Does.StartWith("…"), "its end kept");
            Assert.That(kept, Does.EndWith(text.Substring(text.Length - 5)));

            // the style made larger in place: measured again
            style.fontSize = 24;
            string larger = PanelStyle.CutAtEnd(text, style, room);
            Assert.That(larger.Length, Is.LessThan(cut.Length), "a larger font keeps less of it");
            Assert.That(Width(larger, style), Is.LessThanOrEqualTo(room));
        }

        [Test]
        public void TheTextsCutAreNeverMoreThanAFewHundred()
        {
            const string text = "A status line that is cut to the room its row leaves, at every width a window is resized through.";
            GUIStyle style = Style(12);
            for (int k = 0; k < 1000; k++) PanelStyle.CutAtEnd(text, style, 40f + 0.25f * k);
            Assert.That(PanelStyle.CutKept, Is.LessThanOrEqualTo(512));
            Assert.That(PanelStyle.CutKept, Is.GreaterThan(0));
        }

        // The lines drawn of the event shown: how many vertices, their places, and how many indices.
        private static (int Vertices, Vector3[] Places, uint Indices) Lines(GameObject host)
        {
            Mesh mesh = host.transform.Find("Tracks (generated)").GetComponent<MeshFilter>().sharedMesh;
            return (mesh.vertexCount, mesh.vertices, mesh.GetIndexCount(0));
        }

        private static Material Markers(GameObject host)
        {
            foreach (MeshRenderer r in host.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null && r.sharedMaterial.name == "Step markers") return r.sharedMaterial;
            Assert.Fail("no step markers drawn");
            return null;
        }

        [Test]
        public void ABuildOfTheTracksDrawsTheSameWhateverWasBuiltBeforeItAndTheMarkersNeverFlare()
        {
            // the stages told apart, every colour of the legend drawn, nothing picked: given back after
            bool stages = StageColours.On, missed = StageColours.ShowMissed;
            bool[] shown = new bool[6], shownSegmented = new bool[4];
            for (int q = 0; q < shown.Length; q++) shown[q] = StageColours.Shows((Reconstructed)q);
            for (int j = 0; j < shownSegmented.Length; j++) shownSegmented[j] = StageColours.Shows((Segmented)j);
            int picked = EventSelection.Particle;
            var host = new GameObject("RootView test track lists") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                using (new KeptSession())
                {
                    StageColours.On = true;
                    StageColours.ShowAll();
                    StageColours.ShowMissed = true;
                    EventSelection.Particle = -1;
                    StageColours.Lit = 0;
                    ParticleStyleTable.Current.StepMarkers = true;
                    host.AddComponent<TrackLayer>();
                    Event a = Simulated(), b = Simulated();
                    EventQueue.Push(a);
                    var first = Lines(host);
                    Assert.AreEqual(12, first.Vertices, "three lines of two points, two vertices a point");
                    Assert.AreEqual(18u, first.Indices, "six for each segment");

                    // the reconstruction lit: the simulation's lines grey, drawn first (their indices apart), as many
                    StageColours.Lit = 1 << (int)Stage.Reconstruction;
                    Assert.AreEqual(first.Indices, Lines(host).Indices, "the same lines, in another order");
                    StageColours.Lit = 0;
                    var after = Lines(host);
                    Assert.AreEqual(first.Vertices, after.Vertices, "nothing left of the build before");
                    Assert.AreEqual(first.Indices, after.Indices);
                    CollectionAssert.AreEqual(first.Places, after.Places);

                    // another event, then this one again: as it was
                    EventQueue.Push(b);
                    EventQueue.Push(a);
                    var again = Lines(host);
                    Assert.AreEqual(first.Vertices, again.Vertices);
                    Assert.AreEqual(first.Indices, again.Indices);
                    CollectionAssert.AreEqual(first.Places, again.Places);

                    // a marker exactly at the clock is not flared: the hit shader flares nothing at 0
                    EventQueue.SetClock(10);
                    Assert.AreEqual(0f, Markers(host).GetFloat("_RVHitFlare"));
                    EventQueue.SetClock(a.TimeMax);
                    Assert.AreEqual(0f, Markers(host).GetFloat("_RVHitFlare"));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                EventSelection.Particle = picked;
                for (int q = 0; q < shown.Length; q++) StageColours.Show((Reconstructed)q, shown[q]);
                for (int j = 0; j < shownSegmented.Length; j++) StageColours.Show((Segmented)j, shownSegmented[j]);
                StageColours.ShowMissed = missed;
                StageColours.On = stages;
            }
        }
    }
}
