using NUnit.Framework;
using UnityEngine;
namespace Driving.Tests
{
    public class HeroAnimationTests
    {
        [Test]
        public void KeyboardMoveUsesRunSpeedWhileShiftIsHeldAndReturnsToWalking()
        {
            var player = new GameObject("Keyboard sprint test");
            try
            {
                var walker = player.AddComponent<WalkingPlayer>();
                walker.SetWalking(true, new Vector3(0, 3, 0));
                walker.Move(Vector2.up, .10f, true);
                Assert.That(walker.IsRunning, Is.True);
                Assert.That(player.transform.position.z, Is.EqualTo(walker.runSpeed * .10f).Within(.01f));
                float before = player.transform.position.z;
                walker.Move(Vector2.up, .10f, false);
                Assert.That(walker.IsRunning, Is.False);
                Assert.That(player.transform.position.z - before, Is.EqualTo(walker.walkSpeed * .10f).Within(.01f));
            }
            finally { Object.DestroyImmediate(player); }
        }

        [Test] public void RunningOnlyWhileMovingAndStickHeld()
        {
            var player=new GameObject("Running test player");
            try
            {
                var walker=player.AddComponent<WalkingPlayer>();
                var move=typeof(WalkingPlayer).GetMethod("MoveWithStick",new[]{typeof(Vector2),typeof(Quaternion),typeof(float),typeof(bool)});
                var running=typeof(WalkingPlayer).GetProperty("IsRunning");
                Assert.That(move,Is.Not.Null,"Movement must accept a held run button.");
                Assert.That(running,Is.Not.Null);
                walker.SetWalking(true,Vector3.zero);
                move.Invoke(walker,new object[]{Vector2.up,Quaternion.identity,.2f,false});
                var walkingDistance=player.transform.position.z;
                Assert.That((bool)running.GetValue(walker),Is.False);
                move.Invoke(walker,new object[]{Vector2.up,Quaternion.identity,.2f,true});
                Assert.That((bool)running.GetValue(walker),Is.True);
                Assert.That(player.transform.position.z-walkingDistance,Is.GreaterThan(walkingDistance));
                move.Invoke(walker,new object[]{Vector2.zero,Quaternion.identity,.2f,true});
                Assert.That((bool)running.GetValue(walker),Is.False);
                walker.SetWalking(false,Vector3.zero);
                Assert.That((bool)running.GetValue(walker),Is.False);
            }
            finally { Object.DestroyImmediate(player); }
        }
        [Test] public void WalkingAnimationTracksMovementAndStopsOnExit()
        {
            var player=new GameObject("Animation test player");
            try
            {
                var walker=player.AddComponent<WalkingPlayer>();
                var movement=typeof(WalkingPlayer).GetProperty("MovementAmount");
                Assert.That(movement,Is.Not.Null,"Walking animation must expose its movement amount.");
                walker.SetWalking(true,Vector3.zero);
                walker.Move(Vector2.up,0.1f);
                Assert.That((float)movement.GetValue(walker),Is.EqualTo(1f).Within(0.001f));
                walker.Move(Vector2.right,0.1f);
                Assert.That((float)movement.GetValue(walker),Is.Zero);
                walker.MoveWithStick(Vector2.right*.5f,Quaternion.identity,0.1f);
                Assert.That((float)movement.GetValue(walker),Is.EqualTo(.5f).Within(0.001f));
                walker.SetWalking(false,Vector3.zero);
                Assert.That((float)movement.GetValue(walker),Is.Zero);
            }
            finally { Object.DestroyImmediate(player); }
        }
    }
}
