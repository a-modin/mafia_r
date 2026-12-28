using NUnit.Framework;
using System.IO;
using UnityEngine;

namespace Driving.Tests
{
    public class CameraTakeTests
    {
        [Test]
        public void SavingAnotherTakePreservesBothRecordings()
        {
            string folder = Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid().ToString("N"));
            try
            {
                var clip = new CameraTake();
                clip.Add(0,Vector3.zero,Quaternion.identity);
                clip.Add(1,Vector3.right,Quaternion.identity);
                clip.Save(folder);
                clip.Add(2,Vector3.up,Quaternion.identity);
                clip.Save(folder);
                var files = Directory.GetFiles(folder, "*.json");
                CollectionAssert.AreEquivalent(new[] {1f,2f},
                    System.Array.ConvertAll(files, file => CameraTake.Read(file).Duration));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder,true);
            }
        }

        [Test]
        public void TrimInterpolatesBothEdgesAndPreservesOriginal()
        {
            var clip = new CameraTake();
            clip.Add(0,Vector3.zero,Quaternion.identity);
            clip.Add(1,Vector3.right,Quaternion.Euler(0,90,0));
            clip.Add(2,Vector3.zero,Quaternion.identity);
            var cut = clip.Trim(.25f,1.5f);
            Assert.That(cut.Duration, Is.EqualTo(1.25f));
            Assert.That(cut.Evaluate(0,1).position.x, Is.EqualTo(.25f).Within(.0001f));
            Assert.That(cut.Evaluate(.75f,0).position.x, Is.EqualTo(1));
            Assert.That(cut.Evaluate(cut.Duration,1).position.x, Is.EqualTo(.5f).Within(.0001f));
            Assert.That(Quaternion.Angle(cut.Evaluate(0,1).rotation,Quaternion.Euler(0,22.5f,0)), Is.LessThan(.1f));
            Assert.That(clip.Duration, Is.EqualTo(2));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => clip.Trim(1,1));
        }

        [Test]
        public void DeleteReloadedFragmentLeavesSourceFile()
        {
            string folder = Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid().ToString("N"));
            try
            {
                var clip = new CameraTake();
                clip.Add(0,Vector3.zero,Quaternion.identity);
                clip.Add(2,Vector3.right,Quaternion.identity);
                clip.Save(folder);
                clip.Trim(.5f,1).Save(folder);
                foreach (string file in Directory.GetFiles(folder, "*.json"))
                {
                    var saved = CameraTake.Read(file);
                    if (saved.Duration == .5f) saved.DeleteFile();
                }
                var files = Directory.GetFiles(folder, "*.json");
                Assert.That(files.Length, Is.EqualTo(1));
                Assert.That(CameraTake.Read(files[0]).Duration, Is.EqualTo(2));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder,true);
            }
        }

        [Test]
        public void SmoothsJitterAcrossAngleWrapWithoutChangingOriginal()
        {
            var take = new CameraTake();
            for (int i = 0; i <= 100; i++)
            {
                bool spike = i == 50;
                take.Add(i * .02f, spike ? Vector3.up : Vector3.zero, Quaternion.Euler(0, spike ? 5 : 355, 0));
            }
            take = JsonUtility.FromJson<CameraTake>(JsonUtility.ToJson(take));
            var pose = take.Evaluate(1, 1);
            Assert.That(pose.position.y, Is.LessThan(.05f));
            Assert.That(Quaternion.Angle(pose.rotation, Quaternion.Euler(0,355,0)), Is.LessThan(.5f));
            Assert.That(take.Evaluate(1,0).position.y, Is.EqualTo(1).Within(.001f));
        }

        [Test]
        public void IrregularFramesKeepTimingAndEndpoints()
        {
            var take = new CameraTake();
            foreach (float time in new[] {0f,.01f,.7f,1.9f,2f})
                take.Add(time, Vector3.right * time, Quaternion.Euler(0, time * 30, 0));
            foreach (float time in new[] {0f,.1f,.8f,1.99f,2f})
            {
                var pose = take.Evaluate(time,1);
                Assert.That(pose.position.x, Is.EqualTo(time).Within(.0001f));
                Assert.That(Quaternion.Angle(pose.rotation, Quaternion.Euler(0,time*30,0)), Is.LessThan(.1f));
            }
        }
    }
}
