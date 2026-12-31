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
        public void LastSceneRestoresOnlyAvailableGameTabs()
        {
            const string key = SceneModeSwitch.LastSceneKey;
            bool existed = PlayerPrefs.HasKey(key);
            string previous = PlayerPrefs.GetString(key);
            try
            {
                PlayerPrefs.DeleteKey(key);
                Assert.AreEqual(SceneModeSwitch.StartupPath, SceneModeSwitch.LastScenePath);
                SceneModeSwitch.RememberScene(SceneModeSwitch.CourtyardPath);
                Assert.AreEqual(SceneModeSwitch.CourtyardPath, SceneModeSwitch.LastScenePath);
                AssertStartScene(SceneModeSwitch.CourtyardPath);
                SceneModeSwitch.RememberScene(SceneModeSwitch.SparringPath);
                AssertStartScene(SceneModeSwitch.SparringPath);
                SceneModeSwitch.RememberScene(SceneModeSwitch.ViewerPath);
                SceneModeSwitch.RememberScene("Assets/Unrelated.unity");
                Assert.AreEqual(SceneModeSwitch.ViewerPath, SceneModeSwitch.LastScenePath);
                PlayerPrefs.SetString(key, SceneModeSwitch.GamePath);
                Assert.AreEqual(SceneModeSwitch.StartupPath, SceneModeSwitch.LastScenePath);
                PlayerPrefs.SetString(key, "Assets/Deleted.unity");
                Assert.AreEqual(SceneModeSwitch.StartupPath, SceneModeSwitch.LastScenePath);
            }
            finally
            {
                if (existed) PlayerPrefs.SetString(key, previous);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
                Driving.Editor.DrivingFirstOpen.SetStartScene();
            }

            static void AssertStartScene(string expected)
            {
                Driving.Editor.DrivingFirstOpen.SetStartScene();
                Assert.AreEqual(expected, SceneModeSwitch.LastScenePath);
                Assert.AreEqual(Application.isBatchMode ? expected : SceneModeSwitch.LoadingPath,
                    UnityEditor.AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            }
        }

        [Test]
        public void CityCatalogHasTwentyThumbnailsAndButtonFillsAreSolid()
        {
            var atlas = Resources.Load<Texture2D>("CityCatalog");
            Assert.IsNotNull(atlas);
            Assert.AreEqual((5 * 288, 4 * 192), (atlas.width, atlas.height));
            Assert.AreEqual(1, atlas.mipmapCount);
            var fill = FlatButtons.Background(FlatButtons.Selected);
            try
            {
                var middle = fill.GetPixel(6, 6);
                for (int i = 0; i < fill.width; i++)
                {
                    Assert.AreEqual(middle, fill.GetPixel(6, i));
                    Assert.AreEqual(middle, fill.GetPixel(i, 6));
                }
                Assert.Greater(middle.r, middle.b);
            }
            finally { Object.DestroyImmediate(fill); }
        }

        [Test]
        public void CityScrollbarIsHalfWidthWithoutArrowButtons()
        {
            var skin = Object.Instantiate(UnityEditor.EditorGUIUtility.GetBuiltinSkin(UnityEditor.EditorSkin.Game));
            var width = skin.verticalScrollbar.fixedWidth;
            try
            {
                typeof(FlatButtons).GetMethod("StyleScrollBar", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { skin, Texture2D.whiteTexture });
                Assert.Greater(skin.verticalScrollbar.fixedWidth, 0);
                Assert.AreEqual(Mathf.Round(width / 2), skin.verticalScrollbar.fixedWidth);
                Assert.AreEqual(skin.verticalScrollbar.fixedWidth, skin.verticalScrollbarThumb.fixedWidth);
                foreach (var arrow in new[] { skin.verticalScrollbarUpButton, skin.verticalScrollbarDownButton })
                {
                    Assert.AreEqual(0, arrow.fixedHeight);
                    Assert.IsNull(arrow.normal.background);
                }
            }
            finally { Object.DestroyImmediate(skin); }
        }

        [Test]
        public void CityToolbarHasSevenNativeSizeIcons()
        {
            var icons = Resources.Load<Texture2D>("CityTools");
            Assert.IsNotNull(icons);
            Assert.AreEqual((168, 24), (icons.width, icons.height));
            Assert.AreEqual(1, icons.mipmapCount);
        }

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
            if (switcher.IsLoading) yield return WaitFor(SceneModeSwitch.LastScenePath);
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
        public IEnumerator StartsInSparringAndCanSwitchToTheGameAndBack()
        {
            Assert.That(UnityEditor.EditorBuildSettings.scenes.First(s => s.enabled).path, Is.EqualTo(SceneModeSwitch.LoadingPath));
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(SceneModeSwitch.LoadingPath);
            SceneModeSwitch.RememberScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            yield return WaitFor(SceneModeSwitch.SparringPath);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.SparringPath));
            var arena = Object.FindFirstObjectByType<SparringArena>();
            Assert.That(arena, Is.Not.Null);
            Assert.That(Object.FindFirstObjectByType<CourtyardObjectEditor>(), Is.Null);
            var switcher = Object.FindFirstObjectByType<SceneModeSwitch>();
            switcher.SwitchTo(SceneModeSwitch.GamePath);
            yield return WaitFor(SceneModeSwitch.GamePath);
            Assert.IsTrue(Object.FindFirstObjectByType<VehicleInput>().walker.IsWalking);
            float speed = Time.timeScale;
            switcher.SwitchTo(SceneModeSwitch.CourtyardPath);
            Assert.IsTrue(switcher.IsLoading);
            yield return WaitFor(SceneModeSwitch.CourtyardPath);
            Assert.AreEqual(speed, Time.timeScale);
            Assert.IsTrue(Object.FindFirstObjectByType<CourtyardObjectEditor>().isActiveAndEnabled);
            switcher.SwitchTo(SceneModeSwitch.SparringPath);
            yield return WaitFor(SceneModeSwitch.SparringPath);
            Assert.AreSame(arena, Object.FindFirstObjectByType<SparringArena>());
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ShiftBOpensPlacementFromGameplay()
        {
            yield return EnterSparring();
            var switcher = Object.FindFirstObjectByType<SceneModeSwitch>();
            foreach (var path in new[] { SceneModeSwitch.GamePath, SceneModeSwitch.CourtyardPath })
            {
                switcher.SwitchTo(path);
                yield return WaitFor(path);
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                var camera = Camera.main.GetComponent<TopDownCamera>();
                camera.SetFreeMode(false);
                editor.HandlePlacementShortcut(true);
                Assert.AreSame(editor, SceneModeSwitch.PlacementEditor, path);
                editor.GridVisible = true;
                var point = new Vector3(1.34f, .12f, -2.86f);
                Assert.AreEqual(point, editor.SnapPoint(point));
                yield return null;
                Assert.IsTrue(Resources.Load<Shader>("CityGrid").isSupported);
                editor.GridVisible = false;
                editor.GridSnap = true;
                Assert.AreEqual(new Vector3(1.5f, .12f, -3), editor.SnapPoint(point));
                editor.GridSnap = false;
                editor.HandlePlacementShortcut(true);
                Assert.IsNull(SceneModeSwitch.PlacementEditor);
                Assert.IsFalse(camera.FreeMode, path);
                Assert.IsTrue(SceneModeSwitch.InterfaceVisible);
                SceneModeSwitch.InterfaceVisible = false;
                try
                {
                    editor.HandlePlacementShortcut(false);
                    Assert.IsFalse(camera.FreeMode, path);
                    editor.HandlePlacementShortcut(true);
                    yield return null;
                    Assert.AreSame(editor, SceneModeSwitch.PlacementEditor, path);
                    if (path == SceneModeSwitch.CourtyardPath)
                    {
                        editor.EnterRoads();
                        Assert.IsTrue(SceneModeSwitch.InterfaceVisible);
                        editor.ExitRoads(true);
                        Assert.AreSame(editor, SceneModeSwitch.PlacementEditor);
                    }
                    editor.HandlePlacementShortcut(true);
                    Assert.IsFalse(camera.FreeMode, path);
                    Assert.IsFalse(SceneModeSwitch.InterfaceVisible, path);
                }
                finally { SceneModeSwitch.InterfaceVisible = true; }
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RoadAndPlacementEditorsShareFreeFlightAndFraming()
        {
            yield return EnterSparring();
            Object.FindFirstObjectByType<SceneModeSwitch>().SwitchTo(SceneModeSwitch.CourtyardPath);
            yield return WaitFor(SceneModeSwitch.CourtyardPath);
            yield return null;
            var camera = Camera.main;
            var editor = camera.GetComponent<CourtyardObjectEditor>();
            var roads = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
            var start = new Vector3(17, 41, -20);
            var rotation = Quaternion.Euler(33, 64, 0);
            camera.transform.SetPositionAndRotation(start, rotation);
            var atmosphere = Object.FindFirstObjectByType<WorldAtmosphere>();
            float initialHour = atmosphere.hour;
            bool initialSnow = atmosphere.SnowfallActive;
            editor.SetPlacement(true);
            Assert.AreEqual(12, atmosphere.hour);
            Assert.IsFalse(atmosphere.SnowfallActive);
            editor.SetEditorNight(true);
            var projection = camera.projectionMatrix;
            editor.EnterRoads();
            yield return null;
            Assert.AreSame(roads.view, Camera.main);
            Assert.AreSame(roads, Streets.StreetWorkshop.ActiveYard);
            Assert.IsTrue(atmosphere.isActiveAndEnabled);
            Assert.IsFalse(atmosphere.SnowfallActive);
            Assert.IsFalse(atmosphere.snow.isPlaying);
            Assert.AreEqual(0, atmosphere.hour);
            Assert.AreEqual(camera.clearFlags, roads.view.clearFlags);
            Assert.AreSame(camera.GetComponent<CameraFinish>().finish, roads.view.GetComponent<CameraFinish>().finish);
            editor.SetEditorNight(false);
            Assert.Less(Vector3.Distance(start, roads.view.transform.position), .001f);
            Assert.Less(Quaternion.Angle(rotation, roads.view.transform.rotation), .05f);
            Assert.AreEqual(camera.rect, roads.view.rect);
            Assert.AreEqual(projection, roads.view.projectionMatrix);
            roads.MoveEditorCamera(new GamepadControls.Frame { Move = Vector2.up }, .1f);
            var next = start + rotation * Vector3.forward * 1.2f;
            Assert.Less(Vector3.Distance(next, roads.view.transform.position), .001f);
            roads.MoveEditorCamera(new GamepadControls.Frame { Throttle = 1, RunHeld = true, Look = Vector2.left }, .1f);
            next += Vector3.up * 6f;
            editor.ExitRoads(true);
            yield return null;
            Assert.AreSame(camera, Camera.main);
            Assert.IsTrue(editor.MenuOpen);
            Assert.Less(Vector3.Distance(next, camera.transform.position), .001f);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(33, 52, 0), camera.transform.rotation), .05f);
            Assert.AreEqual(12, atmosphere.hour);
            Assert.IsFalse(atmosphere.SnowfallActive);
            editor.SetPlacement(false);
            Assert.AreEqual(initialHour, atmosphere.hour);
            Assert.AreEqual(initialSnow, atmosphere.SnowfallActive);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator YoungWomanKeepsHerPlacementAfterReload()
        {
            yield return EnterSparring();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            string key = TestYard.Key;
            bool hadYard = PlayerPrefs.HasKey(key);
            string previous = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                yield return WaitFor(SceneModeSwitch.CourtyardPath);
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                editor.Place(CourtyardObjectEditor.Model.FsbOfficer, new Vector3(12, .02f, 12));
                editor.Place(CourtyardObjectEditor.Model.FsbCoat, new Vector3(13.5f, .02f, 12));
                editor.Place(CourtyardObjectEditor.Model.ElderlyMan, new Vector3(15, .02f, 12));
                editor.Place(CourtyardObjectEditor.Model.YoungWoman, new Vector3(18, .02f, 12));
                editor.SetSelectedYaw(92);
                editor.SetPlacement(false);
                yield return null;
                modes.RestartGame();
                float deadline = Time.realtimeSinceStartup + 45;
                while ((editor || modes.IsLoading) && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(editor == null);
                yield return null;
                var yard = GameObject.Find(CourtyardHouseLayout.PlaygroundName).transform;
                var suit = yard.Find("ФСБ · пиджак");
                var coat = yard.Find("ФСБ · пальто");
                Assert.That(suit.position.x, Is.EqualTo(12).Within(.01f));
                Assert.That(coat.position.x, Is.EqualTo(13.5f).Within(.01f));
                Assert.IsNull(suit.GetComponentInChildren<Cloth>());
                Assert.IsTrue(coat.GetComponentInChildren<Cloth>().enabled);
                Assert.IsNull(suit.GetComponentInChildren<OfficerSmoking>());
                var smoker = coat.GetComponentInChildren<OfficerSmoking>();
                Assert.IsNotNull(smoker.Held);
                var officer = coat.GetComponent<WalkingPlayer>();
                officer.ApplyBlast(Vector3.right * 2);
                yield return null;
                Assert.IsNull(smoker.Held);
                Assert.IsNotNull(smoker.Discarded);
                var elder = yard.Find("Дедушка").GetComponent<WalkingPlayer>();
                Assert.IsTrue(elder.stationaryPedestrian);
                Assert.That(elder.transform.position.x, Is.EqualTo(15).Within(.01f));
                Assert.IsTrue(elder.animator.isHuman);
                var girl = yard.Find("Девушка").GetComponent<WalkingPlayer>();
                Assert.IsTrue(girl.stationaryPedestrian);
                Assert.IsEmpty(girl.patrolWaypoints);
                Assert.That(girl.transform.position.x, Is.EqualTo(18).Within(.01f));
                Assert.That(girl.transform.position.z, Is.EqualTo(12).Within(.01f));
                Assert.That(girl.transform.eulerAngles.y, Is.EqualTo(92).Within(.01f));
                modes.SwitchTo(SceneModeSwitch.SparringPath);
                yield return WaitFor(SceneModeSwitch.SparringPath);
            }
            finally
            {
                if (hadYard) PlayerPrefs.SetString(key, previous);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GrandmotherKeepsHerSeatAfterReload()
        {
            yield return EnterSparring();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            string key = TestYard.Key;
            bool hadYard = PlayerPrefs.HasKey(key);
            string previous = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                yield return WaitFor(SceneModeSwitch.CourtyardPath);
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                Assert.IsNotNull(Resources.Load<Texture2D>("GrandmotherPreview"));
                editor.Place(CourtyardObjectEditor.Model.Grandmother, new Vector3(19, .02f, 12));
                editor.SetSelectedYaw(90);
                (Color coat, Color scarf, float weave) Outfit(Transform actor)
                {
                    var renderer = actor.GetComponentInChildren<SkinnedMeshRenderer>();
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block);
                    return (block.GetColor("_Coat"), block.GetColor("_Scarf"), block.GetFloat("_Weave"));
                }
                var first = Object.FindFirstObjectByType<SeatedGrandmother>().transform;
                var original = Outfit(first);
                editor.ChangeGrandmotherOutfit();
                var chosen = Outfit(first);
                Assert.AreNotEqual(original.coat, chosen.coat);
                Assert.That(chosen.weave, Is.InRange(1f, 4f));
                editor.Place(CourtyardObjectEditor.Model.Grandmother, new Vector3(-19, .02f, 12));
                var other = Object.FindObjectsByType<SeatedGrandmother>(FindObjectsSortMode.None)
                    .Single(g => g.transform != first);
                Assert.AreNotEqual(chosen.coat, Outfit(other.transform).coat);
                Assert.AreEqual(chosen, Outfit(first));
                editor.SetPlacement(false);
                yield return null;
                modes.RestartGame();
                float deadline = Time.realtimeSinceStartup + 45;
                while ((editor || modes.IsLoading) && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(editor == null);
                yield return null;
                var playground = GameObject.Find(CourtyardHouseLayout.PlaygroundName).transform;
                var grandmother = playground.GetComponentsInChildren<SeatedGrandmother>()
                    .Single(g => g.transform.position.x > 0).transform;
                Assert.AreEqual(chosen, Outfit(grandmother));
                Assert.IsNotNull(grandmother);
                Assert.That(grandmother.eulerAngles.y, Is.EqualTo(90).Within(.01f));
                Assert.That(grandmother.position.x, Is.EqualTo(19).Within(.01f));
                Assert.IsNotNull(grandmother.GetComponentInChildren<BenchMetalWear>());
                var seated = grandmother.GetComponentInChildren<SkinnedMeshRenderer>();
                var posed = new Mesh();
                seated.BakeMesh(posed, false);
                var heights = posed.vertices.Select(v => (seated.transform.position + seated.transform.rotation * v).y).ToArray();
                Object.Destroy(posed);
                Assert.IsNotNull(seated.sharedMaterial.mainTexture);
                Assert.That(heights.Max() - heights.Min(), Is.InRange(1.3f, 1.55f));
                Assert.That(heights.Min(), Is.EqualTo(grandmother.position.y).Within(.025f));
                var motion = grandmother.GetComponent<SeatedGrandmother>();
                var left = seated.bones.Single(b => b.name == "Left_Hand");
                var right = seated.bones.Single(b => b.name == "Right_Hand");
                var head = seated.bones.Single(b => b.name == "Head");
                motion.Pose(0, 0, 0, -1);
                var idle = head.rotation;
                var eyes = head.Find("Eyes");
                Assert.IsNotNull(eyes);
                Assert.That(eyes.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported);
                var eyeMesh = eyes.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(eyeMesh.vertexCount, Is.GreaterThan(0));
                var gaze = eyes.rotation;
                var mist = head.GetComponentInChildren<ParticleSystem>();
                Assert.IsNotNull(mist);
                Assert.That(mist.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
                var lips = mist.transform.position - head.position;
                Assert.That(Vector3.Dot(lips, grandmother.forward), Is.InRange(.09f, .15f));
                motion.Pose(0, 50, 0, -1);
                Assert.That(Quaternion.Angle(gaze, eyes.rotation), Is.GreaterThan(20));
                Assert.That(Vector3.Angle(lips, mist.transform.position - head.position), Is.GreaterThan(40));
                mist.Simulate(mist.main.startDelay.constant + .5f);
                Assert.That(mist.particleCount, Is.Positive);
                mist.Play();
                float lap = left.position.y;
                motion.Pose(0, 0, 0, 1f);
                Assert.That(left.position.y, Is.GreaterThan(lap + .12f));
                Assert.That(Vector3.Distance(left.position, right.position), Is.LessThan(.16f));
                var stroke = left.position - right.position;
                motion.Pose(0, 0, 0, 1.22f);
                Assert.That(Vector3.Distance(stroke, left.position - right.position), Is.GreaterThan(.06f));

                var hero = Object.FindFirstObjectByType<VehicleInput>().walker;
                float until = Time.time + .5f;
                while (Time.time < until) yield return null;
                hero.SetWalking(true, grandmother.TransformPoint(new Vector3(3, 0, 2)));
                until = Time.time + 1.6f;
                while (Time.time < until) yield return null;
                Assert.That(Quaternion.Angle(idle, head.rotation), Is.GreaterThan(25));
                hero.SetWalking(true, grandmother.TransformPoint(new Vector3(0, 0, -3)));
                until = Time.time + 1.6f;
                while (Time.time < until) yield return null;
                Assert.That(Quaternion.Angle(idle, head.rotation), Is.LessThan(20));
                editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                editor.Place(CourtyardObjectEditor.Model.Woman, grandmother.TransformPoint(new Vector3(-3, 0, 2)));
                editor.SetPlacement(false);
                until = Time.time + 1.6f;
                while (Time.time < until) yield return null;
                Assert.That(Quaternion.Angle(idle, head.rotation), Is.GreaterThan(25));
                modes.SwitchTo(SceneModeSwitch.SparringPath);
                yield return WaitFor(SceneModeSwitch.SparringPath);
            }
            finally
            {
                if (hadYard) PlayerPrefs.SetString(key, previous);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator NewCourtyardStartsEmptyAndRestoresStreetsAndObjectsTogether()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            string key = TestYard.Key;
            const string gameKey = "DrivingPlayground.PlacedObjects.v1";
            string original = PlayerPrefs.GetString(gameKey);
            bool hadYard = PlayerPrefs.HasKey(key);
            string previous = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                yield return WaitFor(SceneModeSwitch.CourtyardPath);
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                var driver = Object.FindFirstObjectByType<VehicleInput>();
                var workshop = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                Assert.That(driver.walker.IsWalking);
                Assert.That(driver.vehicles, Is.Empty);
                Assert.That(GameObject.Find(CourtyardHouseLayout.PlaygroundName).transform.childCount, Is.Zero);
                Assert.That(workshop.plan.items, Is.Empty);
                var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
                Assert.That(workshop.Banks.HasStreetSnow, Is.True);
                Assert.That(workshop.Banks.SnowSurfaceY(Vector2.zero) - workshop.HeightAt(Vector3.zero), Is.GreaterThan(.35f));
                Assert.That(weather.NightAmount, Is.EqualTo(1));
                Assert.That(weather.reflections.shadowDistance, Is.Zero);
                Assert.That(weather.reflections.farClipPlane, Is.LessThanOrEqualTo(48));
                Assert.That(weather.SnowfallActive && weather.snow.isPlaying, Is.True);
                Assert.That(workshop.enabled, Is.False);
                editor.EnterRoads();
                yield return null;
                Assert.That(Camera.main, Is.EqualTo(workshop.view));
                Assert.That(driver.isActiveAndEnabled, Is.False);
                var initialRotation = workshop.view.transform.rotation;
                workshop.MoveEditorCamera(new GamepadControls.Frame { Look = Vector2.right }, .1f);
                yield return null;
                Assert.That(Quaternion.Angle(initialRotation, workshop.view.transform.rotation), Is.EqualTo(12).Within(.1f));
                var road = new Streets.Street(Streets.Feature.Road, new Vector2(0,-35), new Vector2(0,14));
                workshop.Replace(new Streets.StreetPlan { cover = Streets.Cover.Packed, groundSnowCm = 31, snowReliefCm = 3, items = { road } });
                Assert.That(PlayerPrefs.HasKey(key), "Roads must save before the first object is placed.");
                workshop.Paint(new(-15,2));
                workshop.Paint(new(-20,2));
                workshop.Paint(new(-20,8));
                Assert.That(workshop.plan.items.Count, Is.EqualTo(1), "Do not bake every mouse sample.");
                workshop.FinishStroke();
                workshop.BeginPaving(Streets.Feature.Path, Streets.DrawMode.Outline);
                workshop.Paint(new(-4,0));
                workshop.Paint(new(-10,0));
                workshop.Paint(new(-10,4));
                workshop.Paint(new(-4,4));
                workshop.FinishStroke();
                workshop.BeginPaving(Streets.Feature.Road, Streets.DrawMode.Brush);
                workshop.Paint(new(2,-12));
                workshop.Paint(new(9,-12));
                workshop.FinishStroke();
                workshop.StartDrive(road, true);
                yield return null;
                Assert.IsTrue(workshop.GetComponentInChildren<VehicleController>().name.StartsWith("VAZ2109"));
                workshop.StopDrive();
                editor.ExitRoads(true);
                yield return null;
                Assert.That(editor.MenuOpen);
                Assert.That(Camera.main.gameObject, Is.EqualTo(editor.gameObject));
                Assert.That(Physics.Raycast(new Vector3(1, 4, -6), Vector3.down, out var hit, 5));
                Assert.That(hit.collider.transform.parent, Is.EqualTo(workshop.transform));
                editor.Place(CourtyardObjectEditor.Model.Gopnik, new Vector3(14, .02f, 12));
                editor.SetSelectedYaw(53);
                editor.Place(CourtyardObjectEditor.Model.Woman, new Vector3(16, .02f, 12));
                editor.SetSelectedYaw(127);
                editor.Place(CourtyardObjectEditor.Model.House, new Vector3(0, .02f, 24));
                editor.SetSelectedYaw(1);
                editor.Place(CourtyardObjectEditor.Model.StreetLamp, new Vector3(-6, .02f, 2));
                editor.Place(CourtyardObjectEditor.Model.Tree, new Vector3(-7, .02f, -4));
                editor.Place(CourtyardObjectEditor.Model.Car, hit.point, "catalog:vaz2107");
                editor.SetSelectedVehicleSetup(false, 0, true);
                editor.Place(CourtyardObjectEditor.Model.Car, new Vector3(8, .04f, -12), "catalog:vaz2109");
                const int openPanels = (1 << 0) | (1 << 3) | (1 << 4) | (1 << 5);
                editor.SetSelectedVehicleSetup(true, openPanels, false);
                editor.SetSelectedPaint(3);
                editor.SetPlacement(false);
                yield return null;
                Assert.That(driver.vehicles.Length, Is.EqualTo(2));
                var house = Object.FindObjectsByType<KhrushchevkaWorkshop>(FindObjectsSortMode.None)
                    .Single(h => h.placedInWorld);
                Assert.That(house.transform.eulerAngles.y, Is.EqualTo(1).Within(.01f));
                var facade = house.GetComponentsInChildren<MeshRenderer>()
                    .Where(r => !r.GetComponentInParent<BenchMetalWear>()).ToArray();
                long Triangles(MeshRenderer r) => (long)r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3;
                var casters = facade.Where(r => r.shadowCastingMode != ShadowCastingMode.Off).ToArray();
                Assert.That(casters.Sum(Triangles), Is.LessThan(5000), "Each street lamp redraws the house shadow.");
                Assert.That(casters.Length, Is.LessThan(24));
                Assert.That(casters.Any(r => r.bounds.size.y > 12 && Mathf.Max(r.bounds.size.x, r.bounds.size.z) > 35),
                    "The apartment block still needs to cast a full-height shadow.");
                Assert.That(facade.Where(r => r.shadowCastingMode != ShadowCastingMode.ShadowsOnly).Sum(Triangles),
                    Is.GreaterThan(30000), "Keep the detailed facade visible.");
                var walker = driver.walker;
                var soles = walker.GetComponent<SnowFootprints>();
                Assert.That(soles.Ground, Is.EqualTo(workshop.Banks));
                Assert.That(FootstepAudio.SurfaceAt(soles.Ground, Vector3.zero), Is.EqualTo(FootstepAudio.Surface.Asphalt));
                walker.enabled = false;
                var snowPoint = new Vector3(12, 0, 2);
                walker.SetWalking(true, snowPoint + Vector3.up * (workshop.HeightAt(snowPoint) + .05f));
                int prints = soles.FootprintCount;
                int contacts = 0;
                float maxOffset = 0;
                void CheckContact(Vector3 point)
                {
                    float Offset(HumanBodyBones ankle, HumanBodyBones toes)
                    {
                        var centre = Vector3.Lerp(walker.animator.GetBoneTransform(ankle).position,
                            walker.animator.GetBoneTransform(toes).position, .38f);
                        return Vector3.ProjectOnPlane(centre - point, Vector3.up).magnitude;
                    }
                    contacts++;
                    maxOffset = Mathf.Max(maxOffset, Mathf.Min(Offset(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes),
                        Offset(HumanBodyBones.RightFoot, HumanBodyBones.RightToes)));
                }
                soles.FootPlanted += CheckContact;
                // The animator advances in game time, independent of render FPS.
                float stepDeadline = Time.realtimeSinceStartup + 5;
                while (Time.realtimeSinceStartup < stepDeadline && soles.FootprintCount < prints + 2)
                {
                    walker.Move(Vector2.up, Time.deltaTime);
                    yield return null;
                }
                soles.FootPlanted -= CheckContact;
                Assert.That(soles.FootprintCount, Is.GreaterThanOrEqualTo(prints + 2));
                Assert.That(contacts, Is.EqualTo(soles.FootprintCount - prints));
                Assert.That(maxOffset, Is.LessThan(.005f), "Every stride should land under an animated boot.");
                Assert.That(walker.transform.position.y, Is.LessThan(.13f), "The player should sink into loose snow.");
                Assert.That(workshop.GetComponentsInChildren<MeshFilter>().Any(f => f.sharedMesh &&
                    f.name.StartsWith("Покрытие ") && f.sharedMesh.bounds.min.x >= 10 &&
                    f.sharedMesh.vertices.Any(v => Mathf.Abs(v.x - 12) < .5f && v.y < .17f)),
                    "Movement in the new courtyard should cut the visible surface.");
                Assert.That(walker.GetComponentsInChildren<AudioSource>().Any(source => source.name == "Footstep audio"
                    && source.clip && source.volume > 0 && source.maxDistance > Vector3.Distance(source.transform.position, Camera.main.transform.position)));
                walker.enabled = true;
                Assert.That(Object.FindFirstObjectByType<WorldAtmosphere>().streetLights.Length, Is.EqualTo(1));
                modes.SwitchTo(SceneModeSwitch.StreetWorkshopPath);
                yield return WaitFor(SceneModeSwitch.StreetWorkshopPath);
                yield return null;
                Assert.That(Object.FindFirstObjectByType<Streets.StreetWorkshop>().plan.items, Is.Empty);
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                yield return WaitFor(SceneModeSwitch.CourtyardPath);
                Assert.That(editor.isActiveAndEnabled);
                modes.RestartGame();
                float deadline = Time.realtimeSinceStartup + 45;
                while ((editor || modes.IsLoading) && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(editor == null);
                yield return null;
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.CourtyardPath));
                var restored = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                Assert.That(restored.plan.cover, Is.EqualTo(Streets.Cover.Packed));
                Assert.That(restored.plan.groundSnowCm, Is.EqualTo(31));
                Assert.That(restored.plan.snowReliefCm, Is.EqualTo(3));
                Assert.That(restored.plan.items.Count, Is.EqualTo(4));
                Assert.That(restored.plan.items.Single(s => s.Outline).stroke.Length, Is.EqualTo(4));
                Assert.That(restored.plan.items.Single(s => s.mode == Streets.DrawMode.Brush).kind, Is.EqualTo(Streets.Feature.Road));
                var restoredHouse = Object.FindObjectsByType<KhrushchevkaWorkshop>(FindObjectsSortMode.None)
                    .Single(h => h.placedInWorld);
                Assert.That(restoredHouse.transform.eulerAngles.y, Is.EqualTo(1).Within(.01f));
                Assert.That(restored.plan.items.Single(s => !s.Area && s.kind == Streets.Feature.Road).a, Is.EqualTo(road.a));
                var trail = restored.plan.items.Single(s => s.kind == Streets.Feature.BootTrail);
                Assert.That(trail.stroke[1], Is.EqualTo(new Vector2(-20,2)));
                var playground = GameObject.Find(CourtyardHouseLayout.PlaygroundName).transform;
                Assert.That(playground.childCount, Is.EqualTo(7));
                yield return null;
                yield return null;
                foreach (var (name, x, yaw) in new[] { ("Гопник", 14, 53), ("Женщина", 16, 127) })
                {
                    var npc = playground.Find(name).GetComponent<WalkingPlayer>();
                    Assert.IsTrue(npc.stationaryPedestrian);
                    Assert.IsEmpty(npc.patrolWaypoints);
                    Assert.That(npc.transform.position.x, Is.EqualTo(x).Within(.01f));
                    Assert.That(npc.transform.position.z, Is.EqualTo(12).Within(.01f));
                    Assert.That(npc.transform.eulerAngles.y, Is.EqualTo(yaw).Within(.01f));
                }
                driver = Object.FindFirstObjectByType<VehicleInput>();
                var samara = driver.vehicles.Single(v => v.GetComponentsInChildren<Transform>(true).Any(t => t.name == "VAZ2109 Visual"));
                Assert.That(samara.GetComponent<SnowWheelTracks>().streetBanks, Is.EqualTo(restored.Banks));
                Assert.IsTrue(samara.EngineRunning);
                var panels = samara.GetComponent<VehicleInteractions>();
                Assert.IsFalse(panels.ResolveHeadlights(true));
                Assert.AreEqual(3, samara.GetComponent<VehiclePaint>().colourIndex);
                for (int i = 0; i < 6; i++)
                {
                    bool opened = (openPanels & (1 << i)) != 0;
                    Assert.That(panels.IsPanelOpen(i), Is.EqualTo(opened));
                    float angle = Quaternion.Angle(panels.ClosedPanelRotation(i), panels.panels[i].localRotation);
                    Assert.That(angle > 30, Is.EqualTo(opened));
                }
                var car = driver.vehicles.Single(v => v != samara);
                Assert.IsFalse(car.EngineRunning);
                Assert.IsTrue(car.GetComponent<VehicleInteractions>().ResolveHeadlights(false));
                Assert.IsFalse(car.GetComponent<VehicleInteractions>().IsPanelOpen(0));
                Assert.That(car.GetComponent<SnowWheelTracks>().streetBanks, Is.EqualTo(restored.Banks));
                Assert.That(DeformableSnow.Active == null);
                driver.walker.SetWalking(true, car.transform.TransformPoint(new Vector3(-1.45f, .1f, .4f)));
                Assert.That(driver.BeginEnterNearestVehicle());
                deadline = Time.realtimeSinceStartup + 12;
                while (driver.IsTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(driver.vehicle, Is.EqualTo(car));
                // A batch player has no focused window. Feed the driver's pedal frame directly.
                driver.enabled = false;
                var start = car.body.position;
                driver.HandleDrivingInput(new GamepadControls.Frame { Throttle = 1f });
                deadline = Time.realtimeSinceStartup + 8;
                while (car.body.position.z < start.z + 1 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(car.body.position.z, Is.GreaterThanOrEqualTo(start.z + 1));
                Assert.That(car.body.position.y, Is.InRange(-.3f, .8f));
                // Restart in the open field and pull away from rest using just the throttle.
                car.body.position = new Vector3(13, .1f, -9);
                car.body.rotation = Quaternion.identity;
                car.body.linearVelocity = car.body.angularVelocity = Vector3.zero;
                driver.HandleDrivingInput(new GamepadControls.Frame { Throttle = 1f });
                deadline = Time.realtimeSinceStartup + 10;
                while (car.body.position.z < -4 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(car.body.position.z, Is.GreaterThanOrEqualTo(-4));
                Assert.That(car.body.position.y, Is.LessThan(.17f));
                Assert.That(restored.Banks.SnowSurfaceY(new Vector2(13, -5)), Is.LessThan(.18f));
                Assert.That(restored.Banks.SnowSurfaceY(new Vector2(16, -5)), Is.GreaterThan(.26f));
                driver.HandleDrivingInput(new GamepadControls.Frame { Handbrake = true });
                driver.enabled = true;
                Assert.That(PlayerPrefs.GetString(gameKey), Is.EqualTo(original));
                modes.SwitchTo(SceneModeSwitch.SparringPath);
                yield return WaitFor(SceneModeSwitch.SparringPath);
            }
            finally
            {
                if (hadYard) PlayerPrefs.SetString(key, previous);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StreetSceneKeepsThePlanAndDriveWhenReturningFromSparring()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            var arena = Object.FindFirstObjectByType<SparringArena>();
            Assert.That(Application.CanStreamedLevelBeLoaded(SceneModeSwitch.StreetWorkshopPath), Is.True);
            modes.SwitchTo(SceneModeSwitch.StreetWorkshopPath);
            yield return WaitFor(SceneModeSwitch.StreetWorkshopPath);
            yield return null;
            var workshop = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
            Assert.That(arena.isActiveAndEnabled, Is.False);
            Assert.That(Camera.main, Is.EqualTo(workshop.view));
            Assert.That(modes.PointerOverControls(SceneModeSwitch.ToolbarArea.center), Is.True);
            Assert.That(workshop.plan.items, Is.Empty);
            Assert.That(workshop.plan.cover, Is.EqualTo(Streets.Cover.Dry));
            var road = new Streets.Street(Streets.Feature.Road, new Vector2(0,-30), new Vector2(0,30)) { wear = .31f };
            workshop.Replace(new Streets.StreetPlan { items = { road } });
            workshop.StartDrive(road);
            yield return null;
            var car = workshop.GetComponentInChildren<VehicleController>();
            Assert.That(car, Is.Not.Null);

            modes.SwitchTo(SceneModeSwitch.SparringPath);
            yield return WaitFor(SceneModeSwitch.SparringPath);
            Assert.That(arena.isActiveAndEnabled, Is.True);
            Assert.That(car.isActiveAndEnabled, Is.False);
            modes.SwitchTo(SceneModeSwitch.StreetWorkshopPath);
            yield return WaitFor(SceneModeSwitch.StreetWorkshopPath);
            Assert.That(workshop.plan.items[0].wear, Is.EqualTo(.31f));
            Assert.That(car.isActiveAndEnabled, Is.True);
            workshop.StopDrive();
            modes.RestartGame();
            float deadline = Time.realtimeSinceStartup + 15;
            while (workshop && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(workshop == null, Is.True);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.StreetWorkshopPath));
            yield return null;
            Assert.That(Object.FindFirstObjectByType<Streets.StreetWorkshop>().plan.items, Is.Empty);
            modes.SwitchTo(SceneModeSwitch.SparringPath);
            yield return WaitFor(SceneModeSwitch.SparringPath);
            Assert.That(arena.isActiveAndEnabled, Is.True);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ModesKeepTheirOwnStateAcrossSwitches()
        {
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(SceneModeSwitch.SparringPath);
            EditorSceneManager.OpenScene(SceneModeSwitch.WorkshopPath);
            yield return new EnterPlayMode();
            var switcher = Object.FindFirstObjectByType<SceneModeSwitch>();
            Assert.That(switcher, Is.Not.Null);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.SparringPath));
            Assert.That(UnityEditor.EditorBuildSettings.scenes.First(s => s.enabled).path, Is.EqualTo(SceneModeSwitch.LoadingPath));
            yield return null;
            switcher.SwitchTo(SceneModeSwitch.ViewerPath);
            yield return WaitFor(SceneModeSwitch.ViewerPath);
            yield return null;
            var firstModel = Object.FindFirstObjectByType<ModelViewer>().entries[0];
            Assert.That(firstModel.label, Does.StartWith("Mercedes W140"));
            var model = GameObject.Find(firstModel.label);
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
            Assert.That(SceneManager.sceneCount, Is.EqualTo(6));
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

        [UnityTest]
        public IEnumerator DrivingPlaygroundsShareSparringSurfaceAndCrashDriverCanWalk()
        {
            yield return new EnterPlayMode();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            foreach (string path in new[] { SceneModeSwitch.SparringPath, SceneModeSwitch.RagdollPath,
                         SceneModeSwitch.DamagePath, SceneModeSwitch.RagdollPath })
            {
                modes.SwitchTo(path);
                yield return WaitFor(path);
                for (int i = 0; i < 5; i++) yield return null;
                var view = Camera.main;
                var floor = view.GetComponent<ArenaFloorReflection>().floorRenderer;
                var light = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                    .Single(l => l.type == LightType.Directional && l.enabled);
                Assert.That(Quaternion.Angle(light.transform.rotation, Quaternion.Euler(55,-35,0)), Is.LessThan(.1f));
                Assert.That(light.intensity, Is.EqualTo(1.15f).Within(.001f));
                Assert.That(light.shadows, Is.EqualTo(LightShadows.Soft));
                Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Skybox));
                Assert.That(floor.sharedMaterial.shader, Is.EqualTo(Resources.Load<Shader>("SparringFloor")));
                Assert.That(floor.GetComponent<Collider>().bounds.max.y, Is.EqualTo(0f).Within(.001f));
                Assert.IsFalse(floor.forceRenderingOff);
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                    Assert.IsTrue(floor.sharedMaterial.GetTexture("_Reflection") is RenderTexture { useMipMap: true });
                if (path != SceneModeSwitch.DamagePath) continue;
                var driver = Object.FindFirstObjectByType<DamagePlayground>().driver;
                Assert.IsTrue(driver.ExitVehicle());
                var walker = driver.walker;
                Assert.That(view.GetComponent<TopDownCamera>().target, Is.EqualTo(walker.transform));
                Assert.IsTrue(walker.IsWalking && walker.animator.isActiveAndEnabled);
                var start = walker.transform.position;
                for (int i = 0; i < 30; i++)
                    walker.MoveWithStick(Vector2.up, Quaternion.identity, 1f / 30f, false, true);
                Assert.That(walker.transform.position.z - start.z, Is.EqualTo(1.5f).Within(.05f));
                Assert.That(walker.runSpeed, Is.EqualTo(5f));
            }
            yield return new ExitPlayMode();
        }

        // These tests need the arena before any courtyard save is loaded.
        // DrivingFirstOpen restores the regular startup asset on domain reload.
        internal static EnterPlayMode EnterSparring()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(SceneModeSwitch.SparringPath);
            return new EnterPlayMode();
        }

        [UnityTest]
        public IEnumerator TrafficTabOpensFromSparringAndResumes()
        {
            var paths = (string[])typeof(SceneModeSwitch).GetField("Paths", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var labels = (string[])typeof(SceneModeSwitch).GetField("Labels", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            int index = System.Array.IndexOf(paths, SceneModeSwitch.SparringPath) + 1;
            Assert.AreEqual(SceneModeSwitch.TrafficPath, paths[index]);
            Assert.AreEqual("Трафик", labels[index]);
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            yield return WaitFor(SceneModeSwitch.SparringPath);
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            var arena = Object.FindFirstObjectByType<SparringArena>();
            modes.SwitchTo(SceneModeSwitch.TrafficPath);
            yield return WaitFor(SceneModeSwitch.TrafficPath);
            var workshop = Object.FindFirstObjectByType<TrafficWorkshop>();
            Assert.IsNotNull(workshop);
            Assert.AreSame(workshop.gameObject, Camera.main.gameObject);
            var tab = typeof(TrafficWorkshop).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < 3; i++)
            {
                tab.SetValue(workshop, i);
                yield return null;
            }
            modes.SwitchTo(SceneModeSwitch.SparringPath);
            yield return WaitFor(SceneModeSwitch.SparringPath);
            Assert.AreSame(arena, Object.FindFirstObjectByType<SparringArena>());
            modes.SwitchTo(SceneModeSwitch.TrafficPath);
            yield return WaitFor(SceneModeSwitch.TrafficPath);
            Assert.AreSame(workshop, Object.FindFirstObjectByType<TrafficWorkshop>());
            Assert.AreEqual(2, tab.GetValue(workshop));
            yield return new ExitPlayMode();
            Driving.Editor.DrivingFirstOpen.SetStartScene();
        }

        static IEnumerator WaitFor(string path)
        {
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            float deadline = Time.realtimeSinceStartup + 45;
            while ((modes.IsLoading || SceneManager.GetActiveScene().path != path) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse(modes.IsLoading);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(path));
        }
    }
}
