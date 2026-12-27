using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Driving
{
    // Walk the animated triangles in world space. Store both sides of each
    // ribbon in barycentric coordinates so dried blood moves with the fabric.
    internal sealed class BloodRunoff
    {
        internal sealed class Surface
        {
            Dictionary<(int, int), int> opposite;
            int[] welded;
            readonly Task build;

            internal Surface(Mesh pose)
            {
                // Snapshot Unity data on the main thread. The worker only reads
                // private arrays, even if BakeMesh reuses the mesh immediately.
                var points = pose.vertices;
                var parts = new int[pose.subMeshCount][];
                int count = 0;
                for (int sub = 0; sub < parts.Length; sub++)
                {
                    if (pose.GetTopology(sub) != MeshTopology.Triangles) continue;
                    parts[sub] = pose.GetTriangles(sub);
                    count += parts[sub].Length;
                }
                if (count < 1024) Build(points, parts, count);
                else build = Task.Run(() => Build(points, parts, count));
            }

            internal bool Ready => build == null || build.IsCompletedSuccessfully;

            void Build(Vector3[] points, int[][] parts, int count)
            {
                welded = new int[points.Length];
                opposite = new Dictionary<(int, int), int>(count);
                // UV seams can split an edge into two pairs of vertex indices.
                var ids = new Dictionary<Vector3, int>(points.Length);
                for (int i = 0; i < points.Length; i++)
                {
                    if (!ids.TryGetValue(points[i], out int id)) ids.Add(points[i], id = i);
                    welded[i] = id;
                }
                foreach (var indices in parts)
                {
                    if (indices == null) continue;
                    for (int i = 0; i < indices.Length; i += 3)
                        for (int j = 0; j < 3; j++)
                            opposite[(welded[indices[i+j]], welded[indices[i+(j+1)%3]])] = indices[i+(j+2)%3];
                }
            }

            internal bool Across(int a, int b, out int c) =>
                opposite.TryGetValue((welded[b], welded[a]), out c);
        }

        struct Face
        {
            internal int a,b,c;
            internal Vector3 Point(List<Vector3> pose, Vector3 w) =>
                pose[a]*w.x + pose[b]*w.y + pose[c]*w.z;
        }

        struct Section
        {
            internal Face face;
            internal Vector3 center, side;
        }

        sealed class Stream
        {
            internal Section tip;
            internal float speed, width, phase, spread;
            internal int last = -1;
        }

        const float Tick = 1f/12;
        readonly List<Section> sections = new();
        readonly List<int> links = new();
        readonly Stream[] streams;
        readonly Surface surface;
        readonly float duration;
        readonly System.Random random;
        float untilDrip;
        int nextStream;
        float age, elapsed;

        internal BloodRunoff(Surface surface, List<int> indices, List<Vector3> vertices, int seed)
        {
            this.surface = surface;
            random = new System.Random(seed);
            float Roll() => (float)random.NextDouble();
            duration = 10 + 5*Roll();
            streams = new Stream[random.Next(1,4)];
            float closest = .16f;
            Section start = default;
            for (int i = 0; i < indices.Count; i += 3)
            {
                var a = vertices[i];
                var b = vertices[i+1];
                var c = vertices[i+2];
                float det = Vector3.Cross(b-a,c-a).z;
                if (Mathf.Abs(det) < 1e-9f) continue;
                var w = new Vector3(Vector3.Cross(b,c).z, Vector3.Cross(c,a).z, Vector3.Cross(a,b).z)/det;
                if (Mathf.Min(w.x, Mathf.Min(w.y,w.z)) < -.0001f) continue;
                float depth = Mathf.Abs(a.z*w.x+b.z*w.y+c.z*w.z);
                if (depth >= closest) continue;
                closest = depth;
                start = new Section { face = new Face { a=indices[i], b=indices[i+1], c=indices[i+2] }, center=w };
            }
            if (closest == .16f) { age = duration; return; }
            for (int i = 0; i < streams.Length; i++)
                streams[i] = new Stream { tip=start, speed=.034f+.025f*Roll(), width=.0048f+.0051f*Roll(),
                    phase=Roll()*6.28f, spread=(i-(streams.Length-1)*.5f)*.38f };

            untilDrip = DripInterval();
        }

        float DripInterval() => .7f + .6f * (float)random.NextDouble();

        internal void Skip(float dt)
        {
            age = Mathf.Min(duration, age + dt);
        }

        internal void Advance(List<Vector3> pose, Matrix4x4 world, float dt, BoxingBlood blood)
        {
            if (streams[0] == null) return;
            if (age < duration)
            {
                elapsed += dt;
                if (!surface.Ready) return;
                while (elapsed >= Tick && age < duration)
                {
                    elapsed -= Tick;
                    age += Tick;
                    foreach (var stream in streams) Step(stream, pose, world);
                }
            }

            // The trail has a finite length. Its last section still follows
            // the animated skin and can shed drops for the life of the wound.
            if (!blood) return;
            untilDrip -= dt;
            if (untilDrip > 0) return;
            untilDrip = DripInterval();
            var tip = streams[nextStream].tip;
            nextStream = (nextStream + 1) % streams.Length;
            var face = tip.face;
            var point = world.MultiplyPoint3x4(face.Point(pose, tip.center));
            var normal = Vector3.Cross(world.MultiplyVector(pose[face.b] - pose[face.a]),
                world.MultiplyVector(pose[face.c] - pose[face.a])).normalized;
            blood.EmitDrip(point, normal);
        }

        void Step(Stream stream, List<Vector3> pose, Matrix4x4 world)
        {
            float remaining = Tick*stream.speed*(1-.65f*age/duration);
            float turn = stream.spread*Mathf.Exp(-age*.45f) + .16f*Mathf.Sin(stream.phase+age*3);
            float width = stream.width*(1+.18f*Mathf.Sin(stream.phase+age*6));
            for (int crossing = 0; crossing < 8; crossing++)
            {
                var tip = stream.tip;
                var f = tip.face;
                var u = world.MultiplyVector(pose[f.b]-pose[f.a]);
                var v = world.MultiplyVector(pose[f.c]-pose[f.a]);
                var n = Vector3.Cross(u,v);
                float area = n.magnitude;
                if (area < 1e-9f) return;
                n /= area;
                var down = Vector3.ProjectOnPlane(Physics.gravity.normalized,n);
                if (down.sqrMagnitude < .01f) return;
                var side = Vector3.Cross(n,down).normalized;
                Vector3 Weights(Vector3 offset)
                {
                    float y = Vector3.Dot(Vector3.Cross(offset,v),n)/area;
                    float z = Vector3.Dot(Vector3.Cross(u,offset),n)/area;
                    return new Vector3(-y-z,y,z);
                }
                tip.side = Weights(side*width);
                var delta = Weights((down + side*(turn*down.magnitude))*remaining);
                int edge = -1;
                float fraction = 1;
                for (int k = 0; k < 3; k++)
                    if (delta[k] < 0 && tip.center[k]+delta[k]*fraction < 0)
                    {
                        fraction = Mathf.Max(0,-tip.center[k]/delta[k]);
                        edge = k;
                    }
                if (stream.last < 0) Append(stream,tip);
                tip.center += delta*fraction;
                if (fraction*remaining > .00005f) Append(stream,tip);
                stream.tip = tip;
                if (edge < 0) return;
                int a = edge == 0 ? f.b : edge == 1 ? f.c : f.a;
                int b = edge == 0 ? f.c : edge == 1 ? f.a : f.b;
                if (!surface.Across(a,b,out int c)) return;
                // On an inward fold both faces can drain into the same edge.
                // Follow its slope instead of bouncing between the two faces.
                var seam = world.MultiplyVector(pose[b]-pose[a]);
                var across = Vector3.ProjectOnPlane(world.MultiplyVector(pose[c]-pose[a]),seam);
                if (Vector3.Dot(across,Physics.gravity) <= 0 && seam.sqrMagnitude > 1e-10f)
                {
                    float shift = remaining*(1-fraction)*Vector3.Dot(Physics.gravity.normalized,seam)/seam.sqrMagnitude;
                    int from = (edge+1)%3, to = (edge+2)%3;
                    shift = Mathf.Clamp(shift,-tip.center[to],tip.center[from]);
                    tip.center[from] -= shift;
                    tip.center[to] += shift;
                    if (Mathf.Abs(shift)*seam.magnitude > .00005f) Append(stream,tip);
                    stream.tip = tip;
                    return;
                }
                stream.tip.face = new Face { a=b, b=a, c=c };
                stream.tip.center = new Vector3(tip.center[(edge+2)%3],tip.center[(edge+1)%3],0);
                remaining *= 1-fraction;
            }
        }

        void Append(Stream stream, Section section)
        {
            links.Add(stream.last);
            stream.last = sections.Count;
            sections.Add(section);
        }

        internal void Draw(List<Vector3> pose, Matrix4x4 toMark, List<Vector3> vertices,
            List<Vector4> uv, List<int> triangles)
        {
            int start = vertices.Count;
            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                int index = vertices.Count;
                vertices.Add(toMark.MultiplyPoint3x4(s.face.Point(pose,s.center-s.side)));
                vertices.Add(toMark.MultiplyPoint3x4(s.face.Point(pose,s.center+s.side)));
                if (uv == null) continue;
                uv.Add(new Vector4(-1,0,0,-1));
                uv.Add(new Vector4(1,0,0,-1));
                if (links[i] < 0) continue;
                int prev = start+2*links[i];
                triangles.Add(prev); triangles.Add(prev+1); triangles.Add(index);
                triangles.Add(index); triangles.Add(prev+1); triangles.Add(index+1);
            }
        }

        internal int VertexCount => sections.Count*2;
    }
}
