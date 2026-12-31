using System.Linq;
using System.Collections.Generic;
using Driving.Streets;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class PedestrianPopulationTests
    {
        [Test]
        public void NearbyPavementSpansNegativeBlocksAndCountsSharedSeamsOnce()
        {
            var map = new PedestrianMap();
            var points = new List<Vector2Int>();
            for (int x = -512; x <= 512; x += 2)
                for (int y = -192; y <= 192; y += 16) points.Add(new Vector2Int(x, y));
            map.Add(points);
            map.Add(points);
            var starts = new List<Vector2>();
            foreach (var centre in new[] { Vector2.zero, new Vector2(-32.1f, 16.25f), new Vector2(192, -32) })
            {
                map.Nearby(centre, starts);
                var expected = new HashSet<Vector2>(points.Select(PedestrianMap.Point)
                    .Where(p => (p - centre).sqrMagnitude >= 100 && (p - centre).sqrMagnitude <= 8100));
                Assert.AreEqual(expected.Count, starts.Count);
                Assert.IsTrue(expected.SetEquals(starts));
            }
        }

        [Test]
        public void RouteSearchReusesLocalWindowOnEitherSideOfTheOrigin()
        {
            var map = new PedestrianMap();
            var cells = new List<Vector2Int>();
            foreach (int centre in new[] { -640, 640 })
                for (int i = -90; i <= 90; i++) cells.Add(new Vector2Int(centre + i, centre));
            map.Add(cells);
            var route = new List<Vector2>();
            var random = Random.state;
            try
            {
                foreach (int centre in new[] { -640, 640, -640 })
                {
                    var p = PedestrianMap.Point(new Vector2Int(centre, centre));
                    Assert.IsTrue(map.Route(p, route, Vector2.right));
                    Assert.That(route[0].x - p.x, Is.InRange(6f, 40f));
                    Assert.AreEqual(p.x + PedestrianMap.Step, route[^1].x);
                    Assert.IsTrue(route.TrueForAll(map.Contains));
                }
            }
            finally { Random.state = random; }
        }

        [Test]
        public void ApproachingAnotherControllerRestoresDistantWalkerBeforeContact()
        {
            WithPavement((population, root) =>
            {
                var walker = Person(population, root, 0, 0);
                var other = Person(population, root, 0, 1);
                walker.SetDetail(false);
                other.SetDetail(false);
                Physics.SyncTransforms();
                var shapes = new Collider[16];
                var bounds = walker.actor.controller.bounds;
                Assert.IsFalse(PedestrianImpact.TryFind(bounds, ref shapes, 2f, walker.actor, out var close));
                Assert.IsTrue(close.NearBody);
                other.actor.controller.enabled = false;
                Physics.SyncTransforms();
                Assert.IsFalse(PedestrianImpact.TryFind(bounds, ref shapes, 2f, walker.actor, out var alone));
                Assert.IsFalse(alone.NearBody);
            });
        }

        [Test]
        public void OffscreenWalkerCombinesShortStepsAndResumesAtFullRate()
        {
            WithPavement((population, root) =>
            {
                var walker = Person(population, root, 0, 0);
                Physics.SyncTransforms();
                walker.Tick(.02f);
                float start = walker.Position.x;
                walker.SetDetail(false);
                int moves = 0;
                for (int i = 0; i < 60; i++)
                {
                    float before = walker.Position.x;
                    walker.Tick(.02f);
                    if (walker.Position.x > before + .001f) moves++;
                    Assert.Less(walker.Position.x - before, .08f);
                }
                Assert.That(moves, Is.InRange(19, 23));
                Assert.That(walker.Position.x - start, Is.EqualTo(1.5f).Within(.055f));
                for (int i = 0; i < 5; i++)
                {
                    float before = walker.Position.x;
                    walker.Tick(.02f, nearBody: true);
                    Assert.Greater(walker.Position.x, before + .02f);
                }
                walker.Tick(.02f);
                walker.SetDetail(true);
                float restored = walker.Position.x;
                walker.Tick(.02f);
                Assert.Greater(walker.Position.x, restored + .02f);
                Assert.That(walker.Position.x - start, Is.EqualTo(67 * .025f).Within(.01f));
            });
        }

        [Test]
        public void DistantWalkerKeepsItsControllerAndRestoresOriginalAnimationSettings()
        {
            WithPavement((population, root) =>
            {
                var obj = Object.Instantiate(Resources.Load<GameObject>("YoungWoman"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                var walker = new PedestrianPopulation.Walker(population, false);
                population.Register(walker, actor, obj.GetComponent<BoxingOpponent>());
                var skins = obj.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var previous = skins.Select(s => s.updateWhenOffscreen).ToArray();
                var mode = actor.animator.cullingMode;
                bool enabled = actor.controller.enabled;
                walker.SetDetail(false);
                Assert.AreEqual(AnimatorCullingMode.CullCompletely, actor.animator.cullingMode);
                Assert.IsTrue(skins.All(s => !s.updateWhenOffscreen));
                Assert.AreEqual(enabled, actor.controller.enabled);
                walker.SetDetail(true);
                Assert.AreEqual(mode, actor.animator.cullingMode);
                CollectionAssert.AreEqual(previous, skins.Select(s => s.updateWhenOffscreen).ToArray());
            });
        }

        [Test]
        public void YoungWomanFleesLiveGunfireAndUsesOneSpatialVoice()
        {
            WithPavement((population, root) =>
            {
                var obj = Object.Instantiate(Resources.Load<GameObject>("YoungWoman"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                var start = Vector3.up * 150.02f;
                actor.SetWalking(true, start);
                Physics.SyncTransforms();
                var shooter = new GameObject("Shooter").transform;
                shooter.SetParent(root);
                var ray = new Ray(start + new Vector3(-4, 1, .55f), Vector3.right);
                var trace = new BulletTrace();
                try
                {
                    trace.Sweep(ray, 8, shooter);
                    Assert.IsFalse(actor.Fleeing, "Aiming alone");
                    trace.NotifyNearMisses(ray, 2, null);
                    Assert.IsFalse(actor.Fleeing, "Round stopped before reaching her");
                    trace.NotifyNearMisses(ray, 8, null);
                    Assert.IsTrue(actor.Fleeing);
                    for (int i = 0; i < 40; i++) actor.FixedUpdate();
                    Assert.IsTrue(actor.IsRunning);
                    Assert.Greater(actor.transform.position.x, 1f);
                    actor.TakeShot(null, 2, actor.transform.position, Vector3.right);
                    var voice = obj.GetComponentsInChildren<AudioSource>()
                        .Single(a => a.clip && a.clip.name == "YoungWomanCallMilitia");
                    Assert.AreEqual(1f, voice.spatialBlend);
                    Assert.AreEqual("Combat", voice.outputAudioMixerGroup.name);
                    Assert.IsTrue(voice.GetComponent<CourtyardReflections>());
                    Assert.IsTrue(voice.GetComponent<AudioLowPassFilter>());
                    Assert.AreEqual(AudioRolloffMode.Linear, voice.rolloffMode);
                    Assert.Greater(voice.maxDistance, voice.minDistance);
                    Assert.AreEqual(actor.transform.position + Vector3.up * 1.55f, voice.transform.position);
                    var before = voice.transform.position;
                    actor.FixedUpdate();
                    Assert.Greater(voice.transform.position.x, before.x);
                    Assert.AreEqual(actor.transform.position + Vector3.up * 1.55f, voice.transform.position);
                    Assert.That(voice.clip.length, Is.InRange(4f, 4.3f));
                    actor.SetWalking(true, start);
                    Assert.IsFalse(actor.Fleeing);
                    actor.TakeShot(null, 2, start, Vector3.right);
                    Assert.IsTrue(actor.Fleeing);
                    var man = Object.Instantiate(Resources.Load<GameObject>("ElderlyMan"), root)
                        .GetComponent<WalkingPlayer>();
                    man.SetWalking(true, start + Vector3.forward * 3);
                    man.TakeShot(null, 2, start, Vector3.right);
                    Assert.IsFalse(man.Fleeing);
                }
                finally { trace.Dispose(); }
            });
        }

        [Test]
        public void FleeingContinuesPastSixSecondsAndTurnsAlongAWall()
        {
            WithPavement((population, root) =>
            {
                var ground = root.GetChild(0);
                ground.localScale = new Vector3(120, 1, 120);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetParent(root);
                wall.transform.position = new Vector3(8, 151, 0);
                wall.transform.localScale = new Vector3(1, 2, 100);
                var obj = Object.Instantiate(Resources.Load<GameObject>("YoungWoman"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                var start = Vector3.up * 150.02f;
                actor.SetWalking(true, start);
                Physics.SyncTransforms();
                actor.ReactToGunfire(Vector3.right);
                int ticks = Mathf.CeilToInt(9f / Time.fixedDeltaTime);
                for (int i = 0; i < ticks; i++)
                {
                    actor.FixedUpdate();
                    Assert.IsTrue(actor.IsRunning && actor.Fleeing, $"Stopped at tick {i}");
                }
                Assert.Less(actor.transform.position.x, 7.5f);
                Assert.Greater(Mathf.Abs(actor.transform.position.z), 12f);
                actor.ReactToGunfire(Vector3.left);
                float x = actor.transform.position.x;
                for (int i = 0; i < 30; i++) actor.FixedUpdate();
                Assert.Less(actor.transform.position.x, x);
                Assert.AreEqual(1, obj.GetComponentsInChildren<CourtyardReflections>().Length);
                actor.SetWalking(true, start);
                Assert.IsFalse(actor.Fleeing);
            });
        }

        [Test]
        public void CryLosesPresenceAboveTheCourtyardAndClearsUpNearby()
        {
            var actor = new GameObject("Runner");
            try
            {
                var cry = new GunfireCry(actor.transform, null);
                var voice = actor.GetComponentInChildren<AudioSource>();
                var filter = voice.GetComponent<AudioLowPassFilter>();
                var echo = voice.GetComponent<CourtyardReflections>();
                Assert.IsNull(voice.GetComponent<AudioReverbFilter>());
                var highPass = voice.GetComponent<AudioHighPassFilter>();
                var mouth = voice.transform.position;
                cry.SetPerspective(mouth + Vector3.forward * 26f);
                float streetCutoff = filter.cutoffFrequency;
                float streetVolume = voice.volume;

                // Same 26 m path, now from a ninth-floor window.
                cry.SetPerspective(mouth + new Vector3(0, 24, 10));
                float windowCutoff = filter.cutoffFrequency;
                Assert.That(windowCutoff, Is.InRange(950f, 1300f));
                Assert.Less(windowCutoff, streetCutoff);
                Assert.Less(voice.volume, streetVolume);
                Assert.That(voice.volume, Is.InRange(.1f, .16f));
                Assert.Greater(highPass.cutoffFrequency, 300f);
                Assert.Greater(echo.mix, .9f);

                var nearby = mouth + Vector3.right * 2f;
                cry.SetPerspective(nearby, .5f);
                Assert.That(filter.cutoffFrequency, Is.InRange(windowCutoff + 1f, 15000f));
                cry.SetPerspective(nearby);
                Assert.Greater(filter.cutoffFrequency, 20000f);
                Assert.AreEqual(1f, voice.volume);
                Assert.Less(highPass.cutoffFrequency, 25f);
                Assert.AreEqual(0f, echo.mix);
            }
            finally { Object.DestroyImmediate(actor); }
        }

        [TestCase(44100, 1)]
        [TestCase(48000, 2)]
        public void WindowReflectionsHaveNoFeedbackOrCarryOver(int sampleRate, int channels)
        {
            var obj = new GameObject("Voice");
            try
            {
                CourtyardReflections.Bypassed = false;
                var echo = obj.AddComponent<CourtyardReflections>();
                echo.Prepare(sampleRate);
                echo.mix = 1f;
                var impulse = new float[channels];
                System.Array.Fill(impulse, 1f);
                echo.OnAudioFilterRead(impulse, channels);
                Assert.AreEqual(1f, impulse[0]);
                var samples = new float[sampleRate / 4 * channels];
                echo.OnAudioFilterRead(samples, channels);
                Assert.AreEqual(6 * channels, samples.Count(x => x != 0f));
                Assert.IsTrue(samples.Skip(sampleRate * 110 / 1000 * channels).All(x => x == 0f));

                echo.OnAudioFilterRead(impulse, channels);
                echo.ResetHistory();
                System.Array.Clear(samples, 0, samples.Length);
                echo.OnAudioFilterRead(samples, channels);
                Assert.IsTrue(samples.All(x => x == 0f));
            }
            finally
            {
                Object.DestroyImmediate(obj);
                CourtyardReflections.Bypassed = CourtyardReflections.DefaultBypass;
            }
        }

        [Test]
        public void ElderlyManUsesSharedWalkAndFollowsPavement()
        {
            WithPavement((population, root) =>
            {
                var obj = Object.Instantiate(Resources.Load<GameObject>("ElderlyMan"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                Assert.IsTrue(actor.animator.isHuman && actor.animator.avatar.isValid);
                Assert.IsNotNull(actor.animator.runtimeAnimatorController);
                Assert.IsNotNull(obj.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial.mainTexture);
                Assert.IsFalse(UnityEditor.AssetDatabase.LoadAllAssetsAtPath(
                    "Assets/Driving/Models/ElderlyMan/ElderlyMan.fbx").OfType<AnimationClip>().Any());
                var walker = new PedestrianPopulation.Walker(population, false);
                walker.SetElderlyPace(actor, canSit: false);
                Assert.IsFalse(walker.TryVisitBench());
                population.Register(walker, actor, obj.AddComponent<BoxingOpponent>());
                actor.stationaryPedestrian = false;
                actor.SetWalking(true, new Vector3(0, 150.02f, 0));
                walker.path.Add(new Vector2(8, 0));
                for (int i = 0; i < 100; i++) walker.Tick(.02f);
                Assert.That(walker.Position.x, Is.InRange(.7f, 1.5f));
            });
        }

        [Test]
        public void YoungWomanWalksOnPavementWithLeatherBootsAndGoldEarrings()
        {
            WithPavement((population, root) =>
            {
                var obj = Object.Instantiate(Resources.Load<GameObject>("YoungWoman"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                Assert.IsTrue(actor.animator.isHuman && actor.animator.avatar.isValid);
                Assert.IsNotNull(actor.animator.runtimeAnimatorController);
                var skin = obj.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.AreEqual(3, skin.sharedMesh.subMeshCount);
                Assert.Greater(skin.sharedMesh.GetIndexCount(1), 0);
                Assert.Greater(skin.sharedMesh.GetIndexCount(2), 0);
                Assert.NotNull(skin.sharedMaterials[1].GetTexture("_BumpMap"));
                Assert.AreEqual(1f, skin.sharedMaterials[2].GetFloat("_Metallic"));
                Assert.IsNotNull(Resources.Load<Texture2D>("YoungWomanPreview"));
                var walker = new PedestrianPopulation.Walker(population, false);
                population.Register(walker, actor, obj.AddComponent<BoxingOpponent>());
                actor.stationaryPedestrian = false;
                actor.SetWalking(true, new Vector3(0, 150.02f, 0));
                walker.path.Add(new Vector2(8, 0));
                for (int i = 0; i < 150; i++) walker.Tick(.02f);
                Assert.Greater(walker.Position.x, 2f);
            });
        }

        [Test]
        public void StreetGrandmotherResumesTheOriginalRouteAndIgnoresOccupiedBenches()
        {
            WithPavement((population, root) =>
            {
                var obj = Object.Instantiate(Resources.Load<GameObject>("WalkingGrandmother"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                var walker = new PedestrianPopulation.Walker(population, false);
                population.Register(walker, actor, obj.AddComponent<BoxingOpponent>());
                actor.SetWalking(true, new Vector3(-3.2f, 150.02f, 1));
                var fixedSeat = Object.Instantiate(Resources.Load<GameObject>("Grandmother"),
                    new Vector3(-2, 150, 0), Quaternion.identity, root);
                Physics.SyncTransforms();
                Assert.IsNull(BenchVisit.Find(actor, null, new Collider[96]));
                fixedSeat.SetActive(false);

                var bench = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/Bench/Courtyard_Bench.prefab"), new Vector3(0, 150, 0),
                    Quaternion.identity, root).GetComponent<BenchMetalWear>();
                Physics.SyncTransforms();
                var board = bench.Boards.First(BenchMetalWear.IsSeatBoard);
                board.enabled = false;
                Assert.IsNull(BenchVisit.Find(actor, null, new Collider[96]));
                board.enabled = true;
                walker.SetElderlyPace(actor, canSit: true);
                walker.path.Add(new Vector2(8, 1));
                Assert.IsTrue(walker.TryVisitBench());
                Assert.AreSame(actor, bench.visitor);
                for (int i = 0; i < 1100; i++)
                {
                    walker.Tick(.05f);
                    if (walker.Visit == null && walker.Position.x > 4f)
                    {
                        Assert.IsNull(bench.visitor);
                        Assert.AreEqual(new Vector2(8,1), walker.path[0]);
                        return;
                    }
                }
                Assert.Fail($"Route did not resume at {walker.Position}");
            });
        }

        [Test]
        public void BenchVisitIsExclusiveAndEndsBackOnPavement()
        {
            WithPavement((population, root) =>
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/Bench/Courtyard_Bench.prefab");
                var bench = Object.Instantiate(prefab, new Vector3(0, 150, 0), Quaternion.identity, root)
                    .GetComponent<BenchMetalWear>();
                var obj = Object.Instantiate(Resources.Load<GameObject>("WalkingGrandmother"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                var walker = new PedestrianPopulation.Walker(population, false);
                walker.SetElderlyPace(actor, canSit: true);
                population.Register(walker, actor, obj.AddComponent<BoxingOpponent>());
                actor.SetWalking(true, new Vector3(-2, 150.02f, 1.4f));
                var other = Person(population, root, 2, 1.4f).actor;
                Physics.SyncTransforms();
                var nearby = new Collider[96];
                var visit = BenchVisit.Find(actor, null, nearby);
                Assert.IsNotNull(visit);
                Assert.That(bench.visitor, Is.SameAs(actor));
                Assert.IsNull(BenchVisit.Find(other, null, nearby));
                var skin = obj.GetComponentInChildren<SkinnedMeshRenderer>();
                actor.animator.Rebind();
                float resting = 0;
                for (int i = 0; i < 440 && visit.Tick(.1f); i++)
                {
                    actor.animator.Update(.1f);
                    visit.Animate();
                    if (skin.GetBlendShapeWeight(0) < 99) continue;
                    resting += .1f;
                    Assert.That(actor.transform.forward.z, Is.GreaterThan(.99f));
                    var hips = actor.animator.GetBoneTransform(HumanBodyBones.Hips);
                    Assert.That(hips.position.z, Is.InRange(.12f,.29f));
                    Assert.That(hips.position.y - bench.transform.position.y, Is.InRange(.53f,.7f));
                }
                Assert.That(resting, Is.InRange(9f,20f));
                Assert.That(skin.GetBlendShapeWeight(0), Is.Zero);
                Assert.IsNull(bench.visitor);
                Assert.That(Vector2.Distance(walker.Position, new Vector2(-2,1.4f)), Is.LessThan(.1f));
                Assert.IsNotNull(BenchVisit.Find(other, null, nearby));
            });
        }

        [Test]
        public void GrandmotherStopsAndResumesHerRoute()
        {
            WithPavement((population, root) =>
            {
                var obj = Object.Instantiate(Resources.Load<GameObject>("WalkingGrandmother"), root);
                var actor = obj.GetComponent<WalkingPlayer>();
                Assert.That(actor.animator.isHuman);
                Assert.IsNotNull(actor.animator.GetBoneTransform(HumanBodyBones.Head).Find("Eyes"));
                Assert.IsNotNull(ColdBreath.Attach(actor));
                GrandmotherOutfit.Apply(obj, GrandmotherOutfit.Choose(0));
                var walker = new PedestrianPopulation.Walker(population, false);
                walker.SetElderlyPace(actor, canSit: true);
                Assert.That(actor.walkSpeed, Is.InRange(.52f, .72f));
                population.Register(walker, actor, obj.AddComponent<BoxingOpponent>());
                actor.SetWalking(true, new Vector3(-8, 150.02f, 0));
                walker.path.Add(new Vector2(8, 0));
                Physics.SyncTransforms();
                float stopped = 0;
                for (int i = 0; i < 1200; i++)
                {
                    float x = walker.Position.x;
                    walker.Tick(.02f);
                    if (Mathf.Abs(walker.Position.x - x) < .0001f) stopped += .02f;
                    else if (stopped > 0)
                    {
                        Assert.That(stopped, Is.InRange(1.98f, 4.55f));
                        Assert.That(x, Is.GreaterThan(-4f));
                        return;
                    }
                }
                Assert.Fail("Expected a rest and a return to the same route.");
            });
        }
        [Test]
        public void WalkersGetPastPostEvenWithAnotherPersonWaiting()
        {
            WithPavement((population, root) =>
            {
                var leader = Person(population,root,0,0);
                var follower = Person(population,root,-.85f,0);
                var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                post.transform.SetParent(root);
                post.transform.position = new Vector3(.65f,151,0);
                post.transform.localScale = new Vector3(.45f,2,.45f);
                Physics.SyncTransforms();
                for (int i=0; i<650; i++)
                {
                    leader.Tick(.02f);
                    follower.Tick(.02f);
                    if (leader.Position.x>3 && follower.Position.x>3) return;
                }
                Assert.Fail($"Blocked at {leader.Position} and {follower.Position}");
            });
        }

        [Test]
        public void DisplacedWalkerReturnsToPavementWithoutTeleporting()
        {
            WithPavement((population, root) =>
            {
                var walker = Person(population,root,0,3.2f);
                walker.path.Clear();
                for (int i=0; i<300; i++)
                {
                    var before = walker.Position;
                    walker.Tick(.02f);
                    Assert.Less(Vector2.Distance(before,walker.Position),.05f);
                    if (walker.Position.y < 2.2f && Mathf.Abs(walker.Position.x)>1) return;
                }
                Assert.Fail($"Off pavement at {walker.Position}");
            });
        }

        static PedestrianPopulation.Walker Person(PedestrianPopulation population, Transform root, float x, float z)
        {
            var obj = new GameObject("Test walker");
            obj.transform.SetParent(root);
            var controller = obj.AddComponent<CharacterController>();
            controller.radius = .29f;
            controller.height = 1.8f;
            controller.center = Vector3.up*.9f;
            var actor = obj.AddComponent<WalkingPlayer>();
            actor.walkSpeed = 1.25f;
            actor.SetWalking(true,new Vector3(x,150.02f,z));
            var walker = new PedestrianPopulation.Walker(population,false);
            population.Register(walker,actor,obj.AddComponent<BoxingOpponent>());
            for (int i=16; i>0; i--) walker.path.Add(new Vector2(i*.5f,0));
            return walker;
        }

        static void WithPavement(System.Action<PedestrianPopulation,Transform> test)
        {
            var random = Random.state;
            var root = new GameObject("Pedestrian test");
            try
            {
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.SetParent(root.transform);
                ground.transform.position = Vector3.up*149.5f;
                ground.transform.localScale = new Vector3(40,1,20);
                Physics.SyncTransforms();
                var cells = new List<Vector2Int>();
                for (int x=-20; x<=20; x++)
                for (int z=-4; z<=4; z++) cells.Add(new(x,z));
                var map = new PedestrianMap();
                map.Add(cells);
                test(new PedestrianPopulation(map),root.transform);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Random.state = random;
            }
        }

        static PedestrianMap Bake(params Street[] streets)
        {
            var plan = new StreetPlan { cover = Cover.Dry };
            plan.items.AddRange(streets);
            var surface = new StreetSurface(plan);
            var mesh = new StreetMesh();
            var cells = new List<Vector2Int>();
            for (int x = -10; x < 10; x += 10)
            for (int z = -10; z < 10; z += 10)
            {
                mesh.Build(surface, new Vector2(x, z), true);
                mesh.CollectWalks(cells);
            }
            var map = new PedestrianMap();
            map.Add(cells);
            return map;
        }

        [Test]
        public void PavementsAcrossAsphaltAreDisconnectedEvenWithPathOverRoad()
        {
            var map = Bake(new Street(Feature.Road, new(-20, 0), new(20, 0)),
                new Street(Feature.Path, new(0, -9), new(0, 9)));
            Assert.IsFalse(map.Contains(Vector2.zero));
            Assert.IsTrue(map.Contains(new(0, -4.5f)));
            var route = new List<Vector2>();
            Assert.IsTrue(map.Route(new(0, 4.5f), route));
            Assert.IsTrue(route.TrueForAll(p => p.y > 3.5f && map.Contains(p)));
            Assert.IsFalse(map.Clear(new(0, 5), new(0, -5)));
        }

        [Test]
        public void PathTurnsAcrossTileBoundaryAndContinuesAfterArrival()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(0, 0)),
                new Street(Feature.Path, new(0, 0), new(0, 9)));
            var route = new List<Vector2>();
            Assert.IsTrue(map.Route(new(-4, 0), route));
            Assert.Greater(route[0].y, 3f);
            Assert.IsFalse(map.Clear(new(-4, 0), route[0]));
            Assert.IsTrue(map.Route(route[0], route));
        }

        [Test]
        public void OpposingWalkersPassEachOtherWithoutLeavingThePavement()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            Vector2 a = new(-2, 0), b = new(2, 0);
            for (int i = 0; i < 160; i++)
            {
                Vector2 da = Vector2.right, db = Vector2.left;
                if (b.x > a.x && (a-b).sqrMagnitude <= 4)
                {
                    da = PedestrianPopulation.Walker.Avoid(map, a, da, b-a);
                    db = PedestrianPopulation.Walker.Avoid(map, b, db, a-b);
                }
                a += da * .03f;
                b += db * .03f;
                Assert.IsTrue(map.Contains(a) && map.Contains(b));
                Assert.Greater(Vector2.Distance(a,b), .6f);
            }
            Assert.Greater(a.x, b.x);
        }

        [Test]
        public void OncomingGroupsUseSeparateLanesEvenWhenRoutesShareOneEdge()
        {
            var map = Bake(new Street(Feature.Road, new(-20, 0), new(20, 0)));
            var east = new List<Vector2>();
            var west = new List<Vector2>();
            for (int i = 8; i >= -8; i--)
            {
                east.Add(new(i * .5f, 4));
                west.Add(new(-i * .5f, 4));
            }
            map.KeepRight(new(-4.5f, 4), east);
            map.KeepRight(new(4.5f, 4), west);
            for (int i = 0; i < east.Count; i++)
            {
                Assert.IsTrue(map.Contains(east[i]) && map.Contains(west[i]));
                Assert.Greater(west[i].y - east[i].y, .75f);
            }
        }

        [Test]
        public void NextTripContinuesForwardUnlessThePathEnds()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            var path = new List<Vector2>();
            foreach (var direction in new[] { Vector2.right, Vector2.left })
            {
                Assert.IsTrue(map.Route(Vector2.zero, path, direction));
                Assert.Greater(Vector2.Dot(path[0], direction), 5f);
                Assert.IsTrue(map.Route(direction * 9, path, direction));
                Assert.Less(Vector2.Dot(path[0], direction), 4f);
            }
        }

        [Test]
        public void TouchingPedestriansStepSidewaysWithoutBackingUp()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            var side = PedestrianPopulation.Walker.Avoid(map, Vector2.zero, Vector2.right, new(.57f, 0));
            Assert.AreEqual(Vector2.down, side);
        }

        [Test]
        public void PassingUsesLeftLaneOnlyWithEnoughPavement()
        {
            var street = new Street(Feature.Path, new(-9, 0), new(9, 0)) { width = 2 };
            Assert.IsTrue(PedestrianPopulation.Walker.PassingLane(Bake(street), new(-3, -.4f),
                new(-1, -.4f), Vector2.right, out var lane));
            Assert.Greater(lane.y, .4f);
            street.width = .8f;
            Assert.IsFalse(PedestrianPopulation.Walker.PassingLane(Bake(street), new(-3, 0),
                new(-1, 0), Vector2.right, out _));
        }

        [Test]
        public void DetourRejoinsBeyondCarAndKeepsOriginalDestination()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            var path = new List<Vector2>();
            for (int i = 9; i > -5; i--) path.Add(new(i, 0));
            int index = PedestrianPopulation.Walker.RejoinPoint(path, new(-5, 0), Vector2.right, Vector2.zero, map);
            Assert.AreEqual(new Vector2(4, 0), path[index]);
            Assert.AreEqual(new Vector2(9, 0), path[0]);
            path.RemoveRange(0, 9);
            index = PedestrianPopulation.Walker.RejoinPoint(path, new(-5, 0), Vector2.right, Vector2.zero, map);
            Assert.AreEqual(0, index);
            Assert.Greater(path[index].x, 3f);
        }

        [Test]
        public void BumperIsDetectedEvenWhenAlreadyTouching()
        {
            var person = new GameObject("Walker");
            var car = new GameObject("Car");
            try
            {
                person.transform.position = new Vector3(30, 50, 0);
                var controller = person.AddComponent<CharacterController>();
                controller.radius = .29f;
                car.transform.position = person.transform.position + Vector3.forward * 2.32f;
                var vehicle = car.AddComponent<VehicleController>();
                vehicle.body = car.GetComponent<Rigidbody>() ?? car.AddComponent<Rigidbody>();
                car.AddComponent<BoxCollider>().size = new Vector3(1.7f, 1, 4);
                Physics.SyncTransforms();
                var hits = new RaycastHit[16];
                Assert.AreSame(vehicle, PedestrianPopulation.Walker.VehicleAhead(controller, Vector2.up, hits));
                Assert.IsNull(PedestrianPopulation.Walker.VehicleAhead(controller, Vector2.down, hits));
                vehicle.body.linearVelocity = Vector3.forward * 5;
                Assert.IsNull(PedestrianPopulation.Walker.VehicleAhead(controller, Vector2.up, hits));
            }
            finally
            {
                Object.DestroyImmediate(person);
                Object.DestroyImmediate(car);
            }
        }

        [Test]
        public void FootstepsAlongDistantPavementKeepSnowMeshBounded()
        {
            var root = new GameObject("Snow detour");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var plan = new StreetPlan { cover = Cover.Packed };
                plan.items.Add(new Street(Feature.Road, new(240, 300), new(390, 300)));
                ground.Build(plan);
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                var tile = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие 320 / 300");
                var before = tile.sharedMesh.vertexCount;
                for (int i = 0; i < 50; i++)
                {
                    var p = new Vector2(321.5f + i * .12f, 305.7f + Mathf.Sin(i * Mathf.PI / 50));
                    ground.Disturb(p - Vector2.one * .16f, p + Vector2.one * .16f, .057f);
                    ground.FlushRelief(snow);
                }
                Assert.That(tile.sharedMesh.vertexCount - before, Is.InRange(1, 20000));
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void EmptyMapAndIsolatedPatchHaveNoTrip()
        {
            var map = new PedestrianMap();
            var starts = new List<Vector2>();
            map.Nearby(Vector2.zero, starts);
            Assert.IsEmpty(starts);
            map.Add(new() { Vector2Int.zero, Vector2Int.right });
            Assert.IsFalse(map.Route(Vector2.zero, starts));
        }
    }
}
