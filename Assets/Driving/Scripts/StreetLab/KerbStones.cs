using System.Collections.Generic;
using UnityEngine;
using static Driving.Streets.StreetMesh;

namespace Driving.Streets
{
    // Follow the merged street outline, including radiused junctions and driveway drops.
    // Each tile batches its stones into the ground mesh and collider.
    internal sealed class KerbStones
    {
        struct Node
        {
            public Vector3 centre, outward;
            public float half, wear, cap;
            public int first, second;
            public bool visited;
        }

        readonly Dictionary<int, int> ids = new();
        readonly List<Node> nodes = new();
        readonly List<Node> path = new();
        readonly int[] crossings = new int[4];
        readonly Vector3[] start = new Vector3[8], end = new Vector3[8];
        SurfacePoint[] samples;
        StreetMesh mesh;
        Vector2 origin;
        int channel, count;

        public void Build(StreetMesh target, SurfacePoint[] field, Vector2 tileOrigin)
        {
            mesh = target;
            samples = field;
            origin = tileOrigin;
            for (channel = 0; channel < 3; channel++)
            {
                ids.Clear();
                nodes.Clear();
                for (int z = 0; z < Steps; z++)
                for (int x = 0; x < Steps; x++)
                {
                    int a = z * Row + x;
                    if (samples[a].widths[channel] == 0 && samples[a+1].widths[channel] == 0 &&
                        samples[a+Row].widths[channel] == 0 && samples[a+Row+1].widths[channel] == 0) continue;
                    count = 0;
                    Cross(a, 1);
                    Cross(a+1, Row);
                    Cross(a+Row, 1);
                    Cross(a, Row);
                    if (count == 2 || count == 4) Connect(crossings[0], crossings[1]);
                    if (count == 4) Connect(crossings[2], crossings[3]);
                }
                // Start open outlines at the ends, then pick up closed loops.
                for (int i = 0; i < nodes.Count; i++)
                    if (!nodes[i].visited && nodes[i].second == -1) Trace(i);
                for (int i = 0; i < nodes.Count; i++)
                    if (!nodes[i].visited) Trace(i);
            }
        }

        void Cross(int i, int step)
        {
            ref var a = ref samples[i];
            ref var b = ref samples[i + step];
            float d0 = a.lines[channel], d1 = b.lines[channel];
            if ((d0 < 0) == (d1 < 0) || Mathf.Abs(d0 - d1) > .21f) return;
            float t = d0 / (d0 - d1);
            float width = Mathf.Lerp(a.widths[channel], b.widths[channel], t);
            if (width < .07f) return;
            int key = i * 2 + (step == 1 ? 0 : 1);
            if (!ids.TryGetValue(key, out int id))
            {
                var p = new Vector2(i % Row, i / Row) + (step == 1 ? Vector2.right : Vector2.up) * t;
                p = origin + p * (Size / (float)Steps);
                float y = Mathf.Lerp(a.crowns[channel], b.crowns[channel], t);
                id = nodes.Count;
                ids.Add(key, id);
                nodes.Add(new Node
                {
                    centre = new Vector3(p.x, y, p.y), half = width * .5f, first = -1, second = -1,
                    cap = Mathf.Lerp(a.caps[channel], b.caps[channel], t),
                    outward = (step == 1 ? Vector3.right : Vector3.forward) * Mathf.Sign(d1 - d0),
                    wear = channel == 2 ? Mathf.Lerp(a.freeWear, b.freeWear, t) : Mathf.Lerp(a.kerbWear, b.kerbWear, t)
                });
            }
            crossings[count++] = id;
        }

        void Link(int i, int other)
        {
            var node = nodes[i];
            if (node.first < 0) node.first = other;
            else node.second = other;
            nodes[i] = node;
        }

        void Connect(int a, int b)
        {
            Link(a,b);
            Link(b,a);
        }

