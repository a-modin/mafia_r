using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    internal sealed class RowanTree : DeciduousTree
    {
        internal const string Label = "Генератор рябины";
        internal const float Height = 5f;
        protected override bool IsRowan => true;
        internal static RowanTree Create() => CreatePreview<RowanTree>(Label);

        internal static void BuildCity(Mesh mesh, int seed, int level)
        {
            var rng = new System.Random(seed);
            int stems = rng.Next(2, 5);
            Build(mesh, seed, Height, stems, 1, rng.Next(4, 8), .9f + .2f*(float)rng.NextDouble(), level);
        }

        internal int Generate(int seed, float height, int stems, float spread, int bunches, float berrySize, int level)
        {
            Build(preview, seed, height, stems, spread, bunches, berrySize, level);
            return (int)preview.GetIndexCount(0) / 3;
        }

        internal static void Build(Mesh mesh, int seed, float height, int stems, float spread, int bunches, float berrySize, int level)
        {
            var builder = new Builder(seed, level);
            builder.Grow(height, stems, spread, bunches);
            builder.Fruit(mesh, seed, berrySize);
        }

        sealed class Builder : BranchMesh
        {
            readonly List<Vector3> clusters = new();
            readonly List<Vector2> fruit = new();
            internal Builder(int seed, int level) : base(seed, level) { }

            internal void Grow(float h, int stems, float spread, int bunches)
            {
                float phase = Range(-.6f,.6f);
                for (int i = 0; i < stems; i++)
                {
                    // One tall leader and a fan of shorter, outward-leaning stems.
                    float azimuth = phase + (i == 0 ? PI*.5f : (i-1)*2*PI/(stems-1)) + Range(-.19f,.19f);
                    var dir = Radial(azimuth);
                    var side = Radial(azimuth + PI*.5f);
                    float height = h * (i == 0 ? 1 : Range(.70f,.89f));
                    float reach = h * spread * (i == 0 ? .09f : Range(.25f,.37f));
                    float radius = h * Range(.010f,.014f);
                    var stem = new Vector3[13];
                    for (int k = 0; k <= 12; k++)
                    {
                        float t = k/12f;
                        stem[k] = Vector3.up * (height*t) + dir * (radius*.68f + reach*Pow(t,1.35f))
                            + side * (h * t * (.036f*Sin(6*t + azimuth) + Range(-.014f,.014f)));
                    }
                    Tube(stem, radius, lod == 0 ? 9 : lod == 1 ? 6 : 4, 1);
                    int offset = random.Next(7);
                    for (int j = 0; j < 7; j++)
                    {
                        var start = stem[4+j];
                        var outward = Radial(azimuth + j*2.4f + Range(-.35f,.35f));
                        var reachDir = (outward + dir * (i == 0 ? 0 : .52f)).normalized;
                        float length = h * spread * Range(.19f,.32f) * (1 - .075f*j);
                        var end = start + reachDir * length;
                        end.y = Min(h*.97f, start.y + height * Range(.075f,.23f));
                        var path = new Vector3[6];
                        for (int k = 0; k <= 5; k++)
                        {
                            float t = k/5f;
                            path[k] = Vector3.Lerp(start,end,t) + Sin(PI*t) * length *
                                (Vector3.up * Range(.085f,.14f) + side * Range(-.042f,.042f));
                            path[k].y = Min(path[k].y,h*.975f);
                        }
                        float r = radius * (.39f - .03f*j);
                        if (lod == 2) Tube(new[] { start, path[3], end }, r, 3, 1);
                        else Tube(path, r, lod == 0 ? 5 : 3, 1);
                        for (int k = 1; k <= 4; k++)
                        {
                            var turn = Radial(azimuth + j*2.4f + k*2.1f);
                            var tip = path[k] + (turn + Vector3.up*Range(.55f,1.85f)) * (length*Range(.19f,.39f));
                            tip.y = Min(tip.y,h*.99f);
                            var fork = Vector3.Lerp(path[k],tip,.58f) + turn * (.025f*length);
                            if (lod == 2) continue;
                            Tube(new[] { path[k], fork, tip }, r*.47f, 3, lod == 0 ? 1 : 2);
                            if (lod == 0)
                            {
                                Tube(new[] { fork, fork + (reachDir + Vector3.up*.4f)*(.18f*length) }, r*.24f, 3, 1);
                                Tube(new[] { fork, fork + (Vector3.up - turn*.3f)*(.21f*length) }, r*.22f, 3, 1);
                            }
                        }
                        if ((j*3 + offset)%7 >= bunches) continue;
                        var centre = end + reachDir*.052f - Vector3.up*.144f;
                        var knot = end + reachDir*.036f - Vector3.up*.05f;
                        Tube(new[] { end, knot, centre }, .005f, 3, lod == 2 ? 2 : 1);
                        if (lod == 0)
                            for (int k = 0; k < 4; k++)
                                Tube(new[] { knot, centre + Radial(k*PI*.5f)*.062f }, .003f, 3, 1);
                        clusters.Add(centre);
                    }
                }
            }

            internal void Fruit(Mesh mesh, int seed, float scale)
            {
                // UV2 identifies berries and the exposed top of each bunch. Both
                // surfaces share a single draw and the same weather property block.
                for (int i = 0; i < vertices.Count; i++) fruit.Add(Vector2.zero);
                var rng = new System.Random(seed ^ 7351);
                foreach (var centre in clusters)
                {
                    float size = scale * Lerp(.82f,1.15f,(float)rng.NextDouble());
                    float angle = (float)rng.NextDouble()*2*PI;
                    int count = lod == 0 ? 10 : lod == 1 ? 5 : 1;
                    for (int i = 0; i < count; i++)
                    {
                        float t = (i+.5f)/count;
                        float distance = lod == 2 ? 0 : Sqrt(t) * (lod == 0 ? .087f : .07f);
                        var offset = Radial(angle + i*2.39996f)*distance;
                        offset.y = lod == 2 ? 0 : (t-.5f)*.037f + .014f*Sin(4*i+angle);
                        var radii = lod == 2 ? new Vector3(.116f,.063f,.116f) :
                            Vector3.one * (lod == 0 ? .037f : .056f);
                        Berry(centre + offset*size, radii*size, angle+i, .78f+.21f*Sin(3*i+angle), t);
                    }
                    if (lod == 0) SnowCap(centre, size, angle);
                }
                Write(mesh);
                mesh.SetUVs(1, fruit);
            }

            // The cap collapses into the bunch at zero depth. Its edge overlaps the upper berries.
            void SnowCap(Vector3 centre, float size, float angle)
            {
                int top = vertices.Count;
                vertices.Add(centre);
                normals.Add(Vector3.up);
                fruit.Add(new Vector2(-1, 1));
                uv.Add(new Vector2(.5f,.5f));
                for (int ring = 0; ring < 2; ring++)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        var dir = Radial(angle + i*PI/3);
                        float reach = (ring == 0 ? .057f : .085f) * size * (1 + .09f*Sin(i*4+angle));
                        vertices.Add(centre + dir*reach);
                        normals.Add((dir + Vector3.up*(ring == 0 ? 1.6f : .38f)).normalized);
                        fruit.Add(new Vector2(-1, ring == 0 ? .79f : .19f));
                        uv.Add(new Vector2(.5f,.5f) + new Vector2(dir.x,dir.z)*reach*4);
                        int a = top+1+i, b = top+1+(i+1)%6;
                        if (ring == 0)
                        {
                            indices.Add(top); indices.Add(b); indices.Add(a);
                        }
                        else
                        {
                            indices.Add(a); indices.Add(b); indices.Add(a+6);
                            indices.Add(a+6); indices.Add(b); indices.Add(b+6);
                        }
                    }
                }
            }

            void Berry(Vector3 centre, Vector3 radius, float angle, float tint, float layer)
            {
                int first = vertices.Count;
                int sides = lod == 0 ? 5 : 4;
                Add(Vector3.up, .5f, 1);
                Add(Vector3.down, .5f, 0);
                if (lod == 0)
                {
                    // Two staggered pentagons form a smooth-shaded icosahedron.
                    for (int j = 0; j <= sides; j++)
                    {
                        float a = angle + 2*PI*j/sides;
                        Add(Radial(a)*.8944272f + Vector3.up*.4472136f, j/(float)sides, .72f);
                        Add(Radial(a+PI/5)*.8944272f - Vector3.up*.4472136f, (j+.5f)/sides, .28f);
                        if (j == sides) break;
                        int k = first+2+j*2;
                        indices.Add(first); indices.Add(k+2); indices.Add(k);
                        indices.Add(k); indices.Add(k+2); indices.Add(k+1);
                        indices.Add(k+1); indices.Add(k+2); indices.Add(k+3);
                        indices.Add(first+1); indices.Add(k+1); indices.Add(k+3);
                    }
                    return;
                }
                for (int j = 0; j <= sides; j++)
                {
                    Add(Radial(angle + 2*PI*j/sides), j/(float)sides, .5f);
                    if (j == sides) break;
                    int a = first+2+j;
                    indices.Add(first); indices.Add(a+1); indices.Add(a);
                    indices.Add(first+1); indices.Add(a); indices.Add(a+1);
                }

                void Add(Vector3 normal, float u, float v)
                {
                    vertices.Add(centre + Vector3.Scale(normal,radius));
                    normals.Add(normal);
                    uv.Add(new Vector2(u,v));
                    fruit.Add(new Vector2(tint,layer));
                }
            }
        }
    }
}
