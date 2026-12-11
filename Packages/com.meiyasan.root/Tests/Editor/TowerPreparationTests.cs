using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// Which collections of an event are a calorimeter's, for the outreach look's towers: worked out ahead of
    /// time a slice at a time (the editor's ticks while an event plays), and the same as worked out at once.
    /// </summary>
    public sealed class TowerPreparationTests
    {
        private Func<Vec3, int> calorimeterBefore, partBefore;
        private int asked;

        [SetUp]
        public void KeepTheLookups()
        {
            calorimeterBefore = OutreachLayer.CalorimeterAt;
            partBefore = OutreachLayer.PartAt;
            asked = 0;
            // a calorimeter beyond z = 100 cm, the detector across |x| < 500 cm
            OutreachLayer.CalorimeterAt = at => { asked++; return at.Z > 100 ? 1 : -1; };
            OutreachLayer.PartAt = at => { asked++; return Math.Abs(at.X) < 500 ? 0 : -1; };
        }

        [TearDown]
        public void GiveTheLookupsBack()
        {
            OutreachLayer.CalorimeterAt = calorimeterBefore;
            OutreachLayer.PartAt = partBefore;
        }

        private static Event Collections()
        {
            var b = new EventBuilder();
            b.Header.Source = "tower preparation test";
            void Hits(string collection, int count, Func<int, Vec3> at)
            {
                for (int i = 0; i < count; i++) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = i, Position = at(i), Energy = 0.1, Particle = -1 });
            }
            Hits("EcalHits", 1000, i => new Vec3(i % 50, 0, 150));            // in the calorimeter: placed there
            Hits("TrackerHits", 1000, i => new Vec3(i % 50, 0, 0));           // in the detector, not a calorimeter
            Hits("FarHits", 50, i => new Vec3(800, 0, i));                     // nowhere the detector knows, not named one
            Hits("ZdcHits", 50, i => new Vec3(800, 0, i));                     // nowhere the detector knows, named one
            // half in it, half of those asked too (300 hits: every 4th is asked): a calorimeter's
            Hits("MixedHits", 300, i => new Vec3(0, 0, (i / 4) % 2 == 0 ? 150 : 0));
            return b.Build();
        }

        private static readonly MethodInfo AtOnce = typeof(OutreachLayer).GetMethod("CalorimeterCollections", BindingFlags.NonPublic | BindingFlags.Instance);

        [Test]
        public void ACalorimetersCollectionsWorkedOutASliceAtATimeAreThoseWorkedOutAtOnce()
        {
            var host = new GameObject("tower preparation test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                host.SetActive(false); // not drawing: the events the user shows are none of its business here
                var layer = host.AddComponent<OutreachLayer>();
                asked = 0;
                Event whole = Collections(), sliced = Collections();
                var expected = (bool[])AtOnce.Invoke(layer, new object[] { whole });
                var expectedWhy = new List<string>(layer.CalorimeterDecisions);
                var names = new List<string>(whole.Collections);
                Assert.That(expected[names.IndexOf("EcalHits")], Is.True, "placed in the calorimeter");
                Assert.That(expected[names.IndexOf("TrackerHits")], Is.False);
                Assert.That(expected[names.IndexOf("FarHits")], Is.False);
                Assert.That(expected[names.IndexOf("ZdcHits")], Is.True, "by its name");
                Assert.That(expected[names.IndexOf("MixedHits")], Is.True, "half of it in the calorimeter");
                Assert.That(expectedWhy[names.IndexOf("EcalHits")], Is.EqualTo("place"));
                Assert.That(expectedWhy[names.IndexOf("FarHits")], Is.EqualTo("no"), "in no part, and not named a calorimeter's");
                Assert.That(expectedWhy[names.IndexOf("ZdcHits")], Is.EqualTo("name"), "in no part: decided by its name, not its place");
                Assert.That(expectedWhy[names.IndexOf("MixedHits")], Is.EqualTo("place"), "decided by its place");
                int atOnce = asked;

                asked = 0;
                Assert.That(layer.IsPrepared(sliced), Is.False);
                int slices = 0;
                while (!layer.Prepare(sliced, 0))
                {
                    Assert.That(layer.IsPrepared(sliced), Is.False, "not known until the last slice");
                    Assert.That(++slices, Is.LessThan(10000));
                }
                Assert.That(slices, Is.GreaterThan(10), "given no time, a few hits at a slice");
                Assert.That(layer.IsPrepared(sliced), Is.True);
                Assert.That(asked, Is.EqualTo(atOnce), "every hit asked once, as at once");
                Assert.That(layer.CalorimeterDecisions, Is.EqualTo(expectedWhy), "preparing another event leaves what the shown one's were");

                asked = 0;
                var made = (bool[])AtOnce.Invoke(layer, new object[] { sliced });
                Assert.That(asked, Is.EqualTo(0), "prepared: nothing asked again");
                Assert.That(made, Is.EqualTo(expected));
                Assert.That(layer.CalorimeterDecisions, Is.EqualTo(expectedWhy));

                // what decides it changed half way: begun again, and still the same
                Event changed = Collections();
                layer.Prepare(changed, 0);
                layer.Prepare(changed, 0);
                Func<Vec3, int> same = OutreachLayer.CalorimeterAt;
                OutreachLayer.CalorimeterAt = at => same(at);
                Assert.That(layer.IsPrepared(changed), Is.False);
                layer.Prepare(changed);
                Assert.That(layer.IsPrepared(changed), Is.True);
                Assert.That((bool[])AtOnce.Invoke(layer, new object[] { changed }), Is.EqualTo(expected));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
