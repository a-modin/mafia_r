using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    // Exposed panel, ИЖ 31-77 sheet 14. Local +Z faces the viewer.
    public class PO2Builder
    {
        const string Folder = "Assets/Driving/Models/PO2/";
        public const string PrefabPath = Folder + "Resources/PO-2.prefab";
        readonly List<Vector3> vertices = new();
        readonly List<Vector2> uv = new();
        readonly List<int> triangles = new();

        static Vector3[] Rectangle(float halfWidth, float bottom, float top, float z, float cx = 0)
        {
            return new[] {new Vector3(cx-halfWidth,bottom,z), new Vector3(cx+halfWidth,bottom,z),
                          new Vector3(cx+halfWidth,top,z), new Vector3(cx-halfWidth,top,z)};
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool back = false)
        {
            int i = vertices.Count;
            var normal = Vector3.Cross(b-a,c-a).normalized;
            bool useConcrete = back || Mathf.Abs(normal.z) < .3f;
            foreach (var p in new[] {a,b,c,d})
            {
                vertices.Add(p);
                float x = -p.x, y = p.y;
                // Unfold the vertical returns onto a strip of concrete.
                if (Mathf.Abs(normal.x) > .95f) x = 1.14f + p.z;
                if (Mathf.Abs(normal.y) > .95f) y = .4f + p.z;
                uv.Add(new Vector2((x+1.28f)/5.12f + (useConcrete ? .5f : 0), (y+.03f)/2.56f));
            }
            triangles.AddRange(new[] {i,i+1,i+2,i,i+2,i+3});
        }

        void Ring(Vector3[] outer, Vector3[] inner)
        {
            for (int i=0; i<4; i++)
            {
                int j = (i+1)%4;
                Quad(outer[i],outer[j],inner[j],inner[i]);
            }
        }

        void Panel()
        {
            var rear = Rectangle(1.244f,.006f,2.244f,-.075f);
            Quad(rear[3],rear[2],rear[1],rear[0],true);
            var side = Rectangle(1.25f,0,2.25f,-.069f);
            var lip = Rectangle(1.25f,0,2.25f,.069f);
            var face = Rectangle(1.244f,.006f,2.244f,.075f);
            Ring(rear,side);
            Ring(side,lip);
            Ring(lip,face);
            // Continuous uprights and the three cross members.
            foreach (int i in new[]{-1,1})
            {
                var post = Rectangle(.047f,.006f,2.244f,.075f,i*1.197f);
                Quad(post[0],post[1],post[2],post[3]);
            }
            foreach (var span in new[]{(.006f,.078f),(.27f,.33f),(2.17f,2.244f)})
            {
                var beam = Rectangle(1.15f,span.Item1,span.Item2,.075f);
                Quad(beam[0],beam[1],beam[2],beam[3]);
            }
            foreach (var span in new[]{(.078f,.27f),(.33f,2.17f)})
            {
                var rim = Rectangle(1.15f,span.Item1,span.Item2,.075f);
                var bevel = Rectangle(1.144f,span.Item1+.006f,span.Item2-.006f,.07f);
                var baseRing = Rectangle(1.125f,span.Item1+.02f,span.Item2-.02f,-.015f);
                Ring(rim,bevel);
                Ring(bevel,baseRing);
                if (span.Item1 < .1f) Quad(baseRing[0],baseRing[1],baseRing[2],baseRing[3]);
            }
            for (int row=0; row<4; row++)
            for (int col=0; col<5; col++)
            {
                float x = (col-2)*.45f, y = .575f+row*.45f;
                var cell = Rectangle(.225f,y-.225f,y+.225f,-.015f,x);
                var shoulder = Rectangle(.079f,y-.079f,y+.079f,.024f,x);
                var flat = Rectangle(.072f,y-.072f,y+.072f,.025f,x);
                Ring(cell,shoulder);
                Ring(shoulder,flat);
                Quad(flat[0],flat[1],flat[2],flat[3]);
            }
        }

        static Texture2D Texture(string name, TextureImporterType type)
        {
            string path = Folder + name + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = type;
            importer.maxTextureSize = 2048;
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static GameObject BuildWire(Transform parent)
        {
            var points = new List<Vector3>();
            var indices = new List<int>();
            // Sweep a small polygon along each strand, sharing the rings at bends.
            void Strand(int steps, int sides, float radius, System.Func<float,Vector3> path, Vector3 axis)
            {
                for (int i=0; i<=steps; i++)
                {
                    float t = (float)i/steps;
                    var tangent = (path(t+.0001f)-path(t-.0001f)).normalized;
                    var u = Vector3.Cross(tangent,axis).normalized;
                    var v = Vector3.Cross(tangent,u);
                    int start = points.Count;
                    if (sides == 6 && i == steps)
                        for (int j=1; j<sides-1; j++) indices.AddRange(new[]{start,start+j,start+j+1});
                    for (int j=0; j<sides; j++)
                    {
                        float a = j*Mathf.PI*2/sides;
                        points.Add(path(t)+radius*(u*Mathf.Cos(a)+v*Mathf.Sin(a)));
                        if (i==0) continue;
                        int k = start+j, next = start+(j+1)%sides;
                        indices.AddRange(new[]{k-sides,next-sides,k,k,next-sides,next});
                    }
                }
            }

            void Rod(Vector3 a, Vector3 b, float radius, int sides = 4) =>
                Strand(1,sides,radius,t=>Vector3.LerpUnclamped(a,b,t),Vector3.forward);
            foreach (float x in new[]{-1.10f,1.10f})
                Rod(new Vector3(x,2.24f,0),new Vector3(x,2.62f,0),.014f,6);
            foreach (float y in new[]{2.325f,2.575f})
            {
                Rod(new Vector3(-1.25f,y,0),new Vector3(1.25f,y,0),.0035f);
                for (int i=0; i<16; i++)
                {
                    var c = new Vector3((i-7.5f)*2.5f/16,y,0);
                    var tip = new Vector3(.012f,.02f,.009f);
                    Rod(c-tip,c+tip,.0025f,3);
                    tip.x = -tip.x;
                    tip.z = -tip.z;
                    Rod(c-tip,c+tip,.0025f,3);
                }
            }
            Strand(144,4,.0038f,t=>{
                float a = t*16*Mathf.PI;
                return new Vector3(2.5f*t-1.25f,2.45f+.125f*Mathf.Cos(a),.16f*Mathf.Sin(a));
            },Vector3.right);

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"Wire.asset");
            if (!mesh) AssetDatabase.CreateAsset(mesh = new Mesh(),Folder+"Wire.asset");
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            EditorUtility.SetDirty(mesh);
            var steel = AssetDatabase.LoadAssetAtPath<Material>(Folder+"Wire.mat");
            if (!steel) AssetDatabase.CreateAsset(steel = new Material(Shader.Find("Standard")),Folder+"Wire.mat");
            steel.color = new Color(.22f,.19f,.16f);
            steel.SetFloat("_Metallic",.42f);
            steel.SetFloat("_Glossiness",.27f);
            steel.enableInstancing = true;
            EditorUtility.SetDirty(steel);
            AssetDatabase.SaveAssetIfDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(steel);
            var wire = new GameObject("Колючая проволока");
            wire.transform.SetParent(parent,false);
            wire.AddComponent<MeshFilter>().sharedMesh = mesh;
            wire.AddComponent<MeshRenderer>().sharedMaterial = steel;
            wire.SetActive(false);
            return wire;
        }

        [MenuItem("Driving/Build PO-2 fence")]
        public static void Build()
        {
            var builder = new PO2Builder();
            builder.Panel();
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"Panel.asset");
            if (!mesh) AssetDatabase.CreateAsset(mesh = new Mesh(),Folder+"Panel.asset");
            mesh.Clear();
            mesh.SetVertices(builder.vertices);
            mesh.SetUVs(0,builder.uv);
            mesh.SetTriangles(builder.triangles,0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            EditorUtility.SetDirty(mesh);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder+"Mint.mat");
            var shader = Shader.Find("Driving/PO2 Concrete");
            if (!mat) AssetDatabase.CreateAsset(mat = new Material(shader),Folder+"Mint.mat");
            else mat.shader = shader;
            mat.enableInstancing = true;
            mat.mainTexture = Texture("Mint", TextureImporterType.Default);
            mat.SetTexture("_BumpMap",Texture("ConcreteNormal",TextureImporterType.NormalMap));
            mat.DisableKeyword("_NORMALMAP");
            mat.SetFloat("_Glossiness",.09f);
            EditorUtility.SetDirty(mat);
            var panel = new GameObject("PO-2");
            try
            {
                panel.AddComponent<MeshFilter>().sharedMesh = mesh;
                panel.AddComponent<MeshRenderer>().sharedMaterial = mat;
                panel.AddComponent<BoxCollider>();
                panel.AddComponent<PO2Fence>().wire = BuildWire(panel.transform);
                PrefabUtility.SaveAsPrefabAsset(panel,PrefabPath);
                AssetDatabase.SaveAssetIfDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mat);
            }
            finally { Object.DestroyImmediate(panel); }
        }
    }
}
