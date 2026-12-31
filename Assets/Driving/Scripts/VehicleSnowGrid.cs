using UnityEngine;

namespace Driving
{
    // Keep source vertex numbers so settling, erosion UVs and the articulated seam
    // use exactly the same samples as the original snow sheet.
    internal static class VehicleSnowGrid
    {
        internal static int RoofStep(bool distant) => distant ? 8 : 4;

        internal static bool IsRoof(Mesh mesh) =>
            mesh.name is "Snow Front Roof" or "Snow Rear Roof" && mesh.vertexCount % (BusBellows.SnowColumns + 1) == 0;

        internal static void Map(Mesh mesh, ushort[] map, bool distant)
        {
            if (IsRoof(mesh))
            {
                Sheet(0, BusBellows.SnowColumns + 1, map.Length / (BusBellows.SnowColumns + 1), RoofStep(distant), distant ? 12 : 6, true);
                return;
            }

            // The car generators use several rectangular grids, sometimes followed
            // by a separate lip. Leave unstructured snow on the catalog topology.
            var faces = mesh.triangles;
            int first = 0, offset = 0;
            while (offset + 6 <= faces.Length)
            {
                int stride = Mathf.Max(faces[offset+1], faces[offset+2], faces[offset+5]) - first - 1;
                if (stride < 8) break;
                int rowSize = (stride - 1) * 6;
                int rows = 0;
                while (offset + rowSize <= faces.Length && first + (rows + 2) * stride <= map.Length)
                {
                    bool regular = true;
                    for (int col = 0; col < stride - 1; col++)
                    {
                        int a = first + rows * stride + col;
                        int mask = 0;
                        for (int i = 0; i < 6; i++)
                        {
                            int delta = faces[offset + col * 6 + i] - a;
                            mask |= delta == 0 ? 1 : delta == 1 ? 2 : delta == stride ? 4 : delta == stride + 1 ? 8 : 16;
                        }
                        if (mask != 15) { regular = false; break; }
                    }
                    if (!regular) break;
                    rows++;
                    offset += rowSize;
                }
                if (rows < 4) break;
                bool rounded = mesh.name.StartsWith("Snow LC80 ", System.StringComparison.Ordinal) ||
                               mesh.name.StartsWith("Snow Audi80 ", System.StringComparison.Ordinal) ||
                               mesh.name.StartsWith("Snow ZJ ", System.StringComparison.Ordinal);
                if (rounded) Sheet(first, stride, rows + 1, 3, 3, true, keepCorners: true);
                else Sheet(first, stride, rows + 1, 5, 5, false);
                first += stride * (rows + 1);
            }
            if (first == 0) return;
            for (int i = first; i < map.Length; i++) map[i] = (ushort)i;

            void Sheet(int start, int width, int height, int dx, int dy, bool rolledEdges, bool keepCorners = false)
            {
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int u = Sample(x, width - 1, dx);
                    int v = Sample(y, height - 1, dy);
                    if (rolledEdges)
                    {
                        // Extra samples at the rolled eaves and curved nose.
                        if (x >= 2 && x <= width - 3) u = Mathf.Clamp(u, 2, width - 3);
                        else if (keepCorners) u = x;
                        if (y <= 2 || y >= height - 3) v = y;
                        else v = Mathf.Clamp(v, 2, height - 3);
                    }
                    map[start + y * width + x] = (ushort)(start + v * width + u);
                }
            }
        }

        static int Sample(int index, int end, int stride) =>
            index == end ? end : Mathf.Min(end, (index + stride / 2) / stride * stride);

        internal static void Reduce(Mesh target, Mesh source, ushort[] map, bool useSamples)
        {
            for (int slot = 0; slot < source.subMeshCount; slot++)
            {
                var indices = source.GetTriangles(slot);
                int count = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i+1], c = indices[i+2];
                    if (map[a] == map[b] || map[b] == map[c] || map[a] == map[c]) continue;
                    indices[count++] = useSamples ? map[a] : a;
                    indices[count++] = useSamples ? map[b] : b;
                    indices[count++] = useSamples ? map[c] : c;
                }
                target.SetTriangles(indices, 0, count, slot, false);
            }
            target.bounds = source.bounds;
        }
    }
}
