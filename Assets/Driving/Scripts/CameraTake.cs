using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [Serializable]
    internal sealed class CameraTake
    {
        [Serializable]
        struct Frame
        {
            public float time;
            public Vector3 position;
            public Quaternion rotation;
        }

        [SerializeField] List<Frame> frames = new();
        public float Duration => frames.Count == 0 ? 0 : frames[^1].time;

        [NonSerialized] string sourceFile;

        public void DeleteFile()
        {
            if (sourceFile != null) File.Delete(sourceFile);
            sourceFile = null;
        }

        public CameraTake Trim(float start, float end)
        {
            if (!(start >= 0 && start < end && end <= Duration))
                throw new ArgumentOutOfRangeException(nameof(start));
            var result = new CameraTake();
            var first = Raw(start);
            var last = Raw(end);
            result.Add(0, first.position, first.rotation);
            foreach (var frame in frames)
                if (frame.time > start && frame.time < end)
                    result.Add(frame.time - start, frame.position, frame.rotation);
            result.Add(end - start, last.position, last.rotation);
            return result;
        }

        public void Save(string folder)
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, $"{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.json");
            File.WriteAllText(file + ".tmp", JsonUtility.ToJson(this));
            File.Move(file + ".tmp", file);
            sourceFile = file;
        }

        public static CameraTake Read(string file)
        {
            var clip = JsonUtility.FromJson<CameraTake>(File.ReadAllText(file));
            if (clip?.frames == null || !(clip.Duration > 0)) throw new InvalidDataException(file);
            clip.sourceFile = file;
            return clip;
        }

        public void Add(float time, Vector3 position, Quaternion rotation)
        {
            if (frames.Count > 0 && time <= Duration) return;
            frames.Add(new Frame { time = time, position = position, rotation = rotation });
        }

        Pose Raw(float time)
        {
            int low = 0, high = frames.Count - 1;
            while (high - low > 1)
            {
                int mid = (low + high) / 2;
                if (frames[mid].time <= time) low = mid;
                else high = mid;
            }
            var a = frames[low];
            var b = frames[high];
            float t = Mathf.InverseLerp(a.time, b.time, time);
            return new Pose(Vector3.Lerp(a.position, b.position, t), Quaternion.Slerp(a.rotation, b.rotation, t));
        }

        public Pose Evaluate(float time, float strength)
        {
            if (frames.Count == 0) return Pose.identity;
            var center = Raw(time);
            float radius = Mathf.Min(Mathf.Clamp01(strength), time, Duration - time);
            if (radius <= 0) return center;

            // Sample symmetrically in seconds so slow frames don't shift the shot.
            int steps = Mathf.CeilToInt(radius * 90);
            Vector3 position = center.position;
            Vector4 rotation = ToVector(center.rotation);
            float total = 1;
            for (int i = 1; i <= steps; i++)
            {
                float x = i / (steps + 1f);
                float weight = .5f + .5f * Mathf.Cos(Mathf.PI * x);
                Accumulate(Raw(time - radius * x), weight);
                Accumulate(Raw(time + radius * x), weight);
            }
            rotation.Normalize();
            return new Pose(position / total, new Quaternion(rotation.x, rotation.y, rotation.z, rotation.w));

            void Accumulate(Pose pose, float weight)
            {
                position += weight * pose.position;
                // q and -q represent the same orientation.
                rotation += ToVector(pose.rotation) * (Quaternion.Dot(center.rotation, pose.rotation) < 0 ? -weight : weight);
                total += weight;
            }
        }

        static Vector4 ToVector(Quaternion q) => new(q.x, q.y, q.z, q.w);
    }
}
