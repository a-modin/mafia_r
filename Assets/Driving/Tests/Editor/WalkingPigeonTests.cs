using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class WalkingPigeonTests
    {
        [Test]
        public void WalkLoopsWithPlantedFeet()
        {
            var bird = Object.Instantiate(Resources.Load<GameObject>("CityPigeon"));
            try
            {
                var clip = Resources.LoadAll<AnimationClip>("CityPigeon").Single();
                Assert.AreEqual("Walk", clip.name);
                Assert.IsTrue(clip.isLooping);
                var skin = bird.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.IsNotNull(skin.sharedMaterial.mainTexture);
                var feet = skin.bones.Where(t => t.name.StartsWith("Foot")).ToArray();
                Assert.AreEqual(2, feet.Length);
                clip.SampleAnimation(bird, 0);
                var start = skin.bones.Select(t => t.position).ToArray();
                for (int i = 0; i <= 36; i++)
                {
                    float t = i / 36f;
                    clip.SampleAnimation(bird, t * clip.length);
                    Assert.That(feet.Min(f => f.position.y), Is.EqualTo(.01536f).Within(.001f));
                    foreach (var foot in feet)
                    {
                        float phase = (t + (foot.name == "FootL" ? 0 : .5f)) % 1;
                        if (phase <= .55f)
                            Assert.That(foot.position.z + phase * WalkingPigeon.Stride, Is.EqualTo(.0396f).Within(.001f));
                        else if (phase > .7f && phase < .85f)
                            Assert.Greater(foot.position.y, .025f);
                    }
                }
                for (int i = 0; i < start.Length; i++)
                    Assert.Less(Vector3.Distance(start[i], skin.bones[i].position), .0001f);
            }
            finally { Object.DestroyImmediate(bird); }
        }

        [UnityTest]
        public IEnumerator ArenaAndCityPlacement()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            var bird = Object.FindFirstObjectByType<WalkingPigeon>();
            Assert.IsNotNull(bird.GetComponent<Animator>(), "Player builds need an Animator to sample Walk.");
            var start = bird.transform.position;
            for (float elapsed = 0; elapsed < .25f; elapsed += Time.deltaTime) yield return null;
            Assert.Greater(Vector3.Distance(bird.transform.position, start), .025f);
            var player = Object.FindFirstObjectByType<VehicleInput>().walker;
            var wing = bird.GetComponentInChildren<SkinnedMeshRenderer>().bones.Single(b => b.name == "WingL");
            var folded = wing.localRotation;
            start = bird.transform.position;
            player.SetWalking(true, start + Vector3.back + Vector3.up * .05f);
            for (float elapsed = 0; elapsed < .45f; elapsed += Time.deltaTime) yield return null;
            Assert.That(bird.transform.position.y, Is.EqualTo(start.y).Within(.15f));
            Assert.Less(Quaternion.Angle(folded, wing.localRotation), .1f);
            Assert.That(Vector3.Distance(start, bird.transform.position), Is.InRange(.025f, .5f));
            string key = TestYard.Key;
            bool existed = PlayerPrefs.HasKey(key);
            string previous = PlayerPrefs.GetString(key);
            try
            {
                var plan = new Streets.StreetPlan { cover = Streets.Cover.Fresh, snowReliefCm = 0 };
                int model = (int)CourtyardObjectEditor.Model.Pigeon;
                PlayerPrefs.SetString(key, "{\"version\":2,\"format\":\"NewCourtyard.Layout\",\"streets\":" +
                    plan.Save() + ",\"items\":[{\"model\":" + model + ",\"position\":{\"x\":-65,\"z\":-65}}]}");
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                bird = Object.FindFirstObjectByType<WalkingPigeon>();
                Assert.AreEqual("Голубь", bird.name);
                for (float elapsed = 0; elapsed < .25f; elapsed += Time.deltaTime) yield return null;
                Assert.Greater(bird.transform.position.z, -64.98f);
                player = Object.FindFirstObjectByType<VehicleInput>().walker;
                start = bird.transform.position;
                player.SetWalking(true, start + Vector3.forward + Vector3.up * .05f);
                for (float elapsed = 0; elapsed < .4f; elapsed += Time.deltaTime) yield return null;
                Assert.That(bird.transform.position.y, Is.EqualTo(start.y).Within(.15f));
                Assert.Less(Vector3.Distance(start, bird.transform.position), .5f);
                Object.FindFirstObjectByType<CourtyardObjectEditor>().SetPlacement(true);
                yield return null;
                Assert.That(bird.transform.position.z, Is.EqualTo(-65f).Within(.001f));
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
