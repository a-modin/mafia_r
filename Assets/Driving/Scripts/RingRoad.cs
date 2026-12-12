using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal static class RingRoad
    {
        internal const float HalfWidth = 328f, HalfLength = 180f, TurnRadius = 32f;
        internal const float StreetHalfWidth = 4.65f, RoadHalfWidth = StreetHalfWidth * 2f;
        internal const float NorthExitX = 5.5f;
        internal static float LotExitZ => SnowRoadNetwork.PracticeLot.center.y;
        internal static readonly Vector2[] Centreline = BuildCentreline();

        internal static Vector3[] TrafficRoute(bool clockwise)
        {
            var centre = Centreline;
            var route = new Vector3[centre.Length];
            for (int i = 0; i < centre.Length; i++)
            {
                int index = clockwise ? centre.Length - 1 - i : i;
                var tangent = (centre[(index + (clockwise ? centre.Length - 1 : 1)) % centre.Length] -
                    centre[(index + (clockwise ? 1 : centre.Length - 1)) % centre.Length]).normalized;
                var right = new Vector2(tangent.y, -tangent.x);
                var point = centre[index] + right * StreetHalfWidth;
                route[i] = new Vector3(point.x, 0f, point.y);
            }
            return route;
        }

        static Vector2[] BuildCentreline()
        {
            float x = HalfWidth - TurnRadius, z = HalfLength - TurnRadius;
            var centres = new[] { new Vector2(x,z), new Vector2(-x,z), new Vector2(-x,-z), new Vector2(x,-z) };
            const int steps = 24;
            var path = new List<Vector2>(4 * (steps + 1));
            for (int corner = 0; corner < centres.Length; corner++)
                for (int i = 0; i <= steps; i++)
                {
                    float angle = (corner + i / (float)steps) * Mathf.PI * .5f;
                    path.Add(centres[corner] + TurnRadius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
                }
            return path.ToArray();
        }

        // Unroll the ring into a narrow texture. X is distance around the entire circuit,
        // Y is distance across the road. Both the noise and the texture join at the seam.
        internal static Texture2D BuildTrafficTracks(out bool[,] wornLanes)
        {
            const int stations = 4096, across = 256, drivers = 20;
            float length = 4f * (HalfWidth + HalfLength - 2f * TurnRadius) + 2f * Mathf.PI * TurnRadius;
            float metresPerRow = 2f * RoadHalfWidth / across;
            var pixels = new Color32[stations * across];
            for (int x = 0; x < stations; x++)
            {
                float angle = (x + .5f) * (2f * Mathf.PI / stations);
                var noisePoint = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (length / (2f * Mathf.PI));
                for (int driver = 0; driver < drivers; driver++)
                {
                    float seed = 59 + driver * 31;
                    float side = driver % 2 == 0 ? -1f : 1f;
                    bool outerLane = driver % 4 >= 2;
                    float change = 0f;
                    if (driver % 3 != 0)
                    {
                        float intention = Mathf.PerlinNoise(noisePoint.x * .008f + seed, noisePoint.y * .008f + 73);
                        change = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.47f, .71f, intention));
                    }
                    float lane = Mathf.Lerp(outerLane ? .75f : .25f, outerLane ? .25f : .75f, change);
                    float wander = SnowRoadNetwork.TrafficWander(noisePoint, seed);
                    float centre = side * (lane * RoadHalfWidth + (driver / 4 - 2) * .40f) + wander;
                    float gauge = .64f + .025f * ((driver * 3) % 7);
                    float strength = (.99f - .085f * ((driver * 5) % 6))
                        * (.65f + .35f * Mathf.PerlinNoise(noisePoint.x * .53f + seed, noisePoint.y * .53f + 9));
                    for (int wheel = -1; wheel <= 1; wheel += 2)
                    {
                        float tyre = centre + wheel * gauge;
                        float phase = (driver * .371f + wheel * .1f) * 2f * Mathf.PI;
                        float cos = .5f + .5f * Mathf.Cos(phase), sin = .5f + .5f * Mathf.Sin(phase);
                        int low = Mathf.Max(0, Mathf.FloorToInt((tyre + RoadHalfWidth - .18f) / metresPerRow));
                        int high = Mathf.Min(across-1, Mathf.FloorToInt((tyre + RoadHalfWidth + .18f) / metresPerRow));
                        for (int y = low; y <= high; y++)
                        {
                            float lateral = (y + .5f) * metresPerRow - RoadHalfWidth - tyre;
                            float edge = Mathf.InverseLerp(.065f, .18f, Mathf.Abs(lateral));
                            byte wear = (byte)Mathf.RoundToInt(255f * strength * (1f - Mathf.SmoothStep(0,1,edge)));
                            int i = y * stations + x;
                            if (wear <= pixels[i].r) continue;
                            float tread = (driver % 3 + .15f + .7f * Mathf.Clamp01(.5f + lateral / .36f)) / 3f;
                            pixels[i] = new Color32(wear, (byte)Mathf.RoundToInt(wear*cos),
                                (byte)Mathf.RoundToInt(wear*sin), (byte)Mathf.RoundToInt(wear*tread));
                        }
                    }
                }
            }
            var texture = new Texture2D(stations, across, TextureFormat.RGBA32, true, true)
            {
                name = "Ring road traffic tracks", wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            wornLanes = SnowRoadNetwork.WornLanes(pixels, stations, across);
            texture.SetPixelData(pixels, 0);
            texture.Apply(true, true);
            return texture;
        }

        internal static void PlaceLights(System.Action<Vector2, Vector3> place)
        {
            var path = Centreline;
            float length = 0;
            for (int i = 0; i < path.Length; i++)
                length += Vector2.Distance(path[i], path[(i + 1) % path.Length]);
            int pairs = Mathf.RoundToInt(length / 34f);
            float spacing = length / (2 * pairs);
            int lamp = 0;
            float travelled = 0;
            for (int i = 0; i < path.Length; i++)
            {
                var start = path[i];
                var delta = path[(i + 1) % path.Length] - start;
                float segment = delta.magnitude;
                var heading = delta / segment;
                var outward = new Vector2(heading.y, -heading.x);
                while (lamp < 2 * pairs && (lamp + .5f) * spacing < travelled + segment)
                {
                    float along = (lamp + .5f) * spacing - travelled;
                    var side = (lamp++ % 2 == 0) ? outward : -outward;
                    var post = start + along * heading + side * (RoadHalfWidth + 1.8f);
                    bool lotExit = Mathf.Abs(post.y - LotExitZ) < 7f && Mathf.Abs(post.x) < HalfWidth;
                    bool northExit = Mathf.Abs(post.x - NorthExitX) < 7f && post.y > 0 && post.y < HalfLength;
                    if (!lotExit && !northExit) place(post, new Vector3(-side.x, 0, -side.y));
                }
                travelled += segment;
            }
        }
    }
}
