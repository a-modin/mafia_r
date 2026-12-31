using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;
namespace Driving.Tests
{
    public class DamageAndMarksTests
    {
        [Test]
        public void ImpactBoundsIncludeAllCornersOfScaledRotatedPanels()
        {
            var bounds = new Bounds(new Vector3(.1f, 0, -.2f), new Vector3(.5f, .8f, 1.3f));
            var matrix = Matrix4x4.TRS(new Vector3(31, .3f, -411), Quaternion.Euler(12, 72, -15), new Vector3(-2, .5f, 3));
            var transformed = VehicleDamage.ImpactBounds(bounds, matrix);
            for (int i = 0; i < 8; i++)
            {
                var vertex = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                Assert.IsTrue(transformed.Contains(matrix.MultiplyPoint3x4(vertex)));
            }
            var load = new VehicleDamage.EndCrush { span = new Vector2(-.5f, .5f) };
            Assert.IsFalse(load.Overlaps(new Bounds(Vector3.back * 2f, Vector3.one)));
            load.rear = true;
            Assert.IsTrue(load.Overlaps(new Bounds(Vector3.back * 2f, Vector3.one)));
        }

        [Test]
        public void DentNormalsSmoothUvSeamsByAreaButKeepSharpEdgesAndFollowRemovedFaces()
        {
            var mesh = new Mesh();
            try
            {
                var vertices = new[]
                {
                    Vector3.zero, Vector3.right, Vector3.up,
                    Vector3.zero, Vector3.right * 2, Vector3.up + Vector3.forward,
                    Vector3.zero, Vector3.up, Vector3.forward
                };
                mesh.vertices = vertices;
                mesh.subMeshCount = 2;
                mesh.SetTriangles(new[] { 0, 1, 2, 6, 7, 8 }, 0);
                mesh.SetTriangles(new[] { 3, 4, 5 }, 1);
                VehicleMeshNormals.Recalculate(mesh);
                var normals = mesh.normals;
                var expected = new Vector3(0, -2, 3).normalized;
                Assert.That(Vector3.Distance(normals[0], expected), Is.LessThan(1e-6f));
                Assert.That(normals[3], Is.EqualTo(normals[0]));
                Assert.That(normals[6], Is.EqualTo(Vector3.right));

                // A moving seam can split and weld again in consecutive contacts.
                vertices[3] = Vector3.right * .001f;
                VehicleMeshNormals.Calculate(vertices, mesh, normals);
                Assert.That(normals[0], Is.EqualTo(Vector3.forward));
                vertices[3] = Vector3.zero;
                VehicleMeshNormals.Calculate(vertices, mesh, normals);
                Assert.That(Vector3.Distance(normals[3], expected), Is.LessThan(1e-6f));

                mesh.SetTriangles(System.Array.Empty<int>(), 1);
                VehicleMeshNormals.Calculate(vertices, mesh, normals);
                Assert.That(normals[0], Is.EqualTo(Vector3.forward));
                Assert.That(normals[3], Is.EqualTo(Vector3.up));
                Assert.That(normals[6], Is.EqualTo(Vector3.right));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void MultipleContactsKeepDentsAndShadeTheFinalShapeOnceBeforeRendering()
        {
            var car = DrivingSceneBuilder.CreateVehicle(Vector3.zero);
            var damage = car.GetComponent<VehicleDamage>();
            damage.Prepare();
            var mesh = car.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh;
            var original = mesh.normals;
            var vertices = mesh.vertices;
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var hit = typeof(VehicleDamage).GetMethod("ApplyBodyImpact", flags);
            var flush = typeof(VehicleDamage).GetMethod("FlushPanelNormals", flags);
            void Pair(bool deferred)
            {
                foreach (float x in new[] { -.3f, .3f })
                    hit.Invoke(damage, new object[] { new Vector3(x, .1f, 2.24f), Vector3.back, 8f, null, deferred });
            }
            Pair(true);
            Assert.IsFalse(mesh.vertices.SequenceEqual(vertices));
            Assert.IsTrue(mesh.normals.SequenceEqual(original));
            flush.Invoke(damage, null);
            var dent = mesh.vertices;
            var normals = mesh.normals;
            Assert.IsFalse(normals.SequenceEqual(original));
            damage.Restore();
            Pair(false);
            Assert.IsTrue(mesh.vertices.SequenceEqual(dent));
            Assert.IsTrue(mesh.normals.SequenceEqual(normals));
            Pair(true);
            damage.Restore();
            flush.Invoke(damage, null);
            Assert.IsTrue(mesh.normals.SequenceEqual(original));
        }

        [Test]
        public void AsphaltMarksExpireByLocationEvenWhenTheCarIsInactive()
        {
            var car = new GameObject("Braking car");
            var marks = car.AddComponent<TireMarks>();
            marks.capacity = 4;
            var view = car.AddComponent<Camera>();
            view.transform.SetPositionAndRotation(Vector3.up * 30, Quaternion.Euler(90, 0, 0));
            var planes = GeometryUtility.CalculateFrustumPlanes(view);
            var side = Vector3.right * .1f;
            var far = Vector3.right * 200;
            marks.AddSegment(far, far + Vector3.forward, side, side, 0, 1);
            marks.AddSegment(Vector3.zero, Vector3.forward, side, side, 0, 1);
            var mesh = GameObject.Find("Braking car · tire tracks").GetComponent<MeshFilter>().sharedMesh;
            car.SetActive(false);
            TireMarks.TrimTracks(car.scene, Vector3.zero, planes);
            Assert.AreEqual(0f, mesh.colors[0].a);
            Assert.Greater(mesh.colors[4].a, 0f);
            view.transform.position += far;
            TireMarks.TrimTracks(car.scene, far, GeometryUtility.CalculateFrustumPlanes(view));
            Assert.IsFalse(mesh);
            marks.AddSegment(far, far + Vector3.forward, side, side, 0, 1);
            Assert.IsTrue(GameObject.Find("Braking car · tire tracks"));
        }

        [TearDown] public void Cleanup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        [TestCase(0f,1f,1f,false)]
        [TestCase(35f,0.02f,0f,false)]
        [TestCase(35f,0.5f,0f,true)]
        [TestCase(35f,0.02f,1f,true)]
        public void TireMarksFollowMotionAndSlipOrHardBraking(float speed,float slip,float brake,bool expected)
            => Assert.That(TireMarks.ShouldMark(speed,slip,brake),Is.EqualTo(expected));
        [Test] public void ImpactDentsNearbyBodyAndResetRepairsIt()
        {
            var car=DrivingSceneBuilder.CreateVehicle(new Vector3(0,0.8f,0));
            var damage=car.GetComponent<VehicleDamage>();
            var panel=car.transform.Find("Body").GetComponent<MeshFilter>();
            var before=panel.sharedMesh.vertices.Select(v=>panel.transform.TransformPoint(v)).ToArray();
            var bumper=car.transform.Find("Front bumper");
            damage.ApplyImpact(car.transform.TransformPoint(new Vector3(0,0.1f,2.24f)),Vector3.back,12f);
            Assert.That(bumper.parent,Is.Null,"Strong front impact should detach the bumper.");
            var after=panel.sharedMesh.vertices.Select(v=>panel.transform.TransformPoint(v)).ToArray();
            Assert.That(after.Min(v=>v.z),Is.EqualTo(before.Min(v=>v.z)).Within(0.01f),"Rear must stay intact after a front impact.");
            Assert.That(after.Max(v=>v.z),Is.LessThan(before.Max(v=>v.z)-0.002f));
            car.ResetVehicle();
            Assert.That(bumper.parent,Is.SameAs(car.transform));
            Assert.That(bumper.GetComponent<Rigidbody>(),Is.Null);
            Assert.That(panel.sharedMesh.vertices.Max(v=>panel.transform.TransformPoint(v).z),Is.EqualTo(before.Max(v=>v.z)).Within(0.001f));
        }
        [Test] public void RepeatedImpactsKeepDeformationBounded()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero);
            var damage=car.GetComponent<VehicleDamage>();
            var point=new Vector3(0,0.1f,2.24f);
            damage.ApplyImpact(point,Vector3.back,3f); damage.Restore();
            var panel=car.transform.Find("Body").GetComponent<MeshFilter>();
            var rest=panel.sharedMesh.vertices.Select(v=>panel.transform.TransformPoint(v)).ToArray();
            for(int i=0;i<40;i++) damage.ApplyImpact(point,Vector3.back,25f);
            var deformed=panel.sharedMesh.vertices;
            for(int i=0;i<rest.Length;i++)
                Assert.That(Vector3.Distance(rest[i],panel.transform.TransformPoint(deformed[i])),Is.LessThanOrEqualTo(damage.maximumDent+0.001f));
        }
        [Test] public void HeadlightBreaksInPlaceAndResetReplacesGlass()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero);
            var lamp=car.transform.Find("Headlight"); var lens=lamp.GetComponent<Renderer>();
            var intact=lens.sharedMaterial;
            car.GetComponent<VehicleDamage>().ApplyImpact(lamp.position,Vector3.back,12f);
            Assert.That(lamp.parent,Is.SameAs(car.transform),"Lamp housing must stay attached.");
            Assert.That(lens.sharedMaterial,Is.Not.SameAs(intact),"Broken glass must replace the intact lens.");
            car.ResetVehicle(); Assert.That(lens.sharedMaterial,Is.SameAs(intact));
        }
        [Test] public void FrontLampAndBeamFollowTheirMountUntilItFails()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab);
            var damage = car.GetComponent<VehicleDamage>();
            var lenses = car.GetComponentsInChildren<Renderer>().Where(r => r.name == "Headlight")
                .OrderBy(r => r.transform.position.x).ToArray();
            var beam = car.GetComponentsInChildren<Light>().Where(l => l.name == "Headlight beam")
                .OrderBy(l => l.transform.position.x).First();
            var mount = lenses[0].transform.position;
            var beamRest = beam.transform.position;
            beam.enabled = true;
            var contact = mount + Vector3.down*.49f + Vector3.forward*.12f;
            damage.ApplyImpact(contact, Vector3.back, 4.8f);
            var shift = lenses[0].transform.position - mount;
            Assert.That(shift.z, Is.LessThan(-.001f), "The intact headlight should follow its fender");
            Assert.That(Vector3.Distance(beam.transform.position, beamRest + shift), Is.LessThan(.001f));
            Assert.That(beam.enabled && !damage.IsLampBroken(lenses[0]));
            damage.ApplyImpact(contact, Vector3.back, 17f);
            Assert.That(damage.IsLampBroken(lenses[0]) && !beam.enabled && !lenses[0].enabled);
            Assert.That(lenses[1].enabled && !damage.IsLampBroken(lenses[1]));
            damage.Restore();
            Assert.That(beam.enabled && lenses[0].enabled && !damage.IsLampBroken(lenses[0]));
            Assert.That(Vector3.Distance(lenses[0].transform.position, mount), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(beam.transform.position, beamRest), Is.LessThan(.001f));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void FrontCornerReleasesOnlyTheNearWheelWithRollingSpeed(int index)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab).GetComponent<VehicleController>();
            var damage = car.GetComponent<VehicleDamage>();
            var visual = car.GetComponent<VehicleVisuals>().visuals[index];
            Physics.SyncTransforms();
            var hub = car.transform.InverseTransformPoint(visual.position);
            var hit = hub + new Vector3(0f, .55f, .8f);
            float speed = VehicleDamage.FrontCornerSpeed(hub, hit, 22f);
            Assert.That(damage.WheelReleaseChance(speed, speed), Is.EqualTo(.91f).Within(.001f));
            Assert.That(VehicleDamage.FrontCornerSpeed(hub, hit, 10f), Is.Zero);
            Assert.That(VehicleDamage.FrontCornerSpeed(hub, new Vector3(0, hit.y, hit.z), 22f), Is.Zero);
            Assert.That(VehicleDamage.FrontCornerSpeed(-hub, -hit, 22f), Is.Zero);
            damage.wheelBreakChance = 1f;
            damage.ApplyImpact(car.transform.TransformPoint(hit), -car.transform.forward, 22f);
            Assert.That(car.wheels[index].enabled, Is.False);
            Assert.That(car.wheels.Count(w => w.enabled), Is.EqualTo(3));
            var loose = GameObject.Find(visual.name + " · detached").GetComponent<Rigidbody>();
            float travel = Vector3.Dot(loose.linearVelocity, car.transform.forward);
            Assert.That(travel, Is.GreaterThan(0f));
            Assert.That(Vector3.Dot(loose.linearVelocity, car.transform.right) * hub.x, Is.Positive);
            Assert.That(Vector3.Dot(loose.angularVelocity, car.transform.right) * car.wheels[index].radius,
                Is.EqualTo(travel).Within(.01f));
            damage.Restore();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WheelImpactMovesOrReleasesOnlyTheStruckWheelAndCanBeRepaired(bool detach)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab).GetComponent<VehicleController>();
            var damage = car.GetComponent<VehicleDamage>();
            var visuals = car.GetComponent<VehicleVisuals>().visuals;
            var mount = car.wheels[0];
            var rest = mount.transform.localPosition;
            var otherRest = car.wheels[1].transform.localPosition;
            damage.wheelBreakChance = detach ? 1f : 0f;
            Physics.SyncTransforms();
            car.body.linearVelocity = Vector3.forward * 8f;
            damage.ApplyImpact(visuals[0].position, Vector3.back, 30f);
            Assert.That(car.wheels[1].transform.localPosition, Is.EqualTo(otherRest));
            Assert.That(car.wheels[1].enabled);
            Assert.That(mount.enabled, Is.EqualTo(!detach));
            Assert.That(visuals[0].gameObject.activeSelf, Is.EqualTo(!detach));
            var loose = GameObject.Find(visuals[0].name + " · detached");
            if (detach)
            {
                Assert.That(loose, Is.Not.Null);
                Assert.That(loose.GetComponentInChildren<MeshCollider>().convex);
                var rigid = loose.GetComponent<Rigidbody>();
                Assert.That(rigid.isKinematic, Is.False);
                Assert.That(Vector3.Dot(rigid.linearVelocity, Vector3.forward), Is.GreaterThan(0f));
                var position = rigid.position;
                var simulation = Physics.simulationMode;
                try
                {
                    Physics.simulationMode = SimulationMode.Script;
                    for (int i = 0; i < 8; i++) Physics.Simulate(.02f);
                    Assert.That(Vector3.Distance(rigid.position, position), Is.GreaterThan(.05f));
                }
                finally { Physics.simulationMode = simulation; }
            }
            else Assert.That(mount.transform.localPosition.z, Is.LessThan(rest.z - .1f));
            damage.Restore();
            Assert.That(mount.enabled && visuals[0].gameObject.activeSelf);
            Assert.That(mount.transform.localPosition, Is.EqualTo(rest));
            Assert.That(loose == null);
        }

        [Test] public void ParkingNudgeDoesNotDentOrDetachParts()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero);
            var damage=car.GetComponent<VehicleDamage>();
            var bumper=car.transform.Find("Front bumper"); var scale=bumper.localScale;
            damage.ApplyImpact(new Vector3(0,0.1f,2.24f),Vector3.back,0.5f);
            Assert.That(bumper.parent,Is.SameAs(car.transform)); Assert.That(bumper.localScale,Is.EqualTo(scale));
        }
    }
}
