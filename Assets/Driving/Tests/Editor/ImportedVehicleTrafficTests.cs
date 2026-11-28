using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
namespace Driving.Tests
{
    public class ImportedVehicleTrafficTests
    {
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
