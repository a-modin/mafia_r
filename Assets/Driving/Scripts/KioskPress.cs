using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // One dynamic mesh for the whole rack, including the paper edges and spines.
    internal sealed class KioskPress : MonoBehaviour
    {
        readonly List<Vector3> vertices = new();
        readonly List<Vector2> uv = new();
        readonly List<int> triangles = new();
        Mesh mesh;
        Material paper;

        internal void Initialize()
        {
            mesh = new Mesh { name = "Газеты и журналы" };
            mesh.MarkDynamic();
            paper = new Material(Shader.Find("Standard"))
            {
                mainTexture = Resources.Load<Texture2D>("KioskPressCovers"),
                color = new Color(.65f, .65f, .65f)
            };
            paper.SetFloat("_Glossiness", .09f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = paper;
        }

        internal void Layout(float factor, float postWidth)
        {
            vertices.Clear();
            uv.Clear();
            triangles.Clear();
            int row = 0;
            // Each ledge has a different clearance. Keep the centre hatch free.
            void Bay(float centre, float width, float bottom, float height, bool side)
            {
                int sections = side && postWidth > 0 ? 2 : 1;
                float span = (width * factor - (sections - 1) * postWidth) / sections;
                int count = Mathf.FloorToInt(span / (height * .75f + .008f));
                float pitch = span / count;
                float left = centre * factor + width * factor * .5f;
                for (int section = 0; section < sections; section++)
                for (int i = 0; i < count; i++)
                {
                    int column = section * count + i;
                    int index = (row * 3 + column * (row % 2 == 0 ? 5 : 3) + row / 3) % 8;
                    if ((row + column / 3) % 3 != 0) index += 8;
                    float x = left - section * (span + postWidth) - (i + .5f) * pitch;
                    Issue(new Vector3(x, bottom, .973f), height, index);
                }
                row++;
            }
            void Side(float centre, float width)
            {
                Bay(centre, width, 1.071f, .224f, true);
                Bay(centre, width, 1.321f, .257f, true);
                Bay(centre, width, 1.612f, .222f, true);
                Bay(centre, width, 1.865f, .262f, true);
            }
            Side(.928f, .902f);
            Side(-.990f, .822f);
            Bay(-.04f, .822f, 1.484f, .208f, false);
            Bay(-.04f, .822f, 1.725f, .202f, false);
            Bay(-.04f, .822f, 1.962f, .204f, false);
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
        }

        void Issue(Vector3 origin, float height, int index)
        {
            var half = Vector3.right * (height * .375f);
            var up = new Vector3(0, height, -.045f);
            var back = new Vector3(0, 0, -.014f);
            Vector3 a = origin + half, b = a + up, c = origin - half + up, d = origin - half;
            Quad(a, b, c, d, index);
            Quad(d + back, c + back, b + back, a + back, index);
            Quad(b, a, a + back, b + back);
            Quad(c, b, b + back, c + back);
            Quad(d, c, c + back, d + back);
            Quad(a, d, d + back, a + back);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int index = -1)
        {
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            if (index < 0)
            {
                for (int i = 0; i < 4; i++) uv.Add(new Vector2(.005f, .997f));
            }
            else
            {
                float x = (index % 4) * .25f, y = (3 - index / 4) * .25f;
                uv.Add(new Vector2(x + .002f, y + .002f));
                uv.Add(new Vector2(x + .002f, y + .248f));
                uv.Add(new Vector2(x + .248f, y + .248f));
                uv.Add(new Vector2(x + .248f, y + .002f));
            }
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

        void OnDestroy()
        {
            if (Application.isPlaying) { Destroy(mesh); Destroy(paper); }
            else { DestroyImmediate(mesh); DestroyImmediate(paper); }
        }
    }
}
