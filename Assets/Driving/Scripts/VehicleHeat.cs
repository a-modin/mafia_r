using UnityEngine;

namespace Driving
{
    // One heat pulse in world space. A capsule follows the chassis, even if the
    // explosion moves the wreck away before the next ash deposit.
    internal readonly struct VehicleHeat
    {
        const float ThinLayer = .08f;
        const int SamplesPerMetre = 8;
        readonly Vector2 centre, axis;
        readonly float halfLength, radius, exposure;
        internal readonly Vector2 min, max;

        internal VehicleHeat(Vector2 centre, Vector2 axis, Vector2 halfSize, float strength, bool blast)
        {
            this.centre = centre;
            this.axis = axis.normalized;
            halfLength = Mathf.Max(0, halfSize.y - halfSize.x * .65f);
            radius = halfSize.x + (blast ? 1.05f : .25f + .62f * strength);
            exposure = blast ? ThinLayer : .022f * strength;
            var bounds = new Vector2(Mathf.Abs(this.axis.x), Mathf.Abs(this.axis.y)) * halfLength
                + Vector2.one * (radius + .25f);
            min = centre - bounds;
            max = centre + bounds;
        }

        // Adjacent tiles share the last row of samples. Keep this low-resolution
        // mask independent of the much larger tyre texture and its two channels.
        internal void Apply(ref Texture2D mask, Renderer renderer, Vector2 origin, float size,
            System.Func<Vector2, float> depthAt)
        {
            int cells = Mathf.RoundToInt(size * SamplesPerMetre);
            int width = cells + 1;
            var lo = Vector2Int.Max(Vector2Int.zero, Vector2Int.CeilToInt((min - origin) * SamplesPerMetre));
            var hi = Vector2Int.Min(Vector2Int.one * cells, Vector2Int.FloorToInt((max - origin) * SamplesPerMetre));
            var pixels = mask ? mask.GetRawTextureData<byte>() : default;
            bool changed = false;
            for (int y = lo.y; y <= hi.y; y++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int index = x + y * width;
                int old = mask ? pixels[index] : 0;
                if (old == 255) continue;
                var point = origin + new Vector2(x, y) / SamplesPerMetre;
                var delta = point - centre;
                delta -= axis * Mathf.Clamp(Vector2.Dot(delta, axis), -halfLength, halfLength);
                float edge = radius - delta.magnitude;
                if (edge < -.25f) continue;
                edge += .48f * (Mathf.PerlinNoise(point.x * 1.6f + 32, point.y * 1.6f + 9) - .5f);
                float weight = Mathf.SmoothStep(0, 1, edge / (radius * .92f));
                int limit = Mathf.RoundToInt(255 * weight);
                if (limit <= old) continue;
                float depth = depthAt(point);
                if (depth <= 0 || depth >= ThinLayer) continue;
                int value = Mathf.Min(limit, old + Mathf.RoundToInt(limit * exposure / depth));
                if (value <= old) continue;
                if (!mask)
                {
                    mask = new Texture2D(width, width, TextureFormat.R8, false, true)
                        { name = "Soot on paving", wrapMode = TextureWrapMode.Clamp };
                    pixels = mask.GetRawTextureData<byte>();
                    pixels.AsSpan().Clear();
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block);
                    block.SetTexture("_VehicleSoot", mask);
                    block.SetVector("_SootMap", new Vector4(origin.x, origin.y, SamplesPerMetre / (float)width, .5f / width));
                    renderer.SetPropertyBlock(block);
                }
                pixels[index] = (byte)value;
                changed = true;
            }
            if (changed) mask.Apply(false);
        }
    }
}
