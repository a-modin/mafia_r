using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class ShellGarageTests
    {
        ShellGarage shell;

        [SetUp]
        public void SetUp()
        {
            shell = Object.Instantiate(Resources.Load<GameObject>("ShellGarage")).GetComponent<ShellGarage>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(shell.gameObject);

        [Test]
        public void WearIsLocalAndRetainsGalvanizedMaterial()
        {
            Assert.That(Resources.Load<Texture2D>("ShellGaragePreview"), Is.Not.Null);
            var material = shell.steel.sharedMaterial;
            Assert.That(material.mainTexture, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            Assert.That(material.GetFloat("_Wear"), Is.EqualTo(ShellGarage.DefaultWear));
            var block = new MaterialPropertyBlock();
            foreach (float wear in new[] { 1f, 0f, .52f })
            {
                shell.SetWear(wear);
                shell.steel.GetPropertyBlock(block);
                Assert.That(block.GetFloat("_Wear"), Is.EqualTo(wear));
                Assert.That(shell.steel.sharedMaterial, Is.SameAs(material));
                Assert.That(material.GetFloat("_Wear"), Is.EqualTo(ShellGarage.DefaultWear));
            }
        }

        [Test]
        public void CurvedSnowCapFollowsShellAfterRotation()
        {
            var bounds = shell.steel.bounds;
            Assert.That(bounds.min.y, Is.EqualTo(0).Within(.01f));
            Assert.That(bounds.size.x, Is.EqualTo(2.6f).Within(.01f));
            Assert.That(bounds.size.y, Is.EqualTo(1.8f).Within(.01f));
            Assert.That(bounds.size.z, Is.EqualTo(4.7f).Within(.01f));
            Assert.That(shell.steel.GetComponent<MeshCollider>().sharedMesh, Is.Not.Null);
            shell.transform.rotation = Quaternion.Euler(0, 76, 0);
            var snow = shell.GetComponent<CourtyardPropSnow>();
            snow.SetDepth(.02f);
            var cover = shell.transform.Find("Снег на объекте").GetComponent<MeshRenderer>();
            var mesh = cover.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(cover.enabled && cover.sharedMaterial, Is.True);
            Assert.That(mesh.bounds.min.y, Is.GreaterThan(.8f));
            Assert.That(mesh.bounds.size.x, Is.InRange(2.48f, 2.6f));
            Assert.That(mesh.bounds.size.z, Is.InRange(4.2f, 4.5f));
            Physics.SyncTransforms();
            var metal = shell.steel.GetComponent<MeshCollider>();
            var centre = mesh.vertices.Take(mesh.vertexCount/2).Where(p => Mathf.Abs(p.x) < .001f);
            int samples = 0;
            foreach (var point in centre)
            {
                if (point.z < -2.3f || point.z > 1.87f) continue;
                var origin = shell.transform.TransformPoint(new Vector3(0, 3, point.z));
                Assert.That(metal.Raycast(new Ray(origin, Vector3.down), out var hit, 3), Is.True);
                Assert.That(point.y - hit.point.y, Is.InRange(-.002f, .16f), $"Cap at z={point.z}");
                samples++;
            }
            Assert.That(samples, Is.GreaterThan(40));
            float light = mesh.bounds.max.y;
            snow.SetDepth(.10f);
            Assert.That(mesh.bounds.max.y, Is.GreaterThan(light + .04f));
            var top = mesh.vertices.Take(mesh.vertexCount/2).ToArray();
            Assert.That(top.Where(p => p.z > 1.8f).Max(p => p.y), Is.LessThan(1.4f));
            Assert.That(top.Where(p => p.z < -2f).Max(p => p.y), Is.LessThan(1.3f));
            Assert.That(top.Where(p => Mathf.Abs(p.z) < .3f && Mathf.Abs(p.x) < 1).Min(p => p.y), Is.GreaterThan(1.84f));
            snow.SetDepth(0);
            Assert.That(cover.enabled, Is.False);
        }
    }
}
