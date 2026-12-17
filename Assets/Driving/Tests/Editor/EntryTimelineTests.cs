using System;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using System.Linq;
namespace Driving.Tests {
 public class EntryTimelineTests {
  [Test] public void EntryLocksMovementAndUsesDoorTimelineUntilClipEnds() {
   var carObject=new GameObject("Test car"); var driverObject=new GameObject("Test driver"); var playerObject=new GameObject("Test walker");
   var camera=UnityEngine.Object.FindFirstObjectByType<TopDownCamera>();
   var cameraObject=camera ? null : new GameObject("Test camera");
   if(!camera) camera=cameraObject.AddComponent<TopDownCamera>();
   var oldTarget=camera.target; var oldBody=camera.targetBody;
   try {
    var car=carObject.AddComponent<VehicleController>(); car.body=car.GetComponent<Rigidbody>(); car.body.useGravity=false;
    var panels=carObject.AddComponent<VehicleInteractions>(); panels.panels=new Transform[2];
    for(int i=0;i<2;i++) { var door=new GameObject("door").transform; door.SetParent(carObject.transform); door.localPosition=new Vector3(i==0?-.73f:.73f,.68f,.92f); panels.panels[i]=door; }
    var walker=playerObject.AddComponent<WalkingPlayer>(); walker.animator=playerObject.AddComponent<Animator>();
    walker.animator.avatar=AssetDatabase.LoadAllAssetsAtPath("Assets/Driving/Models/TripoHero/Hero.fbx").OfType<Avatar>().FirstOrDefault(a=>a.isValid&&a.isHuman);
    walker.animator.runtimeAnimatorController=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Driving/Models/TripoHero/Hero.controller");
    walker.SetWalking(true,new Vector3(-2,0,.47f)); walker.animator.Rebind();
    var input=driverObject.AddComponent<VehicleInput>(); input.useImportedCarEntry=false; input.walker=walker; input.vehicles=new[]{car};
    camera.target=walker.transform; camera.targetBody=null;
    typeof(TopDownCamera).GetMethod("Start",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(camera,null);
    float walkingScale=camera.HeightScale;
    camera.targetBody=car.body; float drivingScale=camera.HeightScale; camera.targetBody=null;
    Assert.That(input.BeginEnterNearestVehicle(),Is.True); Assert.That(walker.ControlsLocked,Is.True);
    Assert.That(walker.animator.speed,Is.EqualTo(6f));
    Assert.That(camera.HeightScale,Is.EqualTo(walkingScale));
    Assert.That(walker.controller.enabled,Is.False,"The character must not push the car during entry.");
    Assert.That(camera.target,Is.EqualTo(car.transform)); Assert.That(camera.targetBody,Is.EqualTo(car.body));
    typeof(VehicleInput).GetMethod("CancelAccess",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(input,new object[] { false });
    Assert.That(walker.animator.speed,Is.EqualTo(1f));
    Assert.That(walker.controller.enabled,Is.True,"Cancel must restore collision.");
    Assert.That(walker.ControlsLocked,Is.False); Assert.That(camera.target,Is.EqualTo(walker.transform));
    Assert.That(input.BeginEnterNearestVehicle(),Is.True); Assert.That(walker.controller.enabled,Is.False);
    var start=walker.transform.position; walker.Move(Vector2.up,1); Assert.That(walker.transform.position,Is.EqualTo(start));
    var clip=walker.animator.runtimeAnimatorController.animationClips.First(c=>c.name=="car");
    input.AdvanceDoorTransition(37f/(6f*clip.frameRate)); Assert.That(Vector3.Distance(start,walker.transform.position),Is.EqualTo(.3f).Within(.01f));
    var atDoor=walker.transform.position;
    Assert.That(car.transform.InverseTransformPoint(atDoor).x,Is.EqualTo(-.87f).Within(.01f));
    Assert.That(car.transform.InverseTransformPoint(atDoor).z,Is.EqualTo(-.20f).Within(.01f));
    input.AdvanceDoorTransition(13f/(6f*clip.frameRate)); Assert.That(Vector3.Distance(atDoor,walker.transform.position),Is.LessThan(.001f));
    input.AdvanceDoorTransition(44f/(6f*clip.frameRate)); Assert.That(Quaternion.Angle(Quaternion.identity,panels.panels[0].localRotation),Is.EqualTo(58).Within(.1f));
    input.AdvanceDoorTransition(24f/(6f*clip.frameRate));
    Assert.That(car.transform.InverseTransformDirection(walker.transform.forward).z,Is.GreaterThan(.99f));
    var seatPosition=car.transform.InverseTransformPoint(walker.transform.position);
    Assert.That(seatPosition.y,Is.EqualTo(-.3f).Within(.01f));
    Assert.That(seatPosition.z,Is.EqualTo(.27f).Within(.01f));
    input.AdvanceDoorTransition(95f/(6f*clip.frameRate)); Assert.That(Quaternion.Angle(Quaternion.identity,panels.panels[0].localRotation),Is.LessThan(.1f));
    Assert.That(input.vehicle,Is.Null); Assert.That(camera.HeightScale,Is.EqualTo(walkingScale)); input.AdvanceDoorTransition((clip.length-213f/clip.frameRate)/6f+.0001f);
    Assert.That(walker.animator.speed,Is.EqualTo(1f));
    Assert.That(camera.HeightScale,Is.EqualTo(drivingScale).Within(.001f));
    Assert.That(input.vehicle,Is.SameAs(car)); Assert.That(walker.IsWalking,Is.False); Assert.That(input.IsTransitioning,Is.False);
   } finally { camera.target=oldTarget; camera.targetBody=oldBody; if(cameraObject) UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(driverObject); UnityEngine.Object.DestroyImmediate(playerObject); UnityEngine.Object.DestroyImmediate(carObject); }
  }
  [Test] public void FootLiftOnlyAppliesTowardTheEndOfEntry() {
   var type=typeof(VehicleInput).Assembly.GetType("Driving.EntryFootLift");
   Assert.That(type,Is.Not.Null,"Entry needs a foot adjustment.");
   var method=typeof(EntryTimeline).GetMethod("FootLift"); Assert.That(method,Is.Not.Null);
   Assert.That((float)method.Invoke(null,new object[]{140f}),Is.Zero);
   Assert.That((float)method.Invoke(null,new object[]{200f}),Is.EqualTo(1f).Within(.001f));
   var controller=AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>("Assets/Driving/Models/TripoHero/Hero.controller");
   Assert.That(controller.layers[0].iKPass,Is.True,"Foot IK must be enabled on the animator layer.");
  }
  [Test] public void EntryAnimationDoesNotStartAtRightDoor() {
   var carObject=new GameObject("Test car"); var driverObject=new GameObject("Test driver"); var playerObject=new GameObject("Test walker");
   try {
    var car=carObject.AddComponent<VehicleController>(); car.body=car.GetComponent<Rigidbody>();
    var panels=carObject.AddComponent<VehicleInteractions>(); panels.panels=new Transform[2];
    for(int i=0;i<2;i++) { var door=new GameObject("door").transform; door.SetParent(carObject.transform); panels.panels[i]=door; }
    var walker=playerObject.AddComponent<WalkingPlayer>(); walker.SetWalking(true,new Vector3(2,0,0));
    var input=driverObject.AddComponent<VehicleInput>(); input.walker=walker; input.vehicles=new[]{car};
    Assert.That(input.BeginEnterNearestVehicle(),Is.False); Assert.That(input.IsTransitioning,Is.False);
    Assert.That(input.Hint,Does.Contain("левой"));
   } finally { UnityEngine.Object.DestroyImmediate(driverObject); UnityEngine.Object.DestroyImmediate(playerObject); UnityEngine.Object.DestroyImmediate(carObject); }
  }
  [Test] public void EntryTimelineMatchesRequestedFrames() {
   var type=typeof(VehicleInput).Assembly.GetType("Driving.EntryTimeline");
   Assert.That(type,Is.Not.Null,"Entry timeline must drive the door and player from the clip frame.");
   var approach=type.GetMethod("Approach"); var turn=type.GetMethod("Turn"); var seat=type.GetMethod("Seat"); var door=type.GetMethod("Door");
   Func<System.Reflection.MethodInfo,float,float> at=(m,f)=>(float)m.Invoke(null,new object[]{f});
   Assert.That(at(approach,24),Is.EqualTo(0).Within(.001)); Assert.That(at(approach,37),Is.EqualTo(1).Within(.001));
   Assert.That(seat,Is.Not.Null); Assert.That(at(seat,90),Is.EqualTo(0).Within(.001)); Assert.That(at(seat,118),Is.EqualTo(1).Within(.001));
   Assert.That(at(turn,65),Is.EqualTo(0).Within(.001)); Assert.That(at(turn,95),Is.EqualTo(1).Within(.001));
   Assert.That(at(door,37),Is.EqualTo(0).Within(.001)); Assert.That(at(door,50),Is.EqualTo(1).Within(.001));
   Assert.That(at(door,190),Is.EqualTo(1).Within(.001)); Assert.That(at(door,213),Is.EqualTo(0).Within(.001));
  }
 }
}
