using System;
using System.Collections.Generic;
using System.Threading;
using RootView.Geometry;
using RootView.Physics;

namespace RootView.Rendering
{
    /// <summary>
    /// Which part of the detector each of an event's collections belongs to, found from where its
    /// items lie: a point is carried down the geometry's own volume tree — the whole tree, sensors
    /// and tiles included, not only what is drawn — into every volume whose box holds it, and the
    /// smallest volume reached says which part it is in (a sensor's box is tiny; the box of the
    /// support tube or the solenoid the sensor sits inside spans everything within it and loses). A
    /// collection is placed in the part most of its hits are in. Nothing is read into the names — a
    /// file calls its collections what it likes, and the detector its parts what the geometry does;
    /// what joins them is position. Collections with nothing inside any volume (the particles, a
    /// vertex) are left unplaced.
    ///
    /// A volume with many daughters (a layer of thousands of staves) keeps a grid of its daughters'
    /// boxes, made the first time a point reaches it, so that a point tests only the daughters near
    /// it: without it a point cost 1.7 ms on a large detector and an event of 38,000 points a minute.
    /// </summary>
    public static class CollectionPlaces
    {
        private static Event placedFor;
        private static DetectorRenderer placedIn;
        private static DetectorBundle placesOf; // placedIn's geometry when places were found in it
        private static Dictionary<string, string> places;

        // ---- boxes of volumes and grids of daughters, per bundle ----------------------------------

