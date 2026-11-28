using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace Driving.Tests
{
    public class VehicleInteractionsTests
    {
        GameObject root; Component interactions; VehicleController car;
        [SetUp] public void Setup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            root=new GameObject("Interaction car"); car=root.AddComponent<VehicleController>(); car.body=root.GetComponent<Rigidbody>(); car.body.useGravity=false;
        }
        [TearDown] public void Cleanup()=>EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        void AddInteractions()
        {
            var type=typeof(VehicleController).Assembly.GetType("Driving.VehicleInteractions");
            Assert.That(type,Is.Not.Null,"Missing vehicle opening/light controls");
            interactions=root.AddComponent(type);
            var panels=new Transform[6];
            for(int i=0;i<6;i++) { panels[i]=new GameObject("Panel "+i).transform; panels[i].SetParent(root.transform); }
            type.GetField("panels").SetValue(interactions,panels);
        }
        object Call(string method,params object[] args)
        {
            var m=interactions.GetType().GetMethod(method); Assert.That(m,Is.Not.Null,"Missing "+method); return m.Invoke(interactions,args);
        }
        [Test] public void DoorsAndLidsAnimateAndCloseExactly()
        {
            AddInteractions(); var panels=(Transform[])interactions.GetType().GetField("panels").GetValue(interactions);
            Call("SetPanelOpen",0,true); Call("SetPanelOpen",4,true); Call("SetPanelOpen",5,true);
            Call("Advance",.15f);
            Assert.That(Quaternion.Angle(Quaternion.identity,panels[0].localRotation),Is.InRange(1f,57f));
            Call("Advance",1f);
            Assert.That((panels[0].rotation*Vector3.back).x,Is.LessThan(-.5f),"Left door opens outward");
            Assert.That((panels[4].rotation*Vector3.back).y,Is.GreaterThan(.5f),"Hood opens up");
            Assert.That((panels[5].rotation*Vector3.back).y,Is.GreaterThan(.5f),"Trunk opens up");
            Call("CloseAll"); Call("Advance",1f);
            foreach(var panel in panels) Assert.That(Quaternion.Angle(Quaternion.identity,panel.localRotation),Is.LessThan(.001f));
        }
        [Test] public void HeadlightsOfferAutoOnOffAndHazardsBlinkWithEngineOff()
        {
            AddInteractions();
            Assert.That(Call("ResolveHeadlights",false),Is.False); Assert.That(Call("ResolveHeadlights",true),Is.True);
            Call("CycleHeadlights"); Assert.That(Call("ResolveHeadlights",false),Is.True);
            Call("CycleHeadlights"); Assert.That(Call("ResolveHeadlights",true),Is.False);
            Call("CycleHeadlights"); Assert.That(Call("ResolveHeadlights",true),Is.True);
            Call("SetHazards",true); Call("Advance",.1f); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.True);
            Call("Advance",.5f); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.False);
            Call("Advance",.5f); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.True);
            Call("SetHazards",false); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.False);
        }
        [Test] public void EngineOffStopsTorqueAndSmokeButPreservesBraking()
        {
            var engine=typeof(VehicleController).GetMethod("SetEngineRunning"); Assert.That(engine,Is.Not.Null,"Missing engine switch");
            car.wheels=new WheelCollider[4];
            for(int i=0;i<4;i++) { var w=new GameObject("wheel").AddComponent<WheelCollider>(); w.transform.SetParent(root.transform); car.wheels[i]=w; }
            var effect=root.AddComponent<VehicleEffects>(); effect.vehicle=car;
            effect.exhaust=new GameObject("Exhaust").AddComponent<ParticleSystem>(); effect.exhaust.transform.SetParent(root.transform);
            var tick=typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.Instance|BindingFlags.NonPublic);
            car.SetInput(1,0,false); tick.Invoke(car,null); Assert.That(car.wheels[2].motorTorque,Is.GreaterThan(0));
            engine.Invoke(car,new object[]{false}); tick.Invoke(car,null); effect.UpdateEffects(.1f);
            Assert.That(car.wheels[2].motorTorque,Is.Zero); Assert.That(effect.exhaust.emission.rateOverTime.constant,Is.Zero);
            car.body.linearVelocity=Vector3.forward*5; car.SetInput(-1,0,false); tick.Invoke(car,null);
            Assert.That(car.BrakeAmount,Is.GreaterThan(.9f)); Assert.That(car.wheels[0].brakeTorque,Is.GreaterThan(0));
            engine.Invoke(car,new object[]{true}); car.body.linearVelocity=Vector3.zero; car.SetInput(1,0,false); tick.Invoke(car,null); effect.UpdateEffects(.1f);
            Assert.That(car.wheels[2].motorTorque,Is.GreaterThan(0)); Assert.That(effect.exhaust.emission.rateOverTime.constant,Is.GreaterThan(0));
        }
        [Test] public void EntryAndExitWaitForDoorBeforeTransferringPlayer()
        {
            AddInteractions();
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position=Vector3.down*.5f; floor.transform.localScale=new Vector3(40,1,40);
            var driver=new GameObject("Driver").AddComponent<VehicleInput>(); driver.vehicle=car; driver.vehicles=new[]{car};
            driver.walker=new GameObject("Hero").AddComponent<WalkingPlayer>(); driver.walker.SetWalking(false,Vector3.zero);
            Physics.SyncTransforms();
            var exit=typeof(VehicleInput).GetMethod("BeginExitVehicle"); var enter=typeof(VehicleInput).GetMethod("BeginEnterNearestVehicle");
            var step=typeof(VehicleInput).GetMethod("AdvanceDoorTransition");
            Assert.That(exit,Is.Not.Null); Assert.That(enter,Is.Not.Null); Assert.That(step,Is.Not.Null);
            Assert.That(exit.Invoke(driver,null),Is.True); Assert.That(driver.vehicle,Is.SameAs(car));
            Assert.That(exit.Invoke(driver,null),Is.False,"Ignore repeated E while opening");
            Call("Advance",.2f); step.Invoke(driver,new object[]{.2f}); Assert.That(driver.vehicle,Is.SameAs(car));
            Call("Advance",.25f); step.Invoke(driver,new object[]{.25f}); Assert.That(driver.vehicle,Is.Null); Assert.That(driver.walker.IsWalking,Is.True);
            step.Invoke(driver,new object[]{.3f}); Call("Advance",.4f); step.Invoke(driver,new object[]{.4f});
            Assert.That(enter.Invoke(driver,null),Is.True); Assert.That(driver.vehicle,Is.Null);
            Call("Advance",.45f); step.Invoke(driver,new object[]{.45f}); Assert.That(driver.vehicle,Is.SameAs(car)); Assert.That(driver.walker.IsWalking,Is.False);
            step.Invoke(driver,new object[]{.3f}); Call("Advance",.4f); step.Invoke(driver,new object[]{.4f});
            Assert.That(Call("IsPanelOpen",0),Is.False);
        }
        [Test] public void SideWindowsLowerAndRestoreTheirOriginalPosition()
        {
            AddInteractions(); var pane=new GameObject("Window").transform; pane.SetParent(root.transform); pane.localPosition=Vector3.up*1.2f;
            interactions.GetType().GetField("windows").SetValue(interactions,new[]{pane});
            Call("SetWindowsOpen",true); Call("Advance",.2f);
            Assert.That(pane.localPosition.y,Is.LessThan(1.2f).And.GreaterThan(.85f));
            Call("Advance",1f); Assert.That(pane.localPosition.y,Is.EqualTo(.86f).Within(.01f));
            Call("CloseAll"); Call("Advance",1f); Assert.That(pane.localPosition.y,Is.EqualTo(1.2f).Within(.001f));
        }
    }
}
