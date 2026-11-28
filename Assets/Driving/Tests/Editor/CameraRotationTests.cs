using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.SceneManagement;
namespace Driving.Tests
{
    public class CameraRotationTests
    {
        TopDownCamera camera;
        Rigidbody car;
        [SetUp] public void Setup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            car=new GameObject("Camera target car").AddComponent<Rigidbody>(); car.useGravity=false;
            camera=new GameObject("Camera").AddComponent<Camera>().gameObject.AddComponent<TopDownCamera>();
            camera.target=car.transform; camera.targetBody=car;
        }
        void StartCamera()=>typeof(TopDownCamera).GetMethod("Start",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(camera,null);
        [TearDown] public void Cleanup()=>EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        [Test] public void CameraGraduallyFollowsCarHeadingWithoutSuddenRotation()
        {
            StartCamera(); car.transform.rotation=Quaternion.Euler(0,90,0);
            camera.FollowStep(0.02f);
            Assert.That(camera.transform.eulerAngles.y,Is.GreaterThan(0).And.LessThan(2));
            float previous=camera.transform.eulerAngles.y;
            for(int i=0;i<49;i++)
            {
                camera.FollowStep(0.02f);
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(previous,camera.transform.eulerAngles.y)),Is.LessThanOrEqualTo(2));
                previous=camera.transform.eulerAngles.y;
            }
            Assert.That(camera.transform.eulerAngles.y,Is.InRange(35f,85f));
            for(int i=0;i<150;i++) camera.FollowStep(0.02f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(camera.transform.eulerAngles.y,90)),Is.LessThan(1));
            Assert.That(camera.transform.eulerAngles.x,Is.EqualTo(60).Within(0.01f));
        }
        [Test] public void CameraTakesShortTurnAcrossNorthAndKeepsHeadingOnFootOrInReverse()
        {
            car.transform.rotation=Quaternion.Euler(0,359,0); StartCamera();
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(camera.transform.eulerAngles.y,359)),Is.LessThan(0.01f));
            car.transform.rotation=Quaternion.Euler(0,1,0); car.linearVelocity=-car.transform.forward*8;
            for(int i=0;i<200;i++) camera.FollowStep(0.02f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(camera.transform.eulerAngles.y,1)),Is.LessThan(0.1f),"Reverse must not flip the camera");
            float last=camera.transform.eulerAngles.y;
            camera.targetBody=null; car.transform.rotation=Quaternion.Euler(0,180,0);
            for(int i=0;i<100;i++) camera.FollowStep(0.02f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(camera.transform.eulerAngles.y,last)),Is.LessThan(0.01f),"Walking should keep a stable camera heading");
        }
    }
}
