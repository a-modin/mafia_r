using System.IO;
using System.Linq;
using System.Collections.Generic;
using Driving.Streets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Tests
{
    public sealed class CityBakeTests
    {
        [Test]
        public void CityLoadingReservesOneReusableHouseBuffer()
        {
            var field = typeof(KhrushchevkaWorkshopModel).GetField("spareHouse",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var prior = field.GetValue(null);
            try
            {
                field.SetValue(null, new byte[128]);
                KhrushchevkaWorkshopModel.PrepareHouseBuffer();
                var first = (byte[])field.GetValue(null);
                Assert.AreEqual(32 * 1024 * 1024, first.Length);
                KhrushchevkaWorkshopModel.PrepareHouseBuffer();
                Assert.AreSame(first, field.GetValue(null));
            }
            finally { field.SetValue(null, prior); }
        }

        [Test]
        public void RecycledCityBuffersKeepRecordLengthsAndRejectTruncation()
        {
            var bytes = new byte[] { 1, 2, 3, 4, 5 };
            using var input = new MemoryStream(bytes);
            byte[] scratch = new byte[128];
            var first = CityBake.ReadBlock(input, 3, scratch);
            Assert.AreSame(scratch, first.Array);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, first);
            var second = CityBake.ReadBlock(input, 2, scratch);
            Assert.AreSame(scratch, second.Array);
            CollectionAssert.AreEqual(new byte[] { 4, 5 }, second);
            Assert.Throws<EndOfStreamException>(() => CityBake.ReadBlock(input, 1, scratch));
        }

        [Test]
        public void QuittingDisposesPendingHouseWithoutActivatingIt()
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            bool disposed = false;
            System.Collections.IEnumerator Steps()
            {
                try
                {
                    yield return 0;
                    Assert.Fail("House assembly resumed during teardown");
                }
                finally { disposed = true; }
            }
            var fixture = new GameObject("Exiting during district load");
            fixture.SetActive(false);
            try
            {
                var editor = fixture.AddComponent<CourtyardObjectEditor>();
                var type = typeof(CourtyardObjectEditor);
                var pending = Steps();
                Assert.IsTrue(pending.MoveNext());
                type.GetField("houseSteps", flags).SetValue(editor, pending);
                type.GetMethod("OnApplicationQuit", flags).Invoke(editor, null);
                type.GetMethod("RestoreDistricts", flags).Invoke(editor, new object[] { false });
                Assert.IsTrue(disposed);
                Assert.IsNull(type.GetField("houseSteps", flags).GetValue(editor));
            }
            finally { Object.DestroyImmediate(fixture); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TrafficLaunchDefersPropWorkByOneTurnWithoutStarvation(bool collision)
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var impact = typeof(VehicleDamage).GetField("impactFrame",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var prior = impact.GetValue(null);
            var fixture = new GameObject("District budget");
            fixture.SetActive(false);
            try
            {
                var editor = fixture.AddComponent<CourtyardObjectEditor>();
                var type = typeof(CourtyardObjectEditor);
                var prop = System.Activator.CreateInstance(type.GetNestedType("PlacedObject", System.Reflection.BindingFlags.NonPublic));
                var queue = type.GetField("retiring", flags).GetValue(editor);
                queue.GetType().GetMethod("Enqueue").Invoke(queue, new[] { prop });
                type.GetField("districtsReady", flags).SetValue(editor, true);
                var launched = type.GetField("trafficLaunchFrame", flags);
                var step = type.GetMethod("StreamDistricts", flags);
                if (collision) impact.SetValue(null, Time.frameCount);
                else launched.SetValue(editor, Time.frameCount);
                step.Invoke(editor, new object[] { double.PositiveInfinity });
                Assert.AreEqual(1, editor.RetireCount);
                launched.SetValue(editor, Time.frameCount - 1);
                step.Invoke(editor, new object[] { 0d });
                Assert.Zero(editor.RetireCount);
            }
            finally
            {
                impact.SetValue(null, prior);
                Object.DestroyImmediate(fixture);
            }
        }

        [Test]
        public void StreamedSubstationSnowKeepsRoofAndRespondsToWeather()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(Driving.Editor.SubstationInstaller.PrefabPath);
            var position = new Vector3(-129.4f, .1f, 104f);
            var rotation = Quaternion.Euler(0, 27, 0);
            var source = Object.Instantiate(prefab, position, rotation);
            var copy = Object.Instantiate(prefab, position, rotation);
            var path = Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid() + ".bin");
            try
            {
                var cold = source.GetComponent<CourtyardPropSnow>();
                var warm = copy.GetComponent<CourtyardPropSnow>();
                cold.InitialSubstation(path, .12f, true);
                Assert.IsTrue(File.Exists(path));
                warm.InitialSubstation(path, .12f, false, File.ReadAllBytes(path));
                CollectionAssert.AreEqual(cold.CoverMesh.vertices, warm.CoverMesh.vertices);
                CollectionAssert.AreEqual(cold.CoverMesh.triangles, warm.CoverMesh.triangles);
                CollectionAssert.AreEqual(cold.CoverMesh.normals, warm.CoverMesh.normals);
                warm.SetDepth(0f);
                Assert.IsFalse(warm.CoverRenderer.enabled);
                cold.SetDepth(.05f);
                warm.SetDepth(.05f);
                Assert.IsTrue(warm.CoverRenderer.enabled);
                CollectionAssert.AreEqual(cold.CoverMesh.vertices, warm.CoverMesh.vertices);
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(copy);
                File.Delete(path);
            }
        }

        [TestCase((int)CourtyardObjectEditor.Model.Kiosk, 6, "sleepingKiosks")]
        [TestCase((int)CourtyardObjectEditor.Model.Crate, 24, "sleepingCrates")]
        public void SleepingCopiesKeepTheNewestRootsAndClearOnEdit(int id, int capacity, string field)
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var fixture = new GameObject("Sleeping district");
            fixture.SetActive(false);
            try
            {
                var editor = fixture.AddComponent<CourtyardObjectEditor>();
                var type = typeof(CourtyardObjectEditor);
                var itemType = type.GetNestedType("Item", System.Reflection.BindingFlags.NonPublic);
                var propType = type.GetNestedType("PlacedObject", System.Reflection.BindingFlags.NonPublic);
                var recent = (System.Collections.IList)type.GetField(field, flags).GetValue(editor);
                var retire = type.GetMethod("RetireOrKeep", flags);
                var copies = new object[capacity + 1];
                for (int i = 0; i < copies.Length; i++)
                {
                    var item = System.Activator.CreateInstance(itemType);
                    itemType.GetField("model").SetValue(item, id);
                    copies[i] = System.Activator.CreateInstance(propType);
                    propType.GetField("item").SetValue(copies[i], item);
                    if (id == (int)CourtyardObjectEditor.Model.Crate)
                    {
                        var box = new GameObject("Crate");
                        box.transform.SetParent(fixture.transform);
                        var impact = box.AddComponent<CrateImpact>();
                        typeof(CrateImpact).GetMethod("Awake", flags).Invoke(impact, null);
                        box.GetComponent<Rigidbody>().useGravity = false;
                        propType.GetField("root").SetValue(copies[i], box);
                        propType.GetField("crateBody").SetValue(copies[i], impact);
                    }
                    retire.Invoke(editor, new object[] { copies[i], (CourtyardObjectEditor.Model)id });
                    Assert.AreEqual(Mathf.Min(capacity, i + 1), recent.Count);
                    Assert.AreEqual(i == capacity ? 1 : 0, editor.RetireCount);
                }
                Assert.AreSame(copies[1], recent[0]);
                Assert.AreSame(copies[capacity], recent[capacity - 1]);
                type.GetMethod("RestoreDistricts", flags).Invoke(editor, new object[] { false });
                Assert.IsEmpty(recent);
                Assert.AreEqual(0, editor.RetireCount);
            }
            finally { Object.DestroyImmediate(fixture); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CityInteriorsKeepTheSameMaterialsAndWindowControls(bool nine)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            var root = new GameObject("Window batching test");
            var settings = root.AddComponent<KhrushchevkaWorkshop>();
            settings.gazoprovod = nine;
            settings.flatRoof = nine;
            var palette = prefab.GetComponent<KhrushchevkaWorkshop>().palette.CreatePreview(.5f, 1, .3f);
            var original = new ApartmentLights(settings.seed);
            var grouped = new ApartmentLights(settings.seed, grouped: true);
            GameObject separate = null, combined = null;
            try
            {
                separate = new KhrushchevkaWorkshopModel(settings, palette, original).Build();
                settings.placedInWorld = nine;
                combined = new KhrushchevkaWorkshopModel(settings, palette, grouped).Build();
                if (nine) CheckGazoprovodCulling(separate, combined, palette);
                var interior = combined.transform.Find(ApartmentLights.InteriorGroup);
                var mesh = interior.GetComponent<MeshFilter>().sharedMesh;
                var renderer = interior.GetComponent<MeshRenderer>();
                var windows = separate.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("Комната ")).ToArray();
                Assert.AreEqual(settings.ApartmentWindowCount * 2, windows.Length);
                Assert.AreEqual(windows.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.vertexCount), mesh.vertexCount);
                Assert.AreEqual(separate.GetComponent<WindowVents>().Leaves.Length, combined.GetComponent<WindowVents>().Leaves.Length);
                Assert.IsFalse(combined.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.StartsWith("Комната ")));
                foreach (float fraction in new[] { 0f, .32f, 1f, .73f, 0f })
                {
                    original.SetTarget(fraction);
                    grouped.SetTarget(fraction);
                    CollectionAssert.AreEqual(original.Rooms.Select(r => r.lit), grouped.Rooms.Select(r => r.lit));
                    var expected = windows.GroupBy(r => r.sharedMaterial).ToDictionary(g => g.Key,
                        g => g.Sum(r => (int)r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)));
                    var materials = renderer.sharedMaterials;
                    Assert.AreEqual(expected.Count, mesh.subMeshCount);
                    CollectionAssert.AreEquivalent(expected.Keys, materials);
                    for (int i = 0; i < materials.Length; i++)
                        Assert.AreEqual(expected[materials[i]], mesh.GetIndexCount(i));
                }
                var garlands = grouped.CreateGarlands();
                Assert.IsTrue(garlands.GetComponent<MeshRenderer>().sharedMaterial.IsKeywordEnabled("WINDOW_BLINK"));
                var bulbs = garlands.sharedMesh;
                int decorated = Mathf.RoundToInt(settings.ApartmentWindowCount * .2f);
                var blink = bulbs.uv2;
                Assert.AreEqual(bulbs.vertexCount, blink.Length);
                var colors = bulbs.colors;
                var points = bulbs.vertices;
                int solid = 0, curtains = 0, windowsChecked = 0;
                for (int i = 0; i < points.Length;)
                {
                    int end = i;
                    while (end < points.Length && blink[end].x == blink[i].x) end += 4;
                    int count = (end - i) / 4;
                    windowsChecked++;
                    Assert.That(blink[i].x, Is.InRange(.85f, 1.15f));
                    CollectionAssert.Contains(new[] { 10, 36, 42, 48 }, count);
                    int firstCircuit = 0;
                    for (int k = i; k < end; k += 4)
                    {
                        Assert.AreEqual(blink[k], blink[k + 3]);
                        if (blink[k].y == blink[i].y) firstCircuit++;
                        else Assert.AreEqual(1f, blink[k].y - blink[i].y, .00001f);
                    }
                    Assert.AreEqual(count / 2, firstCircuit);
                    if (count > 10)
                    {
                        curtains++;
                        for (int k = i; k < end; k += 24)
                        {
                            var strand = points[k] - points[k + 20];
                            Assert.Greater(strand.y, .6f);
                            Assert.AreEqual(Vector3.up * strand.y, strand);
                        }
                    }
                    if (colors.Skip(i).Take(end - i).Distinct().Count() == 1) solid++;
                    var p = interior.localPosition + points[i];
                    var span = points[end - 4] - points[i];
                    if (Mathf.Abs(span.z) > .5f)
                        Assert.AreEqual(settings.HouseLength / 2 - .215f, Mathf.Abs(p.x), .002f);
                    else
                    {
                        Assert.AreEqual(5.285f, Mathf.Abs(p.z), .002f);
                        Assert.Greater(span.x, .5f);
                    }
                    i = end;
                }
                Assert.AreEqual(decorated, windowsChecked);
                Assert.That(curtains, Is.InRange(decorated / 2 + 1, decorated - 1));
                Assert.That(solid, Is.InRange(1, decorated - 1));
            }
            finally
            {
                foreach (var model in new[] { separate, combined })
                {
                    if (!model) continue;
                    foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                        Object.DestroyImmediate(filter.sharedMesh);
                    Object.DestroyImmediate(model);
                }
                foreach (var material in palette.PreviewInstances()) Object.DestroyImmediate(material);
                Object.DestroyImmediate(root);
            }
        }

        static void CheckGazoprovodCulling(GameObject preview, GameObject city, WorkshopMaterials palette)
        {
            // House 35 and the probe position at the turn on the city route.
            city.transform.SetPositionAndRotation(new Vector3(228.84f, 0, -28.54f), Quaternion.Euler(0, 325, 0));
            var probe = new Bounds(new Vector3(225.44f, 3.06f, -.3f), Vector3.one * 44);
            foreach (var material in new[] { palette.snow, palette.joint })
            {
                var original = preview.GetComponentsInChildren<MeshRenderer>().Single(r => r.sharedMaterial == material);
                var pieces = city.GetComponentsInChildren<MeshRenderer>().Where(r => r.sharedMaterial == material).ToArray();
                Assert.AreEqual(material == palette.snow ? 3 : 2, pieces.Length);
                Assert.AreEqual(1, pieces.Count(r => r.bounds.Intersects(probe)));
                var source = original.GetComponent<MeshFilter>().sharedMesh;
                var meshes = pieces.Select(r => r.GetComponent<MeshFilter>().sharedMesh).ToArray();
                Assert.AreEqual(source.vertexCount, meshes.Sum(m => m.vertexCount));
                Assert.AreEqual((int)source.GetIndexCount(0), meshes.Sum(m => (int)m.GetIndexCount(0)));
                foreach (var piece in pieces)
                {
                    Assert.AreEqual(ShadowCastingMode.Off, piece.shadowCastingMode);
                    Assert.Less(Vector3.Distance(original.transform.localPosition, piece.transform.localPosition), .001f);
                    var mesh = piece.GetComponent<MeshFilter>().sharedMesh;
                    Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat);
                    if (material == palette.snow)
                        Assert.AreEqual(4, mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1));
                }
            }
            var vents = city.GetComponent<WindowVents>();
            foreach (int i in new[] { 0, vents.Leaves.Length - 1 })
            {
                var leaf = vents.Leaves[i];
                var outward = Vector3.Cross(Vector3.up, leaf.across.normalized) * Mathf.Sign(leaf.swing);
                var start = leaf.hinge + leaf.across * .5f + outward * 2;
                Assert.AreEqual(i, vents.Pick(new Ray(city.transform.TransformPoint(start),
                    city.transform.TransformDirection(-outward))));
            }
            city.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        [TestCase("MetalGarage")]
        [TestCase("ShellGarage")]
        public void SavedDentsMatchTheEditorAndLeavePhysicsIntact(string id)
        {
            int seed = System.Guid.NewGuid().GetHashCode();
            string path = GarageDents.BakePath(id == "ShellGarage", seed, 3);
            var prefab = Resources.Load<GameObject>(id);
            var source = Object.Instantiate(prefab);
            var copy = Object.Instantiate(prefab);
            try
            {
                var author = source.AddComponent<GarageDents>();
                author.Apply(seed, 3);
                author.SaveInitial();
                var dents = copy.AddComponent<GarageDents>();
                var collider = copy.GetComponentInChildren<MeshCollider>();
                var filter = collider.GetComponent<MeshFilter>();
                var intact = collider.sharedMesh;
                Assert.IsTrue(dents.ApplyInitial(seed, 3));
                var expected = source.GetComponentInChildren<MeshCollider>().GetComponent<MeshFilter>().sharedMesh;
                CollectionAssert.AreEqual(expected.vertices, filter.sharedMesh.vertices);
                CollectionAssert.AreEqual(expected.triangles, filter.sharedMesh.triangles);
                Assert.AreSame(intact, collider.sharedMesh);
                dents.Apply(seed, 2);
                author.Apply(seed, 2);
                CollectionAssert.AreEqual(expected.vertices, filter.sharedMesh.vertices);
                dents.Apply(seed, 0);
                Assert.AreSame(intact, filter.sharedMesh);
                Assert.IsTrue(dents.ApplyInitial(seed, 3));
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(copy);
                File.Delete(path);
            }
        }

        [Test]
        public void BenchCastsOnlyRemainingBoardsAndRestoresTheirIndependentShadows()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/Bench/Courtyard_Bench.prefab");
            var bench = Object.Instantiate(prefab).GetComponent<BenchMetalWear>();
            try
            {
                void CheckShadow()
                {
                    var mesh = bench.RebuildBoardShadow();
                    Assert.IsNotNull(mesh);
                    var visible = bench.Boards.Where(b => b.enabled).ToArray();
                    Assert.AreEqual(visible.Sum(b => (int)b.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)),
                        (int)mesh.GetIndexCount(0));
                    Assert.IsTrue(visible.All(b => b.shadowCastingMode == ShadowCastingMode.Off));
                    var vertices = mesh.vertices;
                    int i = 0;
                    foreach (var board in visible)
                        foreach (var point in board.GetComponent<MeshFilter>().sharedMesh.vertices)
                            Assert.Less(Vector3.Distance(bench.transform.TransformPoint(vertices[i++]),
                                board.transform.TransformPoint(point)), .0001f);
                }
                bench.transform.SetPositionAndRotation(new Vector3(15, 0, -30), Quaternion.Euler(0, 38, 0));
                CheckShadow();
                bench.SetMissingBoards(2);
                bench.SetBrokenBoards(1);
                CheckShadow();
                bench.SetMissingBoards(bench.Boards.Length);
                Assert.IsNull(bench.RebuildBoardShadow());
                Assert.IsTrue(bench.Boards.All(b => b.shadowCastingMode == ShadowCastingMode.On));
                bench.SetMissingBoards(0);
                CheckShadow();
                bench.enabled = false;
                Assert.IsTrue(bench.Boards.All(b => b.shadowCastingMode == ShadowCastingMode.On));
            }
            finally { Object.DestroyImmediate(bench.gameObject); }
        }

        [Test]
        public void BenchRestoresBrokenAndMissingSlatsAndTheirSnow()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/Bench/Courtyard_Bench.prefab");
            var source = Object.Instantiate(prefab).GetComponent<BenchMetalWear>();
            var copy = Object.Instantiate(prefab).GetComponent<BenchMetalWear>();
            int seed = System.Guid.NewGuid().GetHashCode();
            const float depth = .035f;
            try
            {
                source.variantSeed = copy.variantSeed = seed;
                Assert.IsFalse(source.ApplyInitialBoards(1, 2));
                source.SetSnowDepth(depth);
                Assert.IsTrue(copy.ApplyInitialBoards(1, 2));
                copy.SetSnowDepth(depth);
                Assert.AreEqual(2, copy.BrokenBoardCount);
                Assert.AreEqual(1, copy.Boards.Count(b => !b.enabled));
                for (int i = 0; i < source.Boards.Length; i++)
                {
                    Assert.AreEqual(source.Boards[i].enabled, copy.Boards[i].enabled);
                    CollectionAssert.AreEqual(source.Boards[i].GetComponent<MeshFilter>().sharedMesh.vertices,
                        copy.Boards[i].GetComponent<MeshFilter>().sharedMesh.vertices);
                }
                Mesh Snow(BenchMetalWear bench) =>
                    bench.transform.Find("Снег на скамейке").GetComponent<MeshFilter>().sharedMesh;
                CollectionAssert.AreEqual(Snow(source).vertices, Snow(copy).vertices);
                copy.ApplyInitialBoards(0, 0);
                Assert.Zero(copy.BrokenBoardCount);
                Assert.IsTrue(copy.Boards.All(board => board.enabled));
                Assert.IsTrue(copy.ApplyInitialBoards(1, 2));
                CollectionAssert.AreEqual(Snow(source).vertices, Snow(copy).vertices);
            }
            finally
            {
                var recipe = BenchMetalWear.BoardRecipe(seed, 1, 2);
                File.Delete(CityBake.PathFor("bench1", recipe));
                int detail = BenchDetail.Castings(source.gameObject)[0].sharedMesh.vertexCount;
                File.Delete(CityBake.PathFor("benchsnow1", $"{recipe}|{detail}|{depth:R}"));
                Object.DestroyImmediate(source.gameObject);
                Object.DestroyImmediate(copy.gameObject);
            }
        }

        [TestCase("MetalGarage")]
        [TestCase("ShellGarage")]
        public void GarageRoofRestoresEveryLevelAndWeatherStillWorks(string id)
        {
            var prefab = Resources.Load<GameObject>(id);
            var first = Object.Instantiate(prefab).GetComponent<CourtyardPropSnow>();
            var other = Object.Instantiate(prefab).GetComponent<CourtyardPropSnow>();
            try
            {
                first.InitialRoof(.65f);
                other.InitialRoof(.65f);
                var a = first.CoverMesh.vertices;
                var levels = other.CoverRenderer.GetComponentsInChildren<MeshFilter>();
                Assert.AreEqual(3, levels.Length);
                var originals = first.CoverRenderer.GetComponentsInChildren<MeshFilter>();
                for (int i = 0; i < levels.Length; i++)
                    CollectionAssert.AreEqual(originals[i].sharedMesh.vertices, levels[i].sharedMesh.vertices);
                other.SetDepth(.015f);
                CollectionAssert.AreNotEqual(a, other.CoverMesh.vertices);
                other.SetDepth(0);
                Assert.IsFalse(other.CoverRenderer.enabled);
            }
            finally
            {
                Object.DestroyImmediate(first.gameObject);
                Object.DestroyImmediate(other.gameObject);
            }
        }

        [Test]
        public void SandboxRestoresTheSameFragmentsAtDifferentSliderPositions()
        {
            int seed = System.Guid.NewGuid().GetHashCode();
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/CourtyardSandbox/CourtyardSandbox.fbx");
            var first = Object.Instantiate(prefab).AddComponent<SandboxDamage>();
            var copy = Object.Instantiate(prefab).AddComponent<SandboxDamage>();
            try
            {
                Assert.IsFalse(first.InitializeCity(40, seed));
                Assert.IsTrue(copy.InitializeCity(25, seed));
                foreach (int percent in new[] { 40, 100, 0 })
                {
                    first.SetPercent(percent);
                    copy.SetPercent(percent);
                    var a = first.GetComponentsInChildren<MeshFilter>();
                    var b = copy.GetComponentsInChildren<MeshFilter>();
                    Assert.AreEqual(a.Length, b.Length);
                    for (int i = 0; i < a.Length; i++)
                    {
                        Assert.AreEqual(a[i].GetComponent<MeshRenderer>().enabled, b[i].GetComponent<MeshRenderer>().enabled);
                        Assert.Less(Vector3.Distance(a[i].transform.position, b[i].transform.position), .0001f);
                        CollectionAssert.AreEqual(a[i].sharedMesh.vertices, b[i].sharedMesh.vertices);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(first.gameObject);
                Object.DestroyImmediate(copy.gameObject);
                File.Delete(SandboxDamage.BakePath(seed));
            }
        }

        [Test]
        public void LilacSnowRestoresAllLodsAndSurvivesAWeatherChange()
        {
            var prefab = Resources.Load<GameObject>("WinterLilac");
            var a = Object.Instantiate(prefab);
            var b = Object.Instantiate(prefab);
            var path = Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid() + ".bin");
            try
            {
                CourtyardPropSnow.InitialLilac(a, path, 1);
                Assert.IsTrue(File.Exists(path));
                CourtyardPropSnow.InitialLilac(b, path, 1, ready: File.ReadAllBytes(path));
                var originals = a.GetComponentsInChildren<CourtyardPropSnow>(true);
                var copies = b.GetComponentsInChildren<CourtyardPropSnow>(true);
                Assert.AreEqual(3, copies.Length);
                for (int i = 0; i < originals.Length; i++)
                {
                    Assert.Positive(originals[i].CoverMesh.vertexCount);
                    CollectionAssert.AreEqual(originals[i].CoverMesh.vertices, copies[i].CoverMesh.vertices);
                    copies[i].SetDepth(0);
                    Assert.IsFalse(copies[i].CoverRenderer.enabled);
                    copies[i].SetDepth(.015f);
                    Assert.IsTrue(copies[i].CoverRenderer.enabled);
                }
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
                File.Delete(path);
            }
        }

        [Test]
        public void IkarusWiperMaskIsIndependentOfTheLastBus()
        {
            var a = IkarusWipers.ContactMap();
            var b = IkarusWipers.ContactMap();
            try
            {
                var pixels = a.GetPixelData<byte>(0).ToArray();
                Assert.Contains((byte)255, pixels);
                Assert.IsTrue(pixels.Any(value => value < 254));
                CollectionAssert.AreEqual(pixels, b.GetPixelData<byte>(0).ToArray());
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [TestCase(IndexFormat.UInt16)]
        [TestCase(IndexFormat.UInt32)]
        public void BaseSurfaceDoesNotInheritDrivingDeformation(IndexFormat format)
        {
            var original = new Mesh { indexFormat = format };
            var restored = new Mesh();
            try
            {
                original.vertices = new[] { Vector3.zero, Vector3.forward, Vector3.right, Vector3.one };
                original.triangles = new[] { 0,1,2, 1,3,2 };
                original.RecalculateNormals();
                original.colors = new[] { Color.white, Color.red, Color.blue, Color.cyan };
                original.SetUVs(0, new[] { Vector4.one, Vector4.zero, Vector4.one, Vector4.zero });
                original.SetUVs(1, original.vertices);
                original.bounds = new Bounds(Vector3.one, Vector3.one * 3);
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                CityBake.SaveMesh(writer, original);
                writer.Flush();
                var points = original.vertices;
                points[0] = Vector3.down;
                original.vertices = points;
                buffer.Position = 0;
                using var reader = new BinaryReader(buffer);
                CityBake.LoadMesh(reader, restored);
                Assert.AreEqual(Vector3.zero, restored.vertices[0]);
                Assert.AreEqual(format, restored.indexFormat);
                CollectionAssert.AreEqual(original.triangles, restored.triangles);
                CollectionAssert.AreEqual(original.colors, restored.colors);
                CollectionAssert.AreEqual(original.normals, restored.normals);
                Assert.AreEqual(4, restored.GetVertexAttributeDimension(VertexAttribute.TexCoord0));
                Assert.AreEqual(3, restored.GetVertexAttributeDimension(VertexAttribute.TexCoord1));
                Assert.AreEqual(Vector3.one * 3, restored.bounds.size);
            }
            finally
            {
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(restored);
            }
        }

        [TestCase(IndexFormat.UInt16)]
        [TestCase(IndexFormat.UInt32)]
        public void StreamingReadsMeshFromOffsetWithoutConsumingNextRecord(IndexFormat format)
        {
            var source = new Mesh { indexFormat = format };
            var copy = new Mesh();
            try
            {
                source.vertices = new[] { Vector3.zero, Vector3.forward, Vector3.right };
                source.triangles = new[] { 0, 1, 2 };
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                writer.Write((byte)42);
                CityBake.SaveMesh(writer, source);
                writer.Write(7123);
                writer.Flush();
                var bytes = buffer.ToArray();
                using var reader = new BinaryReader(new MemoryStream(bytes, 1, bytes.Length - 1, false, true));
                Assert.IsTrue(CityBake.LoadMesh(reader, copy));
                Assert.AreEqual(7123, reader.ReadInt32());
                CollectionAssert.AreEqual(source.vertices, copy.vertices);
                CollectionAssert.AreEqual(source.triangles, copy.triangles);
                using var shortReader = new BinaryReader(new MemoryStream(bytes, 1, bytes.Length - 6, false, true));
                Assert.Throws<EndOfStreamException>(() => CityBake.LoadMesh(shortReader, copy));
            }
            finally { Object.DestroyImmediate(source); Object.DestroyImmediate(copy); }
        }

        [TestCase(IndexFormat.UInt16)]
        [TestCase(IndexFormat.UInt32)]
        public void ColdTileCanSkipDetailThenReadItOnReturn(IndexFormat format)
        {
            var mesh = new Mesh { indexFormat = format };
            var restored = new Mesh();
            try
            {
                var vertices = new Vector3[4096];
                vertices[1] = Vector3.forward;
                vertices[2] = Vector3.right;
                mesh.vertices = vertices;
                mesh.triangles = new[] { 0, 1, 2 };
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                CityBake.SaveMesh(writer, mesh);
                writer.Write(1234);
                writer.Flush();
                using var reader = new BinaryReader(buffer);
                buffer.Position = 0;
                Assert.IsFalse(CityBake.LoadMesh(reader, restored, deferLarge: true));
                Assert.Zero(restored.vertexCount);
                Assert.AreEqual(1234, reader.ReadInt32());
                buffer.Position = 0;
                Assert.IsTrue(CityBake.LoadMesh(reader, restored));
                CollectionAssert.AreEqual(vertices, restored.vertices);
                CollectionAssert.AreEqual(mesh.triangles, restored.triangles);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(restored);
            }
        }

        [Test]
        public void CachedSpawnSupportsWheelsBelowLooseSnowAndLetsTheBumperPlough()
        {
            var root = new GameObject("Snow at spawn");
            var shader = Shader.Find("Driving/Street Lab");
            var path = Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid() + ".bin");
            var road = new Street(Feature.Road, new(0, -30), new(0, 30), Profile.Shoulder);
            var plan = new StreetPlan { cover = Cover.Packed, groundSnowCm = 27, snowReliefCm = 0, items = { road } };
            var ground = new StreetGround(root.transform, shader, null, null, null);
            try
            {
                foreach (var _ in ground.BuildSteps(plan, path)) { }
                ground.Drive(true);
                Assert.IsTrue(File.Exists(path));
                var field = new Vector2(35, 5);
                var bank = new Vector2(2.5f, 5);
                float WheelHeight(Vector2 point)
                {
                    var collider = root.GetComponentsInChildren<MeshCollider>().Single(c =>
                        c.name == (point == field ? "Покрытие 30 / 0" : "Покрытие 0 / 0"));
                    Assert.AreNotSame(collider.GetComponent<MeshFilter>().sharedMesh, collider.sharedMesh);
                    Assert.IsTrue(collider.Raycast(new Ray(new Vector3(point.x, 3, point.y), Vector3.down), out var hit, 5));
                    return hit.point.y;
                }
                float coldField = WheelHeight(field), coldBank = WheelHeight(bank);
                Assert.That(coldField, Is.EqualTo(.025f).Within(.001f));
                ground.Dispose();
                ground = new StreetGround(root.transform, shader, null, null, null);
                foreach (var _ in ground.BuildSteps(plan, path)) { }
                ground.Drive(true);
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                float wheelY = WheelHeight(field);
                Assert.That(wheelY, Is.EqualTo(coldField).Within(.001f));
                Assert.That(snow.SnowSurfaceY(field) - wheelY, Is.EqualTo(.245f).Within(.002f));
                var tyre = new Vector3(field.x, wheelY, field.y);
                snow.StampStreetTyre(tyre - Vector3.forward, tyre + Vector3.forward);
                Assert.Less(snow.SnowSurfaceY(field), .08f);

                float bottom = WheelHeight(bank);
                Assert.That(bottom, Is.EqualTo(coldBank).Within(.001f));
                float crest = snow.SnowSurfaceY(bank);
                Assert.Greater(crest - bottom, DeformableSnow.PloughThreshold);
                snow.PushSnow(bank + Vector2.up * .5f, Vector2.up, .84f, Vector2.one * bottom, 1.4f);
                ground.FlushRelief(snow);
                Assert.Less(snow.SnowSurfaceY(bank), crest - .03f);
                Assert.That(WheelHeight(bank), Is.EqualTo(bottom).Within(.001f));
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
                File.Delete(path);
            }
        }

        [Test]
        public void DistrictReleasesBothRoadMeshesAndRecreatesAuthoredMasksAndContact()
        {
            var root = new GameObject("Road streaming");
            var shader = Shader.Find("Driving/Street Lab");
            var path = Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid() + ".bin");
            var road = new Street(Feature.Road, new(250, -20), new(250, 20));
            road.SetLanes(4);
            var trail = new Street(Feature.BootTrail, new(265, 1), new(265, 9));
            trail.stroke = new[] { trail.a, trail.b };
            var plan = new StreetPlan { cover = Cover.Packed, items = { road, trail } };
            var ground = new StreetGround(root.transform, shader, null, null, null);
            var target = new Vector3(255, 0, 5);
            Transform Find(int x) => root.GetComponentsInChildren<MeshFilter>()
                .SingleOrDefault(f => f.name == $"Покрытие {x} / 0")?.transform;
            Texture2D Mask(int x, string name)
            {
                var block = new MaterialPropertyBlock();
                Find(x).GetComponent<Renderer>().GetPropertyBlock(block);
                return (Texture2D)block.GetTexture(name);
            }
            try
            {
                foreach (var _ in ground.BuildSteps(plan, path)) { }
                ground.Drive(true);
                Assert.IsTrue(File.Exists(path));
                Assert.IsTrue(ground.Supported(Vector3.zero, 10));
                Assert.IsFalse(Find(250));
                Assert.Less(ground.ResidentCount, 800);
                ground.EnsureSupport(target, 10);
                var contact = Find(250).GetComponent<MeshCollider>();
                var wheel = contact.sharedMesh;
                var surface = Find(250).GetComponent<MeshFilter>().sharedMesh;
                var paint = Mask(250, "_RoadPaint");
                var steps = Mask(260, "_BootTrail");
                Assert.IsTrue(contact.enabled && wheel && surface && paint && steps);
                var original = wheel.vertices;
                var visible = surface.vertices;
                var painted = paint.GetPixels32();
                var prints = steps.GetPixels32();
                Assert.IsTrue(contact.Raycast(new Ray(target + Vector3.up * 10, Vector3.down), out var hit, 20));
                var traffic = new List<Vector3>();
                for (int i = 0; i < 10; i++) ground.StreamRoads(Vector3.zero, 48, Vector3.zero, traffic);
                Assert.IsFalse(contact || wheel || surface || paint || steps);
                Assert.IsFalse(ground.Supported(target, 5));
                ground.Dispose();
                ground = new StreetGround(root.transform, shader, null, null, null);
                foreach (var _ in ground.BuildSteps(plan, path)) { }
                ground.Drive(true);
                Assert.IsFalse(Find(250));
                // Approach with the camera still elsewhere. Exercise worker reads,
                // mesh uploads and collider cooking before the car can spawn.
                Assert.IsTrue(System.Threading.SpinWait.SpinUntil(() =>
                {
                    ground.StreamRoads(Vector3.zero, 48, target, traffic);
                    return ground.Supported(target, 10);
                }, 5000), "Streamed road never became driveable");
                var restored = Find(250).GetComponent<MeshCollider>();
                Assert.IsTrue(restored.Raycast(new Ray(target + Vector3.up * 10, Vector3.down), out var again, 20));
                Assert.That(again.point.y, Is.EqualTo(hit.point.y).Within(.0001f));
                CollectionAssert.AreEqual(original, restored.sharedMesh.vertices);
                CollectionAssert.AreEqual(visible, Find(250).GetComponent<MeshFilter>().sharedMesh.vertices);
                Assert.IsTrue(Enumerable.SequenceEqual(painted, Mask(250, "_RoadPaint").GetPixels32()));
                Assert.IsTrue(Enumerable.SequenceEqual(prints, Mask(260, "_BootTrail").GetPixels32()));
                ground.SetEditing(true);
                Assert.IsTrue(Find(-400).GetComponent<MeshCollider>().enabled);
                road.SetLanes(0);
                ground.Build(plan);
                Assert.IsFalse(Mask(250, "_RoadPaint"));
            }
            finally
            {
                ground.Dispose();
                Object.DestroyImmediate(root);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void WorkshopEditsInvalidateTheirOwnGeometry()
        {
            var house = new KhrushchevkaWorkshop.ModelSettings { seed = 41, entrances = 4 };
            string first = KhrushchevkaWorkshopModel.BakePath(house);
            house.litWindows = .8f;
            Assert.AreEqual(first, KhrushchevkaWorkshopModel.BakePath(house));
            house.flatRoof = true;
            Assert.AreNotEqual(first, KhrushchevkaWorkshopModel.BakePath(house));
            var plan = new StreetPlan { cover = Cover.Packed };
            string Key() => StreetGround.CachePath(plan);
            var blank = Key();
            plan.items.Add(new Street(Feature.Road, Vector2.zero, Vector2.one * 20));
            var road = Key();
            Assert.AreNotEqual(blank, road);
            plan.groundSnowCm++;
            Assert.AreNotEqual(road, Key());
        }

        [Test]
        public void TopDownWindowFollowsZoomAndLookDirection()
        {
            var eye = new GameObject("Streaming view").AddComponent<Camera>();
            try
            {
                eye.aspect = 1.8f;
                eye.fieldOfView = 35;
                eye.transform.SetPositionAndRotation(Vector3.up * 20, Quaternion.Euler(60,0,0));
                var point = eye.transform.position;
                float near = CourtyardObjectEditor.GroundRadius(eye, ref point);
                Assert.Greater(point.z, 0);
                eye.transform.position = point = Vector3.up * 100;
                Assert.Greater(CourtyardObjectEditor.GroundRadius(eye, ref point), near);
            }
            finally { Object.DestroyImmediate(eye.gameObject); }
        }
    }
}
