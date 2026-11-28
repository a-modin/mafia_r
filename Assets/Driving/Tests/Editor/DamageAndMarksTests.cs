using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;
namespace Driving.Tests
{
    public class DamageAndMarksTests
    {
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
