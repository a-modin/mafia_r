using UnityEngine;
using Key = UnityEngine.InputSystem.Key;
namespace Driving
{
    public sealed class VehicleInput : MonoBehaviour
    {
        public VehicleController vehicle;
        public VehicleController[] vehicles;
        public WalkingPlayer walker;
        internal HolidayOutfit Holiday { get; private set; }
        internal BoxingOpponent opponent;
        internal CarFirePreview firePreview;
        public bool startOnFoot;
        public bool ejectOnFrontalImpact = false;
        [Tooltip("Keep the walking player's saved scene position instead of starting beside the fire-preview car.")]
        public bool useSceneWalkingSpawn;
        [Tooltip("Try the supplied Mixamo car entry; disable to compare with the previous motion.")]
        public bool useImportedCarEntry = true;
        public float Throttle {get;private set;}
        public float Steering {get;private set;}
        public bool Handbrake {get;private set;}
        public string Hint {get;private set;}
        public bool IsTransitioning => accessCar || busMotion != null;
        public VehicleController TransitionVehicle=>accessCar;
        VehicleController accessCar;
        BusStairMotion busMotion;
        VehicleInteractions accessPanels;
        int accessDoor,accessPhase;
        bool accessEntering, enteringOpenDoor, accessDoorMissing;
        bool seatLoadApplied;
        AudioSource seatAudio;
        float accessTime;
        bool DriverAtSeat => accessEntering && accessPhase == 1;
        VehicleController ControlledCar => vehicle ? vehicle : (DriverAtSeat ? accessCar : null);
        bool animatedEntry, accessTrafficWasEnabled, entryControllerWasEnabled;
        Vector3 entryOriginalPosition, exitLandingLocal;
        Quaternion entryOriginalRotation, entryDoorRotation;
        const float EntryPlaybackSpeed=6f;
        float entryFrameRate, entryDuration, previousAnimatorSpeed;
        Vector3 entryStartLocal,entryEndLocal,entrySeatLocal;
        Quaternion entryFacingLocal;
        EntryFootLift entryFootLift;
        SedanEntryMotion sedanEntry;
        MixamoCarEntry importedEntry;
        BlenderExitPlayback exitPlayback;
        void Awake()
        {
            if (gameObject.scene.path is SceneModeSwitch.CourtyardPath or SceneModeSwitch.SparringPath
                or SceneModeSwitch.GamePath or SceneModeSwitch.DamagePath)
                VehicleAudio.PrepareImpactSounds();
            if (vehicle) VehicleAntenna.Install(vehicle, primary: true);
            Vector3 customSpawn = default;
            bool hasCustomSpawn = gameObject.scene.path == SceneModeSwitch.GamePath &&
                CourtyardObjectEditor.TryLoadStartPoint(out customSpawn);
            // A scene or layout spawn can start the walker without adding the fire demo cars.
            bool createPreview = startOnFoot;
            if (hasCustomSpawn || useSceneWalkingSpawn) startOnFoot = true;
            if (!startOnFoot || !walker || !vehicle) return;
            var firstCar = vehicle;
            firstCar.ParkWithCurrentSteering();
            vehicle = null;
            var spawn = walker.transform.position;
            var facing = walker.transform.rotation;
            if (createPreview && gameObject.scene.path == SceneModeSwitch.GamePath)
            {
                var previewSpawn = CarFirePreview.Place(vehicles, firstCar, walker, out firePreview, out var neighbour);
                if (useSceneWalkingSpawn) walker.transform.rotation = facing;
                else spawn = previewSpawn;
                if (firePreview)
                {
                    System.Array.Resize(ref vehicles, vehicles.Length + 2);
                    vehicles[vehicles.Length - 2] = firePreview.GetComponent<VehicleController>();
                    vehicles[vehicles.Length - 1] = neighbour;
                }
            }
            walker.SetWalking(true, hasCustomSpawn ? customSpawn : spawn);
            SetView(walker.transform, null);
            UpdateAudio();
        }

