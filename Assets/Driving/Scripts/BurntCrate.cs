using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // One static mesh. Dimensions and layout are in millimetres, relative to the intact crate's foot.
    internal sealed class BurntCrate : MonoBehaviour
    {
        internal const string Label = "Обуглившийся ящик";
        static Mesh mesh;
        static Material charcoal;
        static int users;

        internal static GameObject Create()
        {
            var root = new GameObject(Label);
            root.AddComponent<BurntCrate>();
            users++;
            if (!mesh) mesh = new Remains().Build();
            if (!charcoal) charcoal = new Material(Resources.Load<Shader>("MarketCrate/Charcoal"))
            {
                mainTexture = Resources.Load<Texture2D>("MarketCrate/WeatheredPine")
            };
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>().sharedMaterial = charcoal;
            return root;
        }

        internal static GameObject LeaveAt(CrateImpact box, DeformableSnow snow)
        {
            var root = Create();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, box.gameObject.scene);
            var bounds = box.Shape.bounds;
            Vector3 point = new(bounds.center.x, bounds.min.y, bounds.center.z);
            Vector3 normal = Vector3.up;
            // Released stacks can still be in the air. Project through other crates to the supporting surface.
            if (Physics.Raycast(bounds.center, Vector3.down, out var hit, 30f,
                Physics.DefaultRaycastLayers & ~CrateImpact.CrateMask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
            }
            if (snow && snow.isActiveAndEnabled && snow.WithinSnowBounds(point.x, point.z))
            {
                // Short fragments can disappear into a bank when only the centre is sampled.
                float height = point.y;
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    var sample = point + new Vector3(x * .27f, 0, z * .27f);
                    float top = snow.IsStreetGround ? snow.StreetStainHeight(sample) :
                        snow.SnowSurfaceY(new Vector2(sample.x, sample.z));
                    height = Mathf.Max(height, top);
                }
                if (height > point.y + .01f) normal = Vector3.up;
                point.y = height;
            }
            // Break up coincident boards when several layers of a stack burn through.
            float variation = Mathf.Repeat(box.GetInstanceID() * .618034f, 1f);
            var facing = Vector3.ProjectOnPlane(box.transform.forward, normal);
            if (facing.sqrMagnitude < .001f) facing = Vector3.Cross(box.transform.right, normal);
            var rotation = Quaternion.AngleAxis(variation * 34 - 17, normal) * Quaternion.LookRotation(facing, normal);
            root.transform.SetPositionAndRotation(point + normal * (.002f + variation * .006f), rotation);
            return root;
        }

        void OnDestroy()
        {
            if (--users > 0) return;
            if (mesh) Destroy(mesh);
            if (charcoal) Destroy(charcoal);
            mesh = null;
            charcoal = null;
        }

        sealed class Remains
        {
            readonly System.Random random = new(5721);
            readonly List<Vector3> vertices = new();
            readonly List<Vector2> uv = new();
            readonly List<Color> tones = new();
            readonly List<int> triangles = new();
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

            internal Mesh Build()
            {
                // Three surviving strips of floor, with a large bite out of one end.
                Board(-15, 8, 151, 565, 65, 15, 0, 0, 0, 9, 22);
                Board(-53, 8, 67, 486, 66, 15, 1, 0, 0, 6, 74);
                Board(38, 8, -108, 504, 71, 15, -3, 0, 0, 62, 16);
                // The rear corner still holds a single scorched rail and a short splinter.
                Board(-260, 61, 154, 122, 34, 30, 0, -85, 0, 2, 27);
                Board(252, 34, 148, 68, 32, 32, 0, 83, 0, 19, 2);
                Board(-25, 45, 181, 551, 54, 13, -2, -3, 86, 7, 45);
                Board(-208, 81, 182, 183, 41, 12, 4, -5, 68, 12, 64);
                Board(-284, 32, 44, 271, 51, 14, -87, 7, -48, 47, 8);
                // Fallen side and end rails. Keep gaps through to the ground.
                Board(9, 18, -194, 548, 58, 13, 6, 1, -24, 11, 64);
                Board(254, 24, 0, 342, 49, 13, 79, -4, 17, 26, 13);
                Board(-63, 26, -42, 405, 53, 15, -24, 1, 5, 53, 36);
                Board(101, 42, -7, 351, 47, 15, 38, 4, -11, 21, 64);
                Board(-47, 57, 22, 456, 43, 13, 15, -6, 9, 52, 33);
                Board(146, 10, -246, 165, 26, 16, -12, 1, 7, 37, 10);
                Board(315, 10, 59, 141, 27, 16, 103, 1, 5, 27, 18);
                Board(-175, 29, 89, 134, 24, 21, 21, -2, 8, 24, 31, 5);
                Board(98, 26, -115, 93, 26, 19, -13, -2, 6, 15, 27, 5);
                for (int i = 0; i < 55; i++)
                {
                    float x = Range(-341, 341), z = Range(-263, 211);
                    float h = Range(4, 13);
                    Board(x, h/2, z, Range(15, 57), Range(7, 22), h, Range(0, 180), 0, 0, 7, 8, 2);
                }
                var result = new Mesh { name = Label };
                result.SetVertices(vertices);
                result.SetUVs(0, uv);
                result.SetColors(tones);
                result.SetTriangles(triangles, 0);
                result.RecalculateNormals();
                result.RecalculateTangents();
                return result;
            }

            // Parallel strips terminate at different lengths to form a splintered, closed end.
            void Board(float x, float y, float z, float length, float width, float thickness,
                float yaw, float tilt, float roll, float left, float right, int strips = 9)
            {
                var centre = new Vector3(x,y,z);
                var rotation = Quaternion.Euler(roll, yaw, tilt);
                float shade = Range(.38f, 1), offset = Range(0, 1);
                var profile = new Vector3[(strips+1)*4];
                var grain = new Vector2[profile.Length];
                for (int i = 0; i <= strips; i++)
                {
                    float w = width * ((float)i / strips - .5f);
                    float a = -length/2 + Range(0, left), b = length/2 - Range(0, right);
                    float h = thickness * Range(.38f, .52f);
                    for (int j = 0; j < 4; j++)
                    {
                        float u = j == 0 || j == 3 ? a : b;
                        float v = j < 2 ? h : -h;
                        var position = centre + rotation * new Vector3(u,v,w);
                        position.y = Mathf.Max(0, position.y);
                        profile[i*4+j] = position * .001f;
                        grain[i*4+j] = new Vector2(.5f + u * .0016f, offset + (w + v*.6f) * .002f);
                    }
                }
                // Duplicate edges for hard normals on the thin sides and broken tips.
                void Face(int a, int b, int c, int d)
                {
                    int at = vertices.Count;
                    void Copy(int index)
                    {
                        vertices.Add(profile[index]);
                        uv.Add(grain[index]);
                        tones.Add(new Color(shade, 0, 0));
                    }
                    Copy(a); Copy(b); Copy(c); Copy(d);
                    triangles.Add(at); triangles.Add(at+1); triangles.Add(at+2);
                    triangles.Add(at); triangles.Add(at+2); triangles.Add(at+3);
                }
                for (int i = 0; i < strips; i++)
                {
                    int k = i*4;
                    for (int j = 0; j < 4; j++)
                    {
                        int a = k+j, b = k+(j+1)%4;
                        Face(a, a+4, b+4, b);
                    }
                }
                Face(0, 1, 2, 3);
                int end = strips*4;
                Face(end+3, end+2, end+1, end);
            }
        }
    }
}