        private struct Box
        {
            public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
            public bool Empty => !(MaxX >= MinX);
            public static Box None => new Box { MinX = double.MaxValue, MinY = double.MaxValue, MinZ = double.MaxValue, MaxX = double.MinValue, MaxY = double.MinValue, MaxZ = double.MinValue };
            public void Add(double x, double y, double z)
            {
                MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y); MinZ = Math.Min(MinZ, z);
                MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y); MaxZ = Math.Max(MaxZ, z);
            }
            public bool Holds(Vec3 p) => p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY && p.Z >= MinZ && p.Z <= MaxZ;
        }

        // A volume's daughters on a grid over the box they fill, in the volume's own frame.
        private sealed class DaughterGrid
        {
            public Box Over;
            public int Nx, Ny, Nz;
            public List<int>[] Cells;
            public List<int> Cell(Vec3 p)
            {
                if (!Over.Holds(p)) return null;
                int x = Math.Min(Nx - 1, (int)((p.X - Over.MinX) / (Over.MaxX - Over.MinX + 1e-12) * Nx));
                int y = Math.Min(Ny - 1, (int)((p.Y - Over.MinY) / (Over.MaxY - Over.MinY + 1e-12) * Ny));
                int z = Math.Min(Nz - 1, (int)((p.Z - Over.MinZ) / (Over.MaxZ - Over.MinZ + 1e-12) * Nz));
                return Cells[x + Nx * (y + Ny * z)];
            }
        }

        private const int GridAbove = 24; // a volume with more daughters than this gets a grid

        // One bundle's boxes of volumes and grids of daughters, each made the first time a point needs it
        // and only read after. An event's points are placed on every core at once (ExplodedPlaces): what is
        // made is made under a lock and handed to the other threads whole.
        private sealed class VolumeLookup
        {
            public readonly DetectorBundle Bundle;
            public readonly Box[] Boxes; // each volume's box in its own frame: its shape and all below it
            public readonly bool[] BoxDone;
            public readonly DaughterGrid[] Grids;

            public VolumeLookup(DetectorBundle bundle)
            {
                Bundle = bundle;
                Boxes = new Box[bundle.Volumes.Length];
                BoxDone = new bool[bundle.Volumes.Length];
                Grids = new DaughterGrid[bundle.Volumes.Length];
            }
        }

        private static VolumeLookup lookup;
        private static readonly object making = new object();

        private static VolumeLookup LookupOf(DetectorBundle bundle)
        {
            VolumeLookup l = Volatile.Read(ref lookup);
            if (l != null && ReferenceEquals(l.Bundle, bundle)) return l;
            lock (making)
            {
                if (lookup == null || !ReferenceEquals(lookup.Bundle, bundle)) Volatile.Write(ref lookup, new VolumeLookup(bundle));
                return lookup;
            }
        }

        // A volume's box in its own frame, its daughters' included (an assembly has no shape of its own).
        private static Box BoxOf(VolumeLookup l, int v)
        {
            if (Volatile.Read(ref l.BoxDone[v])) return l.Boxes[v];
            lock (making) return MakeBox(l, v, 0);
        }

        private static Box MakeBox(VolumeLookup l, int v, int depth)
        {
            if (l.BoxDone[v]) return l.Boxes[v];
            DetectorBundle bundle = l.Bundle;
            Box box = Box.None;
            BundleVolume volume = bundle.Volumes[v];
            if (volume.Shape >= 0 && volume.Shape < bundle.Shapes.Length)
            {
                BundleShape s = bundle.Shapes[volume.Shape];
                box.Add(s.MinX, s.MinY, s.MinZ);
                box.Add(s.MaxX, s.MaxY, s.MaxZ);
            }
            if (depth < 64)
                for (uint k = 0; k < volume.NodeCount; k++)
                {
                    BundleNode node = bundle.Nodes[volume.FirstNode + k];
                    Box child = MakeBox(l, (int)node.Volume, depth + 1);
                    if (!child.Empty) AddPlaced(ref box, child, node);
                }
            l.Boxes[v] = box;
            Volatile.Write(ref l.BoxDone[v], true);
            return box;
        }

        // A daughter's box, placed in its mother's frame: the box round its eight placed corners.
        private static void AddPlaced(ref Box into, Box child, in BundleNode node)
        {
            for (int c = 0; c < 8; c++)
            {
                Vec3 p = node.Transform(new Vec3((c & 1) == 0 ? child.MinX : child.MaxX, (c & 2) == 0 ? child.MinY : child.MaxY, (c & 4) == 0 ? child.MinZ : child.MaxZ));
                into.Add(p.X, p.Y, p.Z);
            }
        }

        private static DaughterGrid GridOf(VolumeLookup l, int v)
        {
            DaughterGrid made = Volatile.Read(ref l.Grids[v]);
            if (made != null) return made;
            lock (making)
            {
                if (l.Grids[v] == null) Volatile.Write(ref l.Grids[v], MakeGrid(l, v));
                return l.Grids[v];
            }
        }

        private static DaughterGrid MakeGrid(VolumeLookup l, int v)
        {
            DetectorBundle bundle = l.Bundle;
            BundleVolume volume = bundle.Volumes[v];
            int n = (int)volume.NodeCount;
            var placed = new Box[n];
            Box over = Box.None;
            for (int k = 0; k < n; k++)
            {
                BundleNode node = bundle.Nodes[volume.FirstNode + (uint)k];
                Box child = BoxOf(l, (int)node.Volume);
                Box p = Box.None;
                if (!child.Empty) AddPlaced(ref p, child, node);
                placed[k] = p;
                if (!p.Empty) { over.Add(p.MinX, p.MinY, p.MinZ); over.Add(p.MaxX, p.MaxY, p.MaxZ); }
            }
            int side = Math.Max(1, Math.Min(64, (int)Math.Ceiling(Math.Pow(n / 2.0, 1.0 / 3.0))));
            // More cells along the box's longer sides.
            double ex = over.MaxX - over.MinX, ey = over.MaxY - over.MinY, ez = over.MaxZ - over.MinZ, mean = Math.Max(1e-9, (ex + ey + ez) / 3);
            var grid = new DaughterGrid
            {
                Over = over,
                Nx = Math.Max(1, Math.Min(128, (int)Math.Round(side * ex / mean))),
                Ny = Math.Max(1, Math.Min(128, (int)Math.Round(side * ey / mean))),
                Nz = Math.Max(1, Math.Min(128, (int)Math.Round(side * ez / mean))),
            };
            grid.Cells = new List<int>[grid.Nx * grid.Ny * grid.Nz];
            for (int i = 0; i < grid.Cells.Length; i++) grid.Cells[i] = new List<int>();
            if (!over.Empty)
                for (int k = 0; k < n; k++)
                {
                    Box p = placed[k];
                    if (p.Empty) continue;
                    int x0 = Cell(p.MinX, over.MinX, over.MaxX, grid.Nx), x1 = Cell(p.MaxX, over.MinX, over.MaxX, grid.Nx);
                    int y0 = Cell(p.MinY, over.MinY, over.MaxY, grid.Ny), y1 = Cell(p.MaxY, over.MinY, over.MaxY, grid.Ny);
                    int z0 = Cell(p.MinZ, over.MinZ, over.MaxZ, grid.Nz), z1 = Cell(p.MaxZ, over.MinZ, over.MaxZ, grid.Nz);
                    for (int x = x0; x <= x1; x++)
                        for (int y = y0; y <= y1; y++)
                            for (int z = z0; z <= z1; z++)
                                grid.Cells[x + grid.Nx * (y + grid.Ny * z)].Add(k);
                }
            return grid;
        }

        private static int Cell(double value, double low, double high, int n) =>
            Math.Max(0, Math.Min(n - 1, (int)((value - low) / (high - low + 1e-12) * n)));

        // ---- the walk -----------------------------------------------------------------------------

        /// <summary>The subsystem (a daughter of the world, as <see cref="DetectorRenderer.Subsystems"/> numbers them) of the smallest volume whose box holds a point (detector frame, cm), or -1.</summary>
        public static int SubsystemAt(DetectorRenderer detector, Vec3 at) => SubsystemAt(detector != null ? detector.Bundle : null, at);

        /// <summary>The same, in a detector's bundle; several threads may ask at once.</summary>
        public static int SubsystemAt(DetectorBundle bundle, Vec3 at)
        {
            if (bundle == null || bundle.Volumes == null || bundle.TopVolume < 0 || bundle.TopVolume >= bundle.Volumes.Length) return -1;
            VolumeLookup l = LookupOf(bundle);
            BundleVolume world = bundle.Volumes[bundle.TopVolume];
            int best = -1;
            double bestSize = double.MaxValue;
            void Try(int k)
            {
                BundleNode node = bundle.Nodes[world.FirstNode + (uint)k];
                double size = Smallest(l, (int)node.Volume, ToDaughter(node, at), 0);
                if (size < bestSize) { bestSize = size; best = k; }
            }
            if (world.NodeCount > GridAbove)
            {
                List<int> near = GridOf(l, bundle.TopVolume).Cell(at);
                if (near != null) foreach (int k in near) Try(k);
            }
            else for (int k = 0; k < world.NodeCount; k++) Try(k);
            return best;
        }

        // Mother point to daughter point: the node's rotation is orthonormal, so its transpose undoes it.
        private static Vec3 ToDaughter(in BundleNode n, Vec3 p)
        {
            double x = p.X - n.Tx, y = p.Y - n.Ty, z = p.Z - n.Tz;
            return new Vec3(n.M00 * x + n.M10 * y + n.M20 * z, n.M01 * x + n.M11 * y + n.M21 * z, n.M02 * x + n.M12 * y + n.M22 * z);
        }

        // The size of the smallest shape's box, in this volume or below it, that holds the point; +inf if none does.
        private static double Smallest(VolumeLookup l, int volumeIndex, Vec3 p, int depth)
        {
            DetectorBundle bundle = l.Bundle;
            if (depth > 64 || volumeIndex < 0 || volumeIndex >= bundle.Volumes.Length) return double.PositiveInfinity;
            if (!BoxOf(l, volumeIndex).Holds(p)) return double.PositiveInfinity; // nothing in or below it is here
            BundleVolume volume = bundle.Volumes[volumeIndex];
            double best = double.PositiveInfinity;
            if (volume.Shape >= 0 && volume.Shape < bundle.Shapes.Length)
            {
                BundleShape shape = bundle.Shapes[volume.Shape];
                if (p.X >= shape.MinX && p.X <= shape.MaxX && p.Y >= shape.MinY && p.Y <= shape.MaxY && p.Z >= shape.MinZ && p.Z <= shape.MaxZ)
                    best = (double)(shape.MaxX - shape.MinX) * (shape.MaxY - shape.MinY) * (shape.MaxZ - shape.MinZ);
            }
            if (volume.NodeCount == 0) return best;
            void Try(uint k)
            {
                BundleNode node = bundle.Nodes[volume.FirstNode + k];
                double below = Smallest(l, (int)node.Volume, ToDaughter(node, p), depth + 1);
                if (below < best) best = below;
            }
            if (volume.NodeCount > GridAbove)
            {
                List<int> near = GridOf(l, volumeIndex).Cell(p);
                if (near != null) foreach (int k in near) Try((uint)k);
            }
            else for (uint k = 0; k < volume.NodeCount; k++) Try(k);
            return best;
        }

        /// <summary>Collection name → subsystem name, for the collections of this event that lie in a part of this detector.</summary>
        public static IReadOnlyDictionary<string, string> Of(Event e, DetectorRenderer detector)
        {
            if (e == null || detector == null || detector.Bundle == null) return new Dictionary<string, string>();
            if (ReferenceEquals(e, placedFor) && ReferenceEquals(detector, placedIn) && ReferenceEquals(detector.Bundle, placesOf) && places != null) return places;
            var votes = new Dictionary<string, Dictionary<int, int>>();
            // Up to so many of a collection, taken evenly along it (its first items may all be one disk's).
            const int sample = 200;
            var total = new Dictionary<string, int>();
            var seen = new Dictionary<string, int>();
            for (int i = 0; i < e.Hits.Count; i++) { string c = e.CollectionName(ItemKind.Hit, i); total.TryGetValue(c, out int n); total[c] = n + 1; }
            for (int i = 0; i < e.Clusters.Count; i++) { string c = e.CollectionName(ItemKind.Cluster, i); total.TryGetValue(c, out int n); total[c] = n + 1; }
            void Vote(string collection, Vec3 at)
            {
                seen.TryGetValue(collection, out int n);
                seen[collection] = n + 1;
                int all = total[collection];
                if (all > sample && (n * sample) / all == ((n - 1) * sample) / all) return; // not one of the evenly spaced
                int part = SubsystemAt(detector, at);
                if (part < 0) return;
                if (!votes.TryGetValue(collection, out Dictionary<int, int> counts)) votes[collection] = counts = new Dictionary<int, int>();
                counts.TryGetValue(part, out int v);
                counts[part] = v + 1;
            }
            for (int i = 0; i < e.Hits.Count; i++) Vote(e.CollectionName(ItemKind.Hit, i), e.Hits.Position[i]);
            for (int i = 0; i < e.Clusters.Count; i++) Vote(e.CollectionName(ItemKind.Cluster, i), e.Clusters.Position[i]);
            IReadOnlyList<DetectorRenderer.Subsystem> parts = detector.Subsystems;
            var found = new Dictionary<string, string>();
            foreach (KeyValuePair<string, Dictionary<int, int>> vote in votes)
            {
                int most = -1, at = -1;
                foreach (KeyValuePair<int, int> count in vote.Value)
                    if (count.Value > most) { most = count.Value; at = count.Key; }
                if (at >= 0 && at < parts.Count) found[vote.Key] = parts[at].Name;
            }
            placedFor = e;
            placedIn = detector;
            placesOf = detector.Bundle;
            return places = found;
        }
    }
}
