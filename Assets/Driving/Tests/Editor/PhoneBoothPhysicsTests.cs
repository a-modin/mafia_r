using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class PhoneBoothPhysicsTests
    {
        static readonly Vector3 Origin = Vector3.up * 100;
        static PhoneBooth Spawn(string resource)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Origin - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(30, 1, 50);
            var obj = Object.Instantiate(Resources.Load<GameObject>(resource), Origin, Quaternion.identity);
            return obj.GetComponent<PhoneBooth>();
        }

        [TestCase(PhoneBooth.Resource, 1.5f)]
        [TestCase(PhoneBooth.Resource, 12f)]
        [TestCase(PhoneBooth.OpenResource, 1.5f)]
        [TestCase(PhoneBooth.OpenResource, 12f)]
        public void ImpactSlowsCar(string resource, float speed)
        {
            var mode = Physics.simulationMode;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var booth = Spawn(resource);
                var body = booth.PreparePhysics();
                var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"), Origin - Vector3.forward * 3.2f,
                    Quaternion.identity).GetComponent<Rigidbody>();
                var control = Object.Instantiate(car, car.position + Vector3.right * 6f, car.rotation);
                control.linearVelocity = car.linearVelocity = Vector3.forward * speed;
                Physics.SyncTransforms();
                for (int i = 0; i < 80 && body.position.z < .001f; i++) Physics.Simulate(.02f);
                for (int i = 0; i < 10; i++) Physics.Simulate(.02f);
                float after = car.linearVelocity.z, free = control.linearVelocity.z;
                for (int i = 0; i < 90; i++) Physics.Simulate(.02f);
                float tilt = Vector3.Angle(booth.transform.up,Vector3.up);
                float shift = Vector3.Distance(body.position,Origin);
                Debug.Log($"{resource} {speed:F1} m/s -> {after:F2} m/s, free {free:F2} m/s, shift {shift:F3} m, tilt {tilt:F1}");
                Assert.That(free, Is.GreaterThan(.1f));
                Assert.That(after, Is.LessThan(free * .72f));
                if (speed < 2)
                {
                    Assert.Less(shift, .25f);
                    Assert.Less(tilt, 5);
                }
                else Assert.Greater(shift, .35f);
            }
            finally
            {
                Physics.simulationMode = mode;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [TestCase(.01f)]
        [TestCase(.02f)]
        public void BumperClosesDoorAgainstFrame(float step)
        {
            var mode = Physics.simulationMode;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var booth = Spawn(PhoneBooth.Resource);
                var body = booth.PreparePhysics();
                booth.SetEditing(false, .55f);
                var joint = booth.hinge.GetComponent<HingeJoint>();
                Assert.IsTrue(joint.useLimits);
                Assert.AreEqual(0f,joint.limits.max);
                var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"), Origin + Vector3.forward * 3.95f,
                    Quaternion.Euler(0,180,0)).GetComponent<Rigidbody>();
                car.linearVelocity = Vector3.back * 4f;
                Physics.SyncTransforms();
                float Angle() => Mathf.DeltaAngle(0, booth.hinge.localEulerAngles.y);
                Assert.AreEqual(-57.2f,Angle(),.01f);
                for (int i = 0; i * step < .4f && Angle() < -33; i++) Physics.Simulate(step);
                Debug.Log($"Bumper angle {Angle():F1}, base travel {Vector3.Distance(body.position,Origin):F3}");
                Assert.Greater(Angle(), -34f);
                Assert.Less(Vector3.Distance(body.position,Origin), .035f);
                float maxAngle = Angle();
                for (int i = 0; i * step < 1f; i++)
                {
                    Physics.Simulate(step);
                    maxAngle = Mathf.Max(maxAngle,Angle());
                }
                Debug.Log($"Bumper stop {maxAngle:F2} degrees");
                Assert.That(maxAngle,Is.InRange(-2f,1f));
                Assert.Less(Vector3.Distance(booth.hinge.TransformPoint(joint.anchor),
                    booth.transform.TransformPoint(joint.connectedAnchor)),.02f);
                Assert.That(Angle(),Is.InRange(-106f,1f));
            }
            finally
            {
                Physics.simulationMode = mode;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [TestCase(PhoneBooth.Resource, 2.421f)]
        [TestCase(PhoneBooth.OpenResource, 2.3925f)]
        public void SnowStaysOnCanopyAndHasCheaperLevels(string resource, float height)
        {
            var obj = Object.Instantiate(Resources.Load<GameObject>(resource),Origin,Quaternion.Euler(0,37,0));
            try
            {
                var snow = obj.AddComponent<CourtyardPropSnow>();
                snow.SetDepth(.001f);
                var thin = snow.CoverMesh.bounds;
                Assert.Greater(thin.min.y,height-.04f);
                Assert.That(thin.max.y,Is.InRange(height,height+.01f));
                snow.SetDepth(BenchSnow.MaxDepth);
                var bounds = snow.CoverMesh.bounds;
                Assert.That(bounds.max.y,Is.InRange(height+.06f,height+.16f));
                Assert.That(bounds.size.x,Is.InRange(.95f,1f));
                var levels = snow.CoverRenderer.GetComponent<LODGroup>().GetLODs();
                var renderers = levels.Select(l=>l.renderers.Single()).ToArray();
                var counts = renderers.Select(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3).ToArray();
                Assert.AreEqual(3,levels.Length);
                Assert.IsTrue(counts[0] > counts[1] && counts[1] > counts[2] && counts[2] <= 24);
                Assert.IsTrue(renderers.All(r=>r.enabled && r.sharedMaterial == snow.CoverRenderer.sharedMaterial));
                snow.SetDepth(0);
                Assert.IsTrue(renderers.All(r=>!r.enabled));
            }
            finally { Object.DestroyImmediate(obj); }
        }

        [UnityTest]
        public IEnumerator HardImpactShedsOneCapUntilPlacementResets()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var booth = Spawn(PhoneBooth.Resource);
            var open = Object.Instantiate(Resources.Load<GameObject>(PhoneBooth.OpenResource),
                Origin + Vector3.right*5,Quaternion.identity).GetComponent<PhoneBooth>();
            foreach (var b in new[]{ booth, open })
                b.SetSnow(b.gameObject.AddComponent<CourtyardPropSnow>(), .085f);
            float start = Time.time;
            while (Time.time-start < .3f) yield return null;
            foreach (var b in new[]{ booth, open })
            {
                Assert.AreEqual(.085f,b.GetComponent<CourtyardPropSnow>().VisibleDepth);
                var bumper = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bumper.transform.position = b.transform.position + new Vector3(0,.52f,-1.45f);
                bumper.transform.localScale = new Vector3(1.7f,.5f,.5f);
                var body = bumper.AddComponent<Rigidbody>();
                body.mass = 1300;
                body.linearVelocity = Vector3.forward * 13f;
            }
            start = Time.time;
            while (Time.time-start < .24f) yield return null;
            var chunks = Object.FindObjectsByType<LampSnowClump>(FindObjectsSortMode.None);
            Assert.AreEqual(8,chunks.Length);
            foreach (var chunk in chunks)
            {
                var mesh = chunk.GetComponent<MeshFilter>().sharedMesh;
                Assert.Less(mesh.vertexCount,250);
                // Each quarter of a canopy is a closed solid with no internal walls.
                Assert.AreEqual(2*mesh.vertexCount-4,mesh.triangles.Length/3);
            }
            foreach (var b in new[]{ booth, open })
            {
                var snow = b.GetComponent<CourtyardPropSnow>();
                Assert.Zero(snow.VisibleDepth);
                b.SetSnow(snow,.04f);
                Assert.Zero(snow.VisibleDepth);
                b.SetEditing(true,0);
                Assert.AreEqual(.04f,snow.VisibleDepth);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator WalkerCanOnlyPushDoorOutwardsAndClickStillWorks()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var booth = Spawn(PhoneBooth.Resource);
            Assert.IsFalse(booth.IsOpen);
            var player = new GameObject("Walker");
            player.transform.position = Origin + new Vector3(.21f,.13f,.89f);
            var controller = player.AddComponent<CharacterController>();
            controller.radius = .17f;
            controller.skinWidth = .02f;
            controller.height = 1.75f;
            controller.center = Vector3.up * .88f;
            var walker = player.AddComponent<WalkingPlayer>();
            walker.controller = controller;
            walker.enabled = false;
            float Angle() => Mathf.DeltaAngle(0, booth.hinge.localEulerAngles.y);
            Physics.SyncTransforms();
            var start = Time.time;
            while (Time.time-start < .65f)
            {
                controller.Move(Vector3.back * Mathf.Min(.06f,1.4f*Time.deltaTime));
                yield return null;
                Assert.AreEqual(0,Angle(),1f,"Outside push must stop at the frame");
            }
            Assert.IsFalse(booth.IsOpen);
            controller.enabled = false;
            player.transform.position = Origin + new Vector3(.16f,.13f,.02f);
            controller.enabled = true;
            Physics.SyncTransforms();
            start = Time.time;
            while (Time.time-start < .65f)
            {
                controller.Move(Vector3.forward * Mathf.Min(.06f,1.4f*Time.deltaTime));
                yield return null;
            }
            Debug.Log($"Inside push {Angle():F1}, base travel {Vector3.Distance(booth.transform.position,Origin):F3}");
            Assert.That(Angle(),Is.InRange(-105f,-10f));
            Assert.Less(Vector3.Distance(booth.transform.position, Origin), .02f);
            player.SetActive(false);
            foreach (bool open in new[]{true,false})
            {
                booth.SetOpen(open);
                start = Time.time;
                while (Time.time-start < 1.4f) yield return null;
                Debug.Log($"Click {open} angle {Angle():F1}");
                Assert.AreEqual(open ? -104 : 0, Angle(), 3f);
                Assert.AreEqual(open,booth.IsOpen);
            }
            yield return new ExitPlayMode();
        }
    }
}
