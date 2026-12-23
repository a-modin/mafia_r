using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    [DefaultExecutionOrder(100)]
    public sealed class SparringArena : MonoBehaviour
    {
        public GameObject heroPrefab;
        public RuntimeAnimatorController heroController;
        WalkingPlayer hero;
        internal PistolAim Pistol { get; private set; }
        internal PistolShots Shots { get; private set; }
        bool pistolSelected = true, drawReticle;
        internal bool AimingPistol => pistolSelected && hero && hero.IsWalking && !hero.ControlsLocked &&
            !hero.IsFallen && !hero.InGuard && !hero.FacingOpponent && !FocusCar && follow.OverheadView;

        internal void SelectPistol(bool selected)
        {
            pistolSelected = selected;
            if (selected) hero.ExitGuard();
        }

        VehicleInput driver;
        TopDownCamera follow;
        DrivingHUD drivingHud;
        int drivingTab;
        VehicleController FocusCar => driver.vehicle ? driver.vehicle : driver.TransitionVehicle;
        [SerializeField] BoxingOpponent gopnikPrefab;
        readonly BoxingOpponent[] rivals = new BoxingOpponent[3];
        internal SparringGroup Group { get; private set; }
        bool endlessWaves;
        Camera view;
        ArenaFloorReflection floorReflection;
        Renderer floorRenderer;
        bool whiteFloor;
        readonly List<Material> materials = new();
        internal enum Scheme { Fixed, Drag, Auto, Movement }
        Scheme scheme = Scheme.Drag;
        bool aiming, showFightSettings;
        Vector2 aimPixel;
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
        bool PointerOverFightPanel(Vector2 pixel) => !FocusCar &&
            (Panel.Contains(pixel) || (showFightSettings && FightPanel.Contains(pixel)));

        internal void Select(Scheme next)
        {
            if (next != scheme) aiming = false;
            scheme = next;
        }

        internal void MoveAim(Vector2 delta)
        {
            if (scheme != Scheme.Auto || !hero.InGuard || !aiming) return;
            aimPixel += delta * 10f;
            aimPixel.x = Mathf.Clamp(aimPixel.x, 6, Screen.width - 6);
            aimPixel.y = Mathf.Clamp(aimPixel.y, 6, Screen.height - 6);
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
            if (DesktopInput.Pressed(Key.F3)) ToggleFloor();
            if (FocusCar) return;
            if (!SceneModeSwitch.IsPaused && follow.OverheadView && DesktopInput.Pressed(Key.G))
                SelectPistol(!pistolSelected);
            if (DesktopInput.Pressed(Key.F4)) ToggleOpponent();
            if (DesktopInput.Pressed(Key.F6)) ToggleGroup();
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
            if (spawn) SelectPistol(false);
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
            var floor = Resources.Load<Material>("ArenaFloor");
            whiteFloor = floor.GetFloat("_WhiteFloor") > .5f;
            var trim = new Material(Shader.Find("Standard")) { color = new Color(.075f, .085f, .095f) };
            materials.Add(trim);
            float side = 18f * Mathf.Sqrt(60f);
            floorRenderer = Box("Пол", Vector3.down * .1f, new Vector3(side,.2f,side), floor).GetComponent<Renderer>();
            for (int i = 0; i < 4; i++)
            {
                var turn = Quaternion.Euler(0, i * 90, 0);
                Box("Борт", turn * Vector3.forward * (side * .5f - .1f), new Vector3(side,.6f,.2f), trim).rotation = turn;
            }
            PlaceCrates();

            var light = Child("Свет").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(55,-35,0);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            view = Child("Камера").AddComponent<Camera>();
            view.tag = "MainCamera";
            view.gameObject.AddComponent<AudioListener>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = trim.color;
            floorReflection = view.gameObject.AddComponent<ArenaFloorReflection>();
            floorReflection.floorRenderer = floorRenderer;
            follow = view.gameObject.AddComponent<TopDownCamera>();
            follow.PointerOverExtraControls = PointerOverFightPanel;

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
            var steel = new Material(trim) { color = new Color(.36f,.4f,.44f) };
            materials.Add(steel);
            Pistol = new PistolAim(hero, trim, steel);
            var tracer = new Material(Shader.Find("Sprites/Default"));
            materials.Add(tracer);
            Shots = new PistolShots(transform, Pistol, tracer);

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
            // VehicleInput changes the target on entry and exit, just as in the city.
            follow.Driver = driver;
            follow.target = hero.transform;
        }

        void PlaceCrates()
        {
            var prefab = Resources.Load<GameObject>("MarketCrate/Crate");
            var targets = Child("Деревянные ящики").transform;
            float height = MarketCrate.HeightForRows(4);
            int seed = 0;
            CrateImpact Place(Transform parent, Vector3 position, float yaw)
            {
                var root = Instantiate(prefab, parent, false);
                root.name = $"Ящик {++seed}";
                root.transform.localPosition = position;
                root.transform.localRotation = Quaternion.Euler(0, yaw, 0) * prefab.transform.localRotation;
                var crate = root.AddComponent<MarketCrate>();
                crate.Initialize(seed);
                crate.SetWear(.28f + .1f * (seed % 6));
                crate.GetComponent<CourtyardPropSnow>().enabled = false;
                crate.FitCollider(root.AddComponent<BoxCollider>());
                return root.AddComponent<CrateImpact>();
            }

            void Stack(float x, float z, int count, float yaw)
            {
                var group = new CrateImpact[count];
                for (int i = 0; i < count; i++)
                    group[i] = Place(targets, new Vector3(x, i * height, z), yaw);
                CrateImpact.InitializeStack(group);
            }

            // Stagger the targets along the five parking lanes, leaving the ring clear.
            Stack(-3f, -7.5f, 2, -8f);
            Stack(3f, -11f, 1, 15f);
            Stack(-7f, -23f, 3, 5f);
            Stack(-11.36f, -33f, 2, -6f);
            Stack(-10.64f, -33f, 2, 8f);
            Stack(-14.5f, -45f, 2, -12f);

            // Each upper crate straddles four below it. Leave a small gap
            // between neighbours so the pile is stable before the first hit.
            var pyramid = new GameObject("Пирамида").transform;
            pyramid.SetParent(targets, false);
            pyramid.localPosition = new Vector3(-14.5f, 0, -20.5f);
            var pile = new List<CrateImpact>(30);
            for (int level = 0; level < 4; level++)
            {
                int width = 4 - level;
                float middle = (width - 1) * .5f;
                for (int row = 0; row < width; row++)
                for (int col = 0; col < width; col++)
                {
                    var position = new Vector3((col - middle) * .63f, level * height, (row - middle) * .43f);
                    var box = Place(pyramid, position, 0);
                    pile.Add(box);
                }
            }
            CrateImpact.InitializeStack(pile.ToArray());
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
            if (!SceneModeSwitch.IsPaused) Shots.Advance(Time.deltaTime);
            bool active = AimingPistol;
            Pistol.Weapon.gameObject.SetActive(active);
            drawReticle = active && !SceneModeSwitch.IsPaused && !follow.CursorMode && Application.isFocused;
            if (active && !SceneModeSwitch.IsPaused)
            {
                bool mouse = follow.GameplayMouse;
                var pad = GamepadControls.Current;
                bool click = mouse && DesktopInput.LeftPressed;
                Pistol.Aim(view, click ? Vector2.zero : pad.Look, DesktopInput.Position,
                    click || DesktopInput.LookDelta != Vector2.zero, mouse, Time.deltaTime);
                Pistol.Pose();
                drawReticle &= Pistol.ShowReticle(mouse);
                if (drawReticle && (click || pad.FirePressed)) Shots.Fire();
            }
            follow.HidePointerForAim(drawReticle && follow.GameplayMouse);
            var car = FocusCar;
            drivingHud.enabled = car;
            floorReflection.first = car ? car.transform : hero.transform;
            floorReflection.second = !car && rivals[0] ? rivals[0].transform : null;
            if (!hero.InGuard) aiming = false;
        }

        void OnGUI()
        {
            if (drawReticle) Pistol.Draw();
            using var flatButtons = FlatButtons.Use();
            if (SceneModeSwitch.InterfaceVisible)
            {
                float scale = WorldAtmosphere.SettingsScale;
                var previous = GUI.matrix;
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                GUI.BeginGroup(WorldAtmosphere.SettingsRect(scale), GUI.skin.box);
                drivingTab = GUI.Toolbar(new Rect(10, 10, 320, 30), drivingTab, new[] { "Камера", "Авто" });
                if (drivingTab == 0) follow.DrawCameraSettings();
                else drivingHud.DrawVehicleControls(310);
                GUI.EndGroup();
                GUI.matrix = previous;
                if (FocusCar) return;

                var panel = Panel;
                BoxingOpponent.DrawHealthBars(hero, view);
                DrivingHUD.DrawStamina(hero, panel.center.x, (showFightSettings ? FightPanel.y : panel.y) - 8f);
                GUI.Box(panel, GUIContent.none);
                float buttonWidth = Mathf.Min(178, panel.width * .32f);
                GUI.Label(new Rect(panel.x + 14, panel.y + 5, panel.width - buttonWidth - 24, 26),
                    AimingPistol ? "Мышь или правый стик — прицел · G — убрать пистолет" :
                    GamepadControls.Connected ? "Правый стик — обзор · R3 — режим" :
                    follow.OverheadView ? TopDownCamera.OverheadHint : "Мышь — обзор · Alt — курсор");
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
                GUI.Label(new Rect(panel.x + 14 + settingsWidth, panel.y + 34, panel.width - buttonWidth - settingsWidth - 24, 23),
                    follow.CursorMode ? "Esc — вернуться к управлению" : AimingPistol ? "WASD или левый стик — движение" : Group != null ? "ЛКМ — цель по курсору · ПКМ — блок" :
                    hero.FacingOpponent ? "Shift + WASD — убежать" : "ЛКМ — удар по курсору · ПКМ — блок");
                var nearby = driver.NearestVehicle();
                string hint = $"ЛКМ — удар · ПКМ — блок {FightSettings.BlockWindow:0.00} с · Пробел — рывок · Alt — меню";
                if (AimingPistol) hint = "ЛКМ или правый триггер — выстрел";
                else if (!rivals[0] && follow.OverheadView) hint = "G — достать пистолет · Пробел — рывок";
                if (nearby)
                    hint = nearby.TryGetComponent<VehicleInteractions>(out var doors) && doors.AccessDoor(hero.transform.position) != 0
                        ? "Подойди к левой передней двери и нажми E" : "E — сесть за руль";
                GUI.Label(new Rect(panel.x + 10, panel.y + 57, panel.width - buttonWidth - 20, 23), hint);
                SetEndlessWaves(GUI.Toggle(new Rect(panel.xMax - buttonWidth - 6, panel.y + 59, buttonWidth, 23),
                    endlessWaves, "Бесконечные волны"));
            }
        }

        void OnDisable()
        {
            if (follow) follow.HidePointerForAim(false);
            FightSettings.Save();
        }

        void OnDestroy()
        {
            Shots?.Dispose();
            foreach (var material in materials) Destroy(material);
        }
    }
}
