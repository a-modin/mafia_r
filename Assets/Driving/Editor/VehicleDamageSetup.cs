using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class VehicleDamageSetup
    {
        const string Folder="Artifacts/VehicleDamage/";
        static VehicleDamageSetup() => EditorApplication.update+=Poll;
        static void Poll()
        {
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(Folder+"install.txt")) return;
            File.Delete(Folder+"install.txt");
            try
            {
                if(EditorApplication.isPlayingOrWillChangePlaymode) throw new System.Exception("Stop Play mode first");
                const string root="Assets/Driving/Models/VAZ2107";
                foreach(var guid in AssetDatabase.FindAssets("t:Model",new[]{root}))
                {
                    var importer=AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                    if(importer&&!importer.isReadable) { importer.isReadable=true; importer.SaveAndReimport(); }
                }
                foreach(var guid in AssetDatabase.FindAssets("t:Mesh",new[]{root}))
                {
                    var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath(guid));
                    if(!mesh) continue;
                    var serialized=new SerializedObject(mesh); var readable=serialized.FindProperty("m_IsReadable");
                    if(readable!=null) { readable.boolValue=true; serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(mesh); }
                }
                string path=root+"/VAZ2107 Parked.prefab";
                var prefab=PrefabUtility.LoadPrefabContents(path);
                try { if(!prefab.GetComponent<VehicleDamage>()) prefab.AddComponent<VehicleDamage>(); prefab.GetComponent<VehicleDamage>().dentRadius=1.55f; prefab.GetComponent<VehicleDamage>().maximumDent=.48f; PrefabUtility.SaveAsPrefabAsset(prefab,path); }
                finally { PrefabUtility.UnloadPrefabContents(prefab); }
                int count=0;
                foreach(var car in Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None))
                { if(!car.GetComponent<VehicleDamage>()) Undo.AddComponent<VehicleDamage>(car.gameObject); car.GetComponent<VehicleDamage>().dentRadius=1.55f; car.GetComponent<VehicleDamage>().maximumDent=.48f; EditorUtility.SetDirty(car.GetComponent<VehicleDamage>()); count++; }
                EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes(); AssetDatabase.SaveAssets();
                File.WriteAllText(Folder+"result.txt","Installed on "+count+" scene cars and prefab; imported meshes readable.");
            }
            catch(System.Exception e) { File.WriteAllText(Folder+"result.txt",e.ToString()); Debug.LogException(e); }
        }
    }
}
