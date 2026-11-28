using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Editor
{
    public static class StreetLampInstaller
    {
        const string Folder = "Assets/Driving/Models/StreetLamp/";
        const string ModelPath = Folder + "street_lamp_3d_model.fbx";
        [MenuItem("Driving/Orient street lamps toward streets")]
        public static void Orient()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode first.");
            var scene = EditorSceneManager.GetSceneByPath(DrivingSceneBuilder.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
            var world = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<WorldAtmosphere>(true)).FirstOrDefault();
            if (!world) throw new Exception("Driving scene has no atmosphere.");
            var lamps = world.transform.Cast<Transform>().Where(t => t.name == "Street light").ToArray();
            if (lamps.Length != 37) throw new Exception("Unexpected street lamp count: " + lamps.Length);
            foreach (var lamp in lamps)
                if (!lamp.Find("Imported lamp visual") || !lamp.Find("Warm lamp") || !lamp.Find("Warm lamp").GetComponent<Light>())
                    throw new Exception("Missing imported model or light: " + lamp.name);
            Directory.CreateDirectory("Backups/BeforeLampOrientation");
            if (!File.Exists("Backups/BeforeLampOrientation/DrivingPlayground.unity"))
                EditorSceneManager.SaveScene(scene,"Backups/BeforeLampOrientation/DrivingPlayground.unity",true);
            foreach (var lamp in lamps) {
                var p = lamp.position;
                Vector3 target;
                if (Mathf.Abs(p.x - 11.8f) < .2f) target = Vector3.left; // The central courtyard is west of these posts.
                else if (Mathf.Abs(Mathf.Abs(p.x) - 79f) < .2f && Mathf.Abs(Mathf.Abs(p.z) - 79f) > .2f)
                    target = p.x < 0 ? Vector3.left : Vector3.right;
                else if (Mathf.Abs(Mathf.Abs(p.z) - 79f) < .2f)
                    target = p.z < 0 ? Vector3.back : Vector3.forward;
                else throw new Exception("Unrecognized lamp position: " + p);
                lamp.rotation = Quaternion.FromToRotation(Vector3.right, target);
                var visual = lamp.Find("Imported lamp visual");
                var vertices = visual.GetComponentsInChildren<MeshFilter>().SelectMany(f => f.sharedMesh.vertices.Select(v => lamp.InverseTransformPoint(f.transform.TransformPoint(v)))).ToArray();
                float maxX = vertices.Max(v => v.x), minX = vertices.Min(v => v.x);
                var head = vertices.Where(v => v.y > 5.5f && v.x > minX + (maxX-minX)*.82f).ToArray();
                if (head.Length == 0) throw new Exception("Cannot locate lamp head at " + p);
                var light = lamp.Find("Warm lamp");
                light.localPosition = new Vector3(head.Average(v=>v.x),head.Min(v=>v.y)-.04f,head.Average(v=>v.z));
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save scene.");
            File.WriteAllText(Folder+"orientation-report.txt",$"PASS: oriented {lamps.Length} lamps toward the nearby street or central courtyard, with lights repositioned beneath the model heads. Preserved {world.streetLights.Length} registered lights.\n");
            if (opened) EditorSceneManager.CloseScene(scene,true);
            Debug.Log("Street lamp orientation updated.");
        }
        [MenuItem("Driving/Install imported street lamps")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode first.");
            var scene = EditorSceneManager.GetSceneByPath(DrivingSceneBuilder.ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
            var world = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<WorldAtmosphere>(true)).FirstOrDefault();
            if (!world) throw new Exception("Driving scene has no atmosphere.");
            var lamps = world.transform.Cast<Transform>().Where(t => t.name == "Street light").ToArray();
            if (lamps.Length == 0 || world.streetLights == null || world.streetLights.Length < lamps.Length) throw new Exception("Unexpected street lamp layout.");
            Directory.CreateDirectory("Backups/BeforeImportedStreetLamp");
            string backup = "Backups/BeforeImportedStreetLamp/DrivingPlayground.unity";
            if (!File.Exists(backup)) EditorSceneManager.SaveScene(world.gameObject.scene, backup, true);
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            importer.isReadable = true; importer.importAnimation = false; importer.SaveAndReimport();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var texture = AssetDatabase.LoadAssetAtPath<Texture>(Folder + "street_lamp_3d_model.fbm/street_lamp_3d_model_basecolor.jpg");
            if (!source || !texture) throw new Exception("Missing lamp model or texture.");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Street lamp material.mat");
            if (!mat) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, Folder + "Street lamp material.mat"); }
            mat.color = Color.white; mat.mainTexture = texture; mat.SetFloat("_Glossiness", .2f); EditorUtility.SetDirty(mat);
            var probe = (GameObject)PrefabUtility.InstantiatePrefab(source);
            try {
                var filters = probe.GetComponentsInChildren<MeshFilter>();
                if (filters.Length == 0) throw new Exception("Model has no mesh.");
                var vertices = filters.SelectMany(f => f.sharedMesh.vertices.Select(v => probe.transform.InverseTransformPoint(f.transform.TransformPoint(v)))).ToArray();
                float minY = vertices.Min(v => v.y), maxY = vertices.Max(v => v.y);
                if (maxY - minY < .0001f) throw new Exception("Invalid model height.");
                var bottom = vertices.Where(v => v.y < minY + (maxY-minY)*.03f).ToArray();
                Vector3 foot = new Vector3(bottom.Average(v=>v.x),minY,bottom.Average(v=>v.z));
                var top = vertices.Where(v=>v.y > minY + (maxY-minY)*.88f).ToArray();
                Vector3 direction = new Vector3(top.Average(v=>v.x)-foot.x,0,top.Average(v=>v.z)-foot.z);
                if (direction.sqrMagnitude < .000001f) throw new Exception("Cannot determine lamp arm direction.");
                float scale = 6.8f/(maxY-minY); Quaternion rotation = Quaternion.FromToRotation(direction.normalized, Vector3.right);
                foreach (var lamp in lamps) {
                    var previous = lamp.Find("Imported lamp visual"); if (previous) UnityEngine.Object.DestroyImmediate(previous.gameObject);
                    var visual = (GameObject)PrefabUtility.InstantiatePrefab(source, lamp); visual.name = "Imported lamp visual";
                    visual.transform.localScale = Vector3.one*scale; visual.transform.localRotation = rotation; visual.transform.localPosition = -(rotation * (foot*scale));
                    foreach (var renderer in visual.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = mat;
                    foreach (var name in new[]{"Pole","Lamp arm","Warm lamp"}) { var child=lamp.Find(name); if (!child) throw new Exception("Missing original lamp part: "+name); var renderer=child.GetComponent<Renderer>(); if(renderer) renderer.enabled=false; }
                }
                AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(world.gameObject.scene); EditorSceneManager.SaveScene(world.gameObject.scene);
                File.WriteAllText(Folder+"installation-report.txt", $"Installed {lamps.Length} lamps. Model height: 6.8 m; preserved {world.streetLights.Length} existing lights and day/night controls.\n");
                Debug.Log("Installed imported street lamps: " + lamps.Length);
            } finally { UnityEngine.Object.DestroyImmediate(probe); }
        }
    }
}
