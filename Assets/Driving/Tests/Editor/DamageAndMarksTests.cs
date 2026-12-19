using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;
namespace Driving.Tests
{
    public class DamageAndMarksTests
    {
        [Test]
        public void AsphaltMarksExpireByLocationEvenWhenTheCarIsInactive()
        {
            var car = new GameObject("Braking car");
            var marks = car.AddComponent<TireMarks>();
            marks.capacity = 4;
            var view = car.AddComponent<Camera>();
            view.transform.SetPositionAndRotation(Vector3.up * 30, Quaternion.Euler(90, 0, 0));
            var planes = GeometryUtility.CalculateFrustumPlanes(view);
            var side = Vector3.right * .1f;
            var far = Vector3.right * 200;
            marks.AddSegment(far, far + Vector3.forward, side, side, 0, 1);
            marks.AddSegment(Vector3.zero, Vector3.forward, side, side, 0, 1);
            var mesh = GameObject.Find("Braking car · tire tracks").GetComponent<MeshFilter>().sharedMesh;
            car.SetActive(false);
            TireMarks.TrimTracks(car.scene, Vector3.zero, planes);
            Assert.AreEqual(0f, mesh.colors[0].a);
            Assert.Greater(mesh.colors[4].a, 0f);
            view.transform.position += far;
            TireMarks.TrimTracks(car.scene, far, GeometryUtility.CalculateFrustumPlanes(view));
            Assert.IsFalse(mesh);
            marks.AddSegment(far, far + Vector3.forward, side, side, 0, 1);
            Assert.IsTrue(GameObject.Find("Braking car · tire tracks"));
        }

