using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Driving
{
    internal sealed partial class SnowRoadNetwork
    {
        const string TrackFile = "StreetTyreTracks.bytes";

        // Bump when Trace, TrafficWander or StampWear changes. Ground edits are
        // applied separately and do not affect this linear RGBA texture.
        const int TrackVersion = 1;

        static int CompareRoutes(TrafficDriver a, TrafficDriver b)
        {
            var left = a.waypoints;
            var right = b.waypoints;
            int length = (left?.Length ?? 0).CompareTo(right?.Length ?? 0);
            if (length != 0 || left == null) return length;
            for (int i = 0; i < left.Length; i++)
            {
                int x = left[i].x.CompareTo(right[i].x);
                if (x != 0) return x;
                int z = left[i].z.CompareTo(right[i].z);
                if (z != 0) return z;
            }
            return 0;
        }

        Hash128 TrackKey()
        {
            var key = new Hash128();
            key.Append(TrackVersion);
            key.Append(trackWidth);
            key.Append(trackHeight);
            key.Append(trackOrigin.x);
            key.Append(trackOrigin.y);
            key.Append(TrackTexelsPerMetre);
            foreach (var run in passes)
            {
                key.Append(run.closed ? 1 : 0);
                key.Append(run.lane);
                key.Append(run.seed);
                key.Append(run.path.Count);
                foreach (var p in run.path)
                {
                    key.Append(p.x);
                    key.Append(p.y);
                }
            }
            return key;
        }

        void LoadStreetTracks()
        {
            var key = TrackKey().ToString();
            var cache = Path.Combine(Application.persistentDataPath, TrackFile);
            if (ReadTracks(Path.Combine(Application.streamingAssetsPath, TrackFile), key) ||
                ReadTracks(cache, key)) return;

            // A failed read may have filled part of wear.
            Array.Clear(wear, 0, wear.Length);
            foreach (var run in passes) Trace(run.path, run.closed, run.lane, run.seed);
            var temp = cache + ".tmp";
            try
            {
                using (var file = File.Create(temp))
                using (var writer = new BinaryWriter(file))
                {
                    writer.Write(key);
                    writer.Write(Hash128.Compute(wear).ToString());
                    using var gzip = new GZipStream(file, System.IO.Compression.CompressionLevel.Fastest);
                    var bytes = MemoryMarshal.AsBytes(wear.AsSpan());
                    while (!bytes.IsEmpty)
                    {
                        int count = Math.Min(bytes.Length, 65536);
                        gzip.Write(bytes.Slice(0, count));
                        bytes = bytes.Slice(count);
                    }
                }
                if (File.Exists(cache)) File.Replace(temp, cache, null);
                else File.Move(temp, cache);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not cache street tracks: " + ex.Message);
            }
        }

        bool ReadTracks(string path, string key)
        {
            if (!File.Exists(path)) return false;
            try
            {
                using var file = File.OpenRead(path);
                using var reader = new BinaryReader(file);
                // Both strings have a one-byte length prefix and 32 ASCII hex digits.
                if (reader.ReadByte() != 32 || System.Text.Encoding.ASCII.GetString(reader.ReadBytes(32)) != key ||
                    reader.ReadByte() != 32) return false;
                string checksum = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(32));
                using var gzip = new GZipStream(file, CompressionMode.Decompress);
                var remaining = MemoryMarshal.AsBytes(wear.AsSpan());
                while (!remaining.IsEmpty)
                {
                    int count = gzip.Read(remaining.Slice(0, Math.Min(remaining.Length, 65536)));
                    if (count == 0) return false;
                    remaining = remaining.Slice(count);
                }
                return Hash128.Compute(wear).ToString() == checksum;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is InvalidDataException || ex is FormatException)
            {
                Debug.LogWarning("Could not read street tracks: " + ex.Message);
                return false;
            }
        }
    }
}
