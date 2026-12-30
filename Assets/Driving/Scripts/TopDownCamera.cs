using UnityEngine;
using Key = UnityEngine.InputSystem.Key;
namespace Driving
{
    [RequireComponent(typeof(Camera))]
    public sealed partial class TopDownCamera : MonoBehaviour
    {
        public Transform target;
        public Rigidbody targetBody;
        public float heightDistance=32f;
        public float smoothTime=0.18f;
        public float rotationSmoothTime=0.95f;
        public float maximumRotationSpeed=90f;
        public float lookAheadSeconds=0.35f;
        public float restingSize=14f;
        public float walkingSize=10f;
        public float speedSize=16f;
        public float fullZoomSpeedKph=90f;
        internal const float VehicleHeightMetres = 26f;
        [Header("Camera controls")]
        [SerializeField, Min(.1f)] float startingHeightMetres=VehicleHeightMetres;
        public const float StartingOnFootYaw = 46f;
        const float DefaultPitch = 60f;
        const int LowestPitch = 10, HighestPitch = 90, DefaultMinPitch = 55;
        const string PitchPrefs = "Driving.Camera.TopDown.";
        int minPitch = DefaultMinPitch, maxPitch = HighestPitch;
        bool pitchLimitsDirty;
        float topDownPitch = DefaultPitch;
        float vehicleHeightScale=1f,walkingHeightScale=1f;
        const float WalkHeightMetres = 20f, RunHeightMetres = 25f;
        const float HighSpeedHeightMetres = 35f;
        const float BusHeightMetres = 40f;
        Rigidbody trackedBody;
        bool followingBus;
        float busHeightScale;
        float MaxHeightScale => followingBus && DrivingTopDown ? Mathf.Max(2f, BusScale) : 1.4f;
        float BusScale => BusHeightMetres / Mathf.Max(.01f, heightDistance * Mathf.Sin(topDownPitch*Mathf.Deg2Rad));

        void TrackVehicle()
        {
            if (trackedBody == targetBody && (targetBody || !followingBus)) return;
            trackedBody = targetBody;
            followingBus = targetBody && targetBody.TryGetComponent<ArticulatedBus>(out _);
            if (followingBus) busHeightScale = BusScale;
            drivingLead = Vector3.zero;
            speedHeightBlend = 0f;
        }

        Vector3 drivingLead;
        float speedHeightBlend;
        bool DrivingTopDown => targetBody && !Boarding && !OrbitMode && !CloseView && !FirstPersonMode;
        // Manual zoom scales distance and visible area together. Only speed and
        // entering/leaving a vehicle can change the lens angle.
        const float ZoomRate = 10f;
        float baseScale = 1f, runLift = 1f, unscaledSize, highSpeedLift;
        float displayedScale => baseScale * runLift;
        float SpeedLift => DrivingTopDown && !followingBus ? Mathf.Lerp(1f, highSpeedLift, speedHeightBlend) : 1f;
        float TopDownDistance => heightDistance * SpeedLift * displayedScale;
        internal bool Boarding {get;set;}
        bool WalkingTopDown=>target && (!targetBody || Boarding) && !OrbitMode;
        readonly FightCamera fightCamera = new();
        bool FightView => OverheadView && !targetBody && fightCamera.Active;
        float heightScale => FightView ? fightCamera.Distance / heightDistance :
            WalkingTopDown ? walkingHeightScale : followingBus && DrivingTopDown ? busHeightScale : vehicleHeightScale;
        public bool startInThirdPerson;
        public float orbitDistance=9f;
        public float orbitSensitivity=3f;
        bool orbitMode, thirdPersonMode;
        public bool OrbitMode => !FirstPersonMode && orbitMode;
        float ThirdPersonDistance=>targetBody?6.5f:2.5f;
        public bool ThirdPersonMode => !FirstPersonMode && thirdPersonMode;
        bool CloseView => target && (ThirdPersonMode || (FirstPersonMode && !EyeView));
        Transform closeTarget;
        float closeYaw,closePitch,chaseYawVelocity;
        public bool FreeMode {get;private set;}
        public static bool FreeCameraActive {get;private set;}
        CourtyardObjectEditor objectEditor;
        public bool PerspectiveTopDown {get;private set;} = true;
        public float HeightScale=>heightScale;
        Vector3 focus,velocity;
        float yaw,yawVelocity,topDownYawOffset,orbitYaw,orbitPitch=25f,originalNearClip,originalFieldOfView;
        bool dragging,previousCursorVisible,usingCameraRelativeMovement;
        bool captured;
        internal bool CursorMode { get; private set; }
        internal void ToggleCursorMode() => CursorMode = !CursorMode;
        internal System.Func<Vector2, bool> PointerOverSceneControls;
        SceneModeSwitch navigation;
        PlaygroundPopulation population;
        internal const string OverheadHint = "Зажми колесо — обзор · Прокрутка — зум";
        internal const string ArmedHint = "Колесо — оружие · Ctrl + колесо — зум";
        static bool CursorRequested => DesktopInput.Held(Key.LeftAlt) || DesktopInput.Held(Key.RightAlt);
        bool PointerInWorld => view && view.pixelRect.Contains(DesktopInput.Position) && !PointerOverControls();
        internal bool GameplayMouse => !FreeMode && !SceneModeSwitch.IsPaused && (Application.isFocused || Application.isBatchMode) &&
            !CursorMode && !CursorRequested && !DesktopInput.Pressed(Key.Escape) &&
            (OverheadView ? !captured && !DesktopInput.MiddleHeld && PointerInWorld
                          : captured && Cursor.lockState == CursorLockMode.Locked);
        float recenterDelay;
        Transform idleTarget;
        Vector3 lastIdlePosition;
        [SerializeField, Range(0,100)] int idleSwayPercent=35;
        float swayWeight, swayPhase;
        bool idleInput;
        CursorLockMode previousCursorLock;
        Camera view;
        float? originalShadowDistance;
        int originalShadowCascades;
        ShadowResolution originalShadowResolution;
        readonly Plane[] shadowViewPlanes = new Plane[6];
        Matrix4x4 shadowViewMatrix;

        internal bool OverheadView => !FreeMode && !OrbitMode && !CloseView && !FirstPersonMode;

        // A lamp can be off screen while the volume it lights is visible.
        internal bool LightReachesView(Light lamp) => SphereReachesView(lamp.transform.position, lamp.range + 4f);