        [TearDown] public void Cleanup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        [TestCase(0f,1f,1f,false)]
        [TestCase(35f,0.02f,0f,false)]
        [TestCase(35f,0.5f,0f,true)]
        [TestCase(35f,0.02f,1f,true)]
        public void TireMarksFollowMotionAndSlipOrHardBraking(float speed,float slip,float brake,bool expected)
            => Assert.That(TireMarks.ShouldMark(speed,slip,brake),Is.EqualTo(expected));
        [Test] public void ImpactDentsNearbyBodyAndResetRepairsIt()
        {
            var car=DrivingSceneBuilder.CreateVehicle(new Vector3(0,0.8f,0));
            var damage=car.GetComponent<VehicleDamage>();
            var panel=car.transform.Find("Body").GetComponent<MeshFilter>();
            var before=panel.sharedMesh.vertices.Select(v=>panel.transform.TransformPoint(v)).ToArray();
            var bumper=car.transform.Find("Front bumper");
            damage.ApplyImpact(car.transform.TransformPoint(new Vector3(0,0.1f,2.24f)),Vector3.back,12f);
            Assert.That(bumper.parent,Is.Null,"Strong front impact should detach the bumper.");
            var after=panel.sharedMesh.vertices.Select(v=>panel.transform.TransformPoint(v)).ToArray();
            Assert.That(after.Min(v=>v.z),Is.EqualTo(before.Min(v=>v.z)).Within(0.01f),"Rear must stay intact after a front impact.");
            Assert.That(after.Max(v=>v.z),Is.LessThan(before.Max(v=>v.z)-0.002f));
            car.ResetVehicle();
            Assert.That(bumper.parent,Is.SameAs(car.transform));
            Assert.That(bumper.GetComponent<Rigidbody>(),Is.Null);
            Assert.That(panel.sharedMesh.vertices.Max(v=>panel.transform.TransformPoint(v).z),Is.EqualTo(before.Max(v=>v.z)).Within(0.001f));
        }
        [Test] public void RepeatedImpactsKeepDeformationBounded()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero);
            var damage=car.GetComponent<VehicleDamage>();
            var point=new Vector3(0,0.1f,2.24f);
            damage.ApplyImpact(point,Vector3.back,3f); damage.Restore();
            var panel=car.transform.Find("Body").GetComponent<MeshFilter>();
            var rest=panel.sharedMesh.vertices.Select(v=>panel.transform.TransformPoint(v)).ToArray();
            for(int i=0;i<40;i++) damage.ApplyImpact(point,Vector3.back,25f);
            var deformed=panel.sharedMesh.vertices;
            for(int i=0;i<rest.Length;i++)
                Assert.That(Vector3.Distance(rest[i],panel.transform.TransformPoint(deformed[i])),Is.LessThanOrEqualTo(damage.maximumDent+0.001f));
        }
        [Test] public void HeadlightBreaksInPlaceAndResetReplacesGlass()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero);
            var lamp=car.transform.Find("Headlight"); var lens=lamp.GetComponent<Renderer>();
            var intact=lens.sharedMaterial;
            car.GetComponent<VehicleDamage>().ApplyImpact(lamp.position,Vector3.back,12f);
            Assert.That(lamp.parent,Is.SameAs(car.transform),"Lamp housing must stay attached.");
            Assert.That(lens.sharedMaterial,Is.Not.SameAs(intact),"Broken glass must replace the intact lens.");
            car.ResetVehicle(); Assert.That(lens.sharedMaterial,Is.SameAs(intact));
        }
        [Test] public void FrontLampAndBeamFollowTheirMountUntilItFails()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab);
            var damage = car.GetComponent<VehicleDamage>();
            var lenses = car.GetComponentsInChildren<Renderer>().Where(r => r.name == "Headlight")
                .OrderBy(r => r.transform.position.x).ToArray();
            var beam = car.GetComponentsInChildren<Light>().Where(l => l.name == "Headlight beam")
                .OrderBy(l => l.transform.position.x).First();
            var mount = lenses[0].transform.position;
            var beamRest = beam.transform.position;
            beam.enabled = true;
            var contact = mount + Vector3.down*.49f + Vector3.forward*.12f;
            damage.ApplyImpact(contact, Vector3.back, 4.8f);
            var shift = lenses[0].transform.position - mount;
            Assert.That(shift.z, Is.LessThan(-.001f), "The intact headlight should follow its fender");
            Assert.That(Vector3.Distance(beam.transform.position, beamRest + shift), Is.LessThan(.001f));
            Assert.That(beam.enabled && !damage.IsLampBroken(lenses[0]));
            damage.ApplyImpact(contact, Vector3.back, 17f);
            Assert.That(damage.IsLampBroken(lenses[0]) && !beam.enabled && !lenses[0].enabled);
            Assert.That(lenses[1].enabled && !damage.IsLampBroken(lenses[1]));
            damage.Restore();
            Assert.That(beam.enabled && lenses[0].enabled && !damage.IsLampBroken(lenses[0]));
            Assert.That(Vector3.Distance(lenses[0].transform.position, mount), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(beam.transform.position, beamRest), Is.LessThan(.001f));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void FrontCornerReleasesOnlyTheNearWheelWithRollingSpeed(int index)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab).GetComponent<VehicleController>();
            var damage = car.GetComponent<VehicleDamage>();
            var visual = car.GetComponent<VehicleVisuals>().visuals[index];
            Physics.SyncTransforms();
            var hub = car.transform.InverseTransformPoint(visual.position);
            var hit = hub + new Vector3(0f, .55f, .8f);
            float speed = VehicleDamage.FrontCornerSpeed(hub, hit, 22f);
            Assert.That(damage.WheelReleaseChance(speed, speed), Is.EqualTo(.91f).Within(.001f));
            Assert.That(VehicleDamage.FrontCornerSpeed(hub, hit, 10f), Is.Zero);
            Assert.That(VehicleDamage.FrontCornerSpeed(hub, new Vector3(0, hit.y, hit.z), 22f), Is.Zero);
            Assert.That(VehicleDamage.FrontCornerSpeed(-hub, -hit, 22f), Is.Zero);
            damage.wheelBreakChance = 1f;
            damage.ApplyImpact(car.transform.TransformPoint(hit), -car.transform.forward, 22f);
            Assert.That(car.wheels[index].enabled, Is.False);
            Assert.That(car.wheels.Count(w => w.enabled), Is.EqualTo(3));
            var loose = GameObject.Find(visual.name + " · detached").GetComponent<Rigidbody>();
            float travel = Vector3.Dot(loose.linearVelocity, car.transform.forward);
            Assert.That(travel, Is.GreaterThan(0f));
            Assert.That(Vector3.Dot(loose.linearVelocity, car.transform.right) * hub.x, Is.Positive);
            Assert.That(Vector3.Dot(loose.angularVelocity, car.transform.right) * car.wheels[index].radius,
                Is.EqualTo(travel).Within(.01f));
            damage.Restore();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WheelImpactMovesOrReleasesOnlyTheStruckWheelAndCanBeRepaired(bool detach)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab).GetComponent<VehicleController>();
            var damage = car.GetComponent<VehicleDamage>();
            var visuals = car.GetComponent<VehicleVisuals>().visuals;
            var mount = car.wheels[0];
            var rest = mount.transform.localPosition;
            var otherRest = car.wheels[1].transform.localPosition;
            damage.wheelBreakChance = detach ? 1f : 0f;
            Physics.SyncTransforms();
            car.body.linearVelocity = Vector3.forward * 8f;
            damage.ApplyImpact(visuals[0].position, Vector3.back, 30f);
            Assert.That(car.wheels[1].transform.localPosition, Is.EqualTo(otherRest));
            Assert.That(car.wheels[1].enabled);
            Assert.That(mount.enabled, Is.EqualTo(!detach));
            Assert.That(visuals[0].gameObject.activeSelf, Is.EqualTo(!detach));
            var loose = GameObject.Find(visuals[0].name + " · detached");
            if (detach)
            {
                Assert.That(loose, Is.Not.Null);
                Assert.That(loose.GetComponentInChildren<MeshCollider>().convex);
                var rigid = loose.GetComponent<Rigidbody>();
                Assert.That(rigid.isKinematic, Is.False);
                Assert.That(Vector3.Dot(rigid.linearVelocity, Vector3.forward), Is.GreaterThan(0f));
                var position = rigid.position;
                var simulation = Physics.simulationMode;
                try
                {
                    Physics.simulationMode = SimulationMode.Script;
                    for (int i = 0; i < 8; i++) Physics.Simulate(.02f);
                    Assert.That(Vector3.Distance(rigid.position, position), Is.GreaterThan(.05f));
                }
                finally { Physics.simulationMode = simulation; }
            }
            else Assert.That(mount.transform.localPosition.z, Is.LessThan(rest.z - .1f));
            damage.Restore();
            Assert.That(mount.enabled && visuals[0].gameObject.activeSelf);
            Assert.That(mount.transform.localPosition, Is.EqualTo(rest));
            Assert.That(loose == null);
        }

        [Test] public void ConesMoveUnderImpulse()
        {
            DrivingSceneBuilder.Build();
            var cone=GameObject.Find("Cone"); var body=cone.GetComponent<Rigidbody>();
            Assert.That(body,Is.Not.Null,"Cones must have a dynamic rigidbody.");
            Assert.That(body.isKinematic,Is.False); Assert.That(body.mass,Is.LessThan(5f));
            var mode=Physics.simulationMode; Physics.simulationMode=SimulationMode.Script;
            try
            {
                Physics.SyncTransforms(); var start=body.position;
                body.AddForce(new Vector3(12,2,0),ForceMode.Impulse);
                for(int i=0;i<30;i++) Physics.Simulate(0.02f);
                Assert.That(Vector3.Distance(body.position,start),Is.GreaterThan(0.5f));
                var car=Object.FindFirstObjectByType<VehicleInput>().vehicle;
                for(int i=0;i<80;i++) Physics.Simulate(0.02f);
                var carStart=car.body.position;
                body.position=carStart+Vector3.forward*4f; body.rotation=Quaternion.identity;
                body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
                var coneStart=body.position; Physics.SyncTransforms();
                car.body.linearVelocity=Vector3.forward*9f;
                for(int i=0;i<60;i++) Physics.Simulate(0.02f);
                Assert.That(Vector3.Distance(body.position,coneStart),Is.GreaterThan(1f),"The car must knock the cone away.");
                Assert.That(car.body.position.z-carStart.z,Is.GreaterThan(3f),"A cone must not stop the car.");
            }
            finally { Physics.simulationMode=mode; }
        }
        [Test] public void ParkingNudgeDoesNotDentOrDetachParts()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero);
            var damage=car.GetComponent<VehicleDamage>();
            var bumper=car.transform.Find("Front bumper"); var scale=bumper.localScale;
            damage.ApplyImpact(new Vector3(0,0.1f,2.24f),Vector3.back,0.5f);
            Assert.That(bumper.parent,Is.SameAs(car.transform)); Assert.That(bumper.localScale,Is.EqualTo(scale));
        }
    }
}
