using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    public static class CourtyardTyreBuilder
    {
        const string Folder = "Assets/Driving/Models/CourtyardTyres/";
        const int Steps = 36;

        // Axial offset and radius in mm, from Tools/VAZ2107/build_new.py and
        // Tools/Ikarus/complete.py. Only the rubber, from bead to bead.
        static readonly Vector2[] Car = {
            new(-92,184),new(-98,253),new(-72,292),new(-38,302),
            new(38,302),new(72,292),new(98,253),new(92,184)
        };
        static readonly Vector2[] Bus = {
            new(-102,278),new(-134,324),new(-142,395),new(-132,454),new(-115,490),
            new(-98,505),new(-82,510),new(-57,510),new(-54,500),new(-48,500),new(-45,510),
            new(-6,510),new(-3,500),new(3,500),new(6,510),
            new(45,510),new(48,500),new(54,500),new(57,510),new(82,510),new(98,505),
            new(115,490),new(132,454),new(142,400),new(141,354),new(144,349),
            new(141,344),new(137,323),new(120,293),new(106,278)
        };

        [MenuItem("Driving/Courtyard/Rebuild courtyard tyres")]
        public static void Build()
        {
            if (!Directory.Exists(Folder)) AssetDatabase.CreateFolder("Assets/Driving/Models","CourtyardTyres");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder+"Rubber.mat");
            if (!mat)
            {
                mat = new Material(Shader.Find("Driving/Courtyard tyre"));
                AssetDatabase.CreateAsset(mat, Folder+"Rubber.mat");
            }
            mat.SetTexture("_Tread", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Driving/Materials/Vehicles/Winter tread.png"));
            Save("VAZ Half Tyre", Car, 302, mat);
            Save("Ikarus Half Tyre", Bus, 510, mat);
            Save("VAZ Full Tyre", Car, 302, mat, full: true);
            Save("Ikarus Full Tyre", Bus, 510, mat, full: true);
            AssetDatabase.SaveAssets();
        }

        static void Save(string name, Vector2[] profile, float radius, Material mat, bool full = false)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder+name+".asset");
            if (!mesh)
            {
                mesh = new Mesh { name = name };
                AssetDatabase.CreateAsset(mesh, Folder+name+".asset");
            }
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var indices = new List<int>();
            int count = profile.Length;
            int stride = count*2;
            void Quad(int a, int b, int c, int d)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(a); indices.Add(c); indices.Add(d);
            }

            // Sweep a hollow casing. Duplicate bead and cut vertices for sharp edges.
            void Section(int step, bool edge, bool beadsOnly = false)
            {
                float angle = Mathf.PI*(step/(float)Steps-.5f);
                var radial = new Vector3(0,step==0 || step==Steps ? 0 : Mathf.Cos(angle),Mathf.Sin(angle));
                for (int j=0; j<count; j++)
                {
                    if (beadsOnly && j!=0 && j!=count-1) continue;
                    var point = profile[j];
                    float tread = Mathf.InverseLerp(.86f,.97f,point.y/radius);
                    vertices.Add((Vector3.right*point.x+radial*point.y)*.001f);
                    colors.Add(new Color(edge ? 0 : tread,1,0));
                    float inner = Mathf.Lerp(profile[0].y,Mathf.Min(point.y,radius*.98f),.88f);
                    vertices.Add((Vector3.right*(point.x*Mathf.Lerp(.85f,1,tread))+radial*inner)*.001f);
                    colors.Add(new Color(0,edge ? 1 : .12f,0));
                }
            }
            // The final span of a full tyre shares the first section and its normals.
            int spans = full ? 2*Steps : Steps;
            int sections = full ? spans : spans+1;
            for (int s=0; s<sections; s++) Section(s,false);
            for (int s=0; s<spans; s++)
            for (int j=0; j<count-1; j++)
            {
                int i = s*stride+2*j;
                int next = ((s+1)%sections)*stride+2*j;
                Quad(i,next,next+2,i+2);
                Quad(i+1,i+3,next+3,next+1);
            }
            int start = vertices.Count;
            for (int s=0; s<sections; s++) Section(s,true,true);
            for (int s=0; s<spans; s++)
            {
                int i = start+s*4;
                int next = start+((s+1)%sections)*4;
                Quad(i,i+1,next+1,next);
                Quad(i+2,next+2,next+3,i+3);
            }
            if (!full)
            {
                Cap(0);
                Cap(Steps);
            }
            void Cap(int end)
            {
                int offset = vertices.Count;
                Section(end,true);
                for (int j=0; j<count-1; j++)
                {
                    int i = offset+j*2;
                    if (end==0) Quad(i,i+2,i+3,i+1);
                    else Quad(i,i+1,i+3,i+2);
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            EditorUtility.SetDirty(mesh);
            var obj = new GameObject(name);
            try
            {
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                obj.AddComponent<MeshRenderer>().sharedMaterial = mat;
                obj.AddComponent<MeshCollider>().sharedMesh = mesh;
                obj.AddComponent<CourtyardTyre>();
                PrefabUtility.SaveAsPrefabAsset(obj,Folder+name+".prefab");
            }
            finally { Object.DestroyImmediate(obj); }
        }
    }
}
