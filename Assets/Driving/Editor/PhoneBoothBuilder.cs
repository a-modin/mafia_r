using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Editor
{
    public static class PhoneBoothBuilder
    {
        const string Folder = "Assets/Driving/Models/PhoneBooth/";
        const string Output = "Assets/Driving/Resources/PhoneBooth/";
        const string Model = Folder + "Booth.fbx";

        [MenuItem("Driving/Props/Rebuild phone booth")]
        public static void Build() => BuildVariant(false);

        [MenuItem("Driving/Props/Rebuild open phone booth")]
        public static void BuildOpen() => BuildVariant(true);

        static void BuildVariant(bool open)
        {
            Directory.CreateDirectory(Output);
            AssetDatabase.Refresh();
            string modelPath = open ? Folder+"OpenBooth.fbx" : Model;
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.isReadable = true;
            importer.importAnimation = false;
            importer.SaveAndReimport();
            var parts = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath).GetComponentsInChildren<MeshFilter>().AsEnumerable();
            if (open)
            {
                var phones = AssetDatabase.LoadAssetAtPath<GameObject>(Model).GetComponentsInChildren<MeshFilter>()
                    .Where(f => f.name.StartsWith("Phone"));
                parts = parts.Concat(phones);
            }
            var materials = Materials();
            var root = new GameObject(open ? PhoneBooth.OpenLabel : PhoneBooth.Label);
            try
            {
                var booth = root.AddComponent<PhoneBooth>();
                root.AddComponent<BulletSurface>().surface = BulletSurface.Kind.Metal;
                booth.enabled = !open;
                if (!open) booth.hinge = Child(root.transform, "Right hinge", new Vector3(-.408f,0,.496f));
                var levels = new List<Renderer>[] { new(), new(), new(), new() };
                foreach (var filter in parts)
                {
                    int level = filter.name[^1] - '0';
                    var parent = filter.name.StartsWith("Leaf") ? booth.hinge : root.transform;
                    var child = Child(parent, filter.name, -parent.localPosition);
                    child.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    var renderer = child.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = filter.GetComponent<Renderer>().sharedMaterials.Select(m => materials[m.name]).ToArray();
                    levels[level].Add(renderer);
                    // Share the simplified handset and body until the entire booth is culled.
                    if (filter.name == "Phone1")
                    {
                        levels[2].Add(renderer);
                        levels[3].Add(renderer);
                    }
                }

                Box(root.transform, new(.049f,1.57f,-.29f), new(.288f,.355f,.125f));
                var panes = new[] { PaneMesh(false), PaneMesh(true) };
                if (open) OpenFrame(root.transform, panes, materials["Clear"], levels);
                else ClosedFrame(root, booth.hinge, panes, materials, levels);

                var tiny = Child(root.transform, "Distant silhouette", Vector3.zero);
                tiny.gameObject.AddComponent<MeshFilter>().sharedMesh = Silhouette(open);
                var distant = tiny.gameObject.AddComponent<MeshRenderer>();
                distant.sharedMaterial = materials["Aluminium"];
                distant.shadowCastingMode = ShadowCastingMode.Off;
                levels[3].Add(distant);
                var lod = root.AddComponent<LODGroup>();
                float[] thresholds = { .58f, .28f, .065f, .004f };
                lod.SetLODs(levels.Select((set,i)=>new LOD(thresholds[i],set.ToArray())).ToArray());
                lod.localReferencePoint = Vector3.up * 1.21f;
                lod.size = 2.42f;
                PrefabUtility.SaveAsPrefabAsset(root, Output+(open ? "OpenBooth.prefab" : "Booth.prefab"));
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void OpenFrame(Transform root, Mesh[] panes, Material glass, List<Renderer>[] levels)
        {
            Box(root, new(0,.546f,-.302f), new(.218f,1.092f,.173f));
            Box(root, new(0,.022f,-.302f), new(.346f,.044f,.305f));
            Box(root, new(0,1.605f,-.38f), new(.904f,1.164f,.054f));
            Box(root, new(0,1.064f,-.365f), new(.934f,.077f,.085f));
            Box(root, new(0,2.266f,.015f), new(.96f,.218f,.90f));
            Box(root, new(-.238f,1.112f,-.266f), new(.332f,.036f,.213f));
            foreach (int side in new[]{-1,1})
            {
                float x = side*.451f;
                Box(root, new(x,1.602f,.345f), new(.055f,1.158f,.24f));
                Box(root, new(x,1.604f,-.361f), new(.057f,1.156f,.108f));
                Box(root, new(x,1.065f,.016f), new(.055f,.085f,.871f));
                Box(root, new(x,2.15f,-.036f), new(.058f,.05f,.62f));
                var pane = Child(root, side>0 ? "Glass_Left" : "Glass_Right", new(x,1.616f,-.042f));
                pane.localRotation = Quaternion.Euler(0,90*side,0);
                pane.localScale = new(.534f,1.024f,1);
                AddPane(pane,panes[side>0 ? 1 : 0],glass,levels);
            }
        }

        static void ClosedFrame(GameObject root, Transform hinge, Mesh[] panes,
            Dictionary<string,Material> materials, List<Renderer>[] levels)
        {
            Box(root.transform, new(0,.061f,0), new(.938f,.122f,.938f));
            Box(root.transform, new(0,2.28f,0), new(.95f,.278f,.95f));
            Box(root.transform, new(0,1.608f,-.393f), new(.18f,1.025f,.04f));
            Box(root.transform, new(-.23f,1.176f,-.306f), new(.286f,.022f,.2f));

            for (int side=0; side<4; side++)
            {
                bool front = side == 0;
                var parent = front ? hinge : root.transform;
                var rail = Child(parent, "Frame " + side, -parent.localPosition);
                rail.localRotation = Quaternion.Euler(0,90*side,0);
                Box(rail, new(0,.276f,.455f), new(.82f,.316f,.045f));
                Box(rail, new(0,1.091f,.455f), new(.82f,.144f,.045f));
                Box(rail, new(0,2.113f,.455f), new(.82f,.076f,.045f));
                foreach (int sign in new[]{-1,1})
                {
                    Box(rail, new(sign*.376f,1.13f,.455f), new(.066f,2.03f,.045f));
                    if (front || side==2) Box(root.transform,new(sign*.439f,1.13f,front ? .439f : -.439f),new(.061f,2.04f,.061f));
                }
                if (front) Box(rail, new(.318f,1.09f,.455f), new(.09f,.086f,.146f));
                foreach (bool upper in new[]{false,true})
                {
                    float lo = upper ? 1.163f : .434f;
                    float hi = upper ? 2.075f : 1.019f;
                    var pane = Child(rail, $"Glass_{side}_{(upper ? "Upper" : "Lower")}",new(0,(lo+hi)/2,.455f));
                    pane.localScale = new Vector3(.69f,hi-lo,1);
                    AddPane(pane,panes[upper ? 1 : 0],materials[front ? "Clear" : "Fluted"],levels);
                }
            }
        }

        static void AddPane(Transform pane, Mesh mesh, Material material, List<Renderer>[] levels)
        {
            pane.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var view = pane.gameObject.AddComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = ShadowCastingMode.Off;
            Box(pane, Vector3.zero, new(1,1,.006f));
            pane.gameObject.AddComponent<BulletSurface>().surface = BulletSurface.Kind.Glass;
            pane.gameObject.AddComponent<BoothPane>().enabled = false;
            // All levels use the same physical pane. No regeneration after damage.
            for (int i=0;i<3;i++) levels[i].Add(view);
        }

        static Transform Child(Transform parent, string name, Vector3 offset)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition = offset;
            return t;
        }

        static void Box(Transform owner, Vector3 center, Vector3 size)
        {
            var shape = owner.gameObject.AddComponent<BoxCollider>();
            shape.center = center;
            shape.size = size;
        }

        static Mesh MeshAsset(string name)
        {
            string path = Folder + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) AssetDatabase.CreateAsset(mesh = new Mesh {name=name},path);
            mesh.Clear();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Mesh PaneMesh(bool upper)
        {
            var mesh = MeshAsset(upper ? "Pane" : "LowerPane");
            mesh.vertices = new[] {new Vector3(-.5f,-.5f), new Vector3(.5f,-.5f), new Vector3(.5f,.5f), new Vector3(-.5f,.5f)};
            mesh.uv = new[] {Vector2.zero, Vector2.right, Vector2.one, Vector2.up};
            var shift = upper ? Vector2.zero : new Vector2(.31f,.62f);
            mesh.uv2 = new[] {shift,shift,shift,shift};
            mesh.triangles = new[] {0,1,2,0,2,3};
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        static Mesh Silhouette(bool open)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var boxes = new List<CombineInstance>();
            void Add(Vector3 position, Vector3 size) => boxes.Add(new CombineInstance {
                mesh = cube, transform = Matrix4x4.TRS(position,Quaternion.identity,size) });
            if (open)
            {
                Add(new(0,2.27f,.015f),new(.98f,.23f,.91f));
                Add(new(0,1.59f,-.38f),new(.92f,1.15f,.052f));
                Add(new(0,.52f,-.302f),new(.218f,1.04f,.173f));
                foreach (int side in new[]{-1,1})
                {
                    Add(new(.45f*side,1.59f,.346f),new(.055f,1.15f,.22f));
                    Add(new(.45f*side,1.064f,.015f),new(.055f,.08f,.876f));
                }
            }
            else
            {
                Add(new(0,2.28f,0),new(.95f,.26f,.95f));
                Add(new(0,.208f,0),new(.92f,.416f,.92f));
                foreach (int x in new[]{-1,1})
                    foreach (int z in new[]{-1,1})
                        Add(new(.41f*x,1.28f,.41f*z), new(.114f,1.74f,.114f));
            }
            var mesh = MeshAsset(open ? "OpenDistant" : "Distant");
            mesh.CombineMeshes(boxes.ToArray());
            return mesh;
        }

        static Dictionary<string,Material> Materials()
        {
            Texture2D Map(string name, bool linear=false, bool normal=false)
            {
                string path = Folder+name+".png";
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                imp.sRGBTexture = !linear && !normal;
                imp.anisoLevel = 4;
                imp.wrapMode = name is "Opal" or "BlueSign" or "Instructions" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                imp.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            var result = new Dictionary<string,Material>();
            Material Make(string name, string shader="Standard")
            {
                string path = Folder + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)) {name=name},path);
                result.Add(name,m);
                EditorUtility.SetDirty(m);
                return m;
            }
            Material Solid(string name, Color c, float metal, float smooth)
            {
                var m = Make(name);
                m.color=c;
                m.SetFloat("_Metallic",metal);
                m.SetFloat("_Glossiness",smooth);
                return m;
            }
            var aluminium = Solid("Aluminium", Color.white,.68f,.53f);
            aluminium.mainTexture = Map("Aluminium");
            aluminium.SetTexture("_MetallicGlossMap",Map("AlloyMask",true));
            aluminium.SetTexture("_BumpMap",Map("Brush",normal:true));
            aluminium.SetFloat("_BumpScale",.43f);
            aluminium.EnableKeyword("_NORMALMAP");
            aluminium.EnableKeyword("_METALLICGLOSSMAP");
            Solid("Rubber",new(.106f,.101f,.092f),0,.29f);
            Solid("Stainless",new(.78f,.76f,.7f),.82f,.68f);
            Solid("Red",new(.63f,.045f,.022f),.18f,.53f);
            Solid("Markings",Color.white,.12f,.33f).mainTexture=Map("Markings");
            Solid("Telephone",Color.white,.19f,.46f).mainTexture=Map("Telephone");
            var sign = Solid("Opal",Color.white,0,.34f);
            sign.mainTexture=Map("Opal");
            sign.SetTexture("_EmissionMap",sign.mainTexture);
            sign.SetColor("_EmissionColor",Color.white*.61f);
            sign.EnableKeyword("_EMISSION");
            var blueSign = Solid("BlueSign",Color.white,0,.4f);
            blueSign.mainTexture = Map("BlueSign");
            blueSign.SetTexture("_EmissionMap",blueSign.mainTexture);
            blueSign.SetColor("_EmissionColor",Color.white*.51f);
            blueSign.EnableKeyword("_EMISSION");
            Solid("Instructions", Color.white,0,.31f).mainTexture = Map("Instructions");
            var light = Solid("Lamp",Color.white,0,.2f);
            light.SetColor("_EmissionColor",new Color(.97f,.92f,.77f));
            light.EnableKeyword("_EMISSION");
            var dirt = Map("Grime",true);
            foreach (string name in new[]{"Clear","Fluted"})
            {
                var m = Make(name,"Driving/Phone booth glass");
                m.mainTexture=dirt;
                m.SetFloat("_Flutes",name=="Clear" ? 0 : 1);
            }
            return result;
        }
    }
}
