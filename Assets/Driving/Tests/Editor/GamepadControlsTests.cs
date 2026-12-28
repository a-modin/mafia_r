using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.DualShock.LowLevel;
namespace Driving.Tests
{
    public class GamepadControlsTests : InputTestFixture
    {
        Gamepad pad;
        public override void Setup() { base.Setup(); pad=InputSystem.AddDevice<Gamepad>(); }
        public override void TearDown() { base.TearDown(); }
        object Read()
        {
            var type=typeof(VehicleController).Assembly.GetType("Driving.GamepadControls");
            Assert.That(type,Is.Not.Null,"Missing gamepad input adapter");
            return type.GetMethod("Read").Invoke(null,new object[]{pad});
        }
        T Field<T>(object frame,string name)=>(T)frame.GetType().GetField(name).GetValue(frame);
        void State(GamepadState state) { InputSystem.QueueStateEvent(pad,state); InputSystem.Update(); }
        [Test] public void DisabledCurrentDeviceDoesNotBlockAConnectedPad()
        {
            State(new GamepadState { rightTrigger = 1 });
            var other = InputSystem.AddDevice<Gamepad>();
            InputSystem.DisableDevice(other);
            other.MakeCurrent();
            Assert.IsTrue(GamepadControls.Connected);
            Assert.AreSame(pad, GamepadControls.Active);
        }

        [Test] public void IdleSecondPadDoesNotStealSteeringOrBrakeFromTheTestDrive()
        {
            State(new GamepadState { leftStick = Vector2.right * .65f, rightTrigger = .8f, leftTrigger = .4f }
                .WithButton(GamepadButton.South));
            var other = InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(other, new GamepadState { rightStick = Vector2.up * .02f });
            InputSystem.Update();
            other.MakeCurrent();
            var input = VehicleInput.DrivingControls(GamepadControls.Read(GamepadControls.Active));
            Assert.That(input.throttle, Is.InRange(.7f,.85f));
            Assert.That(input.brake, Is.InRange(.3f,.45f));
            Assert.That(input.steering, Is.InRange(.4f,.9f));
            Assert.IsTrue(input.handbrake);
            Assert.IsFalse(input.digital);
            InputSystem.RemoveDevice(pad);
            Assert.AreSame(other, GamepadControls.Active);
        }

        [Test] public void RightShoulderChangesWeaponOncePerPressOnFoot()
        {
            State(new GamepadState().WithButton(GamepadButton.RightShoulder));
            var frame = GamepadControls.Read(pad);
            Assert.IsTrue(frame.NextWeaponPressed && frame.NextCarPressed);
            Assert.IsFalse(frame.EnterPressed || frame.FirePressed || frame.AttackPressed);
            InputSystem.Update();
            Assert.IsFalse(GamepadControls.Read(pad).NextWeaponPressed);
        }