        internal bool SphereReachesView(Vector3 centre, float radius)
        {
            if (!view) view = GetComponent<Camera>();
            var matrix = view.cullingMatrix;
            if (matrix != shadowViewMatrix)
            {
                GeometryUtility.CalculateFrustumPlanes(matrix, shadowViewPlanes);
                shadowViewMatrix = matrix;
            }
            foreach (var plane in shadowViewPlanes)
                if (plane.GetDistanceToPoint(centre) < -radius) return false;
            return true;
        }
        float originalRenderWidth=1f,originalRenderHeight=1f;
        bool renderScaleActive,originalDynamicResolution;
        [SerializeField] bool adaptiveRenderScale;
        float requestedScale, appliedWidth, appliedHeight;
        RenderBudget budget;
        internal bool ReduceShadowMaps => budget.Level == 2;

        // Only sustained slow frames should change quality. A single import,
        // tab switch or shader compilation must not drop the resolution.
        internal struct RenderBudget
        {
            int samples, slow, fast, goodWindows;
            float elapsed;
            internal int Level { get; private set; }

            internal void Sample(float seconds)
            {
                elapsed += Mathf.Min(seconds, .125f);
                samples++;
                if (seconds > (Level == 0 ? 1f / 50 : 1f / 40)) slow++;
                if (seconds < (Level == 2 ? 1f / 52 : 1f / 58)) fast++;
                if (elapsed < 1f || samples < 8) return;
                if (slow * 2 > samples) Level = Mathf.Min(2, Level + 1);
                goodWindows = fast * 5 >= samples * 4 ? goodWindows + 1 : 0;
                if (goodWindows >= 3)
                {
                    Level = Mathf.Max(0, Level - 1);
                    goodWindows = 0;
                }
                samples = slow = fast = 0;
                elapsed = 0;
            }

            internal float Scale(int width, int height)
            {
                // A 720-line ceiling alone gives a smaller Game view no relief.
                // The HUD stays at the native resolution.
                float size = Mathf.Max(1f, Mathf.Max(height, width * (9f / 16)));
                float lines = Level == 2 ? Mathf.Clamp(size * .8f, 540, 720) :
                    Level == 1 ? Mathf.Clamp(size * .9f, 540, 900) : 1080;
                return Mathf.Min(1f, lines / size);
            }
        }
        void Start()
        {
            if (Application.isPlaying) LoadPitchLimits();
            navigation = Object.FindFirstObjectByType<SceneModeSwitch>();
            population = Object.FindFirstObjectByType<PlaygroundPopulation>();
            view=GetComponent<Camera>();
            originalNearClip=view.nearClipPlane; originalFieldOfView=view.fieldOfView;
            orbitMode=false; view.orthographic=!PerspectiveTopDown;
            float baseHeight=Mathf.Max(.01f,heightDistance)*Mathf.Sin(DefaultPitch*Mathf.Deg2Rad);
            vehicleHeightScale=Mathf.Clamp(startingHeightMetres/baseHeight,.2f,1.4f);
            walkingHeightScale=Mathf.Clamp(WalkHeightMetres/baseHeight,.2f,1.4f);
            highSpeedLift = Mathf.Max(1f, HighSpeedHeightMetres / (baseHeight * vehicleHeightScale));
            TrackVehicle();
            baseScale = heightScale;
            runLift = 1f;
            unscaledSize = WalkingTopDown ? walkingSize : restingSize;
            if(target) focus=target.position;
            yaw = targetBody && target ? target.eulerAngles.y : StartingOnFootYaw;
            yawVelocity=0;
            UpdateProjection();
            if(Application.isPlaying) EnableRenderScale();
            Place();
            if (startInThirdPerson) SetThirdPersonMode(true);
            Debug.Log($"Top-down camera started {transform.position.y-focus.y:F1} m above focus.");
        }
        void Update()
        {
            if (pitchLimitsDirty && !DesktopInput.LeftHeld) SavePitchLimits();
            if(renderScaleActive) UpdateRenderScale();
            var pad=GamepadControls.Current;
            usingCameraRelativeMovement=pad.Move.sqrMagnitude>.0001f || WalkingPlayer.KeyboardMovement.sqrMagnitude>0f;
            idleInput=(DesktopInput.AnyHeld && !(DesktopInput.LeftHeld && PointerOverControls())) || usingCameraRelativeMovement || pad.Look.sqrMagnitude>.001f ||
                Mathf.Abs(pad.Throttle)>.02f || pad.Handbrake;
            if (FreeMode && SceneModeSwitch.ChoosingView) return;
            if(DesktopInput.Pressed(Key.F)) SetFreeMode(!FreeMode);
            if(FreeMode) { UpdateTake(pad); return; }
            if(SceneModeSwitch.IsPaused) { ReleaseCursor(); return; }
            if(pad.OrbitPressed) SetOrbitMode(!OrbitMode);
            if(!target) { ReleaseCursor(); return; }
            var gun = Driver && Driver.walker ? Driver.walker.Gun : null;
            var cameraLook = pad.CameraLook(gun && gun.AimRequested(pad));
            RotateOrbit(cameraLook * (120f * Time.deltaTime / Mathf.Max(.01f, orbitSensitivity)));
            if (DesktopInput.Pressed(Key.Escape)) ToggleCursorMode();
            // Unity can release the pointer independently when the Game view loses focus.
            if (captured && Cursor.lockState != CursorLockMode.Locked) ReleaseCursor();
            if (!Application.isFocused || CursorMode || CursorRequested)
            {
                ReleaseCursor();
                return;
            }
            if (OverheadView)
            {
                if (!DesktopInput.MiddleHeld || !dragging) ReleaseCursor();
                if (!dragging)
                {
                    if (!PointerInWorld) return;
                    if (DesktopInput.MiddlePressed)
                    {
                        CaptureCursor();
                        dragging = true;
                    }
                    // Ignore the pointer warp on capture and allow zoom without dragging.
                    ApplyMouseLook(Vector2.zero, gun && gun.UsesWeaponWheel ? 0f : DesktopInput.Scroll);
                    return;
                }
            }
            else if (dragging) ReleaseCursor();
            if (!captured)
            {
                CaptureCursor();
                return;
            }
            ApplyMouseLook(DesktopInput.LookDelta,
                DesktopInput.Scroll, dragging);
        }

