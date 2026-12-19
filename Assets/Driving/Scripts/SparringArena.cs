using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(100)]
    public sealed class SparringArena : MonoBehaviour
    {
        public GameObject heroPrefab;
        public RuntimeAnimatorController heroController;
        WalkingPlayer hero;
        VehicleInput driver;
        TopDownCamera drivingCamera;
        DrivingHUD drivingHud;
        int drivingTab;
        VehicleController FocusCar => driver.vehicle ? driver.vehicle : driver.TransitionVehicle;
        [SerializeField] BoxingOpponent gopnikPrefab;
        readonly BoxingOpponent[] rivals = new BoxingOpponent[3];
        internal SparringGroup Group { get; private set; }
        bool endlessWaves;
        Camera view;
        ArenaFloorReflection floorReflection;
        readonly FightCamera fightCamera = new();
        const float DefaultDistance = 10.3f;
        float cameraDistance = DefaultDistance, targetDistance = DefaultDistance;
        bool gamepadCloseView;
        internal float CameraDistance => targetDistance;
        Renderer floorRenderer;
        bool whiteFloor;
        SceneModeSwitch modes;
        Texture2D dot;
        readonly List<Material> materials = new();
        internal enum Scheme { Fixed, Drag, Auto, Movement }
        Scheme scheme = Scheme.Drag;
        bool menu, dragging, aiming, captured, showFightSettings;
        Vector2 aimPixel;
        bool Relative => scheme == Scheme.Auto || scheme == Scheme.Movement;
        bool Suspended => menu || SceneModeSwitch.IsPaused || !Application.isFocused ||
            Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        static Rect Panel => new Rect((Screen.width - Mathf.Min(620, Screen.width - 16)) / 2f,
            Screen.height - 96, Mathf.Min(620, Screen.width - 16), 88);
        static Rect FightPanel
        {
            get
            {
                var panel = Panel;
                float height = FightSettings.PanelHeight(panel.width);
                return new Rect(panel.x, panel.y - height - 4, panel.width, height);
            }
        }
        bool OverUI
        {
            get
            {
                var pixel = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                return (modes && modes.PointerOverControls(pixel)) ||
                    (SceneModeSwitch.InterfaceVisible && (Panel.Contains(pixel) || (showFightSettings && FightPanel.Contains(pixel))));
            }
        }

        void Capture(bool value)
        {
            if (captured == value && (!value || Cursor.lockState == CursorLockMode.Locked)) return;
            captured = value;
            Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !value;
        }

        internal void Select(Scheme next)
        {
            if (next == scheme) return;
            scheme = next;
            menu = dragging = aiming = false;
            Capture(false);
        }

        internal bool MenuOpen => menu;
        internal void ToggleMenu() => menu = !menu;

        internal bool ReadControls()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) ToggleMenu();
            if (Suspended)
            {
                dragging = false;
                Capture(false);
                return false;
            }
            if (captured) Capture(false);
            ApplyGamepadCamera(GamepadControls.Current, Time.deltaTime);
            bool world = view.pixelRect.Contains(Input.mousePosition) && !OverUI;
            if (world) StreetLook(Input.GetAxisRaw("Mouse X"));
            return world;
        }

        internal void ApplyGamepadCamera(GamepadControls.Frame pad, float dt)
        {
            if (pad.OrbitPressed)
            {
                gamepadCloseView = !gamepadCloseView;
                targetDistance = gamepadCloseView ? 6.5f : DefaultDistance;
            }
            if (Mathf.Abs(pad.Look.x) > .01f) StreetLook(pad.Look.x * 40f * dt);
            if (Mathf.Abs(pad.Look.y) > .01f)
                targetDistance = Mathf.Clamp(targetDistance * Mathf.Exp(-pad.Look.y * dt), 5.5f, 19f);
        }

        internal void StreetLook(float horizontal)
        {
            if (Mathf.Abs(horizontal) < .001f) return;
            view.transform.Rotate(Vector3.up, horizontal * 3f, Space.World);
            Follow();
        }

        internal void Look(Vector2 delta)
        {
            if (!Relative && !dragging) return;
            if (scheme == Scheme.Auto && hero.InGuard)
            {
                if (aiming)
                {
                    aimPixel += delta * 10f;
                    aimPixel.x = Mathf.Clamp(aimPixel.x, 6, Screen.width - 6);
                    aimPixel.y = Mathf.Clamp(aimPixel.y, 6, Screen.height - 6);
                }
            }
            else
            {
                if (delta.x != 0f) fightCamera.ManualLook();
                view.transform.Rotate(Vector3.up, delta.x * 3f, Space.World);
                Follow();
            }
        }

        internal void ApplyAim(Vector2 movement)
        {
            if (!hero.InGuard) { aiming = false; return; }
            if (scheme == Scheme.Auto && !aiming)
            {
                aimPixel = view.WorldToScreenPoint(hero.transform.position + Vector3.up + hero.transform.forward * 1.6f);
                aiming = true;
            }
            // Mouse schemes sample direction only when starting a strike or block.
            if (hero.Blocking || hero.FacingOpponent) return;
            if (scheme == Scheme.Movement)
            {
                if (movement.sqrMagnitude > .01f)
                    hero.transform.rotation = Quaternion.Euler(0, view.transform.eulerAngles.y, 0) *
                        Quaternion.LookRotation(new Vector3(movement.x, 0, movement.y));
                return;
            }
        }

        internal Quaternion? ActionDirection(Vector2 pixel)
        {
            if (hero.FacingOpponent || scheme == Scheme.Movement) return null;
            if (scheme == Scheme.Auto && !aiming) return hero.transform.rotation;
            return PointerDirection(hero.transform, scheme == Scheme.Auto ? aimPixel : pixel);
        }

        internal BoxingOpponent RivalForAction(bool block, Vector2? pointer)
        {
            if (Group == null) return null;
            if (block) return Group.Lead && Group.Lead.Fighting(hero) ? Group.Lead : null;
            if (!pointer.HasValue || scheme == Scheme.Movement || (scheme == Scheme.Auto && !aiming)) return null;
            var pixel = scheme == Scheme.Auto ? aimPixel : pointer.Value;
            var aim = Aim(view, hero.transform.position + Vector3.up, pixel, hero.transform.rotation);
            return Group.PickTarget(view, pixel, aim * Vector3.forward);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3)) ToggleFloor();
            if (FocusCar)
            {
                if (captured) Capture(false);
                return;
            }
            if (Input.GetKeyDown(KeyCode.F4)) ToggleOpponent();
            if (Input.GetKeyDown(KeyCode.F6)) ToggleGroup();
            if (SceneModeSwitch.IsPaused) return;
            if (Group != null)
            {
                // Decide the turn once before any of the three moves or starts a swing.
                if (!hero.ControlsLocked) Group.Advance(Time.deltaTime);
                foreach (var rival in rivals)
                    if (rival && !rival.DefeatedInArena) rival.Advance(Time.deltaTime);
            }
            if (!endlessWaves || hero.ControlsLocked) return;
            for (int i = 0; i < rivals.Length; i++)
            {
                var fallen = rivals[i];
                if (!fallen || !fallen.DefeatedInArena) continue;
                var next = BoxingOpponent.SpawnInArena(hero, gopnikPrefab, wave: true);
                if (!next) continue;
                fallen.enabled = false;
                StartCoroutine(KeepFallenPose(fallen.Fighter));
                rivals[i] = next;
            }
        }

        static System.Collections.IEnumerator KeepFallenPose(WalkingPlayer fallen)
        {
            // Keep the final pose without leaving a physics obstacle for every wave.
            float still = 0f;
            while (fallen && fallen.IsFallen)
            {
                var ragdoll = fallen.CurrentRagdoll;
                still = ragdoll.IsSettled() ? still + Time.deltaTime : 0f;
                if (still >= .5f)
                {
                    ragdoll.FreezePose();
                    fallen.enabled = false;
                    yield break;
                }
                yield return null;
            }
        }

        internal void SetEndlessWaves(bool enabled)
        {
            if (endlessWaves == enabled) return;
            endlessWaves = enabled;
            if (enabled && !rivals[0]) ToggleOpponent();
        }

        internal void ToggleFloor()
        {
            whiteFloor = !whiteFloor;
            floorRenderer.material.SetFloat("_WhiteFloor", whiteFloor ? 1f : 0f);
        }

        internal void ToggleOpponent()
        {
            bool spawn = !rivals[0] || Group != null;
            ClearRivals();
            if (spawn) rivals[0] = BoxingOpponent.SpawnInArena(hero, gopnikPrefab, endlessWaves);
        }

        internal void ToggleGroup()
        {
            if (Group != null)
            {
                ClearRivals();
                return;
            }
            if (rivals[0] && !rivals[0].Retaliating) ClearRivals();
            if (!rivals[0]) ToggleOpponent();
            if (!rivals[0]) return;
            var forward = Vector3.ProjectOnPlane(rivals[0].transform.position - hero.transform.position, Vector3.up).normalized;
            for (int i = 1; i < rivals.Length; i++)
            {
                var direction = Quaternion.AngleAxis(i == 1 ? -78f : 78f, Vector3.up) * forward;
                rivals[i] = BoxingOpponent.SpawnInArena(hero, gopnikPrefab, endlessWaves, direction);
            }
            Group = new SparringGroup(hero, rivals);
        }

        void ClearRivals()
        {
            Group = null;
            for (int i = 0; i < rivals.Length; i++)
            {
                var rival = rivals[i];
                if (!rival) continue;
                if (hero.Opponent == rival) hero.Opponent = null;
                rival.gameObject.SetActive(false);
                Destroy(rival.gameObject);
                rivals[i] = null;
            }
        }

        void Start()
        {
            modes = FindFirstObjectByType<SceneModeSwitch>();
            var floor = Resources.Load<Material>("ArenaFloor");
            whiteFloor = floor.GetFloat("_WhiteFloor") > .5f;
            var trim = new Material(Shader.Find("Standard")) { color = new Color(.075f, .085f, .095f) };
            materials.Add(trim);
            float side = 18f * Mathf.Sqrt(20f);
            floorRenderer = Box("Пол", Vector3.down * .1f, new Vector3(side,.2f,side), floor).GetComponent<Renderer>();
            for (int i = 0; i < 4; i++)
            {
                var turn = Quaternion.Euler(0, i * 90, 0);
                Box("Борт", turn * Vector3.forward * (side * .5f - .1f), new Vector3(side,.6f,.2f), trim).rotation = turn;
            }

            var light = Child("Свет").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(55,-35,0);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            view = Child("Камера").AddComponent<Camera>();
            view.tag = "MainCamera";
            view.gameObject.AddComponent<AudioListener>();
            view.orthographic = false;
            view.fieldOfView = 48f;
            view.transform.rotation = Quaternion.Euler(55,0,0);
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = trim.color;
            floorReflection = view.gameObject.AddComponent<ArenaFloorReflection>();
            floorReflection.floorRenderer = floorRenderer;
            drivingCamera = view.gameObject.AddComponent<TopDownCamera>();
            drivingCamera.enabled = false;

            hero = Child("Игрок").AddComponent<WalkingPlayer>();
            hero.Arena = this;
            hero.walkSpeed = 1.1f;
            hero.runSpeed = 5f;
            hero.controller = hero.GetComponent<CharacterController>();
            hero.controller.height = 1.8f;
            hero.controller.radius = .32f;
            hero.controller.center = Vector3.up * .9f;
            hero.controller.minMoveDistance = 0;
            hero.visual = Instantiate(heroPrefab, hero.transform, false).transform;
            CharacterMeshes.OnSpawn(hero.visual.gameObject);
            hero.visual.localScale = Vector3.one * 1.8f;
            hero.animator = hero.visual.GetComponent<Animator>();
            hero.animator.runtimeAnimatorController = heroController;
            hero.animator.applyRootMotion = false;
            hero.SetWalking(true, Vector3.up * .02f);

            // SceneModeSwitch keeps other modes loaded. Only use cars on this arena.
            var cars = new List<VehicleController>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var parked in root.GetComponentsInChildren<ParkedVehicle>())
                    cars.Add(parked.GetComponent<VehicleController>());
            foreach (var car in cars)
            {
                if (!car.GetComponentInChildren<VehicleLightbar>(true)) continue;
                var paint = car.GetComponent<VehiclePaint>();
                if (!paint) continue;
                paint.ApplyLightbarPaint();
                if (paint.Lightbar) paint.Lightbar.SetFlashing(false);
            }
            driver = gameObject.AddComponent<VehicleInput>();
            driver.walker = hero;
            driver.startOnFoot = true;
            driver.vehicles = cars.ToArray();
            drivingHud = gameObject.AddComponent<DrivingHUD>();
            drivingHud.driver = driver;
            drivingHud.enabled = false;
            Follow();
            dot = new Texture2D(32,32,TextureFormat.RGBA32,false);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float r = new Vector2(x-15.5f,y-15.5f).magnitude;
                    dot.SetPixel(x,y,r < 10 ? Color.white : r < 15 ? Color.black : Color.clear);
                }
            dot.Apply();
        }

        GameObject Child(string label)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(transform,false);
            return obj;
        }

        Transform Box(string label, Vector3 position, Vector3 size, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = label;
            obj.transform.SetParent(transform,false);
            obj.transform.position = position;
            obj.transform.localScale = size;
            var mesh = obj.GetComponent<Renderer>();
            mesh.sharedMaterial = material;
            return obj.transform;
        }

        internal void Zoom(float scroll, float dt)
        {
            float yaw = view.transform.eulerAngles.y;
            fightCamera.Step(FocusCar ? null : hero, 55f, 1f, targetDistance, dragging || scheme == Scheme.Fixed, dt, ref yaw);
            view.transform.rotation = Quaternion.Euler(55f, yaw, 0f);
            float distance = fightCamera.Active ? fightCamera.Distance : targetDistance;
            distance = Mathf.Clamp(distance * Mathf.Pow(.9f, scroll), 5.5f, 19f);
            if (fightCamera.Active) fightCamera.Distance = distance;
            else targetDistance = distance;
            cameraDistance = Mathf.Lerp(cameraDistance, distance, 1f - Mathf.Exp(-15f * dt));
            Follow();
        }

        void Follow()
        {
            var car = FocusCar;
            var center = car ? car.transform.position : hero.transform.position + fightCamera.Offset;
            view.transform.position = center + Vector3.up - view.transform.forward * cameraDistance;
        }

        internal Quaternion PointerDirection(Transform actor, Vector2 pixel)
        {
            var pivot = actor.position + Vector3.up;
            var direction = Aim(view, pivot, pixel, actor.rotation);
            var opponent = hero.Opponent;
            if (scheme == Scheme.Drag && opponent && opponent.CanSpar &&
                (pixel - (Vector2)view.WorldToScreenPoint(pivot)).sqrMagnitude >= 16f)
            {
                var offset = opponent.transform.position - actor.position;
                offset.y = 0f;
                direction = Assist(direction, offset);
            }
            return direction;
        }

        internal static Quaternion Assist(Quaternion cursor, Vector3 offset)
        {
            float range = offset.magnitude;
            if (range < .001f || range >= 3f) return cursor;
            var target = Quaternion.LookRotation(offset);
            float angle = Quaternion.Angle(cursor, target);
            // Always measure from the raw pointer so the correction cannot accumulate into a lock.
            float alignment = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(35f, 60f, angle));
            float proximity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.6f, 3f, range));
            return Quaternion.Slerp(cursor, target, .88f * alignment * proximity);
        }

        internal static Quaternion Aim(Camera camera, Vector3 pivot, Vector2 pixel, Quaternion previous)
        {
            if ((pixel - (Vector2)camera.WorldToScreenPoint(pivot)).sqrMagnitude < 16f) return previous;
            var ray = camera.ScreenPointToRay(pixel);
            if (!new Plane(Vector3.up, pivot).Raycast(ray, out float distance)) return previous;
            return Quaternion.LookRotation(Vector3.ProjectOnPlane(ray.GetPoint(distance) - pivot, Vector3.up));
        }

        void LateUpdate()
        {
            if (FocusCar)
            {
                if (!drivingCamera.enabled) drivingCamera.enabled = true;
                if (drivingHud) drivingHud.enabled = true;
                floorReflection.first = FocusCar.transform;
                floorReflection.second = null;
                return;
            }
            if (drivingCamera.enabled) drivingCamera.enabled = false;
            if (drivingHud) drivingHud.enabled = false;
            bool canZoom = !Suspended && (captured || (view.pixelRect.Contains(Input.mousePosition) && !OverUI));
            Zoom(canZoom ? Input.mouseScrollDelta.y : 0f, Time.deltaTime);
            floorReflection.first = FocusCar ? FocusCar.transform : hero.transform;
            floorReflection.second = rivals[0] ? rivals[0].transform : null;
            if (Suspended) Capture(false);
            if (!hero.InGuard) aiming = false;
            Cursor.visible = !captured && (Suspended || OverUI || !view.pixelRect.Contains(Input.mousePosition));
        }

        void OnGUI()
        {
            if (FocusCar)
            {
                if (!SceneModeSwitch.InterfaceVisible) return;
                float scale = WorldAtmosphere.SettingsScale;
                var previous = GUI.matrix;
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                GUI.BeginGroup(WorldAtmosphere.SettingsRect(scale), GUI.skin.box);
                drivingTab = GUI.Toolbar(new Rect(10, 10, 320, 30), drivingTab, new[] { "Камера", "Авто" });
                if (drivingTab == 0) drivingCamera.DrawCameraSettings();
                else drivingHud.DrawVehicleControls(310);
                GUI.EndGroup();
                GUI.matrix = previous;
                return;
            }
            if (SceneModeSwitch.InterfaceVisible)
            {
                var panel = Panel;
                BoxingOpponent.DrawHealthBars(hero, view);
                DrivingHUD.DrawStamina(hero, panel.center.x, (showFightSettings ? FightPanel.y : panel.y) - 8f);
                GUI.Box(panel, GUIContent.none);
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && !captured;
                float buttonWidth = Mathf.Min(178, panel.width * .32f);
                GUI.Label(new Rect(panel.x + 14, panel.y + 5, panel.width - buttonWidth - 24, 26),
                    GamepadControls.Connected ? "Правый стик — обзор/масштаб · R3 — ближе" :
                    "Мышь — камера · WASD — движение относительно камеры");
                float half = (buttonWidth - 4) * .5f;
                if (GUI.Button(new Rect(panel.xMax - buttonWidth - 6, panel.y + 5, half, 26),
                    rivals[0] && Group == null ? "Убрать · F4" : "1 на 1 · F4"))
                    ToggleOpponent();
                if (GUI.Button(new Rect(panel.xMax - half - 6, panel.y + 5, half, 26),
                    Group != null ? "Убрать · F6" : "1 на 3 · F6"))
                    ToggleGroup();
                if (GUI.Button(new Rect(panel.xMax - buttonWidth - 6, panel.y + 34, buttonWidth, 23),
                    whiteFloor ? "Тёмный пол · F3" : "Белый пол · F3"))
                    ToggleFloor();
                float settingsWidth = Mathf.Min(85, panel.width * .2f);
                if (GUI.Button(new Rect(panel.x + 8, panel.y + 34, settingsWidth, 23),
                    showFightSettings ? "Бой   ▾" : "Бой   ▴")) showFightSettings = !showFightSettings;
                if (showFightSettings) FightSettings.Draw(FightPanel);
                GUI.enabled = enabled;
                GUI.Label(new Rect(panel.x + 14 + settingsWidth, panel.y + 34, panel.width - buttonWidth - settingsWidth - 24, 23),
                    menu ? "Esc — вернуться к управлению" : Group != null ? "ЛКМ — цель по курсору · ПКМ — блок" :
                    hero.FacingOpponent ? "Shift + WASD — убежать" : "ЛКМ — удар по курсору · ПКМ — блок");
                var nearby = driver.NearestVehicle();
                string hint = $"ЛКМ — удар · ПКМ — блок {FightSettings.BlockWindow:0.00} с · Пробел — рывок · Alt — меню";
                if (nearby)
                    hint = nearby.TryGetComponent<VehicleInteractions>(out var doors) && doors.AccessDoor(hero.transform.position) != 0
                        ? "Подойди к левой передней двери и нажми E" : "E — сесть за руль";
                GUI.Label(new Rect(panel.x + 10, panel.y + 57, panel.width - buttonWidth - 20, 23), hint);
                SetEndlessWaves(GUI.Toggle(new Rect(panel.xMax - buttonWidth - 6, panel.y + 59, buttonWidth, 23),
                    endlessWaves, "Бесконечные волны"));
            }
            if (!dot || Suspended || dragging || scheme == Scheme.Movement ||
                (Relative ? !aiming : OverUI)) return;
            var pixel = Relative ? aimPixel : (Vector2)Input.mousePosition;
            GUI.depth = -100;
            GUI.DrawTexture(new Rect(pixel.x - 6, Screen.height - pixel.y - 6,12,12), dot);
        }

        void OnEnable() => SceneModeSwitch.Resumed += ResumeControls;

        void ResumeControls()
        {
            menu = dragging = false;
            Capture(false);
        }

        void OnDisable()
        {
            SceneModeSwitch.Resumed -= ResumeControls;
            FightSettings.Save();
            Capture(false);
            Cursor.visible = true;
            dragging = false;
        }

        void OnDestroy()
        {
            foreach (var material in materials) Destroy(material);
            if (dot) Destroy(dot);
        }
    }
}
