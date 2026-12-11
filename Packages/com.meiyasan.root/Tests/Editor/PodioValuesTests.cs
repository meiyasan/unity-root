using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RootView.Bridge;
using RootView.EditorTools;
using RootView.Physics;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The numbers a reconstruction keeps beside the event in a podio file, read by the bridge with --values: each
    /// field of each element, with the item the element relates to; and each vector member of numbers whole (an
    /// event header's weights), every number of the event, about no item. In both of podio's layouts, from the
    /// sample of Data~/podio_sample.C; and a verdict read from such numbers.
    /// </summary>
    public sealed class PodioValuesTests
    {
        // The bridge as it is now, not a failure kept from earlier in the editor's session.
        [OneTimeSetUp]
        public void AskTheBridgeAgain() => Toolchain.AskBridgeAgain();

        private static string NTupleSample => Path.Combine(Path.GetDirectoryName(PodioTests.TreeSample) ?? string.Empty, "podio_sample.rntuple.root");

        // The sample's files, as PodioTests makes them (again when the macro is newer than they are); made again here
        // too when they lack the numbers the macro writes now (made by an older macro, whatever the files' dates say).
        private static string Samples()
        {
            string why = PodioTests.MakeSamples();
            if (why != null || Holds(PodioTests.TreeSample, "Labels")) return why;
            foreach (string old in new[] { PodioTests.TreeSample, NTupleSample })
                if (File.Exists(old)) File.Delete(old);
            string build = Path.Combine(Path.GetDirectoryName(PodioTests.TreeSample) ?? string.Empty, "build");
            if (Directory.Exists(build)) Directory.Delete(build, true); // the macro compiled before: compiled again
            return PodioTests.MakeSamples();
        }

        // Whether a podio file has a collection of that name, as the bridge lists it.
        private static bool Holds(string file, string collection)
        {
            BridgeResult listed = Toolchain.RunBridge("podio", file);
            if (!listed.Ok || !(listed.Json?["collections"] is JArray collections)) return false;
            foreach (JToken c in collections)
                if ((string)c["name"] == collection) return true;
            return false;
        }

        // Every event of a file, read with the arguments given.
        private static List<Event> ReadAll(string file, params string[] more)
        {
            string output = Path.Combine(Path.GetTempPath(), "rootview-podio-values-" + System.Guid.NewGuid().ToString("N") + ".rve");
            try
            {
                var arguments = new List<string> { "podio", file, "--count", "0", "--out", output };
                arguments.AddRange(more);
                BridgeResult read = Toolchain.RunBridge(arguments.ToArray());
                Assert.That(read.Ok, read.Error + "\n" + read.Stderr);
                return EventIO.Load(output);
            }
            finally
            {
                if (File.Exists(output)) File.Delete(output);
            }
        }

        // The sample's files the bridge reads: the TTree, and the RNTuple when this ROOT has it.
        private static List<string> Files()
        {
            Toolchain.AskBridgeAgain();
            Assume.That(Toolchain.BridgeIsBuilt, "the bridge to ROOT is not built");
            Assume.That(Toolchain.BridgeHas("podioValueMembers"), "this bridge does not read vector members of numbers");
            string why = Samples();
            Assume.That(why, Is.Null, why);
            var files = new List<string> { PodioTests.TreeSample };
            if (Toolchain.BridgeHas("rntuple")) files.Add(NTupleSample);
            return files;
        }

        private static ValueColumn Column(Event e, string collection, string field, string file)
        {
            ValueColumn c = e.Header.Values?.Find(collection, field);
            Assert.That(c, Is.Not.Null, $"{file}: {collection}.{field}");
            return c;
        }

        [Test]
        public void AVectorMemberOfNumbersIsReadWholeAboutNoItem()
        {
            foreach (string file in Files())
            {
                List<Event> events = ReadAll(file, "--values", "Labels,HitLabels,SiTracks");
                Assert.That(events.Count, Is.EqualTo(3), file);

                // an event header's weights, one element's range: [class, its probability, P(fake), collisions, accepted]
                ValueColumn weights = Column(events[0], "Labels", "weights", file);
                Assert.That(weights.Values, Is.EqualTo(new[] { 3, 0.75, 0.125, 1, 1 }), file);
                Assert.That(weights.Of, Is.Empty, file + ": about no item");
                Assert.That(Column(events[0], "Labels", "weights_end", file).Values, Is.EqualTo(new double[] { 5 }), file + ": the plain fields as they were");
                Assert.That(Column(events[1], "Labels", "weights", file).Values, Is.EqualTo(new[] { 7, 0.5, 0.25, 2, 1 }), file + ": read again with each event");
                // a member of whole numbers, on a collection read as tracks too; none where the event has no track
                Assert.That(Column(events[0], "SiTracks", "subdetectorHitNumbers", file).Values, Is.EqualTo(new double[] { 2, 0, 1 }), file);
                Assert.That(Column(events[1], "SiTracks", "subdetectorHitNumbers", file).Values, Is.Empty, file);

                // an element per hit, related to its hit: the fields keep the hits; the member is the elements' ranges one after another
                Event e = events[1];
                ValueColumn perHit = Column(e, "HitLabels", "weights", file);
                Assert.That(perHit.Values, Is.EqualTo(new double[] { 2, -1 }), file);
                Assert.That(perHit.Of, Is.Empty, file);
                ValueColumn weight = Column(e, "HitLabels", "weight", file);
                Assert.That(weight.Values, Is.EqualTo(new[] { 0.9, 0.2 }), file);
                Assert.That(weight.Of, Is.EqualTo(new[] { new ItemKey(ItemKind.Hit, "CaloHits", 0), new ItemKey(ItemKind.Hit, "CaloHits", 1) }), file);
                Assert.That(Column(events[0], "HitLabels", "weights", file).Values, Is.Empty, file + ": an event without elements has a member without numbers");

                // what is not asked for is not read
                Assert.That(ReadAll(file)[0].Header.Values, Is.Null, file);
            }
        }

        [Test]
        public void AVerdictIsReadFromAnEventHeadersWeights()
        {
            var layout = new VerdictLayout
            {
                Classifier = "GNN", ClassCollection = "Labels", ClassField = "weights[0]", ProbabilityField = "weights[1]",
                ClassNames = new[] { "c0", "c1", "c2", "three", "c4", "c5", "c6", "seven" },
                SegmentationCollection = "HitLabels", SlotField = "weights", SegmentationHits = new[] { "CaloHits" },
            };
            foreach (string file in Files())
            {
                List<Event> events = ReadAll(file, "--values", string.Join(",", layout.Collections));
                Verdict first = Verdict.Of(events[0], layout);
                Assert.That(first.Line, Is.EqualTo("Classified by the GNN as three (p = 0.75)"), file);
                Assert.That(first.HasSegmentation, Is.False, file + ": no hits segmented");

                Event e = events[1];
                Verdict v = Verdict.Of(e, layout);
                Assert.That(v.Line, Is.EqualTo("Classified by the GNN as seven (p = 0.50)"), file);
                var slots = new List<int>();
                for (int i = 0; i < e.Hits.Count; i++)
                    if (e.CollectionName(ItemKind.Hit, i) == "CaloHits") slots.Add(v.SlotOf(e, i));
                Assert.That(slots, Is.EqualTo(new[] { 2, -1 }), file + ": in the order of the calorimeter's hits; -1 not scored, not held");
            }
        }
    }
}
