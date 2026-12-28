using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class VolgaTests
    {
        const string Prefab = "Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab";
        const string Taxi = "Assets/Driving/Models/GAZ3102/GAZ3102 Taxi.prefab";

        [Test]
        public void BeaconCanBeRemovedIndependentlyOfBodyColour()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var car = Object.Instantiate(prefab);
            try
            {
                var paint = car.GetComponent<VehiclePaint>();
                Assert.IsTrue(paint.HasRemovableBeacon);
                var beacon = paint.Lightbar;
                beacon.SetFlashing(true);
                Assert.IsTrue(beacon.Flashing);
                paint.SetBeaconInstalled(false);
                Assert.IsFalse(beacon.Flashing);
                Assert.IsFalse(beacon.gameObject.activeSelf);
                paint.Apply(1);
                Assert.IsNull(paint.Lightbar);
                Assert.IsNotNull(prefab.GetComponent<VehiclePaint>().Lightbar);
                paint.SetBeaconInstalled(true);
                Assert.AreSame(beacon, paint.Lightbar);
                Assert.IsFalse(beacon.Flashing);
                Assert.AreEqual(1, paint.colourIndex);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase(Prefab)]
        [TestCase(Taxi)]
        public void DoorsAndIgnitionUseVolgaRecordings(string path)
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var doors = car.GetComponent<VehicleInteractions>();
            var ignition = car.GetComponent<VehicleAudio>().ignitionClip;
            Check(doors.doorOpenClip, "GAZ3102DoorOpen");
            Check(doors.doorCloseClip, "GAZ3102DoorClose");
            Check(ignition, "GAZ3102Ignition");
            Assert.That(ignition.length * .53f, Is.InRange(1.65f, 1.75f));

            static void Check(AudioClip clip, string name)
            {
                Assert.IsNotNull(clip, name);
                Assert.AreEqual(name, clip.name);
                Assert.AreEqual(48000, clip.frequency);
                Assert.AreEqual(1, clip.channels);
            }
        }

        [UnityTest]
        public IEnumerator ArenaVolgasLineUpBeyondMercedes()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return new WaitForFixedUpdate();
            var cars = Object.FindFirstObjectByType<VehicleInput>().vehicles;
            var mercedes = cars.Single(c => c.name.Contains("Mercedes")).transform;
            var row = cars.Where(c => c.transform.Find("GAZ3102")).OrderBy(c => c.transform.position.x).ToArray();
            CollectionAssert.AreEqual(new[] { "Чёрный", "Светло-серый", "Такси" },
                row.Select(c => c.GetComponent<VehiclePaint>().ColourName));
            for (int i = 0; i < row.Length; i++)
            {
                var car = row[i];
                var offset = car.transform.position - mercedes.position;
                Assert.AreEqual(7f + 4f * i, offset.x, .02f);
                Assert.AreEqual(0f, offset.z, .02f);
                Assert.Greater(Vector3.Dot(car.transform.forward, mercedes.forward), .999f);
                var paint = car.GetComponent<VehiclePaint>();
                Assert.AreEqual(i == 0, paint.Lightbar != null, car.name);
                Assert.AreEqual(i == 0, car.GetComponentInChildren<VehicleLightbar>(true) != null, car.name);
                Assert.AreEqual(7, car.GetComponentsInChildren<MeshRenderer>()
                    .Count(r => r.sharedMaterial == paint.palette[paint.colourIndex]), car.name);
            }
            Assert.IsNotNull(row[2].GetComponent<VehicleEffects>().taxiSign);
            yield return new ExitPlayMode();
        }

        [TestCase(Prefab)]
        [TestCase(Taxi)]
        public void DarkCabinAndCarpetedBoot(string path)
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var model = car.transform.Find("GAZ3102");
            var trim = model.Find("Cabin").GetComponent<MeshRenderer>().sharedMaterials;
            foreach (var name in new[] { "Потолок серый", "Велюр валики", "Винил графит", "Панель антрацит" })
                Assert.Less(trim.Single(m => m.name == name).color.maxColorComponent, .25f, name);
            var liner = model.Find("Boot_Liner");
            var mesh = liner.GetComponent<MeshFilter>().sharedMesh;
            var materials = liner.GetComponent<MeshRenderer>().sharedMaterials;
            Assert.AreEqual(2, mesh.subMeshCount);
            int mat = System.Array.FindIndex(materials, m => m.name == "Коврик багажника");
            Assert.GreaterOrEqual(mat, 0);
            var points = BodyPoints(liner);
            Assert.IsTrue(mesh.GetIndices(mat).All(i => Mathf.Abs(points[i].y - .499f) < .001f));
            Assert.Less(mesh.triangles.Length / 3, 420);
        }

        [Test]
        public void TaxiKeepsTheCheckerStripeAndHasNoBeacon()
        {
            var taxi = AssetDatabase.LoadAssetAtPath<GameObject>(Taxi);
            var paint = taxi.GetComponent<VehiclePaint>();
            Assert.IsNull(paint.Lightbar);
            Assert.IsNull(taxi.GetComponentInChildren<VehicleLightbar>(true));
            var yellow = paint.palette.Single();
            Assert.IsTrue(yellow.IsKeywordEnabled("_SIDE_LIVERY"));
            Assert.IsTrue(yellow.IsKeywordEnabled("_PANEL_OCCLUSION"));
            Assert.IsFalse(ShaderUtil.ShaderHasError(yellow.shader));
            Assert.IsNotNull(yellow.GetTexture("_SideMask"));
            Assert.AreEqual(7, taxi.GetComponentsInChildren<MeshRenderer>().Count(r => r.sharedMaterial == yellow));
            var lamp = taxi.GetComponent<VehicleEffects>().taxiSign;
            Assert.IsTrue(lamp.sharedMaterial.IsKeywordEnabled("_EMISSION"));
            Assert.IsNotNull(lamp.sharedMaterial.GetTexture("_EmissionMap"));
            Assert.That(lamp.bounds.min.y, Is.InRange(1.48f, 1.51f));
            Assert.IsNotNull(Resources.Load<Texture2D>("GAZ3102TaxiPreview"));
        }

        [UnityTest]
        public IEnumerator ViewerTaxiLightSwitchDoesNotChangeHeadlights()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.ViewerPath);
            yield return null;
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            int index = System.Array.FindIndex(viewer.entries, e => e.label == "ГАЗ-3102 Волга · такси");
            Assert.GreaterOrEqual(index, 0);
            viewer.Select(index);
            yield return null;
            var effects = Object.FindFirstObjectByType<VehicleEffects>();
            var controls = effects.GetComponent<VehicleInteractions>();
            var mode = controls.Headlights;
            var block = new MaterialPropertyBlock();
            foreach (bool on in new[] { true, false, true })
            {
                effects.TaxiSignOn = on;
                yield return null;
                effects.taxiSign.GetPropertyBlock(block);
                Assert.AreEqual(on, block.GetColor("_EmissionColor").r > 1f);
                Assert.AreEqual(mode, controls.Headlights);
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void WheelsAndHingesMatchTheImportedBody()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            Assert.IsNotNull(car.GetComponent<ParkedVehicle>());
            var wheels = car.GetComponent<VehicleVisuals>();
            Assert.AreEqual(4, wheels.visuals.Length);
            for (int i = 0; i < 4; i++)
            {
                var wheel = wheels.wheels[i];
                var centre = wheels.visuals[i].position;
                Assert.AreEqual(centre.x, wheel.transform.position.x, .001f);
                Assert.AreEqual(centre.z, wheel.transform.position.z, .001f);
                Assert.AreEqual(centre.y, wheel.radius, .001f);
            }
            Assert.AreEqual(2.8f, wheels.visuals[0].position.z - wheels.visuals[2].position.z, .001f);
            var panels = car.GetComponent<VehicleInteractions>().panels;
            CollectionAssert.AreEqual(new[] { "Door_Front_L", "Door_Front_R", "Door_Rear_L", "Door_Rear_R", "Hood", "Trunk" },
                panels.Select(p => p.name));
            foreach (var door in panels.Take(4))
                Assert.IsTrue(door.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.StartsWith("DoorCard_")));
            foreach (var mesh in car.GetComponentsInChildren<MeshFilter>(true))
            {
                Assert.IsTrue(mesh.sharedMesh && mesh.sharedMesh.isReadable, mesh.name);
                var materials = mesh.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.AreEqual(mesh.sharedMesh.subMeshCount, materials.Length, mesh.name);
                Assert.IsTrue(materials.All(m => m), mesh.name);
            }
        }

        static Vector3[] BodyPoints(Transform part) =>
            part.GetComponent<MeshFilter>().sharedMesh.vertices.Select(part.TransformPoint).ToArray();

        [Test]
        public void CabinMeetsBothWindowFramesAndKeepsTheWheelAndDoorCardsSeparate()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform;
            var cabin = root.Find("GAZ3102/Cabin");
            var trim = BodyPoints(cabin);
            var body = BodyPoints(root.Find("GAZ3102/Body"));
            foreach (float side in new[] { -1f, 1f })
            foreach (var corner in new[] {
                new Vector3(.758f, .990f, .836f), new Vector3(.749f, 1.111f, .715f),
                new Vector3(.655f, 1.351f, .465f), new Vector3(.689f, .971f, -1.401f),
                new Vector3(.669f, 1.207f, -1.167f), new Vector3(.621f, 1.329f, -.999f) })
            {
                var location = new Vector3(side * corner.x, corner.y, corner.z);
                var lip = body.OrderBy(p => (p - location).sqrMagnitude).First();
                Assert.Less(Vector3.Distance(location, lip), .002f);
                Assert.Less(trim.Min(p => Vector3.Distance(p, lip)), .0001f, location.ToString());
            }

            var controls = root.GetComponent<VehicleInteractions>();
            Assert.AreSame(root.Find("GAZ3102/Steering_Wheel"), controls.driverWheel);
            var interior = controls.panels.Take(4).Select(d => d.Find("DoorCard_" + d.name.Substring(5)))
                .Concat(new[] { cabin, controls.driverWheel });
            int triangles = interior.Sum(t => t.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
            Assert.LessOrEqual(triangles, 4750, "W140 cabin budget including all four door cards");
        }

        [Test]
        public void EngineBayHasACompactRoundCleanerAndClearsTheBonnet()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("GAZ3102");
            var parts = root.Find("BayAccessories");
            var mesh = parts.GetComponent<MeshFilter>().sharedMesh;
            var slots = parts.GetComponent<MeshRenderer>().sharedMaterials;
            Assert.AreEqual(mesh.subMeshCount, slots.Length);
            Assert.IsTrue(slots.All(m => m != null));
            Assert.LessOrEqual(mesh.triangles.Length / 3, 620);
            var points = BodyPoints(parts);
            var rim = points.Where(p => Mathf.Abs(p.y - .861f) < .002f)
                .Select(p => new Vector2(p.x, p.z)).Distinct().ToArray();
            Assert.GreaterOrEqual(rim.Length, 10);
            foreach (var point in rim)
                Assert.That(Vector2.Distance(point, new Vector2(.162f, 1.505f)), Is.EqualTo(.195f).Within(.004f));
            Assert.Less(points.Max(p => p.y), .9f);
            Assert.Less(points.Where(p => p.z > 2f).Max(p => p.y), .82f);
        }

        [Test]
        public void ShortOverhangAndStraightBonnetMatchTheCollider()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var model = car.transform.Find("GAZ3102");
            float axle = car.GetComponent<VehicleVisuals>().visuals[0].position.z;
            float bumper = BodyPoints(model.Find("Bumper_Front")).Max(p => p.z);
            Assert.That(bumper - axle, Is.InRange(.865f, .885f));
            var box = car.GetComponent<BoxCollider>();
            Assert.That(box.center.z + box.size.z * .5f, Is.EqualTo(bumper).Within(.010f));
            var hood = BodyPoints(model.Find("Hood"));
            var spine = hood.Where(p => Mathf.Abs(p.x) < .001f && p.y > .84f)
                .GroupBy(p => Mathf.RoundToInt(p.z * 100)).Select(g => g.OrderByDescending(p => p.y).First())
                .OrderBy(p => p.z).ToArray();
            Assert.GreaterOrEqual(spine.Length, 10);
            foreach (var p in spine)
            {
                float t = Mathf.InverseLerp(spine.First().z, spine.Last().z, p.z);
                float rise = p.y - Mathf.Lerp(spine.First().y, spine.Last().y, t);
                Assert.That(rise, Is.InRange(-.002f, .012f), p.ToString());
            }
        }

        [Test]
        public void WindscreenBowsAheadOfTheFrontPostsAndBlendsIntoTheRoof()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("GAZ3102");
            var glass = BodyPoints(root.Find("Glass_Windshield"));
            float centre = glass.Where(p => Mathf.Abs(p.x) < .01f).Max(p => p.z);
            foreach (int side in new[] { -1, 1 })
            {
                float foot = glass.Where(p => p.x * side > .74f).Max(p => p.z);
                Assert.That(centre - foot, Is.InRange(.16f, .19f));
            }
            var crown = glass.Where(p => Mathf.Abs(p.x) < .01f && p.y > 1.4f).Max(p => p.z);
            var header = BodyPoints(root.Find("Body")).Where(p => Mathf.Abs(p.x) < .01f && p.y > 1.44f).Max(p => p.z);
            Assert.That(crown - header, Is.InRange(.04f, .067f));
        }

        [Test]
        public void RaisedBonnetLeadsTheWingsAndIndicatorsWrapAroundBothCorners()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("GAZ3102");
            var hood = BodyPoints(root.Find("Hood"));
            // Measure the inner edge of each hood ridge from the centreline.
            foreach (int side in new[] { -1, 1 })
            {
                var ridge = hood.Where(p => side * p.x > .4f);
                float front = ridge.Where(p => p.z > 2.26f).Min(p => side * p.x);
                float rear = ridge.Where(p => p.z < 1.3f).Min(p => side * p.x);
                Assert.That(rear - front, Is.InRange(.06f, .10f));
            }
            float centre = hood.Max(p => p.z);
            float corner = hood.Where(p => Mathf.Abs(p.x) > .44f).Max(p => p.z);
            Assert.That(centre - corner, Is.InRange(.022f, .032f));
            float wing = hood.Where(p => Mathf.Abs(p.x) > .6f).Max(p => p.z);
            Assert.That(centre - wing, Is.InRange(.045f, .065f));
            var grille = BodyPoints(root.Find("Grille"));
            Assert.That(grille.Max(p => p.z) - centre, Is.InRange(-.01f, .025f));
            Assert.That(grille.Max(p => p.x) - grille.Min(p => p.x), Is.InRange(.915f, .935f));
            float grilleCorner = grille.Where(p => Mathf.Abs(p.x) > .425f).Max(p => p.z);
            Assert.That(grille.Max(p => p.z) - grilleCorner, Is.InRange(.033f, .042f));
            float fold = hood.Where(p => Mathf.Abs(p.x) < .1f && p.z > 2.25f).Max(p => p.y);
            Assert.That(fold - grille.Max(p => p.y), Is.InRange(.08f, .11f));
            float foldDepth = hood.Where(p => Mathf.Abs(p.x) < .1f && Mathf.Abs(p.y - fold) < .001f).Max(p => p.z);
            Assert.That(centre - foldDepth, Is.InRange(.018f, .032f));
            foreach (var side in new[] { "L", "R" })
            {
                var lens = BodyPoints(root.Find("PositionLamp_" + side));
                Assert.IsTrue(lens.Any(p => Mathf.Abs(p.x) > .855f && p.z < 2.13f), side);
                Assert.IsTrue(lens.Any(p => Mathf.Abs(p.x) < .81f && p.z > 2.26f), side);
                float lower = lens.Where(p => p.y < .56f).Min(p => p.z);
                float upper = lens.Where(p => p.y > .70f).Min(p => p.z);
                Assert.Greater(upper - lower, .055f, side);
                var repeater = BodyPoints(root.Find("SideMarker_" + side));
                Assert.That(repeater.Average(p => p.z), Is.InRange(1.2f, 1.4f), side);
            }
        }

        [Test]
        public void RectangularHeadlightsExtendToTheNarrowCornerIndicators()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("GAZ3102");
            var lamps = root.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name == "Headlight").ToArray();
            Assert.AreEqual(2, lamps.Length);
            foreach (var side in new[] { "L", "R" })
            {
                var corner = BodyPoints(root.Find("PositionLamp_" + side));
                var lamp = lamps.Single(f => Mathf.Sign(f.transform.position.x) == Mathf.Sign(corner[0].x));
                var points = BodyPoints(lamp.transform);
                float width = points.Max(p => p.x) - points.Min(p => p.x);
                float height = points.Max(p => p.y) - points.Min(p => p.y);
                Assert.That(width / height, Is.InRange(1.81f, 1.93f), side);
                float amberWidth = corner.Max(p => p.x) - corner.Min(p => p.x);
                float amberHeight = corner.Max(p => p.y) - corner.Min(p => p.y);
                Assert.That(amberWidth / width, Is.InRange(.27f, .31f), side);
                Assert.That(amberHeight, Is.InRange(.16f, .18f), side);
                var border = BodyPoints(root.Find("IndicatorHousing_" + side));
                Assert.Greater(corner.Min(p => p.y) - border.Min(p => p.y), .02f, side);
                Assert.Greater(border.Max(p => p.y) - corner.Max(p => p.y), .025f, side);
                float surround = corner.Min(p => Mathf.Abs(p.x)) - points.Max(p => Mathf.Abs(p.x));
                Assert.That(surround, Is.InRange(.015f, .045f), side);
                float inner = points.Where(p => Mathf.Abs(p.x) < .53f).Max(p => p.z);
                float outer = points.Where(p => Mathf.Abs(p.x) > .76f).Max(p => p.z);
                var rim = BodyPoints(root.Find("HeadlightHousing_" + side));
                var frame = BodyPoints(root.Find("Grille"));
                float bottomLip = points.Min(p => p.y) - rim.Min(p => p.y);
                float topLip = rim.Max(p => p.y) - points.Max(p => p.y);
                Assert.That(bottomLip, Is.InRange(.045f, .06f), side);
                Assert.Greater(bottomLip - topLip, .012f, side);
                float join = frame.Max(p => Mathf.Abs(p.x));
                float grilleEdge = frame.Where(p => Mathf.Abs(p.x) >= join - .008f).Max(p => p.z);
                float nearGrille = rim.Where(p => Mathf.Abs(p.x) <= join + .01f).Max(p => p.z);
                float nearCorner = rim.Where(p => Mathf.Abs(p.x) > .78f).Max(p => p.z);
                // The case meets the chrome edge. The glass sits behind the lip on both sides.
                Assert.That(rim.Min(p => Mathf.Abs(p.x)) - join, Is.InRange(-.002f, .002f), side);
                Assert.That(nearGrille - grilleEdge, Is.InRange(-.002f, .008f), side);
                Assert.That(nearGrille - inner, Is.InRange(.050f, .064f), side);
                Assert.That(nearCorner - outer, Is.InRange(.009f, .020f), side);
                Assert.Greater(nearGrille - inner, nearCorner - outer, side);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HeadlightOnlyLosesItsGlassAndCanBeRepaired(bool bullet)
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab), Vector3.up * 70, Quaternion.identity);
            var shooter = new GameObject("Shooter");
            var trace = new BulletTrace();
            var marks = new BulletMarks();
            try
            {
                var damage = car.GetComponent<VehicleDamage>();
                var lamps = car.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Headlight")
                    .OrderBy(r => r.bounds.center.x).ToArray();
                var lens = lamps[bullet ? 0 : 1];
                var other = lamps[bullet ? 1 : 0];
                var material = lens.sharedMaterial;
                Assert.That(material.color.a, Is.InRange(.25f, .75f));
                Physics.SyncTransforms();
                var ray = new Ray(lens.bounds.center + Vector3.forward, Vector3.back);
                var hit = trace.Sweep(ray, 2f, shooter.transform).First();
                Assert.AreSame(lens, hit.part);
                if (bullet)
                {
                    marks.Place(hit.hit, ray.direction, out var kind, 0, hit.part);
                    Assert.AreEqual(BulletSurface.Kind.Glass, kind);
                }
                else
                {
                    damage.ApplyImpact(hit.hit.point, ray.direction, 2.6f);
                    Assert.IsTrue(lens.enabled);
                    damage.ApplyImpact(hit.hit.point, ray.direction, 3.5f);
                }
                Assert.IsTrue(damage.IsLampBroken(lens));
                Assert.IsFalse(lens.enabled);
                Assert.IsTrue(other.enabled);
                Assert.IsFalse(damage.IsLampBroken(other));
                var reflector = trace.Sweep(ray, 2f, shooter.transform).First();
                StringAssert.StartsWith("HeadlightHousing_", reflector.part.name);
                Assert.That(reflector.hit.distance - hit.hit.distance, Is.InRange(.002f, .08f));
                damage.Restore();
                Assert.IsTrue(lens.enabled);
                Assert.AreSame(material, lens.sharedMaterial);
                Assert.IsFalse(damage.IsLampBroken(lens));
            }
            finally
            {
                marks.Dispose();
                trace.Dispose();
                Object.DestroyImmediate(shooter);
                Object.DestroyImmediate(car);
            }
        }

        [Test]
        public void OpenCompartmentsHaveContinuousInnerWalls()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("GAZ3102");
            foreach (string name in new[] { "Boot_Liner", "EngineBay" })
            {
                var liner = root.Find(name);
                var vertices = BodyPoints(liner);
                var indices = liner.GetComponent<MeshFilter>().sharedMesh.triangles;
                bool Covered(Vector3 origin, Vector3 direction)
                {
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        var a = vertices[indices[i]];
                        var b = vertices[indices[i + 1]];
                        var c = vertices[indices[i + 2]];
                        var plane = new Plane(a, b, c);
                        if (Vector3.Dot(plane.normal, direction) >= 0 ||
                            !plane.Raycast(new Ray(origin, direction), out float t) || t > 1f) continue;
                        var p = origin + direction * t;
                        bool Inside(Vector3 u, Vector3 v) =>
                            Vector3.Dot(plane.normal, Vector3.Cross(v - u, p - u)) >= -1e-6f;
                        if (Inside(a, b) && Inside(b, c) && Inside(c, a)) return true;
                    }
                    return false;
                }
                bool boot = name == "Boot_Liner";
                foreach (float z in boot ? new[] { -1.64f, -1.88f, -2.15f, -2.26f } : new[] { 1.2f, 1.55f, 1.9f, 2.02f, 2.12f })
                {
                    // Follow the declining bonnet edge, staying inside the opening
                    // and above the wheel tubs even near the radiator.
                    float y = boot ? .813f : Mathf.Min(.847f, .790f + .16f * (2.12f - z));
                    var p = new Vector3(0, y, z);
                    foreach (var dir in new[] { Vector3.left, Vector3.right, Vector3.down })
                        Assert.IsTrue(Covered(p, dir), $"{name} at {p} towards {dir}");
                }
                // Probe the well below the side ledges, then the upper bulkhead above them.
                foreach (float x in new[] { -.42f, 0, .42f })
                foreach (var dir in new[] { Vector3.forward, Vector3.back })
                    Assert.IsTrue(Covered(new Vector3(x, .69f, boot ? -1.91f : 1.65f), dir), name);
                foreach (float x in new[] { -.58f, .58f })
                    Assert.IsTrue(Covered(new Vector3(x, .86f, boot ? -1.91f : 1.65f),
                        boot ? Vector3.forward : Vector3.back), name);
            }
        }

        [UnityTest]
        public IEnumerator GrilleCarriesBadgeAndFramedPlatesDropAsOnePiece()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return new WaitForFixedUpdate();
            var car = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single(c => c.name == "GAZ3102 Parked");
            var damage = car.GetComponent<VehicleDamage>();
            var model = car.transform.Find("GAZ3102");
            var badge = model.Find("Badge_Front");
            var grille = model.Find("Grille");
            Assert.IsTrue(badge && grille && damage);
            var rest = badge.localPosition;
            var centre = badge.TransformPoint(badge.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            var grid = BodyPoints(grille);
            int mount = 0;
            for (int i = 1; i < grid.Length; i++)
                if ((grid[i] - centre).sqrMagnitude < (grid[mount] - centre).sqrMagnitude) mount = i;
            foreach (bool front in new[] { true, false })
            {
                var frame = model.Find(front ? "Plate_Frame_Front" : "Plate_Frame_Rear");
                Assert.IsTrue(frame);
                var plate = frame.Find(front ? "Front registration" : "Rear registration");
                Assert.IsNotNull(plate);
                var initial = frame.localPosition;
                var offset = plate.localPosition;
                var direction = car.transform.forward * (front ? -1f : 1f);
                var before = BodyPoints(grille)[mount];
                var badgeBefore = badge.position;
                damage.ApplyImpact(plate.position, direction, 16f);
                if (front)
                {
                    var shift = BodyPoints(grille)[mount] - before;
                    Assert.Greater(shift.magnitude, .1f);
                    Assert.Less((badge.position - badgeBefore - shift).magnitude, .001f);
                }
                Assert.IsNull(frame.parent);
                Assert.IsNotNull(frame.GetComponent<Rigidbody>());
                Assert.AreSame(frame.GetComponent<Rigidbody>(), plate.GetComponentInParent<Rigidbody>());
                yield return new WaitForFixedUpdate();
                Assert.AreSame(frame, plate.parent);
                Assert.AreEqual(offset, plate.localPosition);
                damage.Restore();
                yield return null;
                Assert.AreSame(model, frame.parent);
                Assert.AreEqual(initial, frame.localPosition);
                Assert.AreEqual(rest, badge.localPosition);
                Assert.IsNull(frame.GetComponent<Rigidbody>());
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void DamageSetupPreservesTheStampedFrontWingNormals()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
            try
            {
                var filter = car.transform.Find("GAZ3102/Body").GetComponent<MeshFilter>();
                var original = filter.sharedMesh;
                var vertices = original.vertices;
                var normals = original.normals;
                var ridge = Enumerable.Range(0, vertices.Length).Where(i =>
                    Vector3.Distance(filter.transform.TransformPoint(vertices[i]), new Vector3(.843f, .824f, 2.072f)) < .003f).ToArray();
                bool HasCrease(Vector3[] values) =>
                    ridge.Any(i => ridge.Any(j => Vector3.Angle(values[i], values[j]) > 30f));
                Assert.IsTrue(HasCrease(normals));
                var damage = car.GetComponent<VehicleDamage>();
                var glass = car.GetComponentsInChildren<MeshRenderer>().First(r => r.name == "Headlight");
                Assert.IsTrue(damage.TryBreakHeadlightGlass(glass));
                var prepared = filter.sharedMesh.normals;
                foreach (int i in ridge) Assert.Less(Vector3.Angle(normals[i], prepared[i]), .1f);
                // A dent recomputes face normals from triangles. The two sides must stay distinct.
                damage.ApplyImpact(Vector3.back * 2.4f, Vector3.forward, 3f);
                Assert.IsTrue(HasCrease(filter.sharedMesh.normals));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void ShoulderCreaseContinuesAcrossBothDoorSeams()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var body = BodyPoints(car.transform.Find("GAZ3102/Body"));
            foreach (var door in car.GetComponent<VehicleInteractions>().panels.Take(4))
            {
                var points = BodyPoints(door);
                var shoulder = points.Where(p => Mathf.Abs(p.y - .768f) < .001f && Mathf.Abs(p.x) > .86f).ToArray();
                Assert.IsNotEmpty(shoulder, door.name);
                float lower = points.Where(p => Mathf.Abs(p.y - .740f) < .001f).Max(p => Mathf.Abs(p.x));
                Assert.Greater(shoulder.Min(p => Mathf.Abs(p.x)) - lower, .004f, door.name);
                var seam = shoulder.OrderByDescending(p => Mathf.Abs(p.z)).First();
                Assert.Less(body.Min(p => Vector3.Distance(p, seam)), .010f, door.name);
            }
        }

        [Test]
        public void ShadowIsConfinedToTheUndersideOfTheShoulder()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            foreach (var paint in car.GetComponent<VehiclePaint>().palette)
                Assert.IsTrue(paint.IsKeywordEnabled("_PANEL_OCCLUSION"));
            var panels = car.GetComponent<VehicleInteractions>().panels.Take(4);
            foreach (var panel in panels.Append(car.transform.Find("GAZ3102/Body")))
            {
                var mesh = panel.GetComponent<MeshFilter>().sharedMesh;
                var points = BodyPoints(panel);
                var colors = mesh.colors;
                Assert.AreEqual(points.Length, colors.Length, panel.name);
                var shaded = points.Where((v, i) => colors[i].a < .9f).ToArray();
                Assert.IsNotEmpty(shaded, panel.name);
                Assert.IsTrue(shaded.All(p => p.y > .739f && p.y < .769f && Mathf.Abs(p.x) > .79f), panel.name);
            }
        }

        [Test]
        public void RearPanelLeansOutAndTailpipeMeetsItsSmokeOnTheRight()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var model = car.transform.Find("GAZ3102");
            var plate = BodyPoints(model.Find("Rear registration"));
            float top = plate.Where(p => p.y > .67f).Average(p => p.z);
            float bottom = plate.Where(p => p.y < .58f).Average(p => p.z);
            Assert.That(bottom - top, Is.InRange(.010f, .020f));
            var tag = BodyPoints(model.Find("Trunk/Badge_Trunk")).Where(p => p.x > .3f).ToArray();
            Assert.That(tag.Max(p => p.x) - tag.Min(p => p.x), Is.InRange(.18f, .22f));
            Assert.That(tag.Max(p => p.y) - tag.Min(p => p.y), Is.InRange(.015f, .025f));
            var pipe = BodyPoints(model.Find("Exhaust_Tips"));
            var outlet = pipe.Where(p => p.z < -2.45f).ToArray();
            var centre = outlet.Aggregate(Vector3.zero, (sum, p) => sum + p) / outlet.Length;
            Assert.Greater(centre.x, .45f);
            Assert.Less(Vector3.Distance(centre, car.GetComponent<VehicleEffects>().exhaust.transform.position), .015f);
        }

        [Test]
        public void RearLensesHaveFullHeightReverseSectionsAndWraparoundIndicators()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var fx = car.GetComponent<VehicleEffects>();
            Assert.AreEqual(2, fx.reverseLenses.Length);
            foreach (var reverse in fx.reverseLenses)
            {
                var white = BodyPoints(reverse.transform);
                var sign = Mathf.Sign(white.First().x);
                float inner = white.Min(p => Mathf.Abs(p.x));
                float outer = white.Max(p => Mathf.Abs(p.x));
                Assert.That(inner, Is.InRange(.41f, .45f));
                Assert.That(outer - inner, Is.InRange(.08f, .11f));
                Assert.Greater(white.Max(p => p.y) - white.Min(p => p.y), .15f);
                var red = BodyPoints(fx.brakeLenses.Single(r => Mathf.Sign(r.transform.position.x) == sign).transform);
                Assert.IsTrue(red.Any(p => Mathf.Abs(p.x) < inner) && red.Any(p => Mathf.Abs(p.x) > outer));
                Assert.IsFalse(red.Any(p => Mathf.Abs(p.x) > inner && Mathf.Abs(p.x) < outer));
                var amber = BodyPoints(car.transform.Find("GAZ3102/RearIndicator_" + (sign < 0 ? "L" : "R")));
                Assert.Greater(amber.Min(p => Mathf.Abs(p.x)), red.Max(p => Mathf.Abs(p.x)));
                Assert.Greater(amber.Max(p => p.z) - amber.Min(p => p.z), .08f);
            }
        }

        [Test]
        public void WindscreenHasCrownedHeaderAndTapersTowardsRoof()
        {
            var pane = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("GAZ3102/Glass_Windshield");
            var points = BodyPoints(pane);
            float top = points.Max(p => p.y);
            float lower = points.Where(p => p.y < 1.08f).Max(p => Mathf.Abs(p.x));
            float upper = points.Where(p => p.y > 1.34f).Max(p => Mathf.Abs(p.x));
            Assert.That(top, Is.InRange(1.40f, 1.43f));
            Assert.That(lower, Is.InRange(.765f, .785f), "Windscreen must reach the foot of each A-pillar");
            Assert.That(lower - upper, Is.InRange(.085f, .125f));
            Assert.Greater(top - points.Where(p => Mathf.Abs(p.x) > .5f).Max(p => p.y), .022f);
            Assert.AreEqual((int)UnityEngine.Rendering.CullMode.Back,
                pane.GetComponent<MeshRenderer>().sharedMaterial.GetInt("_Cull"));
        }

        [Test]
        public void MeetingRailsHaveSquareTopsAndRoundedWindowOpenings()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            foreach (var door in car.GetComponent<VehicleInteractions>().panels.Take(4))
            {
                var steel = BodyPoints(door);
                bool front = door.name.StartsWith("Door_Front");
                float post = front ? -.118f : -.124f;
                var corner = steel.Where(p => Mathf.Abs(p.z - post) < .001f);
                Assert.That(corner.Max(p => p.y), Is.EqualTo(1.395f).Within(.001f), door.name);
                Assert.IsTrue(corner.Any(p => p.y < 1.39f && p.y > 1.35f), door.name);
                var squareCorner = new Vector2(front ? -.075f : -.167f, front ? 1.358f : 1.361f);
                Assert.IsFalse(steel.Any(p => Vector2.Distance(new Vector2(p.z, p.y), squareCorner) < .005f), door.name);
            }
        }

        [Test]
        public void RoadGrimeCanBeWashedOffTheBodyAndGlass()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
            try
            {
                var grime = car.GetComponent<VehicleGrime>();
                Assert.AreEqual(50, grime.Percent);
                var block = new MaterialPropertyBlock();
                var panels = car.GetComponent<VehicleInteractions>().panels.Append(car.transform.Find("GAZ3102/Body"));
                foreach (int value in new[] { 50, 100, 0 })
                {
                    grime.Percent = value;
                    foreach (var panel in panels)
                    {
                        panel.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                        Assert.AreEqual(value * .01f, block.GetFloat("_RoadGrime"), panel.name);
                    }
                    var glass = car.transform.Find("GAZ3102/Glass_Windshield").GetComponent<MeshRenderer>();
                    glass.GetPropertyBlock(block, 0);
                    Assert.AreEqual(value * .01f, block.GetFloat("_WindowGrime"));
                }
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase("L")]
        [TestCase("R")]
        public void RearWindowHasOnePerimeterAndASlimFixedGuide(string side)
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var door = car.GetComponent<VehicleInteractions>().panels.Single(t => t.name == "Door_Rear_" + side);
            var parts = door.GetComponentsInChildren<MeshFilter>();
            Vector3[] Points(string prefix) => BodyPoints(parts.Single(m => m.name == prefix + side).transform);
            var rim = Points("Chrome_Rear_");
            var guide = Points("Seal_Quarter_Rear_");
            var pane = Points("Glass_SideRear_");
            var quarter = Points("Glass_SideQuarter_");
            Assert.Greater(rim.Max(p => p.z) - rim.Min(p => p.z), .72f);
            Assert.IsFalse(rim.Any(p => p.y > 1.04f && p.y < 1.29f && p.z < -.4f && p.z > -.68f));
            Assert.IsFalse(BodyPoints(door).Any(p => p.y > 1.02f && p.y < 1.31f && p.z < -.4f && p.z > -.68f));
            var foot = guide.Where(p => p.y < .99f);
            Assert.That(foot.Max(p => p.z) - foot.Min(p => p.z), Is.InRange(.012f, .022f));
            Assert.Greater(pane.Max(p => p.z) - pane.Min(p => p.z), .45f);
            Assert.That(pane.Min(p => p.z) - quarter.Where(p => p.y < .99f).Max(p => p.z),
                Is.InRange(.001f, .012f));
        }

        [Test]
        public void SideGlassHasRoundedCornersAndFollowsTheDoors()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
            try
            {
                var controls = car.GetComponent<VehicleInteractions>();
                var panes = car.GetComponentsInChildren<MeshFilter>().Where(f => f.name.StartsWith("Glass_Side")).ToArray();
                Assert.AreEqual(6, panes.Length);
                foreach (var pane in panes)
                {
                    var points = BodyPoints(pane.transform);
                    float top = points.Max(p => p.y);
                    // A rounded corner passes through multiple heights just before the header.
                    Assert.GreaterOrEqual(points.Where(p => p.y > top - .033f)
                        .Select(p => Mathf.RoundToInt(p.y * 1000)).Distinct().Count(), 4, pane.name);
                    Assert.That(pane.transform.parent.name, Does.StartWith("Door_"));
                }
                var closed = panes.Select(p => p.transform.position).ToArray();
                controls.SetWindowsOpen(true);
                controls.Advance(1);
                for (int i = 0; i < panes.Length; i++)
                {
                    float drop = panes[i].name.Contains("Quarter") ? 0 : .34f;
                    Assert.AreEqual(drop, closed[i].y - panes[i].transform.position.y, .001f, panes[i].name);
                }
                controls.SetWindowsOpen(false);
                controls.Advance(1);
                for (int i = 0; i < panes.Length; i++)
                    Assert.Less(Vector3.Distance(closed[i], panes[i].transform.position), .0001f);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase("Body", -.78f, .32f, .66f)]
        [TestCase("Hood", 1.22f, 2.17f, .62f)]
        [TestCase("Trunk", -2.24f, -1.63f, .62f)]
        public void SettledSnowStaysAboveBothSidesOfThePanel(string name, float from, float to, float width)
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var panel = car.GetComponentsInChildren<MeshFilter>(true).Single(m => m.name == name);
            var snow = panel.transform.Find("Снег · " + name).GetComponent<MeshFilter>();
            var settled = new System.Collections.Generic.List<Vector3>();
            snow.sharedMesh.GetUVs(2, settled);
            Assert.AreEqual(snow.sharedMesh.vertexCount, settled.Count);
            var surface = settled.Select(snow.transform.TransformPoint).ToArray();
            var metal = BodyPoints(panel.transform);
            var metalIndices = panel.sharedMesh.triangles;
            var snowIndices = snow.sharedMesh.triangles;
            // Compare vertical sections through the actual triangles, including between snow vertices.
            for (int row = 0; row <= 6; row++)
            for (int column = -6; column <= 6; column++)
            {
                float x = width * column / 6f;
                float z = Mathf.Lerp(from, to, row / 6f);
                float body = Height(metal, metalIndices, x, z);
                Assert.Greater(body, .7f, name);
                float gap = Height(surface, snowIndices, x, z) - body;
                Assert.That(gap, Is.InRange(.0005f, .03f), $"{name} at x={x}, z={z}");
            }

            static float Height(Vector3[] points, int[] indices, float x, float z)
            {
                float height = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = points[indices[i]];
                    var b = points[indices[i + 1]] - a;
                    var c = points[indices[i + 2]] - a;
                    float area = b.x * c.z - b.z * c.x;
                    if (Mathf.Abs(area) < 1e-8f) continue;
                    float u = ((x-a.x)*c.z - (z-a.z)*c.x) / area;
                    float v = ((z-a.z)*b.x - (x-a.x)*b.z) / area;
                    if (u >= -.0001f && v >= -.0001f && u + v <= 1.0001f)
                        height = Mathf.Max(height, a.y + u*b.y + v*c.y);
                }
                return height;
            }
        }

        [Test]
        public void RearGlassUsesOneVisibleSurfaceAndProjectsSnowToTheSeal()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
            try
            {
                var glass = car.transform.Find("GAZ3102/Glass_Rear").GetComponent<MeshRenderer>();
                var material = glass.sharedMaterial;
                Assert.IsFalse(ShaderUtil.ShaderHasError(material.shader));
                Assert.AreEqual((int)UnityEngine.Rendering.CullMode.Back, material.GetInt("_Cull"));
                Assert.AreEqual(new Color(.035f, .045f, .05f, .8f), material.color);
                var front = car.transform.Find("GAZ3102/Glass_Windshield").GetComponent<MeshRenderer>();
                Assert.That(front.sharedMaterial.color.a, Is.InRange(.25f, .55f));
                Assert.That(material.GetFloat("_PowderRetention"), Is.InRange(.01f, .35f));
                var block = new MaterialPropertyBlock();
                glass.GetPropertyBlock(block, 0);
                var bounds = block.GetVector("_GlassPowderBounds");
                Assert.That(bounds.z - bounds.x, Is.InRange(1.3f, 1.5f));
                Assert.That(bounds.w - bounds.y, Is.InRange(.6f, .85f));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void BacklightNarrowsAndArchesTowardsTheRoof()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var pane = car.transform.Find("GAZ3102/Glass_Rear");
            var points = pane.GetComponent<MeshFilter>().sharedMesh.vertices
                .Select(pane.TransformPoint).ToArray();
            float top = points.Max(p => p.y);
            float bottom = points.Min(p => p.y);
            float widthAbove = points.Where(p => p.y > top - .08f).Max(p => Mathf.Abs(p.x));
            float widthBelow = points.Where(p => p.y < bottom + .08f).Max(p => Mathf.Abs(p.x));
            Assert.That(top - bottom, Is.InRange(.39f, .44f));
            Assert.That(widthBelow - widthAbove, Is.InRange(.04f, .10f));
            Assert.Greater(top - points.Where(p => Mathf.Abs(p.x) > .5f).Max(p => p.y), .022f);
        }

        [UnityTest]
        public IEnumerator ViewerChangesAllSevenBodyPanelsWithoutRecolouringTrim()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.ViewerPath);
            yield return null;
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            Assert.IsNotNull(viewer);
            int index = System.Array.FindIndex(viewer.entries, e => e.label == "ГАЗ-3102 Волга · 1997");
            Assert.GreaterOrEqual(index, 0);
            Assert.AreEqual("Автомобили", viewer.entries[index].category);
            viewer.Select(index);
            yield return null;
            var paint = Object.FindFirstObjectByType<VehiclePaint>();
            var beacon = paint.Lightbar;
            Assert.IsNotNull(beacon);
            Assert.IsFalse(beacon.Flashing);
            Assert.Less(beacon.transform.localPosition.x, 0f);
            beacon.SetFlashing(true);
            VerifyPalette(paint);
            yield return null;
            Assert.AreSame(beacon, paint.Lightbar);
            Assert.IsTrue(beacon.blueLight.enabled);
            var siren = beacon.GetComponent<AudioSource>();
            Assert.IsNotNull(siren);
            Assert.AreSame(Resources.Load<AudioClip>("MilitiaSiren"), siren.clip);
            Assert.IsTrue(siren.loop && siren.isPlaying);
            beacon.SetFlashing(false);
            Assert.IsFalse(siren.isPlaying);
            Assert.IsFalse(beacon.blueLight.enabled);
            yield return new ExitPlayMode();
        }

        static void VerifyPalette(VehiclePaint paint)
        {
            Assert.IsNotNull(paint);
            CollectionAssert.AreEqual(new[] { "Чёрный", "Бежевый", "Белый", "Светло-серый", "Бледно-голубой" }, paint.palette.Select(m => m.name));
            Assert.AreEqual("Чёрный", paint.ColourName);
            var meshes = paint.GetComponentsInChildren<MeshRenderer>(true);
            var front = meshes.Single(r => r.name == "Front registration");
            var rear = meshes.Single(r => r.name == "Rear registration");
            Assert.AreSame(front.sharedMaterial, rear.sharedMaterial);
            Assert.AreEqual(2.385f, front.transform.position.z, .002f);
            Assert.AreEqual(-2.415f, rear.transform.position.z, .002f);
            var original = meshes.ToDictionary(r => r, r => r.sharedMaterials);
            for (int i = 1; i < paint.palette.Length; i++)
            {
                paint.Apply(i);
                var colour = paint.palette[i];
                Assert.AreEqual(colour.name, paint.ColourName);
                Assert.AreEqual(7, meshes.Count(r => r.sharedMaterial == colour), colour.name);
                foreach (var part in meshes)
                    CollectionAssert.AreEqual(original[part].Select(m => m == paint.palette[0] ? colour : m),
                        part.sharedMaterials, part.name);
            }
            paint.Apply(paint.palette.Length);
            Assert.AreEqual("Чёрный", paint.ColourName);
            foreach (var part in meshes) CollectionAssert.AreEqual(original[part], part.sharedMaterials);
        }
    }
}
