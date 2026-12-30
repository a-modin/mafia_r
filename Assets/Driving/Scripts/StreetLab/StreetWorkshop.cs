using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving.Streets
{
    public sealed partial class StreetWorkshop : MonoBehaviour
    {
        public Camera view;
        public Shader surfaceShader;
        public Texture2D asphalt, footway, kerbConcrete;
        public GameObject carPrefab;
        [SerializeField] GameObject samaraPrefab;
        GameObject drivePrefab;
        [SerializeField] Material snowPowder, snowClods;
        internal DeformableSnow Banks { get; private set; }
        internal StreetPlan plan;
        StreetGround ground;
        internal StreetGround Ground => ground;
        SceneModeSwitch modes;
        readonly List<string> undo = new(), redo = new();
        string snapshot, notice;
        float noticeUntil;
        Street selected, draft, snowBrush, trailStart;
        readonly List<Vector2> brush = new();
        readonly List<Vector2> entrances = new();
        float bootWidth = Street.DefaultBootWidth;
        bool Painting => tool != 0 && (draft?.IsTrail == true || draft?.mode == DrawMode.Brush);
        bool Outlining => tool != 0 && draft?.Outline == true;
        bool StrokeActive => Painting && brush.Count > 0;
        bool ConnectingWalk => (tool != 0 || handle is 0 or 1) && draft?.kind == Feature.Path;
        int tool, clicks, handle = -1;
        bool curved, snapping = true, grid, dirty, splitting;
        Vector2 pointer, first, bend, panOrigin, focus, handleStart;
        bool validPointer, panning;
        float yaw = -17, pitch = 68, zoom = 54;
        VehicleController car;
        Street driveStreet;
        float followYaw;
        bool reverse;
        const float Panel = 318;
        float Scale => Mathf.Clamp(Mathf.Min(Screen.width / 1080f, Screen.height / 740f), .68f, 2);
        float Width => Screen.width / Scale;
        float Height => Screen.height / Scale;
        Vector2 Mouse => new Vector2(DesktopInput.Position.x, Screen.height - DesktopInput.Position.y) / Scale;
        CourtyardObjectEditor courtyard;
        ViewportMotion viewportMotion;
        TopDownCamera placementCamera;
        Pose beforeDrive;
        string FilePath => Path.Combine(Application.persistentDataPath, courtyard ? "NewCourtyard.Streets" + courtyard.CityFileSuffix + ".json" : "StreetWorkshop.json");
        static Vector3 World(Vector2 p, float y = 0) => new(p.x, y, p.y);
        static Vector2 Flat(Vector3 p) => new(p.x, p.z);
        internal Street Current => tool == 0 ? selected : draft;

        void Start()
        {
            if (ground == null) Initialize(new StreetPlan());
        }

        internal void Initialize(StreetPlan initial, CourtyardObjectEditor owner = null)
        {
            foreach (var _ in InitializeSteps(initial, owner)) { }
        }

        internal IEnumerable<float> InitializeSteps(StreetPlan initial, CourtyardObjectEditor owner)
        {
            courtyard = owner;
            placementCamera = owner ? owner.GetComponent<TopDownCamera>() : null;
            modes = FindFirstObjectByType<SceneModeSwitch>();
            plan = initial;
            foreach (float progress in CreateGround()) yield return progress;
            Banks = DeformableSnow.CreateStreetBanks(this, ground, snowPowder, snowClods);
            PositionView();
        }

        IEnumerable<float> CreateGround()
        {
            ground = new StreetGround(transform, surfaceShader, asphalt, footway, kerbConcrete);
            if (courtyard) ground.initialCentre = Flat(courtyard.InitialCityFocus);
            snapshot = plan.Save();
            foreach (float progress in ground.BuildSteps(plan)) yield return .85f * progress;
            if (courtyard || car)
                foreach (float progress in ground.DriveSteps(true)) yield return .85f + .15f * progress;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ReleaseGround;
#endif
        }

        internal void EditRoads(bool edit)
        {
            if (edit) ground?.SetEditing(true);
            if (!edit)
            {
                if (car) StopDrive();
                if (dirty) Commit();
                ground?.SaveEditedStreets(plan);
                ground?.SetEditing(false);
                SetTool(0);
                validPointer = panning = draggingIron = false;
            }
            enabled = edit;
            view.gameObject.SetActive(edit);
            if (edit)
            {
                if (placementCamera)
                {
                    var source = placementCamera.GetComponent<Camera>();
                    view.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                    view.orthographic = source.orthographic;
                    view.orthographicSize = source.orthographicSize;
                    view.fieldOfView = source.fieldOfView;
                    view.rect = source.rect;
                    view.clearFlags = source.clearFlags;
                    view.backgroundColor = source.backgroundColor;
                    view.renderingPath = source.renderingPath;
                    if (source.TryGetComponent<CameraFinish>(out var finish))
                    {
                        if (!view.TryGetComponent<CameraFinish>(out var roadFinish))
                            roadFinish = view.gameObject.AddComponent<CameraFinish>();
                        roadFinish.finish = finish.finish;
                    }
                    view.nearClipPlane = source.nearClipPlane;
                    view.farClipPlane = source.farClipPlane;
                }
                entrances.Clear();
                foreach (var door in FindObjectsByType<EntranceDoor>(FindObjectsSortMode.None))
                    if (door.gameObject.scene == gameObject.scene && door.transform.parent)
                        entrances.Add(Flat(door.Threshold));
                PositionView();
            }
        }

        internal PedestrianMap WalkingMap() => ground.WalkingMap();

        internal bool CanDetour(Vector2 p, float waist) => ground.CanDetour(p, waist);

        internal float HeightAt(Vector3 position) => ground.HeightAt(Flat(position));
        internal void StampPaw(Vector3 point, Vector3 forward) => ground.StampPaw(point, Flat(forward));

        void Rebuild()
        {
            ground.Build(plan);
            Banks.ResetStreetBanks();
            if (!courtyard) return;
            ground.Drive(true);
            courtyard.OnStreetsChanged();
        }

        // During play-mode recompilation the plan and scene objects survive,
        // but the procedural mesh builder and texture buffers do not.
#if UNITY_EDITOR
        internal StreetGround RestoreGround(DeformableSnow banks)
        {
            Banks = banks;
            if (ground == null) foreach (var _ in CreateGround()) { }
            return ground;
        }
#endif
        void ReleaseGround()
        {
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ReleaseGround;
#endif
            ground?.Dispose();
            ground = null;
        }

        internal TopDownCamera ViewController => !car && !StrokeActive && !panning && !draggingIron && !draggingCrosswalk && handle < 0
            ? placementCamera : null;
        internal static StreetWorkshop ActiveYard { get; private set; }

        void OnEnable()
        {
            if (!courtyard) return;
            ActiveYard = this;
            // Editing roads deactivates the placement camera and its editor.
            Camera.onPostRender += courtyard.DrawWorldGrid;
        }

        void OnDisable()
        {
            if (courtyard) Camera.onPostRender -= courtyard.DrawWorldGrid;
            if (ActiveYard == this) ActiveYard = null;
            if (placementCamera) placementCamera.ReleaseCursor();
        }

        void OnDestroy() => ReleaseGround();

        void Message(string text)
        {
            notice = text;
            noticeUntil = Time.unscaledTime + 4;
        }

        void Commit()
        {
            dirty = false;
            string next = plan.Save();
            if (next == snapshot) return;
            undo.Add(snapshot);
            if (undo.Count > 60) undo.RemoveAt(0);
            redo.Clear();
            snapshot = next;
            Rebuild();
        }

        internal void UndoStroke() => History(undo, redo);
        internal void RedoStroke() => History(redo, undo);

        void History(List<string> source, List<string> target)
        {
            if (source.Count == 0) return;
            target.Add(snapshot);
            snapshot = source[^1];
            source.RemoveAt(source.Count - 1);
            Replace(StreetPlan.Read(snapshot), false);
        }

        internal void Replace(StreetPlan value, bool record = true)
        {
            plan = value;
            selected = null;
            // The snow brush is independent of the strokes stored in the plan.
            if (!record && editingCrosswalks) BeginCrosswalks();
            else if (!record && tool == (int)Feature.Snow + 1) brush.Clear();
            else SetTool(0);
            if (record) Commit();
            else Rebuild();
        }

        void Save()
        {
            try
            {
                File.WriteAllText(FilePath + ".tmp", plan.Save());
                if (File.Exists(FilePath)) File.Replace(FilePath + ".tmp", FilePath, null);
                else File.Move(FilePath + ".tmp", FilePath);
                Message("План сохранён · " + Path.GetFileName(FilePath));
            }
            catch (System.Exception e) { Message(e.Message); }
        }

        void Load()
        {
            try { Replace(StreetPlan.Read(File.ReadAllText(FilePath))); Message("План загружен"); }
            catch (System.Exception e) { Message(e.Message); }
        }

        internal void SetTool(int value)
        {
            brush.Clear();
            if (editingCrosswalks && crossingIndex >= 0) selected = null;
            editingCrosswalks = draggingCrosswalk = false;
            crossingIndex = -1;
            editingIron = draggingIron = false;
            ironIndex = -1;
            ironMode = 0;
            tool = value;
            handle = -1;
            splitting = false;
            clicks = 0;
            scroll = default;
            if (tool > 0)
            {
                var kind = (Feature)(tool - 1);
                if (kind == Feature.BootTrail || kind == Feature.Footpath)
                {
                    draft = new Street(Feature.BootTrail, default, Vector2.up) { width = bootWidth };
                    return;
                }
                if (kind == Feature.Snow)
                {
                    draft = snowBrush ??= new Street(kind, default, Vector2.up);
                    return;
                }
                if (selected?.kind == kind && !selected.Area) draft = selected.CopyProfile();
                else
                {
                    draft = new Street(kind, default, Vector2.up);
                    if (kind == Feature.Road) draft.SetLanes(2);
                }
            }
        }

        internal void BeginPaving(Feature kind, DrawMode mode)
        {
            SetTool((int)kind + 1);
            if (mode == DrawMode.Line) return;
            draft = new Street(kind, default, Vector2.up)
            {
                mode = mode, width = kind == Feature.Path ? 1.5f : 4, height = 0
            };
        }

        void PositionView()
        {
            if (courtyard) return;
            float offset = SceneModeSwitch.InterfaceVisible ? Panel / Width : 0;
            view.rect = new Rect(offset, 0, 1 - offset, 1);
            view.fieldOfView = 45;
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            view.transform.SetPositionAndRotation(World(focus) - rotation * Vector3.forward * zoom, rotation);
        }

        Vector2 UnderMouse()
        {
            var ray = view.ScreenPointToRay(DesktopInput.Position);
            return Flat(ray.GetPoint(-ray.origin.y / Mathf.Min(-.01f, ray.direction.y)));
        }

        bool OverMap => Mouse.x >= Panel && Mouse.y >= Header && Mouse.y < Height - 71 && Mouse.x < Width &&
            (!modes || !modes.PointerOverControls(Mouse * Scale));

        internal void MoveEditorCamera(GamepadControls.Frame controls, float delta)
        {
            if (placementCamera)
            {
                placementCamera.MoveFreeCamera(view.transform, controls, delta, !SceneModeSwitch.InterfaceVisible || OverMap);
                return;
            }
            yaw += controls.Look.x * 120 * delta;
            pitch = Mathf.Clamp(pitch - controls.Look.y * 120 * delta, 24, 90);
            float speed = (controls.RunHeld ? 5 : 1) * delta;
            zoom = Mathf.Clamp(zoom * Mathf.Exp(controls.Throttle * speed), 1.3f, 170);
            focus += Flat(Quaternion.Euler(0,yaw,0) * World(controls.Move)) * (zoom * .58f * speed);
        }

        internal Vector2 WalkTarget(Vector2 point, Street ignore = null)
        {
            float best = 1.65f;
            Vector2 hit = default;
            foreach (var entrance in entrances)
            {
                float distance = Vector2.Distance(entrance, point);
                if (distance >= best) continue;
                hit = entrance;
                best = distance;
            }
            return best < 1.65f ? hit : plan.SnapWalk(point, ignore);
        }

        // The preview never rebuilds the terrain. Release commits one editable stroke.
        internal void Paint(Vector2 point)
        {
            if (brush.Count == 0)
                trailStart = tool == 0 || draft.IsTrail ? plan.TrailAt(point) : null;
            if (brush.Count == 0 || (point - brush[^1]).sqrMagnitude >= .01f) brush.Add(point);
        }

        internal void FinishStroke()
        {
            if (brush.Count == 0) return;
            var points = new List<Vector2>();
            if (Outlining || brush.Count < 3) points.AddRange(brush);
            else LineUtility.Simplify(brush, .035f, points);
            var stroke = tool != 0 && (draft.Area || draft.IsTrail) ? draft.Copy() :
                new Street(Feature.BootTrail, points[0], points[^1]) { width = bootWidth };
            stroke.a = points[0];
            stroke.b = points[^1];
            stroke.stroke = points.ToArray();
            if (!stroke.Valid())
            {
                if (Outlining) Message("Нужны хотя бы три точки и контур без самопересечений");
                else brush.Clear();
                return;
            }
            if (stroke.Area && stroke.kind != Feature.Snow) plan.MatchPaving(stroke);
            brush.Clear();
            noticeUntil = 0;
            if (stroke.IsTrail && trailStart != null)
            {
                trailStart.ExtendTrail(stroke.stroke);
                selected = trailStart;
            }
            else
            {
                plan.items.Add(stroke);
                selected = stroke;
            }
            Commit();
        }

        void MovePlanCamera(bool over, bool command)
        {
            if (over && DesktopInput.RightHeld)
            {
                yaw += DesktopInput.LookDelta.x * 3;
                pitch = Mathf.Clamp(pitch - DesktopInput.LookDelta.y * 3, 24, 90);
            }
            if (over && DesktopInput.MiddlePressed) { panning = true; panOrigin = UnderMouse(); }
            if (!DesktopInput.MiddleHeld) panning = false;
            if (panning && over) focus += panOrigin - UnderMouse();
            else if (!command && !StrokeActive)
            {
                // Legacy Horizontal/Vertical also include raw joystick axes.
                var keys = WalkingPlayer.KeyboardMovement;
                keys.x += (DesktopInput.Held(Key.RightArrow) ? 1 : 0) - (DesktopInput.Held(Key.LeftArrow) ? 1 : 0);
                keys.y += (DesktopInput.Held(Key.UpArrow) ? 1 : 0) - (DesktopInput.Held(Key.DownArrow) ? 1 : 0);
                focus += Flat(Quaternion.Euler(0,yaw,0) * World(keys)) * (zoom * .58f * Time.unscaledDeltaTime);
            }
            var gesture = viewportMotion.Read(ViewportGestures.Current, over && !StrokeActive);
            if (gesture.Active)
            {
                yaw += gesture.Look.x;
                pitch = Mathf.Clamp(pitch - gesture.Look.y, 24, 90);
                focus += Flat(gesture.Pan(view, zoom));
                PositionView();
            }
            float wheel = gesture.Wheel(DesktopInput.Scroll);
            if (over && !StrokeActive && wheel != 0)
            {
                var anchor = UnderMouse();
                zoom = Mathf.Clamp(zoom * Mathf.Exp(-wheel * .11f), 1.3f, 170);
                PositionView();
                focus += anchor - UnderMouse();
            }
            focus = Vector2.Min(Vector2.Max(focus, Vector2.one * -59), Vector2.one * 59);
            PositionView();
        }

        void Update()
        {
            if (SceneModeSwitch.IsPaused)
            {
                if (placementCamera) placementCamera.ReleaseCursor();
                return;
            }
            if (courtyard && SceneModeSwitch.ChoosingView) return;
            if (courtyard && !dirty && !car && !StrokeActive) courtyard.PrepareNextStreetCar();
            if (courtyard && DesktopInput.CityEditorShortcut)
            {
                courtyard.ExitRoads(false);
                return;
            }
            if (car)
            {
                var pad = GamepadControls.Current;
                if (DesktopInput.Pressed(Key.Escape) || pad.EnterPressed) { StopDrive(); return; }
                if (DesktopInput.Pressed(Key.R) || pad.ResetPressed || !StreetPlan.Inside(Flat(car.transform.position))) Spawn();
                var drive = VehicleInput.DrivingControls(pad);
                car.SetInput(drive.throttle, drive.steering, drive.handbrake, drive.digital, drive.brake);
                return;
            }

            var controls = GamepadControls.Current;
            if (!panning && (!StrokeActive || DesktopInput.RightPressed))
                MoveEditorCamera(controls, Time.unscaledDeltaTime);
            if (!courtyard)
            {
                focus = Vector2.Min(Vector2.Max(focus, Vector2.one * -59), Vector2.one * 59);
                PositionView();
            }
            if (!SceneModeSwitch.InterfaceVisible)
            {
                draggingCrosswalk = false;
                if (Painting) brush.Clear();
                validPointer = panning = draggingIron = false;
                return;
            }
            if (dirty && !DesktopInput.LeftHeld) Commit();
            if (DesktopInput.Pressed(Key.Escape))
            {
                if (brush.Count > 0) brush.Clear();
                else if (handle >= 0) Replace(StreetPlan.Read(snapshot), false);
                else if (clicks > 0) clicks = 0;
                else SetTool(0);
            }
            bool command = DesktopInput.Held(Key.LeftCtrl) || DesktopInput.Held(Key.LeftCommand) ||
                DesktopInput.Held(Key.RightCtrl) || DesktopInput.Held(Key.RightCommand);
            if (command && DesktopInput.Pressed(Key.Z))
            {
                if (Outlining && brush.Count > 0) brush.RemoveAt(brush.Count - 1);
                else if (brush.Count > 0) brush.Clear();
                else if (DesktopInput.Held(Key.LeftShift)) RedoStroke();
                else UndoStroke();
            }
            if (command && DesktopInput.Pressed(Key.S)) Save();
            if (!editingCrosswalks && !editingIron && tool == 0 && selected != null && (DesktopInput.Pressed(Key.Delete) || DesktopInput.Pressed(Key.Backspace))) Remove();

            bool over = OverMap;
            if (StrokeActive && (DesktopInput.RightHeld || DesktopInput.MiddlePressed || !over))
                FinishStroke();
            if (!courtyard) MovePlanCamera(over, command);
            else if (view.ScreenPointToRay(DesktopInput.Position).direction.y >= -.001f) over = false;
            if (over)
            {
                pointer = UnderMouse();
                if (courtyard) pointer = courtyard.SnapPoint(pointer);
                else if (!editingIron && !editingCrosswalks && !Painting && grid) pointer = new Vector2(Mathf.Round(pointer.x * 2), Mathf.Round(pointer.y * 2)) * .5f;
                if ((!courtyard || !courtyard.GridSnap) && !Painting && !Outlining && snapping && (tool != 0 || (handle >= 0 && !draft.Area)) && !DesktopInput.Held(Key.LeftShift))
                {
                    var ignore = handle >= 0 ? selected : null;
                    pointer = ConnectingWalk && !(tool != 0 && curved && clicks == 1)
                        ? WalkTarget(pointer, ignore) : plan.Snap(pointer, ignore);
                }
            }
            validPointer = over && StreetPlan.Inside(pointer);
            if (editingCrosswalks) { UpdateCrosswalks(); return; }
            if (editingIron) { UpdateIron(); return; }
            if (Painting)
            {
                if (draft.kind == Feature.Snow && plan.cover == Cover.Dry) return;
                if (validPointer && (DesktopInput.LeftPressed || brush.Count > 0)) Paint(pointer);
                if (!validPointer || !DesktopInput.LeftHeld) FinishStroke();
                return;
            }
            if (Outlining)
            {
                if (DesktopInput.Pressed(Key.Backspace) && brush.Count > 0) brush.RemoveAt(brush.Count - 1);
                if (DesktopInput.Pressed(Key.Enter) || DesktopInput.Pressed(Key.NumpadEnter)) FinishStroke();
                else if (validPointer && DesktopInput.LeftPressed)
                {
                    if (brush.Count >= 3 && Hit(brush[0])) FinishStroke();
                    else Paint(pointer);
                }
                return;
            }
            if (validPointer && DesktopInput.LeftPressed) Click();
            if (handle >= 0)
            {
                if (validPointer && DesktopInput.LeftHeld && (Mouse - handleStart).sqrMagnitude > 4)
                {
                    if (draft.Outline)
                    {
                        draft.stroke[handle] = pointer;
                        draft.a = draft.stroke[0];
                        draft.b = draft.stroke[^1];
                    }
                    else if (handle == 0) draft.a = pointer;
                    else if (handle == 1) draft.b = pointer;
                    else draft.BendThrough(pointer);
                }
                if (!DesktopInput.LeftHeld)
                {
                    if (draft.Valid())
                    {
                        plan.items[plan.items.IndexOf(selected)] = draft;
                        selected = draft;
                        Commit();
                    }
                    else Message(draft.Outline ? "Проверь контур на самопересечения" : "Участок слишком короткий или выходит за границы");
                    handle = -1;
                }
            }
        }

        void Preview()
        {
            draft.a = first;
            draft.b = pointer;
            draft.curved = false;
            if (curved && clicks == 2) draft.BendThrough(bend);
        }

        void Click()
        {
            if (tool != 0)
            {
                if (clicks == 0) { first = pointer; clicks++; return; }
                if (curved && clicks == 1) { bend = pointer; clicks++; return; }
                Preview();
                if (!draft.Valid()) { Message("Минимальная длина 0,5 м. Проверь границы участка"); return; }
                plan.items.Add(draft);
                selected = draft;
                SetTool(0);
                Commit();
                return;
            }
            if (splitting && selected != null)
            {
                if (selected.Closest(pointer, out var t) > selected.Reach + 1) return;
                var head = selected.Copy();
                var tail = head.Split(t);
                if (!head.Valid() || !tail.Valid()) { Message("Сдвинь разрез дальше от края"); return; }
                int i = plan.items.IndexOf(selected);
                plan.items[i] = head;
                plan.items.Insert(i + 1, tail);
                selected = tail;
                splitting = false;
                Commit();
                return;
            }
            if (selected?.Outline == true)
            {
                for (int i = 0; i < selected.stroke.Length; i++)
                {
                    if (!Hit(selected.stroke[i])) continue;
                    handle = i;
                    handleStart = Mouse;
                    draft = selected.Copy();
                    draft.stroke = (Vector2[])selected.stroke.Clone();
                    return;
                }
            }
            else if (selected != null && !selected.Area && !selected.IsTrail)
            {
                if (Hit(selected.a)) handle = 0;
                else if (Hit(selected.b)) handle = 1;
                else if (Hit(selected.At(.5f))) handle = 2;
                if (handle >= 0) { handleStart = Mouse; draft = selected.Copy(); return; }
            }
            float closest = float.MaxValue;
            selected = null;
            foreach (var s in plan.items)
            {
                float d = s.Closest(pointer, out _);
                if (d > s.Reach + .45f) continue;
                float score = s.Area ? Mathf.Max(0, d - s.Reach) - .6f : d - (s.kind == Feature.Road ? 0 : .5f);
                if (score > closest) continue;
                selected = s;
                closest = score;
            }
            scroll = default;
        }

        void Remove()
        {
            plan.items.Remove(selected);
            selected = null;
            SetTool(0);
            Commit();
        }

        bool beforeDriveOrtho;

        internal void StartDrive(Street street, bool samara = false)
        {
            if (placementCamera)
            {
                placementCamera.ReleaseCursor();
                beforeDriveOrtho = view.orthographic;
                view.orthographic = false;
                beforeDrive = new Pose(view.transform.position, view.transform.rotation);
            }
            drivePrefab = samara ? samaraPrefab : carPrefab;
            driveStreet = street;
            SetTool(0);
            view.rect = new Rect(0,0,1,1);
            view.fieldOfView = 60;
            Spawn();
        }

        void Spawn()
        {
            if (car) { car.gameObject.SetActive(false); Destroy(car.gameObject); }
            ground.Drive(true);
            Physics.SyncTransforms();
            float t = Mathf.Min(.5f, 3 / (driveStreet.b - driveStreet.a).magnitude);
            if (reverse) t = 1 - t;
            var dir = driveStreet.Direction(t) * (reverse ? -1 : 1);
            var p = driveStreet.At(t);
            var lane = p + new Vector2(dir.y, -dir.x) * driveStreet.LaneOffset(0);
            if (StreetPlan.Inside(lane)) p = lane;
            if (dir.sqrMagnitude < .1f) dir = (driveStreet.b - driveStreet.a).normalized * (reverse ? -1 : 1);
            var rot = Quaternion.LookRotation(World(dir));
            float height = ground.HeightAt(p);
            var instance = Instantiate(drivePrefab, World(p, height + .12f), rot, transform);
            car = instance.GetComponent<VehicleController>();
            instance.GetComponent<ParkedVehicle>().enabled = false;
            BindVehicle(car);
            instance.GetComponent<VehicleSnowCover>().covered = false;
            car.SetEngineRunning(true);
            followYaw = rot.eulerAngles.y;
        }

        internal void BindVehicle(VehicleController vehicle)
        {
            if (vehicle.TryGetComponent<TireMarks>(out var marks)) marks.enabled = plan.cover == Cover.Dry;
            if (vehicle.TryGetComponent<SnowWheelTracks>(out var tracks)) tracks.BindStreet(Banks);

            // A long overhang can reach the crown before the axle climbs the
            // approach. Clear the underside of the chassis box on these cars
            // only, retaining the roof, bumper extents and suspension geometry.
            foreach (var box in vehicle.GetComponents<BoxCollider>())
            {
                if (box.isTrigger || box.size.z < 3f) continue;
                const float clearance = .28f;
                float lift = clearance - (box.center.y - box.size.y * .5f);
                if (lift <= 0 || lift >= box.size.y) continue;
                box.size -= Vector3.up * lift;
                box.center += Vector3.up * (lift * .5f);
            }
        }

        internal void StopDrive()
        {
            car.gameObject.SetActive(false);
            Destroy(car.gameObject);
            car = null;
            if (courtyard)
            {
                view.transform.SetPositionAndRotation(beforeDrive.position, beforeDrive.rotation);
                view.orthographic = beforeDriveOrtho;
            }
            else ground.Drive(false);
            PositionView();
        }

        void LateUpdate()
        {
            if (!car) return;
            followYaw = Mathf.LerpAngle(followYaw, car.transform.eulerAngles.y, 1 - Mathf.Exp(-6 * Time.deltaTime));
            var rot = Quaternion.Euler(20, followYaw, 0);
            view.transform.SetPositionAndRotation(car.transform.position + Vector3.up * .95f - rot * Vector3.forward * 7, rot);
        }
    }
}
