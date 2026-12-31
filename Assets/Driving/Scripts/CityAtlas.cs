using System.Collections.Generic;
using Driving.Streets;
using UnityEngine;

namespace Driving
{
    // All map data stays in world XZ metres. Routing can use Roads directly,
    // independently of the resolution and orientation of the display.
    internal sealed class CityAtlas
    {
        internal readonly StreetPlan Roads;
        internal readonly List<Vector2[]> Houses = new();

        internal CityAtlas(StreetPlan plan) => Roads = plan;

        internal void AddHouse(Vector3 position, float yaw, float length)
        {
            var centre = new Vector2(position.x, position.z);
            var angle = yaw * Mathf.Deg2Rad;
            var right = new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle));
            var end = right * (.5f * length);
            var side = Vector2.Perpendicular(right) * 5.5f;
            Houses.Add(new[] { centre-end-side, centre+end-side, centre+end+side, centre-end+side });
        }

        internal Texture2D Bake(out CityRoute route)
        {
            var paint = new Raster();
            paint.Draw(this);
            route = new CityRoute(paint);
            var texture = new Texture2D(Raster.Size, Raster.Size, TextureFormat.RGBA32, true)
            {
                name = "City atlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            texture.SetPixels32(paint.Pixels);
            texture.Apply(true, true);
            return texture;
        }

        internal sealed class Raster
        {
            internal const int Size = 2048;
            const float Scale = Size / (2f * StreetPlan.Limit);
            internal readonly Color32[] Pixels = new Color32[Size * Size];
            readonly List<float> intersections = new();
            static readonly Color32 Background = new(25, 39, 49, 255);
            static readonly Color32 Path = new(77, 100, 111, 255);
            static readonly Color32 Yard = new(144, 164, 170, 255);
            static readonly Color32 Road = new(216, 224, 219, 255);
            static readonly Color32 House = new(153, 165, 181, 255);

            internal bool Drivable(int pixel)
            {
                var colour = Pixels[pixel];
                return colour.r == Road.r || colour.r == Yard.r;
            }

            internal void Draw(CityAtlas atlas)
            {
                System.Array.Fill(Pixels, Background);
                // Paint all pavements first so they never cut across intersections.
                for (int layer = 0; layer < 3; layer++)
                foreach (var s in atlas.Roads.items)
                {
                    bool road = s.kind == Feature.Road;
                    if (!road && s.kind is not (Feature.Path or Feature.Footpath)) continue;
                    if (layer == 0)
                    {
                        if (road && (s.Area || !(s.left.pavement || s.Right.pavement))) continue;
                    }
                    else if (!road || layer != (s.width < 5.6f ? 1 : 2)) continue;
                    var colour = layer == 0 ? Path : layer == 1 ? Yard : Road;
                    if (s.Outline) { Fill(s.stroke, colour); continue; }
                    foreach (var run in s.Runs())
                    {
                        int count = run.Area || run.IsTrail ? run.stroke.Length - 1 : run.curved ? 64 : 1;
                        var a = run.At(0);
                        for (int i = 1; i <= count; i++)
                        {
                            var b = run.At((float)i / count);
                            if (layer == 0 && road)
                            {
                                var normal = Vector2.Perpendicular((b-a).normalized);
                                Pavement(s.left, normal);
                                Pavement(s.Right, -normal);
                                void Pavement(Verge verge, Vector2 outward)
                                {
                                    if (!verge.pavement) return;
                                    var offset = outward * (s.width * .5f + verge.Width - verge.walk * .5f);
                                    Line(a+offset, b+offset, verge.walk, Path);
                                }
                            }
                            else Line(a, b, run.width, colour);
                            a = b;
                        }
                    }
                }
                foreach (var corners in atlas.Houses) Fill(corners, House);
            }

            // Short sections bound the pixel work even on diagonal avenues.
            void Line(Vector2 a, Vector2 b, float width, Color32 colour)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a,b) / 10f));
                var step = (b-a) * (Scale / n);
                float inv = 1f / Mathf.Max(.00001f, step.sqrMagnitude);
                float r = Mathf.Max(1.25f, width * Scale * .5f);
                var p = a * Scale + Vector2.one * (Size * .5f - .5f);
                for (int i = 0; i < n; i++, p += step)
                {
                    var lo = Vector2.Min(p, p+step) - Vector2.one * r;
                    var hi = Vector2.Max(p, p+step) + Vector2.one * r;
                    int x0 = Mathf.Max(0, Mathf.CeilToInt(lo.x)), x1 = Mathf.Min(Size-1, Mathf.FloorToInt(hi.x));
                    for (int y = Mathf.Max(0, Mathf.CeilToInt(lo.y)); y <= hi.y && y < Size; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var d = new Vector2(x,y) - p;
                        d -= step * Mathf.Clamp01(Vector2.Dot(d, step) * inv);
                        if (d.sqrMagnitude <= r*r) Pixels[y*Size+x] = colour;
                    }
                }
            }

            void Fill(Vector2[] points, Color32 colour)
            {
                float low = StreetPlan.Limit, high = -StreetPlan.Limit;
                foreach (var p in points) { low = Mathf.Min(low,p.y); high = Mathf.Max(high,p.y); }
                for (int y = Edge(low); y < Edge(high); y++)
                {
                    float z = (y+.5f)/Scale - StreetPlan.Limit;
                    intersections.Clear();
                    var a = points[^1];
                    foreach (var b in points)
                    {
                        if ((a.y > z) != (b.y > z)) intersections.Add(a.x + (z-a.y)*(b.x-a.x)/(b.y-a.y));
                        a = b;
                    }
                    intersections.Sort();
                    for (int i = 1; i < intersections.Count; i += 2)
                    {
                        int x = Edge(intersections[i-1]);
                        System.Array.Fill(Pixels, colour, y*Size+x, Edge(intersections[i])-x);
                    }
                }
            }

            static int Edge(float metres) => Mathf.Clamp(Mathf.CeilToInt((metres+StreetPlan.Limit)*Scale-.5f),0,Size);
        }
    }
}
