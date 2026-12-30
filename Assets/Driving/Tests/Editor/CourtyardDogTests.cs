using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class CourtyardDogTests
    {
        [UnityTest]
        public IEnumerator BothDogsWalkOnTheRangeAndFollowSnowHeight()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(0);
            var dogs = arena.GetComponentsInChildren<CourtyardDog>();
            Assert.AreEqual(2, dogs.Length);
            Assert.AreNotSame(dogs[0].GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial,
                dogs[1].GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial);
            var starts = dogs.Select(d => d.transform.position).ToArray();
            for (float elapsed = 0; elapsed < .5f; elapsed += Time.deltaTime) yield return null;
            for (int i = 0; i < dogs.Length; i++)
                Assert.Greater(Vector3.Distance(starts[i], dogs[i].transform.position), .05f);
            arena.SetSnow(25);
            yield return null;
            foreach (var dog in dogs) Assert.AreEqual(.25f, dog.transform.position.y, .01f);
            arena.SetSnow(0);
            yield return null;
            foreach (var dog in dogs) Assert.AreEqual(0, dog.transform.position.y, .01f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PawTracksAndSniffInterruptedByApproachingWalker()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            string key = TestYard.Key;
            string previous = PlayerPrefs.GetString(key);
            bool existed = PlayerPrefs.HasKey(key);
            try
            {
                var plan = new Streets.StreetPlan { cover = Streets.Cover.Fresh, snowReliefCm = 0 };
                int model = (int)CourtyardObjectEditor.Model.Dog;
                PlayerPrefs.SetString(key, "{\"version\":2,\"format\":\"NewCourtyard.Layout\",\"streets\":" +
                    plan.Save() + ",\"items\":[{\"model\":" + model +
                    ",\"position\":{\"x\":-65,\"z\":-65}}]}");
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var dog = Object.FindFirstObjectByType<CourtyardDog>();
                var root = dog.transform;
                var head = dog.GetComponentInChildren<SkinnedMeshRenderer>().bones.Single(b => b.name == "Head");
                var start = root.position;
                var camera = Object.FindFirstObjectByType<CourtyardObjectEditor>().GetComponent<TopDownCamera>();
                var oldPose = new Pose(camera.transform.position, camera.transform.rotation);
                camera.transform.SetPositionAndRotation(start + Vector3.up * 20 + Vector3.right * 200,
                    Quaternion.Euler(90, 0, 0));
                for (int i = 0; i < 30; i++) dog.AdvanceInView(.05f, camera);
                Assert.AreEqual(start, root.position);
                camera.transform.position = start + Vector3.up * 20;
                for (int i = 0; i < 30; i++) dog.AdvanceInView(.05f, camera);
                camera.transform.SetPositionAndRotation(oldPose.position, oldPose.rotation);
                Assert.Greater(Vector3.Distance(start, root.position), .05f);
                var streets = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                Assert.That(root.position.y, Is.EqualTo(streets.HeightAt(root.position)).Within(.01f));
                // Check displaced snow geometry along the stride, independently of the paw mask.
                var snow = streets.Banks;
                int compressed = 0;
                for (int step = 1; step <= 8; step++)
                {
                    var center = Vector3.Lerp(start, root.position, step / 10f);
                    float lowest = float.PositiveInfinity;
                    for (int i = -4; i <= 4; i++)
                    {
                        var probe = center + root.right * (i * .03f);
                        lowest = Mathf.Min(lowest, snow.SnowSurfaceY(new Vector2(probe.x, probe.z)));
                    }
                    if (lowest < streets.HeightAt(center) + .1f) compressed++;
                }
                Assert.GreaterOrEqual(compressed, 5, "Paws should cut through deep powder to the packed base.");
                var block = new MaterialPropertyBlock();
                var tile = streets.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Покрытие -70 / -70");
                tile.GetPropertyBlock(block);
                var marks = block.GetTexture("_Tracks") as Texture2D;
                Assert.IsTrue(marks);
                int pixels = marks.GetPixels32().Count(c => c.g > 0);
                Assert.That(pixels, Is.InRange(30, 400));
                Assert.Greater(Vector3.Distance(start, root.position), .5f);

                for (int i = 0; i < 300 && head.position.y - root.position.y > .24f; i++)
                    dog.Advance(.05f);
                Assert.Less(head.position.y - root.position.y, .24f);
                var stop = root.position;
                var nose = head.position;
                for (int i = 0; i < 10; i++) dog.Advance(.05f);
                Assert.That(Vector3.Distance(root.position, stop), Is.LessThan(.001f));
                Assert.Greater(Vector3.Distance(nose, head.position), .001f);

                var person = Object.FindFirstObjectByType<VehicleInput>().walker;
                var approach = root.forward;
                person.SetWalking(true, stop + approach * 2);
                Physics.SyncTransforms();
                float peakSpeed = 0;
                for (int i = 0; i < 35; i++)
                {
                    var previousPosition = root.position;
                    dog.Advance(.05f);
                    peakSpeed = Mathf.Max(peakSpeed, Vector3.Distance(previousPosition, root.position) / .05f);
                    Assert.LessOrEqual(Vector3.Dot(root.position - stop, approach), .1f);
                }
                Assert.Greater(peakSpeed, 3f);
                Assert.Greater(Vector3.Dot(root.position - stop, -approach), 1.5f);
                Assert.Greater(head.position.y - root.position.y, .4f);

                // A dead end with the walker standing still near the exit.
                var corner = new GameObject("Dog test dead end");
                corner.transform.SetPositionAndRotation(root.position, Quaternion.LookRotation(approach));
                foreach (int side in new[] { -1, 0, 1 })
                {
                    var wall = corner.AddComponent<BoxCollider>();
                    wall.center = new Vector3(side, .5f, side == 0 ? -1 : 0);
                    wall.size = side == 0 ? new Vector3(2, 1, .2f) : new Vector3(.2f, 1, 2);
                }
                person.transform.position = root.position + approach * 2;
                Physics.SyncTransforms();
                bool sniffed = false;
                float walked = 0;
                for (int i = 0; i < 600; i++)
                {
                    var before = root.position;
                    dog.Advance(.05f);
                    if (!sniffed && head.position.y - root.position.y < .24f)
                    {
                        sniffed = true;
                        corner.SetActive(false);
                    }
                    if (sniffed) walked += Vector3.Distance(before, root.position);
                }
                Assert.IsTrue(sniffed, "Dog should calm down and sniff again");
                Assert.Greater(walked, .5f, "Dog should walk again after sniffing");
            }
            finally
            {
                if (existed) PlayerPrefs.SetString(key, previous);
                else PlayerPrefs.DeleteKey(key);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GarageDogsKeepSeparateCoatsAndPlacedDogSurvivesReload()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            string key = TestYard.Key;
            string previous = PlayerPrefs.GetString(key);
            bool existed = PlayerPrefs.HasKey(key);
            try
            {
                // Older layouts have crates behind the garages but no dog entry.
                int crate = (int)CourtyardObjectEditor.Model.Crate;
                PlayerPrefs.SetString(key, "{\"version\":2,\"format\":\"NewCourtyard.Layout\",\"streets\":" +
                    new Streets.StreetPlan().Save() + ",\"items\":[{\"model\":" + crate +
                    ",\"position\":{\"x\":-102,\"z\":-6.5}}]}");
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                var pair = Object.FindObjectsByType<CourtyardDog>(FindObjectsSortMode.None);
                Assert.AreEqual(2, pair.Length);
                var dog = pair.Single(d => d.name == "Бездомная собака");
                var black = pair.Single(d => d.name == "Чёрная собака");
                var brownSkin = dog.GetComponentInChildren<SkinnedMeshRenderer>();
                var blackSkin = black.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.AreSame(brownSkin.sharedMesh, blackSkin.sharedMesh);
                Assert.Less(blackSkin.sharedMaterial.color.maxColorComponent, .2f);
                Assert.AreEqual(Color.white, brownSkin.sharedMaterial.color);
                var start = dog.transform.position;
                var blackStart = black.transform.position;
                for (int i = 0; i < 80; i++)
                {
                    dog.Advance(.05f);
                    black.Advance(.05f);
                }
                Assert.Greater(Vector3.Distance(start, dog.transform.position), .5f);
                Assert.Greater(Vector3.Distance(blackStart, black.transform.position), .5f);
                editor.SetPlacement(true);
                yield return null;
                Assert.IsTrue(dog && dog.isActiveAndEnabled);
                var anchor = dog.transform.position;
                yield return null;
                Assert.AreEqual(anchor, dog.transform.position);
                editor.FocusDog();
                editor.SetSelectedYaw(70);
                Assert.That(dog.transform.eulerAngles.y, Is.EqualTo(70).Within(.1f));
                editor.FocusDog();
                editor.SetSelectedYaw(115);
                Assert.That(black.transform.eulerAngles.y, Is.EqualTo(115).Within(.1f));
                editor.ChooseModel(CourtyardObjectEditor.Model.BlackDog);
                editor.Place(CourtyardObjectEditor.Model.BlackDog, new Vector3(8, 0, 3));
                editor.SetPlacement(false);
                yield return null;
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                yield return null;
                var dogs = Object.FindObjectsByType<CourtyardDog>(FindObjectsSortMode.None);
                Assert.AreEqual(3, dogs.Length);
                Assert.IsTrue(dogs.Any(d => d.name == "Бездомная собака" && Vector3.Distance(d.transform.position, anchor) < .02f));
                var blacks = dogs.Where(d => d.name == "Чёрная собака").ToArray();
                Assert.AreEqual(2, blacks.Length);
                Assert.IsTrue(blacks.Any(d => Mathf.Abs(d.transform.eulerAngles.y - 115) < .1f));
                Assert.IsTrue(blacks.Any(d => Mathf.Abs(d.transform.position.x - 8) < .01f));
            }
            finally
            {
                if (existed) PlayerPrefs.SetString(key, previous);
                else PlayerPrefs.DeleteKey(key);
            }
            yield return new ExitPlayMode();
        }
    }
}
