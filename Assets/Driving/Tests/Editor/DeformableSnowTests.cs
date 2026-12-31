using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
namespace Driving.Tests
{
    public class DeformableSnowTests
    {
        [Test]
        public void StreetHeightCacheKeepsWheelCutsLiveAndResetsAfterAnEdit()
        {
            var root = new GameObject("Street snow cache");
            var ground = new Streets.StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<Streets.StreetWorkshop>();
                ground.Build(new Streets.StreetPlan { cover = Streets.Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var point = new Vector2(-1, -2);
                Assert.AreEqual(.45f, snow.SnowSurfaceY(point), .001f);
                snow.StampStreetTyre(new Vector3(-1, .025f, -3), new Vector3(-1, .025f, -1));
                Assert.Less(snow.SnowSurfaceY(point), .1f);
                Assert.AreEqual(.45f, snow.VehicleSurfaceY(point), .001f);
                // Include one sample across each tile seam, just like the GPU texture.
                var row = new float[643];
                void CheckDisplacement()
                {
                    snow.StreetDisplacementRow(-321, -64, row);
                    for (int i = 0; i < row.Length; i++)
                    {
                        float x = (i - 321) * DeformableSnow.GrooveStep;
                        Assert.AreEqual(snow.StreetSurfaceY(x, -2f, .45f, .425f) - .45f, row[i], .00001f);
                    }
                }
                CheckDisplacement();
                snow.PushSnow(new Vector2(1f, -1.5f), Vector2.up, .85f, Vector2.one * .025f, 1.4f);
                Assert.Less(snow.VehicleSurfaceY(new Vector2(1f, -2f)), .3f);
                CheckDisplacement();
                ground.Build(new Streets.StreetPlan { cover = Streets.Cover.Packed, groundSnowCm = 32, snowReliefCm = 0 });
                snow.ResetStreetBanks();
                Assert.AreEqual(.32f, snow.SnowSurfaceY(point), .001f);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); ground.Dispose(); }
        }

