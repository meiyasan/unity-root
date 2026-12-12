using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;
using Object = UnityEngine.Object;

namespace RootView.Tests
{
    /// <summary>
    /// The package's tests run with no roles, no sampling fractions and no readout cells declared
    /// (<see cref="CollectionRoles"/>), whatever the open scene's experiment says of its collections: a filter of a test's
    /// own leaves nothing off at first, and a cell id is compared whole, as before there were roles. A test that wants
    /// them declares its own; the scene's are given back after the run (and its displays say theirs again:
    /// <see cref="SceneAsItWas"/>).
    /// </summary>
    [SetUpFixture]
    public sealed class NoRolesWhileTheTestsRun
    {
        private Func<string, CollectionRole> roles;
        private Func<string, double> fractions;
        private Func<string, ulong> masks;

        [OneTimeSetUp]
        public void LetGo()
        {
            roles = CollectionRoles.RoleOf;
            fractions = CollectionRoles.SamplingFractionOf;
            masks = CollectionRoles.ReadoutMaskOf;
            CollectionRoles.RoleOf = null;
            CollectionRoles.SamplingFractionOf = null;
            CollectionRoles.ReadoutMaskOf = null;
        }

        [OneTimeTearDown]
        public void GiveBack()
        {
            CollectionRoles.RoleOf = roles;
            CollectionRoles.SamplingFractionOf = fractions;
            CollectionRoles.ReadoutMaskOf = masks;
        }
    }

    /// <summary>
    /// What an experiment declares of its collections (<see cref="CollectionRoles"/>): nothing declared, every collection is
    /// its own; a step of the reconstruction or a repeat of what another collection holds is off at first, stays on once
    /// switched on, comes on with All on (in every event) and goes off again by its name or with All off; the lists count
    /// it and say what it is; a sampling fraction counts only within (0, 1]; a readout cell's bits are all of them unless
    /// declared; another declaration is told; and the experiment's display says its own while it is on.
    /// </summary>
    public sealed class CollectionRolesTests
    {
        // The declarations in use, given back after each test: a test starts from none.
        private Func<string, CollectionRole> roles;
        private Func<string, double> fractions;
        private Func<string, ulong> masks;

        [SetUp]
        public void Keep()
        {
            roles = CollectionRoles.RoleOf;
            fractions = CollectionRoles.SamplingFractionOf;
            masks = CollectionRoles.ReadoutMaskOf;
            CollectionRoles.RoleOf = null;
            CollectionRoles.SamplingFractionOf = null;
            CollectionRoles.ReadoutMaskOf = null;
        }

        [TearDown]
        public void GiveBack()
        {
            CollectionRoles.RoleOf = roles;
            CollectionRoles.SamplingFractionOf = fractions;
            CollectionRoles.ReadoutMaskOf = masks;
        }

        // An experiment's word on its collections: StepHits and LaterStepHits steps, RepeatHits and RepeatTracks repeats,
        // any other its own.
        private static CollectionRole Declared(string collection) =>
            collection == "StepHits" || collection == "LaterStepHits" ? CollectionRole.Step
            : collection == "RepeatHits" || collection == "RepeatTracks" ? CollectionRole.Repeat
            : CollectionRole.Own;