        internal void ApplyMouseLook(Vector2 delta, float scroll, bool wheelDrag = false)
        {
            if (OverheadView && !wheelDrag) delta = Vector2.zero;
            idleInput |= delta.sqrMagnitude > .0001f;
            RotateOrbit(delta);
            if (OverheadView && scroll != 0f)
            {
                idleInput = true;
                SetHeightScale(heightScale * Mathf.Pow(.9f, scroll));
            }
        }

        const float ShakeDuration = .52f;
        float shakeStart, shakeStrength;

        internal void ShakeFromExplosion(Vector3 position)
        {
            var listener = target && !FreeMode ? target.position : transform.position;
            float strength = 1f - Mathf.SmoothStep(0f, 1f, Vector3.Distance(listener, position) / 40f);
            if (strength <= 0f) return;
            shakeStrength = Mathf.Max(strength, shakeStrength * Mathf.Clamp01(1f - (Time.time - shakeStart) / ShakeDuration));
            shakeStart = Time.time;
        }

        void ApplyBlastShake()
        {
            float t = Time.time - shakeStart;
            float fade = Mathf.Clamp01(1f - t / ShakeDuration);
            float kick = shakeStrength * fade * fade;
            if (kick <= 0f) return;
            transform.rotation *= Quaternion.Euler(kick * new Vector3(3.1f * Mathf.Cos(48f*t), 2f * Mathf.Sin(61f*t), 2.3f * Mathf.Cos(37f*t)));
        }

        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureCameraFollow = DriveMainTrace.Measure(MainPart.CameraFollow);
#endif
            if(FreeMode || !target) { LeaveEyeView(); idleTarget=null; if (FreeMode && !playerOpen) ApplyBlastShake(); return; }
            if(SceneModeSwitch.IsPaused) return;
            float dt=Time.deltaTime;
            FollowStep(dt);
            ApplyIdleSway(dt);
            ApplyBlastShake();
        }
        void ApplyIdleSway(float dt)
        {
            if(idleTarget!=target)
            {
                idleTarget=target;
                lastIdlePosition=target.position;
                swayWeight=swayPhase=0f;
            }
            float threshold=.04f*dt;
            bool moving=(target.position-lastIdlePosition).sqrMagnitude>threshold*threshold ||
                (targetBody && targetBody.linearVelocity.sqrMagnitude>.01f);
            lastIdlePosition=target.position;
            bool resting=!idleInput && !dragging && !Boarding && !moving;
            swayWeight=Mathf.MoveTowards(swayWeight,resting?1f:0f,dt*(resting?.7f:3.5f));
            if(swayWeight<=0f) return;
            swayPhase=Mathf.Repeat(swayPhase+dt*(2f*Mathf.PI/6f),4f*Mathf.PI);
            float weight=Mathf.SmoothStep(0f,1f,swayWeight)*(.08f*idleSwayPercent);
            // Fade out near the limits so idle sway cannot tilt past vertical.
            if (OverheadView)
                weight *= Mathf.Clamp01(Mathf.Min(topDownPitch - minPitch, (maxPitch - topDownPitch) * clearFraction));
            // FollowStep reconstructs the base pose each frame, so the rocking never accumulates.
            transform.rotation*=Quaternion.Euler(.08f*Mathf.Sin(swayPhase)*weight,
                .10f*Mathf.Sin(.5f*swayPhase)*weight,.06f*Mathf.Sin(swayPhase+.8f)*weight);
        }
        public void SetHeightScale(float value) {
            if (FightView) fightCamera.Distance = heightDistance * Mathf.Clamp(value,.2f,1.4f);
            else if(WalkingTopDown) walkingHeightScale=Mathf.Clamp(value,.2f,1.4f);
            else if (followingBus && DrivingTopDown) busHeightScale = Mathf.Clamp(value,.2f,MaxHeightScale);
            else vehicleHeightScale=Mathf.Clamp(value,.2f,1.4f);
        }
        public void SetThirdPersonMode(bool enabled)
        {
            if (enabled) SetFirstPersonMode(false);
            if(ThirdPersonMode==enabled) return;
            thirdPersonMode=enabled;
            closeTarget=null;
            if(FreeMode || !view || !target) return;
            if(CloseView) FollowStep(0f);
            else { UpdateProjection(); Place(); }
        }
        public void SetOrbitMode(bool enabled)
        {
            SetFirstPersonMode(false);
            SetThirdPersonMode(false);
            if(OrbitMode==enabled) return;
            if(!view) view=GetComponent<Camera>();
            if(enabled) orbitYaw=yaw;
            else { yaw=orbitYaw; topDownYawOffset=0f; yawVelocity=0; ReleaseCursor(); }
            orbitMode=enabled;
            if(enabled) RestoreShadowDistance();
            view.orthographic=!enabled && !PerspectiveTopDown;
            view.nearClipPlane=enabled?.1f:originalNearClip;
            view.fieldOfView=enabled?60f:originalFieldOfView;
            UpdateProjection();
            Place();
        }
        ViewportMotion viewportMotion;
        float focusDistance;

        public void SetFreeMode(bool enabled)
        {
            if(FreeMode==enabled) return;
            if(!view) view=GetComponent<Camera>();
            ReleaseCursor();
            focusDistance = 0;
            if (enabled) LoadTake(); else StopTake();
            FreeMode=enabled; FreeCameraActive=enabled;
            if(enabled)
            {
                LeaveEyeView();
                RestoreShadowDistance();
                view.orthographic=false; view.fieldOfView=60f; view.nearClipPlane=.1f;
            }
            else if (FirstPersonMode) FollowStep(0f);
            else
            {
                view.nearClipPlane=OrbitMode?.1f:originalNearClip;
                UpdateProjection();
                Place();
            }
        }
        void UpdateFreeCamera(GamepadControls.Frame pad) =>
            MoveFreeCamera(transform, pad, Time.unscaledDeltaTime, !PointerOverControls());

