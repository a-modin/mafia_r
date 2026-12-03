using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class SceneModeSwitchTests
    {
        [Test]
        public void ApartmentInteriorsEmitLightAtMiddayAndMidnight()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            var materials = prefab.GetComponent<KhrushchevkaWorkshop>().palette.CreatePreview(0f, 0f, 0f);
            try
            {
                foreach (float night in new[] { 1f, 0f })
                {
                    materials.Apply(0f, night, 0f);
                    foreach (var material in materials.roomLights.Concat(materials.backlitFabric))
                    {
                        Assert.That(material.IsKeywordEnabled("_EMISSION"), Is.True, material.name);
                        Assert.That(material.GetColor("_EmissionColor").maxColorComponent,
                            Is.GreaterThan(.05f), material.name);
                    }
                }
            }
            finally
            {
                foreach (var material in materials.PreviewInstances())
                    Object.DestroyImmediate(material);
            }
        }

        [UnityTest]
        public IEnumerator PlaygroundToGameFollowsTheControlledCharacterAndCar()
        {
            yield return new EnterPlayMode();
            var switcher = Object.FindFirstObjectByType<SceneModeSwitch>();
            switcher.SwitchTo(SceneModeSwitch.RagdollPath);
            yield return WaitFor(SceneModeSwitch.RagdollPath);
            var playgroundCamera = Camera.main.GetComponent<TopDownCamera>();
            var playgroundCar = playgroundCamera.target;
            switcher.SwitchTo(SceneModeSwitch.GamePath);
            yield return WaitFor(SceneModeSwitch.GamePath);
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var camera = Camera.main.GetComponent<TopDownCamera>();
            Assert.That(driver.walker.IsWalking);
            Assert.That(camera.target, Is.EqualTo(driver.walker.transform));
            Assert.That(playgroundCamera.target, Is.EqualTo(playgroundCar));

            var car = driver.vehicles[0];
            var door = car.transform.TransformPoint(new Vector3(-1.45f, .1f, .4f));
            driver.walker.SetWalking(true, door);
            Assert.That(driver.BeginEnterNearestVehicle(), Is.True);
            float limit = Time.realtimeSinceStartup + 15;
            while (driver.IsTransitioning && Time.realtimeSinceStartup < limit) yield return null;
            Assert.That(driver.vehicle, Is.EqualTo(car));
            Assert.That(camera.target, Is.EqualTo(car.transform));
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                var start = car.body.position;
                InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
                limit = Time.realtimeSinceStartup + 8;
                while (Vector3.Distance(car.body.position, start) < 1 && Time.realtimeSinceStartup < limit) yield return null;
                Assert.That(driver.Throttle, Is.GreaterThan(.9f));
                Assert.That(Vector3.Distance(car.body.position, start), Is.GreaterThanOrEqualTo(1));
            }
            finally { InputSystem.RemoveDevice(pad); }
            switcher.SwitchTo(SceneModeSwitch.RagdollPath);
            yield return WaitFor(SceneModeSwitch.RagdollPath);
            Assert.That(Camera.main.GetComponent<TopDownCamera>().target, Is.EqualTo(playgroundCar));
            switcher.SwitchTo(SceneModeSwitch.GamePath);
            yield return WaitFor(SceneModeSwitch.GamePath);
            Assert.That(driver.vehicle, Is.EqualTo(car));
            Assert.That(camera.target, Is.EqualTo(car.transform));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ModesKeepTheirOwnStateAcrossSwitches()
        {
            Assert.That(EditorSceneManager.playModeStartScene, Is.Not.Null);
            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene), Is.EqualTo(SceneModeSwitch.GamePath));
            EditorSceneManager.OpenScene(SceneModeSwitch.WorkshopPath);
            yield return new EnterPlayMode();
            var switcher = Object.FindFirstObjectByType<SceneModeSwitch>();
            Assert.That(switcher, Is.Not.Null);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.GamePath));
            Assert.That(UnityEditor.EditorBuildSettings.scenes.First(s => s.enabled).path, Is.EqualTo(SceneModeSwitch.GamePath));
            yield return null;
            switcher.SwitchTo(SceneModeSwitch.ViewerPath);
            yield return WaitFor(SceneModeSwitch.ViewerPath);
            var model = GameObject.Find("Mercedes W140");
            Assert.That(model, Is.Not.Null);
            Assert.That(model.GetComponent<VehicleInteractions>(), Is.Not.Null);
            switcher.SwitchTo(SceneModeSwitch.RagdollPath);
            yield return WaitFor(SceneModeSwitch.RagdollPath);
            switcher.SwitchTo(SceneModeSwitch.BenchWorkshopPath);
            yield return WaitFor(SceneModeSwitch.BenchWorkshopPath);
            var benchWorkshop = Object.FindFirstObjectByType<BenchWorkshop>();
            Assert.That(benchWorkshop, Is.Not.Null);
            benchWorkshop.bench.paintWear = .73f;
            benchWorkshop.bench.Apply();
            var boards = benchWorkshop.bench.Boards;
            Assert.That(boards, Has.Length.EqualTo(24));
            benchWorkshop.SetMissingBoards(4);
            var firstGaps = boards.Where(r => !r.enabled).ToArray();
            AssertBenchFeatures(benchWorkshop, boards, firstGaps);
            Assert.That(firstGaps.Length, Is.EqualTo(4));
            benchWorkshop.SetMissingBoards(8);
            Assert.That(boards.Count(r => !r.enabled), Is.EqualTo(8));
            Assert.That(firstGaps.All(r => !r.enabled), Is.True);
            int originalSeed = benchWorkshop.bench.variantSeed;
            benchWorkshop.bench.variantSeed = originalSeed + 1;
            benchWorkshop.SetMissingBoards(4);
            Assert.That(boards.Where(r => !r.enabled), Is.Not.EquivalentTo(firstGaps));
            benchWorkshop.bench.variantSeed = originalSeed;
            benchWorkshop.SetMissingBoards(4);
            Assert.That(boards.Where(r => !r.enabled), Is.EquivalentTo(firstGaps));
            switcher.SwitchTo(SceneModeSwitch.ViewerPath);
            yield return WaitFor(SceneModeSwitch.ViewerPath);
            var viewer = SceneManager.GetActiveScene();
            var viewerState = new GameObject("Viewer state");
            var viewerHidden = new GameObject("Initially hidden viewer object");
            viewerHidden.SetActive(false);

            float originalShadowDistance = QualitySettings.shadowDistance;
            switcher.SwitchTo(SceneModeSwitch.WorkshopPath);
            yield return WaitFor(SceneModeSwitch.WorkshopPath);
            yield return null;
            var workshop = Object.FindFirstObjectByType<KhrushchevkaWorkshop>();
            Assert.That(workshop, Is.Not.Null);
            Assert.That(workshop.GetComponentsInChildren<MeshFilter>().Length, Is.GreaterThan(10));
            Assert.That(viewerState.activeSelf, Is.False);
            var camera = SceneManager.GetActiveScene().GetRootGameObjects().Select(r => r.GetComponent<Camera>())
                .First(c => c);
            var orbit = (OrbitCamera)typeof(KhrushchevkaWorkshop).GetField("orbit",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(workshop);
            // The test can resume before the first LateUpdate after additive loading.
            workshop.SendMessage("LateUpdate");
            orbit.Move(camera, Vector2.zero, Vector2.zero, -20f, .1f, .25f);
            workshop.SendMessage("LateUpdate");
            float distance = Vector3.Distance(camera.transform.position, new Vector3(0f, 7.3f, 0f));
            Assert.That(distance, Is.GreaterThan(200f));
            Assert.That(QualitySettings.shadowDistance, Is.GreaterThan(distance + 23f));

            var roof = workshop.GetComponentsInChildren<MeshRenderer>()
                .Single(r => r.name == "Оцинкованная скатная кровля");
            var originalMesh = roof.GetComponent<MeshFilter>().sharedMesh;
            float facadeWear = workshop.wear;
            foreach (float amount in new[] { 0f, .3f, 1f })
            {
                workshop.roofWear = amount;
                workshop.RefreshRuntime();
                Assert.That(roof.sharedMaterial.GetFloat("_Wear"), Is.EqualTo(amount));
                Assert.That(roof.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(originalMesh));
                Assert.That(workshop.wear, Is.EqualTo(facadeWear));
            }

            workshop.seed = 23;
            workshop.glazing = .5f;
            workshop.night = 1f;
            workshop.RefreshRuntime();
            yield return null;
            var materials = workshop.GetComponentsInChildren<MeshRenderer>().Select(r => r.sharedMaterial).ToArray();
            var glass = materials.Where(m => m.renderQueue == (int)RenderQueue.Transparent).ToArray();
            Assert.That(glass.Length, Is.EqualTo(Mathf.RoundToInt(workshop.BalconyCount * workshop.glazing)));
            Assert.That(glass.All(m => !m.IsKeywordEnabled("_EMISSION")));
            Assert.That(materials.Distinct().Count(m => m.IsKeywordEnabled("_EMISSION") &&
                m.GetColor("_EmissionColor").maxColorComponent > 0), Is.GreaterThan(4));
            Assert.That(workshop.GetComponentsInChildren<Light>().Count(light => light.enabled), Is.EqualTo(workshop.Sections));

            switcher.SwitchTo(SceneModeSwitch.GamePath);
            yield return WaitFor(SceneModeSwitch.GamePath);
            var courtyard = GameObject.Find("Khrushchevka courtyard");
            var atmosphere = Object.FindFirstObjectByType<WorldAtmosphere>();
            var houses = courtyard.GetComponentsInChildren<KhrushchevkaWorkshop>();
            float houseDeadline = Time.realtimeSinceStartup + 30f;
            while (houses.Length != atmosphere.ConfiguredHouseCount && Time.realtimeSinceStartup < houseDeadline)
            {
                yield return null;
                houses = courtyard.GetComponentsInChildren<KhrushchevkaWorkshop>();
            }
            Assert.That(houses.Length, Is.EqualTo(atmosphere.ConfiguredHouseCount));
            Assert.That(houses.Select(h => h.houseNumber), Does.Contain(12));
            Assert.That(houses.Select(h => h.houseNumber), Does.Contain(14));
            foreach (var house in houses)
            {
                Assert.That(house.GetComponentsInChildren<EntranceDoor>().Length, Is.EqualTo(house.Sections));
                Assert.That(house.GetComponentsInChildren<BoxCollider>().Length, Is.GreaterThan(4));
            }
            AssertCourtyardBenches(houses, atmosphere);

            float previousHour = atmosphere.hour;
            atmosphere.hour = 0;
            atmosphere.ApplyLighting();
            foreach (var house in houses) house.SendMessage("LateUpdate");
            Assert.That(courtyard.GetComponentsInChildren<Light>().Count(light => light.enabled), Is.EqualTo(houses.Sum(h => h.Sections)));
            atmosphere.hour = previousHour;
            atmosphere.ApplyLighting();
            var gameState = new GameObject("Game state");
            Assert.That(workshop.gameObject.activeSelf, Is.False);
            Assert.That(QualitySettings.shadowDistance, Is.EqualTo(originalShadowDistance));

            switcher.SwitchTo(SceneModeSwitch.ViewerPath);
            yield return WaitFor(SceneModeSwitch.ViewerPath);
            Assert.That(SceneManager.GetActiveScene().handle, Is.EqualTo(viewer.handle));
            Assert.That(viewerState.activeSelf, Is.True);
            Assert.That(viewerHidden.activeSelf, Is.False);
            Assert.That(gameState.activeSelf, Is.False);

            switcher.SwitchTo(SceneModeSwitch.WorkshopPath);
            yield return WaitFor(SceneModeSwitch.WorkshopPath);
            Assert.That(workshop.gameObject.activeSelf, Is.True);
            Assert.That(workshop.seed, Is.EqualTo(23));
            Assert.That(workshop.roofWear, Is.EqualTo(1f));
            Assert.That(workshop.night, Is.EqualTo(1f));
            Assert.That(viewerState.activeSelf, Is.False);

            switcher.SwitchTo(SceneModeSwitch.GamePath);
            yield return WaitFor(SceneModeSwitch.GamePath);
            Assert.That(gameState.activeSelf, Is.True);
            Assert.That(SceneManager.sceneCount, Is.EqualTo(5));
            switcher.SwitchTo(SceneModeSwitch.BenchWorkshopPath);
            yield return WaitFor(SceneModeSwitch.BenchWorkshopPath);
            Assert.That(benchWorkshop.bench.paintWear, Is.EqualTo(.73f));
            Assert.That(boards.Where(r => !r.enabled), Is.EquivalentTo(firstGaps));
            benchWorkshop.ResetSettings();
            Assert.That(boards.All(r => r.enabled), Is.True);
            Assert.That(benchWorkshop.bench.paintWear, Is.EqualTo(benchWorkshop.defaults.paintWear));
            yield return new ExitPlayMode();
        }

        static void AssertCourtyardBenches(KhrushchevkaWorkshop[] houses, WorldAtmosphere atmosphere)
        {
            foreach (var house in houses)
            {
                foreach (var bench in house.GetComponentsInChildren<BenchMetalWear>())
                {
                    int entrance = int.Parse(bench.name.Split(' ').Last()) - 1;
                    float doorX = (1 + entrance * 4 - (house.Sections * 4 - 1) * .5f) * 3.5f;
                    var nominal = new Vector3(doorX + 3.2f, 0, -7.2f);
                    Assert.That(Vector3.Distance(bench.transform.localPosition, nominal), Is.InRange(.00001f, .50001f));
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(-90f, bench.transform.localEulerAngles.y)), Is.LessThanOrEqualTo(10.01f));
                }
                var combinations = house.GetComponentsInChildren<BenchMetalWear>()
                    .Select(bench => (bench.Boards.Count(r => !r.enabled), bench.BrokenBoardCount)).ToArray();
                Assert.That(combinations.Distinct().Count(), Is.EqualTo(combinations.Length),
                    $"Repeated bench configuration at house {house.houseNumber}");
            }
            var yardBenches = houses.SelectMany(h => h.GetComponentsInChildren<BenchMetalWear>()).ToArray();
            var missingBoards = yardBenches.Select(b => b.Boards.Count(r => !r.enabled)).ToArray();
            int entranceCount = houses.Sum(h => h.Sections);
            Assert.That(yardBenches.Length, Is.GreaterThan(0).And.LessThan(entranceCount));
            Assert.That(missingBoards, Does.Contain(0));
            Assert.That(missingBoards, Does.Contain(3));
            Assert.That(missingBoards.All(n => n <= 3), Is.True);
            Assert.That(yardBenches.Any(b => b.BrokenBoardCount == 3), Is.True);
            Assert.That(yardBenches.All(b => b.BrokenBoardCount <= 3), Is.True);
            float prefabRust = houses[0].courtyardBenchPrefab.GetComponent<BenchMetalWear>().rust;
            Assert.That(yardBenches.All(b => Mathf.Abs(b.rust - prefabRust) <= .071f), Is.True);
            Assert.That(yardBenches.Max(b => b.rust) - yardBenches.Min(b => b.rust),
                Is.GreaterThan(.04f));
            var lowMesh = BenchDetail.Variant(BenchDetail.Minimum);
            Assert.That(lowMesh, Is.Not.Null);
            foreach (var bench in yardBenches)
            {
                var castings = BenchDetail.Castings(bench.gameObject);
                Assert.That(castings.Length, Is.EqualTo(2));
                Assert.That(castings.All(f => f.sharedMesh == lowMesh), Is.True);
            }
            float worldSnow = houses[0].snowAmount;
            try
            {
                foreach (float amount in new[] { 0f, .4f, 1f })
                {
                    atmosphere.SetHouseSnowAmount(amount);
                    foreach (var bench in yardBenches)
                        Assert.That(bench.GetComponent<BenchSnow>().Depth,
                            Is.EqualTo(BenchSnow.MaxDepth * amount).Within(.0001f));
                }
            }
            finally { atmosphere.SetHouseSnowAmount(worldSnow); }

            var sample = yardBenches.First(b => b.BrokenBoardCount == 0);
            Vector3 min = Vector3.one * float.PositiveInfinity, max = -min;
            Vector3 InBenchSpace(MeshRenderer mesh, Vector3 vertex) =>
                sample.transform.InverseTransformPoint(mesh.transform.TransformPoint(vertex));
            foreach (var mesh in sample.GetComponentsInChildren<MeshRenderer>().Where(r => r.name != "Снег на скамейке"))
            {
                var bounds = mesh.localBounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = InBenchSpace(mesh, new Vector3(
                        (corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                        (corner & 4) == 0 ? bounds.min.z : bounds.max.z));
                    min = Vector3.Min(min, point);
                    max = Vector3.Max(max, point);
                }
            }
            var size = Vector3.Scale(max - min, sample.transform.lossyScale);
            var seat = sample.Boards.Single(r => r.name == "Seat_Board_05");
            float seatHeight = (InBenchSpace(seat, seat.localBounds.center).y - min.y) *
                sample.transform.lossyScale.y;
            var door = houses[0].GetComponentInChildren<EntranceDoor>().GetComponent<BoxCollider>();
            float doorHeight = door.size.y * door.transform.lossyScale.y;
            var player = Object.FindFirstObjectByType<WalkingPlayer>(FindObjectsInactive.Include);
            var capsule = player.GetComponent<CharacterController>();
            float playerHeight = capsule.height * capsule.transform.lossyScale.y;
            Debug.Log($"BENCH_SCALE length={size.x:F2} height={size.y:F2} depth={size.z:F2} " +
                $"seat_mid={seatHeight:F2} door={doorHeight:F2} player={playerHeight:F2} " +
                $"benches={yardBenches.Length}/{entranceCount} damaged={missingBoards.Count(n => n > 0)} " +
                $"gaps=[{string.Join(",", missingBoards)}] " +
                $"seat_breaks=[{string.Join(",", yardBenches.Select(b => b.BrokenBoardCount))}] " +
                $"casting_triangles={lowMesh.GetIndexCount(0) / 3}");
            Assert.That(size.x / playerHeight, Is.InRange(.85f * 1.3f, 1.20f * 1.3f));
            Assert.That(size.y / doorHeight, Is.InRange(.37f, .55f));
            Assert.That(seatHeight / playerHeight, Is.InRange(.20f, .30f));
        }

        static void AssertBenchFeatures(BenchWorkshop benchWorkshop, MeshRenderer[] boards, MeshRenderer[] firstGaps)
        {
            int fullDetail = benchWorkshop.TriangleCount;
            var castings = benchWorkshop.bench.GetComponentsInChildren<MeshFilter>()
                .Where(f => f.name.StartsWith("Iron_")).ToArray();
            var fullCastingMeshes = castings.Select(f => f.sharedMesh).ToArray();
            benchWorkshop.SetDetailLevel(4);
            Assert.That(benchWorkshop.TriangleCount, Is.LessThan(fullDetail / 2));
            for (int i = 0; i < castings.Length; i++)
            {
                Assert.That(castings[i].sharedMesh.isReadable, Is.True);
                Assert.That(Vector3.Distance(castings[i].sharedMesh.bounds.size, fullCastingMeshes[i].bounds.size),
                    Is.LessThan(.025f * fullCastingMeshes[i].bounds.size.magnitude));
            }
            benchWorkshop.SetDetailLevel(0);
            Assert.That(benchWorkshop.TriangleCount, Is.EqualTo(fullDetail));
            var plankFilters = boards.Select(r => r.GetComponent<MeshFilter>()).ToArray();
            Assert.That(plankFilters.All(f => f && f.sharedMesh), Is.True);
            var originalPlanks = new Mesh[plankFilters.Length];
            for (int i = 0; i < plankFilters.Length; i++) originalPlanks[i] = plankFilters[i].sharedMesh;
            benchWorkshop.SetBrokenBoards(3);
            var fractures = benchWorkshop.bench.GetComponent<BenchBreaks>();
            Assert.That(boards.Count(r => fractures.TryGetGap(r, out _)), Is.EqualTo(3));
            Assert.That(firstGaps.Any(r => fractures.TryGetGap(r, out _)), Is.False);
            Assert.That(plankFilters.Where((f, i) => f.sharedMesh != originalPlanks[i]).Count(),
                Is.EqualTo(3));
            var finish = new MaterialPropertyBlock();
            foreach (var board in boards)
            {
                board.GetPropertyBlock(finish);
                Assert.That(finish.GetFloat("_HasFracture"),
                    Is.EqualTo(fractures.TryGetGap(board, out _) ? 1f : 0f));
            }
            benchWorkshop.SetBrokenBoards(0);
            Assert.That(plankFilters.Select(f => f.sharedMesh), Is.EqualTo(originalPlanks));
            foreach (var board in boards)
            {
                board.GetPropertyBlock(finish);
                Assert.That(finish.GetFloat("_HasFracture"), Is.Zero);
            }

            benchWorkshop.SetMissingBoards(0);
            benchWorkshop.SetBrokenBoards(boards.Length);
            Assert.That(benchWorkshop.bench.BrokenBoardCount, Is.EqualTo(10));
            Assert.That(boards.Any(r => !BenchMetalWear.IsSeatBoard(r) && fractures.TryGetGap(r, out _)), Is.False);
            foreach (var slat in boards.Where(BenchMetalWear.IsSeatBoard))
            {
                var fragmentMesh = slat.GetComponent<MeshFilter>().sharedMesh;
                var points = fragmentMesh.vertices;
                var original = new System.Collections.Generic.List<Vector3>();
                var masks = new System.Collections.Generic.List<Vector2>();
                fragmentMesh.GetUVs(2, original);
                fragmentMesh.GetUVs(1, masks);
                float left = float.PositiveInfinity, right = float.PositiveInfinity;
                Assert.That(fractures.TryGetFracture(slat, out var shape), Is.True);
                float breakX = shape.restBounds.min.x + shape.restBounds.size.x * (shape.gap.x + shape.gap.y) * .5f;
                var toBench = benchWorkshop.bench.transform.worldToLocalMatrix * slat.transform.localToWorldMatrix;
                for (int i = 0; i < points.Length; i++)
                {
                    if (masks[i].x >= 0) continue;
                    float y = toBench.MultiplyPoint3x4(points[i]).y;
                    if (original[i].x < breakX) left = Mathf.Min(left, y);
                    else right = Mathf.Min(right, y);
                }
                Assert.That(left, Is.EqualTo(benchWorkshop.bench.BreakGroundHeight).Within(.002f));
                Assert.That(right, Is.EqualTo(benchWorkshop.bench.BreakGroundHeight).Within(.002f));
            }
            benchWorkshop.SetBrokenBoards(0);
            benchWorkshop.SetMissingBoards(firstGaps.Length);

            benchWorkshop.SetSnowDepth(0);
            var cover = benchWorkshop.bench.transform.Find("Снег на скамейке");
            Assert.That(cover, Is.Not.Null);
            var snow = cover.GetComponent<MeshRenderer>();
            Assert.That(snow.enabled, Is.False);
            benchWorkshop.SetSnowDepth(.01f);
            Assert.That(snow.enabled, Is.True);
            Assert.That(snow.sharedMaterial.shader.name, Is.EqualTo("Driving/Bench Snow"));
            var snowMesh = snow.GetComponent<MeshFilter>().sharedMesh;
            var thinSnow = snowMesh.vertices;
            benchWorkshop.SetSnowDepth(.05f);
            var unmergedSnow = snowMesh.vertices;
            Assert.That(unmergedSnow.Length, Is.EqualTo(thinSnow.Length));
            Assert.That(unmergedSnow.Zip(thinSnow, (thick, thin) =>
                new Vector2(thick.x - thin.x, thick.z - thin.z).sqrMagnitude).Max(), Is.LessThan(1e-10f));
            Assert.That(unmergedSnow.Zip(thinSnow, (thick, thin) => thick.y - thin.y).Max(), Is.GreaterThan(.035f));
            benchWorkshop.SetSnowDepth(.10f);
            var deepSnow = snowMesh.vertices;
            Assert.That(deepSnow.Length, Is.GreaterThan(unmergedSnow.Length),
                "Thick snow builds bridges between adjacent slats");
            int snowWithGaps = snowMesh.vertexCount;
            benchWorkshop.SetMissingBoards(boards.Length);
            Assert.That(snow.enabled, Is.True, "Snow remains on both castings when all timber is removed");
            Assert.That(snowMesh.vertices.Any(v => v.x < -.78f && v.y > .92f), Is.True);
            Assert.That(snowMesh.vertices.Any(v => v.x > .78f && v.y > .92f), Is.True);
            int castingVertexCount = snowMesh.vertexCount;
            var boardSnow = deepSnow.Skip(castingVertexCount).ToArray();
            foreach (var casting in castings)
            {
                var surface = new BenchCastingSnow(benchWorkshop.bench.transform, casting);
                Assert.That(boardSnow.Count(v => surface.TrySnowHeight(v.x, v.z, .10f, out float y) &&
                    Mathf.Abs(v.y - y - .0004f) < .0001f), Is.GreaterThan(30),
                    "The snow on the board ends reaches the snow on each casting");
            }
            benchWorkshop.SetMissingBoards(0);
            Assert.That(snowMesh.vertexCount, Is.GreaterThan(snowWithGaps));
            benchWorkshop.SetMissingBoards(4);
            Assert.That(snowMesh.vertexCount, Is.EqualTo(snowWithGaps));
        }

        [Test]
        public void ApartmentLightsSwitchOneRoomAtNightAndRespectTheSlider()
        {
            var fixture = new GameObject("Apartment light test");
            try
            {
                var lights = new ApartmentLights(447);
                var rooms = Enumerable.Range(0, 90).Select(i =>
                {
                    var room = lights.Add(null, null, out var group);
                    var child = new GameObject(group);
                    child.transform.SetParent(fixture.transform);
                    lights.Bind(group, child.AddComponent<MeshRenderer>());
                    return room;
                }).ToArray();
                foreach (float fraction in new[] { 0f, .01f, .32f, .5f, .99f, 1f })
                {
                    lights.SetTarget(fraction);
                    int target = Mathf.RoundToInt(fraction * rooms.Length);
                    Assert.That(rooms.Count(r => r.lit), Is.EqualTo(target));
                    for (int i = 0; i < 20; i++)
                    {
                        var before = rooms.Select(r => r.lit).ToArray();
                        lights.Tick(31f, 0f);
                        Assert.That(rooms.Select(r => r.lit), Is.EqualTo(before));
                        lights.Tick(31f, 1f);
                        int changes = rooms.Where((r, j) => r.lit != before[j]).Count();
                        Assert.That(changes, Is.EqualTo(target == 0 || target == 90 ? 0 : 1));
                        Assert.That(Mathf.Abs(rooms.Count(r => r.lit) - target), Is.LessThanOrEqualTo(1));
                    }
                }
            }
            finally { Object.DestroyImmediate(fixture); }
        }

        [Test]
        public void EntranceBulbsVaryInStrengthAndOccasionallyFlicker()
        {
            var fixture = new GameObject("Lamp test");
            try
            {
                var spot = fixture.AddComponent<Light>();
                var bulb = fixture.AddComponent<MeshRenderer>();
                var lamp = fixture.AddComponent<EntranceLamp>();
                var properties = new MaterialPropertyBlock();
                int flickering = 0;
                for (int seed = 0; seed < 256; seed++)
                {
                    lamp.Configure(spot, bulb, new System.Random(seed ^ 0x5D91AD), 1f);
                    float min = float.MaxValue, max = 0;
                    int deepDips = 0;
                    bool wasDim = false;
                    for (int frame = 0; frame < 360; frame++)
                    {
                        lamp.ApplyAtTime(frame / 30f);
                        bool dim = spot.intensity < .3f;
                        if (dim && !wasDim) deepDips++;
                        wasDim = dim;
                        min = Mathf.Min(min, spot.intensity);
                        max = Mathf.Max(max, spot.intensity);
                    }
                    Assert.That(max, Is.InRange(2.2f * .8f, 2.2f * 1.2f));
                    if (min < max * .9f)
                    {
                        flickering++;
                        Assert.That(min, Is.LessThanOrEqualTo(max * .101f));
                        Assert.That(deepDips, Is.GreaterThanOrEqualTo(5));
                    }
                    bulb.GetPropertyBlock(properties);
                    Assert.That(properties.GetColor("_EmissionColor").r,
                        Is.EqualTo(spot.intensity * .51f / 2.2f).Within(.0001f));
                }
                Assert.That(flickering, Is.InRange(28, 49));
                lamp.SetNight(0);
                Assert.That(spot.enabled, Is.False);
                Assert.That(spot.intensity, Is.Zero);
            }
            finally { Object.DestroyImmediate(fixture); }
        }

        static IEnumerator WaitFor(string path)
        {
            float deadline = Time.realtimeSinceStartup + 15;
            while (SceneManager.GetActiveScene().path != path && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(path));
        }
    }
}