        // A hit in each of OwnHits, StepHits and RepeatHits, a track in each of OwnTracks and RepeatTracks.
        private static Event Made(bool withStepsAndRepeats = true)
        {
            var b = new EventBuilder();
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "OwnHits", Position = new Vec3(10, 0, 0), Energy = 1, Particle = -1 });
            b.Add(new Track { Stage = Stage.Reconstruction, Collection = "OwnTracks", QOverP = 1, Theta = 1, FirstPoint = -1 });
            if (withStepsAndRepeats)
            {
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "StepHits", Position = new Vec3(10, 0, 0), Energy = 1, Particle = -1 });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "RepeatHits", Position = new Vec3(10, 0, 0), Energy = 1, Particle = -1 });
                b.Add(new Track { Stage = Stage.Reconstruction, Collection = "RepeatTracks", QOverP = 1, Theta = 1, FirstPoint = -1 });
            }
            return b.Build();
        }

        // An event shown later: a hit of OwnHits, and one of a step the event made above does not hold (LaterStepHits).
        private static Event MadeLater()
        {
            var b = new EventBuilder();
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "OwnHits", Position = new Vec3(10, 0, 0), Energy = 1, Particle = -1 });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = "LaterStepHits", Position = new Vec3(10, 0, 0), Energy = 1, Particle = -1 });
            return b.Build();
        }

        private static int HitOf(Event e, string collection)
        {
            for (int i = 0; i < e.Hits.Count; i++)
                if (e.CollectionName(ItemKind.Hit, i) == collection) return i;
            Assert.Fail("no hit of " + collection);
            return -1;
        }

        private static int TrackOf(Event e, string collection)
        {
            for (int i = 0; i < e.Tracks.Count; i++)
                if (e.CollectionName(ItemKind.Track, i) == collection) return i;
            Assert.Fail("no track of " + collection);
            return -1;
        }

        // Whether each collection of the event made above passes the filter, in the order OwnHits, StepHits, RepeatHits, OwnTracks, RepeatTracks.
        private static (bool, bool, bool, bool, bool) Passing(EventFilter filter, Event e) =>
            (filter.PassesHit(e, HitOf(e, "OwnHits")), filter.PassesHit(e, HitOf(e, "StepHits")), filter.PassesHit(e, HitOf(e, "RepeatHits")),
             filter.PassesTrack(e, TrackOf(e, "OwnTracks")), filter.PassesTrack(e, TrackOf(e, "RepeatTracks")));

        [Test]
        public void WithNothingDeclaredEveryCollectionIsItsOwn()
        {
            Assert.That(CollectionRoles.Declared, Is.False);
            Assert.That(CollectionRoles.Of("StepHits"), Is.EqualTo(CollectionRole.Own));
            Assert.That(CollectionRoles.OffAtFirst("RepeatHits"), Is.False);
            Assert.That(CollectionRoles.SamplingFraction("HcalBarrelHits"), Is.EqualTo(1));

            Event e = Made();
            var filter = new EventFilter();
            Assert.That(Passing(filter, e), Is.EqualTo((true, true, true, true, true)), "nothing off at first");
            Assert.That(filter.IsOpen, Is.True);
            Assert.That(filter.IsOpenFor(e), Is.True);
            Assert.That(EventCollections.Off(e, filter), Is.Zero);
            Assert.That(CollectionRoles.In(e), Is.All.EqualTo(CollectionRole.Own));
        }

        [Test]
        public void TheExperimentsRolesAreSaidByName()
        {
            CollectionRoles.RoleOf = Declared;
            Assert.That(CollectionRoles.Declared, Is.True);
            Assert.That((CollectionRoles.Of("StepHits"), CollectionRoles.Of("RepeatHits"), CollectionRoles.Of("OwnHits")),
                Is.EqualTo((CollectionRole.Step, CollectionRole.Repeat, CollectionRole.Own)));
            Assert.That((CollectionRoles.Of(null), CollectionRoles.Of(string.Empty)), Is.EqualTo((CollectionRole.Own, CollectionRole.Own)), "no name: its own");
            Assert.That((CollectionRoles.OffAtFirst("StepHits"), CollectionRoles.OffAtFirst("RepeatTracks"), CollectionRoles.OffAtFirst("OwnTracks")), Is.EqualTo((true, true, false)));

            // the event's collections by their index, as asked once for the event
            Event e = Made();
            IReadOnlyList<CollectionRole> byIndex = CollectionRoles.In(e);
            Assert.That(byIndex.Count, Is.EqualTo(e.Collections.Count));
            for (int c = 0; c < e.Collections.Count; c++)
                Assert.That(byIndex[c], Is.EqualTo(Declared(e.Collections[c])), e.Collections[c]);
            Assert.That(CollectionRoles.In(e), Is.SameAs(byIndex), "asked once for the event");

            // a declaration that is not one of the three: its own; another declaration is asked anew
            CollectionRoles.RoleOf = name => (CollectionRole)7;
            Assert.That(CollectionRoles.Of("StepHits"), Is.EqualTo(CollectionRole.Own));
            Assert.That(CollectionRoles.In(e), Is.All.EqualTo(CollectionRole.Own));
        }

        [Test]
        public void ASamplingFractionCountsOnlyWithinZeroAndOne()
        {
            var said = new Dictionary<string, double>
            {
                ["Calorimeter"] = 0.033, ["Whole"] = 1, ["Zero"] = 0, ["Negative"] = -0.5, ["More"] = 1.5,
                ["NotANumber"] = double.NaN, ["Infinite"] = double.PositiveInfinity,
            };
            CollectionRoles.SamplingFractionOf = name => said.TryGetValue(name, out double f) ? f : 0.5;
            Assert.That(CollectionRoles.SamplingFraction("Calorimeter"), Is.EqualTo(0.033));
            Assert.That(CollectionRoles.SamplingFraction("Whole"), Is.EqualTo(1));
            Assert.That(CollectionRoles.SamplingFraction("Other"), Is.EqualTo(0.5));
            foreach (string name in new[] { "Zero", "Negative", "More", "NotANumber", "Infinite" })
                Assert.That(CollectionRoles.SamplingFraction(name), Is.EqualTo(1), name + ": not a fraction, 1");
            Assert.That((CollectionRoles.SamplingFraction(null), CollectionRoles.SamplingFraction(string.Empty)), Is.EqualTo((1.0, 1.0)), "no name: 1");
            CollectionRoles.SamplingFractionOf = null;
            Assert.That(CollectionRoles.SamplingFraction("Calorimeter"), Is.EqualTo(1), "nothing declared: 1");
        }

        [Test]
        public void AReadoutCellIsTheWholeCellIdUnlessDeclared()
        {
            Assert.That(CollectionRoles.ReadoutMask("FibreHits"), Is.EqualTo(ulong.MaxValue), "nothing declared: every bit");
            CollectionRoles.ReadoutMaskOf = name => name == "FibreHits" ? 0x00000000FFFFFFFFUL : name == "Nothing" ? 0UL : ulong.MaxValue;
            Assert.That(CollectionRoles.ReadoutMask("FibreHits"), Is.EqualTo(0x00000000FFFFFFFFUL), "the bits the experiment says");
            Assert.That(CollectionRoles.ReadoutMask("OtherHits"), Is.EqualTo(ulong.MaxValue));
            Assert.That(CollectionRoles.ReadoutMask("Nothing"), Is.EqualTo(ulong.MaxValue), "no bit names no cell: every bit");
            Assert.That((CollectionRoles.ReadoutMask(null), CollectionRoles.ReadoutMask(string.Empty)), Is.EqualTo((ulong.MaxValue, ulong.MaxValue)), "no name: every bit");
            CollectionRoles.ReadoutMaskOf = null;
            Assert.That(CollectionRoles.ReadoutMask("FibreHits"), Is.EqualTo(ulong.MaxValue), "let go: every bit");
        }

        [Test]
        public void AnotherDeclarationIsTold()
        {
            int told = 0;
            Action count = () => told++;
            CollectionRoles.Changed += count;
            try
            {
                Func<string, CollectionRole> declared = Declared;
                CollectionRoles.RoleOf = declared;
                Assert.That(told, Is.EqualTo(1), "the roles declared");
                CollectionRoles.RoleOf = declared;
                CollectionRoles.RoleOf = Declared;
                Assert.That(told, Is.EqualTo(1), "the same declaration again: nothing to work out again");
                CollectionRoles.SamplingFractionOf = name => 0.5;
                Assert.That(told, Is.EqualTo(2), "the fractions declared");
                CollectionRoles.ReadoutMaskOf = name => 0xFFFFFFFFUL;
                Assert.That(told, Is.EqualTo(3), "the readout cells declared");
                CollectionRoles.RoleOf = null;
                CollectionRoles.SamplingFractionOf = null;
                CollectionRoles.ReadoutMaskOf = null;
                Assert.That(told, Is.EqualTo(6), "the three let go");
            }
            finally
            {
                CollectionRoles.Changed -= count;
            }
        }

        [Test]
        public void AStepOrARepeatIsOffUntilSwitchedOnAndThenStaysOn()
        {
            CollectionRoles.RoleOf = Declared;
            Event e = Made();
            var filter = new EventFilter();
            Assert.That(Passing(filter, e), Is.EqualTo((true, false, false, true, false)), "off at first: the step and the repeats");
            Assert.That(filter.IsOpen, Is.False, "roles declared: a collection may be off at first, whatever the event");
            Assert.That(filter.IsOpenFor(e), Is.False, "this event's step and repeats are off");
            Assert.That(filter.IsOpenFor(Made(false)), Is.True, "an event with none of them: nothing of it is left out");
            Assert.That(EventCollections.Off(e, filter), Is.EqualTo(3), "the off count holds them");
            Assert.That(filter.ShowsCollection("StepHits"), Is.False);

            // switched on: on, and kept on in the filter
            EventCollections.Set(filter, "StepHits", true);
            Assert.That(Passing(filter, e), Is.EqualTo((true, true, false, true, false)));
            Assert.That(filter.ShownCollections, Is.EqualTo(new[] { "StepHits" }));
            Assert.That(filter.HiddenCollections, Is.Empty);
            Assert.That(EventCollections.Off(e, filter), Is.EqualTo(2));
            Event next = Made();
            Assert.That(Passing(filter, next), Is.EqualTo((true, true, false, true, false)), "on in the next event too");

            // switched off by its name: off, though it was switched on
            EventCollections.Set(filter, "StepHits", false);
            Assert.That(filter.PassesHit(e, HitOf(e, "StepHits")), Is.False);
            Assert.That(filter.HiddenCollections, Is.EqualTo(new[] { "StepHits" }));
            Assert.That(EventCollections.Off(e, filter), Is.EqualTo(3));
            // and on again
            EventCollections.Set(filter, "StepHits", true);
            Assert.That(filter.PassesHit(e, HitOf(e, "StepHits")), Is.True);

            // a collection of its own is hidden by its name as ever, and on again without being kept in the list of those switched on
            EventCollections.Set(filter, "OwnHits", false);
            Assert.That(filter.PassesHit(e, HitOf(e, "OwnHits")), Is.False);
            EventCollections.Set(filter, "OwnHits", true);
            Assert.That(filter.PassesHit(e, HitOf(e, "OwnHits")), Is.True);
            Assert.That(filter.ShownCollections, Is.EqualTo(new[] { "StepHits" }));

            // the declaration let go: nothing is off at first
            CollectionRoles.RoleOf = null;
            Assert.That(Passing(filter, e), Is.EqualTo((true, true, true, true, true)));
            Assert.That(filter.IsOpen, Is.True);
        }

        // A part of the list as the lists make it, with the collections named and their declared roles.
        private static EventCollections.Group Group(params string[] names)
        {
            var g = new EventCollections.Group { Part = "Part of " + names[0] };
            foreach (string name in names) g.Entries.Add(new EventCollections.Entry { Name = name, Role = Declared(name) });
            return g;
        }

        [Test]
        public void AllOnSwitchesTheStepsAndRepeatsOnInEveryEvent()
        {
            CollectionRoles.RoleOf = Declared;
            Event e = Made();
            var filter = new EventFilter();
            filter.HiddenCollections.Add("OwnTracks");
            var groups = new List<EventCollections.Group> { Group("OwnHits", "RepeatHits"), Group("StepHits"), Group("OwnTracks", "RepeatTracks") };
            Assert.That(EventCollections.Off(e, filter), Is.EqualTo(4), "one hidden by its name, three off at first");

            EventCollections.AllOn(filter, groups);
            Assert.That(Passing(filter, e), Is.EqualTo((true, true, true, true, true)));
            Assert.That(filter.HiddenCollections, Is.Empty);
            Assert.That(filter.StepsAndRepeatsOn, Is.True, "kept in the filter, not as the names one event holds");
            Assert.That(EventCollections.Off(e, filter), Is.Zero);
            Assert.That((filter.IsOpenFor(e), filter.IsOpen), Is.EqualTo((true, true)), "nothing off, whatever the event");
            Assert.That(groups.TrueForAll(g => g.AllOn(filter)), Is.True, "every part says it is all on");

            // an event shown later, with a step that no list held when All on was asked for: on too
            Event later = MadeLater();
            Assert.That(filter.PassesHit(later, HitOf(later, "LaterStepHits")), Is.True);
            Assert.That(filter.ShowsCollection("LaterStepHits"), Is.True);
            Assert.That(EventCollections.Off(later, filter), Is.Zero);
            Assert.That(filter.IsOpenFor(later), Is.True);

            // one switched off afterwards by its name stays off, and comes on again by its name
            EventCollections.Set(filter, "StepHits", false);
            Assert.That(Passing(filter, e), Is.EqualTo((true, false, true, true, true)));
            Assert.That(EventCollections.Off(e, filter), Is.EqualTo(1));
            Assert.That(filter.IsOpen, Is.False);
            EventCollections.Set(filter, "StepHits", true);
            Assert.That(Passing(filter, e), Is.EqualTo((true, true, true, true, true)));

            // All off: the list's collections off by their names, and the steps and repeats of an event shown later off at first again
            EventCollections.AllOff(filter, groups);
            Assert.That(filter.StepsAndRepeatsOn, Is.False);
            Assert.That(Passing(filter, e), Is.EqualTo((false, false, false, false, false)));
            Assert.That(filter.PassesHit(later, HitOf(later, "LaterStepHits")), Is.False, "off at first again");
            Assert.That(EventCollections.Off(later, filter), Is.EqualTo(6), "the five hidden by their names, and the later step");

            // All on from a menu that lists nothing: every collection on all the same
            EventCollections.AllOn(filter);
            Assert.That(filter.PassesHit(later, HitOf(later, "LaterStepHits")), Is.True);
            Assert.That(Passing(filter, e), Is.EqualTo((true, true, true, true, true)));
        }

        [Test]
        public void TheListGivesEachCollectionItsRole()
        {
            CollectionRoles.RoleOf = Declared;
            Event e = Made();
            var listed = new List<EventCollections.Entry>();
            foreach (EventCollections.Group g in EventCollections.Groups(e, new EventFilter())) listed.AddRange(g.Entries);
            Assert.That(listed.ConvertAll(entry => (entry.Name, entry.Role)), Is.EquivalentTo(new[]
            {
                ("OwnHits", CollectionRole.Own), ("StepHits", CollectionRole.Step), ("RepeatHits", CollectionRole.Repeat),
                ("OwnTracks", CollectionRole.Own), ("RepeatTracks", CollectionRole.Repeat),
            }));
        }

        [Test]
        public void OnlyKeepsAPartAsItIsShown()
        {
            CollectionRoles.RoleOf = Declared;
            Event e = Made();
            var filter = new EventFilter();
            EventCollections.Group hits = Group("OwnHits", "RepeatHits"), steps = Group("StepHits"), tracks = Group("OwnTracks", "RepeatTracks");
            var groups = new List<EventCollections.Group> { hits, steps, tracks };

            EventCollections.Only(filter, groups, hits);
            Assert.That(Passing(filter, e), Is.EqualTo((true, false, false, false, false)), "the part's own, its repeat still off");
            EventCollections.Only(filter, groups, steps);
            Assert.That(Passing(filter, e), Is.EqualTo((false, true, false, false, false)), "a part of a step alone: the step on");
            EventCollections.Set(filter, "RepeatTracks", true);
            EventCollections.Only(filter, groups, tracks);
            Assert.That(Passing(filter, e), Is.EqualTo((false, false, false, true, true)), "a repeat switched on before stays on");
            EventCollections.AllOn(filter);
            EventCollections.Only(filter, groups, hits);
            Assert.That(Passing(filter, e), Is.EqualTo((true, false, true, false, false)), "after All on, the part's repeat is on too");
        }

        [Test]
        public void TheListSaysWhatAStepOrARepeatIs()
        {
            var step = new EventCollections.Entry { Name = "StepHits", Kind = ItemKind.Hit, Stage = Stage.Simulation, Count = 1, Role = CollectionRole.Step };
            var repeat = new EventCollections.Entry { Name = "RepeatTracks", Kind = ItemKind.Track, Stage = Stage.Reconstruction, Count = 2, Role = CollectionRole.Repeat };
            var own = new EventCollections.Entry { Name = "OwnHits", Kind = ItemKind.Hit, Stage = Stage.Reconstruction, Count = 3 };
            Assert.That(EventCollections.Describe(step), Is.EqualTo("StepHits   1 hit, simulation (a step of the reconstruction)"));
            Assert.That(EventCollections.Describe(repeat), Is.EqualTo("RepeatTracks   2 tracks, reconstruction (repeats what another collection holds)"));
            Assert.That(EventCollections.Describe(own), Is.EqualTo("OwnHits   3 hits, reconstruction"));
            Assert.That(EventCollections.Tip(step), Does.StartWith("StepHits: a step of the reconstruction").And.Contain("Off until switched on"));
            Assert.That(EventCollections.Tip(repeat), Does.StartWith("RepeatTracks: what the reconstruction made, again").And.Contain("Off until switched on"));
            Assert.That(EventCollections.Tip(own), Is.EqualTo("OwnHits"));
        }

        [Test]
        public void TheFilterKeepsTheCollectionsSwitchedOn()
        {
            var filter = new EventFilter();
            filter.ShownCollections.Add("StepHits");
            filter.HiddenCollections.Add("OwnHits");
            filter.StepsAndRepeatsOn = true;
            string kept = JsonUtility.ToJson(filter);
            var back = new EventFilter();
            JsonUtility.FromJsonOverwrite(kept, back);
            Assert.That(back.ShownCollections, Is.EqualTo(new[] { "StepHits" }), "kept as the filter is kept");
            Assert.That(back.HiddenCollections, Is.EqualTo(new[] { "OwnHits" }));
            Assert.That(back.StepsAndRepeatsOn, Is.True, "All on kept too");
            // a filter kept before there were roles has none switched on
            var older = new EventFilter();
            JsonUtility.FromJsonOverwrite(kept.Replace("\"ShownCollections\"", "\"Former\"").Replace("\"StepsAndRepeatsOn\"", "\"FormerToo\""), older);
            Assert.That(older.ShownCollections, Is.Empty);
            Assert.That(older.StepsAndRepeatsOn, Is.False);
        }

        // A display that says what its collections are, and one that says nothing of them.
        private sealed class SayingDisplay : EventDisplay
        {
            public override string Experiment => "TEST";
            public override string EventFile => null;
            public override CollectionRole RoleOf(string collection) => Declared(collection);
            public override double SamplingFraction(string collection) => collection == "CalorimeterHits" ? 0.25 : 1;
            public override ulong ReadoutMask(string collection) => collection == "FibreHits" ? 0xFFFFFFFFUL : ulong.MaxValue;
        }

        private sealed class SilentDisplay : EventDisplay
        {
            public override string Experiment => "TEST";
            public override string EventFile => null;
        }

        [Test]
        public void TheDisplaySaysItsRolesAndFractionsWhileItIsOn()
        {
            var holder = new GameObject("display under test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                SayingDisplay saying = holder.AddComponent<SayingDisplay>();
                Assert.That(CollectionRoles.Of("RepeatHits"), Is.EqualTo(CollectionRole.Repeat));
                Assert.That(CollectionRoles.SamplingFraction("CalorimeterHits"), Is.EqualTo(0.25));
                Assert.That(CollectionRoles.ReadoutMask("FibreHits"), Is.EqualTo(0xFFFFFFFFUL));
                saying.enabled = false;
                Assert.That((CollectionRoles.RoleOf, CollectionRoles.SamplingFractionOf, CollectionRoles.ReadoutMaskOf),
                    Is.EqualTo((null as Func<string, CollectionRole>, null as Func<string, double>, null as Func<string, ulong>)), "let go when off");
                Object.DestroyImmediate(saying);

                holder.AddComponent<SilentDisplay>();
                Assert.That(CollectionRoles.Declared, Is.False, "a display that says nothing of its collections declares no roles: nothing off at first");
                Assert.That(new EventFilter().IsOpen, Is.True);
                Assert.That(CollectionRoles.SamplingFraction("CalorimeterHits"), Is.EqualTo(1));
                Assert.That(CollectionRoles.ReadoutMask("FibreHits"), Is.EqualTo(ulong.MaxValue));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }
    }
}
