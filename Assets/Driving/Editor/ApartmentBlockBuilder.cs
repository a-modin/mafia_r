using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
namespace Driving.Editor
{
    public static class ApartmentBlockBuilder
    {
        const string RootName="Khrushchevka courtyard";
        [MenuItem("Driving/Add apartment blocks")]
        public static void AddToSavedScene()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
            Create();
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("APARTMENT_BLOCKS_READY");
        }
        public static void Create()
        {
            var old=GameObject.Find(RootName); if(old) Object.DestroyImmediate(old);
            var district=new GameObject(RootName).transform;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            Place(12, CourtyardHouseLayout.Houses[0].position, CourtyardHouseLayout.Houses[0].yaw);
            Place(14, CourtyardHouseLayout.Houses[1].position, CourtyardHouseLayout.Houses[1].yaw);

            void Place(int number, Vector3 position, float yaw)
            {
                var house = (GameObject)PrefabUtility.InstantiatePrefab(prefab, district);
                house.name = $"Courtyard House {number}";
                house.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
                var settings = house.GetComponent<KhrushchevkaWorkshop>();
                settings.houseNumber = number;
                settings.seed = number == 12 ? 447 : 448;
                PrefabUtility.RecordPrefabInstancePropertyModifications(settings);
            }
        }
        internal static Material Mat(string name,Color color,float smooth=0.1f)
        {
            string path="Assets/Driving/Materials/"+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material) { material=new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(material,path); }
            material.color=color; material.SetFloat("_Glossiness",smooth); EditorUtility.SetDirty(material); return material;
        }
        internal static GameObject Cube(Transform root,string name,Vector3 position,Vector3 size,Material material)
        {
            var o=GameObject.CreatePrimitive(PrimitiveType.Cube); o.name=name;
            Object.DestroyImmediate(o.GetComponent<BoxCollider>());
            o.transform.SetParent(root,false); o.transform.localPosition=position; o.transform.localScale=size;
            o.GetComponent<Renderer>().sharedMaterial=material; return o;
        }
        internal static void Combine(Transform root,string assetName)
        {
            // Persist one mesh per material: hundreds of window details stay inexpensive to draw.
            System.IO.Directory.CreateDirectory("Assets/Driving/Buildings");
            var groups=new Dictionary<Material,List<MeshFilter>>();
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var material=filter.GetComponent<Renderer>().sharedMaterial;
                if(!groups.ContainsKey(material)) groups[material]=new List<MeshFilter>();
                groups[material].Add(filter);
            }
            foreach(var group in groups)
            {
                var instances=new CombineInstance[group.Value.Count];
                for(int i=0;i<instances.Length;i++) instances[i]=new CombineInstance{mesh=group.Value[i].sharedMesh,transform=root.worldToLocalMatrix*group.Value[i].transform.localToWorldMatrix};
                string path="Assets/Driving/Buildings/"+assetName+" - "+group.Key.name+".asset";
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh) { mesh=new Mesh(); mesh.indexFormat=IndexFormat.UInt32; AssetDatabase.CreateAsset(mesh,path); }
                else mesh.Clear();
                mesh.CombineMeshes(instances,true,true); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
                foreach(var filter in group.Value) Object.DestroyImmediate(filter.gameObject);
                var o=new GameObject(group.Key.name); o.transform.SetParent(root,false);
                o.AddComponent<MeshFilter>().sharedMesh=mesh; o.AddComponent<MeshRenderer>().sharedMaterial=group.Key;
            }
        }
    }
}
