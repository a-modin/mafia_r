using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class FsbOfficerTests
    {
        [UnityTest]
        public System.Collections.IEnumerator CoatSpectatorTakesSeveralDrawsBeforeDiscardingOneButt()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(0);
            var actor = arena.transform.Find("ФСБ · пальто");
            var smoker = actor.GetComponentInChildren<OfficerSmoking>();
            Assert.IsNull(arena.transform.Find("ФСБ · пиджак").GetComponentInChildren<OfficerSmoking>());
            var rig = smoker.GetComponent<Animator>();
            void At(float seconds)
            {
                rig.Update(1f / 60);
                smoker.Advance(seconds - smoker.Elapsed);
            }
            At(3);
            var lit = smoker.Held;
            Assert.IsTrue(lit.IsChildOf(rig.GetBoneTransform(HumanBodyBones.RightHand)));
            Assert.Less(Vector3.Distance(lit.position, smoker.Lips), .003f);
            var paper = lit.GetComponent<MeshFilter>().sharedMesh;
            float initial = paper.bounds.size.x;
            At(5.6f);
            Assert.Greater(smoker.Exhale.emission.rateOverTime.constant, 0);
            Assert.Greater(Vector3.Distance(lit.position, smoker.Lips), .3f);
            At(12);
            Assert.AreEqual(0, smoker.Exhale.emission.rateOverTime.constant);
            At(22);
            Assert.Less(Vector3.Distance(lit.position, smoker.Lips), .003f);
            At(295);
            Assert.AreSame(lit, smoker.Held);
            Assert.Less(paper.bounds.size.x, initial * .5f);
            Assert.IsNull(smoker.Discarded);
            At(300.01f);
            Assert.IsFalse(lit.gameObject.activeSelf);
            var butt = smoker.Discarded;
            var from = butt.position;
            for (int i = 0; i < 120; i++) smoker.Advance(1f / 60);
            Assert.AreSame(butt, smoker.Discarded);
            Assert.That(butt.position.y, Is.InRange(0f, .012f));
            Assert.Greater(Vector3.Dot(actor.forward, butt.position - from), .45f);
            yield return new ExitPlayMode();
        }

        [TestCase("FsbOfficer", false)]
        [TestCase("FsbCoat", true)]
        public void OutfitsUseHumanoidWalkAndOnlyTheHemSimulates(string resource, bool coat)
        {
            Assert.NotNull(Resources.Load<Texture2D>(resource + "Preview"));
            var root = Object.Instantiate(Resources.Load<GameObject>(resource));
            try
            {
                var walker = root.GetComponent<WalkingPlayer>();
                var rig = walker.animator;
                Assert.IsTrue(rig.avatar.isValid && rig.isHuman);
                Assert.IsTrue(walker.stationaryPedestrian);
                var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
                Assert.AreEqual(coat ? 2 : 1, skins.Length);
                foreach (var skin in skins)
                {
                    Assert.NotNull(skin.sharedMaterial.mainTexture);
                    Assert.Greater(skin.sharedMesh.GetIndexCount(0), 0);
                }

                var cloth = root.GetComponentInChildren<Cloth>();
                Assert.AreEqual(coat, cloth != null);
                if (coat)
                {
                    var weights = cloth.coefficients;
                    Assert.AreEqual(cloth.vertices.Length, weights.Length);
                    Assert.IsTrue(weights.Any(w => w.maxDistance == 0));
                    Assert.That(weights.Max(w => w.maxDistance), Is.InRange(.03f, .1f));
                }
                rig.Rebind();
                rig.Update(0);
                var foot = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                var start = foot.position;
                rig.SetFloat("Speed", 1);
                float stride = 0;
                for (int i = 0; i < 60; i++)
                {
                    rig.Update(1f / 60);
                    stride = Mathf.Max(stride, Vector3.Distance(start, foot.position));
                }
                Assert.IsTrue(rig.GetCurrentAnimatorStateInfo(0).IsName("Walk"));
                Assert.Greater(stride, .1f);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
