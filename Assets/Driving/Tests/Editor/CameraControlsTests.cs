using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.SceneManagement;
namespace Driving.Tests
{
    public class CameraControlsTests
    {
        TopDownCamera follow; Camera view; Rigidbody car;
        [SetUp] public void Setup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            car=new GameObject("Car").AddComponent<Rigidbody>(); car.useGravity=false;
            view=new GameObject("Camera").AddComponent<Camera>(); view.orthographic=true;
            follow=view.gameObject.AddComponent<TopDownCamera>(); follow.target=car.transform; follow.targetBody=car;
            typeof(TopDownCamera).GetMethod("Start",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(follow,null);
        }
        [TearDown] public void Cleanup()=>EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        void Invoke(string name,object value)
        {
            var method=typeof(TopDownCamera).GetMethod(name);
            Assert.That(method,Is.Not.Null,"Missing camera control: "+name);
            method.Invoke(follow,new[]{value});
        }
        void Step(int count=200) { for(int i=0;i<count;i++) follow.FollowStep(.02f); }
        [Test]
        public void BusEntersAtFortyMetresAndLooksAheadEarlierWithoutChangingCarZoom()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var bus = Object.Instantiate(prefab).GetComponent<ArticulatedBus>();
            follow.SetHeightScale(.8f);
            car.linearVelocity = Vector3.forward * 5;
            Step();
            float Lead() => (view.transform.position + view.transform.forward *
                ((follow.target.position.y-view.transform.position.y)/view.transform.forward.y) - follow.target.position).z;
            float standard = Lead();
            follow.target = bus.transform;
            follow.targetBody = bus.tractor;
            Step();
            Assert.That(view.transform.position.y-bus.tractor.position.y,Is.EqualTo(40f).Within(.1f));
            bus.tractor.linearVelocity = Vector3.forward * 5;
            Step();
            Assert.That(Lead(),Is.GreaterThan(standard*2f).And.LessThanOrEqualTo(7f));
            follow.SetHeightScale(1.1f);
            follow.target = car.transform;
            follow.targetBody = car;
            Step();
            Assert.That(follow.HeightScale,Is.EqualTo(.8f).Within(.001f));
            Assert.That(Lead(),Is.EqualTo(standard).Within(.05f));
        }

        [Test]
        public void SustainedSlowFramesAlsoReduceWorkInASmallGameView()
        {
            var budget = new TopDownCamera.RenderBudget();
            Assert.That(budget.Scale(1211,715), Is.EqualTo(1));
            for (int i=0;i<18;i++) budget.Sample(1f/16);
            float first = budget.Scale(1211,715);
            Assert.That(first, Is.LessThan(1f));
            for (int i=0;i<18;i++) budget.Sample(1f/16);
            Assert.That(budget.Scale(1211,715), Is.LessThan(first).And.GreaterThanOrEqualTo(.75f));
            Assert.That(budget.Scale(960,540), Is.EqualTo(1));
            for (int i=0;i<420;i++) budget.Sample(1f/60);
            Assert.That(budget.Scale(1211,715), Is.EqualTo(1));
        }

