using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Geometry;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RootView.Tests
{
    /// <summary>
    /// A detector clicked down one level at a time — the detector itself, its part, each placed volume on the
    /// way down, the solid — and what of it is selected kept through a rebuild: the new part of the same name
    /// selected again, as deep as it is still drawn. The detector is a small one made here byte for byte, with
    /// real triangles; the editor's own selection is used, and put back as it was.
    /// </summary>
    public sealed class PickLevelTests
    {
        // Where the editor remembers a part selected while its detector is built again (DetectorHierarchy.KeptKey,
        // inside the editor's assembly): empty once the part is selected again, or given up.
        private const string KeptKey = "RootView.Detector.SelectionKept";

        // ---- a small detector of a few levels ------------------------------------------------------

        /// <summary>
        /// A world of two parts. A tracker: two layers (one volume placed twice) of three modules each — two of
        /// one kind and colour, the third of another — and a support right under the tracker. A calorimeter:
        /// two towers. Every solid a box of twelve triangles; the containers stand for their daughters at a
        /// level of detail too low to show them.
        /// </summary>
        internal static byte[] LayeredDetector()
        {
            var names = new List<string>();
            uint Name(string n) { names.Add(n); return (uint)(names.Count - 1); }
            var vertices = new List<BundleVertex>();
            var indices = new List<uint>();
            var shapes = new List<BundleShape>();
            // two triangles a face, wound outwards; a corner's bits say which side it is on in x, y and z
            uint[] faces = { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5 };
            int Box(string n, float hx, float hy, float hz)
            {
                shapes.Add(new BundleShape
                {
                    Name = Name(n), ClassName = Name("TGeoBBox"),
                    VertexStart = (uint)vertices.Count, VertexCount = 8, IndexStart = (uint)indices.Count, IndexCount = (uint)faces.Length,
                    Flags = ShapeFlags.Closed | ShapeFlags.Oriented,
                    MinX = -hx, MinY = -hy, MinZ = -hz, MaxX = hx, MaxY = hy, MaxZ = hz,
                });
                for (int corner = 0; corner < 8; corner++)
                {
                    float x = (corner & 1) == 0 ? -hx : hx, y = (corner & 2) == 0 ? -hy : hy, z = (corner & 4) == 0 ? -hz : hz;
                    float length = (float)Math.Sqrt(x * x + y * y + z * z);
                    vertices.Add(new BundleVertex { Px = x, Py = y, Pz = z, Nx = x / length, Ny = y / length, Nz = z / length });
                }
                indices.AddRange(faces);
                return shapes.Count - 1;
            }
            var nodes = new List<BundleNode>();
            void Node(string n, int volume, Vec3 at) =>
                nodes.Add(new BundleNode { Name = Name(n), Volume = (uint)volume, M00 = 1, M11 = 1, M22 = 1, Tx = at.X, Ty = at.Y, Tz = at.Z });

            int world = Box("world", 500, 500, 500), trackerBox = Box("tracker", 80, 80, 50), layerBox = Box("layer", 50, 20, 5),
                moduleBox = Box("module", 10, 10, 2), supportBox = Box("support", 60, 5, 40), caloBox = Box("calo", 60, 30, 30), towerBox = Box("tower", 20, 20, 20);
            const VolumeFlags Shown = VolumeFlags.Visible | VolumeFlags.VisibleDaughters;
            var volumes = new BundleVolume[8];
            // 0 the world, 1 the tracker, 2 a layer, 3 a module, 4 the other kind of module, 5 the support, 6 the calorimeter, 7 a tower
            volumes[3] = new BundleVolume { Name = Name("Module"), Shape = moduleBox, Material = -1, Rgba = 0xFF2040C0, Flags = VolumeFlags.Visible };
            volumes[4] = new BundleVolume { Name = Name("ModuleEdge"), Shape = moduleBox, Material = -1, Rgba = 0xFFC04020, Flags = VolumeFlags.Visible };
            volumes[5] = new BundleVolume { Name = Name("Support"), Shape = supportBox, Material = -1, Rgba = 0xFF808080, Flags = VolumeFlags.Visible };
            volumes[7] = new BundleVolume { Name = Name("Tower"), Shape = towerBox, Material = -1, Rgba = 0xFF20C020, Flags = VolumeFlags.Visible };

            volumes[0] = new BundleVolume { Name = Name("World"), Shape = world, Material = -1, Rgba = 0xFF808080, Flags = Shown, FirstNode = (uint)nodes.Count, NodeCount = 2 };
            Node("tracker_0", 1, Vec3.Zero);
            Node("calo_0", 6, new Vec3(0, 0, 200));

            volumes[1] = new BundleVolume { Name = Name("Tracker"), Shape = trackerBox, Material = -1, Rgba = 0xFF606060, Flags = Shown, FirstNode = (uint)nodes.Count, NodeCount = 3 };
            Node("layer_0", 2, new Vec3(0, 0, -20));
            Node("layer_1", 2, new Vec3(0, 0, 20));
            Node("support_0", 5, new Vec3(0, -60, 0));

            volumes[2] = new BundleVolume { Name = Name("Layer"), Shape = layerBox, Material = -1, Rgba = 0xFF404040, Flags = Shown, FirstNode = (uint)nodes.Count, NodeCount = 3 };
            Node("module_0", 3, new Vec3(-30, 0, 0));
            Node("module_1", 3, new Vec3(0, 0, 0));
            Node("module_2", 4, new Vec3(30, 0, 0));

            volumes[6] = new BundleVolume { Name = Name("Calo"), Shape = caloBox, Material = -1, Rgba = 0xFF606060, Flags = Shown, FirstNode = (uint)nodes.Count, NodeCount = 2 };
            Node("tower_0", 7, new Vec3(-25, 0, 0));
            Node("tower_1", 7, new Vec3(25, 0, 0));

            return Write(names, vertices.ToArray(), indices.ToArray(), shapes.ToArray(), volumes, nodes.ToArray());
        }

        // A bundle as the bridge writes it (see PlacingTests), its meshes included.
        private static byte[] Write(List<string> names, BundleVertex[] vertices, uint[] indices, BundleShape[] shapes, BundleVolume[] volumes, BundleNode[] nodes)
        {
            var blob = new MemoryStream();
            var offsets = new uint[names.Count + 1];
            for (int i = 0; i < names.Count; i++)
            {
                offsets[i] = (uint)blob.Length;
                byte[] bytes = Encoding.UTF8.GetBytes(names[i]);
                blob.Write(bytes, 0, bytes.Length);
            }
            offsets[names.Count] = (uint)blob.Length;
            var sections = new List<(string id, uint stride, byte[] data, long count)>
            {
                ("META", 1, Encoding.UTF8.GetBytes("{\"topVolume\":0,\"source\":\"made by a test of levels\",\"sourceFormat\":\"root\"}"), 1),
                ("STRO", 4, Bytes(offsets), offsets.Length),
                ("STRB", 1, blob.ToArray(), blob.Length),
                ("VERT", (uint)Marshal.SizeOf<BundleVertex>(), Bytes(vertices), vertices.Length),
                ("INDX", 4, Bytes(indices), indices.Length),
                ("SHPS", (uint)Marshal.SizeOf<BundleShape>(), Bytes(shapes), shapes.Length),
                ("MATS", (uint)Marshal.SizeOf<BundleMaterial>(), new byte[0], 0),
                ("VOLS", (uint)Marshal.SizeOf<BundleVolume>(), Bytes(volumes), volumes.Length),
                ("NODE", (uint)Marshal.SizeOf<BundleNode>(), Bytes(nodes), nodes.Length),
            };
            var file = new MemoryStream();
            var w = new BinaryWriter(file);
            w.Write(Encoding.ASCII.GetBytes("RVB0"));
            w.Write((uint)DetectorBundle.SupportedSchema);
            w.Write((uint)sections.Count);
            w.Write(0u);
            long at = 16 + 32 * sections.Count;
            foreach (var s in sections)
            {
                w.Write(Encoding.ASCII.GetBytes(s.id));
                w.Write(s.stride);
                w.Write((ulong)at);
                w.Write((ulong)s.data.Length);
                w.Write((ulong)s.count);
                at += s.data.Length;
            }
            foreach (var s in sections) w.Write(s.data);
            w.Flush();
            return file.ToArray();
        }

        private static byte[] Bytes<T>(T[] records) where T : struct => MemoryMarshal.AsBytes(new ReadOnlySpan<T>(records)).ToArray();

        // The detector in the scene, drawn at three levels (a module's own placement is the third; at one, each
        // part is drawn as one solid of its own), nothing selected; on disposal the selection is put back as it
        // was, then the detector goes.
        private sealed class Scene : IDisposable
        {
            public GameObject Host { get; private set; }
            public DetectorRenderer Detector { get; private set; }
            private readonly string directory, path;
            private readonly int visLevel;
            private readonly Object[] selection = Selection.objects;

            public Scene(int visLevel = 3)
            {
                this.visLevel = visLevel;
                directory = Path.Combine(Path.GetTempPath(), "rootview-pick-level-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                path = Path.Combine(directory, "layered.rvb");
                File.WriteAllBytes(path, LayeredDetector());
                // A build that fails takes its object with it: left in the scene, a detector of the same name and
                // place would be the one the next tests find in place of their own.
                try { Make(); }
                catch
                {
                    Dispose();
                    throw;
                }
                Selection.activeObject = null;
            }

            // selectable as a detector of the scene is (not hidden), and never saved with it
            private void Make()
            {
                Host = new GameObject("pick level test") { hideFlags = HideFlags.DontSave };
                Detector = Host.AddComponent<DetectorRenderer>();
                Detector.ColourSource = ColourSource.File;
                Detector.VisLevel = visLevel;
                Detector.BundlePath = path;
                Detector.Rebuild();
                Assert.That(Detector.Bundle, Is.Not.Null, Detector.LastReport.Error);
                Assert.That(Detector.Subsystems.Count, Is.EqualTo(2), "a tracker and a calorimeter");
            }

            /// <summary>
            /// The detector's object gone, whatever of it was selected with it, and a new one of the same name made
            /// in its place: what going into or out of Play mode does to a detector the scene's file does not hold.
            /// </summary>
            public void MakeAnew()
            {
                Object.DestroyImmediate(Host);
                Make();
            }

            public int Part(string name)
            {
                for (int i = 0; i < Detector.Subsystems.Count; i++)
                    if (Detector.Subsystems[i].Name == name) return i;
                Assert.Fail("no part " + name);
                return -1;
            }

            /// <summary>The place named so, from its part down ("tracker_0", "layer_1").</summary>
            public int Place(params string[] path)
            {
                for (int place = 0; place < Detector.Tree.Count; place++)
                    if (Detector.PlacePath(place).SequenceEqual(path)) return place;
                Assert.Fail("no place " + string.Join(" / ", path));
                return -1;
            }

            /// <summary>The solid drawn by the placement named so, from its part down.</summary>
            public int Solid(params string[] path)
            {
                for (int s = 0; s < Detector.SolidCount; s++)
                    if (Detector.PlacePath(Detector.SolidAt(s).Place).SequenceEqual(path)) return s;
                Assert.Fail("no solid " + string.Join(" / ", path));
                return -1;
            }

            public void Dispose()
            {
                // The selection first: the detector's parts going with something of them selected would move it to the detector.
                Selection.objects = selection;
                Object.DestroyImmediate(Host);
                try { Directory.Delete(directory, true); } catch (IOException) { }
            }
        }

        // ---- the levels ----------------------------------------------------------------------------

        [Test]
        public void EachLevelOfAPartIsOneRunOfItsSolids()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                PlacementTree tree = d.Tree;
                Assert.That(tree.Runs, Is.True);
                Assert.That(d.SolidCount, Is.EqualTo(9), "six modules and a support in the tracker, two towers in the calorimeter");
                Assert.That(tree.Solids, Is.EqualTo(d.SolidCount));
                Assert.That(tree.Count, Is.EqualTo(13), "two parts, two layers, and each solid's own");
                for (int i = 0; i < d.Subsystems.Count; i++)
                {
                    int place = d.Subsystems[i].Place;
                    Assert.That(tree.Depth(place), Is.EqualTo(1), "a part's own place");
                    Assert.That(d.PlaceName(place), Is.EqualTo(d.Subsystems[i].Name));
                    Assert.That(d.SubsystemOfPlace(place), Is.EqualTo(i));
                    Assert.That(tree.SolidCount(place), Is.EqualTo(d.Subsystems[i].Solids), "every solid of the part");
                    for (int s = tree.FirstSolid(place); s < tree.FirstSolid(place) + tree.SolidCount(place); s++)
                        Assert.That(d.SolidAt(s).Subsystem, Is.EqualTo(i), "solid " + s);
                }
                for (int s = 0; s < d.SolidCount; s++)
                {
                    Assert.That(tree.PlaceOf(s), Is.EqualTo(d.SolidAt(s).Place));
                    Assert.That(tree.SolidCount(d.SolidAt(s).Place), Is.EqualTo(1), "a solid's own place holds it alone");
                }

                int tracker = scene.Part("tracker_0"), layer = scene.Place("tracker_0", "layer_1");
                Assert.That(tree.Depth(layer), Is.EqualTo(2));
                Assert.That(tree.SolidCount(layer), Is.EqualTo(3));
                Assert.That(d.TrianglesOf(layer), Is.EqualTo(36), "three boxes of twelve triangles");
                Assert.That(d.TrianglesOf(d.Subsystems[tracker].Place), Is.EqualTo(84));
                Assert.That(d.Bundle.Name(d.Bundle.Volumes[d.VolumeOfPlace(layer)].Name), Is.EqualTo("Layer"));
                Assert.That(tree.Depth(scene.Place("tracker_0", "support_0")), Is.EqualTo(2), "a solid right under its part");
                Assert.That(d.PlaceAlong(tracker, new[] { "layer_1", "module_1" }), Is.EqualTo(scene.Place("tracker_0", "layer_1", "module_1")));
                Assert.That(d.PlaceAlong(tracker, new[] { "layer_1", "module_9" }), Is.EqualTo(layer), "as deep as the names are drawn");
                Assert.That(d.PlaceAlong(tracker, new string[0]), Is.EqualTo(d.Subsystems[tracker].Place));
                // the layer at z = 20 holds three modules 20 cm wide and 4 cm thick, at x = -30, 0 and 30
                Assert.That(d.BoxOfPlace(layer, out Vec3 min, out Vec3 max), Is.True);
                Assert.That(min.X, Is.EqualTo(-40).Within(1e-3));
                Assert.That(max.X, Is.EqualTo(40).Within(1e-3));
                Assert.That(min.Z, Is.EqualTo(18).Within(1e-3));
                Assert.That(max.Z, Is.EqualTo(22).Within(1e-3));
            }
        }

        [Test]
        public void APlaceIsPickedOutAtItsLevelAPartsAsThePartASolidsAsTheSolid()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                int tracker = scene.Part("tracker_0"), layer = scene.Place("tracker_0", "layer_1");
                d.HighlightPlace(layer);
                Assert.That(d.HighlightedPlace, Is.EqualTo(layer));
                Assert.That(d.Highlighted, Is.EqualTo(-1), "not the part");
                Assert.That(d.HighlightedSolid, Is.EqualTo(-1), "nor a single solid");
                Assert.That(d.PickedSolidsDrawn, Is.EqualTo(3), "the layer's three modules");
                Transform drawing = d.ObjectOf(tracker).transform.Find("Picked solid");
                Assert.That(drawing, Is.Not.Null, "drawn under the part's object, so that it moves with it");
                Assert.That(drawing.gameObject.activeSelf, Is.True);
                Mesh mesh = drawing.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.subMeshCount, Is.EqualTo(3), "a piece for each of the two colours, and the whole once more, seen through");
                Assert.That(new[] { mesh.GetIndexCount(0), mesh.GetIndexCount(1) }, Is.EquivalentTo(new uint[] { 72, 36 }), "two modules of one colour, one of the other");
                Assert.That(mesh.GetIndexCount(2), Is.EqualTo(108));

                d.HighlightPlace(d.Subsystems[tracker].Place);
                Assert.That(d.Highlighted, Is.EqualTo(tracker), "a part's own place: the part");
                Assert.That(d.HighlightedPlace, Is.EqualTo(d.Subsystems[tracker].Place));
                Assert.That(d.HighlightedSolid, Is.EqualTo(-1));
                Assert.That(drawing.gameObject.activeSelf, Is.False, "the layer let go");

                int module = scene.Solid("tracker_0", "layer_0", "module_2");
                d.HighlightPlace(d.SolidAt(module).Place);
                Assert.That(d.HighlightedSolid, Is.EqualTo(module), "a solid's own place: the solid");
                Assert.That(d.Highlighted, Is.EqualTo(-1));
                Assert.That(d.HighlightedPlace, Is.EqualTo(d.SolidAt(module).Place));
                Assert.That(d.PickedSolidsDrawn, Is.EqualTo(1));

                d.HighlightPlace(-1);
                Assert.That(d.HighlightedPlace, Is.EqualTo(-1));
                Assert.That(d.HighlightedSolid, Is.EqualTo(-1));
                Assert.That(d.Highlighted, Is.EqualTo(-1));
            }
        }

        [Test]
        public void WhatIsPickedOutIsDrawnUnderThePartAndSaidSoThatItIsNotOutlined()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                var said = new List<MeshRenderer>();
                Action<DetectorRenderer, MeshRenderer> drawn = (renderer, mesh) => { if (renderer == d) said.Add(mesh); };
                DetectorRenderer.PickedDrawn += drawn;
                try
                {
                    DetectorLabels.PickPlace(d, scene.Place("tracker_0", "layer_1"));
                    Assert.That(said.Count, Is.EqualTo(1), "said once it is drawn");
                    Assert.That(said[0] != null, Is.True);
                    Assert.That(said[0].name, Is.EqualTo("Picked solid"));
                    Assert.That(said[0].transform.parent, Is.SameAs(d.ObjectOf(scene.Part("tracker_0")).transform),
                        "a child of the part's object, which is what is selected: Unity would outline it");
                    Assert.That(DetectorLabels.ClickSolid(d, scene.Solid("tracker_0", "layer_1", "module_1")), Is.EqualTo(3));
                    Assert.That(said.Count, Is.EqualTo(2), "said again each time it is drawn");
                    Assert.That(said[1], Is.SameAs(said[0]), "the same drawing, drawn anew");
                }
                finally
                {
                    DetectorRenderer.PickedDrawn -= drawn;
                }
            }
        }

        // ---- one level a click ---------------------------------------------------------------------

        [Test]
        public void ClicksGoFromTheDetectorToItsPartThenOneLevelDownEachToTheSolid()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                int tracker = scene.Part("tracker_0");
                int module = scene.Solid("tracker_0", "layer_1", "module_1");

                Assert.That(DetectorLabels.ClickSolid(d, module), Is.EqualTo(0), "nothing of the detector selected: the detector itself");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.gameObject));
                Assert.That(DetectorLabels.PickedLevel, Is.EqualTo(0));
                Assert.That(d.HighlightedPlace, Is.EqualTo(-1), "nothing of it picked out");

                Assert.That(DetectorLabels.ClickSolid(d, module), Is.EqualTo(1), "then its part");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(tracker)));
                Assert.That(d.Highlighted, Is.EqualTo(tracker));
                Assert.That(DetectorLabels.Picked, Is.EqualTo("tracker_0"));
                Assert.That(DetectorLabels.PickedLevel, Is.EqualTo(1));

                Assert.That(DetectorLabels.ClickSolid(d, module), Is.EqualTo(2), "then the layer");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(tracker)), "still the part's object, whose Inspector shows the level");
                Assert.That(d.HighlightedPlace, Is.EqualTo(scene.Place("tracker_0", "layer_1")));
                Assert.That(d.Highlighted, Is.EqualTo(-1), "the part let go: the layer alone picked out");
                Assert.That(d.PickedSolidsDrawn, Is.EqualTo(3));
                Assert.That(DetectorLabels.Picked, Is.EqualTo("tracker_0 / Layer"));
                Assert.That(DetectorLabels.PickedPath, Is.EqualTo("tracker_0 / layer_1"));
                Assert.That(DetectorLabels.PickedLevel, Is.EqualTo(2));

                Assert.That(DetectorLabels.ClickSolid(d, module), Is.EqualTo(3), "then the solid");
                Assert.That(d.HighlightedSolid, Is.EqualTo(module));
                Assert.That(DetectorLabels.Picked, Is.EqualTo("tracker_0 / Module"));
                Assert.That(DetectorLabels.PickedPath, Is.EqualTo("tracker_0 / layer_1 / module_1"));
                Assert.That(DetectorLabels.PickedLevel, Is.EqualTo(3));

                Assert.That(DetectorLabels.ClickSolid(d, module), Is.EqualTo(3), "the solid again: it stays");
                Assert.That(d.HighlightedSolid, Is.EqualTo(module));
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(tracker)));
            }
        }

        [Test]
        public void APartDrawnAsOneSolidIsThatSolidInTheInspector()
        {
            using (var scene = new Scene(visLevel: 1))
            {
                DetectorRenderer d = scene.Detector;
                Assert.That(d.SolidCount, Is.EqualTo(2), "each part drawn as a box of its own, nothing it holds");
                int calo = scene.Part("calo_0"), solid = scene.Solid("calo_0");
                Assert.That(d.SolidAt(solid).Place, Is.EqualTo(d.Subsystems[calo].Place), "drawn by the part's own placement");
                Assert.That(d.Tree.SolidOf(d.Subsystems[calo].Place), Is.EqualTo(solid));

                Assert.That(DetectorLabels.ClickSolid(d, solid), Is.EqualTo(0), "the detector itself first");
                Assert.That(DetectorLabels.ClickSolid(d, solid), Is.EqualTo(1), "then the part, which is that solid");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(calo)));
                Assert.That(d.Highlighted, Is.EqualTo(calo), "picked out as the part");
                Assert.That(DetectorPartPanelEditor.SolidShown(d, calo, d.HighlightedSolid, d.HighlightedPlace), Is.EqualTo(solid),
                    "the Inspector shows the solid: its shape, its material, and the material to change it to");

                Assert.That(DetectorLabels.ClickSolid(d, solid), Is.EqualTo(1), "again: it stays, nothing deeper to go to");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(calo)));
                Assert.That(DetectorPartPanelEditor.SolidShown(d, calo, d.HighlightedSolid, d.HighlightedPlace), Is.EqualTo(solid));

                // the solid picked by itself, as the code can: the same
                DetectorLabels.Pick(d, calo, solid);
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(calo)));
                Assert.That(DetectorPartPanelEditor.SolidShown(d, calo, d.HighlightedSolid, d.HighlightedPlace), Is.EqualTo(solid));
            }

            // A part drawn with what it holds is no solid of its own: none is shown until one is picked in it.
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                int tracker = scene.Part("tracker_0"), module = scene.Solid("tracker_0", "layer_1", "module_1");
                Assert.That(d.Tree.SolidOf(d.Subsystems[tracker].Place), Is.EqualTo(-1));
                DetectorLabels.Pick(d, tracker, -1);
                Assert.That(DetectorPartPanelEditor.SolidShown(d, tracker, d.HighlightedSolid, d.HighlightedPlace), Is.EqualTo(-1), "the part");
                DetectorLabels.PickPlace(d, scene.Place("tracker_0", "layer_1"));
                Assert.That(DetectorPartPanelEditor.SolidShown(d, tracker, d.HighlightedSolid, d.HighlightedPlace), Is.EqualTo(-1), "a layer of it");
                DetectorLabels.PickPlace(d, d.SolidAt(module).Place);
                Assert.That(DetectorPartPanelEditor.SolidShown(d, tracker, d.HighlightedSolid, d.HighlightedPlace), Is.EqualTo(module), "a module of the layer");
            }
        }

        [Test]
        public void AClickElsewherePicksTheLevelJustBelowWhatItSharesWithThePicked()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                int calo = scene.Part("calo_0");
                DetectorLabels.PickPlace(d, d.SolidAt(scene.Solid("tracker_0", "layer_1", "module_1")).Place);

                int sibling = scene.Solid("tracker_0", "layer_1", "module_0");
                Assert.That(DetectorLabels.ClickSolid(d, sibling), Is.EqualTo(3), "a module beside it, in the same layer: that module");
                Assert.That(d.HighlightedSolid, Is.EqualTo(sibling));

                Assert.That(DetectorLabels.ClickSolid(d, scene.Solid("tracker_0", "layer_0", "module_2")), Is.EqualTo(2), "a module of the other layer: that layer");
                Assert.That(d.HighlightedPlace, Is.EqualTo(scene.Place("tracker_0", "layer_0")));
                Assert.That(d.HighlightedSolid, Is.EqualTo(-1));

                int support = scene.Solid("tracker_0", "support_0");
                Assert.That(DetectorLabels.ClickSolid(d, support), Is.EqualTo(2), "the support, right under the part: the support itself");
                Assert.That(d.HighlightedSolid, Is.EqualTo(support));

                Assert.That(DetectorLabels.ClickSolid(d, scene.Solid("calo_0", "tower_1")), Is.EqualTo(1), "another part: that part");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(calo)));
                Assert.That(d.Highlighted, Is.EqualTo(calo));
                Assert.That(d.HighlightedSolid, Is.EqualTo(-1));
            }
        }

        [Test]
        public void TheHolderOfThePartsIsNoLevelAndAPartsNamePicksThatPart()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                int tracker = scene.Part("tracker_0"), calo = scene.Part("calo_0");
                int module = scene.Solid("tracker_0", "layer_1", "module_1");
                GameObject holder = d.ObjectOf(tracker).transform.parent.gameObject;
                Assert.That(holder.name, Is.EqualTo("Detector (generated)"));
                Selection.activeObject = holder;
                Assert.That(DetectorLabels.ClickSolid(d, module), Is.EqualTo(1), "the holder stands for the detector itself: its part next");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(tracker)));

                var other = new GameObject("not of the detector") { hideFlags = HideFlags.DontSave };
                try
                {
                    Selection.activeObject = other;
                    Assert.That(DetectorLabels.ClickSolid(d, module), Is.EqualTo(0), "something else selected: the detector itself first");
                    Assert.That(Selection.activeGameObject, Is.SameAs(d.gameObject));
                }
                finally
                {
                    Selection.activeObject = null;
                    Object.DestroyImmediate(other);
                }

                // a part's name (as a click on it does), however deep the clicks had gone: that part
                DetectorLabels.PickPlace(d, d.SolidAt(module).Place);
                DetectorLabels.Pick(d, calo, -1);
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(calo)));
                Assert.That(d.Highlighted, Is.EqualTo(calo));
                Assert.That(d.HighlightedSolid, Is.EqualTo(-1));
                Assert.That(DetectorLabels.PickedLevel, Is.EqualTo(1));
            }
        }

        // ---- kept through a rebuild ----------------------------------------------------------------

        [Test]
        public void APartSelectedIsTheNewPartOfTheSameNameOnceTheDetectorIsBuiltAgain()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                DetectorLabels.Pick(d, scene.Part("calo_0"), -1);
                GameObject before = Selection.activeGameObject;
                Assert.That(before, Is.SameAs(d.ObjectOf(scene.Part("calo_0"))));

                d.Rebuild();
                Assert.That(before == null, Is.True, "the part's object went with the build it was made by");
                GameObject after = Selection.activeGameObject;
                Assert.That(after != null, Is.True, "never an object gone");
                Assert.That(after, Is.SameAs(d.ObjectOf(scene.Part("calo_0"))), "the new part of the same name");
                Assert.That(d.Highlighted, Is.EqualTo(scene.Part("calo_0")), "picked out as it was");
                Assert.That(Selection.objects.All(one => one != null), Is.True);
                Assert.That(SessionState.GetString(KeptKey, string.Empty), Is.Empty, "nothing left remembered");
            }
        }

        [Test]
        public void ALevelPickedInAPartIsPickedAgainAsDeepAsItIsStillDrawn()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                DetectorLabels.PickPlace(d, scene.Place("tracker_0", "layer_1", "module_1"));
                Assert.That(DetectorLabels.PickedPath, Is.EqualTo("tracker_0 / layer_1 / module_1"));

                d.Rebuild();
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(scene.Part("tracker_0"))), "the new tracker");
                Assert.That(d.PlacePath(d.HighlightedPlace), Is.EqualTo(new[] { "tracker_0", "layer_1", "module_1" }), "the same module of the same layer");
                Assert.That(d.HighlightedSolid, Is.EqualTo(scene.Solid("tracker_0", "layer_1", "module_1")));
                Assert.That(DetectorLabels.PickedPath, Is.EqualTo("tracker_0 / layer_1 / module_1"));

                // less detail: the layers drawn whole, the module no longer is — its layer then
                d.VisLevel = 2;
                d.Rebuild();
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(scene.Part("tracker_0"))));
                Assert.That(d.PlacePath(d.HighlightedPlace), Is.EqualTo(new[] { "tracker_0", "layer_1" }), "as deep as it is still drawn");
                Assert.That(d.HighlightedSolid, Is.GreaterThanOrEqualTo(0), "the layer, a single solid now");

                // the detail back: the layer, the level picked last
                d.VisLevel = 3;
                d.Rebuild();
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(scene.Part("tracker_0"))));
                Assert.That(d.PlacePath(d.HighlightedPlace), Is.EqualTo(new[] { "tracker_0", "layer_1" }));
                Assert.That(d.HighlightedSolid, Is.EqualTo(-1), "a volume of three modules again");
                Assert.That(d.PickedSolidsDrawn, Is.EqualTo(3));
                Assert.That(SessionState.GetString(KeptKey, string.Empty), Is.Empty);
            }
        }

        [Test]
        public void APartSelectedIsSelectedAgainInTheDetectorMadeAnew()
        {
            using (var scene = new Scene())
            {
                DetectorLabels.PickPlace(scene.Detector, scene.Place("tracker_0", "layer_1"));
                int before = scene.Detector.gameObject.GetInstanceID();

                scene.MakeAnew();
                DetectorRenderer d = scene.Detector;
                Assert.That(d.gameObject.GetInstanceID(), Is.Not.EqualTo(before), "a new object, of the same name");
                Assert.That(Selection.activeGameObject, Is.SameAs(d.ObjectOf(scene.Part("tracker_0"))), "its tracker selected again");
                Assert.That(d.PlacePath(d.HighlightedPlace), Is.EqualTo(new[] { "tracker_0", "layer_1" }), "and the same layer picked in it");
                Assert.That(Selection.objects.All(one => one != null), Is.True);
                Assert.That(SessionState.GetString(KeptKey, string.Empty), Is.Empty, "nothing left remembered");
            }
        }

        [Test]
        public void WhatIsSelectedWhileTheDetectorIsBuiltStaysSelected()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                var other = new GameObject("selected meanwhile") { hideFlags = HideFlags.DontSave };
                // Once the editor has moved the selection off the part (it was listening first), something else is chosen.
                Action<DetectorRenderer> choose = renderer => { if (renderer == d) Selection.activeObject = other; };
                try
                {
                    DetectorLabels.Pick(d, scene.Part("tracker_0"), -1);
                    DetectorRenderer.PartsGoing += choose;
                    d.Rebuild();
                    Assert.That(Selection.activeGameObject, Is.SameAs(other), "not taken back to the part");
                    Assert.That(SessionState.GetString(KeptKey, string.Empty), Is.Empty, "the part forgotten");
                }
                finally
                {
                    DetectorRenderer.PartsGoing -= choose;
                    Selection.activeObject = null;
                    Object.DestroyImmediate(other);
                }
            }
        }

        [Test]
        public void TheDetectorItselfSelectedStaysSelectedThroughARebuild()
        {
            using (var scene = new Scene())
            {
                DetectorRenderer d = scene.Detector;
                DetectorLabels.SelectDetector(d);
                d.Rebuild();
                Assert.That(Selection.activeGameObject, Is.SameAs(d.gameObject));
                Assert.That(DetectorLabels.PickedLevel, Is.EqualTo(0), "still the detector itself picked");
                Assert.That(d.Highlighted, Is.EqualTo(-1));
                Assert.That(d.HighlightedPlace, Is.EqualTo(-1));
                Assert.That(SessionState.GetString(KeptKey, string.Empty), Is.Empty, "nothing of it to remember");
            }
        }
    }
}