        [Test] public void CombatAimIsIndependentOfRunningAndPersistsAtRest()
        {
            State(new GamepadState{leftStick=Vector2.left,rightStick=new Vector2(.6f,.6f),rightTrigger=1});
            var frame=GamepadControls.Read(pad);
            Assert.That(frame.Move.x,Is.LessThan(0));
            Assert.That(frame.FireHeld,Is.True);
            Assert.IsTrue(frame.FirePressed);
            InputSystem.Update();
            Assert.IsFalse(GamepadControls.Read(pad).FirePressed);
            float scale=Mathf.Sin(60*Mathf.Deg2Rad);
            var aim=CombatSandbox.StickDirection(frame.Look,Vector3.forward,scale);
            Assert.That(aim.x,Is.GreaterThan(0));
            Assert.That(aim.z*scale,Is.EqualTo(aim.x).Within(.001f));
            State(new GamepadState{leftTrigger=1,leftStick=Vector2.down});
            frame=GamepadControls.Read(pad);
            Assert.That(frame.FireHeld,Is.False);
            Assert.That(CombatSandbox.StickDirection(frame.Look,aim,scale),Is.EqualTo(aim));
        }
        [Test] public void TriggersKeepGasAndBrakeSeparateWhenBothAreHeld()
        {
            State(new GamepadState{rightTrigger=.6f}); Assert.That(Field<float>(Read(),"Throttle"),Is.InRange(.4f,.7f));
            State(new GamepadState{rightTrigger=1,leftTrigger=.7f});
            Assert.That(Field<float>(Read(),"Throttle"),Is.EqualTo(1f));
            Assert.That(Field<float>(Read(),"Brake"),Is.InRange(.6f,.8f));
            State(new GamepadState{leftTrigger=1});
            Assert.That(Field<float>(Read(),"Throttle"),Is.EqualTo(-1f));
            Assert.That(Field<float>(Read(),"Brake"),Is.Zero);
        }
        [Test] public void StickDriftIsIgnoredButSteeringAndLookRemainAnalog()
        {
            State(new GamepadState{leftStick=new Vector2(.02f,0),rightStick=new Vector2(0,.03f)});
            Assert.That(Field<Vector2>(Read(),"Move"),Is.EqualTo(Vector2.zero)); Assert.That(Field<Vector2>(Read(),"Look"),Is.EqualTo(Vector2.zero));
            State(new GamepadState{leftStick=new Vector2(.7f,0),rightStick=new Vector2(-.5f,.4f)});
            Assert.That(Field<Vector2>(Read(),"Move").x,Is.InRange(.4f,.95f)); Assert.That(Field<Vector2>(Read(),"Look").x,Is.LessThan(-.1f));
        }
        [Test] public void CircleLeavesGuardWithoutThrowingAnotherPunch()
        {
            State(new GamepadState().WithButton(GamepadButton.East));
            var frame = GamepadControls.Read(pad);
            Assert.That(frame.LeaveGuardPressed, Is.True);
            Assert.That(frame.AttackPressed, Is.False);
            InputSystem.Update();
            Assert.That(GamepadControls.Read(pad).LeaveGuardPressed, Is.False);
        }
        [Test] public void LeftTriggerKeepsBlockHeldAndReleasesWithoutChangingPedals()
        {
            State(new GamepadState { leftTrigger = 1f });
            Assert.IsTrue(GamepadControls.Read(pad).BlockHeld);
            InputSystem.Update();
            Assert.IsTrue(GamepadControls.Read(pad).BlockHeld);
            Assert.That(GamepadControls.Read(pad).Throttle, Is.EqualTo(-1f));
            State(new GamepadState { leftTrigger = .03f });
            Assert.IsFalse(GamepadControls.Read(pad).BlockHeld);
        }
        [Test] public void SquareAttacksOncePerPress()
        {
            var square = new GamepadState().WithButton(GamepadButton.West);
            State(square);
            Assert.That(GamepadControls.Read(pad).AttackPressed, Is.True);
            InputSystem.Update();
            Assert.That(GamepadControls.Read(pad).AttackPressed, Is.False);
            State(new GamepadState());
            Assert.That(GamepadControls.Read(pad).AttackPressed, Is.False);
            State(square);
            Assert.That(GamepadControls.Read(pad).AttackPressed, Is.True);
        }
        [Test] public void DualSenseL2SwitchesFromCameraToSightAndBack()
        {
            var dualSense = InputSystem.AddDevice<DualSenseGamepadHID>();
            foreach (bool aim in new[] { false, true, true, false })
            {
                InputSystem.QueueStateEvent(dualSense, new DualSenseHIDInputReport {
                    leftStickX = 128, leftStickY = 128, rightStickX = 255, rightStickY = 128,
                    buttons0 = 8, leftTrigger = (byte)(aim ? 255 : 0)
                });
                InputSystem.Update();
                var frame = GamepadControls.Read(dualSense);
                Assert.AreEqual(aim, frame.AimHeld);
                Assert.Greater(frame.Look.x, .95f);
                Assert.AreEqual(aim ? Vector2.zero : frame.Look, frame.CameraLook(frame.AimHeld));
            }
        }