        [Test]
        public void CourtyardBudgetIgnoresHitchesAndRecoversWithoutOscillating()
        {
            var budget = new TopDownCamera.RenderBudget();
            void Frames(int n, float dt) { for (int i = 0; i < n; i++) budget.Sample(dt); }
            Frames(1, .76f);
            Frames(56, 1f/64);
            Assert.That(budget.Level, Is.Zero);
            Assert.That(budget.Scale(3840, 2160), Is.EqualTo(.5f));
            Frames(8, .125f);
            Assert.That(budget.Level, Is.EqualTo(1));
            Frames(8, .125f);
            Assert.That(budget.Level, Is.EqualTo(2));
            Assert.That(budget.Scale(1920, 1080), Is.EqualTo(2f/3).Within(.001f));
            Assert.That(budget.Scale(960, 540), Is.EqualTo(1));
            Frames(2 * 64, 1f/64);
            Assert.That(budget.Level, Is.EqualTo(2));
            Frames(4 * 64, 1f/64);
            Assert.That(budget.Level, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OverheadMouseRotatesAndTiltsOnlyDuringWheelDrag(bool onFoot)
        {
            if (onFoot) follow.targetBody = null;
            Step();
            var start = view.transform.eulerAngles;
            var motion = new Vector2(10, 20);
            follow.ApplyMouseLook(motion, 0f);
            Step();
            Assert.That(Mathf.DeltaAngle(start.y, view.transform.eulerAngles.y), Is.EqualTo(0f).Within(.01f));
            Assert.That(view.transform.eulerAngles.x, Is.EqualTo(60f).Within(.01f));
            follow.ApplyMouseLook(motion, 0f, wheelDrag: true);
            Step();
            follow.ApplyMouseLook(-motion, 0f);
            Step();
            Assert.That(Mathf.DeltaAngle(start.y, view.transform.eulerAngles.y), Is.EqualTo(10 * follow.orbitSensitivity).Within(.01f));
            Assert.That(view.transform.eulerAngles.x, Is.EqualTo(55f).Within(.01f));
            var right = view.transform.right;
            follow.ApplyMouseLook(Vector2.down * 100, 0f, wheelDrag: true);
            Step();
            Assert.That(Vector3.Distance(view.transform.forward, Vector3.down), Is.LessThan(.0001f));
            Assert.That(Vector3.Distance(view.transform.right, right), Is.LessThan(.0001f));
            follow.RotateOrbit(Vector2.up * 5);
            Step();
            Assert.That(view.transform.eulerAngles.x, Is.EqualTo(75f).Within(.01f));
        }

        [Test] public void OverheadPitchLimitsClampImmediatelyAndReloadForNewCamera()
        {
            const string prefix = "Driving.Tests.Camera.";
            try
            {
                follow.ApplyPitchLimits(65, 80);
                Step(1);
                Assert.That(view.transform.eulerAngles.x, Is.EqualTo(65f).Within(.01f));
                follow.SavePitchLimits(prefix);
                var other = new GameObject("New camera").AddComponent<TopDownCamera>();
                other.target = car.transform;
                other.LoadPitchLimits(prefix);
                typeof(TopDownCamera).GetMethod("Start",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(other,null);
                Assert.That(other.transform.eulerAngles.x, Is.EqualTo(65f).Within(.01f));
                other.RotateOrbit(Vector2.down * 100);
                other.FollowStep(.02f);
                Assert.That(other.transform.eulerAngles.x, Is.EqualTo(80f).Within(.01f));
                other.ApplyPitchLimits(55, 70);
                other.FollowStep(.02f);
                Assert.That(other.transform.eulerAngles.x, Is.EqualTo(70f).Within(.01f));
            }
            finally
            {
                PlayerPrefs.DeleteKey(prefix + "MinPitch");
                PlayerPrefs.DeleteKey(prefix + "MaxPitch");
                PlayerPrefs.Save();
            }
        }

        [TestCase(true, 0f)]
        [TestCase(false, 0f)]
        [TestCase(false, 30f)]
        public void WheelZoomKeepsPerspectiveThroughoutEachFrame(bool onFoot, float speed)
        {
            if (onFoot) follow.targetBody = null;
            car.linearVelocity = Vector3.forward * speed;
            Step(400);
            float fov = view.fieldOfView;
            float start = view.transform.position.y;
            foreach (float scroll in new[] { 4f, -3f, 2f, -3f })
            {
                float before = view.transform.position.y;
                follow.ApplyMouseLook(Vector2.zero, scroll);
                for (int i = 0; i < 45; i++)
                {
                    Step(1);
                    Assert.That(view.fieldOfView, Is.EqualTo(fov).Within(.001f), $"Scroll {scroll}, frame {i}");
                    if (i == 0) Assert.That(Mathf.Abs(view.transform.position.y - before), Is.LessThan(before * .1f));
                }
                Assert.That((before - view.transform.position.y) * Mathf.Sign(scroll), Is.GreaterThan(.1f));
            }
            Assert.That(view.transform.position.y, Is.EqualTo(start).Within(.01f));
        }

        [Test]
        public void ScrollZoomUsesSeparateWalkingAndVehicleScalesAndRespectsLimits()
        {
            float carScale = follow.HeightScale;
            follow.targetBody = null;
            Step();
            float walkingScale = follow.HeightScale;
            float height = view.transform.position.y;
            follow.ApplyMouseLook(Vector2.zero, 1);
            Step();
            Assert.That(view.transform.position.y, Is.LessThan(height));
            follow.ApplyMouseLook(Vector2.zero, -1);
            Assert.That(follow.HeightScale, Is.EqualTo(walkingScale).Within(.001f));
            follow.ApplyMouseLook(Vector2.zero, 100);
            Assert.That(follow.HeightScale, Is.EqualTo(.2f));
            follow.targetBody = car;
            Assert.That(follow.HeightScale, Is.EqualTo(carScale));
            follow.ApplyMouseLook(Vector2.zero, -100);
            Assert.That(follow.HeightScale, Is.EqualTo(1.4f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DeveloperViewsIgnoreOverheadZoom(bool first)
        {
            if (first) follow.SetFirstPersonMode(true);
            else follow.SetThirdPersonMode(true);
            float scale = follow.HeightScale;
            follow.ApplyMouseLook(Vector2.right, 1);
            Assert.That(follow.HeightScale, Is.EqualTo(scale));
        }

        [Test]
        public void RegisteringStreetCarKeepsTheScheduledReflectionAndLightsTheCar()
        {
            var world = new GameObject("Weather").AddComponent<WorldAtmosphere>();
            world.vehicleEffects = new VehicleEffects[0];
            world.headlightLenses = new Renderer[0];
            world.headlights = new Light[0];
            world.hour = 0;
            world.ApplyLighting();
            var schedule = typeof(WorldAtmosphere).GetField("nextReflection", BindingFlags.Instance | BindingFlags.NonPublic);
            float next = Time.time + 2;
            schedule.SetValue(world, next);
            var vehicle = car.gameObject.AddComponent<VehicleController>();
            var lamp = new GameObject("Headlight beam").AddComponent<Light>();
            lamp.transform.SetParent(car.transform);
            lamp.intensity = 0;
            world.RegisterVehicle(vehicle);
            Assert.That((float)schedule.GetValue(world), Is.EqualTo(next));
            Assert.That(lamp.intensity, Is.GreaterThan(0));
        }

        [Test]
        public void DrivingLimitsReflectionCaptureWithoutChangingTheMainCamera()
        {
            var world = new GameObject("Weather").AddComponent<WorldAtmosphere>();
            var probe = new GameObject("Local reflections").AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
            probe.farClipPlane = 180f;
            probe.shadowDistance = 100f;
            world.reflections = probe;
            world.follow = follow;
            float viewRange = view.farClipPlane;
            float shadowDistance = QualitySettings.shadowDistance;
            var update = typeof(WorldAtmosphere).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            update.Invoke(world, null);
            Assert.That(probe.farClipPlane, Is.InRange(20f, 25f));
            Assert.That(probe.shadowDistance, Is.Zero);
            Assert.That(view.farClipPlane, Is.EqualTo(viewRange));
            Assert.That(QualitySettings.shadowDistance, Is.EqualTo(shadowDistance));

            follow.targetBody = null;
            update.Invoke(world, null);
            Assert.That(probe.farClipPlane, Is.EqualTo(180f));
            Assert.That(probe.shadowDistance, Is.EqualTo(100f));

            probe.farClipPlane = 12f;
            follow.targetBody = car;
            update.Invoke(world, null);
            Assert.That(probe.farClipPlane, Is.EqualTo(12f), "Keep shorter authored capture distances.");
            typeof(WorldAtmosphere).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(world, null);
            Assert.That(probe.shadowDistance, Is.EqualTo(100f));
        }

        [Test]
        public void FirstPersonIsOptInAndReturnsToThePreviousCamera()
        {
            Assert.That(follow.FirstPersonMode, Is.False);
            Assert.That(follow.OverheadView, Is.True);
            follow.SetTopDownPerspective(false);
            float near = view.nearClipPlane;
            follow.SetFirstPersonMode(true);
            Assert.That(view.orthographic, Is.False);
            Assert.That(follow.OverheadView, Is.False);
            Assert.That(view.nearClipPlane, Is.LessThan(.1f));
            follow.SetFirstPersonMode(false);
            Assert.That(view.orthographic, Is.True);
            Assert.That(view.nearClipPlane, Is.EqualTo(near));
            follow.SetThirdPersonMode(true);
            follow.SetFirstPersonMode(true);
            Assert.That(follow.ThirdPersonMode, Is.False);
            follow.SetFirstPersonMode(false);
            Assert.That(follow.ThirdPersonMode, Is.True);
            follow.SetOrbitMode(true);
            follow.SetFirstPersonMode(true);
            follow.SetFirstPersonMode(false);
            Assert.That(follow.OrbitMode, Is.True);
        }

        [Test]
        public void FirstPersonKeepsTheAnimatedBodyAndRestoresTheOriginalHeroMesh()
        {
            var walker = new GameObject("Walker").AddComponent<WalkingPlayer>();
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/TripoHero/Hero.fbx");
            walker.visual = Object.Instantiate(prefab, walker.transform).transform;
            walker.animator = walker.visual.GetComponent<Animator>();
            var skin = walker.visual.GetComponentInChildren<SkinnedMeshRenderer>();
            var original = skin.sharedMesh;
            int indexCount = original.triangles.Length;
            follow.target = walker.transform;
            follow.targetBody = null;
            follow.SetFirstPersonMode(true);
            var body = skin.sharedMesh;
            Assert.That(body, Is.Not.SameAs(original));
            Assert.That(body.triangles.Length, Is.InRange(3, indexCount - 3));
            Assert.That(skin.forceRenderingOff, Is.False);
            Step(3);
            Assert.That(skin.sharedMesh, Is.SameAs(body));
            follow.SetFirstPersonMode(false);
            Assert.That(skin.sharedMesh, Is.SameAs(original));
            Assert.That(original.triangles.Length, Is.EqualTo(indexCount));
        }

        [Test]
        public void FirstPersonTracksTheDriverAndRestoresTheHeadOutsideTheCar()
        {
            var walker = new GameObject("Hero").AddComponent<WalkingPlayer>();
            walker.visual = new GameObject("Body").transform;
            walker.visual.SetParent(walker.transform, false);
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(walker.visual, false);
            head.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var renderer = head.GetComponent<Renderer>();
            follow.target = walker.transform;
            follow.targetBody = null;
            follow.SetFirstPersonMode(true);
            Assert.That(renderer.forceRenderingOff, Is.True);
            Assert.That(view.transform.position.y, Is.InRange(1.55f, 1.8f));
            follow.RotateOrbit(new Vector2(20, 5));
            Step(1);
            Assert.That(Vector3.Angle(walker.transform.forward, Vector3.ProjectOnPlane(view.transform.forward, Vector3.up)), Is.LessThan(.1f));
            Assert.That(walker.transform.eulerAngles.y, Is.EqualTo(60f).Within(.1f));
            follow.target = car.transform;
            follow.targetBody = car;
            follow.Driver = view.gameObject.AddComponent<VehicleInput>();
            follow.Driver.walker = walker;
            follow.Boarding = true;
            Step(1);
            Assert.That(renderer.forceRenderingOff, Is.True);
            Assert.That(Vector3.Distance(view.transform.position, head.transform.position), Is.LessThan(.2f));
            walker.transform.SetParent(car.transform, false);
            walker.transform.localPosition = new Vector3(-.4f, -.5f, .2f);
            follow.Boarding = false;
            Step(1);
            Assert.That(renderer.forceRenderingOff, Is.True);
            var seat = car.transform.InverseTransformPoint(view.transform.position);
            Assert.That(seat.x, Is.EqualTo(-.4f).Within(.01f));
            Assert.That(seat.y, Is.InRange(1f, 1.35f));
            car.transform.SetPositionAndRotation(new Vector3(6, 2, 5), Quaternion.Euler(7, 123, -6));
            follow.RotateOrbit(new Vector2(23, 0));
            Step(1);
            Assert.That(Vector3.Distance(view.transform.position, car.transform.TransformPoint(seat)), Is.LessThan(.001f));
            follow.SetFreeMode(true);
            Assert.That(renderer.forceRenderingOff, Is.False);
            follow.SetFreeMode(false);
            Assert.That(renderer.forceRenderingOff, Is.True);
            walker.transform.SetParent(null);
            follow.target = walker.transform;
            follow.targetBody = null;
            Step(1);
            Assert.That(follow.EyeView, Is.True);
            // EditMode does not dispatch MonoBehaviour lifecycle callbacks for this camera.
            typeof(TopDownCamera).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(follow, null);
            Assert.That(renderer.forceRenderingOff, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IdleSwayStartsImmediatelyAndFadesWhenMoving(bool onFoot)
        {
            if(onFoot) { follow.targetBody=null;follow.SetThirdPersonMode(true); }
            var sway=typeof(TopDownCamera).GetMethod("ApplyIdleSway",BindingFlags.Instance|BindingFlags.NonPublic);
            float Tick()
            {
                follow.FollowStep(.02f);
                float pitch=view.transform.eulerAngles.x;
                sway.Invoke(follow,new object[]{.02f});
                return Mathf.Abs(Mathf.DeltaAngle(pitch,view.transform.eulerAngles.x));
            }
            Tick();
            var weight=typeof(TopDownCamera).GetField("swayWeight",BindingFlags.Instance|BindingFlags.NonPublic);
            Assert.That((float)weight.GetValue(follow),Is.Positive);
            float peak=0;
            for(int i=0;i<350;i++) peak=Mathf.Max(peak,Tick());
            Assert.That(peak,Is.InRange(.21f,.24f));
            var strength=typeof(TopDownCamera).GetField("idleSwayPercent",BindingFlags.Instance|BindingFlags.NonPublic);
            strength.SetValue(follow,0);
            Assert.That(Tick(),Is.LessThan(.001f));
            strength.SetValue(follow,100);
            peak=0;
            for(int i=0;i<300;i++) peak=Mathf.Max(peak,Tick());
            Assert.That(peak,Is.InRange(.62f,.66f));
            for(int i=0;i<20;i++) { car.transform.position+=Vector3.forward*.03f;Tick(); }
            Assert.That((float)weight.GetValue(follow),Is.Zero);
            Tick();
            Assert.That((float)weight.GetValue(follow),Is.Positive);
        }
        [Test] public void CloseCameraTracksWalkerOrbitsAndResumesAfterDriving()
        {
            var walker=new GameObject("Walker").transform;
            follow.target=walker;
            follow.targetBody=null;
            walker.rotation=Quaternion.Euler(0,85,0);
            Assert.That(follow.ThirdPersonMode,Is.False);
            follow.SetThirdPersonMode(true);
            var initial=view.transform.position;
            Assert.That(Mathf.DeltaAngle(85,view.transform.eulerAngles.y),Is.EqualTo(0).Within(.01f));
            walker.position+=Vector3.forward*2f;
            Step(1);
            Assert.That(Vector3.Distance(initial+Vector3.forward*2f,view.transform.position),Is.LessThan(.01f));
            follow.RotateOrbit(new Vector2(25,-5));
            Step();
            Assert.That(Mathf.DeltaAngle(85,view.transform.eulerAngles.y),Is.EqualTo(75).Within(.01f));
            var pivot=walker.position+Vector3.up*1.1f;
            Assert.That(Vector3.Distance(pivot,view.transform.position),Is.EqualTo(2.5f).Within(.01f));
            follow.target=car.transform;
            follow.targetBody=car;
            Step(1);
            Assert.That(view.transform.eulerAngles.x,Is.EqualTo(12f).Within(.01f));
            car.transform.SetPositionAndRotation(Vector3.forward*10f,Quaternion.Euler(0,90,0));
            car.linearVelocity=car.transform.forward*8f;
            Step(1);
            Assert.That(view.transform.eulerAngles.y,Is.InRange(.01f,1f));
            Step();
            Assert.That(Mathf.DeltaAngle(90,view.transform.eulerAngles.y),Is.EqualTo(0f).Within(.01f));
            var carPivot=car.transform.position+Vector3.up*1.1f;
            Assert.That(Vector3.Distance(carPivot,view.transform.position),Is.EqualTo(6.5f).Within(.01f));
            car.transform.position+=Vector3.right;
            Step(1);
            var trackedPivot=view.transform.position+view.transform.forward*6.5f;
            Assert.That(car.transform.position.x-trackedPivot.x,Is.InRange(.5f,1.15f));
            // In a slide, frame the trajectory; reversing must keep the view behind the car.
            car.linearVelocity=new Vector3(4f,0f,8f);
            Step();
            Assert.That(view.transform.eulerAngles.y,Is.InRange(35f,45f));
            car.linearVelocity=-car.transform.forward*5f;
            Step();
            Assert.That(Mathf.DeltaAngle(90,view.transform.eulerAngles.y),Is.EqualTo(0f).Within(.05f));
            follow.target=walker;
            follow.targetBody=null;
            Step(1);
            Assert.That(Vector3.Distance(pivot,view.transform.position),Is.EqualTo(2.5f).Within(.01f));
            follow.SetThirdPersonMode(false);
            Assert.That(view.transform.eulerAngles.x,Is.EqualTo(60f).Within(.01f));
        }
        [Test] public void TopDownShadowDistanceCoversGroundAndRestoresPreviousSetting()
        {
            float previous=QualitySettings.shadowDistance;
            try
            {
                QualitySettings.shadowDistance=40f;
                follow.FollowStep(.02f);
                Assert.That(QualitySettings.shadowDistance,Is.GreaterThan(45f));
                Assert.That(QualitySettings.shadowCascades,Is.EqualTo(1));
                var corner = view.ViewportPointToRay(Vector3.one);
                var ground = new Plane(Vector3.up, car.position);
                Assert.That(ground.Raycast(corner, out float hit), Is.True);
                Assert.That(QualitySettings.shadowDistance, Is.GreaterThan(Vector3.Distance(view.transform.position, corner.GetPoint(hit))));
                follow.SetHeightScale(1.4f);
                Step();
                Assert.That(QualitySettings.shadowDistance,Is.GreaterThan(60f));
                follow.SetOrbitMode(true);
                Assert.That(QualitySettings.shadowDistance,Is.EqualTo(40f));
            }
            finally { Object.DestroyImmediate(view.gameObject); QualitySettings.shadowDistance=previous; }
        }
        [TestCase(false)]
        [TestCase(true)]
        public void RunningGraduallyRaisesTheWalkingCameraAndReleasesIt(bool perspective)
        {
            follow.SetTopDownPerspective(perspective);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0,-.5f,0);
            ground.transform.localScale = new Vector3(100,1,100);
            var hero = new GameObject("Runner").AddComponent<WalkingPlayer>();
            hero.controller = hero.GetComponent<CharacterController>();
            hero.controller.center = Vector3.up;
            hero.SetWalking(true, Vector3.up * .05f);
            follow.target = hero.transform;
            follow.targetBody = null;
            Physics.SyncTransforms();
            float Height() => view.transform.position.y - hero.transform.position.y;
            void Move(int frames, bool run)
            {
                for (int i = 0; i < frames; i++)
                {
                    hero.Move(Vector2.up, .02f, run);
                    Step(1);
                }
            }
            Move(100, false);
            Assert.That(Height(), Is.EqualTo(20f).Within(.02f));
            Move(30, true);
            Assert.That(Height(), Is.InRange(20.1f,24.9f));
            Move(90, true);
            Assert.That(Height(), Is.EqualTo(25f).Within(.02f));
            Move(45, false);
            Assert.That(Height(), Is.InRange(21.8f,23f));
            Move(270, false);
            Assert.That(Height(), Is.EqualTo(20f).Within(.02f));
            Move(120, true);
            hero.Move(Vector2.zero, .02f, false);
            Step(45);
            // After 900 ms at rest, one time constant has elapsed.
            Assert.That(Height(), Is.EqualTo(20f + 5f * Mathf.Exp(-1f)).Within(.02f));
            Step(270);
            Assert.That(Height(), Is.EqualTo(20f).Within(.02f));
            follow.target = car.transform;
            follow.targetBody = car;
            Step();
            Assert.That(view.transform.position.y, Is.EqualTo(26f).Within(.02f));
        }

        [Test] public void WalkingUsesTwentyMetresAndRestoresDrivingHeight()
        {
            Step(); Assert.That(view.transform.position.y,Is.EqualTo(26f).Within(.01f));
            follow.SetHeightScale(.9f); Step();
            float driving=view.transform.position.y;
            follow.targetBody=null; Step();
            Assert.That(view.transform.position.y,Is.EqualTo(20f).Within(.01f));
            follow.SetHeightScale(.55f);
            follow.targetBody=car; Step();
            Assert.That(view.transform.position.y,Is.EqualTo(driving).Within(.01f));
        }
        [TestCase(0f, 1f)]
        [TestCase(0f, -1f)]
        [TestCase(1f, 0f)]
        public void DrivingFramesTravelAndSmoothlyRecentersAtRest(float x, float z)
        {
            var direction = new Vector3(x, 0f, z);
            car.linearVelocity = direction * 30f;
            for (int i = 0; i < 250; i++)
            {
                car.transform.position += car.linearVelocity * .02f;
                Step(1);
            }
            Vector3 CentreOffset()
            {
                var ray = view.ViewportPointToRay(new Vector3(.5f, .5f));
                var ground = new Plane(Vector3.up, car.position);
                Assert.That(ground.Raycast(ray, out float distance), Is.True);
                return ray.GetPoint(distance) - car.transform.position;
            }
            float lead = Vector3.Dot(CentreOffset(), direction);
            Assert.That(lead, Is.InRange(5.5f, 6.2f));
            Assert.That(view.transform.position.y, Is.EqualTo(35f).Within(.02f));
            car.linearVelocity = Vector3.zero;
            Step(1);
            Assert.That(Vector3.Dot(CentreOffset(), direction), Is.GreaterThan(lead * .8f));
            Assert.That(view.transform.position.y, Is.GreaterThan(34f));
            Step(250);
            Assert.That(CentreOffset().magnitude, Is.LessThan(.05f));
            Assert.That(view.transform.position.y, Is.EqualTo(26f).Within(.02f));
        }
        [TestCase(true)]
        [TestCase(false)]
        public void SpeedLiftWidensTheVisibleRoad(bool perspective)
        {
            follow.SetTopDownPerspective(perspective);
            car.transform.position = Vector3.up * 8f;
            Physics.SyncTransforms();
            Step();
            float RoadWidth()
            {
                var road = new Plane(Vector3.up, car.position);
                Vector3 GroundAt(float x)
                {
                    var ray = view.ViewportPointToRay(new Vector3(x, .5f));
                    Assert.That(road.Raycast(ray, out float distance), Is.True);
                    return ray.GetPoint(distance);
                }
                return Vector3.Distance(GroundAt(0f), GroundAt(1f));
            }
            float parkedWidth = RoadWidth();
            car.linearVelocity = Vector3.forward * 25f;
            Step();
            Assert.That(view.transform.position.y - car.position.y, Is.EqualTo(35f).Within(.02f));
            Assert.That(RoadWidth() / parkedWidth, Is.GreaterThan(1.33f));
        }

        [Test] public void LowerHeightActuallyLowersAndMagnifiesOrthographicView()
        {
            float y=view.transform.position.y,size=view.orthographicSize;
            Invoke("SetHeightScale",.35f); Step();
            Assert.That(view.transform.position.y,Is.LessThan(y*.6f));
            Assert.That(view.orthographicSize,Is.LessThan(size*.6f));
            Assert.That(view.transform.eulerAngles.x,Is.EqualTo(60).Within(.01f));
        }
        [Test] public void OrbitIsOptInAndCarSteeringDoesNotOverrideMouseAngle()
        {
            Assert.That(view.orthographic,Is.False,"Top-down view starts in perspective");
            Invoke("SetOrbitMode",true); Invoke("RotateOrbit",new Vector2(20,-5)); Step();
            Assert.That(view.orthographic,Is.False);
            float yaw=view.transform.eulerAngles.y;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0,yaw)),Is.GreaterThan(20));
            car.transform.rotation=Quaternion.Euler(0,160,0); Step();
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw,view.transform.eulerAngles.y)),Is.LessThan(.01f));
            Invoke("SetOrbitMode",false); Step();
            Assert.That(view.orthographic,Is.False);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(160,view.transform.eulerAngles.y)),Is.LessThan(1));
            Assert.That(view.transform.eulerAngles.x,Is.EqualTo(60).Within(.01f));
        }
        [Test] public void TopDownProjectionCanBeSwitchedAndSurvivesOrbit()
        {
            Assert.That(view.orthographic,Is.False);
            follow.RotateOrbit(new Vector2(10,100)); Step();
            Assert.That(view.transform.eulerAngles.x,Is.EqualTo(55).Within(.01f));
            follow.SetTopDownPerspective(false);
            Assert.That(view.orthographic,Is.True);
            follow.SetOrbitMode(true); follow.SetOrbitMode(false); Step();
            Assert.That(view.transform.eulerAngles.x,Is.EqualTo(55).Within(.01f));
            Assert.That(view.orthographic,Is.True);
            follow.SetTopDownPerspective(true);
            Assert.That(view.orthographic,Is.False);
        }
        [TestCase(false)] [TestCase(true)] public void DrivingGraduallyRecentersCameraButParkingKeepsManualAngle(bool orbit)
        {
            follow.SetOrbitMode(orbit);
            follow.RotateOrbit(new Vector2(30,0)); Step();
            float parkedAngle=view.transform.eulerAngles.y;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0,parkedAngle)),Is.GreaterThan(60));
            car.linearVelocity=Vector3.forward*10f;
            Step(25);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(parkedAngle,view.transform.eulerAngles.y)),Is.LessThan(2));
            Step(250);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0,view.transform.eulerAngles.y)),Is.LessThan(10));
        }
        [Test] public void FreeCameraReturnsToTheSelectedTopDownProjection()
        {
            follow.SetTopDownPerspective(false);
            follow.SetFreeMode(true);
            Assert.That(TopDownCamera.FreeCameraActive,Is.True);
            Assert.That(view.orthographic,Is.False);
            follow.SetFreeMode(false);
            Assert.That(TopDownCamera.FreeCameraActive,Is.False);
            Assert.That(view.orthographic,Is.True);
            Assert.That(view.transform.eulerAngles.x,Is.EqualTo(60).Within(.01f));
        }
        [Test] public void OrbitPitchRemainsAboveGroundAndBelowVertical()
        {
            Invoke("SetOrbitMode",true); Invoke("RotateOrbit",new Vector2(0,10000)); Step();
            Assert.That(view.transform.eulerAngles.x,Is.InRange(9.9f,75.1f));
            Assert.That(view.transform.position.y,Is.GreaterThan(1));
            Invoke("RotateOrbit",new Vector2(0,-10000)); Step();
            Assert.That(view.transform.eulerAngles.x,Is.InRange(9.9f,75.1f));
        }
        [Test] public void OrbitStaysCenteredAfterSwitchingToDistantWalkingTarget()
        {
            Invoke("SetOrbitMode",true);
            var hero=new GameObject("Hero"); hero.transform.position=new Vector3(100,0,100);
            follow.target=hero.transform; follow.targetBody=null; Step();
            var center=view.WorldToViewportPoint(hero.transform.position+Vector3.up*.85f);
            Assert.That(center.x,Is.EqualTo(.5f).Within(.01f));
            Assert.That(center.y,Is.EqualTo(.5f).Within(.01f));
            Assert.That(view.orthographic,Is.False);
        }
        [TestCase(0, true)]
        [TestCase(0, false)]
        [TestCase(1, true)]
        [TestCase(1, false)]
        [TestCase(2, true)]
        [TestCase(2, false)]
        public void HouseNeverHidesTargetAndOriginalViewReturns(int mode, bool onFoot)
        {
            if (onFoot) follow.targetBody = null;
            if (mode == 1) follow.SetThirdPersonMode(true);
            if (mode == 2) follow.SetOrbitMode(true);
            Step();
            var original = view.transform.position;
            var heading = view.transform.rotation;
            var house = new GameObject("Courtyard house").AddComponent<BoxCollider>();
            house.size = new Vector3(42f, 14.9f, 11f);
            house.transform.position = new Vector3(0f, 7.45f, -6.85f);
            var subject = follow.target.position + Vector3.up;
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.Linecast(subject, original));
            Step(1);
            Assert.IsFalse(Physics.Linecast(subject, view.transform.position));
            Assert.Greater(view.transform.position.z, -1.2f);
            Assert.Greater(Vector3.Distance(view.transform.position, subject), 1.8f);
            Assert.Greater(Vector3.Dot(view.transform.forward, (subject - view.transform.position).normalized), .97f);
            Object.DestroyImmediate(house.gameObject);
            Step(1);
            Assert.Greater(Vector3.Distance(original, view.transform.position), .1f);
            Step(40);
            Assert.Less(Vector3.Distance(original, view.transform.position), .001f);
            Assert.Less(Quaternion.Angle(heading, view.transform.rotation), .01f);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void SmallObstacleBetweenCameraAndTargetKeepsSelectedPose(bool orbit, bool onFoot)
        {
            if (onFoot) follow.targetBody = null;
            else car.gameObject.AddComponent<BoxCollider>().size = new Vector3(2, 2, 4);
            if (orbit) follow.SetOrbitMode(true);
            else follow.SetThirdPersonMode(true);
            follow.RotateOrbit(new Vector2(12f, -3f));
            Step();

            var pivot = follow.target.position + Vector3.up * (orbit ? .85f : 1.1f);
            var position = view.transform.position;
            var rotation = view.transform.rotation;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = Vector3.Lerp(pivot, position, .6f);
            Physics.SyncTransforms();
            for (int i = 0; i < 30; i++)
            {
                Step(1);
                Assert.That(Vector3.Distance(view.transform.position, position), Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(view.transform.rotation, rotation), Is.LessThan(.01f));
            }
            Object.DestroyImmediate(wall);
            Step(1);
            Assert.That(Vector3.Distance(view.transform.position, position), Is.LessThan(.001f));
        }
    }
}
