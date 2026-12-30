using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class FsbOfficerTests
    {
        [Test]
        public void WalkwayPassesOutsideOfficerOnTheParkedVolgaSide()
        {
            var officer = new Vector3(-14.65f,.16f,-7.59f);
            var car = new Vector3(-16.02f,.28f,-9.06f);
            var forward = Quaternion.Euler(0,1,0) * Vector3.forward;
            Assert.IsTrue(CourtyardObjectEditor.OfficerWalkway(officer,car,forward,out var from,out var to));
            var passing = Vector3.MoveTowards(from,to,4 * 1.35f);
            Assert.That(Vector3.Distance(officer,passing), Is.EqualTo(.9f).Within(.01f));
            Assert.That(passing.x, Is.InRange(-13.85f,-13.65f));
            Assert.IsFalse(CourtyardObjectEditor.OfficerWalkway(officer,car + forward * 20,forward,out _,out _));
        }

        [UnityTest]
        public System.Collections.IEnumerator CoatSpectatorTakesSeveralDrawsBeforeDiscardingOneButt()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(0);
            var source = Resources.Load<GameObject>("FsbCoat").GetComponent<WalkingPlayer>();
            var actor = Object.Instantiate(source.visual, arena.transform, false);
            actor.localPosition = new Vector3(8, source.controller.skinWidth, 4.5f);
            CharacterMeshes.RegisterNpc(actor.gameObject);
            yield return null;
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
            Assert.Less(Vector3.Distance(lit.position, smoker.Lips), .003f);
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
