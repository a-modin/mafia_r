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

        internal static bool Read(string file, Action<BinaryReader> restore)
        {
            if (!File.Exists(file)) return false;
            try
            {
                using var input = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536));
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
            var data = r.ReadBytes(length);
            bool wide = r.ReadBoolean();
            int size = wide ? 4 : 2;
            int indexBytes = Count(r, 64000000);
            var indices = r.ReadBytes(indexBytes);
            if (indices.Length != indexBytes || data.Length != length || indexBytes % (size * 3) != 0)
                throw new EndOfStreamException();
            mesh.Clear(false);
            mesh.SetVertexBufferParams(count, attributes);
            mesh.SetVertexBufferData(data, 0, 0, data.Length);
            mesh.SetIndexBufferParams(indexBytes / size, wide ? IndexFormat.UInt32 : IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indexBytes);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexBytes / size));
            mesh.bounds = bounds;
            return true;
        }
    }
}
