using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Dimensions in metres, relative to the garage pivot. The roof spans the standing seams.
    internal static class MetalGarageSnow
    {
        internal const float Pitch = .3633f;
        const float RoofZ = -.023f, HalfLength = 2.59f, Lip = .095f;

        static Material material;
        static int users;

        // A single tileable slope/height texture serves all roofs and LODs.
        // Mip filtering removes the small bumps as they become subpixel.
        internal static Material AcquireMaterial()
        {
            users++;
            if (material) return material;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
                { name = "Roof snow slopes", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            string path = CityBake.PathFor("roofTexture1", size.ToString());
            if (!CityBake.Read(path, reader =>
            {
                var bytes = reader.ReadBytes(size * size * 4);
                if (bytes.Length != size * size * 4) throw new System.IO.InvalidDataException();
                texture.SetPixelData(bytes, 0);
            }))
            {
                texture.SetPixels32(GenerateTexture(size));
                CityBake.Write(path, writer => writer.Write(texture.GetPixelData<byte>(0).ToArray()));
            }
            texture.Apply(true, true);
            material = new Material(Resources.Load<Shader>("GarageSnow")) { mainTexture = texture };
            return material;
        }

        static Color32[] GenerateTexture(int size)
        {
            var heights = new float[size,size];
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = z / (float)size;
                float Row(float t) => Mathf.Lerp(Mathf.PerlinNoise(9 + u*8, t), Mathf.PerlinNoise(1 + u*8, t), u);
                heights[x,z] = Mathf.Lerp(Row(9 + v*8), Row(1 + v*8), v);
            }
            var texels = new Color32[size*size];
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float dx = heights[(x+1)%size,z] - heights[(x+size-1)%size,z];
                float dz = heights[x,(z+1)%size] - heights[x,(z+size-1)%size];
                texels[z*size+x] = new Color(.5f-dx, .5f-dz, heights[x,z], 1);
            }
            return texels;
        }

        internal static void ReleaseMaterial()
        {
            if (--users != 0 || !material) return;
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(material.mainTexture);
                UnityEngine.Object.Destroy(material);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(material.mainTexture);
                UnityEngine.Object.DestroyImmediate(material);
            }
            material = null;
        }

        // A parabola tangent to both slopes. A thinner layer hugs the metal more closely.
        internal static float RidgeSettle(Vector3 point, float depth)
        {
            float width = 3.8f * depth;
            float inset = width - Mathf.Abs(point.x);
            if (inset <= 0 || point.y < 2.4f) return 0;
            float end = Mathf.Clamp01((Mathf.Abs(point.z - RoofZ) - HalfLength + Lip) / Lip);
            float roll = Mathf.Sqrt(1 - end*end);
            return .5f * Pitch * inset * inset / width * roll;
        }

        // Reuse the exact drift samples from the full mesh, including the ridge,
        // lip and underside. The maps are rebuilt only when the garage changes.
        internal sealed class Level
        {
            readonly int width, length;
            readonly List<int> samples = new(), indices = new();
            readonly List<Vector3> points = new();
            internal readonly Mesh mesh;
            internal readonly MeshRenderer renderer;

            internal Level(MeshRenderer full, int width, int length)
            {
                this.width = width;
                this.length = length;
                mesh = new Mesh { name = $"Garage snow {width}x{length}" };
                var child = new GameObject(mesh.name) { layer = full.gameObject.layer };
                child.transform.SetParent(full.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = full.sharedMaterial;
            }

            internal void Clear()
            {
                samples.Clear();
                indices.Clear();
            }

            internal void Patch(int[,] grid, bool roof)
            {
                int nx = grid.GetLength(0)-1, nz = grid.GetLength(1)-1;
                // A tiny cap still has a raised centre, but needs no vertical skirt.
                if (!roof)
                {
                    int c = samples.Count;
                    samples.Add(grid[nx/2,nz/2]);
                    samples.Add(grid[0,nz/2]);
                    samples.Add(grid[nx/2,nz]);
                    samples.Add(grid[nx,nz/2]);
                    samples.Add(grid[nx/2,0]);
                    for (int i = 0; i < 4; i++)
                    {
                        indices.Add(c);
                        indices.Add(c+1+i);
                        indices.Add(c+1+(i+1)%4);
                    }
                    return;
                }
                int w = width, h = length;
                int start = samples.Count;
                for (int z = 0; z <= h; z++)
                for (int x = 0; x <= w; x++)
                {
                    int i = samples.Count;
                    // Preserve the inner lip rather than stretching the rolled
                    // edge across an entire slope at the coarsest level.
                    int ix = x*nx/w, iz = z*nz/h;
                    if (w == 4 && (x == 1 || x == 3)) ix = x == 1 ? 2 : nx-2;
                    if (h == 4 && (z == 1 || z == 3)) iz = z == 1 ? 3 : nz-3;
                    samples.Add(grid[ix, iz]);
                    if (x == 0 || z == 0) continue;
                    Quad(i-w-2, i-1, i, i-w-1);
                }
                // Encode bottom samples as complements until the total vertex count is known.
                int last = start + h*(w+1);
                for (int x = 0; x < w; x++)
                {
                    Side(start+x+1, start+x);
                    Side(last+x, last+x+1);
                }
                for (int z = 0; z < h; z++)
                {
                    int i = start + z*(w+1);
                    Side(i, i+w+1);
                    Side(i+2*w+1, i+w);
                }
            }

            void Side(int a, int b)
            {
                int bottom = samples.Count;
                samples.Add(~samples[a]);
                samples.Add(~samples[b]);
                Quad(a, bottom, bottom+1, b);
            }

            void Quad(int a, int b, int c, int d)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(a); indices.Add(c); indices.Add(d);
            }

            internal void Update(List<Vector3> vertices)
            {
                points.Clear();
                foreach (int i in samples) points.Add(vertices[i < 0 ? vertices.Count/2 + ~i : i]);
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
            }
        }

        internal static void Build(Transform root, bool shell, bool hasLock, Func<Vector3, float, int> vertex, Action<int,int,int> triangle, Level[] levels, PhoneBooth booth = null)
        {
            // Sample a different part of the same stable field for neighbouring roofs.
            float u = 121.7f + root.position.x;
            float v = 137.4f + root.position.z;
            foreach (var level in levels) level.Clear();
            void Patch(Vector3 centre, float rx, float rz, int nx, int nz, float height, float radius, bool roof = false)
            {
                var grid = new int[nx+1,nz+1];
                for (int j = 0; j <= nz; j++)
                {
                    for (int i = 0; i <= nx; i++)
                    {
                        // Cluster samples around the eaves to roll the cap over the lip.
                        float x = rx * Mathf.Sin(Mathf.PI * (i / (float)nx - .5f));
                        float z = rz * Mathf.Sin(Mathf.PI * (j / (float)nz - .5f));
                        // An extra close pair of samples rounds the ridge at eye level.
                        if (roof && !shell && !booth && Mathf.Abs(i - nx/2) == 1) x = Mathf.Sign(x)*.062f;
                        float dx = Mathf.Max(0, Mathf.Abs(x) - rx + radius);
                        float dz = Mathf.Max(0, Mathf.Abs(z) - rz + radius);
                        float edge = Mathf.Max(dx,dz);
                        if (dx > 0 && dz > 0)
                        {
                            float scale = edge / Mathf.Sqrt(dx*dx + dz*dz);
                            x -= Mathf.Sign(x)*dx*(1-scale);
                            z -= Mathf.Sign(z)*dz*(1-scale);
                        }
                        float roll = Mathf.Sqrt(Mathf.Max(0, 1 - edge*edge/(radius*radius)));
                        float y = 0;
                        float thickness = height * (.08f + .92f*roll);
                        if (roof)
                        {
                            float drift = Mathf.PerlinNoise(u + x*.85f, v + z*.61f);
                            float depth = .68f + .85f*drift;
                            if (booth)
                            {
                                y = -.010f*(1-roll);
                                depth = .46f + .72f*drift + .35f*Mathf.PerlinNoise(u + x*4, v + z*4);
                            }
                            else if (shell)
                            {
                                float along = centre.z + z;
                                y = ShellGarage.RoofHeight(along) - .020f*(1-roll);
                                // The rounded nose sheds snow as its slope steepens.
                                thickness *= 1f - .8f*Mathf.SmoothStep(0, 1, (along-1.42f)/.51f);
                            }
                            else
                            {
                                y = -Pitch*Mathf.Abs(x) - .036f*(1-roll);
                                // Snow caught on either shoulder keeps the crest covered as it settles.
                                depth += .45f * Mathf.Exp(-x*x*3f);
                            }
                            thickness *= depth;
                        }
                        int top = vertex(root.TransformVector(centre + new Vector3(x,y,z)), thickness);
                        grid[i,j] = top;
                        if (i > 0 && j > 0)
                        {
                            triangle(grid[i-1,j-1],grid[i-1,j],top);
                            triangle(grid[i-1,j-1],top,grid[i,j-1]);
                        }
                    }
                }
                foreach (var level in levels) level.Patch(grid, roof);
            }

            if (booth)
            {
                // Both sheet-metal canopies have a lower folded edge.
                if (booth.HasDoor) Patch(new Vector3(0,2.421f,0),.48f,.48f,16,16,1,.065f,true);
                else Patch(new Vector3(0,2.3925f,.015f),.495f,.46f,16,16,1,.065f,true);
                return;
            }
            if (shell)
            {
                Patch(new Vector3(0,0,-.21f),1.254f,2.15f,12,56,1,.085f,true);
                return;
            }
            Patch(new Vector3(0,2.716f,RoofZ),1.713f,HalfLength,24,24,1,Lip,true);
            Patch(new Vector3(0,2.088f,2.517f),1.59f,.021f,8,4,.22f,.02f);
            // Barrel hinges stay on the jambs. Each pair sits at a different height.
            foreach (float y in new[] { .636f, 1.813f })
                Patch(new Vector3(1.233f,y,2.521f),.044f,.027f,4,4,.24f,.027f);
            foreach (float y in new[] { .681f, 1.849f })
                Patch(new Vector3(-1.145f,y,2.523f),.045f,.027f,4,4,.24f,.027f);
            if (hasLock)
            {
                Patch(new Vector3(-.354f,1.082f,2.567f),.074f,.031f,4,4,.23f,.025f);
                Patch(new Vector3(-.355f,1.209f,2.564f),.014f,.026f,4,4,.12f,.014f);
            }
        }
    }
}
