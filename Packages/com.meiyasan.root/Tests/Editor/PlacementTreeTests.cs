using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// Where each solid a detector draws sits in its placement tree, kept as the walk that draws it goes, and how
    /// deep a click on a solid picks, one level at a time. Plain numbers only: no engine needed.
    ///
    /// The walk here is the renderer's own, by hand: depth first with a stack, each volume's daughters pushed in
    /// their order (so met in the reverse one), each daughter of the world a part numbered as it is pushed; the
    /// solids are then kept grouped by part, in the order of their places.
    /// </summary>
    public sealed class PlacementTreeTests
    {
        // ---- a small detector, walked ----------------------------------------------------------------

        // A placement: its node (an index into the bundle's nodes; here, its index in Names), and what is
        // placed in it. A leaf is a solid drawn.
        private sealed class Placed
        {
            public int Node;
            public string Name;
            public bool Drawn;
            public readonly List<Placed> Daughters = new List<Placed>();
        }

        private sealed class Walked
        {
            public readonly PlacementTree Tree = new PlacementTree();
            public readonly List<string> Names = new List<string>();
            /// <summary>For each solid, in the order kept: its part, and its name.</summary>
            public readonly List<int> PartOf = new List<int>();
            public readonly List<string> SolidName = new List<string>();

            public string NameOf(int place) => Tree.Node(place) >= 0 ? Names[Tree.Node(place)] : "world";

            /// <summary>The solid drawn by the placements named, from its part down ("tracker", "layer_1", "module_0").</summary>
            public int Solid(params string[] path)
            {
                for (int s = 0; s < Tree.Solids; s++)
                    if (PathOf(Tree.PlaceOf(s)).SequenceEqual(path)) return s;
                Assert.Fail("no solid at " + string.Join(" / ", path));
                return -1;
            }

            /// <summary>The place named so, from its part down.</summary>
            public int Place(params string[] path)
            {
                for (int s = 0; s < Tree.Solids; s++)
                {
                    var chain = new List<int>();
                    Tree.Chain(Tree.PlaceOf(s), chain);
                    if (chain.Count >= path.Length && PathOf(chain[path.Length - 1]).SequenceEqual(path)) return chain[path.Length - 1];
                }
                Assert.Fail("no place at " + string.Join(" / ", path));
                return -1;
            }

            public List<string> PathOf(int place)
            {
                var chain = new List<int>();
                Tree.Chain(place, chain);
                return chain.Select(NameOf).ToList();
            }

            public List<int> ChainOf(int place)
            {
                var chain = new List<int>();
                Tree.Chain(place, chain);
                return chain;
            }
        }

        // The world holds two parts. A tracker: two layers of the same two modules, a support right under the
        // tracker, and an empty container (cables) of which nothing is drawn. A calorimeter: two towers.
        private static Walked SmallDetector()
        {
            var walked = new Walked();
            Placed Add(Placed mother, string name, bool drawn = false)
            {
                var placed = new Placed { Node = walked.Names.Count, Name = name, Drawn = drawn };
                walked.Names.Add(name);
                mother.Daughters.Add(placed);
                return placed;
            }
            var world = new Placed { Node = -1, Name = "world" };
            Placed tracker = Add(world, "tracker");
            for (int l = 0; l < 2; l++)
            {
                Placed layer = Add(tracker, "layer_" + l);
                Add(layer, "module_0", true);
                Add(layer, "module_1", true);
            }
            Add(tracker, "support", true);
            Add(tracker, "cables");
            Placed calo = Add(world, "calo");
            Add(calo, "tower_0", true);
            Add(calo, "tower_1", true);
            Walk(walked, world);
            return walked;
        }

        // The renderer's walk (DetectorRenderer.Build), with only what the tree needs.
        private static void Walk(Walked walked, Placed world)
        {
            var stack = new Stack<(Placed placed, int depth, int part)>();
            stack.Push((world, 0, -1));
            var solids = new List<(int part, int place, string name)>();
            int parts = 0;
            while (stack.Count > 0)
            {
                (Placed placed, int depth, int part) = stack.Pop();
                walked.Tree.Enter(depth, placed.Node);
                if (placed.Drawn) solids.Add((part >= 0 ? part : parts++, walked.Tree.Drawn(depth), placed.Name));
                foreach (Placed daughter in placed.Daughters) stack.Push((daughter, depth + 1, depth == 0 ? parts++ : part));
            }
            solids.Sort((a, b) => a.part != b.part ? a.part.CompareTo(b.part) : a.place.CompareTo(b.place));
            foreach ((int part, int _, string name) in solids)
            {
                walked.PartOf.Add(part);
                walked.SolidName.Add(name);
            }
            walked.Tree.Finish(solids.Select(s => s.place).ToArray());
        }

        // ---- the runs ----------------------------------------------------------------------------------

        [Test]
        public void EveryPlacedVolumeHoldsOneRunOfTheSolids()
        {
            Walked walked = SmallDetector();
            PlacementTree tree = walked.Tree;
            Assert.That(tree.Runs, Is.True, "the solids kept by part, in the order of their places");
            Assert.That(tree.Solids, Is.EqualTo(7), "four modules, a support, two towers");
            Assert.That(tree.Count, Is.EqualTo(11), "two parts, two layers, seven solids' own: nothing kept of the cables, of which nothing is drawn");
            for (int place = 0; place < tree.Count; place++)
            {
                Assert.That(tree.SolidCount(place), Is.GreaterThan(0), "every place kept holds something drawn");
                for (int s = 0; s < tree.Solids; s++)
                    Assert.That(tree.Holds(place, s), Is.EqualTo(walked.ChainOf(tree.PlaceOf(s)).Contains(place)),
                        $"solid {s} ({walked.SolidName[s]}) within {string.Join(" / ", walked.PathOf(place))}");
            }
            for (int s = 0; s < tree.Solids; s++)
            {
                int own = tree.PlaceOf(s);
                Assert.That(tree.SolidCount(own), Is.EqualTo(1), "a solid's own place holds it alone");
                Assert.That(tree.FirstSolid(own), Is.EqualTo(s));
                Assert.That(walked.NameOf(own), Is.EqualTo(walked.SolidName[s]), "named after its placement");
            }
        }

        [Test]
        public void ThePartsComeInTheirOwnOrderWhicheverOrderTheWalkMetThemIn()
        {
            Walked walked = SmallDetector();
            PlacementTree tree = walked.Tree;
            int tracker = walked.Place("tracker"), calo = walked.Place("calo");
            Assert.That(calo, Is.LessThan(tracker), "the walk met the calorimeter first: its places were made first");
            Assert.That(tree.FirstSolid(tracker), Is.EqualTo(0), "yet the tracker's solids come first, the tracker being part 0");
            Assert.That(tree.SolidCount(tracker), Is.EqualTo(5));
            Assert.That(tree.FirstSolid(calo), Is.EqualTo(5));
            Assert.That(tree.SolidCount(calo), Is.EqualTo(2));
            for (int s = 0; s < tree.Solids; s++)
                Assert.That(walked.PartOf[s], Is.EqualTo(s < 5 ? 0 : 1), "solid " + s);
            foreach (int part in new[] { tracker, calo })
            {
                Assert.That(tree.Depth(part), Is.EqualTo(1), "a part is at depth 1");
                Assert.That(tree.Parent(part), Is.EqualTo(-1), "a part is in nothing kept: the world is not a level");
            }
            Assert.That(tree.Depth(walked.Place("tracker", "layer_1")), Is.EqualTo(2));
            Assert.That(tree.Depth(walked.Place("tracker", "support")), Is.EqualTo(2), "a solid right under its part");
            Assert.That(tree.Depth(walked.Place("tracker", "layer_1", "module_0")), Is.EqualTo(3));
            Assert.That(tree.SolidCount(walked.Place("tracker", "layer_1")), Is.EqualTo(2));
            Assert.That(walked.Names[tree.Node(walked.Place("tracker", "layer_1"))], Is.EqualTo("layer_1"), "a place keeps its node");
        }

        [Test]
        public void ThePlacesAboveAndBelowASolidAreFoundAlongTheWayDown()
        {
            Walked walked = SmallDetector();
            PlacementTree tree = walked.Tree;
            int s = walked.Solid("tracker", "layer_1", "module_0");
            int tracker = walked.Place("tracker"), layer = walked.Place("tracker", "layer_1"), module = tree.PlaceOf(s);
            Assert.That(walked.ChainOf(module), Is.EqualTo(new[] { tracker, layer, module }), "from the part down to the solid's own");
            Assert.That(tree.Above(module, 1), Is.EqualTo(tracker));
            Assert.That(tree.Above(module, 2), Is.EqualTo(layer));
            Assert.That(tree.Above(module, 3), Is.EqualTo(module), "itself at its own depth");
            Assert.That(tree.Above(module, 4), Is.EqualTo(-1), "not that deep");
            Assert.That(tree.Above(layer, 3), Is.EqualTo(-1), "nothing above is deeper");
            Assert.That(tree.Below(tracker, s), Is.EqualTo(layer));
            Assert.That(tree.Below(layer, s), Is.EqualTo(module));
            Assert.That(tree.Below(module, s), Is.EqualTo(-1), "a solid's own place: nothing below it");
            int calo = walked.Place("calo");
            Assert.That(tree.Holds(calo, s), Is.False);
            Assert.That(tree.Below(calo, s), Is.EqualTo(-1), "not within it");
            Assert.That(tree.PlaceOf(-1), Is.EqualTo(-1));
            Assert.That(tree.PlaceOf(tree.Solids), Is.EqualTo(-1));
            Assert.That(walked.ChainOf(-1), Is.Empty);
        }

        [Test]
        public void APlaceIsFoundAgainByTheNamesBelowItsPart()
        {
            Walked walked = SmallDetector();
            PlacementTree tree = walked.Tree;
            int tracker = walked.Place("tracker");
            int found = tree.Along(tracker, new[] { "layer_1", "module_0" }, walked.NameOf, out int matched);
            Assert.That(found, Is.EqualTo(walked.Place("tracker", "layer_1", "module_0")), "the module of that name in that layer, not in the other");
            Assert.That(matched, Is.EqualTo(2));
            Assert.That(tree.Along(tracker, new[] { "layer_1", "module_9" }, walked.NameOf, out matched), Is.EqualTo(walked.Place("tracker", "layer_1")), "as deep as the names lead");
            Assert.That(matched, Is.EqualTo(1));
            Assert.That(tree.Along(tracker, new[] { "support" }, walked.NameOf, out matched), Is.EqualTo(walked.Place("tracker", "support")));
            Assert.That(tree.Along(tracker, new[] { "cables" }, walked.NameOf, out matched), Is.EqualTo(tracker), "nothing drawn of it: the part");
            Assert.That(matched, Is.EqualTo(0));
            Assert.That(tree.Along(tracker, new string[0], walked.NameOf, out matched), Is.EqualTo(tracker));
            int module = walked.Place("tracker", "layer_0", "module_1");
            Assert.That(tree.Along(module, new[] { "anything" }, walked.NameOf, out matched), Is.EqualTo(module), "nothing below a solid's own");
            Assert.That(tree.Along(-1, new[] { "layer_1" }, walked.NameOf, out matched), Is.EqualTo(-1));
            // every place, by its own path
            for (int place = 0; place < tree.Count; place++)
            {
                List<string> path = walked.PathOf(place);
                Assert.That(tree.Along(tree.Above(place, 1), path.Skip(1).ToList(), walked.NameOf, out matched), Is.EqualTo(place), string.Join(" / ", path));
            }
        }

        [Test]
        public void TheWorldDrawnAsItselfIsAPartOfItsOwn()
        {
            var walked = new Walked();
            Walk(walked, new Placed { Node = -1, Name = "world", Drawn = true });
            PlacementTree tree = walked.Tree;
            Assert.That(tree.Count, Is.EqualTo(1));
            Assert.That(tree.Depth(0), Is.EqualTo(1), "at a part's depth");
            Assert.That(tree.Node(0), Is.EqualTo(-1), "the world's: no node puts it there");
            Assert.That(tree.Parent(0), Is.EqualTo(-1));
            Assert.That(tree.FirstSolid(0), Is.EqualTo(0));
            Assert.That(tree.SolidCount(0), Is.EqualTo(1));
            Assert.That(tree.Runs, Is.True);
        }

        [Test]
        public void APlaceDrawingASolidHoldsItAloneAPartDrawnAsOneSolidIncluded()
        {
            Walked walked = SmallDetector();
            PlacementTree tree = walked.Tree;
            for (int s = 0; s < tree.Solids; s++)
                Assert.That(tree.SolidOf(tree.PlaceOf(s)), Is.EqualTo(s), "a solid's own place draws it: " + walked.SolidName[s]);
            Assert.That(tree.SolidOf(walked.Place("tracker")), Is.EqualTo(-1), "a part drawn as what it holds");
            Assert.That(tree.SolidOf(walked.Place("tracker", "layer_1")), Is.EqualTo(-1), "a layer of two modules");
            Assert.That(tree.SolidOf(-1), Is.EqualTo(-1));
            Assert.That(tree.SolidOf(tree.Count), Is.EqualTo(-1));

            // Less detail: a part drawn as one solid of its own (nothing it holds drawn), and a part holding one
            // solid placed in it — the first is that solid, the second is not.
            var coarse = new Walked();
            var world = new Placed { Node = -1, Name = "world" };
            Placed Add(Placed mother, string name, bool drawn = false)
            {
                var placed = new Placed { Node = coarse.Names.Count, Name = name, Drawn = drawn };
                coarse.Names.Add(name);
                mother.Daughters.Add(placed);
                return placed;
            }
            Add(Add(world, "tracker"), "layer_0", true);
            Add(world, "pipe", true);
            Walk(coarse, world);
            int pipe = coarse.Place("pipe"), tracker = coarse.Place("tracker");
            Assert.That(coarse.Tree.Depth(pipe), Is.EqualTo(1), "a part");
            Assert.That(coarse.Tree.SolidOf(pipe), Is.EqualTo(coarse.Solid("pipe")), "drawn as one solid: the part is that solid");
            Assert.That(coarse.Tree.SolidCount(tracker), Is.EqualTo(1));
            Assert.That(coarse.Tree.SolidOf(tracker), Is.EqualTo(-1), "one solid, but its layer's: a level deeper");
            Assert.That(coarse.Tree.SolidOf(coarse.Place("tracker", "layer_0")), Is.EqualTo(coarse.Solid("tracker", "layer_0")));
        }

        [Test]
        public void SolidsKeptOutOfTheWalksOrderAreNoRun()
        {
            var tree = new PlacementTree();
            // a part of two volumes of one solid each, then another part of one solid
            tree.Enter(0, -1);
            tree.Enter(1, 0);
            tree.Enter(2, 1);
            int a = tree.Drawn(2);
            tree.Enter(2, 2);
            int b = tree.Drawn(2);
            tree.Enter(1, 3);
            int c = tree.Drawn(1);
            tree.Finish(new[] { a, c, b }); // the other part's solid between the first part's two
            Assert.That(tree.Runs, Is.False);
        }

        // ---- one level a click -------------------------------------------------------------------------

        [Test]
        public void ClickAfterClickGoesDownOneLevelToTheSolidAndStaysThere()
        {
            Walked walked = SmallDetector();
            List<int> under = walked.ChainOf(walked.Place("tracker", "layer_1", "module_0"));
            List<int> selected = null; // nothing of the detector selected
            var levels = new List<int>();
            for (int click = 0; click < 5; click++)
            {
                int level = PlacementTree.NextLevel(selected, under);
                levels.Add(level);
                selected = under.Take(level).ToList(); // 0: the detector itself, an empty chain
            }
            Assert.That(levels, Is.EqualTo(new[] { 0, 1, 2, 3, 3 }), "the detector, its part, the layer, the solid, the solid again");
        }

        [Test]
        public void AClickElsewherePicksTheLevelJustBelowWhatTheTwoShare()
        {
            Walked walked = SmallDetector();
            List<int> picked = walked.ChainOf(walked.Place("tracker", "layer_1", "module_1"));
            List<int> sibling = walked.ChainOf(walked.Place("tracker", "layer_1", "module_0"));
            List<int> otherLayer = walked.ChainOf(walked.Place("tracker", "layer_0", "module_0"));
            List<int> support = walked.ChainOf(walked.Place("tracker", "support"));
            List<int> tower = walked.ChainOf(walked.Place("calo", "tower_1"));
            Assert.That(PlacementTree.NextLevel(picked, sibling), Is.EqualTo(3), "a sibling solid in the same layer: that solid");
            Assert.That(PlacementTree.NextLevel(picked, otherLayer), Is.EqualTo(2), "a solid in the other layer: that layer");
            Assert.That(PlacementTree.NextLevel(picked, support), Is.EqualTo(2), "a solid right under the part: that solid");
            Assert.That(PlacementTree.NextLevel(picked, tower), Is.EqualTo(1), "another part: that part");
            Assert.That(PlacementTree.NextLevel(picked.Take(2).ToList(), tower), Is.EqualTo(1), "another part, from a layer picked: that part");
            Assert.That(PlacementTree.NextLevel(support, support), Is.EqualTo(2), "the solid picked, clicked again: it stays");
        }

        [Test]
        public void AClickStartsFromTheDetectorItselfAndNeverGoesPastTheSolid()
        {
            Walked walked = SmallDetector();
            List<int> under = walked.ChainOf(walked.Place("tracker", "layer_1", "module_0"));
            Assert.That(PlacementTree.NextLevel(null, under), Is.EqualTo(0), "nothing of the detector selected: the detector itself");
            Assert.That(PlacementTree.NextLevel(new List<int>(), under), Is.EqualTo(1), "the detector selected: the part");
            Assert.That(PlacementTree.NextLevel(under.Take(1).ToList(), under), Is.EqualTo(2), "the part selected: one deeper");
            // a part drawn as a single solid (a lower level of detail): the part is the solid
            List<int> wholePart = under.Take(1).ToList();
            Assert.That(PlacementTree.NextLevel(under, wholePart), Is.EqualTo(1), "nothing deeper than the part to go to");
            Assert.That(PlacementTree.NextLevel(under, new List<int>()), Is.EqualTo(0), "nothing under the pointer: the detector itself");
            Assert.That(PlacementTree.NextLevel(new List<int>(), null), Is.EqualTo(0));
        }
    }
}
