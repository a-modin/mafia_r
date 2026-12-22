using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public class GarageDentsTests
    {
        [TestCase("ShellGarage")]
        [TestCase("MetalGarage")]
        public void SliderAddsRepeatableDeformationsAndRestoresOriginal(string id)
        {
            var obj = Object.Instantiate(Resources.Load<GameObject>(id));
            try
            {
                var dents = obj.AddComponent<GarageDents>();
                var filter = obj.GetComponentInChildren<MeshCollider>().GetComponent<MeshFilter>();
                var original = filter.sharedMesh;
                dents.Apply(42,1);
                var mesh = filter.sharedMesh;
                Assert.AreNotSame(original, mesh);
                Assert.AreSame(original, filter.GetComponent<MeshCollider>().sharedMesh);
                Assert.AreEqual(mesh.vertexCount, mesh.uv.Length);
                var first = mesh.vertices;
                var firstIndices = mesh.GetIndexCount(0);
                dents.Apply(42,2);
                var second = mesh.vertices;
                // The second impact bends a broad strip of the opposite wall.
                var scale = filter.transform.localScale;
                var moved = Enumerable.Range(0, first.Length)
                    .Where(i => Vector3.Scale(second[i]-first[i],scale).magnitude > .005f).ToArray();
                Assert.IsNotEmpty(moved);
                float Along(int i) => first[i].y * scale.y;
                Assert.Greater(moved.Max(Along) - moved.Min(Along), .8f);
                Assert.Less(moved.Max(i => Vector3.Scale(second[i]-first[i],scale).magnitude), .07f);
                dents.Apply(42,GarageDents.Maximum);
                Assert.IsFalse(second.SequenceEqual(mesh.vertices));
                Assert.AreSame(mesh, filter.sharedMesh);
                Assert.That(firstIndices, Is.LessThan(mesh.GetIndexCount(0) / 2),
                    "A lightly dented garage should not pay for all possible impacts.");
                dents.Apply(42,1);
                Assert.IsTrue(first.SequenceEqual(mesh.vertices));
                Assert.AreEqual(firstIndices, mesh.GetIndexCount(0));
                Assert.AreSame(original, filter.GetComponent<MeshCollider>().sharedMesh);
                dents.Apply(42,0);
                Assert.AreSame(original, filter.sharedMesh);
                dents.Apply(42,1);
                Assert.IsTrue(first.SequenceEqual(filter.sharedMesh.vertices));
                dents.Apply(43,1);
                Assert.IsFalse(first.SequenceEqual(filter.sharedMesh.vertices));
                dents.Apply(42,1);
                Assert.IsTrue(first.SequenceEqual(filter.sharedMesh.vertices));
            }
            finally { Object.DestroyImmediate(obj); }
        }
    }
}
