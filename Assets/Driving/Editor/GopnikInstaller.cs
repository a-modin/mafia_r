using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class GopnikInstaller
    {
        public const string Folder = "Assets/Driving/Models/Gopnik/";
        public const string PrefabPath = Folder + "Gopnik.prefab";
        public const string SceneName = "Гопник · у подъезда";
        const string Request = "Artifacts/Gopnik/install.request";
        const float SkinWidth = .025f;
        static GopnikInstaller() { EditorApplication.update += Poll; }

        static void Poll()
        {
            const string heightRequest = "Artifacts/Gopnik/height.request";
            if (File.Exists(heightRequest) && !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
                !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(heightRequest);
                try { MatchExistingHeight(); }
                catch (Exception e) { File.WriteAllText("Artifacts/Gopnik/error.txt", e.ToString()); Debug.LogException(e); }
                return;
            }
            if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode) return;
            File.Delete(Request);
            try { Install(); }
            catch (Exception e) { File.WriteAllText("Artifacts/Gopnik/error.txt", e.ToString()); Debug.LogException(e); }
        }

        [MenuItem("Driving/Characters/Install gopnik by entrance")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            Directory.CreateDirectory("Artifacts/Gopnik");
            BuildResident(Folder, "Textures/Body.png", PrefabPath, SceneName, AttachBeanie);
            var scene = SceneManager.GetActiveScene();
            if (scene.path != DrivingSceneBuilder.ScenePath)
                scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
            PlaceInScene(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Artifacts/Gopnik/install.txt", "PASS: downloaded rig imported as humanoid; original texture; prefab and courtyard resident saved.\n");
        }

        [MenuItem("Driving/Characters/Install friend by the VAZ-2109")]
        public static void InstallFriend()
        {
            BuildResident(KnitCap.Folder, "Body.jpg", "Assets/Driving/Resources/GopnikFriend.prefab",
                "Гопник · в кожанке", KnitCap.Attach);
            AssetDatabase.SaveAssets();
        }

        static void BuildResident(string folder, string texture, string prefabPath, string label, Action<Animator> attach)
        {
            string modelPath = folder + "Gopnik.fbx";
            AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.optimizeGameObjects = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Avatar>().FirstOrDefault();
            if (!avatar || !avatar.isValid || !avatar.isHuman)
            {
                File.WriteAllText("Artifacts/Gopnik/bones.txt", string.Join("\n", model.GetComponentsInChildren<Transform>().Select(t => t.name)));
                throw new InvalidOperationException("The supplied rig needs a humanoid bone mapping; see bones.txt.");
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(folder + "Gopnik.mat");
            if (!material)
            {
                material = new Material(Shader.Find("Standard")) { name = "Гопник · оригинальная текстура" };
                AssetDatabase.CreateAsset(material, folder + "Gopnik.mat");
            }
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + texture);
            material.color = Color.white;
            material.SetFloat("_Glossiness", .14f);
            EditorUtility.SetDirty(material);
            var root = new GameObject(label);
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "Gopnik visual";
                var skins = visual.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (skins.Length == 0) throw new InvalidOperationException("No skinned mesh in downloaded FBX.");
                var bounds = skins[0].bounds;
                foreach (var skin in skins) bounds.Encapsulate(skin.bounds);
                float scale = 1.8f / bounds.size.y;
                visual.transform.localScale = Vector3.one * scale;
                // Humanoid retargeting places the animated soles at the rig origin.
                // The source bind-pose bounds extend below it and must not lift the visual.
                // Compensate the capsule's contact skin so the visible soles touch the floor.
                visual.transform.localPosition = Vector3.down * SkinWidth;
                foreach (var skin in skins)
                {
                    skin.sharedMaterials = Enumerable.Repeat(material, skin.sharedMaterials.Length).ToArray();
                    skin.updateWhenOffscreen = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
                }
                var animator = visual.GetComponent<Animator>() ?? visual.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                    "Assets/Driving/Models/TripoHero/Hero.controller");
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
                var capsule = root.AddComponent<CharacterController>();
                capsule.height = 1.8f;
                capsule.center = Vector3.up * .9f;
                capsule.radius = .29f;
                capsule.skinWidth = SkinWidth;
                capsule.stepOffset = .22f;
                var walker = root.AddComponent<WalkingPlayer>();
                walker.controller = capsule;
                walker.visual = visual.transform;
                walker.animator = animator;
                walker.stationaryPedestrian = true;
                walker.walkSpeed = 1.65f;
                walker.runSpeed = 4f;
                walker.turnSpeed = 450f;
                walker.boxingKnockdownHits = Resources.Load<GameObject>("BoxingGrandma").GetComponent<WalkingPlayer>().boxingKnockdownHits;
                attach(animator);
                MatchHeroHeight(walker);
                root.AddComponent<SnowFootprints>();
                root.AddComponent<BoxingOpponent>().placedResident = true;
                root.AddComponent<GopnikResident>();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void AttachBeanie(Animator animator)
        {
            var hat = new GameObject("Шапка");
            hat.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "Beanie.asset");
            hat.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Beanie.mat");
            hat.transform.SetParent(animator.GetBoneTransform(HumanBodyBones.Head), false);
            // Bind-pose fit of the original knitted cap in head bone space.
            hat.transform.localPosition = new Vector3(.031817924f, .054761067f, .028632129f);
            hat.transform.localRotation = new Quaternion(-.16436473f, -.8569819f, -.30066285f, .38492626f);
            hat.transform.localScale = Vector3.one * .5521639f;
            var loose = animator.gameObject.AddComponent<LooseHat>();
            loose.hat = hat.transform;
            loose.mass = .11f;
            loose.colliderSize = new Vector3(.176f, .118f, .195f);
            loose.enabled = false;
        }

        [MenuItem("Driving/Characters/Match gopnik height to player")]
        public static void MatchExistingHeight()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                MatchHeroHeight(root.GetComponent<WalkingPlayer>());
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
        }

        static void MatchHeroHeight(WalkingPlayer walker)
        {
            const string heroFolder = "Assets/Driving/Models/TripoHero/";
            var reference = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(heroFolder + "Hero.fbx"));
            try
            {
                reference.transform.position = Vector3.zero;
                reference.transform.localScale = Vector3.one * 1.8f;
                var animator = reference.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(heroFolder + "Hero.controller");
                animator.applyRootMotion = false;
                animator.Rebind(); animator.Update(0f);
                walker.animator.Rebind(); walker.animator.Update(0f);
                float target = VisibleBounds(reference).size.y;
                float before = VisibleBounds(walker.visual.gameObject).size.y;
                walker.visual.localScale *= target / before;
                walker.animator.Rebind(); walker.animator.Update(0f);
                var fitted = VisibleBounds(walker.visual.gameObject);
                walker.visual.localPosition += Vector3.up *
                    (walker.transform.position.y - walker.controller.skinWidth - fitted.min.y);
                PrefabUtility.RecordPrefabInstancePropertyModifications(walker.visual);
                var final = VisibleBounds(walker.visual.gameObject);
                Directory.CreateDirectory("Artifacts/Gopnik");
                File.WriteAllText("Artifacts/Gopnik/height.txt",
                    $"Player={target:F4}m; gopnik before={before:F4}m; after={final.size.y:F4}m; scale={walker.visual.localScale}; soles relative to root={final.min.y - walker.transform.position.y:F4}m.\n");
            }
            finally { Object.DestroyImmediate(reference); }
        }

        internal static Bounds VisibleBounds(GameObject root)
        {
            var mesh = new Mesh();
            var low = Vector3.one * float.PositiveInfinity;
            var high = Vector3.one * float.NegativeInfinity;
            try
            {
                foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(mesh);
                    foreach (var vertex in mesh.vertices)
                    {
                        // Baked humanoid skinning already includes the FBX and avatar scale.
                        var world = skin.transform.position + skin.transform.rotation * vertex;
                        low = Vector3.Min(low, world);
                        high = Vector3.Max(high, world);
                    }
                }
                if (root.TryGetComponent<LooseHat>(out var cap) && cap.hat && !cap.Dropped)
                    foreach (var vertex in cap.hat.GetComponent<MeshFilter>().sharedMesh.vertices)
                    {
                        var world = cap.hat.TransformPoint(vertex);
                        low = Vector3.Min(low, world);
                        high = Vector3.Max(high, world);
                    }
                var bounds = new Bounds();
                bounds.SetMinMax(low, high);
                return bounds;
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        public static void PlaceInScene(Scene scene)
        {
            foreach (var existing in scene.GetRootGameObjects())
                if (existing.GetComponent<GopnikResident>()) Object.DestroyImmediate(existing);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
            root.name = SceneName;
            var driver = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<VehicleInput>()).FirstOrDefault();
            var start = driver && driver.walker ? driver.walker.transform.position : new Vector3(16.15f, .08f, -27.85f);
            if (CourtyardObjectEditor.TryLoadStartPoint(out var saved)) start = saved;
            root.transform.position = new Vector3(16.15f, .08f, -31.65f);
            root.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            root.GetComponent<GopnikResident>().PlaceAtEntrance(start);
            PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
        }
    }
}
