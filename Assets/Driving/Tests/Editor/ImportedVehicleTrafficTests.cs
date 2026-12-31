using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
namespace Driving.Tests
{
    public class ImportedVehicleTrafficTests
    {
        [Test]
        public void PooledTrafficRestoresGrimeWithoutRecapturingOpenPanelPose()
        {
            var root = new GameObject("Traffic finish");
            var paint = new Material(Shader.Find("Driving/Vehicle enamel"));
            try
            {
                var door = new GameObject("Door");
                door.transform.SetParent(root.transform, false);
                var renderer = door.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = paint;
                var grime = root.AddComponent<VehicleGrime>();
                grime.KeepTrafficBindings();
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                var closed = block.GetMatrix("_GrimePanelToCar");
                root.SetActive(false);
                door.transform.localRotation = Quaternion.Euler(0, 40, 0);
                grime.Percent = 42;
                root.SetActive(true);
                renderer.GetPropertyBlock(block);
                Assert.AreEqual(.42f, block.GetFloat("_RoadGrime"), .001f);
                Assert.AreEqual(closed, block.GetMatrix("_GrimePanelToCar"));
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(paint); }
        }

        [Test]
        public void PreparingAStreetCarTwiceKeepsItsDriverAndBody()
        {
            EditorSceneManager.OpenScene("Assets/Driving/Scenes/NewCourtyard.unity");
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>(FindObjectsInactive.Include);
            var ai = editor.TrafficFleet[0].Create(Vector3.zero, Quaternion.identity, null);
            try
            {
                ai.PrepareForStreet();
                var occupant = ai.transform.Find("NPC driver");
                var parts = ai.GetComponentsInChildren<MeshFilter>(true);
                var meshes = System.Array.ConvertAll(parts, part => part.sharedMesh);
                Assert.IsTrue(ai.awaitingFirstTrip);
                Assert.IsFalse(ai.StreetRoute);
                Assert.IsNotNull(occupant);
                Assert.IsNotNull(ai.GetComponent<VehicleLod>());
                ai.PrepareForStreet();
                Assert.AreEqual(occupant, ai.transform.Find("NPC driver"));
                CollectionAssert.AreEqual(meshes, System.Array.ConvertAll(
                    ai.GetComponentsInChildren<MeshFilter>(true), part => part.sharedMesh));
            }
            finally { Object.DestroyImmediate(ai.gameObject); }
        }

        [TestCase("NewCourtyard")]
        [TestCase("DrivingPlayground")]
        public void FleetIncludesBothPatrolCarsAndSeatsOneDriverPerVehicle(string scene)
        {
            EditorSceneManager.OpenScene($"Assets/Driving/Scenes/{scene}.unity");
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>(FindObjectsInactive.Include);
            var fleet = editor.TrafficFleet;
            Assert.That(fleet.Count, Is.EqualTo(10));
            int patrols = 0;
            foreach (var model in fleet)
            {
                Assert.That(model.prefab.GetComponent<ArticulatedBus>(), Is.Null);
                var ai = model.Create(Vector3.zero, Quaternion.identity, null);
                try
                {
                    bool patrol = ai.TryGetComponent<VehiclePaint>(out var paint) && paint.Lightbar;
                    Assert.That(patrol, Is.EqualTo(model.patrol), model.prefab.name);
                    if (patrol) patrols++;
                    void InvokeDriver(string method) =>
                        typeof(TrafficDriver).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ai, null);
                    InvokeDriver("OnEnable");
                    InvokeDriver("Start");
                    var visual = ai.transform.Find("NPC driver");
                    Assert.That(visual, Is.Not.Null, model.prefab.name);
                    Assert.IsNotNull(visual.GetComponentInChildren<CharacterLod>(), model.prefab.name);
                    Assert.That(visual.GetComponentsInChildren<Collider>(), Is.Empty);
                    var rig = visual.GetComponentInChildren<Animator>();
                    if (patrol)
                    {
                        Assert.AreSame(Resources.Load<GameObject>("MilitiaOfficer").GetComponent<WalkingPlayer>().animator.avatar,
                            rig.avatar);
                        var cap = rig.GetComponent<LooseHat>();
                        Assert.IsTrue(cap.hat.IsChildOf(rig.GetBoneTransform(HumanBodyBones.Head)));
                    }
                    var head = ai.transform.InverseTransformPoint(rig.GetBoneTransform(HumanBodyBones.Head).position);
                    Assert.That(head.x, Is.InRange(-1f, -.15f));
                    Assert.That(head.y, Is.InRange(.85f, 1.45f));
                    InvokeDriver("OnDisable");
                    Assert.That(visual.gameObject.activeSelf, Is.False);
                    InvokeDriver("OnEnable");
                    Assert.That(visual.gameObject.activeSelf, Is.True);
                }
                finally { Object.DestroyImmediate(ai.gameObject); }
            }
            Assert.That(patrols, Is.EqualTo(2));
        }

        [Test] public void GroundOriginCarDoesNotBrakeForTheRoadSurface()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            try {
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position=new Vector3(0,-.5f,0); floor.transform.localScale=new Vector3(200,1,200);
                var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab")); root.transform.position=Vector3.up*.08f;
                var car=root.GetComponent<VehicleController>();
                var ai=root.AddComponent<TrafficDriver>(); ai.vehicle=car; ai.cruisingSpeed=40;
                ai.waypoints=new[]{new Vector3(0,0,-10),new Vector3(0,0,60)};
                Physics.SyncTransforms(); ai.DriveStep();
                float demand=(float)typeof(VehicleController).GetField("throttleDemand",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(car);
                Assert.That(demand,Is.GreaterThan(.5f),"A clear road must not register as an obstacle for a ground-origin chassis");
            } finally { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single); }
        }
    }
}
