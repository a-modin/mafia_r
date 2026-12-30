using NUnit.Framework;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class IkarusModelTests
    {
        const string Folder = "Assets/Driving/Models/Ikarus/";
        static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Ikarus 280.prefab");

        [Test]
        public void CabinLightsFollowDarknessAndBothSectionsIndependentlyOfHeadlights()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var controls = car.GetComponent<VehicleInteractions>();
                var kit = controls.ikarus;
                var bus = car.GetComponent<ArticulatedBus>();
                var block = new MaterialPropertyBlock();
                controls.SetParkedHeadlights(false);
                kit.lighting = car.AddComponent<WorldAtmosphere>();
                kit.lighting.hour = 22;
                controls.Advance(.1f);
                bus.trailer.transform.localRotation = Quaternion.Euler(0, 38, 0);
                foreach (var section in new[] { bus.tractor.transform, bus.trailer.transform })
                {
                    var interior = section.Find("Interior").GetComponent<Renderer>();
                    interior.GetPropertyBlock(block);
                    Assert.Greater(block.GetColor("_CabinGlow").maxColorComponent, 1f);
                    var lamps = section.Find("Cabin lights").GetComponentsInChildren<Light>();
                    Assert.True(lamps.Any(l => l.name == "Aisle" && l.enabled));
                    foreach (var side in new[] { -1, 1 })
                    {
                        var windows = lamps.Where(l => l.name == "Window" &&
                            side * section.InverseTransformPoint(l.transform.position).x > 0).ToArray();
                        Assert.GreaterOrEqual(windows.Length, 2);
                        foreach (var lamp in windows)
                        {
                            Assert.That(lamp.intensity, Is.EqualTo(.85f).Within(.001f));
                            var ray = new Ray(lamp.transform.position, lamp.transform.forward);
                            var road = new Plane(section.up, section.position - section.up * ArticulatedBus.GroundOffset);
                            Assert.True(road.Raycast(ray, out float distance));
                            Assert.Less(distance, lamp.range);
                            Assert.Greater(side * section.InverseTransformPoint(ray.GetPoint(distance)).x, 2f);
                        }
                    }
                }
                Assert.True(kit.beams.All(l => l.intensity == 0));
                kit.lighting.hour = 12;
                controls.SetParkedHeadlights(true);
                controls.Advance(.1f);
                foreach (var section in new[] { bus.tractor.transform, bus.trailer.transform })
                {
                    Assert.False(section.Find("Cabin lights").gameObject.activeSelf);
                    section.Find("Interior").GetComponent<Renderer>().GetPropertyBlock(block);
                    Assert.Zero(block.GetColor("_CabinGlow").maxColorComponent);
                }
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void DoorPairsFoldInwardReverseMidStrokeAndRestoreIndividually()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var controls = car.GetComponent<VehicleInteractions>();
                var doors = controls.ikarus;
                var bus = car.GetComponent<ArticulatedBus>();
                bus.trailer.transform.localRotation = Quaternion.Euler(0, 38, 0);
                doors.SetAll(true);
                controls.Advance(.575f);
                for (int j = 0; j < 8; j++)
                {
                    var post = doors.jambLeaves[j];
                    var wing = doors.foldingLeaves[j];
                    Assert.AreSame(j < 4 ? bus.tractor.transform : bus.trailer.transform, post.parent);
                    Assert.AreSame(post, wing.parent);
                    Assert.That(post.parent.InverseTransformPoint(wing.position).x, Is.LessThan(1.06f));
                    Assert.That(Quaternion.Angle(Quaternion.identity, post.localRotation), Is.EqualTo(42.5f).Within(.01f));
                    Assert.That(Quaternion.Angle(Quaternion.identity, wing.localRotation), Is.EqualTo(85).Within(.01f));
                }
                controls.SetPanelOpen(2, false);
                controls.Advance(.1f);
                Assert.That(Quaternion.Angle(Quaternion.identity, doors.jambLeaves[4].localRotation), Is.InRange(1f, 42f));
                controls.Advance(2);
                Assert.IsFalse(doors.AllOpen);
                Assert.AreEqual(Quaternion.identity, doors.jambLeaves[4].localRotation);
                Assert.That(Quaternion.Angle(Quaternion.identity, doors.jambLeaves[6].localRotation), Is.EqualTo(85).Within(.01f));
                controls.CloseAll();
                controls.Advance(2);
                for (int j = 0; j < 8; j++)
                {
                    Assert.AreEqual(Quaternion.identity, doors.jambLeaves[j].localRotation);
                    Assert.AreEqual(Quaternion.identity, doors.foldingLeaves[j].localRotation);
                }
                controls.RestoreParkedPanels(9);
                for (int i = 0; i < 4; i++) Assert.AreEqual(i == 0 || i == 3, controls.IsPanelOpen(i));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void HeadlightsMarkersAndHazardsUseTheCorrectSection()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var controls = car.GetComponent<VehicleInteractions>();
                var kit = controls.ikarus;
                var trailer = car.GetComponent<ArticulatedBus>().trailer.transform;
                var block = new MaterialPropertyBlock();
                float Glow(Renderer lens)
                {
                    Assert.IsTrue(lens.sharedMaterial.IsKeywordEnabled("_EMISSION"));
                    lens.GetPropertyBlock(block);
                    return block.GetColor("_EmissionColor").maxColorComponent;
                }
                controls.SetParkedHeadlights(true);
                controls.SetHazards(true);
                controls.Advance(.2f);
                kit.effects.UpdateEffects(.2f);
                Assert.AreEqual(4, controls.indicatorLenses.Length);
                foreach (var lens in controls.indicatorLenses) Assert.Greater(Glow(lens), 0);
                foreach (var lens in kit.amberMarkers) Assert.Greater(Glow(lens), 0);
                foreach (var lens in kit.redMarkers) Assert.Greater(Glow(lens), 0);
                for (int i = 0; i < 2; i++)
                {
                    Assert.IsTrue(controls.indicatorLenses[i+2].transform.IsChildOf(trailer));
                    Assert.IsTrue(kit.effects.brakeLenses[i].transform.IsChildOf(trailer));
                    Assert.IsTrue(kit.effects.reverseLenses[i].transform.IsChildOf(trailer));
                    Assert.Greater(Glow(kit.effects.brakeLenses[i]), 0);
                    Assert.Zero(Glow(kit.effects.reverseLenses[i]));
                    Assert.Greater(Glow(kit.headlamps[i]), 0);
                    Assert.Greater(kit.beams[i].intensity, 0);
                }
                controls.Advance(.4f);
                foreach (var lens in controls.indicatorLenses) Assert.Zero(Glow(lens));
                foreach (var lens in kit.amberMarkers) Assert.Greater(Glow(lens), 0);
                controls.SetParkedHeadlights(false);
                controls.Advance(.5f);
                foreach (var lens in controls.indicatorLenses) Assert.Greater(Glow(lens), 0);
                foreach (var lens in kit.headlamps) Assert.Zero(Glow(lens));
                foreach (var beam in kit.beams) Assert.Zero(beam.intensity);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void RoadGrimeStartsHalfwayAndMovesWithTheFoldingDoors()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var finish = car.GetComponent<VehicleGrime>();
                var controls = car.GetComponent<VehicleInteractions>();
                Assert.AreEqual(50, finish.Percent);
                var block = new MaterialPropertyBlock();
                var wing = controls.ikarus.foldingLeaves[7].GetComponent<MeshRenderer>();
                wing.GetPropertyBlock(block);
                var rest = block.GetMatrix("_GrimePanelToCar");
                Assert.AreEqual(.5f, block.GetFloat("_RoadGrime"));
                controls.RestoreParkedPanels(15);
                car.SetActive(false);
                car.SetActive(true);
                wing.GetPropertyBlock(block);
                Assert.AreEqual(rest, block.GetMatrix("_GrimePanelToCar"));
                foreach (int percent in new[] { 0, 100, 50 })
                {
                    finish.Percent = percent;
                    foreach (var renderer in car.GetComponentsInChildren<MeshRenderer>())
                    {
                        var slots = renderer.sharedMaterials;
                        for (int i = 0; i < slots.Length; i++)
                        {
                            if (slots[i].name == "Ochre")
                            {
                                renderer.GetPropertyBlock(block);
                                Assert.AreEqual(percent * .01f, block.GetFloat("_RoadGrime"), renderer.name);
                            }
                            if (slots[i].name == "Glass")
                            {
                                renderer.GetPropertyBlock(block, i);
                                Assert.AreEqual(percent * .01f, block.GetFloat("_WindowGrime"), renderer.name);
                            }
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void CoachSnowIsIndependentOfDirtAndReachesBothSectionsAndEveryPane()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var finish = car.GetComponent<VehicleGrime>();
                Assert.AreEqual(VehicleGrime.DefaultBusSnow, finish.BusSnowPercent);
                var block = new MaterialPropertyBlock();
                var sections = car.GetComponentsInChildren<IkarusDamage>();
                Assert.AreEqual(2,sections.Length);
                foreach (int value in new[]{0,100,35})
                {
                    finish.BusSnowPercent=value;
                    Assert.AreEqual(50, finish.Percent);
                    foreach(var section in sections)
                    {
                        foreach(string part in new[]{"Body","Chassis"})
                        {
                            section.transform.Find(part).GetComponent<Renderer>().GetPropertyBlock(block);
                            Assert.AreEqual(value*.01f,block.GetFloat("_CoachSnow"));
                            if (part=="Body") Assert.AreEqual(1,block.GetFloat("_CoachFinish"));
                        }
                        foreach(var pane in section.panes)
                        {
                            pane.GetPropertyBlock(block,0);
                            Assert.AreEqual(value*.01f,block.GetFloat("_CoachSnow"),pane.name);
                            var mesh=pane.GetComponent<MeshFilter>().sharedMesh;
                            Assert.AreEqual(mesh.vertexCount,mesh.uv2.Length);
                            if (pane.name.StartsWith("Pane ")) Assert.IsTrue(pane.transform.parent.name.StartsWith("Door "));
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase(false, -1, 1.70f, .25f, "Chassis")]
        [TestCase(false, -1, 4.44f, .07f, "Chassis")]
        [TestCase(false, -1, 4.44f, .57f, "Interior")]
        [TestCase(true, 1, -4.50f, .25f, "Chassis")]
        [TestCase(true, -1, -2.91f, .57f, "Interior")]
        public void SideImpactKeepsWheelWellsFloorAndSeatsInside(bool rear, int side, float z, float height, string part)
        {
            var bus = Object.Instantiate(Prefab.GetComponent<ArticulatedBus>());
            try
            {
                bus.trailer.transform.localRotation = Quaternion.Euler(0, 27, 0);
                var section = (rear ? bus.trailer : bus.tractor).transform;
                var damage = section.GetComponent<IkarusDamage>();
                var shell = section.Find("Body").GetComponent<MeshFilter>();
                var inside = section.Find(part).GetComponent<MeshFilter>();
                var original = inside.sharedMesh;
                var ray = new Ray(section.TransformPoint(2 * side, height, z), -side * section.right);
                float Distance(MeshFilter filter)
                {
                    float distance = 1.2f;
                    Assert.IsTrue(MeshPick.Closer(filter.sharedMesh, filter.transform, ray, ref distance, out _), filter.name);
                    return distance;
                }
                float before = Distance(inside);
                damage.ApplyImpact(new Vector3(1.25f * side, height, z), -side * Vector3.right, 21);
                float after = Distance(inside);
                Assert.Greater(after - before, .055f, part);
                Assert.Greater(after - Distance(shell), .015f, "The outer sheet should cover the interior");
                var rest = original.vertices;
                var bent = inside.sharedMesh.vertices;
                for (int i = 0; i < rest.Length; i++)
                    if (side * rest[i].x < 0 || Mathf.Abs(rest[i].z - z) > 1.2f)
                        Assert.AreEqual(rest[i], bent[i]);
                damage.Restore();
                Assert.AreSame(original, inside.sharedMesh);
            }
            finally { Object.DestroyImmediate(bus.gameObject); }
        }

        [Test]
        public void LocalDamageIsCappedAndResetRepairsBothSections()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var front=car.GetComponent<IkarusDamage>();
                var rear=car.GetComponent<ArticulatedBus>().trailer.GetComponent<IkarusDamage>();
                var body=front.transform.Find("Body").GetComponent<MeshFilter>();
                var source=body.sharedMesh;
                var point=new Vector3(1.23f,.23f,5.84f);
                front.ApplyImpact(point,Vector3.left,3);
                Assert.AreSame(source,body.sharedMesh);
                front.ApplyImpact(point,Vector3.left,12);
                Assert.AreNotSame(source,body.sharedMesh);
                float MaxDepth() => source.vertices.Zip(body.sharedMesh.vertices,Vector3.Distance).Max();
                float dent=MaxDepth();
                Assert.That(dent,Is.InRange(.018f,.1121f));
                front.ApplyImpact(point,Vector3.left,12);
                Assert.That(MaxDepth(),Is.EqualTo(dent).Within(.0001f));
                var block=new MaterialPropertyBlock();
                bool Cracked(Renderer pane)
                {
                    pane.GetPropertyBlock(block,0);
                    return block.GetVector("_FractureState").x>0;
                }
                Assert.AreEqual("Window R1_3",front.panes.Single(Cracked).name);
                Assert.IsFalse(rear.panes.Any(Cracked));
                var strip = body.transform.Find("Bumper snow Body").GetComponent<MeshFilter>();
                var fresh = strip.sharedMesh.vertices;
                var nose=new Vector3(.82f,.24f,9.55f);
                front.ApplyImpact(nose,Vector3.back,17f);
                Assert.Greater(fresh.Zip(strip.sharedMesh.vertices, (a,b) => a.z-b.z).Max(), .12f);
                var crushed = body.sharedMesh.vertices;
                var rest = source.vertices;
                float beam = 0, apron = 0, drop = 0;
                for (int i=0; i<rest.Length; i++)
                {
                    if (rest[i].z < 9.45f) continue;
                    if (rest[i].y < -.25f && rest[i].z > 9.60f)
                    {
                        beam = Mathf.Max(beam, rest[i].z-crushed[i].z);
                        drop = Mathf.Max(drop, rest[i].y-crushed[i].y);
                    }
                    if (rest[i].y > .15f && rest[i].y < .42f)
                        apron = Mathf.Max(apron, rest[i].z-crushed[i].z);
                }
                Assert.Greater(beam,.14f);
                Assert.Greater(drop,.035f);
                Assert.Greater(apron,.07f);
                rear.ApplyImpact(new Vector3(-.84f,.24f,-6.94f),Vector3.forward,14f);
                var windshield = front.panes.Single(r=>r.name.StartsWith("Windshield ") && Cracked(r));
                windshield.GetPropertyBlock(block,0);
                Assert.AreEqual(2, block.GetVector("_FractureState").x);
                Assert.Greater(block.GetVector("_FractureState").y,0);
                Assert.IsFalse(PaneFracture.Retained(windshield));
                Assert.IsTrue(Cracked(rear.panes.Single(r=>r.name=="Glass")));
                var controls=car.GetComponent<VehicleInteractions>();
                controls.SetParkedHeadlights(true);
                controls.SetHazards(true);
                controls.Advance(.1f);
                controls.ikarus.effects.UpdateEffects(.1f);
                Assert.AreEqual(1,controls.ikarus.headlamps.Count(l=>!l.enabled));
                Assert.AreEqual(1,controls.ikarus.effects.brakeLenses.Count(l=>!l.enabled));
                foreach(var lamp in front.lamps.Concat(rear.lamps).Where(l=>!l.enabled))
                {
                    var light=lamp.GetComponentInChildren<Light>();
                    Assert.IsFalse(light.enabled);
                    Assert.Zero(light.intensity);
                }
                front.ApplyImpact(nose,Vector3.back,60f);
                Assert.LessOrEqual(MaxDepth(),IkarusDamage.MaxDent+.0001f);
                front.Restore();
                rear.Restore();
                CollectionAssert.AreEqual(fresh, strip.sharedMesh.vertices);
                Assert.AreSame(source,body.sharedMesh);
                Assert.IsFalse(front.panes.Concat(rear.panes).Any(Cracked));
                Assert.IsTrue(front.lamps.Concat(rear.lamps).All(l=>l.enabled && l.GetComponentInChildren<Light>().enabled));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void SnowSettlesOnBothRoofsBumpersAndMirrorsWithoutChangingSlush()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var bus = car.GetComponent<ArticulatedBus>();
                var cover = car.GetComponent<VehicleSnowCover>();
                var snow = new SerializedObject(cover);
                Assert.IsTrue(snow.FindProperty("powderMaterial").objectReferenceValue);
                snow.FindProperty("powderMaterial").objectReferenceValue = null;
                snow.ApplyModifiedPropertiesWithoutUndo();
                var caps = snow.FindProperty("caps");
                Assert.AreEqual(6, caps.arraySize);
                var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/Bench/Resources/Bench Snow.mat");
                foreach (var section in new[] { bus.tractor, bus.trailer })
                {
                    var body = section.transform.Find("Body");
                    var parts = body.GetComponentsInChildren<MeshRenderer>().Where(r => r.transform.parent == body).ToArray();
                    Assert.AreEqual(section == bus.tractor ? 4 : 2, parts.Length);
                    Assert.IsTrue(body.Find("Снег · Body"));
                    Assert.IsTrue(body.Find("Bumper snow Body"));
                    if (section == bus.tractor) Assert.IsTrue(body.Find("Mirror snow L") && body.Find("Mirror snow R"));
                    foreach (var part in parts)
                    {
                        Assert.AreSame(material, part.sharedMaterial);
                        var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                        Assert.Greater(mesh.normals[mesh.vertexCount/2].y, .8f);
                        Assert.AreEqual(mesh.vertexCount, mesh.uv3.Length);
                        Assert.AreEqual(mesh.vertexCount, mesh.uv4.Length);
                    }
                }
                var layers = Enumerable.Range(0,6).Select(i =>
                    (MeshRenderer)caps.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
                var heights = layers.Select(r => r.bounds.max.y).ToArray();
                Assert.AreEqual(100, cover.RemainingPercent);
                cover.SetInitialPercent(70);
                for (int i=0; i<layers.Length; i++)
                {
                    Assert.IsTrue(layers[i].enabled);
                    Assert.Less(layers[i].bounds.max.y, heights[i] - .01f);
                }
                cover.ShedSnow(Vector3.forward * 7, 3);
                Assert.AreEqual(70, cover.RemainingPercent);
                cover.ShedSnow(Vector3.forward * 17, 1);
                Assert.Less(cover.RemainingPercent, 70);
                cover.SetInitialPercent(100);
                cover.ShedSnow(Vector3.forward * 17, 26);
                typeof(VehicleSnowCover).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(cover, null);
                Assert.IsTrue(layers.All(r => !r.enabled));
                Assert.Zero(cover.RemainingPercent);
                cover.SetRemainingPercent(100);
                Assert.IsTrue(layers.All(r => r.enabled));
                for (int i=0; i<layers.Length; i++)
                    Assert.That(layers[i].bounds.max.y, Is.EqualTo(heights[i]).Within(.001f));
                cover.SetInitialPercent(0);
                Assert.IsTrue(layers.All(r => !r.enabled));
                Assert.AreEqual(VehicleGrime.DefaultBusSnow, car.GetComponent<VehicleGrime>().BusSnowPercent);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void SideExhaustDarkensUnderDieselLoadAndStopsWithTheEngine()
        {
            var car = Object.Instantiate(Prefab);
            try
            {
                var bus = car.GetComponent<ArticulatedBus>();
                var effects = car.GetComponent<VehicleEffects>();
                var outlet = effects.exhaust.transform;
                Assert.AreSame(bus.tractor, outlet.GetComponentInParent<Rigidbody>());
                Vector3 p = bus.tractor.transform.InverseTransformPoint(outlet.position);
                Assert.Less(p.x,-1.23f);
                Assert.That(p.y, Is.InRange(-.74f,-.6f));
                Assert.Greater(p.z, ArticulatedBus.PivotOffset + ArticulatedBus.Radius);
                Assert.Less(Vector3.Dot(outlet.forward,bus.tractor.transform.right), -.8f);
                typeof(VehicleEffects).GetMethod("Awake", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(effects, null);
                var cloud = outlet.Find("Exhaust plume").GetComponent<ParticleSystem>();
                Assert.AreEqual(ParticleSystemSimulationSpace.World, cloud.main.simulationSpace);
                effects.vehicle.SetEngineRunning(true);
                effects.UpdateEffects(.02f);
                var idle = cloud.main.startColor.color;
                Assert.That(idle.r, Is.InRange(.1f,.45f));
                float rate = cloud.emission.rateOverTime.constant;
                Assert.Greater(rate, 0);
                float jet = effects.exhaust.emission.rateOverTime.constant;
                var rear = bus.trailer.GetComponent<IkarusDamage>();
                rear.ApplyImpact(new Vector3(-.84f,.24f,-6.94f),Vector3.forward,14f);
                effects.UpdateEffects(.02f);
                Assert.That(rate, Is.EqualTo(.60f * cloud.emission.rateOverTime.constant).Within(.001f));
                Assert.That(jet, Is.EqualTo(.60f * effects.exhaust.emission.rateOverTime.constant).Within(.001f));
                rear.Restore();
                effects.UpdateEffects(.02f);
                Assert.That(cloud.emission.rateOverTime.constant, Is.EqualTo(rate).Within(.001f));
                Assert.Greater(cloud.main.startSize.constantMax, 1f);
                for (int i=0; i<30; i++) bus.Drive(1,0,false,0,.02f);
                effects.UpdateEffects(.02f);
                Assert.Greater(cloud.emission.rateOverTime.constant, rate);
                Assert.Less(cloud.main.startColor.color.r, idle.r);
                effects.vehicle.SetEngineRunning(false);
                effects.UpdateEffects(.02f);
                Assert.Zero(effects.exhaust.emission.rateOverTime.constant);
                Assert.Zero(cloud.emission.rateOverTime.constant);
                Assert.Zero(cloud.emission.rateOverDistance.constant);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void SectionsKeepTheirPhysicsAndUseTheExistingDynamicBellows()
        {
            var bus = Prefab.GetComponent<ArticulatedBus>();
            var bellows = Prefab.GetComponentsInChildren<BusBellows>(true);
            Assert.AreEqual(1, bellows.Length);
            Assert.AreSame(bus.trailer.transform, bellows[0].rear);
            Assert.IsNull(bellows[0].GetComponent<MeshFilter>().sharedMesh);
            foreach (var filter in Prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.gameObject == bellows[0].gameObject) continue;
                string file = filter.name == "Exhaust_Tips" ? "Exhaust tip.asset" :
                    filter.sharedMesh.name.StartsWith("Snow ") ? filter.sharedMesh.name + ".asset" : "Ikarus 280.fbx";
                Assert.AreEqual(Folder + file, AssetDatabase.GetAssetPath(filter.sharedMesh));
                var mats = filter.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.AreEqual(filter.sharedMesh.subMeshCount, mats.Length);
                foreach (var m in mats) Assert.IsTrue(m && m.shader, filter.name);
            }
            // Physics only binds the collider to a rigidbody in a live instance.
            var instance = Object.Instantiate(bus);
            try
            {
                CheckBodies(instance);
            }
            finally { Object.DestroyImmediate(instance.gameObject); }
        }

        static void CheckBodies(ArticulatedBus bus)
        {
            foreach (var section in new[] { bus.tractor, bus.trailer })
            {
                var body = section.transform.Find("Body");
                var collider = body.GetComponent<BoxCollider>();
                var bounds = body.GetComponent<MeshFilter>().sharedMesh.bounds;
                bool front = section == bus.tractor;
                Assert.AreSame(section, collider.attachedRigidbody);
                Assert.That(collider.size.z, Is.EqualTo(front ? 8.7f : 6.08f).Within(.001f));
                Assert.That(front ? bounds.min.z : -bounds.max.z, Is.EqualTo(BusBellows.HalfGap).Within(.001f));
                Assert.IsTrue(section.transform.Find("Chassis"));
                Assert.IsTrue(section.transform.Find("Interior"));
                Assert.IsTrue(section.transform.Find("Glass"));
            }
            Assert.IsTrue(bus.trailer.transform.Find("Hatch"));
        }

        [Test]
        public void EachWheelSpinsAboutItsOwnAxleAtColliderRadius()
        {
            var bus = Prefab.GetComponent<ArticulatedBus>();
            var views = Prefab.GetComponent<VehicleVisuals>();
            Assert.AreEqual(6, views.visuals.Length);
            for (int i = 0; i < 6; i++)
            {
                var wheel = bus.wheels[i];
                var pivot = views.visuals[i];
                Assert.AreSame(wheel, views.wheels[i]);
                Assert.AreSame(wheel.transform.parent, pivot.parent);
                Assert.AreEqual(Vector3.one, pivot.localScale);
                Assert.AreEqual(wheel.transform.localPosition.x, pivot.localPosition.x, .001f);
                Assert.AreEqual(wheel.transform.localPosition.z, pivot.localPosition.z, .001f);
                var mesh = pivot.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsTrue(mesh.isReadable);
                Assert.AreEqual(wheel.radius, mesh.bounds.extents.y, .001f);
                Assert.AreEqual(wheel.radius, mesh.bounds.extents.z, .001f);
                Assert.AreEqual(i == 2 || i == 3, mesh.bounds.size.x > .5f);
            }
        }

        [TestCase(1, 8.595f)]
        [TestCase(2, 4.505f)]
        [TestCase(3, -1.495f)]
        [TestCase(4, -5.8f)]
        public void EachEntranceHasThreeTreadsAndTwoHandrails(int number, float z)
        {
            var bus = Prefab.GetComponent<ArticulatedBus>();
            var section = (number < 3 ? bus.tractor : bus.trailer).transform;
            var entry = section.Find("Entry " + number);
            var probe = new GameObject("Stair mesh probe");
            try
            {
                var surface = probe.AddComponent<MeshCollider>();
                surface.sharedMesh = entry.GetComponent<MeshFilter>().sharedMesh;
                Physics.SyncTransforms();
                for (int i = 0; i < 3; i++)
                {
                    var ray = new Ray(new Vector3(1.02f - .24f * i, 1, z), Vector3.down);
                    Assert.IsTrue(surface.Raycast(ray, out var hit, 2));
                    Assert.AreEqual(-.505f + .204f * i, hit.point.y, .006f);
                }
                foreach (var side in new[] { -1, 1 })
                {
                    var ray = new Ray(new Vector3(.815f, .34f, z), Vector3.forward * side);
                    Assert.IsTrue(surface.Raycast(ray, out var grip, .55f));
                    Assert.That(grip.distance, Is.InRange(.39f, .47f));
                }
                Assert.IsTrue(section.Find("Door " + number + "A"));
                Assert.IsTrue(section.Find("Door " + number + "B"));
            }
            finally { Object.DestroyImmediate(probe); }
        }
    }
}
