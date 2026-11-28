using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
namespace Driving.Tests {
 public class DeepMotionAnimationTests {
  [Test] public void ImportedAnimationIsHumanoidAndAvailableInHeroController() {
   var assets=AssetDatabase.LoadAllAssetsAtPath("Assets/Driving/Models/DeepMotion/NewCar.fbx");
   var avatar=assets.OfType<Avatar>().FirstOrDefault();
   var clip=assets.OfType<AnimationClip>().FirstOrDefault(c=>!c.name.StartsWith("__preview__"));
   Assert.That(avatar && avatar.isValid && avatar.isHuman,Is.True);
   Assert.That(clip && clip.humanMotion && clip.length>0,Is.True);
   var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Driving/Models/TripoHero/Hero.controller");
   Assert.That(controller.layers[0].stateMachine.states.Any(s=>s.state.name=="EnterCarTest" && s.state.motion==clip),Is.True);
  }
 }
}
