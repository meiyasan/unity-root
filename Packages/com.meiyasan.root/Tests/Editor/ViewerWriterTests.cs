using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Tests
{
    /// <summary>
    /// The two windows, ROOT Viewer and ROOT Writer: every section is a place the texts can name, a layout
    /// saved with the windows they replaced comes back as the Viewer, Compact and Expand do what they say,
    /// the eyes are the switches they show, Show all can be taken back, and an event is counted the same
    /// everywhere, within its own list.
    /// </summary>
    public class ViewerWriterTests
    {
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        private const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;

        private static GUIContent[] SectionsOf(RootViewWindow window) =>
            (GUIContent[])window.GetType().GetProperty("Sections", Hidden).GetValue(window);

        [Test]
        public void EveryViewerSectionIsAPlace()
        {
            var titles = new HashSet<string>();
            var window = ScriptableObject.CreateInstance<RootWindow>();
            try
            {
                GUIContent[] names = SectionsOf(window);
                Assert.That(names.Length, Is.EqualTo(Enum.GetValues(typeof(RootWindow.Section)).Length), "a title for every section");
                foreach (GUIContent name in names) titles.Add(name.text);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
            }
            var places = new HashSet<string>();
            foreach (FieldInfo place in typeof(Where).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!place.IsLiteral) continue;
                string said = (string)place.GetRawConstantValue();
                if (said.StartsWith(Where.Viewer + " > ", StringComparison.Ordinal)) places.Add(said.Substring((Where.Viewer + " > ").Length));
            }
            Assert.That(places, Is.EquivalentTo(titles), "a place named for every section of the Viewer, and a section for every place");
        }

        [Test]
        public void OldLayoutsComeBackAsTheViewer()
        {
            // Event Display: Setup, Event, Filter, Style, Outreach
            var display = ScriptableObject.CreateInstance<EventDisplayWindow>();
            var geant4 = ScriptableObject.CreateInstance<Geant4Window>();
            try
            {
                PropertyInfo tab = typeof(EventDisplayWindow).GetProperty("Tab", Hidden), replacement = typeof(EventDisplayWindow).GetProperty("Replacement", Hidden);
                var expected = new[] { RootWindow.Section.Experiment, RootWindow.Section.Particles, RootWindow.Section.Filter, RootWindow.Section.Style, RootWindow.Section.Outreach };
                for (int i = 0; i < expected.Length; i++)
                {
                    tab.SetValue(display, i);
                    Assert.That(replacement.GetValue(display), Is.EqualTo(expected[i]), "Event Display's section " + i);
                }
                tab.SetValue(display, 99);
                Assert.That(replacement.GetValue(display), Is.EqualTo(RootWindow.Section.Outreach), "a section out of range: the last");

                // Geant4 Viewer: Events, Gun, Scoring, Simulation
                tab = typeof(Geant4Window).GetProperty("Tab", Hidden);
                replacement = typeof(Geant4Window).GetProperty("Replacement", Hidden);
                var fromGeant4 = new[] { RootWindow.Section.Events, RootWindow.Section.Gun, RootWindow.Section.Gun, RootWindow.Section.Geant4 };
                for (int i = 0; i < fromGeant4.Length; i++)
                {
                    tab.SetValue(geant4, i);
                    Assert.That(replacement.GetValue(geant4), Is.EqualTo(fromGeant4[i]), "Geant4 Viewer's section " + i);
                }
                // the saved field is the one the old windows had: Unity reads it back by its name
                Assert.That(typeof(EventDisplayWindow).GetField("tab", Hidden)?.GetCustomAttribute<SerializeField>(), Is.Not.Null);
                Assert.That(typeof(Geant4Window).GetField("tab", Hidden)?.GetCustomAttribute<SerializeField>(), Is.Not.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(display);
                UnityEngine.Object.DestroyImmediate(geant4);
            }
        }

        [Test]
        public void CompactAndExpand()
        {
            var window = ScriptableObject.CreateInstance<RootWindow>();
            try
            {
                int sections = SectionsOf(window).Length;
                FieldInfo playing = typeof(RootWindow).GetField("playingOpen", Hidden);
                window.SetExpanded((int)RootWindow.Section.Style, true);
                window.SectionShown = (int)RootWindow.Section.Gun;
                playing.SetValue(window, true);
                Assert.That(window.SectionExpanded((int)RootWindow.Section.Style));
                Assert.That(window.SectionOpen((int)RootWindow.Section.Gun));

                window.Compact();
                for (int i = 0; i < sections; i++)
                {
                    Assert.That(window.SectionOpen(i), Is.False, "folded: " + (RootWindow.Section)i);
                    Assert.That(window.SectionExpanded(i), Is.False, "at its everyday rows: " + (RootWindow.Section)i);
                }
                Assert.That(playing.GetValue(window), Is.False, "how events play, put away too");

                window.Expand();
                for (int i = 0; i < sections; i++)
                {
                    Assert.That(window.SectionOpen(i), Is.True, "open: " + (RootWindow.Section)i);
                    Assert.That(window.SectionExpanded(i), Is.False, "still at its everyday rows: " + (RootWindow.Section)i);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void RowsDrawnIsAllOutsideAWindow()
        {
            // the Inspector and the Scene view's panels draw the same pages whole
            Assert.That(RootViewWindow.Drawing, Is.EqualTo(RootViewWindow.RowsDrawn.All));
            Assert.That(RootViewWindow.Everyday && RootViewWindow.More, Is.True);
        }

        [Test]
        public void TheEyeIsTheSwitchItShows()
        {
            var window = ScriptableObject.CreateInstance<RootWindow>();
            ToolchainSettings.SavedField field = FieldTools.Settings;
            bool shownBefore = field.Show;
            var hiddenBefore = new HashSet<string>(DetectorKinds.Hidden);
            FieldInfo eyeCopy = typeof(DetectorKinds).GetField("hiddenBefore", HiddenStatic); // what the user's eye would bring back
            object eyeCopyBefore = eyeCopy.GetValue(null);
            MethodInfo display = typeof(RootWindow).GetMethod("Display", Hidden), displayed = typeof(RootWindow).GetMethod("Displayed", Hidden);
            try
            {
                // the Outreach eye is the look's switch (not switched here: that changes the user's scene)
                OutreachDisplay outreach = OutreachTools.Current;
                Assert.That(displayed.Invoke(window, new object[] { (int)RootWindow.Section.Outreach }), Is.EqualTo(outreach != null ? outreach.Look.On : (bool?)null));

                if (field.Source != FieldSource.None)
                {
                    display.Invoke(window, new object[] { (int)RootWindow.Section.Field, false });
                    Assert.That(field.Show, Is.False, "the Field eye is the field's Shown switch");
                    Assert.That(displayed.Invoke(window, new object[] { (int)RootWindow.Section.Field }), Is.EqualTo(false));
                    display.Invoke(window, new object[] { (int)RootWindow.Section.Field, true });
                    Assert.That(field.Show, Is.True);
                }
                else Assert.That(displayed.Invoke(window, new object[] { (int)RootWindow.Section.Field }), Is.Null, "no field: no eye");

                // the whole detector hidden, then shown back as it was
                if (DetectorKinds.Tops.Count < 2) Assert.Inconclusive("No systems to hide.");
                DetectorKinds.Hidden.Clear();
                DetectorKinds.Hidden.Add(DetectorKinds.Tops[0]);
                display.Invoke(window, new object[] { (int)RootWindow.Section.Geometry, false }); // the eye, closed
                Assert.That(DetectorKinds.AllHidden, Is.True);
                display.Invoke(window, new object[] { (int)RootWindow.Section.Geometry, true });
                Assert.That(DetectorKinds.Hidden, Is.EquivalentTo(new[] { DetectorKinds.Tops[0] }), "the systems hidden before, and those alone");
            }
            finally
            {
                if (field.Show != shownBefore)
                {
                    field.Show = shownBefore;
                    FieldTools.ApplyLook();
                }
                DetectorKinds.Hidden.Clear();
                DetectorKinds.Hidden.UnionWith(hiddenBefore);
                eyeCopy.SetValue(null, eyeCopyBefore);
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        private static Physics.Event Read(long entry)
        {
            var b = new EventBuilder();
            b.Header = new EventHeader { Entry = entry, Source = "test.edm4hep.root" };
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            return b.Build();
        }

        private static Physics.Event Fired(long entry)
        {
            var b = new EventBuilder();
            b.Header = new EventHeader { Entry = entry, Source = "Particle gun" };
            b.Add(new Particle { Stage = Stage.Generator, Collection = ParticleGun.Collection, Pdg = -211, Charge = -1, Status = ParticleStatus.Primary, Momentum = new Vec3(0, 1, 0), Parent = -1 });
            return b.Build();
        }

        [Test]
        public void TheCounterIsTheSameEverywhere()
        {
            using (new KeptSession())
            {
                Assert.That(EventPlayer.SameList, Is.Not.Null, "the editor tells the read events from the fired ones");
                Assert.That(EventPlayer.ListWord, Is.Not.Null);
                EventPlayer.Listen();
                EventPlayer.Clear();
                EventPlayer.Add(Read(0));  // 0
                EventPlayer.Add(Fired(0)); // 1
                EventPlayer.Add(Read(1));  // 2
                EventPlayer.Add(Fired(1)); // 3
                EventPlayer.Add(Fired(2)); // 4
                EventPlayer.Show(3);
                Assert.That(EventPlayer.Counter, Is.EqualTo("2 of 3 fired"));
                Assert.That(RootView.Player.PlayControls.EventText, Is.EqualTo(EventPlayer.Counter), "the play panel and the HUD say the same");
                EventPlayer.Show(2);
                Assert.That(EventPlayer.Counter, Is.EqualTo("2 of 2 read"));
            }
        }

        [Test]
        public void SteppingStaysInItsGroup()
        {
            using (new KeptSession())
            {
                EventPlayer.Listen();
                EventPlayer.Clear();
                EventPlayer.Add(Fired(0)); // 0
                EventPlayer.Add(Read(0));  // 1
                EventPlayer.Add(Fired(1)); // 2
                EventPlayer.Add(Read(1));  // 3
                EventPlayer.Show(2);
                Assert.That(EventPlayer.Next());
                Assert.That(EventPlayer.Index, Is.EqualTo(0), "after the last fired, the first fired");
                EventPlayer.Show(3);
                Assert.That(EventPlayer.Next());
                Assert.That(EventPlayer.Index, Is.EqualTo(1), "after the last read, the first read");
                Assert.That(EventPlayer.Previous());
                Assert.That(EventPlayer.Index, Is.EqualTo(3));
            }
        }

        [Test]
        public void ShowAllThenBack()
        {
            MethodInfo showAll = typeof(EventsWindow).GetMethod("ShowEverything", HiddenStatic), back = typeof(EventsWindow).GetMethod("Back", HiddenStatic);
            PropertyInfo canGoBack = typeof(EventsWindow).GetProperty("CanGoBack", HiddenStatic);
            var qualities = (Reconstructed[])Enum.GetValues(typeof(Reconstructed));
            var shown = new bool[qualities.Length];
            for (int q = 0; q < qualities.Length; q++) shown[q] = StageColours.Shows(qualities[q]);
            var judgements = (Segmented[])Enum.GetValues(typeof(Segmented));
            var judgedShown = new bool[judgements.Length];
            for (int j = 0; j < judgements.Length; j++) judgedShown[j] = StageColours.Shows(judgements[j]);
            bool missedShown = StageColours.ShowMissed;
            FieldInfo backCopy = typeof(EventsWindow).GetField("beforeShowAll", HiddenStatic);
            object backBefore = backCopy.GetValue(null);
            using (new KeptSession())
            {
                try
                {
                    EventFilter.Current = new EventFilter { Positive = false };
                    StageColours.Show(Reconstructed.Good, false);
                    StageColours.Show(Segmented.Wrong, true);
                    StageColours.Show(Segmented.Right, false); // the segmented hits' colours too
                    EventDrawing.ShowTracks = false;

                    showAll.Invoke(null, null);
                    Assert.That(EventFilter.Current.IsOpen, Is.True, "nothing filtered out");
                    Assert.That(StageColours.AnyHidden, Is.False, "every colour of the legend");
                    Assert.That(StageColours.Shows(Segmented.Right), Is.True, "the judgement's colours too");
                    Assert.That(EventDrawing.ShowTracks, Is.True);
                    Assert.That(canGoBack.GetValue(null), Is.True);

                    back.Invoke(null, null);
                    Assert.That(EventFilter.Current.Positive, Is.False, "the filter as it was");
                    Assert.That(StageColours.Shows(Reconstructed.Good), Is.False, "the colour left out again");
                    Assert.That((StageColours.Shows(Segmented.Right), StageColours.Shows(Segmented.Wrong)), Is.EqualTo((false, true)), "the judgement's colour left out again, and that one alone");
                    Assert.That(EventDrawing.ShowTracks, Is.False);
                    Assert.That(canGoBack.GetValue(null), Is.False, "Back once");

                    // anything else changed after Show all: Back is gone
                    showAll.Invoke(null, null);
                    EventFilter.Current.Negative = false;
                    EventFilter.NotifyChanged();
                    Assert.That(canGoBack.GetValue(null), Is.False, "a change of the filter drops what Back would bring");
                    showAll.Invoke(null, null);
                    Assert.That(canGoBack.GetValue(null), Is.True);
                    StageColours.Show(Segmented.Wrong, false);
                    Assert.That(canGoBack.GetValue(null), Is.False, "so does a judgement's colour switched");
                }
                finally
                {
                    for (int q = 0; q < qualities.Length; q++) StageColours.Show(qualities[q], shown[q]);
                    for (int j = 0; j < judgements.Length; j++) StageColours.Show(judgements[j], judgedShown[j]);
                    StageColours.ShowMissed = missedShown;
                    backCopy.SetValue(null, backBefore);
                }
            }
        }

        [Test]
        public void ScoreSurfacesDefaultsOn()
        {
            // a setup saved before the choice was given fires as it did: its surfaces score
            var setup = JsonUtility.FromJson<EventTools.FireSetup>("{\"Pdg\":13,\"Count\":2,\"Simulate\":0}");
            Assert.That(setup.ScoreSurfaces, Is.True);
            Assert.That(new ParticleGun().Score, Is.True, "a gun scores its surfaces unless told not to");
        }
    }
}
