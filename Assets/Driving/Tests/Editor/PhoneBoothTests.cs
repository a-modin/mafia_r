using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class PhoneBoothTests
    {
        static PhoneBooth Spawn()
        {
            var obj = Object.Instantiate(Resources.Load<GameObject>(PhoneBooth.Resource),
                new Vector3(80,100,60), Quaternion.Euler(0,37,0));
            Physics.SyncTransforms();
            return obj.GetComponent<PhoneBooth>();
        }

        [Test]
        public void AerialViewsKeepSimplifiedPhoneAndSharePaneState()
        {
            var booth = Spawn();
            try
            {
                var levels = booth.GetComponent<LODGroup>().GetLODs();
                Assert.AreEqual(4,levels.Length);
                var cam = new GameObject("Overhead").AddComponent<Camera>();
                cam.transform.SetParent(booth.transform);
                cam.enabled = false;
                cam.orthographic = true;
                var wire = SceneMeshView.For(cam);
                float[] spans = {3,6,20,80};
                int[] limits = {25000,1900,870,590};
                var panes = booth.GetComponentsInChildren<BoothPane>();
                Assert.AreEqual(8,panes.Length);
                for (int i=0;i<levels.Length;i++)
                {
                    var set = levels[i].renderers;
                    int Count(Renderer r) => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3;
                    Assert.LessOrEqual(set.Sum(Count),limits[i]);
                    Assert.IsFalse(set.SelectMany(r => r.sharedMaterials).Any(m => !m || ShaderUtil.ShaderHasError(m.shader)));
                    var phones = set.Where(r => r.name.StartsWith("Phone")).ToArray();
                    if (i==0) Assert.AreEqual(9728,Count(phones.Single()));
                    else
                    {
                        Assert.AreSame(booth.transform.Find("Phone1").GetComponent<Renderer>(), phones.Single());
                        Assert.Less(Count(phones.Single()),550);
                    }
                    if (i<3) foreach (var pane in panes) CollectionAssert.Contains(set,pane.GetComponent<Renderer>());
                    cam.orthographicSize = spans[i]*QualitySettings.lodBias*.5f;
                    wire.ScanLevels();
                    var actual = booth.GetComponentsInChildren<MeshRenderer>().Where(r=>wire.SelectedForCamera(r,cam));
                    CollectionAssert.AreEquivalent(levels[Mathf.Max(i,QualitySettings.maximumLODLevel)].renderers,actual);
                }
            }
            finally { Object.DestroyImmediate(booth.gameObject); }
        }

        [Test]
        public void ShotsPassThroughBothPanesAndHingeMovesTheCollider()
        {
            var booth = Spawn();
            var trace = new BulletTrace();
            var marks = new BulletMarks(trace);
            var shooter = new GameObject("Shooter");
            try
            {
                var t = booth.transform;
                var ray = new Ray(t.TransformPoint(.237f,1.58f,1.2f),-t.forward);
                var hits = trace.Sweep(ray,2.4f,shooter.transform);
                Assert.AreEqual(2,hits.Count);
                var pane = hits[0].Target.GetComponent<BoothPane>();
                var view = pane.GetComponent<Renderer>();
                Assert.AreEqual("Glass_0_Upper",view.name);
                Assert.AreEqual("Glass_2_Upper",hits[1].Target.name);
                for (int i=1;i<=5;i++)
                {
                    marks.Place(hits[0].hit,ray.direction,out var kind,0,null);
                    Assert.AreEqual(BulletSurface.Kind.Glass,kind);
                    Assert.AreEqual(i==5,pane.enabled);
                }
                var properties = new MaterialPropertyBlock();
                view.GetPropertyBlock(properties,0);
                Assert.Positive(properties.GetVector("_FractureState").y);
                Assert.IsFalse(PaneFracture.Retained(view));
                pane.Advance(.18f);
                Assert.IsTrue(view.enabled);
                booth.Toggle(pane.transform);
                booth.Advance(.5f);
                pane.Advance(.02f);
                Assert.IsFalse(view.enabled || pane.GetComponent<Collider>().enabled);
                Assert.AreEqual(7,booth.GetComponentsInChildren<BoothPane>().Count(p=>p.GetComponent<Renderer>().enabled));
                booth.Advance(1);
                Physics.SyncTransforms();
                Assert.That(t.InverseTransformPoint(pane.transform.position).z,Is.GreaterThan(.85f));
                var lower = new Ray(t.TransformPoint(0,.7f,1.2f),-t.forward);
                Assert.IsFalse(Physics.Raycast(lower,.96f));
                booth.SetOpen(false);
                booth.Advance(1);
                Physics.SyncTransforms();
                Assert.IsTrue(Physics.Raycast(lower,out var hit,.96f));
                Assert.AreEqual("Glass_0_Lower",hit.collider.name);
                Assert.AreEqual("Glass_2_Upper",trace.Sweep(ray,2.4f,shooter.transform).Single().Target.name);
            }
            finally
            {
                marks.Dispose();
                trace.Dispose();
                Object.DestroyImmediate(shooter);
                Object.DestroyImmediate(booth.gameObject);
            }
        }

        [Test]
        public void OpenShelterHasTwoIndependentWindowsAndNoFrontCollider()
        {
            var prefab = Resources.Load<GameObject>(PhoneBooth.OpenResource);
            var original = Resources.Load<GameObject>(PhoneBooth.Resource);
            var obj = Object.Instantiate(prefab, new Vector3(80,100,60), Quaternion.Euler(0,37,0));
            try
            {
                var t = obj.transform;
                var booth = obj.GetComponent<PhoneBooth>();
                Assert.IsFalse(booth.HasDoor);
                booth.SetOpen(true);
                Assert.IsFalse(booth.IsOpen);
                var lods = obj.GetComponent<LODGroup>().GetLODs();
                Assert.AreEqual(4,lods.Length);
                int[] limits = {22000,1100,720,600};
                for (int i=0; i<4; i++)
                {
                    var set = lods[i].renderers;
                    Assert.LessOrEqual(set.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3),limits[i]);
                    Assert.IsFalse(set.SelectMany(r=>r.sharedMaterials).Any(m=>!m || ShaderUtil.ShaderHasError(m.shader)));
                    var phones = set.Where(r=>r.name.StartsWith("Phone"));
                    var expected = original.transform.Find(i == 0 ? "Phone0" : "Phone1");
                    Assert.AreSame(expected.GetComponent<MeshFilter>().sharedMesh,
                        phones.Single().GetComponent<MeshFilter>().sharedMesh);
                }
                Physics.SyncTransforms();
                Assert.IsFalse(Physics.Raycast(t.TransformPoint(0,1.58f,1),-t.forward,1.15f));
                Assert.IsTrue(Physics.Raycast(t.TransformPoint(0,1.58f,1),-t.forward,out var phone,1.32f));
                Assert.AreSame(t,phone.collider.transform);
                var panes = obj.GetComponentsInChildren<BoothPane>();
                Assert.AreEqual(2,panes.Length);
                var ray = new Ray(t.TransformPoint(1,1.6f,0),-t.right);
                foreach (string side in new[]{"Glass_Left","Glass_Right"})
                {
                    Assert.IsTrue(Physics.Raycast(ray,out var hit,2));
                    Assert.AreEqual(side,hit.collider.name);
                    var pane = hit.collider.GetComponent<BoothPane>();
                    var view = pane.GetComponent<Renderer>();
                    for (int i=0;i<5;i++)
                        Assert.AreEqual(i<4 ? VehicleDamage.GlassHit.Decal : VehicleDamage.GlassHit.Fractured,
                            pane.Strike(view,hit.point,ray.direction));
                    pane.Advance(.2f);
                    Assert.IsFalse(view.enabled || hit.collider.enabled);
                }
                Assert.IsFalse(Physics.Raycast(ray,2));
            }
            finally { Object.DestroyImmediate(obj); }
        }

        [UnityTest]
        public IEnumerator ViewerAndCityPlacementWithLiveFragments()
        {
            yield return new EnterPlayMode();
            var key = TestYard.Key;
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.ViewerPath);
                yield return null;
                var viewer = Object.FindFirstObjectByType<ModelViewer>();
                int index = System.Array.FindIndex(viewer.entries, e=>e.label==PhoneBooth.Label);
                Assert.Greater(index,0);
                viewer.Select(index);
                yield return null;
                var preview = Object.FindFirstObjectByType<PhoneBooth>();
                Assert.IsTrue(preview.InViewer && preview.enabled);
                Assert.IsNotNull(preview.GetComponent<CourtyardPropSnow>());
                Assert.IsTrue(preview.GetComponentsInChildren<Rigidbody>().All(b=>b.isKinematic));
                preview.ApplyOpening(.25f);
                Assert.AreEqual(26f,Quaternion.Angle(Quaternion.identity,preview.hinge.localRotation),.01f);
                preview.ApplyOpening(0);
                preview.Toggle(preview.transform.Find("Right hinge/Leaf0"));
                yield return null;
                Assert.IsTrue(preview.IsOpen);
                int openIndex = System.Array.FindIndex(viewer.entries, e=>e.label==PhoneBooth.OpenLabel);
                Assert.Greater(openIndex,0);
                viewer.Select(openIndex);
                yield return null;
                var openPreview = Object.FindFirstObjectByType<PhoneBooth>();
                Assert.IsTrue(openPreview.InViewer && !openPreview.HasDoor);
                Assert.IsNotNull(openPreview.GetComponent<CourtyardPropSnow>());
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                editor.Place(CourtyardObjectEditor.Model.PhoneBooth,new Vector3(12,0,6));
                object Call(string method, params object[] args) => typeof(CourtyardObjectEditor)
                    .GetMethod(method,System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(editor,args);
                var original = Object.FindFirstObjectByType<PhoneBooth>();
                Assert.IsFalse(original.IsOpen);
                Assert.IsTrue(original.GetComponentsInChildren<Rigidbody>().All(b=>b.isKinematic));
                editor.SetSelectedBoothOpening(.5f);
                Assert.AreEqual(52f,Quaternion.Angle(Quaternion.identity,original.hinge.localRotation),.01f);
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                Assert.AreEqual(0,original.Opening);
                editor.SetSelectedBoothOpening(.375f);
                Call("CopySelected");
                Assert.IsTrue((bool)Call("PasteAt",new Vector3(14,0,6)));
                Assert.IsTrue(Resources.Load<Texture2D>("PhoneBooth/OpenPreview"));
                editor.Place(CourtyardObjectEditor.Model.OpenPhoneBooth,new Vector3(16,0,6));
                var placed = Object.FindObjectsByType<PhoneBooth>(FindObjectsSortMode.None);
                Call("SetSnowAmount",.6f);
                foreach (var b in placed)
                    Assert.AreEqual(.06f,b.GetComponent<CourtyardPropSnow>().VisibleDepth,.0001f);
                Call("SetSnowAmount",0f);
                Assert.IsTrue(placed.All(b=>b.GetComponent<CourtyardPropSnow>().VisibleDepth == 0));
                editor.SetPlacement(false);
                Assert.IsTrue(placed.All(b=>b.GetComponentsInChildren<Rigidbody>().All(body=>!body.isKinematic)));
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var restored = Object.FindObjectsByType<PhoneBooth>(FindObjectsSortMode.None);
                Assert.AreEqual(3,restored.Length);
                Assert.AreEqual(1,restored.Count(b=>!b.HasDoor));
                foreach (var closed in restored.Where(b=>b.HasDoor))
                {
                    Assert.AreEqual(.375f,closed.Opening);
                    Assert.AreEqual(39f,Quaternion.Angle(Quaternion.identity,closed.hinge.localRotation),.01f);
                }
                var booth = restored.First(b=>b.HasDoor);
                Assert.IsFalse(booth.InViewer);
                var pane = booth.GetComponentsInChildren<BoothPane>().First(p=>p.name=="Glass_1_Upper");
                var view = pane.GetComponent<Renderer>();
                for (int i=0;i<5;i++) pane.Strike(view,pane.transform.position,Vector3.right);
                float start = Time.time;
                for (int i=0; i<180 && Time.time-start < .4f && pane.enabled; i++) yield return null;
                Assert.IsFalse(view.enabled || pane.GetComponent<Collider>().enabled,
                    $"active {pane.gameObject.activeInHierarchy}, pending {pane.enabled}, elapsed {Time.time-start}, renderer {view.enabled}");
                Assert.IsTrue(Object.FindObjectsByType<GlassDebris>(FindObjectsSortMode.None)
                    .Any(d=>d.name=="Settled glass · "+booth.name && d.FragmentCount==12));
            }
            finally { PlayerPrefs.DeleteKey(key); }
            yield return new ExitPlayMode();
        }
    }
}
