using System.Linq;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using UnityEditor;
namespace Driving.Tests
{
    public class HeroAnimationTests
    {
        [Test]
        public void RunStartsGentlyThenReachesFullSpeedAndResetsOnStop()
        {
            var player = new GameObject("Gradual run test");
            try
            {
                var walker = player.AddComponent<WalkingPlayer>();
                walker.SetWalking(true, new Vector3(0, 100, 0));
                walker.Move(Vector2.up, .1f, true);
                float initialSpeed = player.transform.position.z / .1f;
                Assert.That(initialSpeed, Is.GreaterThan(walker.walkSpeed).And.LessThan(walker.runSpeed));
                for (int i = 0; i < 15; i++) walker.Move(Vector2.up, .1f, true);
                float before = player.transform.position.z;
                walker.Move(Vector2.up, .1f, true);
                Assert.That((player.transform.position.z - before) / .1f, Is.EqualTo(walker.runSpeed).Within(.01f));
                walker.Move(Vector2.zero, .1f, true);
                before = player.transform.position.z;
                walker.Move(Vector2.up, .1f, true);
                Assert.That((player.transform.position.z - before) / .1f,
                    Is.EqualTo(initialSpeed).Within(.01f), "Stopping must reset the run-up.");
            }
            finally { Object.DestroyImmediate(player); }
        }

        [Test]
        public void RunBlendsNewHumanoidJogIntoExistingFastRun()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var clip = AssetDatabase.LoadAllAssetsAtPath(folder + "Running.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.humanMotion && clip.isLooping, Is.True);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(folder + "Hero.controller");
            var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == "Run").state;
            var tree = state.motion as BlendTree;
            Assert.That(tree, Is.Not.Null, "Run needs a continuous jog-to-sprint blend.");
            Assert.That(tree.children.First().motion, Is.EqualTo(clip));
            Assert.That(AssetDatabase.GetAssetPath(tree.children.Last().motion), Is.EqualTo(folder + "Fast Run.fbx"));
            Assert.That(tree.children.Select(c => c.threshold), Is.EqualTo(new[] { 0f, 1f }));
        }

        [Test]
        public void AnimationHoldsLightRunBeforeSprintAndClearsWhenControlsLock()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var animator = hero.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                var walker = hero.AddComponent<WalkingPlayer>();
                walker.animator = animator;
                walker.SetWalking(true, Vector3.up * 100);
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .3f, true);
                Assert.That(animator.GetFloat("RunBlend"), Is.Zero);
                Assert.That(animator.GetBool("Running"), Is.True);
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .3f, true);
                Assert.That(animator.GetFloat("RunBlend"), Is.InRange(.1f, .9f));
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .6f, true);
                Assert.That(animator.GetFloat("RunBlend"), Is.EqualTo(1).Within(.001f));
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .1f, false);
                Assert.That(animator.GetFloat("RunBlend"), Is.InRange(.1f, .9f));
                walker.SetControlsLocked(true);
                Assert.That(animator.GetBool("Running"), Is.False);
                Assert.That(animator.GetFloat("RunBlend"), Is.Zero);
                Assert.That(animator.GetFloat("Speed"), Is.Zero);
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [TestCase(0f)]
        [TestCase(.5f)]
        [TestCase(1f)]
        public void HeldRunFinishesTransitionAndKeepsLegsAnimating(float blend)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var animator = hero.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                animator.Rebind();
                animator.SetFloat("Speed", 1f);
                for (int i = 0; i < 30; i++) animator.Update(1f / 60);
                animator.SetFloat("RunBlend", blend);
                animator.SetBool("Running", true);
                for (int i = 0; i < 90; i++) animator.Update(1f / 60);
                Assert.That(animator.IsInTransition(0), Is.False, "Held run must finish the walk-to-run transition.");
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.GreaterThan(1f), "Run playback must advance beyond its first cycle.");
                var leg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                var pose = leg.localRotation;
                for (int i = 0; i < 10; i++) animator.Update(1f / 60);
                Assert.That(Quaternion.Angle(pose, leg.localRotation), Is.GreaterThan(2f), "The leg must keep moving while run is held.");
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [TestCase(7, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, -.41f, -.55f, .73f)]
        [TestCase(14, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, .19f, -.57f, .80f)]
        public void FastRunRetainsSourceFootDirectionAtSupport(int frame, HumanBodyBones ankle,
            HumanBodyBones toes, float x, float y, float z)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var animator = hero.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                animator.Rebind();
                animator.SetBool("Running", true);
                animator.SetFloat("RunBlend", 1f);
                animator.Play("Run", 0, frame / 16f);
                animator.Update(0f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True);
                var direction = animator.GetBoneTransform(toes).position - animator.GetBoneTransform(ankle).position;
                // Reference directions sampled from the original FBX before humanoid conversion.
                Assert.That(Vector3.Angle(hero.transform.InverseTransformDirection(direction), new Vector3(x, y, z)),
                    Is.LessThan(18f));
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [Test]
        public void KeyboardMoveAcceleratesWhileShiftIsHeldAndReturnsToWalking()
        {
            var player = new GameObject("Keyboard sprint test");
            try
            {
                var walker = player.AddComponent<WalkingPlayer>();
                walker.SetWalking(true, new Vector3(0, 100, 0));
                walker.Move(Vector2.up, .10f, true);
                Assert.That(walker.IsRunning, Is.True);
                Assert.That(player.transform.position.z, Is.GreaterThan(walker.walkSpeed * .10f).And.LessThan(walker.runSpeed * .10f));
                float before = player.transform.position.z;
                walker.Move(Vector2.up, .10f, false);
                Assert.That(walker.IsRunning, Is.False);
                Assert.That(player.transform.position.z - before, Is.InRange(walker.walkSpeed * .10f - .01f, walker.runSpeed * .10f));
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
