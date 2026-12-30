using System.Collections;
using System.Linq;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Model = Driving.CourtyardObjectEditor.Model;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class CourtyardTyreTests
    {
        [UnityTest]
        public IEnumerator CityRestoresAllFourTyres()
        {
            yield return new EnterPlayMode();
            var key = TestYard.Key;
            PlayerPrefs.DeleteKey(key);
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                var models = new[] { Model.VAZFullTyre, Model.VAZHalfTyre, Model.IkarusFullTyre, Model.IkarusHalfTyre };
                for (int i = 0; i < models.Length; i++)
                {
                    Assert.IsTrue(Resources.Load<Texture2D>(models[i] + "Preview"));
                    editor.Place(models[i], new Vector3(12 + i * 2, 0, 6));
                }
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var restored = Object.FindObjectsByType<CourtyardTyre>(FindObjectsSortMode.None)
                    .OrderBy(t => t.transform.position.x).ToArray();
                Assert.AreEqual(models.Length, restored.Length);
                for (int i = 0; i < models.Length; i++)
                {
                    var collider = restored[i].GetComponent<MeshCollider>();
                    var source = Resources.Load<GameObject>(models[i].ToString()).GetComponentInChildren<MeshCollider>();
                    Assert.AreSame(source.sharedMesh, collider.sharedMesh);
                    Assert.AreEqual(restored[i].transform.parent.position.y, collider.bounds.min.y, .001f);
                }
            }
            finally { PlayerPrefs.DeleteKey(key); }
            yield return new ExitPlayMode();
        }

        [TestCase("VAZ", .302f, .184f, false)]
        [TestCase("Ikarus", .510f, .278f, false)]
        [TestCase("VAZ", .302f, .184f, true)]
        [TestCase("Ikarus", .510f, .278f, true)]
        public void HollowTyreWithIndependentFinish(string model, float radius, float bead, bool full)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Driving/Models/CourtyardTyres/{model} {(full ? "Full" : "Half")} Tyre.prefab");
            var mesh = prefab.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(mesh, prefab.GetComponent<MeshCollider>().sharedMesh);
            Assert.AreEqual(full ? -radius : 0, mesh.bounds.min.y, .0001f);
            Assert.AreEqual(radius, mesh.bounds.max.y, .0001f);
            Assert.AreEqual(2*radius, mesh.bounds.size.z, .0001f);
            foreach (var p in mesh.vertices)
                Assert.GreaterOrEqual(new Vector2(p.y,p.z).magnitude, bead-.0001f);
            var obj = Object.Instantiate(prefab);
            try
            {
                var collider = obj.GetComponent<MeshCollider>();
                Physics.SyncTransforms();
                Assert.IsFalse(collider.Raycast(new Ray(Vector3.left+Vector3.up*.1f,Vector3.right),out _,2));
                Assert.IsTrue(collider.Raycast(new Ray(Vector3.up,Vector3.down),out _,2));
                if (full)
                {
                    for (int i=0; i<72; i++)
                    {
                        var direction = Quaternion.AngleAxis(5*i+2.5f,Vector3.right)*Vector3.up;
                        // Sample the raised tread beside the central groove, stopping before the inner wall.
                        var ray = new Ray(direction + Vector3.right*.02f,-direction);
                        Assert.IsTrue(collider.Raycast(ray,out var hit,1-radius+.003f), $"Span {i}");
                        Assert.AreEqual(1-radius,hit.distance,.003f);
                    }
                }
                var tyre = obj.GetComponent<CourtyardTyre>();
                tyre.snow = .14f;
                tyre.Apply();
                var renderer = obj.GetComponent<MeshRenderer>();
                var props = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(props);
                Assert.AreEqual(.14f, props.GetVector("_Condition").w);
                Assert.AreNotEqual(.14f, prefab.GetComponent<CourtyardTyre>().snow);
                Assert.IsNotNull(renderer.sharedMaterial.GetTexture("_Tread"));
                Assert.IsFalse(ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader));
            }
            finally { Object.DestroyImmediate(obj); }
        }
    }
}