        [Test]
        public void GrooveInterpolationMatchesAcrossFourRegionsAndEmptyNeighbours()
        {
            var root = new GameObject("Snow sample borders");
            try
            {
                var snow = root.AddComponent<DeformableSnow>();
                snow.SetSnowHeight(.3f);
                snow.Initialize();
                const float step = DeformableSnow.GrooveStep;
                float Press(float centre)
                {
                    var point = new Vector3(centre, 0, centre);
                    Assert.Greater(snow.PressLegPath(point, point, 1f), 0);
                    Assert.That(snow.SnowSurfaceY(Vector2.one * centre), Is.EqualTo(.027f).Within(.00001f));
                    return snow.SnowSurfaceY(Vector2.one * (centre - .5f * step));
                }

                float middle = Press(3f);
                Assert.That(middle, Is.InRange(.028f, .29f));
                Assert.AreEqual(.3f, snow.SnowSurfaceY(Vector2.one * -.5f * step), .00001f);
                Assert.AreEqual(middle, Press(0f), .00001f);
                Assert.AreEqual(middle, Press(-10f), .00001f);
                Assert.AreEqual(middle, Press(10f), .00001f);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void CrateMeltIsGradualAndDoesNotStackOrRefillExistingCuts()
        {
            var root = new GameObject("Crate melt");
            try
            {
                var snow = root.AddComponent<DeformableSnow>();
                snow.SetSnowHeight(.45f);
                snow.Initialize();
                var foot = Vector3.up * .45f;
                Assert.IsFalse(snow.MeltUnderCrate(foot + Vector3.up, 1));
                Assert.IsTrue(snow.MeltUnderCrate(foot, .5f));
                float half = snow.SnowSurfaceY(Vector2.zero);
                Assert.That(half, Is.InRange(.21f, .25f));
                foot.y = half;
                Assert.IsFalse(snow.MeltUnderCrate(foot, .5f));
                Assert.IsFalse(snow.MeltUnderCrate(foot, .25f));
                Assert.IsTrue(snow.MeltUnderCrate(foot, 1));
                Assert.That(snow.SnowSurfaceY(Vector2.zero), Is.InRange(.004f, .012f));
                Assert.AreEqual(.45f, snow.SnowSurfaceY(Vector2.right * 2), .001f);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void RestingCrateCompressesOnlyTheSnowBelowItsBase()
        {
            var root = new GameObject("Crate snow");
            try
            {
                var snow = root.AddComponent<DeformableSnow>();
                snow.Initialize();
                var point = Vector2.one;
                float top = snow.SnowSurfaceY(point);
                var contact = new Vector3(1, top - .008f, 1);
                for (int i = 0; i < 2; i++)
                {
                    snow.QueueCratePrint(contact, Vector2.right, new Vector2(.3f, .2f));
                    Assert.AreEqual(1, snow.FlushCratePrints());
                    Assert.That(snow.SnowSurfaceY(point), Is.EqualTo(top - .018f).Within(.001f));
                    Assert.That(snow.SnowSurfaceY(point + Vector2.up * .4f), Is.EqualTo(top).Within(.001f));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void CachedLayerFollowsTerrainEditsUndoAndSnowDepth()
        {
            var root = new GameObject("Snow layer changes");
            try
            {
                var snow = root.AddComponent<DeformableSnow>();
                snow.courtyardRoadSnow = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/Driving/Materials/Courtyard Road Snow.mat");
                snow.Initialize();
                // Exact cut-grid vertex, on the negative side of both region boundaries.
                var point = new Vector2(-25f, -35f);
                float Read()
                {
                    float expected = snow.UndisturbedDepthAt(point.x, point.y);
                    Assert.That(snow.SnowSurfaceY(point), Is.EqualTo(expected).Within(.00001f));
                    return expected;
                }
                float initial = Read();
                var undo = snow.ApplyTerrainEdits(new[] { new GroundEdit {
                    tool = GroundTool.PileSnow, from = point, to = point, radius = 2f, snowHeight = 1.5f
                } });
                Assert.That(Read(), Is.Not.EqualTo(initial));
                Assert.That(snow.UndoTerrainEdits(undo), Is.True);
                Assert.That(Read(), Is.EqualTo(initial).Within(.00001f));
                snow.SetSnowHeight(.55f);
                Read();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void DistantWheelMarksRestoreSharedSnowWithoutErasingNearbyTyres()
        {
            var root = new GameObject("Distant tracks");
            try
            {
                var snow = root.AddComponent<DeformableSnow>();
                var near = new Vector3(2, 0, 2);
                var far = new Vector3(-102, 0, -102);
                foreach (var p in new[] { near, far })
                    snow.Stamp(p, p, Vector3.right, Vector3.right, skid: 1f, tyre: true);
                snow.Flush();
                Assert.Greater(snow.SampleDepth(far), 0);
                var view = root.AddComponent<Camera>();
                view.transform.SetPositionAndRotation(Vector3.up * 30, Quaternion.Euler(90, 0, 0));
                snow.TrimTracks(near, GeometryUtility.CalculateFrustumPlanes(view));
                Assert.AreEqual(0, snow.SampleDepth(far));
                Assert.Greater(snow.SampleDepth(near), 0);
                Assert.AreEqual(1, snow.DetailedTileCount);
                snow.Stamp(far, far, Vector3.right, Vector3.right, skid: 1f, tyre: true);
                snow.Flush();
                Assert.Greater(snow.SampleDepth(far), 0);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }


        [Test] public void SettlingControlsOnlyGroundClods()
        {
            var go=new GameObject("Impact settings");
            var weather=new GameObject("Weather");
            try
            {
                weather.AddComponent<WorldAtmosphere>().snow=weather.AddComponent<ParticleSystem>();
                var snow=go.AddComponent<DeformableSnow>();
                Assert.That(snow.SettlingEnabled,Is.True);
                Assert.That(snow.SettlingDensity,Is.EqualTo(50));
                snow.SetSettlingEnabled(false);
                void Hit() => snow.ThrowImpactSnow(Vector3.up*snow.SnowHeight,Vector2.up,16f,.25f,1f,true);
                int Count(bool airborne)
                {
                    int count=0;
                    foreach(var batch in go.GetComponentsInChildren<ParticleSystem>())
                    {
                        // The drifting cloud evaporates and never contributes to deposits.
                        if(batch.name=="Impact snow dust") continue;
                        if((batch.main.gravityModifier.constant!=0)==airborne) count+=batch.particleCount;
                    }
                    return count;
                }
                Hit();
                snow.SettleVehicleClods(2f);
                int spray=Count(true);
                Assert.That(spray,Is.Positive);
                Assert.That(Count(false),Is.Zero);
                snow.SetSettlingEnabled(true);
                snow.SettlingDensity=10;
                Hit();
                snow.SettleVehicleClods(2f);
                int low=Count(false);
                Assert.That(low,Is.EqualTo((Count(true)-spray)/10));
                int beforeFull=Count(true);
                Assert.That(Count(true)-spray,Is.EqualTo(spray).Within(2));
                Assert.That(low,Is.Positive);
                snow.SetSettlingEnabled(false);
                snow.SetSettlingEnabled(true);
                snow.SettlingDensity=100;
                Hit();
                snow.SettleVehicleClods(2f);
                Assert.That(Count(false),Is.EqualTo(Count(true)-beforeFull));
                Assert.That(Count(true)-2*spray,Is.EqualTo(spray).Within(4));
                var settled=Array.Find(go.GetComponentsInChildren<ParticleSystem>(),b=>b.main.gravityModifier.constant==0);
                Assert.That(settled,Is.Not.Null);
                Assert.That(settled.particleCount,Is.Positive);
                var sample=new ParticleSystem.Particle[1];
                settled.GetParticles(sample);
                Assert.That(sample[0].position.y,Is.EqualTo(snow.SnowHeight).Within(.06f));
                Assert.That(sample[0].velocity,Is.EqualTo(Vector3.zero));
                Assert.That(sample[0].startColor,Is.EqualTo((Color32)Color.white));
                settled.Simulate(8f,false,false,true);
                Assert.That(settled.particleCount,Is.Zero);
                Hit();
                snow.SettleVehicleClods(2f);
                Hit();
                int flying=Count(true);
                snow.SetSettlingEnabled(false);
                snow.SettleVehicleClods(2f);
                Assert.That(Count(false),Is.Zero);
                Assert.That(Count(true),Is.EqualTo(flying));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(weather);
            }
        }

        [Test]
        public void ImpactDustExpandsFadesAndDoesNotSettle()
        {
            var go = new GameObject("Bank impact");
            var weather = new GameObject("Weather");
            try
            {
                weather.AddComponent<WorldAtmosphere>().snow = weather.AddComponent<ParticleSystem>();
                var snow = go.AddComponent<DeformableSnow>();
                snow.SettlingDensity = 100;
                snow.ThrowImpactSnow(Vector3.up, Vector2.up, 16f, .25f, 1f, true);
                var dust = go.transform.Find("Impact snow dust").GetComponent<ParticleSystem>();
                Assert.That(dust.particleCount, Is.Positive);
                var sample = new ParticleSystem.Particle[1];
                dust.GetParticles(sample);
                var colour = sample[0].startColor;
                Assert.That(colour.r, Is.EqualTo(255));
                Assert.That(colour.g, Is.EqualTo(255));
                Assert.That(colour.b, Is.EqualTo(255));
                Assert.That(colour.a, Is.InRange(1, 127));
                Assert.That(sample[0].velocity.z, Is.Positive);
                Assert.That(sample[0].velocity.y, Is.Positive);
                float size = sample[0].GetCurrentSize(dust);
                dust.Simulate(.15f, false, false, true);
                dust.GetParticles(sample);
                Assert.That(sample[0].position.z, Is.GreaterThan(2f), "Keep up with the bumper during the initial burst");
                Assert.That(sample[0].GetCurrentSize(dust), Is.GreaterThan(size));
                Assert.That(dust.colorOverLifetime.color.Evaluate(1f).a, Is.Zero);
                dust.Simulate(3f, false, false, true);
                Assert.That(dust.particleCount, Is.Zero);
                snow.SettleVehicleClods(3f);
                int solids = go.transform.Find("Bumper snow clods").GetComponent<ParticleSystem>().particleCount
                    + go.transform.Find("Vehicle snow powder").GetComponent<ParticleSystem>().particleCount;
                Assert.That(go.transform.Find("Settled snow").GetComponent<ParticleSystem>().particleCount, Is.EqualTo(solids));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(weather);
            }
        }

        [TestCase(true, -1f)]
        [TestCase(false, 1f)]
        public void DriftPowderFansOutWithTheSlideAndUsesTheContactColour(bool dirt, float direction)
        {
            var go = new GameObject("Drift");
            var weather = new GameObject("Weather");
            try
            {
                weather.AddComponent<WorldAtmosphere>().snow = weather.AddComponent<ParticleSystem>();
                var snow = go.AddComponent<DeformableSnow>();
                var side = new Vector3(3f, 0f, 4f).normalized * direction;
                var forward = new Vector3(-4f, 0f, 3f).normalized;
                var motion = forward * 19f + side * 6f;
                snow.ThrowDriftSpray(Vector3.zero, motion, side * 6f, dirt, 12);
                var powder = go.transform.Find("Drift grains").GetComponent<ParticleSystem>();
                var properties = new MaterialPropertyBlock();
                powder.GetComponent<ParticleSystemRenderer>().GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_FlakeFalloff"), Is.InRange(.8f, 1.5f));
                Assert.That(powder.particleCount, Is.InRange(12, 20), "At most a light scattering of grains per clod");
                var particles = new ParticleSystem.Particle[powder.particleCount];
                powder.GetParticles(particles);
                foreach (var particle in particles)
                {
                    var relative = particle.velocity - motion;
                    Assert.That(Vector3.Dot(side, relative), Is.GreaterThan(Mathf.Abs(Vector3.Dot(forward, relative))));
                    Assert.That(particle.velocity.y, Is.Positive);
                    Assert.That(particle.startSize, Is.InRange(.05f, .17f));
                    Assert.That(particle.startLifetime, Is.LessThan(1f));
                    var colour = particle.startColor;
                    if (dirt)
                    {
                        Assert.That(colour.r, Is.GreaterThan(colour.g));
                        Assert.That(colour.g, Is.GreaterThan(colour.b));
                    }
                    else Assert.That(Mathf.Min(colour.r, colour.g, colour.b), Is.GreaterThan(235));
                }
                powder.Simulate(.2f, false, false, true);
                Assert.That(powder.GetParticles(particles), Is.EqualTo(particles.Length));
                foreach (var particle in particles)
                    Assert.That(Vector3.Dot(particle.position - motion * .2f, side), Is.GreaterThan(.5f));
                snow.SetWheelSprayEnabled(false);
                snow.ThrowDriftSpray(Vector3.zero, motion, side * 6f, dirt, 12);
                Assert.That(powder.particleCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(weather);
            }
        }

        [TestCase(true, -1f)]
        [TestCase(false, 1f)]
        public void DriftSprayFollowsSidewaysMotionAndExpires(bool dirt, float direction)
        {
            var go = new GameObject("Drift spray");
            try
            {
                var snow = go.AddComponent<DeformableSnow>();
                snow.WheelSettlingDensity = 100;
                var origin = new Vector3(3f, 4f, 5f);
                var lateral = Vector3.right * (direction * 12f);
                var motion = lateral + Vector3.back * 15f;
                snow.ThrowDriftSpray(origin, motion, lateral, dirt, 12);
                var spray = go.GetComponentInChildren<ParticleSystem>();
                Assert.That(spray.name, Is.EqualTo(dirt ? "Wheel road dirt" : "Wheel snow"));
                var particles = new ParticleSystem.Particle[12];
                Assert.That(spray.GetParticles(particles), Is.EqualTo(12));
                foreach (var particle in particles)
                {
                    Assert.That(particle.position.y, Is.GreaterThanOrEqualTo(origin.y));
                    var relative = particle.velocity - motion;
                    Assert.That(direction * relative.x, Is.GreaterThan(Mathf.Abs(relative.z)));
                    Assert.That(particle.velocity.y, Is.Positive);
                    Assert.That(particle.startSize, Is.LessThan(.07f));
                }
                spray.Simulate(3f, false, false, true);
                snow.SettleVehicleClods(3f);
                Assert.That(spray.particleCount, Is.Zero);
                Assert.That(go.GetComponentsInChildren<ParticleSystem>(), Has.Length.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [TestCase(0)]
        [TestCase(37)]
        [TestCase(100)]
        public void WheelSprayRetainsSelectedShareAcrossBursts(int percent)
        {
            var go=new GameObject("Wheel spray settings");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                Assert.That(snow.WheelSprayEnabled,Is.True);
                Assert.That(snow.WheelSettlingDensity,Is.EqualTo(50));
                snow.SetWheelSprayEnabled(false);
                void Spray(bool dirt,int count) => snow.ThrowWheelSpray(Vector3.zero,Vector3.right,dirt,count);
                Spray(true,100);
                Assert.That(go.GetComponentsInChildren<ParticleSystem>(),Is.Empty);
                snow.SetWheelSprayEnabled(true);
                snow.WheelSettlingDensity=percent;
                Spray(true,173);
                snow.SettleVehicleClods(1f);
                Spray(true,127);
                Spray(false,100);
                snow.SettleVehicleClods(1f);
                int flying=0,resting=0;
                foreach(var batch in go.GetComponentsInChildren<ParticleSystem>())
                {
                    if(batch.main.gravityModifier.constant==0) resting+=batch.particleCount;
                    else flying+=batch.particleCount;
                }
                Assert.That(flying,Is.EqualTo(400));
                Assert.That(resting,Is.EqualTo(4*percent));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [TestCase(.049f,false)]
        [TestCase(.05f,true)]
        [TestCase(.2f,true)]
        [TestCase(1f,true)]
        [TestCase(1.01f,false)]
        public void WalkingCutRespectsPowderAndWaistThresholds(float depth,bool cuts)
        {
            var go=new GameObject("Snow depth threshold");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                snow.SetSnowHeight(depth);
                var step=snow.LimitWalkingStep(Vector3.zero,Vector3.forward,.29f,1f);
                Assert.That(step,Is.EqualTo(depth>1f?Vector3.zero:Vector3.forward));
                snow.PressWalkingPath(Vector3.zero,Vector3.forward,.29f,1f);
                Assert.That(snow.SnowSurfaceY(Vector2.up*.625f),Is.GreaterThanOrEqualTo(depth-.001f),"Raised centre between the legs");
                foreach(float x in new[]{-.21f,.21f})
                    Assert.That(snow.SnowSurfaceY(new Vector2(x,.625f)),cuts?Is.GreaterThan(depth):Is.EqualTo(depth).Within(.001f));
                foreach(float x in new[]{-.093f,.093f}) Assert.That(snow.SnowSurfaceY(new Vector2(x,.625f)),
                    cuts?Is.LessThan(depth):Is.EqualTo(depth).Within(.00001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void RetracingAChannelLeavesStableBanksAndNoFreshSnowForSpray()
        {
            var go=new GameObject("Displaced boot snow");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                snow.SetSnowHeight(.24f);
                Assert.That(snow.PressLegPath(Vector3.zero,Vector3.forward,1f),Is.Positive);
                var shoulder=new Vector2(.12f,.5f);
                float bank=snow.SnowSurfaceY(shoulder);
                Assert.That(bank,Is.InRange(.25f,.2951f));
                Assert.That(snow.PressLegPath(Vector3.zero,Vector3.forward,1f),Is.Zero);
                Assert.That(snow.SnowSurfaceY(shoulder),Is.EqualTo(bank).Within(.0001f));
                Assert.That(snow.PressLegPath(Vector3.up,Vector3.up+Vector3.forward,1f),Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test]
        public void ZoomRemeshesOldFootprintsWithoutChangingDepth()
        {
            var go = new GameObject("Snow zoom");
            try
            {
                var snow = go.AddComponent<DeformableSnow>();
                snow.Initialize();
                snow.SetGrooveDetail(2);
                var start = new Vector3(1,0,1);
                snow.PressLegPath(start, start + Vector3.forward, 1);
                snow.StampBoot(start, Vector3.forward, true);
                snow.Flush();
                var mesh = System.Array.Find(go.GetComponentsInChildren<MeshFilter>(),
                    f => f.sharedMesh && f.sharedMesh.name == "Snow with boot impressions").sharedMesh;
                float depth = snow.SnowSurfaceY(new Vector2(1,1.5f));
                var camera = new GameObject("Zoom camera").AddComponent<Camera>();
                camera.transform.SetParent(go.transform);
                camera.enabled = false;
                camera.transform.rotation = Quaternion.Euler(90,0,0);
                uint At(float distance)
                {
                    camera.transform.position = new Vector3(2.5f,distance,2.5f);
                    snow.FlushBootMeshes(camera);
                    return mesh.GetIndexCount(0);
                }
                uint near = At(4), medium = At(20), far = At(60);
                Assert.Less(medium, near);
                Assert.Less(far, medium);
                camera.orthographic = true;
                camera.orthographicSize = 4;
                Assert.AreEqual(near, At(60));
                Assert.AreEqual(depth, snow.SnowSurfaceY(new Vector2(1,1.5f)));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test] public void DetailSliderRemeshesExistingTrailAndPreservesDepth()
        {
            var go=new GameObject("Trail detail");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                Assert.That(snow.GrooveDetail,Is.Zero);
                snow.SetSnowHeight(.24f);snow.Initialize();
                var start=new Vector3(1,0,1);
                snow.PressLegPath(start,start+Vector3.forward,1f);
                snow.StampBoot(start,Vector3.forward,true);
                snow.Flush();
                var mesh=System.Array.Find(go.GetComponentsInChildren<MeshFilter>(),
                    f=>f.sharedMesh && f.sharedMesh.name=="Snow with boot impressions").sharedMesh;
                uint low=mesh.GetIndexCount(0);
                float depth=snow.SnowSurfaceY(new Vector2(1,1.5f));
                snow.SetGrooveDetail(1);snow.Flush();
                uint medium=mesh.GetIndexCount(0);
                Assert.That(medium,Is.GreaterThan(low));
                snow.SetGrooveDetail(2);snow.Flush();
                Assert.That(mesh.GetIndexCount(0),Is.GreaterThan(medium));
                snow.SetGrooveDetail(0);snow.Flush();
                Assert.That(mesh.GetIndexCount(0),Is.EqualTo(low));
                Assert.That(snow.SnowSurfaceY(new Vector2(1,1.5f)),Is.EqualTo(depth));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void SlidingOnDenseSnowUpdatesLocalReliefFasterThanRebuildingTheTrail()
        {
            var go = new GameObject("Close combat footprints");
            try
            {
                var snow = go.AddComponent<DeformableSnow>();
                snow.SetGrooveDetail(1);
                var centre = new Vector3(2.5f, 0, 2.5f);
                for (int i = 0; i < 40; i++)
                {
                    var direction = Quaternion.Euler(0, i * 9f, 0) * Vector3.forward;
                    snow.StampBoot(centre + direction, direction, i % 2 == 0);
                }
                snow.Flush();
                var mesh = go.transform.Find("Snow 0,0").GetComponent<MeshFilter>().sharedMesh;
                int initialCount = mesh.vertexCount;
                var times = new double[7];
                for (int i = 0; i < times.Length; i++)
                {
                    var point = centre + Vector3.right * (.11f * i);
                    snow.PressPlantedBoot(point, Vector3.forward, 1f);
                    snow.StampBoot(point, Vector3.forward, true);
                    snow.Flush();
                    times[i] = snow.LastUpdateMilliseconds;
                }
                Assert.That(mesh.vertexCount, Is.GreaterThan(initialCount));
                var updated = new System.Collections.Generic.Dictionary<Vector3,Vector3>();
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                for (int i = 0; i < vertices.Length; i++) updated.Add(vertices[i], normals[i]);
                snow.SetGrooveDetail(0);
                snow.Flush();
                snow.SetGrooveDetail(1);
                snow.Flush();
                Array.Sort(times);
                Assert.That(times[3], Is.LessThan(snow.LastUpdateMilliseconds * .5),
                    "A short slide should not reprocess all previous footprints.");
                vertices = mesh.vertices;
                normals = mesh.normals;
                Assert.That(updated.Count, Is.EqualTo(vertices.Length));
                for (int i = 0; i < vertices.Length; i++)
                    if (!updated.TryGetValue(vertices[i], out var normal) || normal != normals[i])
                        Assert.Fail($"Local relief differs from a full rebuild at {vertices[i]}.");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test] public void PlantedBootCutsHeelAndToeAndRetainsSoleRelief()
        {
            var go=new GameObject("Planted boot");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                snow.SetGrooveDetail(1);
                snow.SetSnowHeight(.3f);
                snow.Initialize();
                var contact=new Vector3(1,0,1);
                snow.PressPlantedBoot(contact,Vector3.forward,1f);
                snow.StampBoot(contact,Vector3.forward,true);
                snow.Flush();
                foreach(float z in new[]{.90f,1.09f})
                    Assert.That(snow.SnowSurfaceY(new Vector2(1,z)),Is.LessThan(.04f));
                Assert.That(snow.SnowSurfaceY(new Vector2(1.20f,1)),Is.EqualTo(.3f).Within(.001f));
                bool hasTread=false;
                foreach(var filter in go.GetComponentsInChildren<MeshFilter>())
                {
                    if(filter.sharedMesh.name!="Snow with boot impressions") continue;
                    foreach(var v in filter.sharedMesh.vertices)
                    {
                        var world=filter.transform.TransformPoint(v);
                        if(Mathf.Abs(world.x-1)<.025f && Mathf.Abs(world.z-1)<.12f && world.y<.016f)
                        { hasTread=true; break; }
                    }
                }
                Assert.That(hasTread,Is.True,"The outsole leaves relief below the packed groove floor.");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void WalkingStopsAtParkingBankAndCanBackAway()
        {
            var go=new GameObject("Real parking bank");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                snow.courtyardRoadSnow=UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Courtyard Road Snow.mat");
                snow.SetSnowHeight(1.5f);
                snow.Initialize();
                var start=new Vector3(118,.025f,SnowRoadNetwork.PracticeLot.yMax-4f);
                var requested=Vector3.forward*12f;
                var allowed=snow.LimitWalkingStep(start,requested,.29f,.99f);
                Assert.That(allowed.z,Is.GreaterThan(1f).And.LessThan(11f),"Stop at the bank, even in one long step.");
                var edge=start+allowed;
                Assert.That(snow.LimitWalkingStep(edge,Vector3.forward*.13f,.29f,.99f).z,Is.LessThan(.13f));
                Assert.That(snow.LimitWalkingStep(edge,Vector3.back,.29f,.99f),Is.EqualTo(Vector3.back));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void SweptTrackHasNoGapsAtSpeedAndRepeatedReverseCannotDigBelowRoad()
        {
            var go=new GameObject("Snow test"); var snow=go.AddComponent<DeformableSnow>();
            try
            {
                var a=new Vector3(2,0,-8); var b=new Vector3(2,0,8);
                snow.Stamp(a,b,Vector3.right,Vector3.right); snow.Flush();
                for(float z=-7.9f;z<7.9f;z+=DeformableSnow.Spacing)
                    Assert.That(snow.SampleDepth(new Vector3(2,0,z)),Is.GreaterThan(0.025f),"Gap at "+z);
                float first=snow.SampleDepth(new Vector3(2,0,0));
                for(int n=0;n<10;n++) snow.Stamp(b,a,Vector3.right,Vector3.right);
                snow.Flush();
                Assert.That(snow.SampleDepth(new Vector3(2,0,0)),Is.EqualTo(first).Within(0.000001f));
                foreach(var mesh in go.GetComponentsInChildren<MeshFilter>())
                    foreach(var v in mesh.sharedMesh.vertices) Assert.That(v.y,Is.GreaterThanOrEqualTo(-snow.SnowHeight+DeformableSnow.Residual-0.00001f));
                Assert.That(go.GetComponentsInChildren<Collider>(),Is.Empty);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void CrossingTileSeamHasMatchingGeometryAndNormals()
        {
            var go=new GameObject("Snow seam test"); var snow=go.AddComponent<DeformableSnow>();
            try
            {
                snow.Stamp(new Vector3(-2,0,-2),new Vector3(2,0,2),new Vector3(1,0,-1).normalized,new Vector3(1,0,-1).normalized);
                snow.Flush();
                var seen=new System.Collections.Generic.Dictionary<Vector2Int,(float,Vector3)>(); int duplicates=0;
                foreach(var filter in go.GetComponentsInChildren<MeshFilter>())
                {
                    if(filter.sharedMesh.vertexCount==4) continue;
                    var vertices=filter.sharedMesh.vertices; var normals=filter.sharedMesh.normals;
                    for(int i=0;i<vertices.Length;i++)
                    {
                        var world=filter.transform.TransformPoint(vertices[i]);
                        if(Mathf.Abs(world.x)>2.5f||Mathf.Abs(world.z)>2.5f) continue;
                        var key=new Vector2Int(Mathf.RoundToInt(world.x/DeformableSnow.Spacing),Mathf.RoundToInt(world.z/DeformableSnow.Spacing));
                        if(seen.TryGetValue(key,out var old)) { Assert.That(world.y,Is.EqualTo(old.Item1).Within(0.000001f)); Assert.That(Vector3.Distance(normals[i],old.Item2),Is.LessThan(0.00001f)); duplicates++; }
                        else seen[key]=(world.y,normals[i]);
                    }
                }
                Assert.That(duplicates,Is.GreaterThan(30));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [TestCase("OnApplicationFocus", true)]
        [TestCase("OnApplicationPause", false)]
        public void ResumingRestoresRoadAppearanceWithoutRebuildingEditedTerrain(string callback, bool value)
        {
            var go = new GameObject("Road resume test");
            try
            {
                var snow = go.AddComponent<DeformableSnow>();
                snow.courtyardRoadSnow = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/Driving/Materials/Courtyard Road Snow.mat");
                snow.Initialize();
                var point = new Vector2(28, -48);
                snow.ApplyTerrainEdits(new[] { new GroundEdit { tool = GroundTool.Road,
                    from = point - Vector2.up * 8f, to = point + Vector2.up * 8f, radius = 4f } });
                snow.ApplyTerrainEdits(new[] { new GroundEdit { tool = GroundTool.ClearSnow,
                    from = point, to = point, radius = 3f } });
                var tile = go.transform.Find("Snow 5,-10");
                var mesh = tile.GetComponent<MeshFilter>().sharedMesh;
                var road = tile.GetComponent<MeshRenderer>().sharedMaterial;
                var field = (Texture2D)road.GetTexture("_RoadField");
                var authored = (Texture2D)road.GetTexture("_AuthoredRoads");
                var oldTracks = road.GetTexture("_OldTracks");
                var ringTracks = road.GetTexture("_RingTracks");
                var map = SnowRoadNetwork.FieldMapping;
                int x = Mathf.FloorToInt((point.x + map.x) * map.z * field.width);
                int y = Mathf.FloorToInt((point.y + map.y) * map.w * field.height);
                var fieldPixel = field.GetPixel(x, y);
                var authoredPixel = authored.GetPixel(x, y);
                Assert.That(fieldPixel.b, Is.EqualTo(1f));
                Assert.That(authoredPixel.a, Is.Positive);

                field.SetPixel(x, y, Color.white);
                field.Apply();
                authored.SetPixel(x, y, Color.clear);
                authored.Apply();
                road.DisableKeyword("SNOW_ROAD_NETWORK");
                road.SetTexture("_RoadField", null);
                road.SetTexture("_AuthoredRoads", null);
                road.SetTexture("_OldTracks", null);
                road.SetTexture("_RingTracks", null);
                road.SetVector("_RoadFieldMap", Vector4.zero);

                const BindingFlags lifecycle = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(DeformableSnow).GetMethod(callback, lifecycle).Invoke(snow, new object[] { value });
                typeof(DeformableSnow).GetMethod("LateUpdate", lifecycle).Invoke(snow, null);

                Assert.That(road.IsKeywordEnabled("SNOW_ROAD_NETWORK"), Is.True);
                Assert.That(road.GetVector("_RoadFieldMap"), Is.EqualTo(map));
                Assert.That(road.GetTexture("_RoadField"), Is.SameAs(field));
                Assert.That(road.GetTexture("_AuthoredRoads"), Is.SameAs(authored));
                Assert.That(road.GetTexture("_OldTracks"), Is.SameAs(oldTracks));
                Assert.That(road.GetTexture("_RingTracks"), Is.SameAs(ringTracks));
                Assert.That(field.GetPixel(x, y), Is.EqualTo(fieldPixel));
                Assert.That(authored.GetPixel(x, y), Is.EqualTo(authoredPixel));
                Assert.That(tile.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test] public void RoadsideBankKeepsMatchingNormalsAcrossTilesAtDifferentSnowHeights()
        {
            var go=new GameObject("Roadside bank seam test");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                snow.courtyardRoadSnow=UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Courtyard Road Snow.mat");
                snow.Initialize();
                var north=go.transform.Find("Snow -1,-10").GetComponent<MeshFilter>();
                var south=go.transform.Find("Snow -1,-11").GetComponent<MeshFilter>();
                int northIndex=Array.FindIndex(north.sharedMesh.vertices,v=>v.x==2.5f && v.z==0);
                int southIndex=Array.FindIndex(south.sharedMesh.vertices,v=>v.x==2.5f && v.z==5);
                Assert.That(northIndex,Is.GreaterThanOrEqualTo(0));
                Assert.That(southIndex,Is.GreaterThanOrEqualTo(0));
                foreach(float height in new[]{.20f,.55f})
                {
                    snow.SetSnowHeight(height);
                    Assert.That(north.sharedMesh.vertices[northIndex].y,Is.EqualTo(south.sharedMesh.vertices[southIndex].y).Within(.00001f));
                    Assert.That(Vector3.Distance(north.sharedMesh.normals[northIndex],south.sharedMesh.normals[southIndex]),Is.LessThan(.00001f));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void CurvedWheelPathAndFourIndependentWheelsLeaveGeometry()
        {
            var go=new GameObject("Snow turn test"); var snow=go.AddComponent<DeformableSnow>();
            try
            {
                for(int wheel=0;wheel<4;wheel++)
                {
                    float radius=8+wheel*0.7f;
                    for(int n=0;n<20;n++)
                    {
                        float a=n*0.04f,b=(n+1)*0.04f;
                        var p=new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius);
                        var q=new Vector3(Mathf.Cos(b)*radius,0,Mathf.Sin(b)*radius);
                        snow.Stamp(p,q,p.normalized,q.normalized);
                    }
                    for(float a=0.05f;a<0.79f;a+=0.02f) Assert.That(snow.SampleDepth(new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius)),Is.GreaterThan(0.008f));
                }
                snow.Flush(); Assert.That(snow.DetailedTileCount,Is.GreaterThan(2));
                Assert.That(DeformableSnow.Covers(new Vector3(0,10,0)),Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test] public void RaisedGroundKeepsFiveCentimetresOfSnowAndRutsAboveItsSurface()
        {
            var go=new GameObject("Raised floor test"); var snow=go.AddComponent<DeformableSnow>();
            snow.SetSnowHeight(.05f); // This case explicitly exercises a five-centimetre layer.
            snow.surfacePatches=new[]{new DeformableSnow.SurfacePatch { bounds=new Rect(1,1,8,8),height=0.14f }};
            try
            {
                snow.Initialize();
                Assert.That(DeformableSnow.Thickness,Is.EqualTo(0.05f));
                Assert.That(snow.VisualBaseHeight(3,3),Is.EqualTo(0.14f));
                snow.Stamp(new Vector3(3,0,2),new Vector3(3,0,8),Vector3.right,Vector3.right); snow.Flush();
                bool rut=false;
                foreach(var filter in go.GetComponentsInChildren<MeshFilter>()) foreach(var vertex in filter.sharedMesh.vertices)
                {
                    var v=filter.transform.TransformPoint(vertex);
                    if(v.x<2 || v.x>8 || v.z<2 || v.z>8) continue;
                    Assert.That(v.y,Is.InRange(0.1439f,0.1901f));
                    if(v.y<0.16f) rut=true;
                }
                Assert.That(rut,Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void ExistingVehicleResetAlsoBreaksSnowConnection()
        {
            var go=new GameObject("Reset test");
            try
            {
                var car=go.AddComponent<VehicleController>();
                var tracks=go.AddComponent<SnowWheelTracks>(); go.AddComponent<TireMarks>();
                var connected=(bool[])typeof(SnowWheelTracks).GetField("connected",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(tracks);
                for(int i=0;i<4;i++) connected[i]=true;
                car.CaptureSpawnPose(); car.ResetVehicle();
                Assert.That(connected,Is.All.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void FootprintChangesGeometryAndPreservesDeeperWheelGroove()
        {
            var go=new GameObject("Foot geometry test"); var snow=go.AddComponent<DeformableSnow>();
            try
            {
                snow.StampFootprint(Vector3.zero,Vector3.forward); snow.Flush();
                Assert.That(snow.SampleDepth(Vector3.zero),Is.EqualTo(0.02f).Within(0.00001f));
                Assert.That(snow.SampleDepth(Vector3.forward*DeformableSnow.Spacing),Is.GreaterThan(snow.SampleDepth(Vector3.right*DeformableSnow.Spacing)));
                Assert.That(snow.SampleDepth(Vector3.forward*0.3f),Is.Zero);
                bool lowered=false;
                foreach(var filter in go.GetComponentsInChildren<MeshFilter>()) foreach(var v in filter.sharedMesh.vertices) if(v.y < -0.015f) lowered=true;
                Assert.That(lowered,Is.True);
                snow.Stamp(Vector3.back,Vector3.forward,Vector3.right,Vector3.right);
                float groove=snow.SampleDepth(Vector3.zero);
                for(int i=0;i<20;i++) snow.StampFootprint(Vector3.zero,Vector3.right);
                Assert.That(snow.SampleDepth(Vector3.zero),Is.EqualTo(groove));
                snow.StampFootprint(new Vector3(4,10,4),Vector3.forward);
                Assert.That(snow.SampleDepth(new Vector3(4,0,4)),Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [TestCase(2)] [TestCase(20)] public void FootstepsAlternateAndKeepSpacingAcrossFrameRates(int frames)
        {
            var root=new GameObject("Foot cadence test"); var snow=root.AddComponent<DeformableSnow>();
            var player=new GameObject("Test walker"); var feet=player.AddComponent<SnowFootprints>();
            player.GetComponent<CharacterController>().enabled=false;
            var ground=GameObject.CreatePrimitive(PrimitiveType.Cube); ground.transform.position=new Vector3(0,-0.5f,0); ground.transform.localScale=new Vector3(40,1,40);
            Physics.SyncTransforms();
            try
            {
                feet.RecordPose(snow,Vector3.zero,Quaternion.identity,true);
                for(int i=1;i<=frames;i++) feet.RecordPose(snow,Vector3.forward*(2.2f*i/frames),Quaternion.identity,true);
                Assert.That(feet.FootprintCount,Is.EqualTo(4));
                for(int i=0;i<4;i++)
                    Assert.That(snow.SampleDepth(new Vector3(i%2==0?-0.13f:0.13f,0,0.275f+i*0.55f)),Is.GreaterThan(0.01f));
                Assert.That(snow.SampleDepth(new Vector3(0,0,0.55f)),Is.Zero,"Steps must not become a continuous ribbon.");
                for(int i=0;i<10;i++) feet.RecordPose(snow,Vector3.forward*2.2f,Quaternion.Euler(0,i*10,0),true);
                Assert.That(feet.FootprintCount,Is.EqualTo(4),"Turning in place must not stamp.");
                feet.RecordPose(snow,Vector3.forward*10,Quaternion.identity,true);
                Assert.That(feet.FootprintCount,Is.EqualTo(4),"Teleport must not connect steps.");
                feet.RecordPose(snow,Vector3.forward*11,Quaternion.identity,false);
                feet.RecordPose(snow,Vector3.forward*12,Quaternion.identity,true);
                Assert.That(feet.FootprintCount,Is.EqualTo(4),"Airborne movement must reset the stride.");
                feet.RecordPose(snow,Vector3.forward*11.45f,Quaternion.identity,true);
                Assert.That(feet.FootprintCount,Is.EqualTo(5),"Reverse walking should leave a new step.");
                feet.ResetStride(); feet.RecordPose(snow,Vector3.zero,Quaternion.identity,true);
                Assert.That(feet.FootprintCount,Is.EqualTo(5));
            }
            finally { UnityEngine.Object.DestroyImmediate(player); UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(ground); }
        }
        [Test] public void BootImprintsHaveAMirroredWaistAndASeparateHeel()
        {
            var go=new GameObject("Boot shape test");
            try
            {
                var snow=go.AddComponent<DeformableSnow>();
                snow.StampBoot(Vector3.zero,Vector3.forward,true);
                snow.StampBoot(Vector3.right,Vector3.forward,false);
                Assert.That(snow.SampleDepth(Vector3.forward*.075f),Is.GreaterThan(.012f));
                Assert.That(snow.SampleDepth(Vector3.back*.045f),Is.LessThan(.009f));
                Assert.That(snow.SampleDepth(Vector3.back*.10f),Is.GreaterThan(.015f));
                var edge=new Vector3(.038f,0,.065f);
                Assert.That(snow.SampleDepth(edge),Is.EqualTo(snow.SampleDepth(Vector3.right+new Vector3(-edge.x,0,edge.z))).Within(.001f));
                Assert.That(snow.SampleDepth(edge),Is.GreaterThan(snow.SampleDepth(Vector3.right+edge)+.004f));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void FootprintHasItsOwnGeometricStamp()
        {
            Assert.That(typeof(DeformableSnow).GetMethod("StampFootprint"),Is.Not.Null);
        }
        [Test] public void HeightSliderPreservesTracksAndKeepsRaisedGroundAboveItsBase()
        {
            var go=new GameObject("Adjustable snow test"); var snow=go.AddComponent<DeformableSnow>();
            snow.SetSnowHeight(.05f); // This case explicitly exercises a five-centimetre layer.
            snow.surfacePatches=new[]{new DeformableSnow.SurfacePatch { bounds=new Rect(1,-4,4,8),height=0.14f }};
            try
            {
                snow.Stamp(new Vector3(2,0,-3),new Vector3(2,0,3),Vector3.right,Vector3.right);
                snow.StampFootprint(new Vector3(3,0,0),Vector3.forward); snow.Flush();
                int tiles=snow.DetailedTileCount, count=snow.DeformedVertexCount;
                foreach(float height in new[]{0.01f,0.15f,1.5f,0.05f})
                {
                    snow.SetSnowHeight(height);
                    Assert.That(snow.SampleDepth(new Vector3(2,0,0)),Is.EqualTo(height-DeformableSnow.Residual).Within(0.00001f));
                    Assert.That(snow.SampleDepth(new Vector3(3,0,0)),Is.EqualTo(0.02f*Mathf.Min(1f,(height-DeformableSnow.Residual)/0.046f)).Within(0.00001f));
                    foreach(var filter in go.GetComponentsInChildren<MeshFilter>()) foreach(var v in filter.sharedMesh.vertices)
                    {
                        var p=filter.transform.TransformPoint(v);
                        if(p.x<1.5f || p.x>3.5f || p.z < -2 || p.z>2) continue;
                        Assert.That(p.y,Is.InRange(0.1439f,0.1401f+height));
                    }
                    Assert.That(snow.DetailedTileCount,Is.EqualTo(tiles));
                    Assert.That(snow.DeformedVertexCount,Is.EqualTo(count));
                    snow.Stamp(new Vector3(2,0,-3),new Vector3(2,0,3),Vector3.right,Vector3.right);
                    Assert.That(snow.DeformedVertexCount,Is.EqualTo(count),"Repeat passes at a new height must not erase/re-stamp the map.");
                }
                snow.SetSnowHeight(-1); Assert.That(snow.SnowHeight,Is.EqualTo(0.01f));
                snow.SetSnowHeight(99); Assert.That(snow.SnowHeight,Is.EqualTo(1.5f));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void SnowfallSliderControlsEmissionAndZeroClearsOnlyFallingSnow()
        {
            var go=new GameObject("Snowfall slider test"); var world=go.AddComponent<WorldAtmosphere>();
            world.snow=go.AddComponent<ParticleSystem>();
            try
            {
                Assert.That(world.SnowfallRate, Is.EqualTo(1000f));
                world.SetSnowfallRate(300); Assert.That(world.snow.emission.rateOverTime.constant,Is.EqualTo(300));
                world.snow.Emit(10); Assert.That(world.snow.particleCount,Is.GreaterThan(0));
                world.SetSnowfallRate(0); Assert.That(world.snow.particleCount,Is.Zero); Assert.That(world.snow.isStopped,Is.True);
                world.SetSnowfallRate(99999); Assert.That(world.SnowfallRate,Is.EqualTo(WorldAtmosphere.MaxSnowfallRate));
                Assert.That(world.snow.isPlaying,Is.True);
                world.SetSnowEnabled(false); world.SetSnowfallRate(520);
                Assert.That(world.snow.isStopped,Is.True,"Adjusting intensity must not override the off checkbox.");
                world.SetSnowEnabled(true); Assert.That(world.snow.isPlaying,Is.True);
                Assert.That(world.snow.emission.rateOverTime.constant,Is.EqualTo(520));
                world.SetSnowfallRate(-10); Assert.That(world.SnowfallRate,Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        [Test] public void LiveSnowControlsExposeHeightAndSnowfall()
        {
            Assert.That(typeof(DeformableSnow).GetMethod("SetSnowHeight"),Is.Not.Null);
            Assert.That(typeof(WorldAtmosphere).GetMethod("SetSnowfallRate"),Is.Not.Null);
        }
        [Test] public void SnowSurfaceImplementationExists()
        {
            Assert.That(typeof(VehicleController).Assembly.GetType("Driving.DeformableSnow"), Is.Not.Null,
                "The prototype must deform a real snow mesh.");
        }
    }
    [UnityEditor.InitializeOnLoad]
    public static class SnowTestRunner
    {
        static SnowTestRunner() { UnityEditor.EditorApplication.update += Poll; }
        static void Poll()
        {
            const string request="Artifacts/DeformableSnow/test.request";
            if (!System.IO.File.Exists(request) || UnityEditor.EditorApplication.isCompiling || UnityEditor.EditorApplication.isPlaying) return;
            System.IO.File.Delete(request);
            var api=ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
            api.RegisterCallbacks(new Results());
            api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter {
                testMode=UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode, testNames=new[]{"Driving.Tests.DeformableSnowTests"} }));
        }
        sealed class Results : UnityEditor.TestTools.TestRunner.Api.ICallbacks
        {
            public void RunStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor t) {}
            public void TestStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor t) {}
            public void TestFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r) {}
            public void RunFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r)
            {
                UnityEditor.TestTools.TestRunner.Api.TestRunnerApi.SaveResultToFile(r,"Artifacts/DeformableSnow/tests.xml");
            }
        }
    }
}
