using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    internal abstract class DeciduousTree : MonoBehaviour
    {
        protected abstract bool IsRowan { get; }
        protected Mesh preview;
        Mesh[] levels;
        Renderer[] bark;
        MaterialPropertyBlock snowProperties;
        internal float SnowDepth { get; private set; }

        internal void SetSnow(float depth)
        {
            if (bark == null) return;
            SnowDepth = Clamp(depth, 0, BenchSnow.MaxDepth);
            snowProperties ??= new MaterialPropertyBlock();
            foreach (var part in bark)
            {
                part.GetPropertyBlock(snowProperties);
                snowProperties.SetFloat("_SnowDepth", SnowDepth);
                part.SetPropertyBlock(snowProperties);
            }
        }

        float nextImpact;
        protected void OnCollisionEnter(Collision hit)
        {
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent<VehicleController>(out _)) return;
            if (hit.contactCount == 0 || Abs(Vector3.Dot(hit.relativeVelocity, hit.GetContact(0).normal)) < .5f) return;
            Shake(Time.time, DeformableSnow.SpraySurface(gameObject));
        }

        internal void Shake(float now, DeformableSnow ground)
        {
            if (levels == null || SnowDepth <= 0 || now < nextImpact) return;
            nextImpact = now + .55f;
            if (ground) ground.DropSpruceSnow(transform, levels[0], SnowDepth / BenchSnow.MaxDepth, upperBranches: true);
            float remaining = SnowDepth * .7f;
            SetSnow(remaining < .01f * BenchSnow.MaxDepth ? 0 : remaining);
        }

        internal int Seed { get; private set; }
        internal bool Restored { get; private set; }

        internal static string FileFor(int seed, bool rowan) => System.IO.Path.Combine(Application.persistentDataPath,
            "DrivingCity", $"{(rowan ? "rowan1" : "linden1")}-{seed:X8}.bin");

        internal static Mesh[] Bake(int seed, bool rowan)
        {
            var meshes = NewLevels(rowan);
            for (int i = 0; i < meshes.Length; i++)
            {
                if (rowan) RowanTree.BuildCity(meshes[i], seed, i);
                else LindenTree.Build(meshes[i], seed, LindenTree.Height, LindenTree.Diameter, 1, 4, i);
            }
            if (CityBake.Write(FileFor(seed, rowan), w =>
            {
                foreach (var mesh in meshes) CityBake.SaveMesh(w, mesh);
            })) return meshes;
            Release(meshes);
            return null;
        }

        static Mesh[] NewLevels(bool rowan)
        {
            string name = rowan ? "Рябина" : "Липа";
            return new[] { new Mesh { name = name }, new Mesh { name = name + " · средняя" },
                new Mesh { name = name + " · дальняя" } };
        }

        internal bool Initialize(int seed, bool planting)
        {
            Seed = seed;
            // On a fresh Windows install only the city layout and its seeds are available.
            if (planting || !System.IO.File.Exists(FileFor(seed, IsRowan)))
            {
                levels = Bake(seed, IsRowan);
                if (levels == null) return false;
            }
            else
            {
                levels = NewLevels(IsRowan);
                Restored = CityBake.Read(FileFor(seed, IsRowan), r =>
                {
                    foreach (var mesh in levels) CityBake.LoadMesh(r, mesh);
                });
                if (!Restored) return false;
            }
            bark = new Renderer[levels.Length];
            var lods = new LOD[3];
            for (int i = 0; i < levels.Length; i++)
            {
                var child = new GameObject(levels[i].name);
                child.transform.SetParent(transform, false);
                var renderer = bark[i] = Attach(child, levels[i]);
                lods[i] = new LOD(i == 0 ? .42f : i == 1 ? .17f : .012f, new[] { renderer });
            }
            var group = gameObject.AddComponent<LODGroup>();
            group.SetLODs(lods);
            group.RecalculateBounds();
            var trunk = gameObject.AddComponent<CapsuleCollider>();
            trunk.height = (IsRowan ? RowanTree.Height : LindenTree.Height) * .41f;
            trunk.center = Vector3.up * (trunk.height*.5f);
            trunk.radius = IsRowan ? .14f : LindenTree.Diameter*.5f;
            return true;
        }

        internal static void Release(Mesh[] meshes)
        {
            if (meshes == null) return;
            foreach (var mesh in meshes)
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
        }

        protected static T CreatePreview<T>(string label) where T : DeciduousTree
        {
            var tree = new GameObject(label).AddComponent<T>();
            tree.preview = new Mesh { name = label };
            tree.bark = new[] { tree.Attach(tree.gameObject, tree.preview) };
            return tree;
        }

        Renderer Attach(GameObject obj, Mesh mesh)
        {
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>(IsRowan ? "RowanBark" : "LindenBark");
            return renderer;
        }

        protected void OnDestroy()
        {
            Release(levels);
            if (!preview) return;
            if (Application.isPlaying) Destroy(preview);
            else DestroyImmediate(preview);
        }

        // Shared tapered tubes. One strip per limb, with a single vertex at the tip.
        protected abstract class BranchMesh
        {
            protected readonly System.Random random;
            protected readonly int lod;
            protected readonly List<Vector3> vertices = new(), normals = new();
            protected readonly List<Vector2> uv = new();
            protected readonly List<int> indices = new();
            protected BranchMesh(int seed, int level)
            {
                random = new System.Random(seed);
                lod = level;
            }

            protected float Range(float a, float b) => Lerp(a, b, (float)random.NextDouble());
            protected static Vector3 Radial(float a) => new(Cos(a), 0, Sin(a));

            protected void Tube(Vector3[] path, float radius, int sides, int step, bool stem = false)
            {
                int last = path.Length-1;
                var axis = Vector3.Cross((path[1]-path[0]).normalized, Vector3.forward);
                if (axis.sqrMagnitude < .001f) axis = Vector3.right;
                float distance = 0;
                for (int i = 0; ; i = Min(last,i+step))
                {
                    float t = i / (float)last;
                    var tangent = (path[Min(last,i+1)] - path[Max(0,i-1)]).normalized;
                    axis = Vector3.ProjectOnPlane(axis,tangent).normalized;
                    var other = Vector3.Cross(tangent,axis);
                    if (i > 0) distance += Vector3.Distance(path[i],path[i-step]);
                    float r = radius * (stem ? 1 - .8f*Pow(t,4) + .43f*Exp(-18*t) : Lerp(1,.08f,t));
                    int row = vertices.Count;
                    if (i == last && !stem)
                    {
                        vertices.Add(path[i]);
                        normals.Add(tangent);
                        uv.Add(new Vector2(.5f, distance*.5f));
                        for (int j = 0; j < sides; j++)
                        {
                            int p = row-sides-1+j;
                            indices.Add(p); indices.Add(p+1); indices.Add(row);
                        }
                        break;
                    }
                    for (int j = 0; j <= sides; j++)
                    {
                        float u = j/(float)sides, a = u*2*PI;
                        var normal = axis*Cos(a) + other*Sin(a);
                        float ridge = stem ? .045f*Sin(7*a+2*t) + .025f*Cos(3*a-t) : 0;
                        vertices.Add(path[i] + normal*(r*(1+ridge)));
                        normals.Add(normal);
                        uv.Add(new Vector2(u*Max(1,Round(radius*PI)), distance*.5f));
                        if (i == 0 || j == sides) continue;
                        int b = row+j, p = b-sides-1;
                        indices.Add(p); indices.Add(p+1); indices.Add(b);
                        indices.Add(b); indices.Add(p+1); indices.Add(b+1);
                    }
                    if (i == last) break;
                }
            }

            internal void Write(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(indices,0);
                mesh.RecalculateTangents();
            }
        }
    }
}