        internal void MoveFreeCamera(Transform rig, GamepadControls.Frame pad, float delta, bool allowLook)
        {
            if(DesktopInput.RightPressed && allowLook)
            {
                CaptureCursor();
                dragging=true;
            }
            if(dragging && !DesktopInput.RightHeld) ReleaseCursor();
            Vector2 look=pad.Look*120f*delta;
            if(dragging) look+=DesktopInput.LookDelta*orbitSensitivity;
            if (look != Vector2.zero)
            {
                var angles = rig.eulerAngles;
                float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x) - look.y, -85f, 85f);
                rig.rotation = Quaternion.Euler(pitch, angles.y + look.x, 0);
            }
            var move = pad.Move;
            float height = pad.Throttle;
            if (!DesktopInput.Held(Key.LeftCtrl) && !DesktopInput.Held(Key.RightCtrl) &&
                !DesktopInput.Held(Key.LeftCommand) && !DesktopInput.Held(Key.RightCommand))
            {
                move += WalkingPlayer.KeyboardMovement;
                height += (DesktopInput.Held(Key.E)?1f:0f)-(DesktopInput.Held(Key.Q)?1f:0f);
            }
            var camera = rig.GetComponent<Camera>();
            bool topView = camera && camera.orthographic && rig.forward == Vector3.down;
            var forward = topView ? Vector3.Cross(rig.right, Vector3.up) : rig.forward;
            Vector3 movement=rig.right*move.x+forward*move.y+Vector3.up*height;
            const float speed = 12f;
            bool boost = pad.RunHeld || DesktopInput.Held(Key.LeftShift) || DesktopInput.Held(Key.RightShift);
            var step = Vector3.ClampMagnitude(movement, 1f) * (speed * (boost ? 5f : 1f)) * delta;
            if (BuildingBetween(rig.position, step, out var wall))
                step = Vector3.ClampMagnitude(step, Mathf.Max(0f, wall.distance - .1f));
            rig.position += step;
            if (step != Vector3.zero || look != Vector2.zero)
            {
                if (!topView && camera && camera.orthographic) camera.orthographic = false;
                focusDistance = 0;
            }
            var gesture = viewportMotion.Read(ViewportGestures.Current, allowLook && !dragging && !DesktopInput.LeftHeld);
            if (gesture.Active)
                NavigateViewport(camera, gesture);
        }

        float ViewDistance(Camera camera)
        {
            if (camera.orthographic)
                return camera.orthographicSize / Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            if (focusDistance > 0) return focusDistance;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            return Physics.Raycast(ray, out var hit, 250f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) ? Mathf.Max(.4f, hit.distance) : 12f;
        }

        internal void AlignViewport(Camera camera, CityView side)
        {
            var rig = camera.transform;
            focusDistance = ViewDistance(camera);
            var pivot = rig.position + rig.forward * focusDistance;
            var rotation = side switch
            {
                CityView.Top => Quaternion.Euler(90, 0, 0),
                CityView.Left => Quaternion.Euler(0, 90, 0),
                _ => Quaternion.Euler(0, -90, 0)
            };
            viewportMotion = default;
            camera.orthographic = true;
            camera.orthographicSize = focusDistance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            rig.SetPositionAndRotation(pivot - rotation * Vector3.forward * focusDistance, rotation);
        }

        internal void FrameViewport(Camera camera, System.Collections.Generic.List<Vector3> corners, Vector2 usable)
        {
            var bounds = new Bounds(corners[0], Vector3.zero);
            foreach (var point in corners) bounds.Encapsulate(point);
            var rig = camera.transform;
            float slope = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            float tanX = slope * camera.aspect * usable.x;
            float tanY = slope * usable.y;
            focusDistance = .4f;
            // Each corner has its own depth, especially for oblique views of long objects.
            foreach (var point in corners)
            {
                var offset = rig.InverseTransformDirection(point - bounds.center);
                float depth = Mathf.Max(Mathf.Abs(offset.x) / tanX, Mathf.Abs(offset.y) / tanY);
                float fit = camera.orthographic ? depth : depth - offset.z;
                focusDistance = Mathf.Max(focusDistance, Mathf.Max(fit, camera.nearClipPlane + .05f - offset.z));
            }
            viewportMotion = default;
            if (camera.orthographic) camera.orthographicSize = focusDistance * slope;
            rig.position = bounds.center - rig.forward * focusDistance;
        }

        internal void NavigateViewport(Camera camera, ViewportGestures gesture)
        {
            var rig = camera.transform;
            // Keep the pivot stable across successive gestures until free flight resumes.
            focusDistance = ViewDistance(camera);
            var pivot = rig.position + rig.forward * focusDistance + gesture.Pan(camera, focusDistance);
            var rotation = rig.rotation;
            if (gesture.orbit != Vector2.zero)
            {
                camera.orthographic = false;
                var angles = rig.eulerAngles;
                float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x) - gesture.Look.y, -85f, 85f);
                rotation = Quaternion.Euler(pitch, angles.y + gesture.Look.x, 0);
            }
            focusDistance = Mathf.Clamp(focusDistance * Mathf.Exp(-1.8f * gesture.pinch), .4f, Mathf.Max(250f, focusDistance));
            if (camera.orthographic)
                camera.orthographicSize = focusDistance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            var step = pivot - rotation * Vector3.forward * focusDistance - rig.position;
            if (BuildingBetween(rig.position, step, out var wall))
            {
                step = Vector3.ClampMagnitude(step, Mathf.Max(0, wall.distance - .1f));
                focusDistance = 0;
            }
            rig.SetPositionAndRotation(rig.position + step, rotation);
        }
        public void SetTopDownPerspective(bool enabled)
        {
            PerspectiveTopDown=enabled;
            if(!view) view=GetComponent<Camera>();
            UpdateProjection();
        }
        void UpdateProjection()
        {
            if(!view || FreeMode) return;
            if (EyeView)
            {
                view.orthographic = false;
                view.nearClipPlane = .035f;
                view.fieldOfView = targetBody ? 58f : 68f;
                return;
            }
            view.nearClipPlane=CloseView || OrbitMode ? .1f : originalNearClip;
            if(CloseView || OrbitMode)
            {
                view.orthographic=false;
                view.fieldOfView=CloseView?52f:60f;
                return;
            }
            view.orthographic=!PerspectiveTopDown;
            float lift = SpeedLift;
            float halfHeight = DrivingTopDown ? Mathf.Max(unscaledSize, restingSize * lift) : unscaledSize;
            view.orthographicSize = halfHeight * displayedScale;
            if (PerspectiveTopDown)
            {
                float slope = halfHeight / Mathf.Max(.01f, heightDistance * lift);
                view.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(slope) * Mathf.Rad2Deg, 1f, 120f);
            }
        }
        void EnableRenderScale()
        {
            LoadRenderScale();
            originalDynamicResolution=view.allowDynamicResolution;
            originalRenderWidth=ScalableBufferManager.widthScaleFactor;
            originalRenderHeight=ScalableBufferManager.heightScaleFactor;
            budget = default;
            requestedScale = -1;
            renderScaleActive=true; view.allowDynamicResolution=true;
            UpdateRenderScale();
        }
        const string RenderScaleKey = "Graphics.ManualRenderScale";
        internal float ManualScale { get; set; }

        internal void LoadRenderScale(string key = RenderScaleKey)
        {
            float scale = PlayerPrefs.GetFloat(key, 0f);
            ManualScale = scale >= .25f && scale <= 1f ? scale : 0f;
        }

        internal void SelectRenderScale(float scale, string key = RenderScaleKey)
        {
            // Zero means automatic. Never persist the transient scale chosen by the GPU budget.
            scale = scale == 0 ? 0 : Mathf.Round(Mathf.Clamp(scale, .25f, 1f) * 20) / 20;
            if (ManualScale == scale) return;
            ManualScale = scale;
            if (scale == 0) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetFloat(key, scale);
            PlayerPrefs.Save();
        }

        internal float DisplayFPS => navigation ? navigation.DisplayFPS : 0f;

        void UpdateRenderScale()
        {
            if (ManualScale == 0 && adaptiveRenderScale && !SceneModeSwitch.IsPaused && Application.isFocused)
                budget.Sample(Time.unscaledDeltaTime);
            float scale = ManualScale > 0 ? ManualScale : budget.Scale(Screen.width, Screen.height);
            // Metal quantizes the scale (e.g. .67 becomes .70). Compare each
            // value to its own previous value, including changes by other views.
            float width = ScalableBufferManager.widthScaleFactor, height = ScalableBufferManager.heightScaleFactor;
            if (scale == requestedScale && width == appliedWidth && height == appliedHeight) return;
            if (Mathf.Abs(width - scale) > .001f || Mathf.Abs(height - scale) > .001f)
                ScalableBufferManager.ResizeBuffers(scale, scale);
            requestedScale = scale;
            appliedWidth = ScalableBufferManager.widthScaleFactor;
            appliedHeight = ScalableBufferManager.heightScaleFactor;
        }
        public void RotateOrbit(Vector2 mouseDelta)
        {
            if(mouseDelta.sqrMagnitude>.0001f)
            {
                recenterDelay=1.25f;
                if (OverheadView) fightCamera.ManualLook();
            }
            if (EyeView)
            {
                if (targetBody) eyeYaw = Mathf.Clamp(eyeYaw + mouseDelta.x * orbitSensitivity, -115f, 115f);
                else if (mouseDelta.x != 0f) target.Rotate(Vector3.up, mouseDelta.x * orbitSensitivity, Space.World);
                eyePitch = Mathf.Clamp(eyePitch - mouseDelta.y * orbitSensitivity, -65f, 75f);
                return;
            }
            if(CloseView)
            {
                closeYaw+=mouseDelta.x*orbitSensitivity;
                closePitch=Mathf.Clamp(closePitch-mouseDelta.y*orbitSensitivity,-12f,65f);
                return;
            }
            if(!OrbitMode)
            {
                topDownPitch = Mathf.Clamp(topDownPitch - mouseDelta.y * orbitSensitivity, minPitch, maxPitch);
                topDownYawOffset=Mathf.Repeat(topDownYawOffset+mouseDelta.x*orbitSensitivity,360);
                // Manual look is immediate in both modes; FollowStep still eases vehicle follow/recentering.
                yaw=Mathf.Repeat(yaw+mouseDelta.x*orbitSensitivity,360);
                return;
            }
            orbitYaw=Mathf.Repeat(orbitYaw+mouseDelta.x*orbitSensitivity,360);
            orbitPitch=Mathf.Clamp(orbitPitch-mouseDelta.y*orbitSensitivity,10,75);
        }
        internal static Vector3 AimLead(Rect pixels, Vector2 reticle, float halfHeight, float yaw)
        {
            // Use screen displacement, not the world hit that moves with the camera.
            if (pixels.height <= 0f) return Vector3.zero;
            var delta = (reticle - pixels.center) * (2f / pixels.height);
            var offset = Vector2.ClampMagnitude(delta * .32f, .5f) * halfHeight;
            return Quaternion.Euler(0f, yaw, 0f) * new Vector3(offset.x, 0f, offset.y);
        }

        public void FollowStep(float deltaTime)
        {
            TrackVehicle();
            if(!target || !view || FreeMode) { LeaveEyeView(); return; }
            if (!DrivingTopDown)
            {
                drivingLead = Vector3.zero;
                speedHeightBlend = 0f;
            }
            if (EyeView)
            {
                FollowEyes(deltaTime);
                return;
            }
            LeaveEyeView();
            if(CloseView)
            {
                if(closeTarget!=target || (target.position-focus).sqrMagnitude>35f*35f)
                {
                    closeTarget=target;
                    closeYaw=target.eulerAngles.y;
                    closePitch=12f;
                    recenterDelay=0f;
                    chaseYawVelocity=0f;
                    velocity=Vector3.zero;
                    focus=target.position;
                    RestoreShadowDistance();
                }
                else if(targetBody)
                {
                    // Bound positional lag so the car stays framed even at highway speed.
                    focus=Vector3.SmoothDamp(focus,target.position,ref velocity,.19f,Mathf.Infinity,deltaTime);
                    focus=target.position+Vector3.ClampMagnitude(focus-target.position,1.15f);
                    var travel=Vector3.ProjectOnPlane(targetBody.linearVelocity,Vector3.up);
                    if(!dragging && recenterDelay<=0f && travel.sqrMagnitude>1f)
                    {
                        float heading=target.eulerAngles.y;
                        if(Vector3.Dot(travel,target.forward)>0f)
                        {
                            float travelYaw=Mathf.Atan2(travel.x,travel.z)*Mathf.Rad2Deg;
                            heading+=Mathf.Clamp(Mathf.DeltaAngle(heading,travelYaw),-65f,65f)*.8f;
                        }
                        closeYaw=Mathf.SmoothDampAngle(closeYaw,heading,ref chaseYawVelocity,.58f,135f,deltaTime);
                    }
                    else chaseYawVelocity=0f;
                }
                else
                {
                    if(!usingCameraRelativeMovement && !dragging && recenterDelay<=0f &&
                        Vector3.Dot(target.position-focus,target.forward)>.01f*deltaTime)
                        closeYaw=Mathf.MoveTowardsAngle(closeYaw,target.eulerAngles.y,90f*deltaTime);
                    focus=target.position;
                }
                recenterDelay=Mathf.Max(0,recenterDelay-deltaTime);
                UpdateProjection();
                Place(deltaTime);
                return;
            }
            closeTarget=null;
            var motion=targetBody ? targetBody.linearVelocity : Vector3.zero;
            motion.y=0;
            if(targetBody && motion.magnitude>1f)
            {
                recenterDelay=Mathf.Max(0,recenterDelay-deltaTime);
                if(recenterDelay<=0)
                {
                    float returnSpeed=25f*Mathf.Clamp01((motion.magnitude-1f)/3f);
                    if(OrbitMode) orbitYaw=Mathf.MoveTowardsAngle(orbitYaw,target.eulerAngles.y,returnSpeed*deltaTime);
                    else topDownYawOffset=Mathf.MoveTowardsAngle(topDownYawOffset,0,returnSpeed*deltaTime);
                }
            }
            float speedBlend = Mathf.SmoothStep(0f, 1f, motion.magnitude * 3.6f / Mathf.Max(1f, fullZoomSpeedKph));
            WalkingPlayer walker = null;
            if (OverheadView && !targetBody && !Boarding) target.TryGetComponent(out walker);
            fightCamera.Step(walker, topDownPitch, 0f, heightDistance * walkingHeightScale,
                dragging, deltaTime, ref yaw);
            var desired = target.position + (walker ? fightCamera.Offset : Vector3.zero);
            if (walker && walker.Gun && walker.Gun.CameraReticle is Vector2 reticle)
                desired += AimLead(view.pixelRect, reticle, view.orthographicSize, yaw);
            if(Vector3.Distance(focus,desired)>35f) { focus=desired; velocity=Vector3.zero; }
            focus=Vector3.SmoothDamp(focus,desired,ref velocity,smoothTime,Mathf.Infinity,deltaTime);
            if (DrivingTopDown)
            {
                // Keep follow lag from cancelling the view down the road at highway speeds.
                focus = desired + Vector3.ClampMagnitude(focus - desired, 1.15f);
                // Keep the 7 m limit, reach it near 25 km/h on the articulated bus.
                float seconds = lookAheadSeconds * 1.15f * (followingBus ? 2.5f : 1f);
                var desiredLead = Vector3.ClampMagnitude(motion * seconds, 7f);
                drivingLead = Vector3.Lerp(drivingLead, desiredLead, 1f - Mathf.Exp(-3f * deltaTime));
                speedHeightBlend = Mathf.Lerp(speedHeightBlend, speedBlend, 1f - Mathf.Exp(-2f * deltaTime));
            }
            float size = targetBody ? Mathf.Lerp(restingSize, speedSize, speedBlend) : walkingSize;
            unscaledSize = Mathf.Lerp(unscaledSize, size, 1f - Mathf.Exp(-2f * deltaTime));
            // Slow only the descent from running, independently of manual zoom.
            if (walker && !FightView)
            {
                float lift = Mathf.SmoothStep(1f, RunHeightMetres / WalkHeightMetres, walker.RunBlend);
                float rate = lift < runLift ? ZoomRate / 9f : ZoomRate;
                runLift = Mathf.Lerp(runLift, lift, 1f - Mathf.Exp(-rate * deltaTime));
            }
            else if (runLift != 1f)
            {
                // Begin a vehicle or combat transition from the current visible height.
                baseScale = displayedScale;
                runLift = 1f;
            }
            baseScale = Mathf.Lerp(baseScale, heightScale, 1f - Mathf.Exp(-(FightView ? 4f : ZoomRate) * deltaTime));
            if(!OrbitMode && targetBody)
                yaw=Mathf.SmoothDampAngle(yaw,target.eulerAngles.y+topDownYawOffset,ref yawVelocity,Mathf.Max(0.05f,rotationSmoothTime),Mathf.Max(1f,maximumRotationSpeed),deltaTime);
            else yawVelocity=0;
            UpdateProjection();
            Place(deltaTime);
            UpdateShadowDistance();
        }
        void UpdateShadowDistance()
        {
            if (!OverheadView) return;
            if (!originalShadowDistance.HasValue)
            {
                originalShadowDistance = QualitySettings.shadowDistance;
                originalShadowCascades = QualitySettings.shadowCascades;
                originalShadowResolution = QualitySettings.shadowResolution;
            }
            // Fit a single directional shadow map to the ground visible from above.
            var ground = new Plane(Vector3.up, focus);
            float farthest = 0f;
            for (int i = 0; i < 4; i++)
            {
                var ray = view.ViewportPointToRay(new Vector3(i & 1, i >> 1));
                if (ground.Raycast(ray, out float distance))
                    farthest = Mathf.Max(farthest, Vector3.Distance(view.transform.position, ray.GetPoint(distance)));
            }
            float distanceLimit = Mathf.Min(view.farClipPlane, farthest * 1.15f + 4f);
            if (Mathf.Abs(QualitySettings.shadowDistance - distanceLimit) > .01f)
                QualitySettings.shadowDistance = distanceLimit;
            if (QualitySettings.shadowCascades != 1) QualitySettings.shadowCascades = 1;
            if (ReduceShadowMaps)
            {
                if (QualitySettings.shadowResolution != ShadowResolution.Medium)
                    QualitySettings.shadowResolution = ShadowResolution.Medium;
            }
            else if (QualitySettings.shadowResolution < ShadowResolution.High)
                QualitySettings.shadowResolution = originalShadowResolution > ShadowResolution.High
                    ? originalShadowResolution : ShadowResolution.High;
        }
        void RestoreShadowDistance()
        {
            if(!originalShadowDistance.HasValue) return;
            QualitySettings.shadowDistance=originalShadowDistance.Value;
            QualitySettings.shadowCascades=originalShadowCascades;
            QualitySettings.shadowResolution=originalShadowResolution;
            originalShadowDistance=null;
        }
        void Place(float dt = 0f)
        {
            if (!target) return;
            bool close = CloseView || OrbitMode;
            var angle = close ? (CloseView ? Quaternion.Euler(closePitch, closeYaw, 0) : Quaternion.Euler(orbitPitch, orbitYaw, 0))
                              : Quaternion.Euler(topDownPitch, yaw, 0f);
            float lift = close ? (CloseView ? 1.1f : .85f) : 0f;
            var pivot = focus + Vector3.up * lift + (DrivingTopDown ? drivingLead : Vector3.zero);
            float distance = close ? (CloseView ? ThirdPersonDistance : orbitDistance * (.5f + .5f * heightScale)) : TopDownDistance;
            var desired = pivot - angle * Vector3.forward * distance;

            // Follow lag and car look-ahead can put the smoothed focus on the far side
            // of a wall. Always check the sight line from the actual subject.
            var anchor = target.position + Vector3.up * (close ? lift : 1f);
            var ray = desired - anchor;
            float limit = 1f;
            Vector3 slide = Vector3.zero;
            if (BuildingBetween(anchor, ray, out var wall))
            {
                // The courtyard's balcony slabs project beyond the solid wall collider.
                float margin = wall.collider.bounds.size.y > 6f ? 1.12f : .27f;
                float approach = Mathf.Max(.15f, Vector3.Dot(-ray.normalized, wall.normal));
                limit = Mathf.Clamp01((wall.distance - margin / approach) / ray.magnitude);
                if (Mathf.Abs(wall.normal.y) < .2f)
                {
                    // Leave space under overhanging balconies even at point-blank range.
                    float gap = Vector3.Dot(anchor - wall.point, wall.normal);
                    float extra = Mathf.Max(0f, margin + .16f - gap);
                    slide = wall.normal * (close ? extra : extra * 2f);
                    if (close)
                    {
                        // Look along the facade when there is no room behind the player.
                        // Keep the chosen shoulder while orbiting past the wall normal.
                        var side = Vector3.Cross(Vector3.up, wall.normal).normalized;
                        if (wallSide == 0f) wallSide = Mathf.Sign(Vector3.Dot(ray, side));
                        float blend = Mathf.SmoothStep(1f, 0f, limit / .6f);
                        slide += side * (wallSide * blend * (targetBody ? 4f : 2f));
                    }
                }
            }
            else wallSide = 0f;
            // Retract immediately, then ease back to the chosen view as the wall clears.
            clearFraction = dt > 0f ? Mathf.Min(limit, clearFraction + dt * 2.8f) : limit;
            wallSlide = dt > 0f ? Vector3.MoveTowards(wallSlide, slide, dt * 14f) : slide;
            if (clearFraction < 1f)
            {
                var offset = ray * clearFraction;
                // At a corner, prefer a higher view over moving through the next wall.
                if (wallSlide.sqrMagnitude > .001f && !BuildingBetween(anchor, offset + wallSlide, out _))
                    offset += wallSlide;
                // Trade horizontal distance for height to avoid pushing into the character.
                float minimum = close ? Mathf.Min(distance, targetBody ? 5f : 2.35f) : ray.magnitude;
                float horizontal = new Vector2(offset.x, offset.z).magnitude;
                if (horizontal < minimum)
                    offset.y = Mathf.Max(offset.y, Mathf.Sqrt(minimum * minimum - horizontal * horizontal));
                desired = anchor + offset;
                var forward = Vector3.Lerp(anchor, pivot, clearFraction) - desired;
                if (!close)
                    angle = Quaternion.Euler(Mathf.Lerp(maxPitch, topDownPitch, clearFraction), yaw, 0f);
                else if (Vector3.ProjectOnPlane(forward, Vector3.up).sqrMagnitude < .001f)
                    angle = Quaternion.Euler(Mathf.Lerp(89.9f, DefaultPitch, clearFraction), angle.eulerAngles.y, 0f);
                else angle = Quaternion.LookRotation(forward);
            }
            transform.SetPositionAndRotation(desired, angle);
        }

        float clearFraction = 1f;
        float wallSide;
        Vector3 wallSlide;
        RaycastHit[] buildingHits = new RaycastHit[16];
        bool BuildingBetween(Vector3 start, Vector3 step, out RaycastHit nearest)
        {
            nearest = default;
            float length = step.magnitude;
            if (length < .0001f) return false;
            int count;
            while ((count = Physics.SphereCastNonAlloc(start, .16f, step / length, buildingHits, length,
                       ~0, QueryTriggerInteraction.Ignore)) == buildingHits.Length)
                System.Array.Resize(ref buildingHits, buildingHits.Length * 2);
            for (int i = 0; i < count; i++)
            {
                var hit = buildingHits[i];
                if (hit.rigidbody || hit.collider is CharacterController || (nearest.collider && hit.distance >= nearest.distance)) continue;
                var size = hit.collider.bounds.size;
                if (size.y < 2.1f || Mathf.Max(size.x, size.z) < 1.5f) continue;
                nearest = hit;
            }
            return nearest.collider;
        }
        bool PointerOverControls()
        {
            var pixel = new Vector2(DesktopInput.Position.x, Screen.height - DesktopInput.Position.y);
            var gun = Driver && Driver.walker ? Driver.walker.Gun : null;
            if (Cursor.visible && gun && gun.OverWeaponIcon(pixel)) return true;
            if (navigation && navigation.PointerOverControls(pixel)) return true;
            if(!SceneModeSwitch.InterfaceVisible) return false;
            if (PointerOverSceneControls != null) return PointerOverSceneControls(pixel);
            if (population && population.isActiveAndEnabled && population.PointerOverPanel(pixel)) return true;
            float scale=WorldAtmosphere.SettingsScale;
            var pointer=pixel/scale;
            if (!objectEditor) TryGetComponent(out objectEditor);
            return ((!objectEditor || !objectEditor.MenuOpen) && WorldAtmosphere.SettingsRect(scale).Contains(pointer)) ||
                (objectEditor && objectEditor.PointerOverMenu(pixel));
        }
        bool hiddenForAim;
        internal void HidePointerForAim(bool hide)
        {
            if (hide && Cursor.visible)
            {
                Cursor.visible = false;
                hiddenForAim = true;
            }
            else if (!hide && hiddenForAim)
            {
                Cursor.visible = !ReelsMode.Active;
                hiddenForAim = false;
            }
        }

        void CaptureCursor()
        {
            if (captured) return;
            HidePointerForAim(false);
            previousCursorLock = Cursor.lockState;
            previousCursorVisible = ReelsMode.Active || Cursor.visible;
            captured = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        internal void ReleaseCursor()
        {
            if(!captured) return;
            captured = false;
            dragging=false; Cursor.lockState=previousCursorLock; Cursor.visible=previousCursorVisible && !ReelsMode.Active;
        }
        void ResumeControls() => CursorMode = false;

        void OnEnable()
        {
            SceneModeSwitch.Resumed += ResumeControls;
            if(Application.isPlaying && view && !renderScaleActive) EnableRenderScale();
        }
        void OnDisable()
        {
            if (pitchLimitsDirty) SavePitchLimits();
            StopTake();
            SceneModeSwitch.Resumed -= ResumeControls;
            ReleaseCursor();
            if (FreeMode) FreeMode = FreeCameraActive = false;
            LeaveEyeView();
            RestoreShadowDistance();
            if (!renderScaleActive) return;
            ScalableBufferManager.ResizeBuffers(originalRenderWidth,originalRenderHeight);
            if(view) view.allowDynamicResolution=originalDynamicResolution;
            budget = default;
            renderScaleActive=false;
        }
        void OnApplicationFocus(bool focused) { if(!focused) ReleaseCursor(); }
        internal void LoadPitchLimits(string prefix = PitchPrefs)
        {
            ApplyPitchLimits(PlayerPrefs.GetInt(prefix + "MinPitch", DefaultMinPitch),
                PlayerPrefs.GetInt(prefix + "MaxPitch", HighestPitch));
        }

        internal void ApplyPitchLimits(int minimum, int maximum)
        {
            minPitch = Mathf.Clamp(minimum, LowestPitch, HighestPitch);
            maxPitch = Mathf.Clamp(maximum, minPitch, HighestPitch);
            topDownPitch = Mathf.Clamp(topDownPitch, minPitch, maxPitch);
        }

        internal void SavePitchLimits(string prefix = PitchPrefs)
        {
            PlayerPrefs.SetInt(prefix + "MinPitch", minPitch);
            PlayerPrefs.SetInt(prefix + "MaxPitch", maxPitch);
            PlayerPrefs.Save();
            pitchLimitsDirty = false;
        }

        internal void DrawCameraSettings()
        {
            if (FreeMode) DrawTake();
            else DrawFollowSettings();
            var sceneCamera=view ? view : GetComponent<Camera>();
            if(sceneCamera)
            {
                var meshView=SceneMeshView.For(sceneCamera);
                int choice=GUI.Toolbar(new Rect(15,265,310,25),(int)meshView.Current,SceneModeSwitch.MeshModes);
                if(choice!=(int)meshView.Current) meshView.SetMode((SceneMeshView.Mode)choice);
            }
        }

        void DrawFollowSettings()
        {
            var panel=new Rect(0,44,340,146);
            float height=OrbitMode?orbitDistance*(.5f+.5f*heightScale)*Mathf.Sin(orbitPitch*Mathf.Deg2Rad):TopDownDistance*Mathf.Sin(topDownPitch*Mathf.Deg2Rad);
            GUI.Label(new Rect(15,46,175,24),FirstPersonMode?"Камера на уровне глаз":CloseView?"Дистанция камеры: "+ThirdPersonDistance.ToString("0.0")+" м":"Высота камеры: "+height.ToString("0.0")+" м");
            bool cameraControlsEnabled=GUI.enabled; GUI.enabled=cameraControlsEnabled && !CloseView && !FirstPersonMode;
            float scale = GUI.HorizontalSlider(new Rect(190,52,135,18),heightScale,.2f,MaxHeightScale);
            if (GUI.enabled) SetHeightScale(scale);
            GUI.enabled = cameraControlsEnabled && OverheadView;
            GUI.Label(new Rect(15,73,150,22), $"Наклон от {minPitch}°");
            GUI.Label(new Rect(175,73,150,22), $"Наклон до {maxPitch}°");
            int minimum = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(15,98,150,18), minPitch, LowestPitch, HighestPitch));
            int maximum = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(175,98,150,18), maxPitch, LowestPitch, HighestPitch));
            minimum = Mathf.Min(minimum, maxPitch);
            maximum = Mathf.Max(maximum, minPitch);
            if (GUI.enabled && (minimum != minPitch || maximum != maxPitch))
            {
                ApplyPitchLimits(minimum, maximum);
                pitchLimitsDirty = true;
            }
            GUI.enabled=cameraControlsEnabled;
            if(GUI.Button(new Rect(panel.x+15,panel.y+77,150,30),OrbitMode?"Вокруг: ВКЛ":"Вокруг: ВЫКЛ"))
                SetOrbitMode(!OrbitMode);
            bool oldEnabled=GUI.enabled; GUI.enabled=oldEnabled && !OrbitMode && !CloseView && !FirstPersonMode;
            if(GUI.Button(new Rect(panel.x+175,panel.y+77,150,30),PerspectiveTopDown?"Перспектива":"Ортография"))
                SetTopDownPerspective(!PerspectiveTopDown);
            GUI.enabled=oldEnabled;
            bool onFoot = Driver && !Driver.vehicle && Driver.walker && Driver.walker.Gun;
            GUI.Label(new Rect(panel.x+15,panel.y+113,310,24),GamepadControls.Connected ? "Правый стик — обзор · R3 — режим" : OverheadView ? (onFoot ? ArmedHint : OverheadHint) : "Мышь — обзор · Alt — курсор");
            GUI.enabled=cameraControlsEnabled;
            var freePanel=new Rect(5,185,320,44);
            GUI.enabled=cameraControlsEnabled;
            if(GUI.Button(new Rect(15,freePanel.y+7,150,30),ThirdPersonMode?"3-е лицо: ВКЛ":"3-е лицо: ВЫКЛ"))
                SetThirdPersonMode(!ThirdPersonMode);
            SetFirstPersonMode(GUI.Toggle(new Rect(15,300,160,26), FirstPersonMode, "Вид от первого лица"));
            if (GUI.Button(new Rect(175,298,150,29),"Анимации камеры")) SetFreeMode(true);
            GUI.enabled=cameraControlsEnabled;
            if(GUI.Button(new Rect(175,freePanel.y+7,150,30),"Свободная камера · F")) SetFreeMode(true);
            GUI.Label(new Rect(15,224,310,22),"Покачивание в покое · "+idleSwayPercent+"%");
            idleSwayPercent=Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(15,248,310,16),idleSwayPercent,0,100));
        }
    }
}