        void Trace(int id)
        {
            path.Clear();
            int previous = -1;
            while (id >= 0)
            {
                var node = nodes[id];
                if (path.Count == 0 || (path[^1].centre - node.centre).sqrMagnitude > .000004f) path.Add(node);
                if (node.visited) break;
                node.visited = true;
                nodes[id] = node;
                int next = node.first == previous ? node.second : node.first;
                previous = id;
                id = next;
            }
            int a = 0;
            while (a < path.Count - 1)
            {
                int b = a + 1;
                while (b + 1 < path.Count && Fits(a, b + 1)) b++;
                Stone(path[a], path[b]);
                a = b;
            }
        }

        // Approximately metre-long units on straights, shorter pieces where the profile bends.
        bool Fits(int a, int b)
        {
            Vector3 chord = path[b].centre - path[a].centre;
            float len2 = chord.sqrMagnitude;
            if (len2 > 1.002f || len2 < .000001f) return false;
            for (int i = a + 1; i < b; i++)
            {
                var q = path[i].centre - path[a].centre;
                float t = Mathf.Clamp01(Vector3.Dot(q, chord) / len2);
                if ((q - chord * t).sqrMagnitude > .000196f) return false;
            }
            return true;
        }

        // Local to this worker. The same street keeps its chips when neighbouring tiles rebuild.
        uint state;
        float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 65535) / 65535f;
        }

        // The exposed face is always on the left of the section. Move both ends of
        // its bevel independently so a fracture can remove part of the crown too.
        void Section(Vector3[] v, Vector3 centre, Vector3 right, float half, float wear, float bite)
        {
            float bevel = .012f + wear * (.014f * Next() - .006f);
            float loss = bite * (.046f + .035f * Next());
            float depth = bevel + bite * (.079f + .023f * Next());
            float reach = Mathf.Min(half * 1.38f, bevel + bite * (.069f + .079f * Next()));
            float backWear = Next();
            float back = Mathf.Min(half * .4f, .012f + wear * .022f * backWear);
            float cant = (Next() - .5f) * .018f * wear - bite * bite * (.004f + .031f * backWear);
            v[0] = centre - right * half + Vector3.down * .29f;
            v[1] = centre - right * (half - Mathf.Min(half * .62f, bite * (.022f + .024f * Next()))) + Vector3.down * depth;
            v[2] = centre - right * (half - reach) + Vector3.down * loss;
            v[3] = centre + right * (half - back) + Vector3.up * cant;
            v[4] = centre + right * half + Vector3.up * (cant - back);
            v[5] = centre + right * half + Vector3.down * .29f;
        }

        // Keep the two upright faces and add a rounded shoulder on each side of
        // the snow cap. The crown bridges small chips, but still dips at a break.
        static void SnowCap(Vector3[] v, float height)
        {
            v[7] = v[5];
            v[6] = v[4];
            float top = Mathf.Max(v[2].y, v[3].y);
            v[4] = v[3] + Vector3.up * (height + Mathf.Min(height * .5f, (top - v[3].y) * .56f));
            v[3] = v[2] + Vector3.up * (height + Mathf.Min(height * .5f, (top - v[2].y) * .56f));
            v[2] = Vector3.Lerp(v[1], v[3], .24f);
            v[2].y = Mathf.Lerp(v[1].y, v[3].y, .74f);
            v[5] = Vector3.Lerp(v[6], v[4], .24f);
            v[5].y = Mathf.Lerp(v[6].y, v[4].y, .74f);
        }

        void Stone(Node a, Node b)
        {
            Vector3 delta = b.centre - a.centre;
            delta.y = 0;
            float length = delta.magnitude;
            if (length < .02f) return;
            Vector3 along = delta / length, right = Vector3.Cross(Vector3.up, along);
            if (Vector3.Dot(right, a.outward) < 0)
            {
                (a,b) = (b,a);
                along = -along;
                right = -right;
            }
            var key = a.centre + b.centre;
            state = unchecked((uint)(Mathf.RoundToInt(key.x * 50) * 73856093 ^
                Mathf.RoundToInt(key.z * 50) * 19349663 ^ 1234567));
            float tint = Next();
            float wear = Mathf.Min(a.wear, b.wear);
            float scale = Mathf.Clamp01(Mathf.Min(a.centre.y,b.centre.y) / .145f);
            float age = wear * scale;
            float moss = Next() * wear;
            float gap = Mathf.Min(length * .12f, .003f + age * (.004f + .01f * Next()));
            Vector3 shift = right * ((Next() - .5f) * .014f * age);
            a.centre += along * gap + shift + Vector3.up * ((Next() - .7f) * .023f * age);
            b.centre += -along * gap + shift * .6f + Vector3.up * ((Next() - .7f) * .023f * age);

            // Add sections only around a break. Short pieces on curves keep their simple profile.
            float severity = Mathf.Min(1, age * 1.24f) * (.67f + .33f * Next());
            float kind = Next();
            bool broken = length > .32f && Next() < age * 1.45f;
            bool notch = broken && kind < .38f;
            bool leftEnd = broken && !notch && kind < .79f;
            bool rightEnd = broken && kind > .68f;
            float from = .09f + Next() * .13f, to = .78f + Next() * .13f;
            float centre = .28f + Next() * .44f;
            float radius = .065f + Next() * .147f;
            float last = 0, damage = leftEnd ? severity : severity * Next() * .43f;
            float tail = rightEnd ? severity : severity * Next() * .45f;
            var prev = start;
            var next = end;
            bool snowy = Mathf.Max(a.cap, b.cap) > .001f;
            int points = snowy ? 8 : 6;
            Section(prev, a.centre, right, a.half, age, damage);
            if (snowy) SnowCap(prev, a.cap);
            Cap(prev, false);
            if (notch)
            {
                Join(centre - radius, severity * .07f);
                // Offset the broken edge along the stone so the fracture cuts
                // obliquely across the crown. Stay inside the neighbouring rings.
                Join(centre, severity, (tint - .5f) * radius * length * .74f);
                Join(centre + radius * (.5f + .67f * Next()), severity * .13f);
            }
            else
            {
                if (leftEnd)
                {
                    Join(from * .47f, severity * (.27f + .61f * Next()));
                    Join(from, 0);
                }
                if (rightEnd)
                {
                    Join(to, 0);
                    if (!leftEnd) Join(to + (1 - to) * .65f, severity * (.21f + .59f * Next()));
                }
            }
            Join(1, tail);
            Cap(prev, true);

            // Visual only. Roots sit in the joint at road level, in front of the stone.
            if (!snowy && channel == 0 && length > .45f && moss * scale > .37f && a.centre.y > .09f)
            {
                Vector3 root = a.centre - along * gap - right * (a.half + .014f);
                mesh.tufts.Add(new Vector4(root.x, -.003f, root.z, tint));
                if (moss > .58f)
                {
                    var joint = a.centre - along * gap + right * (a.half * .75f);
                    mesh.tufts.Add(new Vector4(joint.x, joint.y - .025f, joint.z, tint * .37f));
                }
            }

            int Vertex(Vector3[] ring, int i, float t, float bite)
            {
                bool edge = i == 1 || i == 2;
                float frost = !snowy ? 0 : i switch
                {
                    0 or 7 => -6,
                    1 or 6 => 0,
                    2 or 5 => .68f,
                    _ => 1
                };
                return mesh.StoneVertex(ring[i], tint, t, wear, edge ? bite : 0, moss, edge, frost);
            }

            void Join(float t, float bite, float skew = 0)
            {
                Section(next, Vector3.Lerp(a.centre,b.centre,t), right, Mathf.Lerp(a.half,b.half,t), age, bite);
                next[1] += along * skew;
                next[2] -= along * (skew * .7f);
                if (snowy) SnowCap(next, Mathf.Lerp(a.cap, b.cap, t));
                for (int i = 0; i < points - 1; i++)
                {
                    mesh.Quad(Vertex(prev,i,last,damage), Vertex(next,i,t,bite),
                        Vertex(next,i+1,t,bite), Vertex(prev,i+1,last,damage));
                }
                (prev,next) = (next,prev);
                last = t;
                damage = bite;
            }

            void Cap(Vector3[] v, bool reverse)
            {
                int first = Vertex(v, 0, 0, 0);
                for (int j = 1; j < points; j++) Vertex(v, j, 0, 0);
                for (int j = 1; j < points - 1; j++)
                    if (reverse) mesh.Triangle(first, first + j + 1, first + j);
                    else mesh.Triangle(first, first + j, first + j + 1);
            }
        }
    }
}
