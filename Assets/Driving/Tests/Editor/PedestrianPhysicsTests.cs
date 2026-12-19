using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class PedestrianPhysicsTests
    {
        [UnityTest]
        public IEnumerator WalkingIntoParkedCarDoesNotPushIt()
        {
            yield return new EnterPlayMode();
            Object.FindFirstObjectByType<SceneModeSwitch>().SwitchTo(SceneModeSwitch.GamePath);
            float deadline = Time.realtimeSinceStartup + 20f;
            while (SceneManager.GetActiveScene().path != SceneModeSwitch.GamePath && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.GamePath));
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var walker = driver.walker;
            var car = driver.vehicles.First(v => v.GetComponent<ParkedVehicle>());
            walker.stationaryPedestrian = true;
            float until = Time.fixedTime + 1f;
            while (Time.fixedTime < until) yield return null;
            var start = car.body.position;
            var direction = car.transform.right;
            var approach = start + direction * 3.5f + car.transform.forward * .9f;
            approach.y = .05f;
            walker.SetWalking(true, approach);
            float maxDisplacement = 0f;
            until = Time.fixedTime + 3f;
            while (Time.fixedTime < until)
            {
                walker.MoveWithStick(new Vector2(-direction.x, -direction.z), Quaternion.identity, Time.deltaTime);
                yield return null;
                maxDisplacement = Mathf.Max(maxDisplacement, Vector3.ProjectOnPlane(car.body.position - start, Vector3.up).magnitude);
            }
            Assert.That(walker.MovementAmount, Is.LessThan(.1f), "The walker kept striding into the chassis");
            Assert.That(maxDisplacement, Is.LessThan(.05f), "A walker moved the parked car");
            Assert.That(Vector3.Dot(walker.transform.position - start, direction), Is.InRange(.8f, 1.6f));
            Assert.That(walker.IsFallen, Is.False);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StartWalkAndPassImpactToNextPedestrian()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            Object.FindFirstObjectByType<SceneModeSwitch>().SwitchTo(SceneModeSwitch.RagdollPath);
            float deadline = Time.realtimeSinceStartup + 20f;
            while (SceneManager.GetActiveScene().path != SceneModeSwitch.RagdollPath && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.RagdollPath));
            yield return null;
            var walkers=Object.FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None).OrderBy(w=>w.name).ToArray();
            var starts=walkers.Select(w=>w.transform.position).ToArray();
            float until=Time.fixedTime+1;
            while(Time.fixedTime<until) yield return null;
            Assert.That(walkers.Length, Is.EqualTo(21));
            for(int i=0;i<walkers.Length;i++)
            {
                Assert.That(Vector3.Distance(starts[i],walkers[i].transform.position),Is.InRange(.9f,2.5f), walkers[i].name+" pos "+walkers[i].transform.position+" start "+starts[i]+" vel "+walkers[i].GroundVelocity);
                Assert.That(walkers[i].IsRunning || walkers[i].IsFallen,Is.False);
                Assert.That(walkers[i].animator.GetBool("Running"),Is.False);
            }
            var first=walkers[0]; var second=walkers[1];
            var car=Object.FindFirstObjectByType<VehicleInput>().vehicle;
            Vector3 pos=car.transform.position+car.transform.forward*2.33f; pos.y=.05f;
            // Two upright pedestrians touching do not knock one another over.
            first.SetWalking(true,pos);
            second.SetWalking(true,pos+Vector3.forward*.59f);
            Physics.SyncTransforms();
            second.FixedUpdate();
            Assert.That(second.IsFallen,Is.False);
            second.SetWalking(true,pos+Vector3.forward*1.65f);
            car.body.linearVelocity=Vector3.forward*14;
            Physics.SyncTransforms();
            first.FixedUpdate();
            Assert.That(first.IsFallen,Is.True, $"car={car.body.position} speed={car.body.linearVelocity} bumper={car.GetComponent<BoxCollider>().bounds} walker={first.controller.bounds}");
            var mist = ColdBreath.Attach(first);
            Assert.IsTrue(first.IsDead);
            Assert.IsFalse(mist.gameObject.activeSelf);
            Assert.That(mist.particleCount, Is.Zero);
            // Remove the car completely: only the first pedestrian can cause the second fall.
            car.gameObject.SetActive(false);
            until=Time.time+1;
            while(!second.IsFallen && Time.time<until) yield return null;
            Assert.That(second.IsFallen,Is.True);
            Assert.IsFalse(second.IsDead);
            Assert.That(walkers.Count(w=>w.IsFallen),Is.EqualTo(2));
            // The direct hit was severe. A second pedestrian knocked down by
            // the first one can still recover without a direct vehicle strike.
            until = Time.time + 18f;
            while (second.IsFallen && Time.time < until) yield return null;
            Assert.That(second.IsFallen, Is.False);
            Assert.That(first.IsFallen, Is.True, "A hard bumper strike must keep the pedestrian down");
            second.SetWalking(true, starts[1]);

            // Reset and repeat at 21.6 km/h, just above the knockdown threshold.
            first.SetWalking(true, pos);
            car.gameObject.SetActive(true);
            car.body.linearVelocity = Vector3.forward * 6f;
            Physics.SyncTransforms();
            first.FixedUpdate();
            Assert.That(first.IsFallen, Is.True);
            Assert.IsFalse(first.IsDead);
            Assert.IsTrue(mist.gameObject.activeSelf);
            car.gameObject.SetActive(false);
            until = Time.time + 18f;
            while (first.IsFallen && Time.time < until) yield return null;
            Assert.That(first.IsFallen, Is.False, "A settled pedestrian should start getting up");
            Assert.That(first.ControlsLocked, Is.True);
            var landing = first.transform.position;
            until = Time.time + 4f;
            while (first.ControlsLocked && Time.time < until) yield return null;
            Assert.That(first.ControlsLocked, Is.False);
            Assert.That(first.animator.enabled && first.controller.enabled);
            until = Time.time + .5f;
            while (Time.time < until) yield return null;
            Assert.That(Vector3.Distance(first.transform.position, landing), Is.GreaterThan(.15f));

            // Even a slow pass between the tyres must cancel recovery.
            first.SetWalking(true, pos);
            car.gameObject.SetActive(true);
            car.body.linearVelocity = Vector3.forward * 6f;
            Physics.SyncTransforms();
            first.FixedUpdate();
            Assert.IsTrue(first.IsFallen);
            Assert.IsFalse(first.IsDead);
            car.gameObject.SetActive(false);
            until = Time.time + 5f;
            while (first.IsFallen && !first.CurrentRagdoll.Prone && Time.time < until) yield return null;
            Assert.IsTrue(first.IsFallen && first.CurrentRagdoll.Prone);
            var pelvis = first.CurrentRagdoll.Pelvis.GetComponent<Rigidbody>();
            Assert.IsFalse(first.IsDead);
            car.gameObject.SetActive(true);
            car.body.linearVelocity = Vector3.forward * .5f;
            car.body.position += Vector3.ProjectOnPlane(pelvis.worldCenterOfMass - car.body.position, Vector3.up);
            Physics.SyncTransforms();
            until = Time.time + 1f;
            while (!first.IsDead && Time.time < until) yield return null;
            Assert.IsTrue(first.IsDead, "Passing over a prone NPC between the tyres must cancel recovery");
            Assert.IsFalse(mist.gameObject.activeSelf);
            car.gameObject.SetActive(false);
            yield return new WaitForSeconds(4f);
            Assert.IsTrue(first.IsFallen);
            Assert.IsTrue(first.IsDead);

            // Drive a wheel across the already landed NPC. The suspension should
            // not catch a limb, even when the pedestrian is already dead.
            until = Time.time + 6f;
            while (!first.CurrentRagdoll.IsSettled() && Time.time < until) yield return null;
            Assert.IsTrue(first.CurrentRagdoll.Prone);
            var hips = first.CurrentRagdoll.Pelvis.GetComponent<Rigidbody>();
            var before = hips.worldCenterOfMass;
            var origin = car.body.position;

            car.gameObject.SetActive(true);
            car.transform.position += Vector3.ProjectOnPlane(before - car.wheels[0].transform.position, Vector3.up)
                - Vector3.forward * 2f;
            car.body.linearVelocity = Vector3.forward * 11f;
            car.SetInput(0f, 0f, false);
            Physics.SyncTransforms();
            float peak = 0, rise = 0;
            until = Time.time + 1f;
            while (Time.time < until)
            {
                yield return new WaitForFixedUpdate();
                peak = Mathf.Max(peak, Mathf.Abs(car.body.linearVelocity.y));
                rise = Mathf.Max(rise, car.body.position.y - origin.y);
                foreach (var tyre in car.wheels)
                    if (tyre.GetGroundHit(out var hit))
                        Assert.AreNotEqual(first, hit.collider.GetComponentInParent<WalkingPlayer>(), "Suspension caught the ragdoll");
            }
            var slide = hips.worldCenterOfMass - before;
            Debug.Log($"Crossing: peak {peak} rise {rise} slide {slide} travel {car.body.position.z-before.z}");
            Assert.Less(slide.magnitude, .35f);
            Assert.Less(peak, 1f);
            Assert.Less(rise, .15f);
            Assert.Greater(car.body.position.z, before.z + 1f);
            yield return new ExitPlayMode();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GetUpBlendsFromLandingThroughASupportedPose(bool faceUp)
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.RagdollPath);
            try
            {
                var walker = Object.FindFirstObjectByType<WalkingPlayer>();
                walker.SetWalking(true, Vector3.zero);
                walker.controller.enabled = false;
                var animator = walker.animator;
                animator.Rebind();
                animator.Play("Idle");
                animator.Update(0f);
                animator.enabled = false;
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                walker.transform.rotation = Quaternion.Euler(faceUp ? -90f : 90f, 0f, 0f);
                walker.transform.position += Vector3.up * .2f - hips.position;
                var landingHead = head.position;
                var rig = new WalkerRagdoll(walker, Vector3.zero, hips.position);
                rig.ApplyPose();
                var motion = new PedestrianGetUp(walker, rig, Vector3.zero);
                Assert.That(Vector3.Distance(head.position, landingHead), Is.LessThan(.03f));
                motion.Advance(.72f);
                float lean = Vector3.Dot(head.position - hips.position, walker.transform.forward);
                Assert.That(faceUp ? -lean : lean, Is.GreaterThan(.04f));
                float seatedHeight = hips.position.y;
                Assert.That(motion.Advance(1.7f), Is.True);
                motion.Finish();
                Assert.That(hips.position.y - seatedHeight, Is.GreaterThan(.3f));
                Assert.That(animator.enabled);
            }
            finally { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene); }
        }

        [Test]
        public void ElbowsAndKneesStopAtExtensionAndFlexion()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.RagdollPath);
            var walker=Object.FindFirstObjectByType<WalkingPlayer>();
            var originalMode=Physics.simulationMode;
            try
            {
                Physics.simulationMode=SimulationMode.Script;
                walker.SetWalking(true,Vector3.up*100);
                walker.animator.Rebind();
                walker.animator.SetFloat("Speed",1);
                for(int i=0;i<23;i++) walker.animator.Update(.02f);
                walker.controller.enabled=false;
                walker.animator.enabled=false;
                var rig=new WalkerRagdoll(walker,Vector3.zero,walker.transform.position);
                var bodies=walker.GetComponentsInChildren<Rigidbody>();
                foreach(var b in bodies) { b.isKinematic=true; b.detectCollisions=false; }
                var hinges=walker.GetComponentsInChildren<HingeJoint>();
                Assert.That(hinges.Length,Is.EqualTo(4));
                foreach(var h in hinges)
                {
                    var body=h.GetComponent<Rigidbody>(); body.isKinematic=false; body.useGravity=false;
                    var parent=h.connectedBody.transform;
                    var axis=h.transform.TransformDirection(h.axis);
                    float angle=Vector3.SignedAngle(parent.up,h.transform.up,axis);
                    Assert.That(angle,Is.EqualTo(-h.limits.min).Within(.5f));
                    foreach(var sign in new[]{-1,1})
                    {
                        for(int i=0;i<120;i++)
                        {
                            body.AddTorque(axis*(sign*12),ForceMode.Acceleration);
                            Physics.Simulate(.02f);
                        }
                        float bend=Vector3.SignedAngle(parent.up,h.transform.up,axis);
                        float expected=sign<0?0:h.limits.max-h.limits.min;
                        Assert.That(bend,Is.EqualTo(expected).Within(5),h.name+" sign "+sign+" hinge "+h.angle);
                    }
                    body.isKinematic=true;
                }
                rig.Restore();
            }
            finally { Physics.simulationMode=originalMode; EditorSceneManager.NewScene(NewSceneSetup.EmptyScene); }
        }
    }
}
