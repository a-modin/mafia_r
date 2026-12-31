using System;
using System.Collections.Generic;
using Vector3 = UnityEngine.Vector3;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;

namespace Driving
{
    // One native RFloat depth value per texel. Keep IO and lossless compression
    // off the render thread. A cache miss always leaves realtime shadows active.
    internal static class LampShadowStorage
    {
        // Exact run-length coverage of nonempty tiles. The shader still loads
        // the original 32-bit depth at every covered pixel. Most of the map is
        // clear sky, so avoid running a depth-writing fragment over that area.
        internal sealed class Coverage
        {
            internal readonly Vector3[] vertices;
            internal readonly int[] triangles;

            internal Coverage(byte[] data, int size, bool reversed)
            {
                const int tile = 16;
                float clear = reversed ? 0f : 1f;
                var depth = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(data.AsSpan());
                var points = new List<Vector3>();
                var faces = new List<int>();
                float Clip(int x) => 2f * x / size - 1f;
                for (int y = 0; y < size; y += tile)
                {
                    int start = -1;
                    for (int x = 0; x <= size; x += tile)
                    {
                        bool hit = false;
                        if (x < size)
                            for (int row = y; row < y + tile && !hit; row++)
                            for (int i = row * size + x; i < row * size + x + tile; i++)
                                if (depth[i] != clear) { hit = true; break; }
                        if (hit && start < 0) start = x;
                        if (hit || start < 0) continue;
                        int index = points.Count;
                        points.Add(new Vector3(Clip(start), Clip(y)));
                        points.Add(new Vector3(Clip(x), Clip(y)));
                        points.Add(new Vector3(Clip(x), Clip(y + tile)));
                        points.Add(new Vector3(Clip(start), Clip(y + tile)));
                        faces.Add(index); faces.Add(index + 1); faces.Add(index + 2);
                        faces.Add(index); faces.Add(index + 2); faces.Add(index + 3);
                        start = -1;
                    }
                }
                vertices = points.ToArray();
                triangles = faces.ToArray();
            }
        }

        // Three simultaneous lamp slots. Return a depth buffer only after
        // coverage, upload and any background compression have finished.
        static readonly Stack<byte[]> full = new(3), half = new(3);

        internal static byte[] RentDepth(int size)
        {
            var pool = size == 1024 ? full : size == 512 ? half : null;
            if (pool != null)
                lock (pool)
                    if (pool.Count > 0) return pool.Pop();
            return new byte[checked(size * size * sizeof(float))];
        }

        internal static void ReturnDepth(byte[] data)
        {
            var pool = data?.Length == 1024 * 1024 * sizeof(float) ? full : data?.Length == 512 * 512 * sizeof(float) ? half : null;
            if (pool == null) return;
            lock (pool)
                if (pool.Count < 3) pool.Push(data);
        }

        internal static void RecycleDepth(byte[] data, Task writer)
        {
            if (data == null) return;
            if (writer == null || writer.IsCompleted) ReturnDepth(data);
            else writer.ContinueWith(_ => ReturnDepth(data), TaskScheduler.Default);
        }

        internal static Task<byte[]> Load(string path, int size) => Task.Run(() =>
        {
            byte[] data = null;
            bool ok = CityBake.Read(path, reader =>
            {
                if (reader.ReadInt32() != size) throw new InvalidDataException();
                using var gzip = new GZipStream(reader.BaseStream, CompressionMode.Decompress);
                data = RentDepth(size);
                for (int i = 0; i < data.Length;)
                {
                    int n = gzip.Read(data, i, data.Length - i);
                    if (n == 0) throw new InvalidDataException();
                    i += n;
                }
                if (gzip.ReadByte() != -1) throw new InvalidDataException();
            });
            if (ok) return data;
            ReturnDepth(data);
            return null;
        });

        internal static Task<bool> Save(string path, int size, byte[] data) => Task.Run(() =>
            CityBake.Write(path, writer =>
            {
                writer.Write(size);
                using var gzip = new GZipStream(writer.BaseStream, CompressionLevel.Fastest, true);
                gzip.Write(data, 0, data.Length);
            }));
    }
}
