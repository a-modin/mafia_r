using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class CollisionDistrictCheck
    {
        const string Folder="Artifacts/CollisionAndDistrict/";
        static CollisionDistrictCheck() { EditorApplication.update+=Poll; }
        static void Poll()
        {
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(Folder+"command.txt")) return;
            string cmd=File.ReadAllText(Folder+"command.txt").Trim(); File.Delete(Folder+"command.txt");
            try { if(cmd=="impact") Impact(); else if(cmd=="install") Install(); else if(cmd=="verify") Verify(); else if(cmd=="snowtests") SnowTests(); else throw new Exception(cmd); File.WriteAllText(Folder+"result.txt",cmd+" PASS"); }
            catch(Exception e) { File.WriteAllText(Folder+"result.txt",cmd+" FAIL\n"+e); Debug.LogException(e); }
        }
        public static void Impact()
        {
            var scene=SceneManager.CreateScene("Impact regression",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var go=new GameObject("Impact test body"); SceneManager.MoveGameObjectToScene(go,scene);
            try {
                var rb=go.AddComponent<Rigidbody>(); rb.useGravity=false; rb.mass=1035;
                var car=go.AddComponent<VehicleController>(); car.body=rb;
                // The contact solver has already stopped the car; the response must not launch it again.
                car.ReactToImpact(20,Vector3.forward*2,Vector3.back); scene.GetPhysicsScene().Simulate(.02f);
                float rebound=Vector3.Dot(rb.linearVelocity,Vector3.back);
                File.WriteAllText(Folder+"impact.txt","Stopped car after 20 m/s impact: rebound="+rebound+" m/s\n");
                if(rebound>.5f) throw new Exception("Artificial rebound exceeds 0.5 m/s: "+rebound);
                if(rb.angularVelocity.magnitude>.01f) throw new Exception("Artificial angular kick");
                // A glancing collision must preserve existing tangential motion.
                rb.linearVelocity=new Vector3(4,0,0); car.ReactToImpact(10,Vector3.zero,Vector3.back); scene.GetPhysicsScene().Simulate(.02f);
                if(Mathf.Abs(rb.linearVelocity.x-4)>.01f) throw new Exception("Tangential velocity lost");
                for(int i=0;i<4;i++) { var w=new GameObject("Wheel"); w.transform.SetParent(go.transform); car.wheels[i]=w.AddComponent<WheelCollider>(); }
                typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(car,null);
                if(car.wheels.Any(w=>w.forwardFriction.stiffness<.49f||w.sidewaysFriction.stiffness<.49f)) throw new Exception("Impact disables tire grip");
                File.AppendAllText(Folder+"impact.txt","PASS: no artificial linear/angular kick, tangential speed preserved, tire grip retained.\n");
            } finally { Object.DestroyImmediate(go); if(Application.isPlaying) SceneManager.UnloadSceneAsync(scene); else EditorSceneManager.CloseScene(scene,true); }
        }
        static void SnowTests()
        {
            var assembly=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="Driving.Tests");
            var type=assembly.GetType("Driving.Tests.DeformableSnowTests"); var instance=Activator.CreateInstance(type); int count=0;
            foreach(var method in type.GetMethods().Where(m=>m.GetCustomAttributes(false).Any(a=>a.GetType().Name=="TestAttribute"))) { method.Invoke(instance,null); count++; }
            File.WriteAllText(Folder+"snow-tests.txt","PASS: "+count+" DeformableSnow regression tests");
        }
        static void Install()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode first");
            var parent=GameObject.Find("Khrushchevka courtyard").transform;
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/BrickKhrushchevka/Brick Khrushchevka.prefab");
            if(!prefab) throw new Exception("New house prefab missing");
            var old=parent.Cast<Transform>().Where(t=>t.name.StartsWith("Five-storey block")).ToArray();
            foreach(var house in old) {
                if(PrefabUtility.GetCorrespondingObjectFromSource(house.gameObject)==prefab) continue;
                var replacement=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
                replacement.name=house.name; replacement.transform.localPosition=house.localPosition; replacement.transform.localRotation=house.localRotation; replacement.transform.localScale=Vector3.one;
                Object.DestroyImmediate(house.gameObject);
            }
            var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            world.nightWindows=parent.GetComponentsInChildren<Renderer>().Where(r=>r.sharedMaterial&&r.sharedMaterial.name.StartsWith("Apartment lit windows")).ToArray();
            world.ApplyLighting(); EditorUtility.SetDirty(world);
            var snow=Object.FindFirstObjectByType<DeformableSnow>(); snow.SetSnowHeight(DeformableSnow.DefaultSnowHeight); EditorUtility.SetDirty(snow);
            EditorSceneManager.MarkSceneDirty(parent.gameObject.scene); EditorSceneManager.SaveScene(parent.gameObject.scene); AssetDatabase.SaveAssets(); Verify();
        }
        static void Verify()
        {
            var parent=GameObject.Find("Khrushchevka courtyard").transform;
            var houses=parent.Cast<Transform>().Where(t=>t.name.StartsWith("Five-storey block")).ToArray();
            if(houses.Length!=14) throw new Exception("Expected 14 houses, got "+houses.Length);
            foreach(var h in houses) {
                if(h.GetComponentsInChildren<MeshFilter>().Length!=12) throw new Exception("Old/incomplete house: "+h.name);
                var col=h.GetComponent<BoxCollider>(); if(!col||Mathf.Abs(col.size.x-42)>.01f) throw new Exception("Wrong house collider");
                foreach(var point in DistrictBuilder.TrafficRoute()) {
                    var local=h.InverseTransformPoint(point);
                    if(Mathf.Abs(local.x)<col.size.x/2+2&&Mathf.Abs(local.z)<col.size.z/2+2) throw new Exception("House obstructs traffic route: "+h.name);
                }
            }
            var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            if(world.nightWindows.Length!=28||world.nightWindows.Any(r=>!r)) throw new Exception("Night window links incorrect");
            if(Mathf.Abs(Object.FindFirstObjectByType<DeformableSnow>().SnowHeight-DeformableSnow.DefaultSnowHeight)>.001f) throw new Exception("Expected the default snow height");
            File.WriteAllText(Folder+"district.txt","PASS: all 14 houses use new geometry, 28 window groups registered, traffic route clear with 2m margin, snow 7cm. PlayMode="+EditorApplication.isPlaying);
        }
    }
}
