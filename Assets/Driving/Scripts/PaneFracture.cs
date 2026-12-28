using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // One projection in pane-local space for picking, tint, snow film and drift.
    // Only damaged laminates own a texture. R = crushed glass, G = missing film.
    internal sealed class PaneFracture
    {
        static readonly int Mask = Shader.PropertyToID("_FractureMask");
        static readonly int U = Shader.PropertyToID("_FractureU");
        static readonly int V = Shader.PropertyToID("_FractureV");
        static readonly int State = Shader.PropertyToID("_FractureState");
        static readonly Dictionary<Renderer, PaneFracture> punctured = new();
        static readonly List<Vector3> vertices = new();
        static readonly List<int> indices = new();
        // Main-thread scratch. Each tear is baked into the mask before the next hit.
        static readonly float[] rim = new float[64];
        static readonly MaterialPropertyBlock block = new();
        readonly Renderer pane;
        readonly Vector4 u, v;
        readonly int width, height;
        readonly float density;
        Texture2D mask;
        Vector4 web;
        bool Crazed => web.x > 0;

        public PaneFracture(Renderer view)
        {
            pane = view;
            var t = pane.transform;
            // Do not assume UVs, pivot orientation or a closed door. Estimate the
            // plane by area, folding the back faces of double-sided meshes over.
            Vector3 normal = Vector3.zero;
            vertices.Clear();
            if (view.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh && filter.sharedMesh.isReadable)
            {
                var mesh = filter.sharedMesh;
                mesh.GetVertices(vertices);
                for (int i = 0; i < vertices.Count; i++) vertices[i] = t.TransformVector(vertices[i]);
                mesh.GetTriangles(indices, 0);
                for (int i = 0; i < indices.Count; i += 3)
                {
                    var a = vertices[indices[i]];
                    var n = Vector3.Cross(vertices[indices[i+1]] - a, vertices[indices[i+2]] - a);
                    normal += Vector3.Dot(normal, n) < 0 ? -n : n;
                }
            }
            if (normal.sqrMagnitude < 1e-10f) normal = t.forward;
            normal.Normalize();
            var across = Vector3.Cross(Mathf.Abs(normal.y) > .98f ? t.forward : Vector3.up, normal).normalized;
            var up = Vector3.Cross(normal, across);
            Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity), max = -min;
            foreach (var vertex in vertices)
            {
                var p = new Vector2(Vector3.Dot(vertex, across), Vector3.Dot(vertex, up));
                min = Vector2.Min(p, min);
                max = Vector2.Max(p, max);
            }
            if (vertices.Count == 0) { min = -Vector2.one; max = Vector2.one; }
            Vector2 size = max - min;
            const int resolution = 384;
            density = (resolution - 4f) / Mathf.Max(.25f, Mathf.Max(size.x, size.y));
            width = Mathf.Clamp(Mathf.CeilToInt(size.x * density) + 4, 8, resolution);
            height = Mathf.Clamp(Mathf.CeilToInt(size.y * density) + 4, 8, resolution);
            u = Axis(across, min.x);
            v = Axis(up, min.y);

            Vector4 Axis(Vector3 axis, float start)
            {
                Vector4 row = t.localToWorldMatrix.transpose.MultiplyVector(axis);
                row.w = 2f / density - start;
                return row;
            }
        }

        Vector2 Project(Vector3 world)
        {
            var p = pane.transform.InverseTransformPoint(world);
            var q = new Vector4(p.x, p.y, p.z, 1);
            return new Vector2(Vector4.Dot(u, q), Vector4.Dot(v, q));
        }

        public static bool Retained(Renderer view) => punctured.ContainsKey(view);

        // Project the same mask into the original bullet decal. Its detailed lip
        // survives subsequent hits, except where a larger piece of film falls out.
        public static void BindDecal(Renderer view, Matrix4x4 toMark, MaterialPropertyBlock properties)
        {
            if (!punctured.TryGetValue(view, out var f)) return;
            var toPane = toMark.inverse.transpose;
            properties.SetTexture(Mask, f.mask);
            properties.SetVector(U, toPane * f.u * (f.density / f.width));
            properties.SetVector(V, toPane * f.v * (f.density / f.height));
        }

        public static bool Open(Renderer view, Vector3 world)
        {
            if (punctured.Count == 0 || !punctured.TryGetValue(view, out var fracture)) return false;
            var pixel = fracture.Project(world) * fracture.density;
            return fracture.mask.GetPixelBilinear(pixel.x / fracture.width, pixel.y / fracture.height).g >= .25f;
        }

        public void Craze(Vector3 point, float cellSize)
        {
            var centre = Project(point);
            Bind(new Vector4(1, 1f / Mathf.Max(.01f, cellSize), centre.x, centre.y));
        }

        public void CrackWindshield(Vector3 point, float load)
        {
            if (!Crazed) DrawFracture(point, 0, 0, 0, 0, false, Mathf.Clamp01(load));
        }

        // A polar outline keeps the impact inside the hole. Stagger the size
        // and aspect of successive tears so nearby shots read differently at a distance.
        int BuildTear(System.Random random, int hit, float radius, out float extent)
        {
            float Sample() => (float)random.NextDouble();
            float phase = (pane.GetInstanceID() & 255) / 256f;
            float scale = .66f + .56f * Mathf.Repeat(phase + hit * .381966f, 1f);
            float elongation = .03f + .34f * Mathf.Repeat(phase + hit * .57f, 1f);
            float skew = .08f + .16f * Sample();
            float tilt = Sample() * Mathf.PI * 2;
            int count = random.Next(7, 16) * 4;
            for (int i = 0; i < count; i += 4)
            {
                float a = i * (2 * Mathf.PI / count);
                float shape = 1 + elongation * Mathf.Cos(2*a) + skew * Mathf.Cos(a + tilt);
                rim[i] = scale * shape * (.75f + .5f * Sample());
            }
            // Subdivide broad facets into chips and leave a few slivers of film.
            for (int stride = 2; stride > 0; stride /= 2)
                for (int i = stride; i < count; i += 2 * stride)
                    rim[i] = .5f * (rim[i-stride] + rim[(i+stride) % count]) + (Sample() - .5f) * .17f * stride;
            int slivers = random.Next(1, 4);
            for (int i = 0; i < slivers; i++) rim[random.Next(count)] *= .62f;

            extent = 0;
            for (int i = 0; i < count; i++)
            {
                rim[i] = radius * Mathf.Clamp(rim[i], .54f, 1.48f);
                extent = Mathf.Max(extent, rim[i]);
            }
            return count;
        }

        static float TearRadius(float angle, int count)
        {
            float index = Mathf.Repeat(angle * (count / (2 * Mathf.PI)), count);
            int i = Mathf.Min((int)index, count - 1);
            return Mathf.Lerp(rim[i], rim[(i + 1) % count], index - i);
        }

        public void Puncture(Vector3 point, float radius, float reach, float haze, int hit, bool torn) =>
            DrawFracture(point, radius, reach, haze, hit, torn, -1);

        void DrawFracture(Vector3 point, float radius, float reach, float haze, int hit, bool torn, float collision)
        {
            if (!mask)
            {
                mask = new Texture2D(width, height, TextureFormat.RG16, true, true)
                {
                    name = "Laminated glass", wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave
                };
                mask.GetPixelData<byte>(0).AsSpan().Clear();
            }
            if (collision < 0) punctured[pane] = this;
            var centre = Project(point) * density;
            var pixels = mask.GetPixelData<byte>(0);
            int seed = unchecked(pane.GetInstanceID() + hit * 7919);
            if (torn) seed ^= Mathf.RoundToInt(centre.x) * 73856093 ^ Mathf.RoundToInt(centre.y) * 19349663;
            var random = new System.Random(seed);
            float Sample() => (float)random.NextDouble();
            void Whiten(int x, int y, float amount)
            {
                if ((uint)x >= width || (uint)y >= height) return;
                int index = (x + y * width) * 2;
                pixels[index] = (byte)Mathf.Max(pixels[index], Mathf.Clamp01(amount) * 255f);
            }

            // Subpixel line coverage keeps the spokes readable through the mip chain.
            void Line(Vector2 from, Vector2 to, float strength)
            {
                int count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) * 1.4f));
                for (int i = 0; i <= count; i++)
                {
                    var p = Vector2.LerpUnclamped(from, to, i / (float)count);
                    int x = Mathf.FloorToInt(p.x - .5f), y = Mathf.FloorToInt(p.y - .5f);
                    for (int j = y; j <= y+1; j++)
                        for (int k = x; k <= x+1; k++)
                        {
                            float dx = k + .5f - p.x, dy = j + .5f - p.y;
                            Whiten(k, j, strength * (1f - 1.15f * (dx*dx + dy*dy)));
                        }
                }
            }

            if (collision >= 0)
            {
                // A broad load produces several crushed patches. Long cracks kink
                // and fork away from the contact and the stressed lower seal.
                Vector2 Jitter() => new(Sample()-.5f, Sample()-.5f);
                void BreakLine(Vector2 pos, float heading, float length, float strength, bool fork)
                {
                    float curve = (Sample()-.5f)*.10f;
                    while (length > 0 && pos.x >= 0 && pos.x < width && pos.y >= 0 && pos.y < height)
                    {
                        heading += curve + (Sample()-.5f)*.34f;
                        float step = density * (.011f + .029f*Sample());
                        var next = pos + new Vector2(Mathf.Cos(heading), Mathf.Sin(heading))*step;
                        Line(pos, next, strength*(.6f+.5f*Sample()));
                        if (fork && Sample() < .24f)
                            BreakLine(next,heading+(Sample()<.5f?-1:1)*(.35f+Sample()),density*(.04f+.21f*Sample()),strength*.68f,false);
                        length -= step;
                        pos = next;
                    }
                }
                for (int i=0; i<38+collision*36; i++)
                {
                    var origin = new Vector2(Sample()*width,Sample()*height);
                    BreakLine(origin, Sample()*Mathf.PI*2, (.12f+.55f*Sample())*density, .3f+.44f*Sample(), true);
                }
                for (int i=0; i<4; i++)
                {
                    var patch = centre + Jitter()*density*(i==0 ? .045f : .52f);
                    patch.x = Mathf.Clamp(patch.x, .06f*width,.94f*width);
                    patch.y = Mathf.Clamp(patch.y, .06f*height,.94f*height);
                    for (int j=0; j<24+collision*25; j++)
                    {
                        var origin = patch + Vector2.Scale(Jitter(), new Vector2(.18f,.095f))*density;
                        float heading = Sample()*Mathf.PI*2;
                        float length = .035f + Sample()*Sample()*(j%4==0 ? 1f : .22f);
                        BreakLine(origin, heading, length*density, .56f+.52f*Sample(), true);
                    }
                }
                mask.Apply();
                web = new Vector4(2, 1+collision, centre.x/width, centre.y/height);
                Bind(web);
                return;
            }

            float hole = radius * density;
            float rotation = Sample() * Mathf.PI * 2;
            float extent = hole * 1.3f;
            int rimCount = torn ? BuildTear(random, hit, hole, out extent) : 0;
            Vector2 previous = default;
            int rays = random.Next(12, 19);
            for (int i = 0; i < rays; i++)
            {
                float angle = rotation + (i + Sample() * .75f) * (2 * Mathf.PI / rays);
                var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var side = new Vector2(-axis.y, axis.x);
                float start = torn ? TearRadius(angle - rotation, rimCount) : hole;
                float length = start + density * reach * (.32f + .8f * Sample());
                var p = centre + axis * (start * .72f);
                for (int j = 1; j <= 8; j++)
                {
                    var next = centre + axis * Mathf.Lerp(start, length, j / 8f) + side * (Sample() - .5f) * length * .09f;
                    Line(p, next, (.99f - .078f * j) * (.79f + .27f * Sample()));
                    if (j == 2)
                    {
                        if (i > 0 && Sample() < .6f) Line(previous, next, .47f);
                        previous = next;
                    }
                    if (j > 2 && Sample() < .19f)
                        Line(p, next + (axis + side * (Sample() - .5f) * 2) * length * .19f, .38f);
                    p = next;
                }
            }

            // Irregular torn lip, with a much denser halo of pulverized glass.
            int span = Mathf.CeilToInt(extent + density * .065f);
            for (int y = Mathf.Max(0, (int)centre.y-span); y < Mathf.Min(height, centre.y+span); y++)
                for (int x = Mathf.Max(0, (int)centre.x-span); x < Mathf.Min(width, centre.x+span); x++)
                {
                    var d = new Vector2(x + .5f, y + .5f) - centre;
                    float a = Mathf.Atan2(d.y, d.x);
                    float edge = torn ? TearRadius(a - rotation, rimCount) :
                        hole * (1 + .13f * Mathf.Sin(5*(a + rotation)) + .09f * Mathf.Sin(11*(a + rotation)));
                    float gap = d.magnitude - (edge + Sample() - .5f);
                    int green = (x + y * width) * 2 + 1;
                    // Half coverage marks small punctures with a dark decal core.
                    // Full coverage cuts through any overlapping decals as well.
                    if (gap < 0) pixels[green] = torn ? (byte)255 : (byte)Mathf.Max(128, pixels[green]);
                    float frost = (1.16f - gap / (density * .045f)) * (.31f + Sample());
                    Whiten(x, y, torn ? frost : frost * .48f);
                }
            mask.Apply();
            Bind(Crazed ? web : new Vector4(1, 0, haze, 0));
        }

        void Bind(Vector4 state)
        {
            var rowU = mask ? u * (density / width) : u;
            var rowV = mask ? v * (density / height) : v;
            void Write(Vector4 x, Vector4 y)
            {
                block.SetVector(U, x);
                block.SetVector(V, y);
                block.SetVector(State, state);
                block.SetTexture(Mask, mask ? mask : Texture2D.blackTexture);
            }
            var materials = pane.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (!materials[i] || !materials[i].HasProperty(State)) continue;
                pane.GetPropertyBlock(block, i);
                Write(rowU, rowV);
                pane.SetPropertyBlock(block, i);
            }
            foreach (Transform child in pane.transform)
            {
                if (!child.TryGetComponent<Renderer>(out var cap) || !BulletMarks.IsGlassFilm(cap)) continue;
                var toPane = pane.transform.worldToLocalMatrix * child.localToWorldMatrix;
                cap.GetPropertyBlock(block);
                Write(toPane.transpose * rowU, toPane.transpose * rowV);
                cap.SetPropertyBlock(block);
            }
        }

        public void Release()
        {
            punctured.Remove(pane);
            var old = mask;
            mask = null;
            web = default;
            if (pane) Bind(Vector4.zero);
            if (!old) return;
            if (Application.isPlaying) Object.Destroy(old);
            else Object.DestroyImmediate(old);
        }
    }
}
