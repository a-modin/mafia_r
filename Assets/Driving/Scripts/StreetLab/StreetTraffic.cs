using UnityEngine;

namespace Driving.Streets
{
    // Previous traffic is baked once per plan change. Player wheel contacts
    // continue to stamp the separate live texture in StreetGround.
    internal static class StreetTraffic
    {
        public static void Draw(Texture2D map, StreetPlan plan)
        {
            int size = map.width;
            float scale = size / (2f * StreetPlan.Limit);
            map.SetPixelData(new byte[size * size], 0);
            var pixels = map.GetRawTextureData<byte>();
            foreach (var street in plan.items)
            {
                if (street.kind != Feature.Road) continue;
                float length = street.curved ? Vector2.Distance(street.a,street.control)
                    + Vector2.Distance(street.control,street.b) : Vector2.Distance(street.a,street.b);
                int steps = Mathf.CeilToInt(length * (street.curved ? 32 : 16));
                float lane = street.width >= 5.6f ? street.width * .25f : 0;
                for (int k = 0; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    Vector2 p = street.At(t), axis = street.Direction(t);
                    Vector2 side = new(axis.y, -axis.x);
                    Passes(p, side, 21);
                    if (lane > 0) Passes(p, -side, 45);
                }

                // Match the six offset passes and varying gauges of SnowRoadNetwork.
                void Passes(Vector2 p, Vector2 side, int seed)
                {
                    for (int pass = 0; pass < 6; pass++)
                    {
                        float phase = seed + pass * 31;
                        float gauge = .64f + .025f * ((seed + pass * 3) % 7);
                        float room = Mathf.Max(0, street.width * .5f - lane - gauge - .16f);
                        float drift = (pass - 2.5f) * .38f + SnowRoadNetwork.TrafficWander(p,phase);
                        var centre = p + side * (lane + Mathf.Clamp(drift, -room, room));
                        float strength = (.99f - .085f * ((pass * 5) % 6))
                            * (.65f + .35f * Mathf.PerlinNoise(p.x * .53f + phase, p.y * .53f + 9));
                        Stamp(centre - side * gauge, strength);
                        Stamp(centre + side * gauge, strength);
                    }
                }
            }
            map.Apply();

            void Stamp(Vector2 position, float strength)
            {
                Vector2 uv = position * scale + Vector2.one * (size * .5f - .5f);
                int x = Mathf.RoundToInt(uv.x), y = Mathf.RoundToInt(uv.y);
                for (int j = Mathf.Max(0,y-3); j <= Mathf.Min(size-1,y+3); j++)
                for (int i = Mathf.Max(0,x-3); i <= Mathf.Min(size-1,x+3); i++)
                {
                    float r = Vector2.Distance(new Vector2(i,j),uv) / scale;
                    float value = strength * Mathf.SmoothStep(1,0,(r - .065f) / .115f);
                    int index = j * size + i;
                    pixels[index] = (byte)Mathf.Max(pixels[index], Mathf.RoundToInt(value * 255));
                }
            }
        }
    }
}
