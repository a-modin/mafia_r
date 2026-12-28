using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class WinterWomanTests
    {
        const string PrefabPath = "Assets/Driving/Models/WinterWoman/Winter Woman.prefab";

        [TestCase("Models/WinterWoman/WinterWoman.mat")]
        [TestCase("Resources/WinterWomanLow.mat")]
        public void CoatRendersFromInside(string path)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/" + path);
            Assert.That(material.shader, Is.EqualTo(Resources.Load<Shader>("CharacterFade")));
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            Assert.That(material.GetFloat("_Cull"), Is.Zero);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var camera = new GameObject("Coat lining test").AddComponent<Camera>();
            var target = RenderTexture.GetTemporary(32, 32, 24);
            var previous = RenderTexture.active;
            var pixel = new Texture2D(1, 1);
            try
            {
                quad.GetComponent<Renderer>().sharedMaterial = material;
                quad.transform.position = Vector3.right * 200f;
                // Unity's quad faces -Z. Look through its back from +Z.
                camera.transform.position = quad.transform.position + Vector3.forward;
                camera.transform.forward = Vector3.back;
                camera.farClipPlane = 2f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixel.ReadPixels(new Rect(16, 16, 1, 1), 0, 0);
                Assert.That(pixel.GetPixel(0, 0), Is.Not.EqualTo(Color.magenta));
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(quad);
                Object.DestroyImmediate(pixel);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [TestCase(PrefabPath)]
        [TestCase("Assets/Driving/Models/WinterWoman/Resources/BoxingGrandma.prefab")]
        public void BreathFollowsHeadAndDissipatesBetweenExhales(string path)
        {
            var walker = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path)).GetComponent<WalkingPlayer>();
            try
            {
                var mist = ColdBreath.Attach(walker);
                Assert.That(ColdBreath.Attach(walker), Is.SameAs(mist));
                var mouth = mist.transform;
                var head = mouth.parent;
                Assert.That(head.name, Is.EqualTo("Head"));
                var offset = mouth.position - head.position;
                Assert.That(Vector3.Dot(offset, walker.transform.forward), Is.InRange(.09f, .15f));
                head.Rotate(0, 60, 0, Space.World);
                Assert.That(Vector3.Angle(mouth.position - head.position, offset), Is.GreaterThan(55));
                Assert.That(mist.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
                Assert.That(mist.GetComponent<Renderer>().sharedMaterial.shader.name, Is.EqualTo("Driving/SoftSmoke"));
                mist.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = mist.main;
                Assert.That(main.startSize.constantMin, Is.EqualTo(.126f).Within(.0001f));
                Assert.That(main.startSize.constantMax, Is.EqualTo(.196f).Within(.0001f));
                main.startDelay = 0;
                mist.Simulate(.5f);
                Assert.That(mist.particleCount, Is.GreaterThan(0));
                mist.Simulate(1.6f, false, false);
                Assert.That(mist.particleCount, Is.Zero);
            }
            finally { Object.DestroyImmediate(walker.gameObject); }
        }

        [Test]
        public void ImportedWomanHasTexturedSkinOriginalLoopingWalkAndHumanScale()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null, "Winter woman prefab must be installed");
            var walker = prefab.GetComponent<WalkingPlayer>();
            Assert.That(walker, Is.Not.Null);
            Assert.That(walker.patrolWaypoints.Length, Is.EqualTo(2));
            Assert.That(Vector3.Distance(walker.patrolWaypoints[0], walker.patrolWaypoints[1]), Is.GreaterThan(100f));
            Assert.That(walker.walkSpeed, Is.InRange(.5f, 1.6f));
            Assert.That(walker.controller.height, Is.InRange(1.55f, 1.9f));
            var skin = prefab.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.That(skin.sharedMesh.vertexCount, Is.GreaterThan(1000));
            Assert.That(skin.sharedMaterial.mainTexture, Is.Not.Null);
            Assert.That(walker.animator.runtimeAnimatorController, Is.Not.Null);
            Assert.That(walker.animator.applyRootMotion, Is.False);
            var clips = walker.animator.runtimeAnimatorController.animationClips;
            Assert.That(clips.Any(c => c.isLooping && c.length > 1f), Is.True);
            var instance = Object.Instantiate(prefab);
            try
            {
                var renderer = instance.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.That(renderer.bounds.size.y, Is.InRange(1.55f, 1.9f));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [UnityTest]
        public IEnumerator GameStartsAtMercedesWhileWomanWalksAnimatesAndTurnsAlongFacade()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            var savedPlayer = Object.FindFirstObjectByType<VehicleInput>().walker;
            var spawn = savedPlayer.transform.position;
            var mercedes = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single(car =>
                car && car.name.Contains("W140") && car.GetComponent<VehicleSnowCover>().covered);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(mercedes),
                Is.EqualTo("Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab"));
            Assert.That(Vector3.Distance(spawn, mercedes.transform.TransformPoint(-1.75f, 0f, .4f)), Is.LessThan(.1f));
            yield return new EnterPlayMode();
            yield return null;
            var input = Object.FindFirstObjectByType<VehicleInput>();
            Assert.That(input.vehicle, Is.Null);
            Assert.That(input.walker.IsWalking, Is.True);
            var expected = CourtyardObjectEditor.TryLoadStartPoint(out var custom) ? custom : spawn;
            Assert.That(Vector2.Distance(new Vector2(input.walker.transform.position.x, input.walker.transform.position.z),
                new Vector2(expected.x, expected.z)), Is.LessThan(.2f), "Expected saved or default walking spawn");
            var walkers = Object.FindObjectsByType<WalkingPlayer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Debug.Log("WINTER_WALKERS " + string.Join("; ", walkers.Select(w =>
                w.name + " active=" + w.gameObject.activeInHierarchy + " position=" + w.transform.position +
                " controller=" + (w.animator && w.animator.runtimeAnimatorController ? w.animator.runtimeAnimatorController.name : "none"))));
            var npc = walkers.Single(w => w.animator && w.animator.runtimeAnimatorController &&
                w.animator.runtimeAnimatorController.name == "WinterWoman");
            Assert.That(npc.gameObject.activeInHierarchy, Is.True);
            var start = npc.transform.position;
            var lowerLeg = npc.visual.GetComponentsInChildren<Transform>().First(t => t.name == "Left_LowerLeg");
            var legRotation = lowerLeg.localRotation;
            bool animated = false;
            for (float until = Time.time + 3f; Time.time < until;)
            {
                animated |= Quaternion.Angle(legRotation, lowerLeg.localRotation) > 3f;
                yield return null;
            }
            Assert.That(animated, Is.True, "Imported walk must animate the leg bones");
            Assert.That(npc.transform.position.z - start.z, Is.GreaterThan(1f));
            Assert.That(Mathf.Abs(npc.transform.position.x - start.x), Is.LessThan(.3f));
            Assert.That(npc.transform.position.y, Is.InRange(-.1f, .5f));
            var routeStart = npc.patrolWaypoints[1];
            var bottom = routeStart + Vector3.up * (npc.controller.radius + .06f);
            var top = routeStart + Vector3.up * (npc.controller.height - npc.controller.radius);
            foreach (var hit in Physics.CapsuleCastAll(bottom, top, npc.controller.radius,
                         Vector3.forward, 120f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(npc.transform)) continue;
                Assert.Fail("The full facade route is obstructed by " + hit.collider.name + " at " + hit.point);
            }
            CaptureReference(Camera.main, "game-start.png");
            var preview = new GameObject("Winter woman validation camera").AddComponent<Camera>();
            preview.CopyFrom(Camera.main);
            preview.enabled = false;
            preview.orthographic = false;
            preview.fieldOfView = 48f;
            preview.transform.position = npc.transform.position + new Vector3(-1.8f, 1.25f, 2.8f);
            preview.transform.LookAt(npc.transform.position + Vector3.up * .85f);
            CaptureReference(preview, "woman-walking.png");
            Object.Destroy(preview.gameObject);
            npc.controller.enabled = false;
            npc.transform.position = npc.patrolWaypoints[0] - Vector3.forward * .05f;
            npc.controller.enabled = true;
            var end = npc.transform.position;
            for (float until = Time.time + 2f; Time.time < until;) yield return null;
            Assert.That(npc.transform.position.z, Is.LessThan(end.z - .7f), "Patrol must turn and return at the end");
            Assert.That(Object.FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None)
                .Count(w => w.animator && w.animator.runtimeAnimatorController &&
                    w.animator.runtimeAnimatorController.name == "WinterWoman"), Is.EqualTo(1));
            yield return new ExitPlayMode();
        }

        static void CaptureReference(Camera camera, string filename)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            System.IO.Directory.CreateDirectory("Artifacts/WinterPedestrian");
            var target = new RenderTexture(1280, 900, 24);
            var image = new Texture2D(1280, 900, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1280, 900), 0, 0);
                image.Apply();
                System.IO.File.WriteAllBytes("Artifacts/WinterPedestrian/" + filename, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(target);
            }
        }
    }
}
