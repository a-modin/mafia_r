using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving.Tests
{
    public sealed class CharacterRigTests
    {
        [TestCase("TripoHero/Hero.fbx")]
        [TestCase("Gopnik/Gopnik.prefab")]
        [TestCase("GopnikFriend")]
        [TestCase("YoungWoman")]
        [TestCase("BoxingGrandma")]
        [TestCase("WalkingGrandmother")]
        [TestCase("ElderlyMan")]
        [TestCase("MilitiaOfficer")]
        [TestCase("FsbOfficer")]
        [TestCase("FsbCoat")]
        [TestCase("WinterWoman/Winter Woman.prefab", false)]
        [TestCase("Grandmother", false)]
        [TestCase("CourtyardDog", false)]
        public void SkinsHaveValidBindingsAndWeights(string name, bool humanoid = true)
        {
            var prefab = name.Contains("/")
                ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + name)
                : Resources.Load<GameObject>(name);
            var root = Object.Instantiate(prefab);
            try
            {
                if (humanoid)
                {
                    var rig = root.GetComponentInChildren<Animator>(true);
                    Assert.IsTrue(rig.avatar.isValid && rig.isHuman && WalkerRagdoll.HasSkeleton(rig));
                    void CheckChain(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones tip)
                    {
                        var middle = rig.GetBoneTransform(lower);
                        Assert.IsTrue(middle.IsChildOf(rig.GetBoneTransform(upper)), lower.ToString());
                        Assert.IsTrue(rig.GetBoneTransform(tip).IsChildOf(middle), tip.ToString());
                    }
                    CheckChain(Hips, Spine, Head);
                    CheckChain(LeftUpperArm, LeftLowerArm, LeftHand);
                    CheckChain(RightUpperArm, RightLowerArm, RightHand);
                    CheckChain(LeftUpperLeg, LeftLowerLeg, LeftFoot);
                    CheckChain(RightUpperLeg, RightLowerLeg, RightFoot);
                }

                var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.IsNotEmpty(skins);
                foreach (var skin in skins)
                {
                    if (humanoid) Assert.AreEqual(SkinQuality.Bone4, skin.quality);
                    var mesh = skin.sharedMesh;
                    var bones = skin.bones;
                    Assert.IsTrue(bones.All(b => b && b.IsChildOf(root.transform)));
                    Assert.AreEqual(mesh.bindposeCount, bones.Length);
                    var weights = mesh.boneWeights;
                    Assert.AreEqual(mesh.vertexCount, weights.Length);
                    bool Valid(int index, float value) => (uint)index < bones.Length && value >= 0f && value <= 1f;
                    for (int i = 0; i < weights.Length; i++)
                    {
                        var w = weights[i];
                        if (!Valid(w.boneIndex0, w.weight0) || !Valid(w.boneIndex1, w.weight1) ||
                            !Valid(w.boneIndex2, w.weight2) || !Valid(w.boneIndex3, w.weight3) ||
                            Mathf.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1f) > .001f)
                            Assert.Fail($"{skin.name} vertex {i} has invalid weights");
                    }
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase("FsbOfficer")]
        [TestCase("FsbCoat")]
        public void RaisingArmsLeavesJacketFrontOnChest(string name)
        {
            var root = Object.Instantiate(Resources.Load<GameObject>(name));
            var mesh = new Mesh();
            try
            {
                var rig = root.GetComponentInChildren<Animator>();
                var skin = rig.GetComponentsInChildren<SkinnedMeshRenderer>().Single(s => !s.GetComponent<Cloth>());
                var rest = skin.sharedMesh.vertices.Select(v =>
                    rig.transform.InverseTransformPoint(skin.transform.TransformPoint(v))).ToArray();
                rig.Rebind();
                rig.Update(0f);
                skin.BakeMesh(mesh, false);
                var idle = mesh.vertices;
                foreach (var arm in new[] { LeftUpperArm, RightUpperArm })
                    rig.GetBoneTransform(arm).Rotate(Vector3.right, 90f, Space.World);
                skin.BakeMesh(mesh, false);
                var raised = mesh.vertices;
                int checkedCount = 0;
                float maxShift = 0;
                for (int i = 0; i < rest.Length; i++)
                {
                    var p = rest[i];
                    if (Mathf.Abs(p.x) > .09f || p.y < .615f || p.y > .72f || p.z < .04f) continue;
                    checkedCount++;
                    maxShift = Mathf.Max(maxShift, Vector3.Distance(idle[i], raised[i]));
                }
                Assert.Greater(checkedCount, 50);
                Assert.Less(maxShift, .01f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(root);
            }
        }
    }
}
