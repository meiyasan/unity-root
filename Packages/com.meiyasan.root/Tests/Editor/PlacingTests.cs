using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using RootView.Geometry;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// Which part of the detector a point lies in, asked from every core at once (an event's hits and track
    /// points are placed that way), and what is placed of an event with and without the exploded view.
    /// The detector is a small one made here, byte for byte, as the bridge writes a bundle: no ROOT needed.
    /// </summary>
    public sealed class PlacingTests
    {
        // ---- a small detector ----------------------------------------------------------------------

        /// <summary>
        /// A world of 33 parts — more than a volume tests one by one, so the world keeps a grid of them:
        /// 30 stations along the beam, each turned about it and holding 40 sensors (a grid of its own);
        /// a wall beside the beam the length of the detector; an assembly of three sensors with no shape
        /// of its own; and a barrel round the middle two stations, larger than they are.
        /// </summary>
        internal static byte[] SmallDetector()
        {
            var names = new List<string>();
            uint Name(string n) { names.Add(n); return (uint)(names.Count - 1); }
            var shapes = new List<BundleShape>();
            int Shape(string n, double hx, double hy, double hz)
            {
                shapes.Add(new BundleShape
                {
                    Name = Name(n), ClassName = Name("TGeoBBox"),
                    MinX = (float)-hx, MinY = (float)-hy, MinZ = (float)-hz, MaxX = (float)hx, MaxY = (float)hy, MaxZ = (float)hz,
                });
                return shapes.Count - 1;
            }
            var nodes = new List<BundleNode>();
            void Node(string n, int volume, double angleZ, Vec3 at, bool sideways = false)
            {
                double c = Math.Cos(angleZ), s = Math.Sin(angleZ);
                var node = new BundleNode { Name = Name(n), Volume = (uint)volume, M22 = 1, Tx = at.X, Ty = at.Y, Tz = at.Z };
                node.M00 = c; node.M01 = -s; node.M10 = s; node.M11 = c;
                if (sideways) { node.M00 = 0; node.M01 = 0; node.M02 = 1; node.M10 = 0; node.M11 = 1; node.M12 = 0; node.M20 = -1; node.M21 = 0; node.M22 = 0; }
                nodes.Add(node);
            }

            int world = Shape("world", 1000, 1000, 1000), station = Shape("station", 50, 50, 10), sensor = Shape("sensor", 5, 8, 1),
                wall = Shape("wall", 5, 60, 950), barrel = Shape("barrel", 70, 70, 60);
            const uint Opaque = 0xFF808080;
            var volumes = new BundleVolume[6];
            // 0 the world, 1 a station, 2 a sensor, 3 the wall, 4 the assembly, 5 the barrel
            volumes[2] = new BundleVolume { Name = Name("Sensor"), Shape = sensor, Material = -1, Rgba = Opaque };
            volumes[3] = new BundleVolume { Name = Name("Wall"), Shape = wall, Material = -1, Rgba = Opaque };
            volumes[5] = new BundleVolume { Name = Name("Barrel"), Shape = barrel, Material = -1, Rgba = Opaque };

            volumes[1] = new BundleVolume { Name = Name("Station"), Shape = station, Material = -1, Rgba = Opaque, FirstNode = (uint)nodes.Count, NodeCount = 40 };
            for (int i = 0; i < 40; i++) Node("sensor_" + i, 2, 0, new Vec3(-42 + 12 * (i % 8), -40 + 20 * (i / 8), i % 2 == 0 ? -5 : 5));

            volumes[4] = new BundleVolume { Name = Name("Endcap"), Shape = -1, Material = -1, Rgba = Opaque, Flags = VolumeFlags.Assembly, FirstNode = (uint)nodes.Count, NodeCount = 3 };
            for (int i = 0; i < 3; i++) Node("endcap_sensor_" + i, 2, 0, new Vec3(-20 + 20 * i, 0, 0));

            volumes[0] = new BundleVolume
            {
                Name = Name("World"), Shape = world, Material = -1, Rgba = Opaque, Flags = VolumeFlags.Visible | VolumeFlags.VisibleDaughters,
                FirstNode = (uint)nodes.Count, NodeCount = 33,
            };
            for (int k = 0; k < 30; k++) Node("station_" + k, 1, 7.0 * k * Math.PI / 180, new Vec3(0, 0, -870 + 60 * k), sideways: k == 11);
            Node("wall", 3, 0, new Vec3(60, 0, 0));
            Node("endcap", 4, 0, new Vec3(0, 0, 960));
            Node("barrel", 5, 0, new Vec3(0, 0, 0));

            return Write(names, shapes.ToArray(), volumes, nodes.ToArray());
        }

        // The bundle's layout: a header, a table of sections, the sections (see DetectorBundle.Parse).
        private static byte[] Write(List<string> names, BundleShape[] shapes, BundleVolume[] volumes, BundleNode[] nodes)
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
                ("META", 1, Encoding.UTF8.GetBytes("{\"topVolume\":0,\"source\":\"made by a test\",\"sourceFormat\":\"gdml\"}"), 1),
                ("STRO", 4, Bytes(offsets), offsets.Length),
                ("STRB", 1, blob.ToArray(), blob.Length),
                ("VERT", (uint)Marshal.SizeOf<BundleVertex>(), new byte[0], 0),
                ("INDX", 4, new byte[0], 0),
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

        // Points over the whole detector, and as many again inside a station (most of them in its sensors' rows).
        private static List<Vec3> Points(int count, int seed)
        {
            var random = new System.Random(seed);
            var points = new List<Vec3>();
            for (int i = 0; i < count / 2; i++)
                points.Add(new Vec3(random.NextDouble() * 160 - 80, random.NextDouble() * 160 - 80, random.NextDouble() * 2000 - 1000));
            for (int i = 0; i < count / 2; i++)
            {
                int k = random.Next(30);
                double angle = 7.0 * k * Math.PI / 180, x = random.NextDouble() * 100 - 50, y = random.NextDouble() * 100 - 50, z = random.NextDouble() * 20 - 10;
                points.Add(new Vec3(Math.Cos(angle) * x - Math.Sin(angle) * y, Math.Sin(angle) * x + Math.Cos(angle) * y, -870 + 60 * k + z));
            }
            return points;
        }

        // ---- the walk, from many threads -----------------------------------------------------------

        // The answer without boxes or grids: every volume tried in turn, the smallest shape holding the point.
        private static int EveryVolumeTried(DetectorBundle bundle, Vec3 at)
        {
            BundleVolume world = bundle.Volumes[bundle.TopVolume];
            int best = -1;
            double bestSize = double.MaxValue;
            for (uint k = 0; k < world.NodeCount; k++)
            {
                BundleNode node = bundle.Nodes[world.FirstNode + k];
                double size = SmallestBelow(bundle, (int)node.Volume, ToDaughter(node, at));
                if (size < bestSize) { bestSize = size; best = (int)k; }
            }
            return best;
        }

        private static double SmallestBelow(DetectorBundle bundle, int v, Vec3 p)
        {
            BundleVolume volume = bundle.Volumes[v];
            double best = double.PositiveInfinity;
            if (volume.Shape >= 0)
            {
                BundleShape s = bundle.Shapes[volume.Shape];
                if (p.X >= s.MinX && p.X <= s.MaxX && p.Y >= s.MinY && p.Y <= s.MaxY && p.Z >= s.MinZ && p.Z <= s.MaxZ)
                    best = (double)(s.MaxX - s.MinX) * (s.MaxY - s.MinY) * (s.MaxZ - s.MinZ);
            }
            for (uint k = 0; k < volume.NodeCount; k++)
            {
                BundleNode node = bundle.Nodes[volume.FirstNode + k];
                best = Math.Min(best, SmallestBelow(bundle, (int)node.Volume, ToDaughter(node, p)));
            }
            return best;
        }

        private static Vec3 ToDaughter(BundleNode n, Vec3 p)
        {
            double x = p.X - n.Tx, y = p.Y - n.Ty, z = p.Z - n.Tz;
            return new Vec3(n.M00 * x + n.M10 * y + n.M20 * z, n.M01 * x + n.M11 * y + n.M21 * z, n.M02 * x + n.M12 * y + n.M22 * z);
        }

        [Test]
        public void ThePartAPointLiesInIsTheSameAskedFromEveryCoreAtOnceAsFromOne()
        {
            byte[] file = SmallDetector();
            List<Vec3> points = Points(20000, 11);
            // one thread, on a geometry of its own: its boxes and grids made as the points need them
            DetectorBundle alone = DetectorBundle.Parse(file);
            var once = new int[points.Count];
            for (int i = 0; i < points.Count; i++) once[i] = CollectionPlaces.SubsystemAt(alone, points[i]);
            var seen = new HashSet<int>(once);
            foreach (int part in new[] { -1, 0, 14, 15, 29, 30, 32 }) Assert.That(seen, Does.Contain(part), "points in part " + part);
            for (int i = 0; i < points.Count; i += 7)
                Assert.That(once[i], Is.EqualTo(EveryVolumeTried(alone, points[i])), "the boxes and grids find what every volume tried finds, at " + points[i]);

            // many threads, each round on a geometry read afresh: its boxes and grids made while the others ask
            for (int round = 0; round < 4; round++)
            {
                DetectorBundle shared = DetectorBundle.Parse(file);
                var many = new int[points.Count];
                Parallel.For(0, points.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(4, Environment.ProcessorCount) },
                    i => many[i] = CollectionPlaces.SubsystemAt(shared, points[i]));
                for (int i = 0; i < points.Count; i++)
                    Assert.That(many[i], Is.EqualTo(once[i]), $"round {round}: the point {points[i]} from every core");
            }

            // two geometries asked in turn: each its own answers
            DetectorBundle other = DetectorBundle.Parse(file);
            Assert.That(CollectionPlaces.SubsystemAt(alone, points[3]), Is.EqualTo(once[3]));
            Assert.That(CollectionPlaces.SubsystemAt(other, points[3]), Is.EqualTo(once[3]));
        }

        [Test]
        public void TheSmallestPartHoldingAPointIsItsAndAnAssemblyIsItsDaughters()
        {
            DetectorBundle bundle = DetectorBundle.Parse(SmallDetector());
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(0, 0, -690)), Is.EqualTo(3), "in station 3");
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(0, 0, -660)), Is.EqualTo(-1), "between stations 3 and 4: in none");
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(0, 0, 30)), Is.EqualTo(15), "station 15 in the barrel: the station, the smaller");
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(0, 0, 0)), Is.EqualTo(32), "between stations 14 and 15: the barrel");
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(60, 0, 500)), Is.EqualTo(30), "the wall");
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(20, 0, 960)), Is.EqualTo(31), "a sensor of the assembly");
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(10, 0, 960)), Is.EqualTo(-1), "between the assembly's sensors");
            Assert.That(CollectionPlaces.SubsystemAt(bundle, new Vec3(0, 0, 2000)), Is.EqualTo(-1), "outside the world");
        }

        // ---- what is placed of an event ------------------------------------------------------------

        private sealed class SmallScene : IDisposable
        {
            public readonly GameObject Host;
            public readonly DetectorRenderer Detector;
            private readonly string directory;

            public SmallScene()
            {
                directory = Path.Combine(Path.GetTempPath(), "rootview-placing-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "small.rvb");
                File.WriteAllBytes(path, SmallDetector());
                Host = new GameObject("placing test") { hideFlags = HideFlags.HideAndDontSave };
                Detector = Host.AddComponent<DetectorRenderer>();
                Detector.BundlePath = path;
                Detector.Rebuild();
                Assert.That(Detector.Bundle, Is.Not.Null, Detector.LastReport.Error);
                Assert.That(Detector.Subsystems.Count, Is.EqualTo(33), "a part for each of the world's daughters");
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Host);
                try { Directory.Delete(directory, true); } catch (IOException) { }
            }
        }

        // An event of many hits (more than one block of those placed at once) and a track along the beam through
        // stations 3 and 4 and the gap between them, after many points elsewhere.
        private static Event ManyHitsAndATrack(out int trackFirst, out int trackCount)
        {
            var b = new EventBuilder();
            b.Header.Source = "placing test";
            int particle = b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = 1, Pdg = 13, Charge = -1, Mass = 0.106, Parent = -1, Momentum = new Vec3(0, 0, 5) });
            int other = b.Add(new Particle { Stage = Stage.Simulation, Collection = "MCParticles", Id = 2, Pdg = 13, Charge = 1, Mass = 0.106, Parent = -1, Momentum = new Vec3(1, 0, 0) });
            List<Vec3> points = Points(3000, 5);
            for (int i = 0; i < points.Count; i++)
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerHits", Id = 100 + i, Position = points[i], Energy = 1e-4, Particle = other });
            for (int i = 0; i < points.Count; i++)
                b.Add(new TrackPoint { Stage = Stage.Simulation, Collection = "MCParticles", Position = points[i], PathLength = i, Owner = new ItemRef(ItemKind.Particle, other) });
            trackFirst = points.Count;
            trackCount = 0;
            for (double z = -699; z <= -621; z += 2, trackCount++)
                b.Add(new TrackPoint { Stage = Stage.Simulation, Collection = "MCParticles", Position = new Vec3(0, 0, z), PathLength = z + 699, Owner = new ItemRef(ItemKind.Particle, particle) });
            return b.Build();
        }

        private static int PlacedInSlices(Event e, DetectorRenderer detector)
        {
            int slices = 1;
            while (!ExplodedPlaces.PlaceAhead(e, detector, 0)) Assert.That(++slices, Is.LessThan(1000), "placing comes to an end");
            return slices;
        }

        [Test]
        public void AnEventsHitsArePlacedForEveryEventAndItsTrackPointsOnlyWhileTheDetectorIsExploded()
        {
            using (var scene = new SmallScene())
            {
                DetectorRenderer detector = scene.Detector;
                Event e = ManyHitsAndATrack(out _, out _);
                Assert.That(ExplodedPlaces.IsPlaced(e, detector), Is.False, "nothing placed yet");

                // not exploded: the hits, a slice at a time
                Assert.That(PlacedInSlices(e, detector), Is.GreaterThan(1), "3000 hits given no time: more than one slice");
                Assert.That(ExplodedPlaces.IsPlaced(e, detector), Is.True, "the hits are all showing it needs");
                for (int i = 0; i < e.Hits.Count; i += 13)
                    Assert.That(ExplodedPlaces.PartOfHit(e, detector, i), Is.EqualTo(CollectionPlaces.SubsystemAt(detector.Bundle, e.Hits.Position[i])), "hit " + i);

                // exploded: the track points too, which were not placed
                detector.SetSubsystemOffset(3, new Vec3(0, 0, -30));
                Assert.That(ExplodedPlaces.IsPlaced(e, detector), Is.False, "exploded, its track points are needed and not placed yet");
                Assert.That(PlacedInSlices(e, detector), Is.GreaterThan(1), "3000 track points given no time: more than one slice");
                Assert.That(ExplodedPlaces.IsPlaced(e, detector), Is.True);

                // back together: still placed
                detector.SetSubsystemOffset(3, Vec3.Zero);
                Assert.That(ExplodedPlaces.IsPlaced(e, detector), Is.True);

                // the detector read again: its parts are found again
                detector.Rebuild();
                Assert.That(ExplodedPlaces.IsPlaced(e, detector), Is.False, "placed in a geometry no longer shown");
                Assert.That(ExplodedPlaces.PlaceAhead(e, detector, double.MaxValue), Is.True, "given all the time it needs: at once");
                Assert.That(ExplodedPlaces.IsPlaced(e, detector), Is.True);
            }
        }

        [Test]
        public void TheCollectionsPartsAreFoundAgainOnceTheDetectorIsReadAgain()
        {
            using (var scene = new SmallScene())
            {
                DetectorRenderer detector = scene.Detector;
                Event e = ManyHitsAndATrack(out _, out _);
                IReadOnlyDictionary<string, string> first = CollectionPlaces.Of(e, detector);
                Assert.That(first.ContainsKey("TrackerHits"), Is.True, "the hits' collection lies in a part");
                Assert.That(CollectionPlaces.Of(e, detector), Is.SameAs(first), "the same event in the same geometry: found once");

                // the detector read again (another file, or the same numbered differently): found again in it
                detector.Rebuild();
                IReadOnlyDictionary<string, string> again = CollectionPlaces.Of(e, detector);
                Assert.That(again, Is.Not.SameAs(first), "placed in a geometry no longer shown");
                Assert.That(again["TrackerHits"], Is.EqualTo(first["TrackerHits"]), "the same file: the same part");
            }
        }

        [Test]
        public void ATrackIsDrawnWithThePartsItRunsThroughAndStretchedAcrossTheGapBetween()
        {
            using (var scene = new SmallScene())
            {
                DetectorRenderer detector = scene.Detector;
                Event e = ManyHitsAndATrack(out int first, out int count);
                var drawn = new List<Vec3>();
                // shown first with nothing exploded: its hits placed, not its points
                Assert.That(ExplodedPlaces.PartOfHit(e, detector, 0), Is.EqualTo(CollectionPlaces.SubsystemAt(detector.Bundle, e.Hits.Position[0])));
                ExplodedPlaces.Track(e, detector, first, count, drawn);
                for (int k = 0; k < count; k++) Assert.That(drawn[k], Is.EqualTo(e.TrackPoints.Position[first + k]), "not exploded: where the event puts it");

                detector.SetSubsystemOffset(3, new Vec3(0, 0, -30));
                detector.SetSubsystemOffset(4, new Vec3(0, 0, 30));
                ExplodedPlaces.Track(e, detector, first, count, drawn);
                Assert.That(drawn.Count, Is.EqualTo(count));
                for (int k = 0; k < count; k++)
                {
                    Vec3 at = e.TrackPoints.Position[first + k];
                    double s = e.TrackPoints.PathLength[first + k];
                    double shift = at.Z < -680 ? -30 : at.Z > -640 ? 30 : -30 + 60 * (s - 18) / (60 - 18);
                    Assert.That(drawn[k].X, Is.EqualTo(0).Within(1e-9));
                    Assert.That(drawn[k].Z, Is.EqualTo(at.Z + shift).Within(1e-9), $"the point at z {at.Z}: moved {shift}");
                }
                // a hit moves with its part
                int inThree = -1;
                for (int i = 0; i < e.Hits.Count && inThree < 0; i++) if (ExplodedPlaces.PartOfHit(e, detector, i) == 3) inThree = i;
                Assert.That(inThree, Is.GreaterThanOrEqualTo(0), "a hit in station 3");
                Assert.That(ExplodedPlaces.Hit(e, detector, inThree), Is.EqualTo(e.Hits.Position[inThree] + new Vec3(0, 0, -30)));
            }
        }
    }
}
