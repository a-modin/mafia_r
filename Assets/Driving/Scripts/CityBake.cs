using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // One immutable snapshot per recipe. Never save meshes from the running simulation.
    internal static class CityBake
    {
        internal static string PathFor(string kind, string recipe)
        {
#if UNITY_EDITOR
            var folder = Path.Combine(Application.dataPath, "..", "Library", "DrivingCity");
#else
            var folder = Path.Combine(Application.persistentDataPath, "DrivingCity");
#endif
            return Path.Combine(folder, kind + "-" + Hash128.Compute(Application.unityVersion + "|" + recipe) + ".bin");
        }

        internal static bool Read(string file, Action<BinaryReader> restore, byte[] ready = null)
        {
            if (ready == null && !File.Exists(file)) return false;
            if (ready?.Length == 0) return false;
            try
            {
                using var input = new BinaryReader(ready == null
                    ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536)
                    : new MemoryStream(ready, 0, ready.Length, false, true));
                if (input.ReadInt64() != input.BaseStream.Length) throw new InvalidDataException();
                restore(input);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Ignoring invalid city bake {file}: {e.Message}");
                return false;
            }
        }

        internal static bool Write(string file, Action<BinaryWriter> save)
        {
            var temp = file + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (var output = new BinaryWriter(new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 65536)))
                {
                    output.Write(0L);
                    save(output);
                    long length = output.BaseStream.Position;
                    output.BaseStream.Position = 0;
                    output.Write(length);
                }
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not persist city bake {file}: {e.Message}");
                try { File.Delete(temp); } catch (IOException) { }
                return false;
            }
        }

        internal static int Count(BinaryReader r, int max)
        {
            int value = r.ReadInt32();
            if ((uint)value > max) throw new InvalidDataException();
            return value;
        }

        internal static void Vector(BinaryWriter w, Vector3 v)
        {
            w.Write(v.x); w.Write(v.y); w.Write(v.z);
        }

        internal static Vector3 Vector(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        // Both generators produce a single triangle submesh with one interleaved stream.
        // Store the actual channels (including erosion UVs) without recomputing tangents.
        internal static void SaveMesh(BinaryWriter w, Mesh mesh)
        {
            if (mesh.vertexBufferCount != 1 || mesh.subMeshCount != 1) throw new InvalidDataException(mesh.name);
            w.Write(mesh.vertexCount);
            var attributes = mesh.GetVertexAttributes();
            w.Write(attributes.Length);
            foreach (var a in attributes)
            {
                w.Write((int)a.attribute); w.Write((int)a.format); w.Write(a.dimension);
            }
            Vector(w, mesh.bounds.center);
            Vector(w, mesh.bounds.size);
            using var buffers = Mesh.AcquireReadOnlyMeshData(mesh);
            var bytes = buffers[0].GetVertexData<byte>();
            w.Write(bytes.Length);
            w.Write(bytes.ToArray());
            w.Write(mesh.indexFormat == IndexFormat.UInt32);
            var indices = buffers[0].GetIndexData<byte>();
            w.Write(indices.Length);
            w.Write(indices.ToArray());
        }

        // A short read must never expose bytes left from an earlier district.
        internal static ArraySegment<byte> ReadBlock(Stream input, int length, byte[] buffer)
        {
            if (buffer == null || buffer.Length < length) buffer = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int read = input.Read(buffer, offset, length - offset);
                if (read == 0) throw new EndOfStreamException();
                offset += read;
            }
            return new ArraySegment<byte>(buffer, 0, length);
        }

        // Streamed tile payloads are already in memory. Unity copies the selected
        // byte range synchronously, so avoid a second large allocation per buffer.
        internal static ArraySegment<byte> ReadPayload(BinaryReader reader, int length)
        {
            if (reader.BaseStream is MemoryStream stream && stream.TryGetBuffer(out var bytes))
            {
                if (length > stream.Length - stream.Position) throw new EndOfStreamException();
                var slice = new ArraySegment<byte>(bytes.Array, bytes.Offset + (int)stream.Position, length);
                stream.Position += length;
                return slice;
            }
            var data = reader.ReadBytes(length);
            if (data.Length != length) throw new EndOfStreamException();
            return new ArraySegment<byte>(data);
        }

        internal static bool LoadMesh(BinaryReader r, Mesh mesh, bool deferLarge = false)
        {
            int count = Count(r, 2000000);
            var attributes = new VertexAttributeDescriptor[Count(r, 14)];
            int stride = 0;
            for (int i = 0; i < attributes.Length; i++)
            {
                var channel = (VertexAttribute)Count(r, 11);
                var format = (VertexAttributeFormat)r.ReadInt32();
                int dim = Count(r, 4);
                if (dim == 0 || format != VertexAttributeFormat.Float32 ||
                    (i == 0 ? channel != VertexAttribute.Position : channel <= attributes[i-1].attribute))
                    throw new InvalidDataException();
                attributes[i] = new VertexAttributeDescriptor(channel, format, dim);
                stride += dim * 4;
            }
            var bounds = new Bounds(Vector(r), Vector(r));
            int length = Count(r, 128 * 1024 * 1024);
            if (length != count * stride || stride == 0) throw new InvalidDataException();
            if (deferLarge && length >= 32768)
            {
                r.BaseStream.Seek(length, SeekOrigin.Current);
                int width = r.ReadBoolean() ? 4 : 2;
                int bytes = Count(r, 64000000);
                if (bytes % (width * 3) != 0 || r.BaseStream.Seek(bytes, SeekOrigin.Current) > r.BaseStream.Length)
                    throw new InvalidDataException();
                return false;
            }
            var data = ReadPayload(r, length);
            bool wide = r.ReadBoolean();
            int size = wide ? 4 : 2;
            int indexBytes = Count(r, 64000000);
            if (indexBytes % (size * 3) != 0) throw new EndOfStreamException();
            var indices = ReadPayload(r, indexBytes);
            mesh.Clear(false);
            mesh.SetVertexBufferParams(count, attributes);
            mesh.SetVertexBufferData(data.Array, data.Offset, 0, data.Count);
            mesh.SetIndexBufferParams(indexBytes / size, wide ? IndexFormat.UInt32 : IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices.Array, indices.Offset, 0, indices.Count);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexBytes / size));
            mesh.bounds = bounds;
            return true;
        }
    }
}
