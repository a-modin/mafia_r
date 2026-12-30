using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Both blades sweep in parallel on the two halves of the Ikarus windshield.
    // The mask and the moving rubber share one set of dimensions in tractor space.
    internal sealed class IkarusWipers
    {
        const float PivotX = .546f, PivotY = .575f, Inner = .135f, Outer = .98f;
        const float Angle = 27.5f * Mathf.Deg2Rad;
        const float MapWidth = 1.10f;
        readonly Mesh mesh = new() { name = "Ikarus • windshield wipers" };
        readonly List<Vector3> vertices = new();
        readonly List<int> triangles = new();
        readonly List<Color32> colors = new();
        static readonly Color32 Rubber = new(7, 8, 10, 52), Arm = new(18, 21, 24, 126), Pin = new(65, 69, 73, 164);
        bool built;

        public IkarusWipers(Transform tractor)
        {
            var root = tractor.Find("Wipers");
            if (!root)
            {
                root = new GameObject("Wipers", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                root.SetParent(tractor, false);
                root.gameObject.layer = tractor.gameObject.layer;
            }
            mesh.MarkDynamic();
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            var trim = tractor.Find("Body").GetComponent<MeshRenderer>().sharedMaterials;
            root.GetComponent<MeshRenderer>().sharedMaterial = trim[1];
            Pose(0);
        }

        public static void Projection(Matrix4x4 toBus, bool left, out Vector4 u, out Vector4 v)
        {
            u = toBus.GetRow(0) / MapWidth;
            v = toBus.GetRow(1);
            u.w += .5f + (left ? PivotX : -PivotX) / MapWidth;
            v.w -= PivotY;
        }

        public static Texture2D ContactMap()
        {
            const int size = 384;
            var map = new Texture2D(size, size, TextureFormat.R8, false, true)
            {
                name = "Ikarus • blade contact", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave
            };
            // The shape of the swept area is fixed. Only the time of the
            // latest blade contact changes while the bus is in use.
            string path = CityBake.PathFor("ikarusWipers1", $"{size}|{Inner:R}|{Outer:R}|{Angle:R}|{MapWidth:R}");
            if (!CityBake.Read(path, reader =>
            {
                var bytes = reader.ReadBytes(size * size);
                if (bytes.Length != size * size) throw new System.IO.InvalidDataException();
                map.SetPixelData(bytes, 0);
            }))
            {
                BuildContactMap(map, size);
                CityBake.Write(path, writer => writer.Write(map.GetPixelData<byte>(0).ToArray()));
            }
            map.Apply(false, false);
            return map;
        }

        static void BuildContactMap(Texture2D map, int size)
        {
            var data = map.GetPixelData<byte>(0);
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = ((i + .5f) / size - .5f) * MapWidth;
                float y = (j + .5f) / size;
                float a = Mathf.Atan2(x, y), r2 = x*x + y*y;
                data[j*size+i] = r2 < Inner*Inner || r2 > Outer*Outer || Mathf.Abs(a) > Angle
                    ? (byte)255 : (byte)Mathf.RoundToInt(253 * Mathf.InverseLerp(-Angle, Angle, a));
            }
        }

        public void Pose(float pose)
        {
            vertices.Clear();
            float angle = Mathf.Lerp(-Angle, Angle, pose);
            float dx = Mathf.Sin(angle), dy = Mathf.Cos(angle);
            for (int side = -1; side <= 1; side += 2)
            {
                // Outer face in Tools/Ikarus/glazing.py, including the rake and bow.
                Vector3 At(float radius, float lift)
                {
                    float x = side*PivotX + radius*dx;
                    float y = PivotY + radius*dy;
                    float z = 9.536f - (y-.615f)*(.186f/1.085f) - .029f*x*x/(.98f*.98f);
                    return new Vector3(x,y,z+lift);
                }
                Beam(At(-.031f,.033f), At(.031f,.033f), .062f, .046f, Rubber);
                Beam(At(-.014f,.060f), At(.014f,.060f), .028f, .012f, Pin);
                Beam(At(0,.049f), At(.15f,.063f), .031f, .021f, Arm);
                Beam(At(.14f,.063f), At(.56f,.049f), .018f, .014f, Arm);
                Beam(At(.525f,.043f), At(.59f,.043f), .032f, .032f, Arm);
                // The articulated stays press a flexible blade against the curved glass.
                for (int j = 0; j < 8; j++)
                {
                    float a = Mathf.Lerp(Inner, Outer, j/8f), b = Mathf.Lerp(Inner, Outer, (j+1)/8f);
                    Beam(At(a,.007f), At(b,.007f), .016f, .014f, Rubber);
                }
                for (int j = -1; j <= 1; j += 2)
                {
                    Beam(At(.557f,.039f), At(.557f+j*.225f,.022f), .018f, .014f, Arm);
                    Beam(At(.557f+j*.225f,.022f), At(.557f+j*.38f,.016f), .014f, .012f, Arm);
                    Beam(At(.557f+j*.225f,.022f), At(.557f+j*.09f,.016f), .014f, .012f, Arm);
                }
            }
            mesh.SetVertices(vertices);
            if (!built)
            {
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                built = true;
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void Beam(Vector3 a, Vector3 b, float width, float depth, Color32 color)
        {
            var w = Vector3.Cross(b-a, Vector3.forward).normalized * (.5f*width);
            var d = Vector3.forward * (.5f*depth);
            Face(a-w+d,a+w+d,b+w+d,b-w+d,color);
            Face(a+w-d,a-w-d,b-w-d,b+w-d,color);
            Face(a+w+d,a+w-d,b+w-d,b+w+d,color);
            Face(a-w-d,a-w+d,b-w+d,b-w-d,color);
            Face(a-w-d,a+w-d,a+w+d,a-w+d,color);
            Face(b-w+d,b+w+d,b+w-d,b-w-d,color);
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            int k = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            if (built) return;
            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
            triangles.Add(k); triangles.Add(k+1); triangles.Add(k+2);
            triangles.Add(k); triangles.Add(k+2); triangles.Add(k+3);
        }

        public void Release()
        {
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }
    }
}
