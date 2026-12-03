using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class SedanEntryTests
    {
        [Test]
        public void DriverStepsOverSillBeforePullingDoorShut()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"));
            var root = new GameObject("Walker");
            var driver = new GameObject("Driver");
            try
            {
                var panels = car.GetComponent<VehicleInteractions>();
                var walker = root.AddComponent<WalkingPlayer>();
                var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/TripoHero/Hero.fbx"), root.transform);
                hero.transform.localScale = Vector3.one * 1.8f;
                walker.visual = hero.transform;
                walker.animator = hero.GetComponent<Animator>();
                walker.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                    "Assets/Driving/Models/TripoHero/Hero.controller");
                var hinge = panels.panels[0];
                var stance = hinge.position + new Vector3(-.45f, -hinge.position.y, -.93f);
                walker.SetWalking(true, stance);
                walker.animator.applyRootMotion = false;
                walker.animator.Rebind();
                walker.animator.Update(0);
                var input = driver.AddComponent<VehicleInput>();
                input.vehicles = new[]{ car.GetComponent<VehicleController>() };
                input.walker = walker;
                Assert.That(input.BeginEnterNearestVehicle(), Is.True);
                Assert.That(root.transform.position, Is.EqualTo(stance));
                Assert.That(hero.GetComponent<SedanEntryMotion>(), Is.Not.Null);
                const float dt = 1f / 60f;
                for (int i=1; i<=213; i++)
                {
                    input.AdvanceDoorTransition(dt);
                    if (walker.IsWalking)
                    {
                        walker.animator.Update(dt);
                        hero.GetComponent<SedanEntryMotion>().ApplyPose();
                    }
                    float time = i * dt - .25f; // Minimum alignment time when already at the door.
                    if (time >= .32f && time <= 1.06f)
                    {
                        CheckForearmClear(walker.animator, hinge, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
                        CheckForearmClear(walker.animator, hinge, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
                    }
                    if (time >= .32f && time <= .50f)
                    {
                        var fingers = walker.animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal);
                        var handle = new Vector3(-.060f,.145f,-.84f);
                        Assert.That(Vector3.Distance(hinge.InverseTransformPoint(fingers.position),handle), Is.LessThan(.045f));
                    }
                    if (time >= 1.35f && time <= 1.8f)
                    {
                        var hips = walker.animator.GetBoneTransform(HumanBodyBones.Hips);
                        foreach (var bone in new[]{HumanBodyBones.LeftHand,HumanBodyBones.RightHand})
                        {
                            var hand = walker.animator.GetBoneTransform(bone);
                            Assert.That(Vector3.Dot(hand.position-hips.position, root.transform.forward), Is.GreaterThan(.06f));
                        }
                    }
                    if (i==105)
                    {
                        Assert.That(Quaternion.Angle(Quaternion.identity,hinge.localRotation), Is.GreaterThan(55f));
                        var right = walker.animator.GetBoneTransform(HumanBodyBones.RightFoot);
                        var left = walker.animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                        Assert.That(right.position.y-left.position.y, Is.GreaterThan(.22f));
                        Assert.That(left.position.x, Is.LessThan(hinge.position.x));
                    }
                    if (i==171)
                    {
                        Assert.That(input.vehicle, Is.Null);
                        Assert.That(walker.animator.GetBoneTransform(HumanBodyBones.Hips).position.x, Is.GreaterThan(hinge.position.x));
                        Assert.That(walker.animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.x, Is.GreaterThan(hinge.position.x));
                    }
                }
                Assert.That(input.vehicle, Is.SameAs(input.vehicles[0]));
                Assert.That(input.IsTransitioning, Is.False);
                Assert.That(panels.IsPanelOpen(0), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(driver);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(car);
            }
        }

        static void CheckForearmClear(Animator rig, Transform door, HumanBodyBones elbow, HumanBodyBones wrist)
        {
            var a = door.InverseTransformPoint(rig.GetBoneTransform(elbow).position);
            var b = door.InverseTransformPoint(rig.GetBoneTransform(wrist).position);
            for (int j=0; j<=8; j++)
            {
                var p = Vector3.Lerp(a,b,j/8f);
                // The door and window occupy the strip ahead of the latch edge.
                if (p.z > -1.01f && p.z < 0f)
                    Assert.That(p.x < -.095f || p.x > .18f, Is.True, $"{wrist}: forearm inside door at {p}");
            }
        }
    }
}
