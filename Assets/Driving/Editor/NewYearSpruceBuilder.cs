using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving.Editor
{
    // Bake once in the same 24 m coordinate space as the shared city spruce.
    internal sealed class NewYearSpruceBuilder
    {
        const string Folder = "Assets/Driving/Resources/";
        readonly List<Vector3> vertices = new(), halos = new(), offsets = new();
        readonly List<Color> colors = new(), lights = new();
        readonly List<int> faces = new(), quads = new();
        static readonly Color Gold = new(1,.52f,.055f,0), Red = new(.9f,.012f,.02f,0),
            Silver = new(.72f,.84f,1,0), Wire = new(.02f,.034f,.023f,0);
        static readonly Color[] Palette = { Gold, Red, new(.02f,.15f,1), Gold, new(.015f,.9f,.16f), Red };

        [MenuItem("Driving/Rebuild New Year spruce decorations")]
        internal static void Bake()
        {
            var tree = SpruceTrunk.Create(24,.84f,1);
            var root = new GameObject("SpruceDecorations");
            try
            {
                var builder = new NewYearSpruceBuilder();
                builder.Build(tree.BranchCenters, root);
                builder.Save(root, "SpruceGlass", builder.vertices, builder.colors, builder.faces, false);
                builder.Save(root, "SpruceGlow", builder.halos, builder.lights, builder.quads, true);
                PrefabUtility.SaveAsPrefabAsset(root, Folder + "SpruceDecorations.prefab");
                AssetDatabase.SaveAssets();
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(tree.gameObject);
            }
        }

        void Save(GameObject root, string id, List<Vector3> points, List<Color> tint, List<int> triangles, bool glow)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + id + ".asset");
            if (!mesh) AssetDatabase.CreateAsset(mesh = new Mesh(), Folder + id + ".asset");
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(tint);
            mesh.SetTriangles(triangles,0);
            if (glow) mesh.SetUVs(0, offsets);
            else mesh.RecalculateNormals();
            EditorUtility.SetDirty(mesh);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder + id + ".mat");
            if (!mat) AssetDatabase.CreateAsset(mat = new Material(Resources.Load<Shader>(id)), Folder + id + ".mat");
            var child = new GameObject(id);
            child.transform.SetParent(root.transform,false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Build(System.ReadOnlySpan<Vector3> centers, GameObject root)
        {
            var rows = new List<Vector3>[7];
            for (int i=0; i<rows.Length; i++) rows[i] = new();
            int toy = 0;
            for (int i=SpruceBranches.Segments; i<centers.Length; i+=SpruceBranches.Segments+1)
            {
                var tip = centers[i];
                int row = Clamp(RoundToInt((tip.y-3.6f)/3),0,6);
                rows[row].Add(tip);
                if (tip.y>22 || i/(SpruceBranches.Segments+1)%2!=0) continue;
                float size = Lerp(.36f,.21f,tip.y/24);
                var cap = tip - Vector3.up * (size * (1.1f + .25f*(toy%3)));
                Tube(tip,cap,.019f,Gold);
                Tube(cap,cap-Vector3.up*.12f,.09f,Gold);
                bool ice = toy%4==3;
                float drop = ice ? size*1.65f : size;
                Ball(cap-Vector3.up*(drop+.08f),ice ? size*.46f : size,drop,
                    ice ? Silver : toy%2==0 ? Red : Gold,9,ice ? 2 : 6);
                toy++;
            }
            int bulb = 0;
            foreach (var row in rows)
            {
                // Keep the outside supports so the cord follows the crown without doubling back.
                float reach = 0;
                foreach (var tip in row) reach = Max(reach, new Vector2(tip.x,tip.z).magnitude);
                row.RemoveAll(tip => new Vector2(tip.x,tip.z).magnitude < reach*.69f);
                row.Sort((a,b)=>Atan2(a.z,a.x).CompareTo(Atan2(b.z,b.x)));
                for (int i=0;i<row.Count;i++)
                {
                    var a = row[i];
                    var b = row[(i+1)%row.Count];
                    int count = Max(1,RoundToInt(Vector3.Distance(a,b)/.84f));
                    var last = a;
                    for (int j=1;j<=count*2;j++)
                    {
                        float t = j/(2f*count);
                        var p = Vector3.Lerp(a,b,t) - Vector3.up*(Min(.65f,.14f*count)*4*t*(1-t));
                        Tube(last,p,.027f,Wire);
                        last = p;
                        if (j%2==0) continue;
                        var color = Palette[bulb++%Palette.Length];
                        color.a = 1;
                        Ball(p,.115f,.135f,color,5,3);
                        Halo(p,color,.86f);
                    }
                }
            }
            var top = SpruceTrunk.Axis(24,.84f,1,1);
            Star(top, .5f);
            for (int i=0;i<3;i++)
            {
                var lamp = new GameObject("Отсвет гирлянды").AddComponent<Light>();
                lamp.transform.SetParent(root.transform,false);
                lamp.transform.localPosition = Quaternion.Euler(0,120*i,0)*new Vector3(0,3.8f,-5);
                lamp.color = i==0 ? new Color(1,.42f,.09f) : i==1 ? new Color(.22f,.38f,1) : new Color(1,.09f,.04f);
                lamp.intensity = 2.4f;
                lamp.range = 7.68f;
                lamp.shadows = LightShadows.None;
            }
        }

        void Star(Vector3 top, float scale)
        {
            Tube(top, top + Vector3.up * scale, .075f * scale, Gold);
            var p = top + Vector3.up * (1.02f * scale);
            var center = new Color(1f, .045f, .008f, .85f);
            var rim = new Color(.9f, .006f, .01f, .29f);
            Halo(p, new Color(1f, .018f, .004f), 2.45f * scale);
            Vector3 Point(int i)
            {
                float a = i*PI/5;
                return p + new Vector3(Sin(a),Cos(a),0)*(i%2==0 ? 1.15f : .52f)*scale;
            }
            for (int side=-1;side<=1;side+=2)
            for (int i=0;i<10;i++)
            {
                int n = vertices.Count;
                vertices.Add(p + Vector3.forward*(side*.36f*scale));
                vertices.Add(Point(i));
                vertices.Add(Point(i-side));
                colors.Add(center);
                colors.Add(rim);
                colors.Add(rim);
                faces.AddRange(new[]{n,n+1,n+2});
            }
        }

        void Halo(Vector3 p, Color c, float radius)
        {
            int n = halos.Count;
            for (int j=0;j<4;j++)
            {
                halos.Add(p);
                lights.Add(c);
                offsets.Add(new Vector3(j%2*2-1,j/2*2-1,radius));
            }
            quads.AddRange(new[]{n,n+1,n+2,n+2,n+1,n+3});
        }

        void Tube(Vector3 a, Vector3 b, float radius, Color c)
        {
            var rotation = Quaternion.FromToRotation(Vector3.up,b-a);
            Ring(a,rotation,radius,c,3,false);
            Ring(b,rotation,radius,c,3,true);
        }

        void Ball(Vector3 p, float radius, float height, Color c, int sides, int rows)
        {
            for (int j=0;j<=rows;j++)
            {
                float angle = PI*(j/(float)rows-.5f);
                Ring(p+Vector3.up*(Sin(angle)*height),Quaternion.identity,Cos(angle)*radius,c,sides,j>0);
            }
        }

        void Ring(Vector3 center, Quaternion rotation, float radius, Color c, int sides, bool connect)
        {
            int start = vertices.Count;
            for (int i=0;i<sides;i++)
            {
                float a = 2*PI*i/sides;
                vertices.Add(center+rotation*new Vector3(Cos(a)*radius,0,Sin(a)*radius));
                colors.Add(c);
                if (!connect) continue;
                int u=start+i, v=start+(i+1)%sides;
                if (radius > .00001f)
                    faces.AddRange(new[]{u-sides,u,v});
                if ((vertices[u-sides]-vertices[v-sides]).sqrMagnitude > 1e-8f)
                    faces.AddRange(new[]{v,v-sides,u-sides});
            }
        }
    }
}
