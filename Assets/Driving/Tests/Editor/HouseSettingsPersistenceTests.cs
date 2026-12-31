using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class HouseSettingsPersistenceTests
    {
        const string SaveKey = "DrivingPlayground.PlacedObjects.v1";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly List<GameObject> roots = new();
        bool hadSave;
        string previousSave;

        [Test]
        public void GazoprovodPlacementAndFiveStoreyPlacementKeepSeparateDefaultsAfterRestore()
        {
            var editor = CreateEditor(out _);
            editor.Place(CourtyardObjectEditor.Model.House, Vector3.zero, CourtyardObjectEditor.GazoprovodSource);
            var nine = ((Transform)Get(editor, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true);
            Assert.That(nine.gazoprovod && nine.flatRoof && nine.panelFacade, Is.True);
            nine.glazing = .5f;
            nine.seed = 919;
            editor.Place(CourtyardObjectEditor.Model.House, Vector3.right * 90);
            Invoke(editor, "Save");
            var restarted = CreateEditor(out _);
            Restore(restarted);
            var houses = ((Transform)Get(restarted, "courtyard")).GetComponentsInChildren<KhrushchevkaWorkshop>(true);
            Assert.That(houses.Length, Is.EqualTo(2));
            var restored = Array.Find(houses, h => h.gazoprovod);
            Assert.That(restored.Sections, Is.EqualTo(2));
            Assert.That(restored.seed, Is.EqualTo(919));
            Assert.That(restored.glazing, Is.EqualTo(.5f));
            Assert.That(Array.Find(houses, h => !h.gazoprovod).Sections, Is.EqualTo(4));
        }

        [Test]
        public void WorkshopSwitchPreservesEachHouseAndGazoprovodHasHalfWidthLoggias()
        {
            var house = Root("Workshop").AddComponent<KhrushchevkaWorkshop>();
            house.entrances = 6;
            house.SwitchFamily(KhrushchevkaWorkshop.Family.Gazoprovod);
            house.seed = 123;
            house.SwitchFamily(KhrushchevkaWorkshop.Family.Khrushchevka);
            Assert.That(house.Sections, Is.EqualTo(6));
            Assert.That(house.seed, Is.EqualTo(447));
            house.SwitchFamily(KhrushchevkaWorkshop.Family.Gazoprovod);
            Assert.That(house.seed, Is.EqualTo(123));
            Assert.That(house.BalconyCount, Is.EqualTo(14));
            house.glazing = 1f;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            var palette = prefab.GetComponent<KhrushchevkaWorkshop>().palette.CreatePreview(.5f, 0, .3f);
            var lights = new ApartmentLights(house.seed);
            GameObject model = null;
            try
            {
                model = new KhrushchevkaWorkshopModel(house, palette, lights).Build();
                lights.SetTarget(1);
                lights.SetTarget(0);
                Assert.That(model.GetComponentsInChildren<EntranceDoor>().Length, Is.EqualTo(2));
                Assert.That(model.GetComponentsInChildren<EntranceLamp>().Length, Is.EqualTo(2));
                Assert.That(palette.nineAddress.mainTexture, Is.Not.Null);
                Assert.That(UnityEditor.ShaderUtil.ShaderHasError(palette.mosaic.shader), Is.False);
                var vents = model.GetComponent<WindowVents>().Leaves;
                var floors = new HashSet<int>();
                foreach (var vent in vents) floors.Add(Mathf.FloorToInt((vent.hinge.y - .91f) / 2.75f));
                Assert.That(floors, Is.EquivalentTo(new[] {0,1,2,3,4,5,6,7,8}));
                Bounds BoundsOf(string group) => model.transform.Find(group).GetComponent<MeshRenderer>().bounds;
                var loggias = BoundsOf("Торцевые лоджии");
                Assert.That(loggias.min.z, Is.EqualTo(0).Within(.01f));
                Assert.That(loggias.max.z, Is.EqualTo(5.5f).Within(.01f));
                Assert.That(loggias.max.x, Is.GreaterThan(house.HouseLength / 2 + 1));
                Assert.That(BoundsOf("Остекление балконов").max.z, Is.LessThan(-5));
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
                    if (renderer.sharedMaterial == palette.balconyGlass)
                        Assert.That(renderer.bounds.max.z, Is.LessThan(-5), renderer.name);
                Assert.That(BoundsOf("Парные балконы").min.y, Is.EqualTo(.91f + 2 * 2.75f - .145f).Within(.01f));
                Assert.That(BoundsOf("Парные балконы").max.z, Is.LessThan(-5));
            }
            finally
            {
                if (model)
                {
                    foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                        UnityEngine.Object.DestroyImmediate(filter.sharedMesh);
                    UnityEngine.Object.DestroyImmediate(model);
                }
                foreach (var material in palette.PreviewInstances()) UnityEngine.Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void SchoolKeepsDimensionsAndWearInWorkshopAndCityWithoutResidentialSections()
        {
            var workshop = Root("Workshop").AddComponent<KhrushchevkaWorkshop>();
            workshop.SwitchFamily(KhrushchevkaWorkshop.Family.School);
            var legacy = workshop.CaptureSettings();
            Assert.AreEqual(0, legacy.grilles);
            Assert.AreEqual(4, legacy.schoolFloors);
            var original = KhrushchevkaWorkshopModel.BakePath(legacy);
            legacy.grilles = 1;
            legacy.schoolFloors = 0;
            workshop.ApplyModelSettings(legacy);
            Assert.AreEqual(0, workshop.grilles);
            Assert.AreEqual(4, workshop.SchoolFloors);
            Assert.AreEqual(original, KhrushchevkaWorkshopModel.BakePath(legacy));
            workshop.wear = .81f;
            Assert.AreEqual(original, KhrushchevkaWorkshopModel.BakePath(workshop.CaptureSettings()));
            workshop.schoolFloors = 3;
            Assert.AreNotEqual(original, KhrushchevkaWorkshopModel.BakePath(workshop.CaptureSettings()));
            workshop.schoolBays = 11;
            workshop.SwitchFamily(KhrushchevkaWorkshop.Family.Khrushchevka);
            Assert.AreEqual(4, workshop.Sections);
            Assert.AreEqual(0, workshop.CaptureSettings().schoolFloors);
            workshop.SwitchFamily(KhrushchevkaWorkshop.Family.School);
            Assert.AreEqual(11, workshop.schoolBays);
            Assert.AreEqual(3, workshop.SchoolFloors);
            Assert.AreEqual(.81f, workshop.wear);
            Assert.AreNotEqual(original, KhrushchevkaWorkshopModel.BakePath(workshop.CaptureSettings()));

            var editor = CreateEditor(out _);
            editor.Place(CourtyardObjectEditor.Model.House, Vector3.zero, CourtyardObjectEditor.SchoolSource);
            var school = ((Transform)Get(editor, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true);
            Assert.AreEqual(9, school.schoolBays);
            school.schoolBays = 11;
            school.wear = .81f;
            Invoke(editor, "Save");
            school.schoolFloors = 3;
            Invoke(editor, "Save");
            var restarted = CreateEditor(out _);
            Restore(restarted);
            var restored = ((Transform)Get(restarted, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true);
            Assert.AreEqual(11, restored.schoolBays);
            Assert.AreEqual(3, restored.SchoolFloors);
            Assert.AreEqual(.81f, restored.wear, .0001f);
            Assert.AreEqual(0, restored.Sections);
            Assert.AreEqual(workshop.HouseLength, restored.HouseLength);
        }

        [TestCase(9, 4, false)]
        [TestCase(6, 1, true)]
        [TestCase(8, 2, false)]
        [TestCase(11, 3, true)]
        [TestCase(18, 5, true)]
        public void SchoolRoofWindowsAndInsertsFollowStoreys(int bays, int floors, bool city)
        {
            var school = Root("School").AddComponent<KhrushchevkaWorkshop>();
            school.SwitchFamily(KhrushchevkaWorkshop.Family.School);
            school.schoolBays = bays;
            school.schoolFloors = floors;
            school.placedInWorld = city;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            var palette = prefab.GetComponent<KhrushchevkaWorkshop>().palette.CreatePreview(.3f, 0, .35f);
            var lights = new ApartmentLights(school.seed, city);
            var builder = new KhrushchevkaWorkshopModel(school, palette, lights);
            var model = builder.Build();
            try
            {
                Assert.IsNull(model.transform.Find("Кондиционеры"));
                Assert.IsNull(model.transform.Find("Решётки первого этажа"));
                var lamp = model.GetComponentInChildren<EntranceLamp>();
                Assert.IsFalse(lamp.GetComponent<Light>().enabled);
                KhrushchevkaWorkshopModel.UpdateEntranceLights(model, 1);
                Assert.IsTrue(lamp.GetComponent<Light>().enabled);
                var doors = model.GetComponentsInChildren<EntranceDoor>();
                Assert.AreEqual(4, doors.Length);
                foreach (var door in doors)
                {
                    Assert.AreEqual(.9f, door.Threshold.y, .001f);
                    Assert.IsTrue(door.GetComponentInChildren<MeshRenderer>().sharedMaterial == palette.entranceDoor);
                    var hit = door.GetComponent<BoxCollider>();
                    var closed = door.transform.TransformPoint(hit.center);
                    door.SetInitialAngle(78);
                    Assert.Less(door.transform.TransformPoint(hit.center).z, closed.z - .3f);
                    door.SetInitialAngle(0);
                }
                var steps = Array.FindAll(model.GetComponents<BoxCollider>(), box => box.center.z < -9.32f);
                Assert.AreEqual(6, steps.Length);
                Array.Sort(steps, (a, b) => a.center.z.CompareTo(b.center.z));
                for (int i = 0; i < steps.Length; i++)
                    Assert.AreEqual(.15f * (i + 1), steps[i].bounds.max.y, .001f);
                var platform = model.transform.Find("Площадка школы").GetComponent<Renderer>().bounds;
                Assert.AreEqual(steps[5].bounds.max.y, platform.max.y, .001f);
                Assert.AreEqual(steps[5].bounds.max.z, platform.min.z, .001f);
                CheckSchoolPorch(model.transform, steps, platform);
                var hood = model.transform.Find("Козырёк школы").GetComponent<Renderer>().bounds;
                Assert.AreEqual(6f, hood.size.x, .001f);
                Assert.Less(hood.min.z, platform.min.z);
                Assert.Greater(hood.min.y - platform.max.y, 2.8f);
                Assert.AreEqual(school.HouseLength, model.GetComponent<BoxCollider>().size.x);
                CheckSchoolRoof(model, school, palette);
                int total = (2 * bays + 4 + 3) * floors - 2;
                var leaves = model.GetComponent<WindowVents>().Leaves;
                Assert.AreEqual(total, leaves.Length);
                var inserts = model.transform.Find("Подоконные вставки").GetComponent<MeshFilter>();
                Assert.AreEqual(total * 24, inserts.sharedMesh.vertexCount);
                var rows = new Dictionary<float, int>();
                foreach (var leaf in leaves)
                {
                    Assert.AreEqual(68f, Mathf.Abs(leaf.swing), .001f);
                    if (leaf.hinge.z > -5 || leaf.across.x == 0) continue;
                    rows.TryGetValue(leaf.hinge.y, out int n);
                    rows[leaf.hinge.y] = n + 1;
                    Assert.Less(leaf.height, leaf.lowerHeight);
                }
                Assert.AreEqual(floors, rows.Count);
                var windows = new int[floors];
                Array.Fill(windows, bays);
                windows[0] -= 2;
                Assert.That(rows.Values, Is.EquivalentTo(windows));
                lights.SetTarget(1);
                Assert.AreEqual(total, lights.Rooms.Count);
                lights.SetTarget(0);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
                foreach (var mesh in builder.OwnedMeshes()) UnityEngine.Object.DestroyImmediate(mesh);
                foreach (var material in palette.PreviewInstances()) UnityEngine.Object.DestroyImmediate(material);
            }
        }

        static void CheckSchoolRoof(GameObject model, KhrushchevkaWorkshop school, WorkshopMaterials palette)
        {
            Bounds Part(string name) => model.transform.Find(name).GetComponent<Renderer>().bounds;
            var roof = Part("Кровля школы");
            Assert.AreEqual(.9f + school.SchoolFloors * 3.6f + .58f + .04f, roof.min.y, .001f);
            Assert.AreEqual(roof.min.y, model.GetComponent<BoxCollider>().bounds.max.y, .001f);
            Assert.Greater(Part("Ограждение кровли").max.y, Part("Парапет школы").max.y);
            Assert.Greater(Part("Выход на крышу").max.y, roof.max.y + 2);
            Assert.Greater(Part("Дверь выхода на крышу").min.y, roof.max.y);
            CheckSchoolLadder(model, school);
            foreach (string name in new[] { "Выход на крышу", "Вентшахты школы", "Фановые стояки",
                         "Водосточные воронки", "Воздуховод на кровле" })
            {
                var bounds = Part(name);
                Assert.Greater(bounds.max.y, roof.min.y);
                Assert.Greater(bounds.min.x, roof.min.x);
                Assert.Less(bounds.max.x, roof.max.x);
                Assert.Greater(bounds.min.z, roof.min.z);
                Assert.Less(bounds.max.z, roof.max.z);
            }
            Assert.AreEqual(3.6f, palette.panel.GetVector("_PanelCourse").y, .001f);
            foreach (float wear in new[] { 0f, 1f })
            {
                palette.Apply(wear, 0, .35f);
                foreach (var surface in new[] { palette.panel, palette.joint, palette.schoolInsert })
                    Assert.AreEqual(wear, surface.GetFloat("_Wear"));
            }
        }

        static void CheckSchoolLadder(GameObject model, KhrushchevkaWorkshop school)
        {
            bool expected = school.SchoolFloors >= 3;
            var ladder = model.transform.Find("Пожарная лестница");
            var landing = model.transform.Find("Площадка пожарной лестницы");
            Assert.AreEqual(expected, ladder != null);
            Assert.AreEqual(expected, landing != null);

            float wall = -school.HouseLength / 2;
            const float bay = 3.855f;
            var rail = model.transform.Find("Ограждение кровли");
            var mesh = rail.GetComponent<MeshFilter>().sharedMesh;
            var vertices = Array.ConvertAll(mesh.vertices, rail.TransformPoint);
            var triangles = mesh.triangles;
            bool crosses = false;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var span = new Bounds(vertices[triangles[i]], Vector3.zero);
                span.Encapsulate(vertices[triangles[i + 1]]);
                span.Encapsulate(vertices[triangles[i + 2]]);
                if (span.max.x < wall + .25f && span.min.z < bay && span.max.z > bay)
                    crosses = true;
            }
            Assert.AreEqual(!expected, crosses, "Проход в ограждении нужен только над лестницей");
            if (!expected) return;

            var frame = ladder.GetComponent<Renderer>().bounds;
            var deck = landing.GetComponent<Renderer>().bounds;
            Assert.AreEqual(2.5f, frame.min.y, .001f);
            Assert.AreEqual(bay, frame.center.z, .001f);
            Assert.Less(frame.size.z, 1f);
            Assert.AreEqual(deck.min.y, frame.max.y, .03f);
            Assert.Greater(deck.min.y, school.SchoolRoofY);
            Assert.Less(deck.min.x, wall);
            Assert.Greater(deck.max.x, wall + .24f);
            var cage = Array.ConvertAll(ladder.GetComponent<MeshFilter>().sharedMesh.vertices, ladder.TransformPoint);
            Assert.IsFalse(Array.Exists(cage, p => p.x < wall - .65f && p.y < 9.97f));
            Assert.IsTrue(Array.Exists(cage, p => p.x < wall - 1.2f && Mathf.Abs(p.y - 10f) < .03f));
            var passage = new Vector3(wall + .12f, deck.min.y + .22f, bay);
            Assert.IsFalse(Array.Exists(model.GetComponents<BoxCollider>(), hit => hit.bounds.Contains(passage)));
        }

        static void CheckSchoolPorch(Transform model, BoxCollider[] steps, Bounds platform)
        {
            Material Surface(string name) => model.Find(name).GetComponent<Renderer>().sharedMaterial;
            var insert = Surface("Подоконные вставки");
            Assert.AreSame(insert, Surface("Подступёнки школы"));
            Assert.AreSame(insert, Surface("Основание крыльца"));
            var concrete = Surface("Ступени школы");
            Assert.AreSame(concrete, Surface("Площадка школы"));
            Assert.AreSame(Resources.Load<Texture2D>("SchoolPorchStone"), concrete.mainTexture);
            Assert.AreEqual(TextureWrapMode.Clamp, concrete.mainTexture.wrapMode);
            Assert.AreEqual(Vector2.one, concrete.mainTextureScale);
            Assert.AreEqual(Vector2.zero, concrete.mainTextureOffset);

            var footprint = platform;
            footprint.Encapsulate(steps[0].bounds);
            float span = Mathf.Max(footprint.size.x, footprint.size.z);
            foreach (string name in new[] { "Ступени школы", "Площадка школы" })
            {
                var part = model.Find(name);
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var delta = part.TransformPoint(vertices[i]) - footprint.center;
                    Assert.AreEqual(.5f + delta.x / span, uv[i].x, .0001f);
                    Assert.AreEqual(.5f + delta.z / span, uv[i].y, .0001f);
                }
            }

            var snow = model.Find("Снег");
            var points = Array.ConvertAll(snow.GetComponent<MeshFilter>().sharedMesh.vertices, snow.TransformPoint);
            foreach (var step in steps)
            {
                var top = step.bounds.max.y;
                var center = step.bounds.center;
                Assert.IsTrue(Array.Exists(points, p => Mathf.Abs(p.x - center.x) < .1f &&
                    Mathf.Abs(p.z - center.z) < .1f && p.y > top + .002f && p.y < top + .06f));
            }
        }

        [Test]
        public void LegacyHouseUsesBrickAndMetal()
        {
            var house = Root("Legacy house").AddComponent<KhrushchevkaWorkshop>();
            house.panelFacade = house.flatRoof = house.tripleLandingWindows = true;
            house.ApplyModelSettings(JsonUtility.FromJson<KhrushchevkaWorkshop.ModelSettings>("{\"entrances\":4}"));
            Assert.That(house.panelFacade || house.flatRoof || house.tripleLandingWindows, Is.False);
        }

        [TestCase(false, false, 4)]
        [TestCase(false, true, 3)]
        [TestCase(true, false, 4)]
        [TestCase(true, true, 8)]
        public void HouseStylesAreIndependent(bool panels, bool flat, int sections)
        {
            var house = Root("House styles").AddComponent<KhrushchevkaWorkshop>();
            house.panelFacade = panels;
            house.flatRoof = flat;
            house.tripleLandingWindows = flat;
            house.entrances = sections;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            var palette = prefab.GetComponent<KhrushchevkaWorkshop>().palette.CreatePreview(.5f, 0, .3f);
            GameObject model = null;
            try
            {
                model = new KhrushchevkaWorkshopModel(house, palette).Build();
                var pane = model.transform.Find(palette.windowGlass.name);
                var glass = pane.GetComponent<MeshFilter>().sharedMesh.vertices;
                for (int i = 0; i < glass.Length; i++) glass[i] += pane.localPosition;
                for (int section = 0; section < sections; section++)
                for (int floor = 1; floor <= 4; floor++)
                {
                    float x = (section * 4 + 1 - (sections * 4 - 1) * .5f) * 3.5f;
                    float bottom = .91f + floor * 2.75f;
                    int vertices = Array.FindAll(glass, v => v.z < -5 && Mathf.Abs(v.x - x) < 1.3f &&
                        v.y > bottom && v.y < bottom + 2.75f).Length;
                    Assert.That(vertices, Is.EqualTo(house.tripleLandingWindows ? 12 : 8),
                        $"Landing at section {section}, floor {floor}");
                }
                bool Has(string part) => model.transform.Find(part) != null;
                Assert.That(Has("Межпанельные швы"), Is.EqualTo(panels));
                var wall = model.transform.Find((panels ? palette.panel : palette.brick).name).GetComponent<MeshFilter>().sharedMesh;
                Assert.That(wall.uv3.Length, Is.EqualTo(wall.vertexCount), "Runoff needs window coordinates on each wall vertex.");
                if (panels)
                {
                    var seal = model.transform.Find(palette.joint.name).GetComponent<MeshFilter>().sharedMesh.vertices;
                    Assert.That(Mathf.Abs(seal[0].x - seal[2].x), Is.GreaterThan(.05f));
                    Assert.That(Mathf.Abs(seal[1].z - seal[0].z), Is.GreaterThan(.002f));
                }
                foreach (float amount in new[] { 0f, .5f, 1f })
                {
                    palette.Apply(amount, .4f, .32f);
                    foreach (var surface in new[] { palette.panel, palette.joint, palette.brick, palette.WhiteFrame(1),
                        palette.windowGlass, palette.balconyGlass, palette.balconyFrames[0] })
                    {
                        Assert.That(surface.HasProperty("_Wear"), Is.True, surface.name);
                        Assert.That(surface.GetFloat("_Wear"), Is.EqualTo(amount), surface.name);
                    }
                    Assert.That(palette.roof.GetFloat("_Wear"), Is.EqualTo(.32f));
                }
                Assert.That(Has(palette.brick.name), Is.EqualTo(!panels));
                Assert.That(Has("Парапет"), Is.EqualTo(flat));
                Assert.That(Has("Рубероид"), Is.EqualTo(flat));
                Assert.That(Has("Телевизионные антенны") && Has("Снег"), Is.True);
                var snow = model.transform.Find("Снег");
                var snowMesh = snow.GetComponent<MeshFilter>().sharedMesh;
                var profile = new List<Vector4>();
                snowMesh.GetUVs(1, profile);
                var points = snowMesh.vertices;
                var sides = new HashSet<int>();
                for (int i = 0; i < points.Length; i++)
                {
                    if (profile[i].w != 2f) continue;
                    // Remove the baked thickness, as the shader does before adding fresh snow.
                    var p = points[i] + snow.localPosition - Vector3.up * profile[i].x;
                    if (Mathf.Abs(p.z) < 5.39f || Mathf.Abs(p.z) > 5.5f || Mathf.Abs(p.y - 1.54f) > .05f) continue;
                    Assert.Greater(p.y, 1.54f, "Thin snow must clear the wall below the ground-floor window");
                    sides.Add(Math.Sign(p.z));
                }
                Assert.AreEqual(2, sides.Count);
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(palette.snow.shader));
                var metal = model.transform.Find(palette.roof.name).GetComponent<MeshRenderer>();
                Assert.That(metal.bounds.max.y > 15f, Is.EqualTo(!flat));
                Assert.That(palette.felt.mainTexture, Is.Not.Null);
            }
            finally
            {
                if (model)
                {
                    foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                        UnityEngine.Object.DestroyImmediate(filter.sharedMesh);
                    UnityEngine.Object.DestroyImmediate(model);
                }
                foreach (var material in palette.PreviewInstances()) UnityEngine.Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void CanopyChanceIsPerEntranceAndStableAcrossResizes()
        {
            int missing = 0, left = 0, right = 0;
            for (int seed = 0; seed < 2000; seed++)
            {
                var layout = KhrushchevkaWorkshopModel.Canopies(seed, 8);
                missing += Array.FindAll(layout, present => !present).Length;
                for (int i = 0; i < layout.Length; i++)
                {
                    if (!layout[i]) continue;
                    int hand = new KhrushchevkaWorkshopModel.CornerBreak(seed, i).hand;
                    if (hand < 0) left++;
                    if (hand > 0) right++;
                }
                Assert.That(KhrushchevkaWorkshopModel.Canopies(seed, 3), Is.EqualTo(new[] { layout[0], layout[1], layout[2] }));
            }
            Assert.That(missing / 16000f, Is.InRange(.04f, .06f));
            Assert.That((left + right) / (16000f - missing), Is.InRange(.14f, .16f));
            Assert.That(left / (float)(left + right), Is.InRange(.45f, .55f));
        }

        [TestCase(13, -1)]
        [TestCase(11, 1)]
        public void BrokenCanopyClearsConcreteMetalSnowAndIce(int seed, int hand)
        {
            var house = Root("Chipped corner").AddComponent<KhrushchevkaWorkshop>();
            house.seed = seed;
            house.entrances = 4;
            var chip = new KhrushchevkaWorkshopModel.CornerBreak(seed, 1);
            Assert.That(chip.hand, Is.EqualTo(hand));
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            var palette = prefab.GetComponent<KhrushchevkaWorkshop>().palette.CreatePreview(.5f, 0, .3f);
            var model = new KhrushchevkaWorkshopModel(house, palette).Build();
            try
            {
                bool intactCorner = false, cutEdge = false;
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                {
                    var offset = filter.transform.localPosition;
                    foreach (var v in filter.sharedMesh.vertices)
                    {
                        Vector3 point = v + offset;
                        float u = hand * (point.x + 8.75f);
                        if (Mathf.Abs(u) > 1.4f || point.y < 2.5f || point.y > 3.65f || point.z > -6.99f) continue;
                        if (u > 1.31f - chip.width * .42f) Assert.Fail("Floating corner: " + filter.name);
                        if (filter.name != palette.canopyConcrete.name) continue;
                        intactCorner |= u < -1.30f;
                        cutEdge |= Mathf.Abs(u - (1.31f - chip.width)) < .001f;
                    }
                }
                Assert.That(intactCorner && cutEdge, Is.True);
            }
            finally
            {
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                    UnityEngine.Object.DestroyImmediate(filter.sharedMesh);
                UnityEngine.Object.DestroyImmediate(model);
                foreach (var material in palette.PreviewInstances()) UnityEngine.Object.DestroyImmediate(material);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void VentsSwingIndividuallyAndMissingCanopyLeavesNoFloatingParts(bool panels)
        {
            var house = Root("Window test").AddComponent<KhrushchevkaWorkshop>();
            house.panelFacade = panels;
            house.entrances = 4;
            house.grilles = 1;
            house.seed = 20;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab");
            var palette = prefab.GetComponent<KhrushchevkaWorkshop>().palette.CreatePreview(.5f, 0, .3f);
            var model = new KhrushchevkaWorkshopModel(house, palette).Build();
            var originalMeshes = Array.ConvertAll(model.GetComponentsInChildren<MeshFilter>(), f => f.sharedMesh);
            try
            {
                var lamp = model.transform.Find("Плафон подъезда 2");
                Assert.That(lamp.localPosition.z, Is.EqualTo(-5.61f).Within(.01f));
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                {
                    var offset = filter.transform.localPosition;
                    foreach (var v in filter.sharedMesh.vertices)
                    {
                        Vector3 point = v + offset;
                        if (Mathf.Abs(point.x + 8.75f) < 1.35f && point.y > 2.5f && point.y < 3.65f && point.z < -5.8f)
                            Assert.Fail("Unexpected canopy, snow or ice: " + filter.name);
                    }
                }
                model.transform.SetPositionAndRotation(new Vector3(15, 0, 5), Quaternion.Euler(0, 37, 0));
                var vents = model.GetComponent<WindowVents>();
                var glass = model.transform.Find(palette.windowGlass.name).GetComponent<MeshFilter>();
                var closed = glass.sharedMesh.vertices;
                foreach (int i in new[] { 0, 24, vents.Leaves.Length / 2, vents.Leaves.Length - 1 })
                {
                    var leaf = vents.Leaves[i];
                    Vector3 outward = Vector3.Cross(Vector3.up, leaf.across.normalized) * Mathf.Sign(leaf.swing);
                    Ray At(Vector3 point) => new(model.transform.TransformPoint(point + outward * 2f),
                        model.transform.TransformDirection(-outward));
                    var center = leaf.hinge + leaf.across * .5f;
                    Assert.That(vents.Pick(At(center), out bool upperIsLower), Is.EqualTo(i));
                    Assert.That(upperIsLower, Is.False);
                    var lowerCenter = center - Vector3.up * ((leaf.height + leaf.lowerHeight) / 2);
                    Assert.That(vents.Pick(At(lowerCenter), out bool lower), Is.EqualTo(i));
                    Assert.That(lower, Is.True);
                    Assert.That(vents.Pick(At(lowerCenter - Vector3.up * leaf.lowerHeight)), Is.EqualTo(-1));
                    vents.Toggle(i);
                    vents.Advance(.03f);
                    Assert.That(Mathf.Abs(leaf.angle), Is.InRange(.1f, 5f));
                    vents.Advance(1);
                    Assert.That(leaf.angle, Is.EqualTo(leaf.swing));
                    Assert.That(vents.Pick(At(leaf.hinge + leaf.Rotation * leaf.across * .5f)), Is.EqualTo(i));
                    var opened = glass.sharedMesh.vertices;
                    Assert.That(opened[leaf.glassStart + 1], Is.Not.EqualTo(closed[leaf.glassStart + 1]));
                    Assert.That(opened[vents.Leaves[i+1 == vents.Leaves.Length ? 0 : i+1].glassStart],
                        Is.EqualTo(closed[vents.Leaves[i+1 == vents.Leaves.Length ? 0 : i+1].glassStart]));
                    int lowerCorner = leaf.glassStart + 5;
                    Assert.That(opened[lowerCorner], Is.EqualTo(closed[lowerCorner]));
                    vents.Toggle(i, lower);
                    vents.Advance(.03f);
                    Assert.That(leaf.sashAngle, Is.Zero, "Vent closes first");
                    vents.Advance(1);
                    Assert.That(leaf.ventAngle, Is.Zero);
                    Assert.That(leaf.sashAngle, Is.EqualTo(leaf.swing));
                    var swung = glass.sharedMesh.vertices;
                    Vector3 pivot = leaf.hinge - glass.transform.localPosition;
                    for (int j = leaf.glassStart; j < leaf.glassStart + 8; j++)
                        Assert.That(Vector3.Distance(swung[j], pivot + leaf.Rotation * (closed[j] - pivot)), Is.LessThan(.0001f));
                    var movedCenter = lowerCenter + (leaf.Rotation * leaf.across - leaf.across) * .5f;
                    Assert.That(vents.Pick(At(movedCenter), out bool movedLower), Is.EqualTo(i));
                    Assert.That(movedLower, Is.True);
                    vents.Toggle(i, movedLower);
                    vents.Advance(1);
                    Assert.That(glass.sharedMesh.vertices, Is.EqualTo(closed));
                    vents.SetOpening(i, WindowVents.Opening.Sash);
                    vents.Advance(.12f);
                    Assert.That(leaf.ventAngle, Is.Zero);
                    Assert.That(Mathf.Abs(leaf.sashAngle), Is.GreaterThan(0));
                    vents.Toggle(i);
                    vents.Advance(1);
                    Assert.That(glass.sharedMesh.vertices, Is.EqualTo(closed));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
                foreach (var mesh in originalMeshes) UnityEngine.Object.DestroyImmediate(mesh);
                foreach (var material in palette.PreviewInstances()) UnityEngine.Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void WorkshopFlightReturnsToPreviousOrbit()
        {
            var house = Root("Workshop camera test").AddComponent<KhrushchevkaWorkshop>();
            var camera = Root("House camera").AddComponent<Camera>();
            camera.fieldOfView = 40f;
            camera.nearClipPlane = .3f;
            typeof(KhrushchevkaWorkshop).GetField("orbitCamera", Private).SetValue(house, camera);
            var orbit = (OrbitCamera)typeof(KhrushchevkaWorkshop).GetField("orbit", Private).GetValue(house);
            orbit.SetTarget(Vector3.up * 7.3f, 35f);
            orbit.SetAngles(24f, 9f);
            orbit.Move(camera, Vector2.zero, Vector2.zero, 0, 0, .25f);
            var start = camera.transform.position;
            var rotation = camera.transform.rotation;
            house.SetFreeCamera(true);
            Assert.That(camera.fieldOfView, Is.EqualTo(60f).Within(.001f));
            var flight = camera.GetComponent<TopDownCamera>();
            Assert.That(flight.enabled, Is.False);
            flight.MoveFreeCamera(camera.transform, new GamepadControls.Frame { Move = Vector2.up, Look = Vector2.right }, .1f, false);
            Assert.That(Vector3.Distance(camera.transform.position, start), Is.GreaterThan(1f));
            Assert.That(Quaternion.Angle(rotation, camera.transform.rotation), Is.GreaterThan(10f));
            float shadows = QualitySettings.shadowDistance;
            try
            {
                Invoke(house, "UpdateCamera");
                Assert.That(Vector3.Distance(camera.transform.position, start), Is.GreaterThan(1f));
            }
            finally
            {
                house.SetFreeCamera(false);
                QualitySettings.shadowDistance = shadows;
            }
            Assert.That(camera.transform.position, Is.EqualTo(start));
            Assert.That(Quaternion.Angle(rotation, camera.transform.rotation), Is.LessThan(.05f));
            Assert.That(camera.fieldOfView, Is.EqualTo(40f).Within(.001f));
            Assert.That(camera.nearClipPlane, Is.EqualTo(.3f).Within(.001f));
        }

        [SetUp]
        public void SetUp()
        {
            hadSave = PlayerPrefs.HasKey(SaveKey);
            previousSave = PlayerPrefs.GetString(SaveKey);
            PlayerPrefs.DeleteKey(SaveKey);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var root in roots)
                if (root) UnityEngine.Object.DestroyImmediate(root);
            roots.Clear();
            if (hadSave) PlayerPrefs.SetString(SaveKey, previousSave);
            else PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
        }

        [Test]
        public void FreshPlayerUsesBundledPathsAndStartUntilACustomLayoutIsSaved()
        {
            Assert.That(CourtyardObjectEditor.TryLoadStartPoint(out _), Is.True);
            Assert.That(CourtyardObjectEditor.LoadSavedGroundEdits(),
                Has.Some.Matches<GroundEdit>(edit => edit.tool == GroundTool.Footpath));
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.False);

            // An intentionally empty courtyard is a valid edit, not a first launch.
            PlayerPrefs.SetString(SaveKey, "{\"version\":2,\"items\":[],\"terrain\":[],\"hasStartPoint\":false}");
            Assert.That(CourtyardObjectEditor.TryLoadStartPoint(out _), Is.False);
            Assert.That(CourtyardObjectEditor.LoadSavedGroundEdits(), Is.Empty);
        }

        // Removing live-setting capture or automatic dirty detection must break these round trips.
        [TestCase(false, "Update")]
        [TestCase(true, "Update")]
        [TestCase(false, "OnDisable")]
        [TestCase(true, "OnApplicationPause")]
        public void ChangedHouseSettingsAreAutomaticallySavedAndRestored(bool copy, string lifecycle)
        {
            var editor = CreateEditor(out var house);
            if (copy) house = CreateCopy(editor);
            house.SetLitWindows(.73f);
            house.seed = 913;
            house.panelFacade = true;
            house.flatRoof = true;
            house.tripleLandingWindows = true;
            house.entrances = 6;
            house.glazing = .61f;
            house.grilles = .42f;
            house.wear = .27f;
            house.roofWear = .81f;
            house.downpipeWear = .19f;
            house.icicleAmount = .36f;

            if (lifecycle == "OnApplicationPause") Invoke(editor, lifecycle, true);
            else Invoke(editor, lifecycle);
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.True, "House changes must be saved without moving an object or exporting JSON.");

            var restarted = CreateEditor(out var restoredOriginal);
            Restore(restarted);
            var restored = copy
                ? ((Transform)Get(restarted, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : restoredOriginal;
            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.litWindows, Is.EqualTo(.73f));
            Assert.That(restored.seed, Is.EqualTo(913));
            Assert.That(restored.panelFacade, Is.True);
            Assert.That(restored.flatRoof, Is.True);
            Assert.That(restored.tripleLandingWindows, Is.True);
            Assert.That(restored.entrances, Is.EqualTo(6));
            Assert.That(restored.glazing, Is.EqualTo(.61f));
            Assert.That(restored.grilles, Is.EqualTo(.42f));
            Assert.That(restored.wear, Is.EqualTo(.27f));
            Assert.That(restored.roofWear, Is.EqualTo(.81f));
            Assert.That(restored.downpipeWear, Is.EqualTo(.19f));
            Assert.That(restored.icicleAmount, Is.EqualTo(.36f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplicitLayoutSaveCapturesCurrentWindowPercentage(bool copy)
        {
            var editor = CreateEditor(out var house);
            if (copy) house = CreateCopy(editor);
            house.SetLitWindows(.87f);
            Invoke(editor, "Save");
            var restarted = CreateEditor(out var restoredOriginal);
            Restore(restarted);
            var restored = copy
                ? ((Transform)Get(restarted, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : restoredOriginal;
            Assert.That(restored.litWindows, Is.EqualTo(.87f));
        }

        [TestCase(false, "")]
        [TestCase(true, "")]
        [TestCase(false, ",\"house\":null")]
        [TestCase(true, ",\"house\":null")]
        [TestCase(false, ",\"house\":{\"entrances\":0,\"litWindows\":0}")]
        [TestCase(true, ",\"house\":{\"entrances\":0,\"litWindows\":0}")]
        public void LegacyLayoutWithoutHouseSettingsRetainsModelDefaults(bool copy, string settings)
        {
            string identity = copy ? "\"copyId\":\"legacy-copy\",\"houseNumber\":30" : "\"original\":\"house:12\"";
            PlayerPrefs.SetString(SaveKey, "{\"version\":2,\"items\":[{\"model\":7," + identity + settings + "}]}");
            var editor = CreateEditor(out var original);
            Restore(editor);
            var restored = copy
                ? ((Transform)Get(editor, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : original;
            Assert.That(restored.litWindows, Is.EqualTo(.32f), "Absent legacy settings must not become a command to turn every window off.");
            Assert.That(restored.entrances, Is.EqualTo(4));
            Assert.That(restored.seed, Is.EqualTo(447));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IntentionallyUnlitHouseStaysUnlitAfterRestart(bool copy)
        {
            var editor = CreateEditor(out var house);
            if (copy) house = CreateCopy(editor);
            house.SetLitWindows(0f);
            Invoke(editor, "Save");
            var restarted = CreateEditor(out var original);
            Restore(restarted);
            var restored = copy
                ? ((Transform)Get(restarted, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : original;
            Assert.That(restored.litWindows, Is.Zero);
            Assert.That(restored.entrances, Is.EqualTo(4));
        }

        [Test]
        public void DisabledUninitializedEditorDoesNotOverwriteExistingLayout()
        {
            const string savedLayout = "{\"version\":2,\"items\":[],\"deleted\":[\"house:12\"]}";
            PlayerPrefs.SetString(SaveKey, savedLayout);
            var editor = Root("Uninitialized persistence test camera").AddComponent<CourtyardObjectEditor>();
            Invoke(editor, "OnDisable");
            Assert.That(PlayerPrefs.GetString(SaveKey), Is.EqualTo(savedLayout));
        }

        [Test]
        public void UnchangedTrackedHouseDoesNotCreateASaveOnDisable()
        {
            var editor = CreateEditor(out _);
            Invoke(editor, "OnDisable");
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.False);
        }

        [TestCase(1, .45f, "Update")]
        [TestCase(0, 0f, "Update")]
        [TestCase(1, .45f, "OnDisable")]
        [TestCase(1, .45f, "OnApplicationPause")]
        public void HouseCountAndBuildingSnowAreAutomaticallyRestored(int count, float snow, string lifecycle)
        {
            var editor = CreateEditor(out var house);
            var weather = AttachWeather(editor, house);
            Invoke(editor, "Update");
            weather.SetHouseCount(count);
            weather.SetHouseSnowAmount(snow);
            if (lifecycle == "OnApplicationPause") Invoke(editor, lifecycle, true);
            else Invoke(editor, lifecycle);
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.True);

            var restarted = CreateEditor(out var restartedHouse);
            var restoredWeather = AttachWeather(restarted, restartedHouse);
            Restore(restarted);
            // WorldAtmosphere.Start may bind its defaults after the editor's Start.
            restoredWeather.SetHouseCount(2);
            restoredWeather.SetHouseSnowAmount(1f);
            Invoke(restarted, "Update");
            Assert.That(restoredWeather.ConfiguredHouseCount, Is.EqualTo(count));
            Assert.That(restoredWeather.HouseSnowAmount, Is.EqualTo(snow));
            Assert.That(restartedHouse.snowAmount, Is.EqualTo(snow));
        }

        [TestCase("")]
        [TestCase(",\"houseEnvironment\":null")]
        public void OldLayoutRetainsDefaultHouseCountAndBuildingSnow(string environment)
        {
            PlayerPrefs.SetString(SaveKey, "{\"version\":2,\"items\":[]" + environment + "}");
            var editor = CreateEditor(out var house);
            var weather = AttachWeather(editor, house);
            Restore(editor);
            Invoke(editor, "Update");
            Assert.That(weather.ConfiguredHouseCount, Is.EqualTo(2));
            Assert.That(weather.HouseSnowAmount, Is.EqualTo(1f));
        }

        WorldAtmosphere AttachWeather(CourtyardObjectEditor editor, KhrushchevkaWorkshop house)
        {
            var weather = Root("Persistence test atmosphere").AddComponent<WorldAtmosphere>();
            var second = Root("Persistence test second house").AddComponent<KhrushchevkaWorkshop>();
            var houses = new KhrushchevkaWorkshop[CourtyardHouseLayout.Houses.Length];
            houses[0] = house;
            houses[1] = second;
            Set(weather, "houses", houses);
            weather.SetHouseCount(2);
            Set(editor, "weather", weather);
            return weather;
        }

        CourtyardObjectEditor CreateEditor(out KhrushchevkaWorkshop house)
        {
            var camera = Root("Persistence test camera");
            var editor = camera.AddComponent<CourtyardObjectEditor>();
            var district = Root("Persistence test houses");
            house = district.AddComponent<KhrushchevkaWorkshop>();
            house.placedInWorld = true;
            var courtyard = Root("Persistence test courtyard");
            Set(editor, "houses", district.transform);
            Set(editor, "courtyard", courtyard.transform);
            var model = typeof(CourtyardObjectEditor).GetNestedType("Model", BindingFlags.NonPublic);
            Invoke(editor, "RegisterGenerated", district, Enum.Parse(model, "House"), "house:12", null);
            return editor;
        }

        KhrushchevkaWorkshop CreateCopy(CourtyardObjectEditor editor)
        {
            var itemType = typeof(CourtyardObjectEditor).GetNestedType("Item", BindingFlags.NonPublic);
            var item = Activator.CreateInstance(itemType, true);
            itemType.GetField("model").SetValue(item, 7);
            itemType.GetField("copyId").SetValue(item, "test-house-copy");
            Invoke(editor, "SpawnHouse", item, false);
            return ((Transform)Get(editor, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true);
        }

        GameObject Root(string name)
        {
            var root = new GameObject(name);
            root.SetActive(false);
            roots.Add(root);
            return root;
        }

        static void Restore(CourtyardObjectEditor editor)
        {
            var steps = (System.Collections.IEnumerable)Invoke(editor, "Restore", (object)null);
            foreach (var _ in steps) { }
        }

        static object Invoke(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, Private).Invoke(target, args);
        static object Get(object target, string field) => target.GetType().GetField(field, Private).GetValue(target);
        static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    }
}
