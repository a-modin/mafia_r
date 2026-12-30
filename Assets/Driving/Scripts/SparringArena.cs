using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    [DefaultExecutionOrder(100)]
    public sealed class SparringArena : MonoBehaviour
    {
        public GameObject heroPrefab;
        [SerializeField] ArticulatedBus ikarusPrefab;
        [SerializeField] GameObject pistolPrefab;
        [SerializeField] AudioClip pistolShot, magazineSound, releaseSound;
        [SerializeField, Min(0)] int spareMagazines = 24;
        public RuntimeAnimatorController heroController;
        WalkingPlayer hero;
        PistolController gun;
        internal PistolAim Pistol => gun.Pistol;
        internal PistolShots Shots => gun.Shots;
        internal bool AimingPistol => gun && gun.AimingPistol;
        bool HoldingPistol => gun && gun.HoldingPistol;
        internal void SelectPistol(bool selected) => gun.SelectPistol(selected);

        VehicleInput driver;
        TopDownCamera follow;
        DrivingHUD drivingHud;
        static readonly string[] SettingsTabs = { "Сцена", "Кровь", "Камера", "Авто" };
        int settingsTab;
        [SerializeField] Material snowMaterial;
        internal const string SnowKey = "Driving.Sparring.SnowCm";
        bool snowChanged;
        DeformableSnow snow;
        internal int SnowCm { get; private set; }
        internal float GroundHeight(Vector3 point) => SnowCm > 0 && snow
            ? Mathf.Max(0, snow.SnowHeight - snow.SampleDepth(point)) : 0;
        internal bool CarsVisible { get; private set; } = true;
        internal bool Gopniks => rivals[0];
        VehicleController FocusCar => driver.vehicle ? driver.vehicle : driver.TransitionVehicle;
        [SerializeField] BoxingOpponent gopnikPrefab;
        BoxingOpponent friendPrefab;
        readonly BoxingOpponent[] rivals = new BoxingOpponent[3];
        internal readonly List<ShotReaction> PracticeTargets = new(15);
        BoxingOpponent.StrikeEffects practiceEffects;
        internal SparringGroup Group { get; private set; }
        bool endlessWaves;
        Camera view;
        ArenaFloorReflection floorReflection;
        Renderer floorRenderer;
        internal bool IsFloor(Collider surface) => floorRenderer && surface.transform == floorRenderer.transform;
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
                float height = FightSettings.PanelHeight;
                return new Rect(panel.x, panel.y - height - 4, panel.width, height);
            }
        }
        Rect SettingsRect(float scale)
        {
            var rect = WorldAtmosphere.SettingsRect(scale);
            if (settingsTab == 0) rect.height = 180;
            return rect;
        }

        bool PointerOverSceneControls(Vector2 pixel)
        {
            float scale = WorldAtmosphere.SettingsScale;
            return SettingsRect(scale).Contains(pixel / scale) || PointerOverFightPanel(pixel);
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
                var nextPrefab = fallen.Fighter.animator.avatar == gopnikPrefab.GetComponent<WalkingPlayer>().animator.avatar
                    ? friendPrefab : gopnikPrefab;
                var next = BoxingOpponent.SpawnInArena(hero, nextPrefab, wave: true);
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

        internal void SetGopniks(bool enabled)
        {
            if (enabled == Gopniks || FocusCar) return;
            if (enabled)
            {
                ToggleOpponent();
                return;
            }
            SetEndlessWaves(false);
            ClearRivals();
            hero.ExitGuard();
            // Defeated fighters from previous waves no longer occupy a rival slot.
            foreach (var fallen in GetComponentsInChildren<BoxingOpponent>())
            {
                fallen.gameObject.SetActive(false);
                Destroy(fallen.gameObject);
            }
        }

        internal void SetCars(bool visible)
        {
            if (CarsVisible == visible || FocusCar) return;
            foreach (var car in driver.vehicles)
                if (car) car.gameObject.SetActive(visible);
            CarsVisible = visible;
        }

        internal void SelectSnow(int centimetres)
        {
            if (centimetres == SnowCm) return;
            SetSnow(centimetres);
            snowChanged = true;
        }

        void SaveSnow()
        {
            if (!snowChanged) return;
            PlayerPrefs.SetInt(SnowKey, SnowCm);
            PlayerPrefs.Save();
            snowChanged = false;
        }

        internal void SetSnow(int centimetres)
        {
            centimetres = Mathf.Clamp(centimetres, 0, Mathf.RoundToInt(DeformableSnow.MaxSnowHeight * 100f));
            if (SnowCm == centimetres) return;
            foreach (var pistol in GetComponentsInChildren<OpponentPistol>())
                pistol.AdjustSnow(SnowCm * .01f, centimetres * .01f);
            foreach (var hat in GetComponentsInChildren<LooseHat>())
                hat.AdjustSnow(SnowCm * .01f, centimetres * .01f);
            if (centimetres < SnowCm)
            {
                foreach (var blood in FindObjectsByType<BoxingBlood>(FindObjectsSortMode.None))
                    if (blood.gameObject.scene == gameObject.scene) blood.LowerStains(centimetres * .01f);
            }
            SnowCm = centimetres;
            floorReflection.enabled = SnowCm == 0;
            if (SnowCm == 0)
            {
                foreach (var car in driver.vehicles)
                    if (car && car.TryGetComponent<SnowWheelTracks>(out var tracks)) tracks.BreakTrails();
                snow.gameObject.SetActive(false);
                return;
            }

            if (!snow)
            {
                // Configure the map before Awake generates the tiles.
                var root = Child("Снег");
                root.SetActive(false);
                snow = root.AddComponent<DeformableSnow>();
                // Keep detail under the arena's brighter directional light.
                snow.material = new Material(snowMaterial) { color = new Color(.59f, .63f, .69f) };
                snow.material.SetColor("_TrackColor", new Color(.41f, .46f, .53f));
                materials.Add(snow.material);
                snow.squareSide = floorRenderer.transform.localScale.x;
                snow.extendRoads = false;
            }
            snow.SetSnowHeight(SnowCm * .01f);
            snow.gameObject.SetActive(true);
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
                var prefab = i == 1 ? friendPrefab : gopnikPrefab;
                rivals[i] = BoxingOpponent.SpawnInArena(hero, prefab, endlessWaves, direction);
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
            var pigeon = Instantiate(Resources.Load<GameObject>("CityPigeon"),
                new Vector3(1.1f, 0, 1.65f), Quaternion.Euler(0, -75, 0), transform);
            pigeon.name = "Голубь";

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
            follow.PointerOverSceneControls = PointerOverSceneControls;

            hero = Child("Игрок").AddComponent<WalkingPlayer>();
            hero.Arena = this;
            pigeon.AddComponent<WalkingPigeon>().Initialize(this);
            PlaceDog("CourtyardDog", "Бездомная собака", new Vector3(3.6f, 0, .6f), 145f);
            PlaceDog("BlackCourtyardDog", "Чёрная собака", new Vector3(5.8f, 0, -.75f), -145f);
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
            friendPrefab = Resources.Load<GameObject>("GopnikFriend").GetComponent<BoxingOpponent>();
            var gopnik = gopnikPrefab.GetComponent<WalkingPlayer>();
            PlaceSpectator("Зритель", gopnik, new Vector3(-2.2f, 0, 2.4f), armed: true);
            PlaceSpectator("Зритель 2", friendPrefab.GetComponent<WalkingPlayer>(), new Vector3(-3.6f, 0, 1.8f), armed: true);
            PlaceSpectator("Зритель 3", gopnik, new Vector3(-4.9f, 0, 2.7f), armed: true);

            void PlaceInRow(string label, string resource, int index)
            {
                var source = resource == null ? gopnik : Resources.Load<GameObject>(resource).GetComponent<WalkingPlayer>();
                PlaceSpectator(label, source, new Vector3(-.8f + index * 1.28f, 0, 4.5f));
            }
            PlaceInRow("Гопник", null, 0);
            PlaceInRow("Гопник в кожанке", "GopnikFriend", 1);
            PlaceInRow("Девушка", "YoungWoman", 2);
            PlaceInRow("Женщина", "BoxingGrandma", 3);
            PlaceInRow("Бабушка", "WalkingGrandmother", 4);
            PlaceInRow("Дедушка", "ElderlyMan", 5);
            PlaceInRow("ФСБ · пиджак", "FsbOfficer", 6);
            PlaceInRow("Милиционер", "MilitiaOfficer", 7);

            var friend = friendPrefab.GetComponent<WalkingPlayer>();
            PlaceSpectator("Гопник слева 1", gopnik, new Vector3(-6.5f, 0, 2.55f), yaw: 195f);
            PlaceSpectator("Гопник слева 2", friend, new Vector3(-7.65f, 0, 1.65f), yaw: 95f);
            PlaceSpectator("Гопник слева 3", gopnik, new Vector3(-6.25f, 0, 1f), yaw: -35f);

            // SceneModeSwitch keeps other modes loaded. Only use cars on this arena.
            var cars = new List<VehicleController>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var parked in root.GetComponentsInChildren<ParkedVehicle>())
                    cars.Add(parked.GetComponent<VehicleController>());
            if (ikarusPrefab)
            {
                // The bus origin is at the joint. Align its nose with the parking row.
                var bus = Instantiate(ikarusPrefab, new Vector3(11f, ArticulatedBus.GroundOffset + .08f, 16.7f),
                    Quaternion.Euler(0, 180, 0), transform);
                bus.name = "Икарус-280";
                bus.GetComponent<VehicleSnowCover>().ClearRoof();
                // The joint may be outside the camera and skip its first visibility update.
                bus.GetComponentInChildren<BusBellows>().RefreshShape(null);
                var vehicle = bus.GetComponent<VehicleController>();
                vehicle.ParkWithCurrentSteering();
                vehicle.SetEngineRunning(false);
                bus.GetComponent<VehicleInteractions>().SetParkedHeadlights(false);
                cars.Add(vehicle);
            }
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
            gun = gameObject.AddComponent<PistolController>();
            gun.Initialize(follow, pistolPrefab, pistolShot, magazineSound, releaseSound, spareMagazines);
            follow.target = hero.transform;
            SetSnow(PlayerPrefs.GetInt(SnowKey, 0));
        }

        internal void ArmOpponent(GameObject owner, Animator rig) => OpponentPistol.Equip(owner, rig, pistolPrefab);

        void PlaceDog(string resource, string label, Vector3 position, float yaw)
        {
            var dog = Instantiate(Resources.Load<GameObject>(resource), position, Quaternion.Euler(0, yaw, 0), transform);
            dog.name = label;
            dog.GetComponent<CourtyardDog>().Initialize(this);
        }

        void PlaceSpectator(string spectatorName, WalkingPlayer source, Vector3 offset, bool armed = false, float yaw = 180f)
        {
            // Share the character's damage and reactions without registering a fighting AI.
            var spectator = Child(spectatorName);
            spectator.transform.SetPositionAndRotation(offset + Vector3.up * source.controller.skinWidth,
                armed ? Quaternion.LookRotation(-offset) : Quaternion.Euler(0, yaw, 0));
            var model = Instantiate(source.visual, spectator.transform, false);
            CharacterMeshes.RegisterNpc(model.gameObject);
            var rig = model.GetComponent<Animator>();
            if (armed) ArmOpponent(spectator, rig);
            spectator.AddComponent<BulletSurface>().surface = BulletSurface.Kind.Person;
            var capsule = spectator.AddComponent<CapsuleCollider>();
            capsule.center = source.controller.center;
            capsule.height = source.controller.height;
            capsule.radius = source.controller.radius;
            PracticeTargets.Add(ShotReaction.Bind(capsule, rig));
        }

        internal void TryStrikeTarget(ShotReaction target)
        {
            if (target.Dead || !target.gameObject.activeInHierarchy || !hero.Attacking ||
                !BoxingOpponent.InReach(hero, target.transform)) return;
            var contact = BoxingOpponent.Contact(hero, target.transform, target.Rig, blocked: false);
            if (!contact.HasValue) return;
            var point = contact.Value;
            bool headHit = HeroPunch.IsHeadHit(target.HeadBone.position, point);
            target.TakeStrike(hero, point, headHit);
            practiceEffects ??= new BoxingOpponent.StrikeEffects(hero);
            practiceEffects.PlayImpact(headHit, point);
            practiceEffects.EmitBlood(point, hero.transform.forward, headHit && hero.IsKicking);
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

            // Stagger the targets along the parking lanes, leaving the ring clear.
            Stack(-3f, -7.5f, 2, -8f);
            Stack(3f, -11f, 1, 15f);
            Stack(7f, -17f, 2, 8f);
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
            var car = FocusCar;
            drivingHud.enabled = car;
            floorReflection.first = car ? car.transform : hero.transform;
            floorReflection.second = !car && rivals[0] ? rivals[0].transform : null;
            if (!hero.InGuard) aiming = false;
        }

        void DrawSceneSettings()
        {
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !FocusCar;
            SetGopniks(GUI.Toggle(new Rect(15, 54, 150, 25), Gopniks, "Гопники"));
            SetCars(GUI.Toggle(new Rect(175, 54, 150, 25), CarsVisible, "Машины"));
            GUI.enabled = enabled;
            GUI.Label(new Rect(15, 89, 310, 23), $"Снег · {SnowCm} см");
            int cm = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(15, 117, 310, 20),
                SnowCm, 0, DeformableSnow.MaxSnowHeight * 100f));
            SelectSnow(cm);
            if (GUIUtility.hotControl == 0) SaveSnow();
            GUI.Label(new Rect(15, 145, 315, 24), FocusCar ? "Для смены галочек выйди из машины" :
                "Спарринг · F4 — один, F6 — трое");
        }

        void OnGUI()
        {
            using var flatButtons = FlatButtons.Use();
            if (SceneModeSwitch.InterfaceVisible)
            {
                float scale = WorldAtmosphere.SettingsScale;
                var previous = GUI.matrix;
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                GUI.BeginGroup(SettingsRect(scale), GUI.skin.box);
                settingsTab = GUI.Toolbar(new Rect(10, 10, 320, 30), settingsTab, SettingsTabs);
                if (settingsTab == 0) DrawSceneSettings();
                else if (settingsTab == 1) FightSettings.DrawShotBlood(Shots.Blood);
                else if (settingsTab == 2) follow.DrawCameraSettings();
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
                    gun.SwitchingWeapon ? (gun.Selected ? "Достаёт пистолет" : "Убирает пистолет") :
                    AimingPistol && GamepadControls.Connected ? "Правый стик — прицел · с зажатой L1 — обзор" :
                    AimingPistol ? "Мышь — прицел · G — убрать пистолет" :
                    HoldingPistol ? "Пистолет в руке · G — убрать" :
                    GamepadControls.Connected ? "Правый стик — обзор · R3 — режим" :
                    follow.OverheadView ? TopDownCamera.ArmedHint : "Мышь — обзор · Alt — курсор");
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
                    follow.CursorMode ? "Esc — вернуться к управлению" : HoldingPistol ? "WASD или левый стик — движение" : Group != null ? "ЛКМ — цель по курсору · ПКМ — блок" :
                    hero.FacingOpponent ? "Shift + WASD — убежать" : "ЛКМ — удар по курсору · ПКМ — блок");
                var nearby = driver.NearestVehicle();
                string hint = $"ЛКМ — удар · ПКМ — блок {FightSettings.BlockWindow:0.00} с · Пробел — рывок · Alt — меню";
                if (gun.SwitchingWeapon) hint = "Колесо / G / L1 / R1 — сменить оружие";
                else if (AimingPistol) hint = "ЛКМ / R2 — выстрел · R / □ — перезарядка";
                else if (HoldingPistol) hint = gun.CanAimPistol ? "Зажми ПКМ / L2 для прицеливания" : follow.OverheadView ? "Перейди на шаг, чтобы стрелять" : "Для стрельбы включи вид сверху";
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
            SaveSnow();
            FightSettings.Save();
        }

        void OnDestroy()
        {
            practiceEffects?.Dispose();
            foreach (var material in materials) Destroy(material);
        }
    }
}
