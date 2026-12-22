using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class KioskSnowWear : MonoBehaviour
    {
        DeformableSnow ground;
        Vector3 lastCenter;
        Vector3 lastRight;

        void LateUpdate()
        {
            var active = DeformableSnow.Active;
            if (active != ground)
            {
                if (ground) ground.RemoveCounterWear(this);
                ground = active;
                lastRight = Vector3.zero;
            }
            if (!ground) return;
            var center = transform.TransformPoint(new Vector3(0, 0, 1.96f));
            var right = transform.right;
            if ((center - lastCenter).sqrMagnitude < .0004f && Vector3.Dot(right, lastRight) > .9999f) return;
            ground.SetCounterWear(this, center, right);
            lastCenter = center;
            lastRight = right;
        }

        void OnDisable()
        {
            if (ground) ground.RemoveCounterWear(this);
            ground = null;
            lastRight = Vector3.zero;
        }

        // A regular grid lets the snow round over the trim independently of the metal mesh.
        internal void BuildRoof(Vector3 origin, System.Func<Vector3, float, int> vertex,
            System.Action<int, int, int> triangle)
        {
            const int nx = 96, nz = 80;
            var strip = new int[nx + 1];
            var seed = transform.position;
            float sx = 31f + seed.x * .73f, sz = 73f + seed.z * .57f;
            for (int j = 0; j <= nz; j++)
            {
                float z = Mathf.Lerp(-1.53f, 1.33f, (float)j / nz);
                float y = Mathf.Min(2.654f, 2.581f + .055f * z);
                float end = Mathf.Min(z + 1.53f, 1.33f - z);
                int previous = 0;
                for (int i = 0; i <= nx; i++)
                {
                    float x = Mathf.Lerp(-1.6f, 1.6f, (float)i / nx);
                    float u = sx + x, v = sz + z;
                    float banks = Mathf.PerlinNoise(u * 1.3f, v * 1.6f);
                    float lumps = Mathf.PerlinNoise(u * 4.7f, v * 5.2f);
                    float grain = Mathf.PerlinNoise(u * 11f, v * 11f);
                    float edge = Mathf.Min(1.6f - Mathf.Abs(x), end);
                    float rim = Mathf.SmoothStep(.35f, 1f, edge / (.11f + .13f * lumps));
                    float ridge = (x - 1.17f + .28f * (banks - .5f)) / .34f;
                    float drift = Mathf.Exp(-ridge * ridge) * (.24f + .65f * banks);
                    float depth = rim * (.38f + .72f * banks + .28f * lumps + .14f * grain + drift);
                    int top = vertex(transform.TransformPoint(new Vector3(x, y, z)) - origin, depth);
                    int above = strip[i];
                    if (i > 0 && j > 0)
                    {
                        triangle(previous, strip[i - 1], top);
                        triangle(previous, top, above);
                    }
                    previous = above;
                    strip[i] = top;
                }
            }
        }
    }
}