        internal void StartBesideKiosk(Transform kiosk)
        {
            if (!firePreview || !startOnFoot || !useSceneWalkingSpawn || !walker || !walker.IsWalking || vehicle) return;
            Physics.SyncTransforms();
            foreach (float offset in new[] { 0f, .85f, -.85f, 1.65f, -1.65f })
            {
                var point = kiosk.TransformPoint(new Vector3(offset, 0f, 2.45f));
                if (!Physics.Raycast(point + Vector3.up * 1.6f, Vector3.down, out var floor, 3f,
                        ~0, QueryTriggerInteraction.Ignore) || floor.normal.y < .6f) continue;
                var spawn = floor.point + Vector3.up * .05f;
                var obstacles = Physics.OverlapCapsule(spawn + Vector3.up * .34f, spawn + Vector3.up * 1.48f,
                    .29f, ~0, QueryTriggerInteraction.Ignore);
                if (System.Array.Exists(obstacles, c => !c.transform.IsChildOf(walker.transform))) continue;
                walker.SetWalking(true, spawn);
                var facing = kiosk.TransformPoint(Vector3.forward) - spawn;
                walker.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, Vector3.up));
                return;
            }
        }

        void Start()
        {
            if (walker && walker.animator && walker.animator.isHuman && gameObject.scene.path == SceneModeSwitch.CourtyardPath)
            {
                Holiday = walker.gameObject.AddComponent<HolidayOutfit>();
                Holiday.enabled = false;
            }
            if (walker && walker.TryGetComponent<FootstepAudio>(out var steps)) steps.UsePlayerRange();
            if (walker && walker.animator && walker.animator.isHuman) CarAccessClips.Preload();
            if (!startOnFoot && vehicle && walker) Enter(vehicle);
        }

        void Update()
        {
            if(SceneModeSwitch.IsPaused) return;
            if (walker && !walker.Arena)
            {
                opponent = BoxingOpponent.Nearest(this);
                walker.Opponent = opponent;
            }
            if(IsTransitioning)
            {
                AdvanceBoardingInput(Time.deltaTime, GamepadControls.Current,
                    Application.isFocused && !TopDownCamera.FreeCameraActive);
                return;
            }
            if(TopDownCamera.FreeCameraActive) { if(vehicle) vehicle.SetInput(0,0,true); return; }
            var pad=GamepadControls.Current;
            if(DesktopInput.Pressed(Key.E)||pad.EnterPressed)
            {
                if(vehicle) BeginExitVehicle(); else BeginEnterNearestVehicle();
                return;
            }
            if(!vehicle) return;
            if(DesktopInput.Pressed(Key.Tab)||pad.NextCarPressed) SwitchVehicle();
            HandleDrivingInput(pad);
        }

        internal void HandleDrivingInput(GamepadControls.Frame pad)
        {
            const float pedalThreshold = .05f;
            float previousThrottle = Throttle;
            bool keyboardSteering = ReadDrivingInput(pad);
            var panels=vehicle.GetComponent<VehicleInteractions>();
            bool pressedDrivePedal = (Throttle > pedalThreshold && previousThrottle <= pedalThreshold) ||
                (Throttle < -pedalThreshold && previousThrottle >= -pedalThreshold);
            if (pressedDrivePedal && !vehicle.EngineRunning)
            {
                if (panels) panels.StartEngineWithHeadlights();
                else if (vehicle.TryGetComponent<ArticulatedBus>(out _)) vehicle.BeginIgnition();
                else vehicle.SetEngineRunning(true);
            }
            if(panels)
            {
                if(pad.LightsPressed) panels.CycleHeadlights();
                if(pad.HazardsPressed) panels.SetHazards(!panels.HazardsEnabled);
                if(pad.EnginePressed) panels.ToggleEngine();
                if(pad.CloseAllPressed) panels.CloseAll();
            }
            if(DesktopInput.Pressed(Key.R)||pad.ResetPressed) { vehicle.ResetVehicle(); return; }
            vehicle.SetInput(Throttle,Steering,Handbrake,keyboardSteering,serviceBrake);
        }
        float serviceBrake;
        bool ReadDrivingInput(GamepadControls.Frame pad)
        {
            var drive = DrivingControls(pad);
            Throttle = drive.throttle;
            Steering = drive.steering;
            Handbrake = drive.handbrake;
            serviceBrake = drive.brake;
            return drive.digital;
        }

        internal static (float throttle, float steering, bool handbrake, bool digital, float brake)
            DrivingControls(GamepadControls.Frame pad)
        {
            bool gas = DesktopInput.Held(Key.W) || DesktopInput.Held(Key.UpArrow);
            bool brake = DesktopInput.Held(Key.S) || DesktopInput.Held(Key.DownArrow);
            float steering = (DesktopInput.Held(Key.D) || DesktopInput.Held(Key.RightArrow) ? 1f : 0f)
                - (DesktopInput.Held(Key.A) || DesktopInput.Held(Key.LeftArrow) ? 1f : 0f);
            return (gas ? 1f : brake ? -1f : pad.Throttle,
                steering == 0 ? pad.Move.x : steering, DesktopInput.Held(Key.Space) || pad.Handbrake,
                steering != 0 || pad.Move.x == 0, gas && brake ? 1f : pad.Brake);
        }

        internal void AdvanceBoardingInput(float deltaTime, GamepadControls.Frame pad, bool controlsActive = true)
        {
            bool entering = accessEntering;
            var car = accessCar;
            bool wantsToWalk = controlsActive &&
                (pad.Move.sqrMagnitude > .01f || (walker && walker.WalkInput.sqrMagnitude > 0f));
            AdvanceDoorTransition(deltaTime, wantsToWalk);
            if (!entering || !car || (!DriverAtSeat && vehicle != car)) return;
            if (!controlsActive)
            {
                car.ParkWithCurrentSteering();
                return;
            }
            // Remember held drive pedals even with the ignition off. Starting by pedal
            // still requires a fresh press once normal driving input resumes.
            bool keyboardSteering = ReadDrivingInput(pad);
            if (car.EngineRunning)
                car.SetInput(Throttle,Steering,Handbrake,keyboardSteering,serviceBrake);
            else
                car.ParkWithCurrentSteering();
        }
        public bool ExitVehicle()
        {
            if(!FindExitPosition(out var position)) return false;
            CompleteExit(position);
            return true;
        }
        internal void EjectDriver(Vector3 velocity)
        {
            if (!ejectOnFrontalImpact) return;
            if (!vehicle || IsTransitioning || !walker || walker.transform.parent != vehicle.transform ||
                !walker.animator || !walker.animator.isHuman || !WalkerRagdoll.HasSkeleton(walker.animator)) return;

            var car = vehicle;
            car.ParkWithCurrentSteering();
            vehicle = null;
            Throttle = Steering = serviceBrake = 0f;
            Handbrake = false;
            if (car.TryGetComponent<VehicleDamage>(out var damage)) damage.BreakWindshield(velocity.magnitude);
            walker.EjectFrom(car, velocity);
            SetView(walker.CurrentRagdoll.Pelvis, null);
            Hint = "";
            UpdateAudio();
        }

        void CompleteExit(Vector3 position)
        {
            var previous=vehicle; previous.ParkWithCurrentSteering(); vehicle=null;
            walker.SetWalking(true,position); SetView(walker.transform,null);
            var traffic=previous.GetComponent<TrafficDriver>(); if(traffic) traffic.enabled=true;
            Hint="WASD — ходьба · Shift — бег · E рядом с машиной — сесть"; UpdateAudio();
        }
        bool FindExitPosition(out Vector3 position)
        {
            position=Vector3.zero;
            if(!vehicle||!walker) return false;
            if(vehicle.SpeedKph>5f) { Hint="Остановись, чтобы выйти"; return false; }
            if (vehicle.TryGetComponent<IkarusEquipment>(out var doors))
            {
                var point = vehicle.transform.TransformPoint(BusStairMotion.LandingX, 0, doors.FrontDoorCentre.z);
                if (FindGroundBesideCar(vehicle, point, out position)) return true;
                Hint = "Освободи место у передней двери автобуса";
                return false;
            }
            Vector3[] directions={-vehicle.transform.right,vehicle.transform.right,-vehicle.transform.forward,vehicle.transform.forward};
            foreach(var direction in directions)
            {
                position=vehicle.transform.position+direction*(Mathf.Abs(Vector3.Dot(direction,vehicle.transform.forward))>0.5f?3.5f:1.8f);
                if (!FindGroundBesideCar(vehicle, position, out position)) continue;
                return true;
            }
            Hint="Для выхода нужно свободное место рядом"; return false;
        }
        static bool FindGroundBesideCar(VehicleController car, Vector3 point, out Vector3 position)
        {
            position = point;
            if (!Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var floor, 6f, ~0, QueryTriggerInteraction.Ignore)
                || floor.normal.y < .6f || floor.point.y > car.transform.position.y + .2f) return false;
            position = floor.point + Vector3.up * .04f;
            return !Physics.CheckCapsule(position + Vector3.up * .35f, position + Vector3.up * 1.45f, .31f, ~0, QueryTriggerInteraction.Ignore);
        }
        public bool EnterNearestVehicle()
        {
            if(IsTransitioning||vehicle||!walker||vehicles==null) return false;
            var nearest=NearestVehicle();
            if(!nearest) { ShowEntryHint(); return false; }
            if (nearest.TryGetComponent<IkarusEquipment>(out var doors)) return BeginBusAccess(nearest, doors, true, walker.transform.position);
            Enter(nearest); return true;
        }
        void ShowEntryHint()
        {
            Hint = "Подойди к остановившейся машине и нажми E";
            if (vehicles == null) return;
            foreach (var car in vehicles)
                if (car && car.gameObject.activeInHierarchy && car.TryGetComponent<ArticulatedBus>(out var bus)
                    && bus.BodyDistance(walker.transform.position) < 3.2f)
                {
                    Hint = "Подойди к передней двери автобуса";
                    return;
                }
        }
        static bool UnsafeToBoard(VehicleController car) =>
            car.TryGetComponent<VehicleDamage>(out var damage) && (damage.HasExploded || damage.BurningPercent > 0f);

        internal VehicleController NearestVehicle()
        {
            if(!walker||walker.IsFallen||walker.ControlsLocked||vehicles==null) return null;
            const float range = 3.2f;
            var point = walker.transform.position;
            VehicleController nearest = null, wrongSide = null;
            float best = float.PositiveInfinity, fallback = range;
            foreach (var car in vehicles)
            {
                if (!car || !car.gameObject.activeInHierarchy || car.SpeedKph > 5f || UnsafeToBoard(car)) continue;
                bool isBus = car.TryGetComponent<IkarusEquipment>(out var doors);
                float distance = isBus ? doors.FrontDoorDistance(point) : Vector3.Distance(car.transform.position, point);
                if (distance >= range) continue;
                if (!isBus && car.TryGetComponent<VehicleInteractions>(out var panels))
                {
                    // A passenger-side car must not mask a reachable driver's door.
                    if (panels.AccessDoor(point) != 0)
                    {
                        if (distance < fallback) { wrongSide = car; fallback = distance; }
                        continue;
                    }
                    // Compare the door with the bus entrance, not the car's centre.
                    if (panels.panels.Length > 0 && panels.panels[0])
                    {
                        var offset = panels.panels[0].position - point;
                        distance = new Vector2(offset.x, offset.z).magnitude;
                    }
                }
                if (distance < best) { nearest = car; best = distance; }
            }
            return nearest ? nearest : wrongSide;
        }
        public bool BeginExitVehicle()
        {
            if(IsTransitioning || !FindExitPosition(out var position)) return false;
            var panels=vehicle.GetComponent<VehicleInteractions>();
            if (panels && panels.ikarus) return BeginBusAccess(vehicle, panels.ikarus, false, position);
            if (!panels)
            {
                CompleteExit(position);
                return true;
            }
            exitLandingLocal = vehicle.transform.InverseTransformPoint(position);
            BeginAccess(vehicle,panels,false,position); return true;
        }
        public bool BeginEnterNearestVehicle()
        {
            if(IsTransitioning || vehicle || !walker) return false;
            var nearest=NearestVehicle();
            if(!nearest) { ShowEntryHint(); return false; }
            if (nearest.TryGetComponent<IkarusEquipment>(out var doors)) return BeginBusAccess(nearest, doors, true, walker.transform.position);
            var panels=nearest.GetComponent<VehicleInteractions>();
            if(!panels) { PressDriverSeat(nearest); Enter(nearest); return true; }
            if(panels.AccessDoor(walker.transform.position)!=0) { Hint="Подойди к левой передней двери"; return false; }
            BeginAccess(nearest,panels,true,walker.transform.position); return true;
        }
        bool BeginBusAccess(VehicleController car, IkarusEquipment doors, bool entering, Vector3 landing)
        {
            accessCar = car;
            accessPanels = car.GetComponent<VehicleInteractions>();
            accessEntering = entering;
            accessDoor = accessPhase = 0;
            car.ParkWithCurrentSteering();
            busMotion = new BusStairMotion(walker, doors, entering, landing);
            doors.SetDoor(0, true);
            Hint = entering ? "Садимся в автобус…" : "Выходим из автобуса…";
            return true;
        }

        void BeginAccess(VehicleController car,VehicleInteractions panels,bool entering,Vector3 position)
        {
            accessCar=car; accessPanels=panels; accessEntering=entering;
            accessDoor=panels.AccessDoor(position); accessTime=0; accessPhase=0;
            seatLoadApplied=false;
            accessDoorMissing = panels.IsDoorDetached(accessDoor);
            enteringOpenDoor = entering && (panels.IsPanelOpen(accessDoor) || accessDoorMissing);
            if (enteringOpenDoor && panels.panels[accessDoor])
            {
                // Hand targets and clip offsets are authored relative to the closed hinge.
                var door = panels.panels[accessDoor];
                entryDoorRotation = door.localRotation;
                door.localRotation = panels.ClosedPanelRotation(accessDoor);
                try { animatedEntry = StartAnimatedEntry(car,panels); }
                finally { door.localRotation = entryDoorRotation; }
                if (animatedEntry && !accessDoorMissing) panels.TrackAnimatedPanel(accessDoor, 1f);
                if (!animatedEntry) accessTime = .4f;
            }
            else animatedEntry=entering && StartAnimatedEntry(car,panels);
            if (!entering && accessDoor == 0 && (panels.useZhiguliDrivingPose || panels.useSedanEntryMotion) && walker.animator && walker.animator.isHuman)
                exitPlayback = BlenderExitPlayback.Begin(walker,car.transform,panels);
            if (!animatedEntry && exitPlayback == null && accessDoorMissing)
            {
                if (entering) { PressDriverSeat(car); Enter(car); }
                else CompleteExit(position);
                CancelAccess();
                return;
            }
            if(!animatedEntry && exitPlayback == null) panels.SetPanelOpen(accessDoor,true);
            car.ParkWithCurrentSteering();
            Hint=enteringOpenDoor ? "Садимся…" : entering ? "Открываем дверь…" : "Выходим из машины…";
        }
        bool StartAnimatedEntry(VehicleController car,VehicleInteractions panels)
        {
            if(!walker || !walker.animator || !walker.animator.runtimeAnimatorController ||
               accessDoor>=panels.panels.Length || !panels.panels[accessDoor]) return false;
            bool sedan=panels.useSedanEntryMotion && walker.animator.isHuman;
            bool imported=useImportedCarEntry && walker.animator.isHuman && walker.animator.GetBoneTransform(HumanBodyBones.Hips) &&
                walker.animator.HasState(0,Animator.StringToHash(MixamoCarEntry.State));
            if(!imported && !sedan && !PrepareRecordedEntry(car,panels)) return false;
            var traffic=car.GetComponent<TrafficDriver>();
            accessTrafficWasEnabled=traffic && traffic.enabled;
            if(traffic) traffic.enabled=false;
            walker.SetControlsLocked(true);
            // Entry measures the hips and hands before PistolController's next Update.
            if (walker.Gun) walker.Gun.Pistol?.ReleasePose();
            entryOriginalPosition=walker.transform.position; entryOriginalRotation=walker.transform.rotation;
            entryControllerWasEnabled=walker.controller && walker.controller.enabled;
            if(entryControllerWasEnabled) walker.controller.enabled=false;
            previousAnimatorSpeed=walker.animator.speed;
            walker.animator.SetBool("Running",false);
            if (!enteringOpenDoor) panels.SetPanelProgress(accessDoor,0);
            if(imported)
            {
                importedEntry=walker.animator.GetComponent<MixamoCarEntry>();
                if(!importedEntry) importedEntry=walker.animator.gameObject.AddComponent<MixamoCarEntry>();
                if(!importedEntry.Begin(car.transform,panels.panels[accessDoor],walker,panels.driverSeatOffset,
                    panels.useZhiguliDrivingPose, enteringOpenDoor, accessDoorMissing))
                {
                    importedEntry=null;
                    animatedEntry=true;
                    CancelAccess();
                    return false;
                }
            }
            else if(sedan)
            {
                sedanEntry=walker.animator.GetComponent<SedanEntryMotion>();
                if(!sedanEntry) sedanEntry=walker.animator.gameObject.AddComponent<SedanEntryMotion>();
                sedanEntry.Begin(car.transform,panels.panels[accessDoor],walker,panels.driverSeatOffset,enteringOpenDoor,accessDoorMissing);
            }
            else
            {
                PlaceWalker(car.transform.TransformPoint(entryStartLocal),car.transform.rotation*entryFacingLocal);
                walker.animator.SetFloat("Speed",0);
                entryFootLift=walker.animator.GetComponent<EntryFootLift>();
                if(!entryFootLift) entryFootLift=walker.animator.gameObject.AddComponent<EntryFootLift>();
                entryFootLift.Weight=0f;
                walker.animator.speed=EntryPlaybackSpeed;
                if (enteringOpenDoor) accessTime = 50f / entryFrameRate;
                walker.animator.Play("EnterCarTest",0,accessTime/entryDuration);
            }
            SetView(car.transform,car.body,true);
            return true;
        }
        bool PrepareRecordedEntry(VehicleController car,VehicleInteractions panels)
        {
            if(!walker.animator.HasState(0,Animator.StringToHash("EnterCarTest"))) return false;
            AnimationClip clip=null;
            foreach(var candidate in walker.animator.runtimeAnimatorController.animationClips)
                if(candidate && candidate.name=="car") { clip=candidate; break; }
            if(!clip || clip.frameRate<=0) return false;
            entryFrameRate=clip.frameRate; entryDuration=clip.length;
            var side=accessDoor==0?-1f:1f;
            var doorLocal=car.transform.InverseTransformPoint(panels.panels[accessDoor].position);
            var ground=car.transform.InverseTransformPoint(walker.transform.position).y;
            entryEndLocal=new Vector3(doorLocal.x+side*.14f,ground,doorLocal.z-1.12f);
            entryStartLocal=entryEndLocal+Vector3.right*side*.3f;
            entrySeatLocal=new Vector3(side*.4f,ground-.3f,doorLocal.z-.65f);
            entryFacingLocal=Quaternion.LookRotation(Vector3.right*-side,Vector3.up);
            return true;
        }
        void PlaceWalker(Vector3 position,Quaternion rotation)
        {
            var controller=walker.controller;
            bool enabled=controller && controller.enabled;
            if(enabled) controller.enabled=false;
            walker.transform.SetPositionAndRotation(position,rotation);
            if(enabled) controller.enabled=true;
        }
        void ApplyEntryDoor(float opening, bool fromClip = false)
        {
            if (accessDoorMissing) return;
            if (enteringOpenDoor)
            {
                // Preserve the angle left by physics or by the previous exit.
                // The Blender clip supplies an angle, the other tracks use eased travel.
                float fraction = fromClip ? Mathf.Clamp01(opening) : Mathf.SmoothStep(0f, 1f, opening);
                accessPanels.panels[accessDoor].localRotation = Quaternion.Slerp(
                    accessPanels.ClosedPanelRotation(accessDoor), entryDoorRotation, fraction);
                accessPanels.TrackAnimatedPanel(accessDoor, fraction);
            }
            else if (fromClip) accessPanels.TrackAnimatedPanel(accessDoor, opening);
            else accessPanels.SetPanelProgress(accessDoor, opening);
        }

        void AdvanceAnimatedEntry()
        {
            if(!walker || !walker.animator) { CancelAccess(); return; }
            if(importedEntry)
            {
                float opening = importedEntry.Sample(accessTime);
                ApplyEntryDoor(opening, importedEntry.DirectPlayback);
                if(!seatLoadApplied && importedEntry.SeatContact)
                {
                    PressDriverSeat(accessCar);
                    seatLoadApplied=true;
                }
                if(accessPhase==0 && importedEntry.Seated) accessPhase=1;
                if(importedEntry.Finished) FinishAnimatedEntry();
                return;
            }
            if(sedanEntry)
            {
                ApplyEntryDoor(sedanEntry.Sample(accessTime));
                if(accessPhase==0 && sedanEntry.Seated) { PressDriverSeat(accessCar); accessPhase=1; }
                if(sedanEntry.Finished) FinishAnimatedEntry();
                return;
            }
            float frame=accessTime*entryFrameRate;
            if(accessPhase==0 && EntryTimeline.Seat(frame)>=.5f)
            {
                PressDriverSeat(accessCar);
                accessPhase=1;
            }
            if(entryFootLift) entryFootLift.Weight=EntryTimeline.FootLift(frame);
            var local=Vector3.Lerp(entryStartLocal,entryEndLocal,EntryTimeline.Approach(frame));
            local=Vector3.Lerp(local,entrySeatLocal,EntryTimeline.Seat(frame));
            var facing=Quaternion.Slerp(entryFacingLocal,Quaternion.identity,EntryTimeline.Turn(frame));
            PlaceWalker(accessCar.transform.TransformPoint(local),accessCar.transform.rotation*facing);
            ApplyEntryDoor(EntryTimeline.Door(frame));
            if(accessTime>=entryDuration || (accessDoorMissing && EntryTimeline.Seat(frame)>=1f))
                FinishAnimatedEntry();
        }
        void FinishAnimatedEntry()
        {
            var car=accessCar;
            accessPanels.SetPanelProgress(accessDoor,0); accessPanels.ReleasePanel(accessDoor);
            if(entryFootLift) entryFootLift.Weight=0f;
            walker.animator.speed=previousAnimatorSpeed;
            animatedEntry=false;
            Enter(car); CancelAccess();
        }
        public void AdvanceDoorTransition(float deltaTime) => AdvanceDoorTransition(deltaTime, false);

        internal void AdvanceDoorTransition(float deltaTime, bool wantsToWalk)
        {
            if(!accessCar || !accessPanels || (walker && walker.IsFallen)) { CancelAccess(); return; }
            if (accessEntering && vehicle != accessCar && UnsafeToBoard(accessCar))
            {
                Hint = "В горящую или сгоревшую машину сесть нельзя";
                CancelAccess();
                return;
            }
            if (!DriverAtSeat || !accessCar.EngineRunning)
            {
                accessCar.ParkWithCurrentSteering();
                if(accessCar.SpeedKph>5f) { Hint="Остановись, чтобы открыть дверь"; CancelAccess(); return; }
            }
            if (busMotion != null)
            {
                bool wasOnStairs = busMotion.OnStairs;
                if (busMotion.Advance(deltaTime))
                {
                    // A car or a pedestrian may have moved into the landing meanwhile.
                    Vector3 landing = default;
                    if (!accessEntering && !FindExitPosition(out landing)) { CancelAccess(); return; }
                    busMotion.Stop(true);
                    busMotion = null;
                    if (accessEntering) Enter(accessCar);
                    else CompleteExit(landing);
                    CancelAccess();
                }
                else if (busMotion.Cancelled)
                {
                    CancelAccess();
                    Hint = accessEntering ? "Подойди к передней двери автобуса" : "";
                }
                else if (!accessEntering && !wasOnStairs && busMotion.OnStairs)
                    SetView(walker.transform, null);
                return;
            }
            if (accessEntering && wantsToWalk && !DriverAtSeat && !seatLoadApplied &&
                (enteringOpenDoor || accessPanels.IsPanelOpen(accessDoor)) && TryWalkAwayFromEntry())
                return;
            accessTime+=deltaTime*(accessEntering && !sedanEntry && !importedEntry ? EntryPlaybackSpeed : 1f);
            if (exitPlayback != null)
            {
                bool finished = exitPlayback.Sample(accessTime);
                bool skipClosing = wantsToWalk && exitPlayback.CanLeaveDoorOpen(accessTime);
                if (finished || skipClosing)
                {
                    var hip = exitPlayback.HipPosition;
                    if (FindGroundBesideCar(accessCar, hip, out var landing) ||
                        ((skipClosing || accessDoorMissing) && FindGroundBesideCar(accessCar, accessCar.transform.TransformPoint(exitLandingLocal), out landing)))
                    {
                        var facing = WalkingFacing();
                        exitPlayback = null;
                        walker.transform.rotation = facing;
                        CompleteExit(landing);
                        // Direct clip sampling also writes local translations that Humanoid idle does not key.
                        walker.animator.Rebind();
                        walker.animator.Play("Idle",0,0f);
                        walker.animator.Update(0f);
                    }
                    else if (!finished) return; // Keep sampling until there is room for the walking capsule.
                    else Hint="Для выхода нужно свободное место рядом";
                    CancelAccess(leaveDoorOpen: skipClosing);
                }
                return;
            }
            if(animatedEntry) { AdvanceAnimatedEntry(); return; }
            if(accessEntering)
            {
                float opening=Mathf.Min(accessTime/.35f,(1f-accessTime)/.35f);
                ApplyEntryDoor(opening);
                if(accessPhase==0 && accessTime>=.4f)
                {
                    if(!walker || Vector3.Distance(walker.transform.position,accessCar.transform.position)>3.2f) { CancelAccess(); return; }
                    PressDriverSeat(accessCar);
                    Enter(accessCar); accessPhase=1;
                }
                if(accessTime>=1f) CancelAccess();
                return;
            }
            if(accessPhase==0 && accessTime>=.4f)
            {
                if(!ExitVehicle()) { CancelAccess(); return; }
                accessCar.ParkWithCurrentSteering(); accessPhase=1; accessTime=0;
            }
            if (accessPhase >= 1 && wantsToWalk)
            {
                CancelAccess(leaveDoorOpen: true);
                return;
            }
            else if(accessPhase==1 && accessTime>=.25f)
            {
                accessPanels.SetPanelOpen(accessDoor,false); accessPhase=2; accessTime=0;
            }
            else if(accessPhase==2 && accessTime>=.35f) CancelAccess();
        }
        Quaternion WalkingFacing()
        {
            var left = walker.animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var right = walker.animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            return Quaternion.LookRotation(Vector3.Cross(right.position - left.position, Vector3.up));
        }

        bool TryWalkAwayFromEntry()
        {
            if (animatedEntry && walker && walker.animator && walker.animator.isHuman)
            {
                // In the Blender clip the actor root is on the hinge. Use the visible
                // hips to resume walking, and commit to boarding once past the sill.
                var hips = walker.animator.GetBoneTransform(HumanBodyBones.Hips);
                var door = accessPanels.panels[accessDoor];
                if (hips && door)
                {
                    var outward = -accessCar.transform.right;
                    float outside = Vector3.Dot(hips.position - door.position, outward);
                    // The right foot crosses the sill before the hips do.
                    var foot = walker.animator.GetBoneTransform(HumanBodyBones.RightFoot);
                    if (outside < 0f || (foot && Vector3.Dot(foot.position - door.position, outward) <= 0f))
                        return false;
                    float clearance = walker.controller ? walker.controller.radius + walker.controller.skinWidth : .4f;
                    var point = hips.position + outward * Mathf.Max(0f, clearance + .1f - outside);
                    if (FindGroundBesideCar(accessCar, point, out var landing))
                        entryOriginalPosition = landing;
                    entryOriginalRotation = WalkingFacing();
                }
            }
            CancelAccess(leaveDoorOpen: true);
            Hint = "";
            return true;
        }

        void PressDriverSeat(VehicleController car)
        {
            var seat=car.transform.TransformPoint(new Vector3(-.56f,.35f,.25f));
            if(Application.isPlaying)
            {
                if(!seatAudio)
                {
                    seatAudio=VehicleInteractions.CreateSpatialAudio(car.transform, "Driver seat audio");
                    seatAudio.clip=Resources.Load<AudioClip>("VAZ2107Seat");
                    seatAudio.volume=.224f;
                }
                seatAudio.transform.SetParent(car.transform,false);
                seatAudio.transform.position=seat;
                if(seatAudio.clip) seatAudio.PlayOutside();
            }
            if(!car.body) return;
            // A parked preview can be kinematic until someone boards it. Wake it
            // at seat contact so the impulse is not lost until Enter finishes.
            if(car.body.isKinematic) car.body.isKinematic=false;
            car.body.WakeUp();
            car.body.AddForceAtPosition(-car.transform.up * (car.body.mass * .52f),seat,ForceMode.Impulse);
        }
        void LateUpdate() => busMotion?.ApplyPose();

        void CancelAccess(bool leaveDoorOpen = false)
        {
            if (busMotion != null)
            {
                busMotion.Stop(false);
                if (!accessEntering && busMotion.OnStairs && walker && !walker.IsFallen && vehicle)
                {
                    walker.SitIn(vehicle, null);
                    SetView(vehicle.transform, vehicle.body);
                }
                busMotion = null;
            }
            if (exitPlayback != null)
            {
                exitPlayback.RestoreSeat();
                exitPlayback = null;
            }
            if(importedEntry) { importedEntry.StopMotion(leaveDoorOpen); importedEntry=null; }
            if(sedanEntry) { sedanEntry.StopMotion(); sedanEntry=null; }
            if(entryFootLift) entryFootLift.Weight=0f;
            if(accessPanels)
            {
                if (leaveDoorOpen) accessPanels.LeaveDoorOpen(accessDoor, walker);
                else
                {
                    accessPanels.SetPanelOpen(accessDoor,false);
                    accessPanels.ReleasePanel(accessDoor);
                }
            }
            if(animatedEntry)
            {
                if(walker)
                {
                    PlaceWalker(entryOriginalPosition,entryOriginalRotation);
                    if(walker.controller && entryControllerWasEnabled) walker.controller.enabled=true;
                    walker.SetControlsLocked(false);
                    if(walker.animator)
                    {
                        walker.animator.speed=previousAnimatorSpeed;
                        walker.animator.Play("Idle",0,0f);
                        if (leaveDoorOpen)
                        {
                            // Apply the standing pose even if the boarding camera has culled the walker.
                            var animator = walker.animator;
                            var mode = animator.cullingMode;
                            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                            try { animator.Update(0f); }
                            finally { animator.cullingMode = mode; }
                        }
                    }
                    SetView(walker.transform,null);
                }
                if(accessCar) { var traffic=accessCar.GetComponent<TrafficDriver>(); if(traffic) traffic.enabled=accessTrafficWasEnabled; }
            }
            bool readyToDrive=accessEntering && vehicle && vehicle==accessCar;
            seatLoadApplied=false;
            animatedEntry=false; accessCar=null; accessPanels=null;
            if(readyToDrive) SetView(vehicle.transform,vehicle.body);
        }
        internal void Enter(VehicleController next)
        {
            if(vehicle) { vehicle.ParkWithCurrentSteering(); var old=vehicle.GetComponent<TrafficDriver>(); if(old) old.enabled=true; }
            vehicle=next;
            if (firePreview && firePreview.gameObject == next.gameObject) next.body.isKinematic = false;
            var traffic=vehicle.GetComponent<TrafficDriver>(); if(traffic) traffic.enabled=false;
            Throttle = 0f;
            if (walker) walker.SitIn(vehicle, sedanEntry, importedEntry);
            vehicle.SetInput(0,0,false); SetView(vehicle.transform,vehicle.body,IsTransitioning); Hint=""; UpdateAudio();
        }
        void SetView(Transform target,Rigidbody body,bool boarding=false)
        {
            var camera = FindInOwnScene<TopDownCamera>();
            if (camera)
            {
                camera.target = target;
                camera.targetBody = body;
                camera.Boarding = boarding;
                camera.Driver = this;
            }
            var hud = FindInOwnScene<DrivingHUD>();
            if (hud) hud.vehicle = vehicle;
        }
        T FindInOwnScene<T>() where T : Component
        {
            foreach (var component in Object.FindObjectsByType<T>(FindObjectsSortMode.None))
                if (component.gameObject.scene == gameObject.scene) return component;
            return null;
        }
        void UpdateAudio()
        {
            if(vehicles==null) return;
            foreach(var car in vehicles) if(car)
            {
                var audio = car.GetComponent<VehicleAudio>();
                foreach(var source in car.GetComponentsInChildren<AudioSource>())
                    // The seated walker is temporarily parented to the vehicle.
                    if(source != seatAudio && !(walker && source.transform.IsChildOf(walker.transform)))
                        VehicleAudio.SetPerspective(source, audio, car == vehicle);
            }
        }
        public void SwitchVehicle()
        {
            if(IsTransitioning) return;
            if(!vehicle||vehicles==null||vehicles.Length<2) return;
            int current=System.Array.IndexOf(vehicles,vehicle);
            for(int offset=1;offset<vehicles.Length;offset++)
            {
                var next=vehicles[(current+offset)%vehicles.Length];
                if(next&&next.gameObject.activeInHierarchy&&!UnsafeToBoard(next)) { Enter(next); return; }
            }
        }
        void OnDisable() { if(ControlledCar) ControlledCar.SetInput(0,0,true); CancelAccess(); }
        void OnApplicationFocus(bool focused) { if(!focused&&ControlledCar) ControlledCar.SetInput(0,0,true); }
    }
}
