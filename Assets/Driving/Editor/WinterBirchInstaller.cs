using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace Driving.Editor
{
    public static class WinterBirchInstaller
    {
        const string Assets="Assets/Driving/Models/WinterBirch/";
        const string Folder=WinterBirchValidation.Folder;
        [Serializable] public class Placement { public Vector3 position,center; public float radius,height; public int direction; }
        [Serializable] public class Layout { public Placement[] trees; }
        static string PrefabPath(int variant)=>Assets+"Winter Birch "+variant+".prefab";
        static Material Material(string name,Color color,Texture texture=null)
        {
            var path=Assets+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(m,path);}
            m.color=color;m.mainTexture=texture;m.SetFloat("_Glossiness",.06f);m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }
        public static void EnsurePrefabs(bool rebuild=false)
        {
            if(!rebuild&&Enumerable.Range(0,3).All(i=>AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(i))))return;
            Directory.CreateDirectory(Assets);
            for(int v=0;v<3;v++)if(!File.Exists(Assets+$"WinterBirch_{v}.fbx"))throw new Exception("Generate Sapling FBX assets with Tools/WinterBirch/build.py first");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var ti=(TextureImporter)AssetImporter.GetAtPath(Assets+"BirchBark.png");
            ti.wrapMode=TextureWrapMode.Repeat;ti.mipmapEnabled=true;ti.anisoLevel=4;ti.maxTextureSize=1024;ti.SaveAndReimport();
            var texture=AssetDatabase.LoadAssetAtPath<Texture>(Assets+"BirchBark.png");
            var bark=Material("Birch Bark",Color.white,texture);var twigs=Material("Birch Twigs",new Color(.24f,.2f,.16f));
            var snow=Material("Branch Snow",new Color(.88f,.92f,.96f));
            for(int v=0;v<3;v++) {
                var path=Assets+$"WinterBirch_{v}.fbx";var importer=(ModelImporter)AssetImporter.GetAtPath(path);
                importer.globalScale=1;importer.importAnimation=false;importer.importCameras=false;importer.importLights=false;
                importer.isReadable=true;importer.meshCompression=ModelImporterMeshCompression.Off;
                importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.None;
                importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.SaveAndReimport();
                var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var meshes=model.GetComponentsInChildren<MeshFilter>();
                var root=new GameObject("Winter Birch "+v);
                try {
                    var geometry=new GameObject("Model").transform;geometry.SetParent(root.transform,false);
                    var lods=new LOD[3];
                    for(int lod=0;lod<3;lod++) {
                        var renderers=new Renderer[2];int i=0;
                        foreach(var part in new[]{"Bark","Snow"}) {
                            var source=meshes.Single(m=>m.name==$"Birch_{v}_LOD{lod}_{part}");
                            var go=new GameObject(source.name);go.transform.SetParent(geometry,false);
                            // Copy imported coordinate conversion through the source hierarchy.
                            var matrix=model.transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
                            go.transform.localPosition=matrix.GetColumn(3);go.transform.localRotation=matrix.rotation;go.transform.localScale=matrix.lossyScale;
                            go.AddComponent<MeshFilter>().sharedMesh=source.sharedMesh;
                            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterials=part=="Snow"?new[]{snow}:new[]{bark,twigs};
                            renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
                            renderers[i++]=renderer;
                        }
                        lods[lod]=new LOD(new[]{.22f,.085f,.006f}[lod],renderers);
                    }
                    var group=root.AddComponent<LODGroup>();group.SetLODs(lods);group.RecalculateBounds();
                    var col=root.AddComponent<CapsuleCollider>();col.radius=.23f;col.height=6;col.center=Vector3.up*3;
                    PrefabUtility.SaveAsPrefabAsset(root,PrefabPath(v));
                }finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }
        public static GameObject CreateInstance(Transform parent,int index,Vector3 position,float collisionHeight)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(index%3));
            if(!prefab)throw new Exception("Winter birch prefab missing");
            var tree=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
            tree.name="Snow birch · "+index;tree.transform.localPosition=position;
            var model=tree.transform.Find("Model");model.localRotation=Quaternion.Euler(0,(index*137.508f)%360,0);
            ApplyVisualSize(tree,index);
            var col=tree.GetComponent<CapsuleCollider>();col.center=Vector3.up*collisionHeight*.5f;col.height=collisionHeight;
            tree.GetComponent<LODGroup>().RecalculateBounds();
            PrefabUtility.RecordPrefabInstancePropertyModifications(model);
            PrefabUtility.RecordPrefabInstancePropertyModifications(col);
            return tree;
        }
        static void ApplyVisualSize(GameObject tree,int index)
        {
            var model=tree.transform.Find("Model");float width=1.1f+(index%7)*.02f;
            model.localScale=new Vector3(width,1.35f+(index%7)*.04f,width);
            PrefabUtility.RecordPrefabInstancePropertyModifications(model);
            tree.GetComponent<LODGroup>().RecalculateBounds();
            PrefabUtility.RecordPrefabInstancePropertyModifications(tree.GetComponent<LODGroup>());
        }
        public static void Resize()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode first");
            var root=GameObject.Find("Courtyard trees");
            if(!File.Exists("Backups/BeforeWinterBirches/BeforeResize.unity"))EditorSceneManager.SaveScene(root.scene,"Backups/BeforeWinterBirches/BeforeResize.unity",true);
            var trees=root.GetComponentsInChildren<LODGroup>();
            for(int i=0;i<trees.Length;i++)ApplyVisualSize(trees[i].gameObject,i);
            Check();EditorSceneManager.MarkSceneDirty(root.scene);EditorSceneManager.SaveScene(root.scene);AssetDatabase.SaveAssets();
            var path=root.scene.path;EditorSceneManager.OpenScene(path);Check();
        }
        [MenuItem("Driving/Trees/Install snowy Sapling birches")]
        public static void Install()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode before replacement");
            var old=GameObject.Find("Courtyard trees");if(!old)throw new Exception("Courtyard trees group missing");
            Directory.CreateDirectory("Backups/BeforeWinterBirches");
            if(!File.Exists("Backups/BeforeWinterBirches/BeforeInstall.unity"))EditorSceneManager.SaveScene(old.scene,"Backups/BeforeWinterBirches/BeforeInstall.unity",true);
            var colliders=old.GetComponentsInChildren<CapsuleCollider>();
            if(colliders.Length<60)throw new Exception("Unexpected original tree layout; replacement aborted");
            var layout=new Layout {trees=colliders.Select(c=>new Placement{position=old.transform.InverseTransformPoint(c.transform.position),center=c.center,radius=c.radius,height=c.height,direction=c.direction}).ToArray()};
            var houses=GameObject.Find("Khrushchevka courtyard").GetComponentsInChildren<MeshFilter>().Select(f=>f.GetInstanceID()).OrderBy(x=>x).ToArray();
            EnsurePrefabs(true);
            var root=new GameObject("Winter birches staging");root.transform.SetParent(old.transform.parent,false);
            root.transform.localPosition=old.transform.localPosition;root.transform.localRotation=old.transform.localRotation;root.transform.localScale=old.transform.localScale;
            try {
                for(int i=0;i<layout.trees.Length;i++) {
                    var p=layout.trees[i];var tree=CreateInstance(root.transform,i,p.position,p.height);
                    var col=tree.GetComponent<CapsuleCollider>();col.center=p.center;col.radius=p.radius;col.height=p.height;col.direction=p.direction;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(col);
                }
                if(root.GetComponentsInChildren<LODGroup>().Length!=colliders.Length)throw new Exception("Tree count mismatch");
            }catch { Object.DestroyImmediate(root);throw; }
            File.WriteAllText(Folder+"original-layout.json",JsonUtility.ToJson(layout,true));
            Object.DestroyImmediate(old);root.name="Courtyard trees";
            if(!houses.SequenceEqual(GameObject.Find("Khrushchevka courtyard").GetComponentsInChildren<MeshFilter>().Select(f=>f.GetInstanceID()).OrderBy(x=>x)))throw new Exception("House geometry changed");
            Check();EditorSceneManager.MarkSceneDirty(root.scene);EditorSceneManager.SaveScene(root.scene);AssetDatabase.SaveAssets();
            Selection.activeGameObject=root;
        }
        public static void Check()
        {
            Physics.SyncTransforms();
            var root=GameObject.Find("Courtyard trees");if(!root)throw new Exception("Trees missing");
            var expected=JsonUtility.FromJson<Layout>(File.ReadAllText(Folder+"original-layout.json"));
            var trees=root.GetComponentsInChildren<LODGroup>();
            expected.trees = expected.trees.Where(p => !CourtyardTreesBuilder.InDriveway(p.position)).ToArray();
            if(trees.Length!=expected.trees.Length)throw new Exception("Tree count changed");
            float minHeight=float.MaxValue,maxHeight=0;
            for(int i=0;i<trees.Length;i++) {
                var tree=trees[i];var p=expected.trees[i];var col=tree.GetComponent<CapsuleCollider>();
                if(Vector3.Distance(tree.transform.localPosition,CourtyardTreesBuilder.TreePosition(p.position))>.001f||!col||Mathf.Abs(col.radius-p.radius)>.001f||Mathf.Abs(col.height-p.height)>.001f||Vector3.Distance(col.center,p.center)>.001f)throw new Exception("Placement/collision changed at tree "+i);
                if(tree.GetLODs().Length!=3||tree.GetLODs().Any(l=>l.renderers.Length!=2||l.renderers.Any(r=>!r||r.sharedMaterials.Any(m=>!m||!m.shader.isSupported))))throw new Exception("Invalid LOD/material at tree "+i);
                if(tree.GetComponentsInChildren<MeshFilter>().Any(f=>!f.sharedMesh))throw new Exception("Missing mesh");
                float height=tree.GetLODs()[0].renderers.First(r=>r.name.EndsWith("Bark")).bounds.size.y;
                if(height<12||height>15.5f)throw new Exception("Unexpected mature birch height: "+height);
                minHeight=Mathf.Min(minHeight,height);maxHeight=Mathf.Max(maxHeight,height);
                var ray=new Ray(col.transform.position+Vector3.up+Vector3.right*2,Vector3.left);
                if(!col.Raycast(ray,out var hit,3))throw new Exception("Trunk collision ray misses tree "+i);
            }
            if(root.GetComponentsInChildren<Renderer>().Any(r=>r.sharedMaterials.Any(m=>m.name.Contains("foliage"))))throw new Exception("Green placeholder trees remain");
            var houseCount=GameObject.Find("Khrushchevka courtyard").transform.Cast<Transform>().Count(t=>t.name.StartsWith("Five-storey block"));
            if(houseCount!=14)throw new Exception("District house count changed");
            File.WriteAllText(Folder+"scene-checks.txt",$"PASS: {trees.Length} snowy Sapling birches; height {minHeight:F2}–{maxHeight:F2} m; original positions and trunk colliders preserved; every trunk raycast hit; three LODs per tree; valid persistent meshes/materials; no foliage placeholders; {houseCount} houses preserved. PlayMode={EditorApplication.isPlaying}\n");
        }
        public static void Preview()
        {
            var root=GameObject.Find("Courtyard trees");var trees=root.GetComponentsInChildren<LODGroup>();
            var tree=trees.OrderBy(t=>(t.transform.position-new Vector3(14,0,-41)).sqrMagnitude).First();
            var world=Object.FindFirstObjectByType<WorldAtmosphere>();float hour=world.hour;
            var particles=world.snow.GetComponent<ParticleSystemRenderer>();bool particlesEnabled=particles.enabled;
            var go=new GameObject("Winter birch preview camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=42;camera.farClipPlane=500;
            var rt=new RenderTexture(1600,1100,24);var oldActive=RenderTexture.active;var image=new Texture2D(1600,1100,TextureFormat.RGB24,false);
            try {
                particles.enabled=false;
                camera.transform.position=tree.transform.position+new Vector3(-16,10.4f,-15);camera.transform.LookAt(tree.transform.position+Vector3.up*7.4f);
                foreach(var h in new[]{12f,0f}) {
                    world.hour=h;world.ApplyLighting();camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1600,1100),0,0);image.Apply();File.WriteAllBytes(Folder+(h==12?"unity-day.png":"unity-night.png"),image.EncodeToPNG());
                }
                world.hour=12;world.ApplyLighting();
                camera.transform.position=new Vector3(-43,33,-72);camera.transform.LookAt(new Vector3(5,3,-24));camera.fieldOfView=55;
                camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1600,1100),0,0);image.Apply();File.WriteAllBytes(Folder+"unity-district.png",image.EncodeToPNG());
            }finally {
                foreach(var t in trees)t.ForceLOD(-1);
                particles.enabled=particlesEnabled;world.hour=hour;world.ApplyLighting();camera.targetTexture=null;RenderTexture.active=oldActive;
                Object.DestroyImmediate(image);Object.DestroyImmediate(rt);Object.DestroyImmediate(go);
            }
        }
        public static void Playvalidation()
        {
            if(!EditorApplication.isPlaying)throw new Exception("Enter Play Mode first");
            new GameObject("Temporary winter birch validation").AddComponent<WinterBirchPlayCheck>();
        }
    }
    public sealed class WinterBirchPlayCheck : MonoBehaviour
    {
        float elapsed; readonly System.Collections.Generic.List<float> frames=new System.Collections.Generic.List<float>();
        void Update()
        {
            elapsed+=Time.unscaledDeltaTime;
            if(elapsed>5)frames.Add(Time.unscaledDeltaTime*1000);
            if(elapsed<13)return;
            try {
                WinterBirchInstaller.Check();WinterBirchInstaller.Preview();frames.Sort();
                var trees=GameObject.Find("Courtyard trees").GetComponentsInChildren<LODGroup>();
                File.WriteAllText(WinterBirchValidation.Folder+"play-validation.txt",$"PASS: actual Play Mode, {trees.Length} snowy trees, all placement/collision/LOD/district checks passed.\nFrame timing diagnostic only (editor loses focus during tool use; this is not a performance benchmark): count={frames.Count}; median={frames[frames.Count/2]:F2}ms; p99={frames[(int)(frames.Count*.99f)]:F2}ms.\nSnow initialized, day/night/overview screenshots captured from the running scene.\n");
            }catch(Exception e) { File.WriteAllText(WinterBirchValidation.Folder+"play-validation.txt","FAIL\n"+e);Debug.LogException(e); }
            Destroy(gameObject);
        }
    }
}
