using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    internal sealed class LindenTree : DeciduousTree
    {
        internal const string Label = "Генератор липы";
        internal const float Height = 14f, Diameter = .92f;
        protected override bool IsRowan => false;
        internal static string FileFor(int seed) => FileFor(seed, false);
        internal static LindenTree Create() => CreatePreview<LindenTree>(Label);

        internal int Generate(int seed, float height, float diameter, float spread, int shoots, int level)
        {
            Build(preview, seed, height, diameter, spread, shoots, level);
            return (int)preview.GetIndexCount(0) / 3;
        }

        internal static void Build(Mesh mesh, int seed, float height, float diameter, float spread, int shoots, int level)
        {
            var builder = new Builder(seed, level);
            builder.Grow(height, diameter * .5f, spread, Clamp(shoots, 0, 4));
            builder.Write(mesh);
        }

        sealed class Builder : BranchMesh
        {
            readonly Vector3[] trunk = new Vector3[17];
            readonly Vector3[][] paths = { new Vector3[10], new Vector3[6], new Vector3[4], new Vector3[2] };

            internal Builder(int seed, int level) : base(seed, level) { }

            internal void Grow(float h, float radius, float width, int shoots)
            {
                float phase = Range(0, 2 * PI);
                var lean = Radial(phase) * radius * Range(.35f, .9f);
                for (int i = 0; i < trunk.Length; i++)
                {
                    float t = i / 16f;
                    trunk[i] = Vector3.up * (.46f * h * t) + lean * t +
                        Radial(phase + 5*t) * (.25f * radius * Sin(PI*t));
                }
                Tube(trunk, radius, lod == 0 ? 20 : lod == 1 ? 10 : 6, 1, true);
                for (int i = 0; i < 7; i++)
                {
                    var dir = Radial(phase + i * 2*PI/7 + Range(-.2f,.2f));
                    var root = new[] { trunk[2] + dir * (.5f*radius), dir * radius + Vector3.up * (.55f*radius),
                        dir * (1.55f*radius) + Vector3.up * (.12f*radius), dir * (Range(2,3)*radius) - Vector3.up * (.09f*radius) };
                    if (lod < 2) Tube(root, radius * .44f, lod == 0 ? 7 : 4, 1);
                }

                // Successive forks spiral around the trunk. The lower scaffold limbs
                // arch out and down, while the top leader grows almost vertically.
                for (int i = 0; i < 13; i++)
                {
                    float t = i / 12f;
                    var dir = Radial(phase + i*2.39996f + Range(-.23f,.23f));
                    var start = trunk[8 + RoundToInt(8*t)];
                    float reach = .47f * Sqrt(1 - t*t) * Range(.82f,1.08f);
                    var end = dir * (reach*h*width) + Vector3.up * (h * (.27f + .73f*t + (1-t)*Range(-.055f,.06f)));
                    var arch = Vector3.up * (h * (.12f - .1f*t)) - dir * (h * .045f * t);
                    Limb(0, start, end, arch, radius * Range(.28f,.39f) * (1 - .34f*t), shoots, h, width);
                }
            }

            void Limb(int depth, Vector3 start, Vector3 end, Vector3 bow, float radius, int shoots, float h, float width, bool visible = true)
            {
                var path = paths[depth];
                int n = path.Length - 1;
                float length = Vector3.Distance(start,end);
                path[0] = start;
                path[n] = end;
                for (int i = 1; i < n; i++)
                {
                    float t = i / (float)n;
                    var jitter = new Vector3(Range(-1,1),Range(-1,1),Range(-1,1));
                    path[i] = Vector3.Lerp(start,end,t) + bow * (4*t*(1-t)) + jitter * (length * .135f/n);
                    // The arch and the ring around it must fit below the leader too.
                    path[i].y = Min(path[i].y, h - radius * 1.36f);
                }
                if (visible && depth <= 3-lod)
                {
                    int sides = depth == 0 ? (lod == 0 ? 8 : 5-lod) : depth == 1 && lod == 0 ? 5 : 3;
                    if (depth == 3) sides = 5;
                    Tube(path, radius * (1 + lod*.18f), sides, depth == 3-lod ? n : 1);
                }
                if (depth == 3) return;
                // Consume the same random sequence even when hiding shoots.
                int count = depth == 0 ? 6 : 4;
                float angle = Range(0,2*PI);
                for (int j = 0; j < count; j++)
                {
                    int k = depth == 0 ? 3+j : depth == 1 ? 1+j : 1+j%2;
                    var forward = (path[k+1] - path[k-1]).normalized;
                    var side = Vector3.Cross(forward, Vector3.up);
                    if (side.sqrMagnitude < .001f) side = Vector3.right;
                    var outward = Quaternion.AngleAxis((angle + j*2.4f)*Rad2Deg, forward) * side.normalized;
                    var direction = (forward + outward * Range(.58f,1.36f) + Vector3.up * Range(-.2f,.45f)).normalized;
                    direction.x *= width;
                    direction.z *= width;
                    float size = h * (depth == 0 ? .225f : depth == 1 ? .11f : .055f) * Range(.65f,1.2f);
                    var tip = path[k] + direction * size;
                    float limit = Max(h*.9f, path[k].y);
                    if (tip.y > limit)
                    {
                        float room = Max(.001f, h-limit);
                        tip.y = limit + room * (1 - Exp(-(tip.y-limit)/room));
                    }
                    tip.y = Max(tip.y, h*.13f);
                    var bend = (outward * Range(-.11f,.11f) + Vector3.up * Range(-.06f,.085f)) * size;
                    float childRadius = radius * Min(Range(.41f,.56f), 1 - .78f*k/n);
                    Limb(depth+1, path[k], tip, bend, childRadius, shoots, h, width, depth != 2 || j < shoots);
                }
            }

        }
    }
}