        [Test] public void LeftShoulderRoutesRightStickToCameraOnlyWhileHeld()
        {
            var stick = new GamepadState { rightStick = Vector2.right };
            foreach (bool held in new[] { false, true, true, false })
            {
                State(stick.WithButton(GamepadButton.LeftShoulder, held));
                var frame = GamepadControls.Read(pad);
                Assert.AreEqual(Vector2.right, frame.CameraLook(false));
                Assert.AreEqual(held ? Vector2.right : Vector2.zero, frame.CameraLook(true));
                Assert.AreEqual(held ? Vector2.zero : Vector2.right, frame.PistolLook);
            }
        }
        [Test] public void LeftShoulderDoesNotAttack()
        {
            var shoulder = new GamepadState().WithButton(GamepadButton.LeftShoulder);
            State(shoulder);
            var frame = GamepadControls.Read(pad);
            Assert.IsTrue(frame.PreviousWeaponPressed && frame.CameraLookHeld);
            Assert.IsFalse(frame.EnterPressed || frame.AttackPressed || frame.BlockHeld || frame.NextCarPressed);
            State(default);
            Assert.IsTrue(GamepadControls.Read(pad).PreviousWeaponReleased);
            InputSystem.Update();
            Assert.IsFalse(GamepadControls.Read(pad).PreviousWeaponReleased);
        }
        [Test] public void TriangleIsOnePressAndCrossIsHeldHandbrake()
        {
            State(new GamepadState().WithButton(GamepadButton.North).WithButton(GamepadButton.South));
            Assert.That(Field<bool>(Read(),"EnterPressed"),Is.True); Assert.That(Field<bool>(Read(),"Handbrake"),Is.True);
            InputSystem.Update(); Assert.That(Field<bool>(Read(),"EnterPressed"),Is.False); Assert.That(Field<bool>(Read(),"Handbrake"),Is.True);
        }
        [Test] public void RemovedControllerCannotLeaveThrottleOrButtonsHeld()
        {
            State(new GamepadState{rightTrigger=1}.WithButton(GamepadButton.North));
            InputSystem.RemoveDevice(pad);
            Assert.That(Field<float>(Read(),"Throttle"),Is.Zero); Assert.That(Field<bool>(Read(),"EnterPressed"),Is.False);
        }
        [Test] public void CameraAndVehicleActionsHaveSeparateButtons()
        {
            State(new GamepadState().WithButton(GamepadButton.RightStick).WithButton(GamepadButton.DpadUp).WithButton(GamepadButton.DpadDown).WithButton(GamepadButton.DpadLeft));
            var frame=Read(); Assert.That(Field<bool>(frame,"OrbitPressed"),Is.True); Assert.That(Field<bool>(frame,"LightsPressed"),Is.True);
            Assert.That(Field<bool>(frame,"EnginePressed"),Is.True); Assert.That(Field<bool>(frame,"HazardsPressed"),Is.True); Assert.That(Field<bool>(frame,"EnterPressed"),Is.False);
        }
        [Test] public void CrossIsHeldForRunningAndLeftStickPressDoesNotRun()
        {
            var field=Read().GetType().GetField("RunHeld");
            Assert.That(field,Is.Not.Null,"Run input must be available as a held input.");
            State(new GamepadState().WithButton(GamepadButton.LeftStick));
            Assert.That((bool)field.GetValue(Read()),Is.False);
            State(new GamepadState().WithButton(GamepadButton.South));
            Assert.That((bool)field.GetValue(Read()),Is.True);
            InputSystem.Update(); Assert.That((bool)field.GetValue(Read()),Is.True);
            State(new GamepadState()); Assert.That((bool)field.GetValue(Read()),Is.False);
        }
    }
}
