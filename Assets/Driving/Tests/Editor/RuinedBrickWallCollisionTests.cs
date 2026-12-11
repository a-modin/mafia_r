using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class RuinedBrickWallCollisionTests
    {
        [Test]
        public void BumperHeightHitsMasonryWithoutStoppingAtLooseBricks()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.RuinedBrickWallInstaller.PrefabPath);
            var wall = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                var colliders = wall.GetComponentsInChildren<Collider>();
                Assert.That(colliders, Is.Not.Empty);
                Physics.SyncTransforms();
                var earlyHits = new List<string>();
                int tested = 0;
                foreach (int side in new[] { -1, 1 })
                foreach (float x in new[] { -4.5f, -3.5f, -2.5f, 2f, 2.2f, 2.5f, 3.5f, 4.5f })
                {
                    float masonry = HitDistance(colliders, x, .85f, side);
                    Assert.That(masonry, Is.LessThan(10f), $"The standing wall must remain solid at x={x}, side={side}.");
                    foreach (float height in new[] { .21f, .34f, .55f })
                    {
                        float bumper = HitDistance(colliders, x, height, side);
                        Assert.That(bumper, Is.LessThan(10f), $"The bumper must still hit at x={x}, side={side}.");
                        if (masonry - bumper > .45f)
                            earlyHits.Add($"x={x}, y={height}, side={side}, early by {masonry - bumper:F2} m");
                        tested++;
                    }
                }
                Assert.That(earlyHits, Is.Empty, $"{tested} approaches checked. " + string.Join("; ", earlyHits));
            }
            finally { Object.DestroyImmediate(wall); }
        }

        [Test]
        public void ZhiguliChassisReachesTheStandingWall()
        {
            const string carPath = "Assets/Driving/Models/VAZ2107/VAZ2107 Legacy.prefab";
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(carPath);
            var chassis = car.GetComponent<BoxCollider>();
            var wallAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.RuinedBrickWallInstaller.PrefabPath);
            var wall = (GameObject)PrefabUtility.InstantiatePrefab(wallAsset);
            try
            {
                wall.transform.position = new Vector3(200f, 200f, 200f);
                Physics.SyncTransforms();
                Vector3 start = wall.transform.TransformPoint(new Vector3(2.2f, 0f, 8f) + chassis.center);
                bool hitWall = Physics.BoxCast(start, chassis.size * .5f, Vector3.back,
                    out var hit, Quaternion.identity, 8f);
                Assert.That(hitWall, Is.True);
                Assert.That(hit.collider.transform.IsChildOf(wall.transform), Is.True);
                Assert.That(wall.transform.InverseTransformPoint(hit.point).z, Is.InRange(.35f, 1.15f),
                    "The chassis should contact the near face of the masonry behind the rubble.");
            }
            finally { Object.DestroyImmediate(wall); }
        }

        [Test]
        public void ParkingSceneUsesTheStandingMasonryCollider()
        {
            var scene = EditorSceneManager.OpenPreviewScene(SceneModeSwitch.GamePath);
            try
            {
                var wall = scene.GetRootGameObjects().Single(root => root.name == "Ruined brick wall · parking");
                var colliders = wall.GetComponentsInChildren<Collider>();
                Assert.That(colliders, Has.Length.EqualTo(1));
                Assert.That(colliders[0], Is.SameAs(wall.GetComponent<MeshCollider>()));
                var mesh = ((MeshCollider)colliders[0]).sharedMesh;
                Assert.That(mesh, Is.Not.Null);
                Assert.That(mesh.name, Is.EqualTo("Standing Masonry Collision"));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static float HitDistance(Collider[] colliders, float x, float height, int side)
        {
            var ray = new Ray(new Vector3(x, height, side * 8f), -side * Vector3.forward);
            return colliders.Min(collider => collider.Raycast(ray, out var hit, 16f) ? hit.distance : 16f);
        }
    }
}
