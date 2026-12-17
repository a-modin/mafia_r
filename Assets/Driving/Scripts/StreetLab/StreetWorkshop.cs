using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Driving.Streets
{
    public sealed partial class StreetWorkshop : MonoBehaviour
    {
        public Camera view;
        public Shader surfaceShader;
        public Texture2D asphalt, footway, kerbConcrete;
        public GameObject carPrefab;
        internal StreetPlan plan;
        StreetGround ground;
        SceneModeSwitch modes;
        readonly List<string> undo = new(), redo = new();
        string snapshot, notice;
        float noticeUntil;
        Street selected, draft;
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
        Vector2 Mouse => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / Scale;
        static string FilePath => Path.Combine(Application.persistentDataPath, "StreetWorkshop.json");
        static Vector3 World(Vector2 p, float y = 0) => new(p.x, y, p.y);
        static Vector2 Flat(Vector3 p) => new(p.x, p.z);
        Street Current => tool == 0 ? selected : draft;

        void Start()
        {
            modes = FindFirstObjectByType<SceneModeSwitch>();
            ground = new StreetGround(transform, surfaceShader, asphalt, footway, kerbConcrete);
            plan = new StreetPlan();
            snapshot = plan.Save();
            ground.Build(plan);
            PositionView();
        }

        void OnDestroy() => ground?.Dispose();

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
            ground.Build(plan);
        }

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
            SetTool(0);
            if (record) Commit();
            else ground.Build(plan);
        }

        void Save()
        {
            try
            {
                File.WriteAllText(FilePath + ".tmp", plan.Save());
                if (File.Exists(FilePath)) File.Replace(FilePath + ".tmp", FilePath, null);
                else File.Move(FilePath + ".tmp", FilePath);
                Message("План сохранён · StreetWorkshop.json");
            }
            catch (System.Exception e) { Message(e.Message); }
        }

        void Load()
        {
            try { Replace(StreetPlan.Read(File.ReadAllText(FilePath))); Message("План загружен"); }
            catch (System.Exception e) { Message(e.Message); }
        }

        void SetTool(int value)
        {
            tool = value;
            handle = -1;
            splitting = false;
            clicks = 0;
            scroll = default;
            if (tool > 0)
            {
                var kind = (Feature)(tool - 1);
                draft = selected?.kind == kind ? selected.Copy() : new Street(kind, default, Vector2.up);
            }
        }

        void PositionView()
        {
            float offset = SceneModeSwitch.InterfaceVisible ? Panel / Width : 0;
            view.rect = new Rect(offset, 0, 1 - offset, 1);
            view.fieldOfView = 45;
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            view.transform.SetPositionAndRotation(World(focus) - rotation * Vector3.forward * zoom, rotation);
        }

        Vector2 UnderMouse()
        {
            var ray = view.ScreenPointToRay(Input.mousePosition);
            return Flat(ray.GetPoint(-ray.origin.y / Mathf.Min(-.01f, ray.direction.y)));
        }

        void Update()
        {
            if (SceneModeSwitch.IsPaused) return;
            if (car)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { StopDrive(); return; }
                if (Input.GetKeyDown(KeyCode.R) || !StreetPlan.Inside(Flat(car.transform.position))) Spawn();
                car.SetInput(Input.GetAxisRaw("Vertical"), Input.GetAxisRaw("Horizontal"), Input.GetKey(KeyCode.Space), true);
                return;
            }

            PositionView();
            if (!SceneModeSwitch.InterfaceVisible)
            {
                validPointer = panning = false;
                return;
            }
            if (dirty && !Input.GetMouseButton(0)) Commit();
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (handle >= 0) Replace(StreetPlan.Read(snapshot), false);
                else if (clicks > 0) clicks = 0;
                else SetTool(0);
            }
            bool command = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.LeftCommand) ||
                Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.RightCommand);
            if (command && Input.GetKeyDown(KeyCode.Z))
            {
                if (Input.GetKey(KeyCode.LeftShift)) History(redo, undo);
                else History(undo, redo);
            }
            if (command && Input.GetKeyDown(KeyCode.S)) Save();
            if (tool == 0 && selected != null && (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace))) Remove();

            bool over = Mouse.x >= Panel && Mouse.y >= Header && Mouse.y < Height - 71 && Mouse.x < Width &&
                (!modes || !modes.PointerOverControls(Mouse * Scale));
            if (over && Input.GetMouseButton(1))
            {
                yaw += Input.GetAxis("Mouse X") * 3;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 3, 24, 90);
            }
            if (over && Input.GetMouseButtonDown(2)) { panning = true; panOrigin = UnderMouse(); }
            if (!Input.GetMouseButton(2)) panning = false;
            if (panning && over) focus += panOrigin - UnderMouse();
            else if (!command)
                focus += Flat(Quaternion.Euler(0,yaw,0) * new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical")))
                    * (zoom * .58f * Time.unscaledDeltaTime);
            if (over && Input.mouseScrollDelta.y != 0)
            {
                var anchor = UnderMouse();
                zoom = Mathf.Clamp(zoom * Mathf.Exp(-Input.mouseScrollDelta.y * .11f), 1.3f, 170);
                PositionView();
                focus += anchor - UnderMouse();
            }
            focus = Vector2.Min(Vector2.Max(focus, Vector2.one * -59), Vector2.one * 59);
            PositionView();
            if (over)
            {
                pointer = UnderMouse();
                if (grid) pointer = new Vector2(Mathf.Round(pointer.x * 2), Mathf.Round(pointer.y * 2)) * .5f;
                if (snapping && (tool != 0 || handle >= 0) && !Input.GetKey(KeyCode.LeftShift))
                    pointer = plan.Snap(pointer, handle >= 0 ? selected : null);
            }
            validPointer = over && StreetPlan.Inside(pointer);
            if (validPointer && Input.GetMouseButtonDown(0)) Click();
            if (handle >= 0)
            {
                if (validPointer && Input.GetMouseButton(0) && (Mouse - handleStart).sqrMagnitude > 4)
                {
                    if (handle == 0) draft.a = pointer;
                    else if (handle == 1) draft.b = pointer;
                    else draft.BendThrough(pointer);
                }
                if (!Input.GetMouseButton(0))
                {
                    if (draft.Valid())
                    {
                        plan.items[plan.items.IndexOf(selected)] = draft;
                        selected = draft;
                        Commit();
                    }
                    else Message("Участок слишком короткий или выходит за границы");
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
            if (selected != null)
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
                float score = d - (s.kind == Feature.Road ? 0 : .5f);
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

        internal void StartDrive(Street street)
        {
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
            var lane = p + new Vector2(dir.y, -dir.x) * (driveStreet.width * .25f);
            if (driveStreet.width >= 5.6f && StreetPlan.Inside(lane)) p = lane;
            if (dir.sqrMagnitude < .1f) dir = (driveStreet.b - driveStreet.a).normalized * (reverse ? -1 : 1);
            var rot = Quaternion.LookRotation(World(dir));
            float height = new StreetSurface(plan).Sample(p).height;
            var instance = Instantiate(carPrefab, World(p, height + .12f), rot, transform);
            car = instance.GetComponent<VehicleController>();
            instance.GetComponent<ParkedVehicle>().enabled = false;
            instance.GetComponent<VehicleSnowCover>().covered = false;
            if (plan.cover != Cover.Dry) instance.GetComponent<TireMarks>().enabled = false;
            car.SetEngineRunning(true);
            followYaw = rot.eulerAngles.y;
        }

        internal void StopDrive()
        {
            car.gameObject.SetActive(false);
            Destroy(car.gameObject);
            car = null;
            ground.Drive(false);
            PositionView();
        }

        void LateUpdate()
        {
            if (!car) return;
            ground.Stamp(car.wheels);
            followYaw = Mathf.LerpAngle(followYaw, car.transform.eulerAngles.y, 1 - Mathf.Exp(-6 * Time.deltaTime));
            var rot = Quaternion.Euler(20, followYaw, 0);
            view.transform.SetPositionAndRotation(car.transform.position + Vector3.up * .95f - rot * Vector3.forward * 7, rot);
        }
    }
}
