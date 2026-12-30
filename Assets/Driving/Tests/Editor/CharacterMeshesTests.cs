using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class CharacterMeshesTests
    {
        [TestCase("GopnikFriend")]
        [TestCase("YoungWoman")]
        [TestCase("WalkingGrandmother")]
        [TestCase("Grandmother")]
        [TestCase("ElderlyMan")]
        [TestCase("MilitiaOfficer")]
        [TestCase("FsbOfficer")]
        [TestCase("FsbCoat")]
        [TestCase("CourtyardDog")]
        [TestCase("BlackCourtyardDog")]
        [TestCase("CityPigeon")]
        [TestCase("BoxingGrandma")]
        public void EveryNpcPartSwitchesToSmallerMesh(string key)
        {
            var root = Object.Instantiate(Resources.Load<GameObject>(key));
            var camera = new GameObject("NPC camera").AddComponent<Camera>();
            try
            {
                camera.enabled = false;
                camera.fieldOfView = 60;
                var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.IsNotEmpty(skins);
                CharacterMeshes.RegisterNpc(root);
                CharacterMeshes.RegisterNpc(root);
                Assert.AreEqual(2 * skins.Length, root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length);
                foreach (var skin in skins)
                {
                    var lod = skin.GetComponent<CharacterLod>();
                    Assert.IsNotNull(lod, skin.name);
                    var full = skin.sharedMesh;
                    var low = lod.Far.sharedMesh;
                    Assert.Less(low.triangles.Length, full.triangles.Length);
                    Assert.Less(low.vertexCount, full.vertexCount);
                    Assert.AreEqual(full.subMeshCount, low.subMeshCount);
                    Assert.AreEqual(full.blendShapeCount, low.blendShapeCount);
                    Assert.AreEqual(full.bindposes, low.bindposes);
                    Assert.AreEqual(low.vertexCount, low.boneWeights.Length);
                    Assert.AreEqual(skin.bones, lod.Far.bones);
                    if (key != "BoxingGrandma") Assert.AreEqual(skin.sharedMaterials, lod.Far.sharedMaterials);
                    var group = lod.GetComponent<LODGroup>();
                    var center = group.transform.TransformPoint(group.localReferencePoint);
                    camera.transform.position = center - Vector3.forward * 2;
                    Assert.IsTrue(lod.SelectedForCamera(skin, camera));
                    camera.transform.position = center - Vector3.forward * 60;
                    Assert.IsTrue(lod.SelectedForCamera(lod.Far, camera));
                }
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(root);
            }
        }

        [UnityTest]
        public IEnumerator WindupBorderTracksArmAndLodInRenderedFrames()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device to read the camera image.");
            var actor = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Gopnik/Gopnik.fbx"));
            var camera = new GameObject("Outline test").AddComponent<Camera>();
            var target = new RenderTexture(384, 384, 24);
            var pixels = new Texture2D(384, 384);
            var previous = RenderTexture.active;
            var red = new Material(Shader.Find("Unlit/Color")) { color = Color.red };
            try
            {
                actor.transform.position = Vector3.right * 200f;
                CharacterMeshes.RegisterNpc(actor);
                var rig = actor.GetComponentInChildren<Animator>();
                var group = actor.GetComponentInChildren<LODGroup>();
                Assert.That(group, Is.Not.Null);
                group.fadeMode = LODFadeMode.None;
                foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var materials = skin.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++) materials[i] = red;
                    skin.sharedMaterials = materials;
                }
                camera.enabled = false;
                camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                camera.orthographicSize = 1.4f;
                camera.transform.position = group.transform.TransformPoint(group.localReferencePoint) - Vector3.forward * 4f;
                var arm = rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                using var outline = new WindupOutline(rig);
                outline.Show(camera);
                foreach (var mode in new[] { CharacterMeshes.Detail.Full, CharacterMeshes.Detail.Low, CharacterMeshes.Detail.Full })
                {
                    CharacterMeshes.SetMode(mode);
                    arm.Rotate(Vector3.forward, 45f, Space.World);
                    yield return null;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 384, 384), 0, 0);
                    RenderTexture.active = previous;
                    var frame = pixels.GetPixels32();
                    int white = 0, detached = 0;
                    for (int y = 2; y < 382; y++)
                    for (int x = 2; x < 382; x++)
                    {
                        if (frame[y * 384 + x].g < 220) continue;
                        white++;
                        bool adjacent = false;
                        for (int j = -2; j <= 2 && !adjacent; j++)
                        for (int i = -2; i <= 2; i++)
                        {
                            var pixel = frame[(y+j)*384+x+i];
                            if (pixel.r > 200 && pixel.g < 30) { adjacent = true; break; }
                        }
                        if (!adjacent) detached++;
                    }
                    Assert.That(white, Is.GreaterThan(100), mode.ToString());
                    Assert.That(detached, Is.LessThan(white * .02f), mode.ToString());
                }
            }
            finally
            {
                CharacterMeshes.SetMode(CharacterMeshes.Detail.Auto);
                RenderTexture.active = previous;
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(red);
                Object.DestroyImmediate(actor);
            }
        }

        [UnityTest]
        public IEnumerator NpcUsesOneRigAndFadesWithDistanceAndZoom()
        {
            yield return new EnterPlayMode();
            Assert.That(CharacterMeshes.Mode, Is.EqualTo(CharacterMeshes.Detail.Auto));
            var camera = new GameObject("Detail test").AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 60f;
            foreach (string model in new[] { "Gopnik/Gopnik", "WinterWoman/Winter Woman" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{model}.prefab");
                var actor = Object.Instantiate(prefab, Vector3.up * 3, Quaternion.identity);
                if (actor.TryGetComponent<GopnikResident>(out var resident)) resident.enabled = false;
                yield return null;
                var group = actor.GetComponentInChildren<LODGroup>();
                Assert.That(group, Is.Not.Null);
                Assert.That(group.fadeMode, Is.EqualTo(LODFadeMode.CrossFade));
                Assert.That(group.animateCrossFading, Is.True);
                var levels = group.GetLODs();
                Assert.That(levels.Length, Is.EqualTo(2));
                var near = (SkinnedMeshRenderer)levels[0].renderers[0];
                var far = (SkinnedMeshRenderer)levels[1].renderers[0];
                Assert.That(near.bones, Is.EqualTo(far.bones));
                Assert.That(far.sharedMesh.vertexCount, Is.LessThan(near.sharedMesh.vertexCount));
                Assert.That(near.sharedMaterial.shader.keywordSpace.FindKeyword("LOD_FADE_CROSSFADE").isValid, Is.True);
                Assert.That(far.sharedMaterial.mainTexture, Is.Not.SameAs(near.sharedMaterial.mainTexture));
                var lod = near.GetComponent<CharacterLod>();
                var centre = group.transform.TransformPoint(group.localReferencePoint);
                camera.orthographic = false;
                camera.transform.position = centre - Vector3.forward * 3f;
                Assert.That(lod.SelectedForCamera(near, camera), Is.True);
                camera.transform.position = centre - Vector3.forward * 60f;
                Assert.That(lod.SelectedForCamera(far, camera), Is.True);
                camera.orthographic = true;
                camera.orthographicSize = 1f;
                Assert.That(lod.SelectedForCamera(near, camera), Is.True);
                camera.orthographicSize = 40f;
                Assert.That(lod.SelectedForCamera(far, camera), Is.True);
                CharacterMeshes.SetMode(CharacterMeshes.Detail.Full);
                Assert.That(lod.SelectedForCamera(near, camera), Is.True);
                CharacterMeshes.SetMode(CharacterMeshes.Detail.Low);
                camera.orthographicSize = 1f;
                Assert.That(lod.SelectedForCamera(far, camera), Is.True);
                CharacterMeshes.SetMode(CharacterMeshes.Detail.Auto);
                Object.Destroy(actor);
            }
            Object.Destroy(camera.gameObject);
            yield return new ExitPlayMode();
        }

        [TestCase("Gopnik/Gopnik")]
        [TestCase("WinterWoman/WinterWoman")]
        [TestCase("TripoHero/Hero")]
        public void WireMatchesScaledCharacter(string path)
        {
            var actor = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{path}.fbx"));
            var mesh = new Mesh();
            try
            {
                actor.transform.SetPositionAndRotation(new Vector3(3, 1, -2), Quaternion.Euler(0, 40, 0));
                actor.transform.localScale *= 1.8f;
                var skin = actor.GetComponentInChildren<SkinnedMeshRenderer>();
                skin.BakeMesh(mesh, useScale: false);
                var scaled = mesh.vertices;
                var matrix = SceneMeshView.BakeWirePose(skin, mesh);
                var local = mesh.vertices;
                float error = 0;
                for (int i = 0; i < local.Length; i++)
                {
                    var expected = skin.transform.position + skin.transform.rotation * scaled[i];
                    error = Mathf.Max(error, Vector3.Distance(matrix.MultiplyPoint3x4(local[i]), expected));
                }
                Assert.That(error, Is.LessThan(.001f));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(actor);
            }
        }

        [TestCase("Gopnik/Gopnik")]
        [TestCase("WinterWoman/WinterWoman")]
        [TestCase("TripoHero/Hero")]
        public void SwitchPreservesRigAndMaterialsAndSupportsNewSpawns(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{path}.fbx");
            var actor = Object.Instantiate(prefab);
            var baked = new Mesh();
            GameObject next = null;
            try
            {
                var skin = actor.GetComponentInChildren<SkinnedMeshRenderer>();
                var material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Driving/Models/{path}.mat");
                skin.sharedMaterial = material;
                var originalMaterials = skin.sharedMaterials;
                var full = skin.sharedMesh;
                var bones = skin.bones;
                skin.BakeMesh(baked);
                var size = baked.bounds.size;
                actor.SetActive(false);
                CharacterMeshes.SetMode(CharacterMeshes.Detail.Low);
                actor.SetActive(true);
                var low = skin.sharedMesh;
                Assert.That(low.vertexCount, Is.LessThan(full.vertexCount / 3));
                // Keep the hero's separate face and eyes intact.
                int budget = full.subMeshCount == 1 ? 5500 : 10500;
                Assert.That(low.triangles.Length / 3, Is.InRange(1, budget));
                Assert.That(skin.sharedMaterial.mainTexture, Is.Not.Null.And.Not.SameAs(material.mainTexture));
                Assert.That(skin.sharedMaterial.mainTexture.width, Is.EqualTo(1024));
                foreach (var normal in low.normals)
                    Assert.IsTrue(normal.sqrMagnitude > .5f);
                var coords = low.uv;
                foreach (int i in low.GetTriangles(0))
                    Assert.IsTrue(coords[i].x >= 0 && coords[i].x <= 1 && coords[i].y >= 0 && coords[i].y <= 1);
                for (int i = 1; i < originalMaterials.Length; i++)
                    Assert.That(skin.sharedMaterials[i], Is.SameAs(originalMaterials[i]));
                Assert.That(low.subMeshCount, Is.EqualTo(full.subMeshCount));
                for (int i = 0; i < low.subMeshCount; i++)
                    Assert.That(low.GetIndexCount(i), Is.Positive);
                Assert.That(low.bindposes, Is.EqualTo(full.bindposes));
                Assert.That(low.boneWeights.Length, Is.EqualTo(low.vertexCount));
                Assert.That(low.uv.Length, Is.EqualTo(low.vertexCount));
                Assert.That(skin.bones, Is.EqualTo(bones));
                skin.BakeMesh(baked);
                Assert.That((baked.bounds.size - size).magnitude, Is.LessThan(size.magnitude * .1f));
                next = Object.Instantiate(prefab);
                CharacterMeshes.OnSpawn(next);
                var other = next.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.That(other.sharedMesh, Is.SameAs(low));
                CharacterMeshes.SetMode(CharacterMeshes.Detail.Full);
                Assert.That(skin.sharedMesh, Is.SameAs(full));
                Assert.That(skin.sharedMaterials, Is.EqualTo(originalMaterials));
                Assert.That(other.sharedMesh, Is.SameAs(full));
            }
            finally
            {
                CharacterMeshes.SetMode(CharacterMeshes.Detail.Auto);
                Object.DestroyImmediate(actor);
                if (next) Object.DestroyImmediate(next);
                Object.DestroyImmediate(baked);
            }
        }
    }
}
