using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    internal sealed class SpruceTrunk : MonoBehaviour
    {
        internal const string Label = "Генератор ели";
        internal const int Sides = 64, Rings = 161;
        const int Stride = Sides + 1;
        const int WallCount = Rings * Stride;
        Mesh mesh, branches, twigs, needles, caps;
        SpruceLod levels;
        internal SpruceLod Levels => levels ??= new SpruceLod(mesh, branches, twigs, needles, caps, foliage.Snow, snowAmount);
        MeshRenderer branchRenderer, twigRenderer;
        MeshRenderer capRenderer;
        float snowAmount;
        CourtyardPropSnow branchSnow;
        MaterialPropertyBlock needleProperties;
        Vector3[] centers;
        internal System.ReadOnlySpan<Vector3> BranchCenters => centers;
        readonly SpruceFoliage foliage = new();
        internal MeshRenderer NeedleRenderer { get; private set; }
        internal float Density { get; set; } = 1f;
        internal bool ShowFoliage
        {
            get => twigRenderer.enabled;
            set
            {
                twigRenderer.enabled = NeedleRenderer.enabled = value;
                UpdateCaps();
            }
        }
        internal bool ShowBranches
        {
            get => branchRenderer.gameObject.activeSelf;
            set => branchRenderer.gameObject.SetActive(value);
        }

        internal static SpruceTrunk Create(float height, float diameter, int seed, int tiers = 20, float spread = 1f, float density = 1f)
        {
            var obj = new GameObject(Label);
            var trunk = obj.AddComponent<SpruceTrunk>();
            trunk.mesh = new Mesh { name = "Ствол ели" };
            obj.AddComponent<MeshFilter>().sharedMesh = trunk.mesh;
            var bark = Resources.Load<Material>("SpruceBark");
            obj.AddComponent<MeshRenderer>().sharedMaterial = bark;
            MeshRenderer Part(string name, Material material, out Mesh part)
            {
                var child = new GameObject(name);
                child.transform.SetParent(obj.transform, false);
                part = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                child.AddComponent<MeshFilter>().sharedMesh = part;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                return renderer;
            }
            trunk.branchRenderer = Part("Основные ветви", bark, out trunk.branches);
            trunk.twigRenderer = Part("Побеги", bark, out trunk.twigs);
            trunk.NeedleRenderer = Part("Хвоя", Resources.Load<Material>("SpruceFoliage"), out trunk.needles);
            trunk.capRenderer = Part("Снежные шапки", Resources.Load<Material>("Bench Snow"), out trunk.caps);
            trunk.caps.MarkDynamic();
            var snowProperties = new MaterialPropertyBlock();
            snowProperties.SetFloat("_SnowBrightness", .78f);
            trunk.capRenderer.SetPropertyBlock(snowProperties);
            trunk.capRenderer.transform.SetParent(trunk.branchRenderer.transform, false);
            trunk.twigRenderer.transform.SetParent(trunk.branchRenderer.transform, false);
            trunk.NeedleRenderer.transform.SetParent(trunk.branchRenderer.transform, false);
            trunk.Density = density;
            trunk.Generate(height, diameter, seed, tiers, spread);
            return trunk;
        }

        void OnDestroy()
        {
            levels?.Release();
            foreach (var part in new[] { mesh, branches, twigs, needles, caps })
            {
                if (Application.isPlaying) Destroy(part);
                else DestroyImmediate(part);
            }
        }

        static float Phase(int seed) => (seed * 2.399963f) % (2 * PI);
        internal static float Taper(float t) => .018f + .982f * (1 - .54f * t - .46f * Pow(t, 4));

        internal static Vector3 Axis(float height, float diameter, int seed, float t)
        {
            float phase = Phase(seed);
            float scale = diameter * .5f * t;
            return new Vector3((.13f * Sin(5 * t + phase) + .032f * Sin(14 * t)) * scale,
                height * t, .1f * Cos(7 * t + phase) * scale);
        }

        internal void Generate(float height, float diameter, int seed, int tiers = 20, float spread = 1f)
        {
            GenerateBranches(height, diameter, seed, tiers, spread);
            var vertices = new Vector3[WallCount + 2 * Stride];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[6 * Sides * Rings];
            int index = 0;
            float phase = Phase(seed);
            float radius = diameter * .5f;

            for (int row = 0; row < Rings; row++)
            {
                // Concentrate rings near the root flare, keeping the leader slender.
                float s = row / (Rings - 1f);
                float t = s * (.24f + .76f * s);
                float y = height * t;
                float taper = Taper(t);
                float flare = Exp(-y / (.42f * diameter));
                var axis = Axis(height, diameter, seed, t);
                int start = row * Stride;
                for (int col = 0; col <= Sides; col++)
                {
                    float u = col / (float)Sides;
                    float a = 2 * PI * (col % Sides) / Sides;
                    float x = Cos(a), z = -Sin(a);
                    float ridges = .5f + .32f * Cos(6 * a + phase) + .18f * Sin(9 * a - phase);
                    float grain = PerlinNoise(12 + 5 * x + phase + y * .8f, 20 + 5 * z + y * 1.4f) - .5f;
                    float uneven = .028f * Sin(3 * a + phase + t * 5) + .016f * Cos(7 * a - y * .6f);
                    float r = radius * (taper * (1 + uneven + .093f * grain) + flare * (.25f + .75f * ridges));
                    int i = start + col;
                    vertices[i] = axis + new Vector3(x, 0, z) * r;
                    // One wrap at every ring. V density increases as the bark narrows.
                    uv[i] = new Vector2(u + .13f * phase + .034f * Sin(y * 1.3f + phase),
                        y * (1 + .55f * t) / (PI * diameter) + .035f * grain);
                    if (row == 0 || col == Sides) continue;
                    triangles[index++] = i - Stride;
                    triangles[index++] = i + 1 - Stride;
                    triangles[index++] = i;
                    triangles[index++] = i;
                    triangles[index++] = i + 1 - Stride;
                    triangles[index++] = i + 1;
                }
            }

            // Separate vertices keep the end faces flat and the bark normals smooth.
            for (int end = 0; end < 2; end++)
            {
                int rim = end * (Rings - 1) * Stride;
                int center = WallCount + end * Stride;
                for (int i = 0; i < Sides; i++)
                {
                    int edge = center + 1 + i;
                    vertices[edge] = vertices[rim + i];
                    vertices[center] += vertices[edge] / Sides;
                    int next = center + 1 + (i + 1) % Sides;
                    triangles[index++] = center;
                    triangles[index++] = end == 0 ? next : edge;
                    triangles[index++] = end == 0 ? edge : next;
                }
                for (int i = center; i <= center + Sides; i++)
                    uv[i] = new Vector2(vertices[i].x, vertices[i].z) / (PI * diameter);
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            SmoothSeams(mesh, 1, WallCount, Rings, Sides);
            SceneMeshView.RefreshVertices(mesh, vertices);
        }

        internal void GenerateBranches(float height, float diameter, int seed, int tiers, float spread)
        {
            centers = SpruceBranches.Generate(branches, height, diameter, seed, tiers, spread);
            if (branchSnow) branchSnow.SurfaceChanged();
            GenerateFoliage(height, diameter, seed);
        }

        internal void SetSnow(float depth, bool solid = false)
        {
            depth = Clamp(depth, 0f, BenchSnow.MaxDepth);
            if (depth > 0 && !branchSnow)
            {
                // The exposed wood has its own layer even when shoots are hidden.
                branchSnow = branchRenderer.gameObject.AddComponent<CourtyardPropSnow>();
                branchSnow.ManagedByEditor = true;
                branchSnow.SetAccumulationSurface(branchRenderer.GetComponent<MeshFilter>());
            }
            if (branchSnow) branchSnow.SetDepth(depth);
            snowAmount = depth / BenchSnow.MaxDepth;
            UpdateCaps();
            needleProperties ??= new MaterialPropertyBlock();
            needleProperties.SetFloat("_Snow", snowAmount);
            needleProperties.SetFloat("_Solid", solid ? 1f : 0f);
            NeedleRenderer.SetPropertyBlock(needleProperties);
        }

        internal void FillImpactMeshes(Mesh[] snowCaps, Mesh wood, float amount)
        {
            Levels.UpdateSnow(foliage.Snow, amount, snowCaps);
            branchSnow.FillMesh(wood, amount * BenchSnow.MaxDepth);
        }

        void UpdateCaps()
        {
            capRenderer.enabled = ShowFoliage && snowAmount > 0;
            if (capRenderer.enabled)
            {
                foliage.Snow.Apply(caps, snowAmount);
                if (levels != null) levels.UpdateSnow(foliage.Snow, snowAmount, levels.snow);
            }
        }

        internal void GenerateFoliage(float height, float diameter, int seed)
        {
            foliage.Generate(centers, height, diameter, seed, Density, twigs, needles);
            twigs.RecalculateTangents();
            UpdateCaps();
        }

        internal Vector3 FoliageFocus()
        {
            // Look at an outer spray from the lit side, clear of the trunk.
            Vector3 point = centers[0];
            foreach (var center in centers)
                if (center.z < point.z) point = center;
            return transform.TransformPoint(point);
        }

        internal static void SmoothSeams(Mesh surface, int count, int verticesPerTube, int rings, int sides)
        {
            surface.RecalculateNormals();
            var normals = surface.normals;
            for (int tube = 0; tube < count; tube++)
            for (int ring = 0; ring < rings; ring++)
            {
                int i = tube * verticesPerTube + ring * (sides + 1);
                normals[i] = normals[i + sides] = (normals[i] + normals[i + sides]).normalized;
            }
            surface.normals = normals;
            surface.RecalculateTangents();
            var tangents = surface.tangents;
            for (int tube = 0; tube < count; tube++)
            for (int ring = 0; ring < rings; ring++)
            {
                int i = tube * verticesPerTube + ring * (sides + 1);
                Vector3 tangent = tangents[i] + tangents[i + sides];
                tangent.Normalize();
                tangents[i] = tangents[i + sides] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w);
            }
            surface.tangents = tangents;
        }
    }
}
