using System;
using System.Linq;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class KhrushchevkaWorkshop : MonoBehaviour
    {
        public bool panelFacade, flatRoof, tripleLandingWindows;
        bool displayedPanelFacade, displayedFlatRoof, displayedTripleLandingWindows;
        internal static readonly string[] LandingWindowLabels = { "Двустворчатое", "Три узких" };
        static readonly string[] Facades = { "Кирпичная", "Панельная" };
        static readonly string[] CompactRoofs = { "Скатная", "Плоская" };
        static readonly string[] Roofs = { "Скатная · металл", "Плоская · рубероид" };
        [SerializeField] internal bool gazoprovod;
        internal enum Family { Khrushchevka, Gazoprovod, School }
        internal static readonly string[] Families = { "Хрущёвки", "Девятиэтажки", "Школа" };
        readonly ModelSettings[] variants = new ModelSettings[Families.Length];
        // Zero in older scenes and layouts denotes a residential building.
        [SerializeField] internal int schoolBays;
        [SerializeField] internal int schoolFloors = SchoolDefaultFloors;
        internal bool IsSchool => schoolBays > 0;
        internal Family CurrentFamily => IsSchool ? Family.School : gazoprovod ? Family.Gazoprovod : Family.Khrushchevka;
        internal const int SchoolMin = 6, SchoolMax = 18, SchoolDefault = 9;
        internal const float SchoolPitch = 2.64f;
        internal const int SchoolMinFloors = 1, SchoolMaxFloors = 5, SchoolDefaultFloors = 4;
        // The first saved schools had four storeys and no floor count in the recipe.
        internal static int ResolveSchoolFloors(int floors) =>
            floors == 0 ? SchoolDefaultFloors : Mathf.Clamp(floors, SchoolMinFloors, SchoolMaxFloors);
        internal int SchoolFloors => IsSchool ? ResolveSchoolFloors(schoolFloors) : 0;
        internal const int SchoolEndBays = 4;
        internal const int SchoolEntranceBays = 2;
        internal int FirstEntranceBay => (schoolBays - SchoolEntranceBays) / 2;
        internal float SchoolEntryX => (FirstEntranceBay + SchoolEntranceBays * .5f) * SchoolPitch - HouseLength / 2;
        int SchoolWindowsPerRow => 2 * (schoolBays + SchoolEndBays) - 1;
        internal string SchoolTitle => $"Школа · {SchoolFloors} {(SchoolFloors == 1 ? "этаж" : SchoolFloors < 5 ? "этажа" : "этажей")}";
        internal string SchoolDescription => $"{SchoolTitle} · Окон на фасаде {schoolBays * SchoolFloors - SchoolEntranceBays}";
        internal float SchoolRoofY => KhrushchevkaWorkshopModel.SchoolHeightFor(SchoolFloors);
        internal float ViewHeight => IsSchool ? (SchoolRoofY + 2.7f) * .5f : gazoprovod ? 13.5f : 7.3f;
        internal const int NineBays = 20;
        internal const float NineBayWidth = 3.2f;
        internal const int NineFloors = 9;
        internal const int NineEntrances = 2;
        [Range(3, 8)] public int entrances = 4;
        internal int Sections => IsSchool ? 0 : gazoprovod ? NineEntrances : Mathf.Clamp(entrances, 3, 8);
        internal int BalconyCount => IsSchool ? 0 : gazoprovod ? (NineFloors - 2) * 2 : Sections * 8;
        internal int EligibleWindowCount => IsSchool ? 0 : gazoprovod ? NineBays * 2 - NineEntrances : Sections * 6 + 4;
        internal int ApartmentWindowCount => IsSchool ? SchoolWindowsPerRow * SchoolFloors - SchoolEntranceBays : gazoprovod ? NineBays * 2 * NineFloors - NineEntrances : EligibleWindowCount * 5;
        internal float HouseLength => IsSchool ? schoolBays * SchoolPitch : gazoprovod ? NineBays * NineBayWidth : Sections * 14f;

        internal void ResizeWalkway()
        {
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.name == "Дорожка перед подъездами")
                {
                    var scale = root.transform.localScale;
                    scale.x = HouseLength + 7f;
                    root.transform.localScale = scale;
                    var position = root.transform.localPosition;
                    position.z = IsSchool ? -12.45f : -8.15f;
                    root.transform.localPosition = position;
                    // The preview path is a scaled cube. Keep the concrete grain square at the foot of the stairs.
                    if (root.TryGetComponent<Renderer>(out var path))
                    {
                        MaterialPropertyBlock block = null;
                        if (IsSchool)
                        {
                            block = new MaterialPropertyBlock();
                            block.SetVector("_MainTex_ST", new Vector4(scale.x / scale.z, 1, 0, 0));
                        }
                        path.SetPropertyBlock(block);
                    }
                    break;
                }
        }

        public int seed = 447;
        [Range(0, 1)] public float glazing = .25f;
        [Range(0, 1)] public float grilles = .9f;
        [Range(0, 1)] public float wear = .50f;
        [Range(0, 1)] public float litWindows = .32f;
        [Range(0, 1)] public float night;
        [Range(0, 1)] public float roofWear = .25f;
        [Range(0, 1)] public float downpipeWear = .12f;
        [Range(0, 1)] public float snowAmount = 1f;
        [Range(0, 1)] public float icicleAmount = 1f;
        [SerializeField, HideInInspector] internal WorkshopMaterials palette;
        [SerializeField, HideInInspector] internal GameObject courtyardBenchPrefab;

        [SerializeField, HideInInspector] internal bool placedInWorld;
        [SerializeField, HideInInspector] internal int houseNumber = 12;
        internal WorldAtmosphere atmosphere;
        GameObject preview;
        MeshFilter garlands;
        Mesh[] previewMeshes = Array.Empty<Mesh>();
        WorkshopMaterials previewMaterials;
        ApartmentLights apartmentLights;
        int displayedSections, displayedSchoolBays, displayedSchoolFloors, displayedSeed, displayedGlazing, displayedGrilles, displayedLitWindows;
        bool refreshRequested;
        Camera orbitCamera;
        BenchMetalWear[] courtyardBenches;
        internal BenchMetalWear[] CourtyardBenches => courtyardBenches;
        internal bool RemovedFromLayout { get; set; }
        float displayedBenchSnow = -1f;
        readonly OrbitCamera orbit = new();
        bool orbitDrag, freeCamera, editingSeed;
        TopDownCamera flight;
        float orbitFov, orbitNearClip;
        float? savedShadowDistance;
        Vector2 panelScroll;
        internal static Rect ControlsArea => PanelBounds(Screen.width, Screen.height);

        internal static Rect PanelBounds(float width, float height)
        {
            // Keep the same margins and native GUI scale as the courtyard editor.
            const float top = 144f;
            return new Rect(16f, top, Mathf.Clamp(width - 32f, 1f, 340f),
                Mathf.Clamp(height - top - 10f, 1f, 600f));
        }

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            if (placedInWorld)
            {
                if (!atmosphere)
                    foreach (var root in gameObject.scene.GetRootGameObjects())
                        if ((atmosphere = root.GetComponentInChildren<WorldAtmosphere>(true))) break;
            }
            else SceneManager.activeSceneChanged += OnActiveSceneChanged;
            RefreshRuntime();
        }

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SetFreeCamera(false);
            orbitDrag = false;
            if (savedShadowDistance.HasValue)
            {
                QualitySettings.shadowDistance = savedShadowDistance.Value;
                savedShadowDistance = null;
            }
        }

        void OnDestroy()
        {
            ClearModel();
            if (previewMaterials == null) return;
            foreach (var material in previewMaterials.PreviewInstances()) Destroy(material);
        }

        void OnActiveSceneChanged(Scene previous, Scene next)
        {
            if (next == gameObject.scene) SetLighting(next, night);
            else SetFreeCamera(false);
        }

        void LateUpdate()
        {
            if (refreshRequested)
            {
                refreshRequested = false;
                RefreshRuntime();
            }
            if (SceneManager.GetActiveScene() == gameObject.scene)
            {
                if (placedInWorld && preview)
                {
                    bool christmas = atmosphere && atmosphere.ChristmasEnabled;
                    if (christmas && !garlands) garlands = apartmentLights.CreateGarlands();
                    if (garlands && garlands.gameObject.activeSelf != christmas)
                        garlands.gameObject.SetActive(christmas);
                }
                if (!placedInWorld) apartmentLights?.Tick(Time.deltaTime, night);
                if (!placedInWorld) UpdateCamera();
                else if (atmosphere && !Mathf.Approximately(night, atmosphere.NightAmount))
                {
                    night = atmosphere.NightAmount;
                    previewMaterials.Apply(wear, night, roofWear);
                    KhrushchevkaWorkshopModel.UpdateEntranceLights(preview, night);
                }
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && flight) flight.ReleaseCursor();
        }

        internal void SetFreeCamera(bool enabled)
        {
            if (enabled == freeCamera || placedInWorld) return;
            if (enabled)
            {
                if (!orbitCamera) return;
                // Drive the same controller manually, without its game follow/update loop.
                if (!flight)
                {
                    flight = orbitCamera.gameObject.AddComponent<TopDownCamera>();
                    flight.enabled = false;
                }
                orbitFov = orbitCamera.fieldOfView;
                orbitNearClip = orbitCamera.nearClipPlane;
                orbitCamera.fieldOfView = 60f;
                orbitCamera.nearClipPlane = .1f;
            }
            else
            {
                if (flight) flight.ReleaseCursor();
                if (orbitCamera)
                {
                    orbitCamera.fieldOfView = orbitFov;
                    orbitCamera.nearClipPlane = orbitNearClip;
                    orbit.Move(orbitCamera, Vector2.zero, Vector2.zero, 0f, 0f, transform.position.y + .25f);
                }
            }
            orbitDrag = false;
            freeCamera = enabled;
        }

        void UpdateCamera()
        {
            if (!orbitCamera)
            {
                foreach (var root in gameObject.scene.GetRootGameObjects())
                    if (root.TryGetComponent(out orbitCamera)) break;
                if (!orbitCamera) return;

                var pivot = transform.TransformPoint(new Vector3(0, ViewHeight, 0));
                var angles = orbitCamera.transform.eulerAngles;
                orbit.SetTarget(pivot, Vector3.Distance(orbitCamera.transform.position, pivot));
                orbit.SetAngles(angles.y, Mathf.DeltaAngle(0f, angles.x));
                if (gazoprovod || IsSchool) FrameModel();
            }

            Vector3 mouse = DesktopInput.Position;
            var pointer = new Vector2(mouse.x, Screen.height - mouse.y);
            bool overView = !SceneModeSwitch.InterfaceVisible || (!ControlsArea.Contains(pointer) && !SceneModeSwitch.ToolbarArea.Contains(pointer));
            bool typing = editingSeed && SceneModeSwitch.InterfaceVisible;
            if (!typing && DesktopInput.Pressed(Key.F)) SetFreeCamera(!freeCamera);
            if (freeCamera)
            {
                if (typing || !Application.isFocused) flight.ReleaseCursor();
                else flight.MoveFreeCamera(orbitCamera.transform, GamepadControls.Current, Time.unscaledDeltaTime, overView);
            }
            else
            {
                if (!DesktopInput.LeftHeld && !DesktopInput.RightHeld) orbitDrag = false;
                if (overView && (DesktopInput.LeftPressed || DesktopInput.RightPressed)) orbitDrag = true;
                orbit.ReadInput(orbitCamera, orbitDrag, overView, transform.position.y + .25f);
            }
            savedShadowDistance ??= QualitySettings.shadowDistance;
            float distanceToHouse = Vector3.Distance(orbitCamera.transform.position, transform.TransformPoint(0, ViewHeight, 0));
            QualitySettings.shadowDistance = Mathf.Max(savedShadowDistance.Value, distanceToHouse + HouseLength / 2 + 8f);
        }

        enum View { Whole, End, Front, Entrance, Roof }
        View currentView;

        void FrameModel(View view = View.Whole)
        {
            if (!orbitCamera || placedInWorld) return;
            SetFreeCamera(false);
            currentView = view;
            if (view == View.Entrance)
            {
                orbit.SetTarget(transform.TransformPoint(SchoolEntryX, 2.4f, -8.6f), 10f);
                orbit.SetAngles(-18, 2);
                return;
            }
            bool end = view == View.End, front = view == View.Front, roof = view == View.Roof;
            float halfHeight = roof ? 6.5f : ViewHeight;
            float radius = Mathf.Max(halfHeight, (end ? 6 : HouseLength / 2) / orbitCamera.aspect);
            float distance = radius * 1.22f / Mathf.Tan(orbitCamera.fieldOfView * Mathf.Deg2Rad / 2) + (end ? 1.5f : roof ? 6 : 13f);
            var pivot = transform.TransformPoint(end ? -HouseLength / 2 : 0, roof ? SchoolRoofY + .7f : halfHeight, 0);
            orbit.SetTarget(pivot, distance);
            if (roof) orbit.SetAngles(16, 43);
            else orbit.SetAngles(front ? 0 : end ? 78 : IsSchool ? 24 : 32, front ? 0 : end ? 2 : 8);
            orbit.Move(orbitCamera, Vector2.zero, Vector2.zero, 0, 0, transform.position.y + .25f);
        }

        internal void SwitchFamily(Family family)
        {
            if (family == CurrentFamily || placedInWorld) return;
            variants[(int)CurrentFamily] = CaptureSettings();
            ApplyModelSettings(variants[(int)family] ?? (family switch
            {
                Family.School => ModelSettings.School(),
                Family.Gazoprovod => ModelSettings.Gazoprovod(),
                _ => new ModelSettings { entrances = 4, seed = 447, glazing = .25f,
                    grilles = .9f, wear = .5f, roofWear = .25f, downpipeWear = .12f, litWindows = .32f, icicleAmount = 1 }
            }));
            FrameModel();
        }

        KhrushchevkaWorkshopModel preparedModel;

        internal System.Collections.IEnumerator PrepareCityHouse()
        {
            previewMaterials = palette.CreatePreview(wear, night, roofWear, snowAmount, icicleAmount, downpipeWear, houseNumber);
            apartmentLights = new ApartmentLights(seed, placedInWorld);
            var model = new KhrushchevkaWorkshopModel(this, previewMaterials, apartmentLights);
            foreach (var step in model.PrepareAsync()) yield return step;
            if (!model.Prepared) yield break;
            // Prepare each entrance independently before publishing the root.
            // OnEnable used to rebuild all snow and room indices in one frame.
            yield return 0;
            courtyardBenches = model.Prepared.GetComponentsInChildren<BenchMetalWear>(true);
            displayedBenchSnow = snowAmount;
            foreach (var bench in courtyardBenches)
            {
                bench.SetSnowDepth(BenchSnow.MaxDepth * displayedBenchSnow);
                yield return 0;
            }
            displayedLitWindows = -1;
            SetLitWindows(litWindows);
            preparedModel = model;
            yield return -1;
        }

        internal void RefreshRuntime()
        {
            if (palette?.windowGlass == null) return;
            previewMaterials ??= palette.CreatePreview(wear, night, roofWear, snowAmount, icicleAmount, downpipeWear, houseNumber);
            previewMaterials.downpipe.SetFloat("_Wear", downpipeWear);
            previewMaterials.ice.SetFloat("_Amount", icicleAmount);
            previewMaterials.snow.SetFloat("_Amount", snowAmount);
            previewMaterials.Apply(wear, night, roofWear);
            int balconyCount = Count(BalconyCount, glazing);
            int grilleCount = Count(EligibleWindowCount, grilles);
            if (!preview || apartmentLights == null || Sections != displayedSections || schoolBays != displayedSchoolBays ||
                SchoolFloors != displayedSchoolFloors || seed != displayedSeed || balconyCount != displayedGlazing ||
                grilleCount != displayedGrilles || panelFacade != displayedPanelFacade || flatRoof != displayedFlatRoof ||
                tripleLandingWindows != displayedTripleLandingWindows)
            {
                if (!placedInWorld) ResizeWalkway();
                displayedSections = Sections;
                displayedSchoolBays = schoolBays;
                displayedSchoolFloors = SchoolFloors;
                displayedPanelFacade = panelFacade;
                displayedFlatRoof = flatRoof;
                displayedTripleLandingWindows = tripleLandingWindows;
                ClearModel();
                var model = preparedModel;
                if (model != null)
                {
                    preview = model.Prepared;
                    preparedModel = null;
                }
                else
                {
                    apartmentLights = new ApartmentLights(seed, placedInWorld);
                    model = new KhrushchevkaWorkshopModel(this, previewMaterials, apartmentLights);
                    preview = model.Build();
                }
                previewMeshes = model.OwnedMeshes();
                if (model.Prepared != preview)
                {
                    courtyardBenches = placedInWorld ? preview.GetComponentsInChildren<BenchMetalWear>(true) : null;
                    displayedBenchSnow = -1f;
                    displayedLitWindows = -1;
                }
                SceneManager.MoveGameObjectToScene(preview, gameObject.scene);
                preview.transform.SetParent(transform, false);
                preview.SetActive(true);
                displayedSeed = seed;
                displayedGlazing = balconyCount;
                displayedGrilles = grilleCount;
                if (placedInWorld && atmosphere) atmosphere.NotifyHouseObjectsChanged();
            }
            if (courtyardBenches != null && displayedBenchSnow != snowAmount)
            {
                displayedBenchSnow = snowAmount;
                foreach (var bench in courtyardBenches)
                    bench.SetSnowDepth(BenchSnow.MaxDepth * snowAmount);
            }
            SetLitWindows(litWindows);
            KhrushchevkaWorkshopModel.UpdateEntranceLights(preview, night);
            if (!placedInWorld) SetLighting(gameObject.scene, night);
        }

        internal void SetLitWindows(float fraction)
        {
            litWindows = Mathf.Clamp01(fraction);
            int litCount = Count(ApartmentWindowCount, litWindows);
            if (apartmentLights == null || litCount == displayedLitWindows) return;
            apartmentLights.SetTarget(litWindows);
            displayedLitWindows = litCount;
        }

        void ClearModel()
        {
            if (!preview) return;
            if (garlands) Destroy(garlands.sharedMesh);
            garlands = null;
            preview.SetActive(false);
            foreach (var mesh in previewMeshes)
                if (mesh) Destroy(mesh);
            previewMeshes = Array.Empty<Mesh>();
            Destroy(preview);
            preview = null;
        }

        void OnGUI()
        {
            if (!SceneModeSwitch.InterfaceVisible) return;
            if (placedInWorld || SceneManager.GetActiveScene() != gameObject.scene) return;
            using var flatButtons = FlatButtons.Use();
            if (Event.current.type == EventType.MouseDown && !ControlsArea.Contains(Event.current.mousePosition))
                GUI.FocusControl(null);
            GUILayout.BeginArea(ControlsArea, GUI.skin.box);
            var family = (Family)GUILayout.Toolbar((int)CurrentFamily, Families);
            if (family != CurrentFamily)
            {
                GUI.FocusControl(null);
                panelScroll = Vector2.zero;
                SwitchFamily(family);
                GUIUtility.ExitGUI();
            }
            panelScroll = GUILayout.BeginScrollView(panelScroll, false, false);
            if (gazoprovod || IsSchool)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Весь дом")) FrameModel();
                if (IsSchool && GUILayout.Button("Фасад")) FrameModel(View.Front);
                if (IsSchool && GUILayout.Button("Вход")) FrameModel(View.Entrance);
                if (GUILayout.Button(IsSchool ? "Торец" : "Торец с лоджиями")) FrameModel(View.End);
                if (IsSchool && GUILayout.Button("Крыша")) FrameModel(View.Roof);
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button(freeCamera ? "Вернуть орбиту · F" : "Свободная камера · F"))
            {
                GUI.FocusControl(null);
                SetFreeCamera(!freeCamera);
            }
            if (freeCamera)
            {
                GUILayout.Label("WASD · движение    ПКМ · обзор");
                GUILayout.Label("Q / E · вниз / вверх    Shift · быстрее");
            }
            DrawModelSettings(true);
            editingSeed = GUI.GetNameOfFocusedControl() == "House seed";
            GUILayout.Label("Клик по форточке · открыть / закрыть");
            GUILayout.Label("Клик под форточкой · вся створка");
            GUILayout.Label("Клик по двери · открыть / закрыть");
            if (!freeCamera)
            {
                GUILayout.Label("Мышь / стик · вращение");
                GUILayout.Label("Колёсико · приближение");
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        [Serializable]
        internal sealed class ModelSettings
        {
            public int seed, entrances, schoolBays, schoolFloors;
            internal static ModelSettings School() => new()
            {
                schoolBays = SchoolDefault, schoolFloors = SchoolDefaultFloors, seed = 1162, panelFacade = true, flatRoof = true,
                wear = .32f, roofWear = .35f, litWindows = .08f
            };
            public bool gazoprovod;
            internal static ModelSettings Gazoprovod() => new()
            {
                gazoprovod = true, entrances = NineEntrances, seed = 1973, panelFacade = true, flatRoof = true,
                glazing = 1, grilles = .38f, wear = .46f, roofWear = .35f, litWindows = .32f, icicleAmount = .24f
            };
            public bool panelFacade, flatRoof, tripleLandingWindows;
            public float glazing, grilles, wear, litWindows, roofWear, downpipeWear, icicleAmount;

            internal ModelSettings Variant()
            {
                var copy = (ModelSettings)MemberwiseClone();
                copy.seed = System.Guid.NewGuid().GetHashCode();
                return copy;
            }
        }

        internal ModelSettings CaptureSettings() => new()
        {
            panelFacade = panelFacade, flatRoof = flatRoof, tripleLandingWindows = tripleLandingWindows,
            schoolBays = schoolBays, schoolFloors = SchoolFloors, gazoprovod = gazoprovod, seed = seed, entrances = Sections,
            glazing = glazing, grilles = IsSchool ? 0 : grilles, wear = wear,
            litWindows = litWindows, roofWear = roofWear, downpipeWear = downpipeWear, icicleAmount = icicleAmount
        };

        internal void ApplyModelSettings(ModelSettings settings)
        {
            if (settings == null) return;
            schoolBays = settings.schoolBays > 0 ? Mathf.Clamp(settings.schoolBays, SchoolMin, SchoolMax) : 0;
            schoolFloors = ResolveSchoolFloors(settings.schoolFloors);
            gazoprovod = !IsSchool && settings.gazoprovod;
            panelFacade = IsSchool || gazoprovod || settings.panelFacade;
            flatRoof = IsSchool || gazoprovod || settings.flatRoof;
            tripleLandingWindows = settings.tripleLandingWindows;
            seed = settings.seed;
            entrances = gazoprovod ? NineEntrances : Mathf.Clamp(settings.entrances, 3, 8);
            glazing = Mathf.Clamp01(settings.glazing);
            grilles = IsSchool ? 0 : Mathf.Clamp01(settings.grilles);
            wear = Mathf.Clamp01(settings.wear);
            litWindows = Mathf.Clamp01(settings.litWindows);
            roofWear = Mathf.Clamp01(settings.roofWear);
            downpipeWear = Mathf.Clamp01(settings.downpipeWear);
            icicleAmount = Mathf.Clamp01(settings.icicleAmount);
            refreshRequested = true;
        }

        internal bool DrawModelSettings(bool workshop)
        {
            var before = CaptureSettings();
            if (IsSchool)
            {
                GUILayout.Label(SchoolDescription);
                schoolFloors = Mathf.RoundToInt(Slider($"Этажей · {SchoolFloors}", SchoolFloors, SchoolMinFloors, SchoolMaxFloors));
                schoolBays = Mathf.RoundToInt(Slider($"Окон в ряду · {schoolBays}", schoolBays, SchoolMin, SchoolMax));
                if (workshop && !freeCamera && (SchoolFloors != before.schoolFloors || schoolBays != before.schoolBays))
                    FrameModel(currentView);
            }
            else if (gazoprovod) GUILayout.Label("Газопровод, 9к1  ·  9 этажей  ·  2 подъезда");
            else
            {
                panelFacade = GUILayout.Toolbar(panelFacade ? 1 : 0, Facades) == 1;
                var roofLabels = workshop && ControlsArea.width < 330f ? CompactRoofs : Roofs;
                flatRoof = GUILayout.Toolbar(flatRoof ? 1 : 0, roofLabels) == 1;
                GUILayout.Label("Окна над подъездами");
                tripleLandingWindows = GUILayout.Toolbar(tripleLandingWindows ? 1 : 0, LandingWindowLabels) == 1;
            }
            bool styleChanged = panelFacade != before.panelFacade || flatRoof != before.flatRoof ||
                tripleLandingWindows != before.tripleLandingWindows;
            if (styleChanged) refreshRequested = true;
            seed = ChangeSeed(seed);
            if (!gazoprovod && !IsSchool) entrances = Mathf.RoundToInt(Slider($"Подъезды · {Sections}", Sections, 3f, 8f));
            if (!IsSchool) glazing = Slider($"Остекление балконов · {Count(BalconyCount, glazing)}/{BalconyCount}", glazing);
            if (!IsSchool) grilles = Slider($"Решётки на окнах · {Count(EligibleWindowCount, grilles)}/{EligibleWindowCount}", grilles);
            wear = Slider($"Износ фасада · {Mathf.RoundToInt(wear * 100)}%", wear);
            roofWear = Slider($"Износ крыши · {Mathf.RoundToInt(100f * roofWear)}%", roofWear);
            if (!gazoprovod && !IsSchool) downpipeWear = Slider($"Износ водостоков · {Mathf.RoundToInt(100f * downpipeWear)}%", downpipeWear);
            if (workshop) snowAmount = Slider($"Снег · {Mathf.RoundToInt(100f * snowAmount)}%", snowAmount);
            if (!IsSchool) icicleAmount = Slider($"Сосульки · {Mathf.RoundToInt(icicleAmount * 100f)}%", icicleAmount);
            litWindows = Slider($"Свет в окнах · {Mathf.RoundToInt(litWindows * 100)}%", litWindows);
            if (workshop) night = Slider("День / ночь", night);
            if (GUILayout.Button("Новый вариант"))
            {
                seed = Guid.NewGuid().GetHashCode();
                seedText = null;
                refreshRequested = true;
            }
            return styleChanged || schoolBays != before.schoolBays || SchoolFloors != before.schoolFloors ||
                seed != before.seed || Sections != before.entrances || glazing != before.glazing ||
                grilles != before.grilles || wear != before.wear || litWindows != before.litWindows ||
                roofWear != before.roofWear || downpipeWear != before.downpipeWear || icicleAmount != before.icicleAmount;
        }

        string seedText;
        int seedValue;
        int ChangeSeed(int value)
        {
            if (value != seedValue) seedText = value.ToString();
            seedValue = value;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", GUILayout.Width(41));
            GUI.SetNextControlName("House seed");
            seedText = GUILayout.TextField(seedText ?? value.ToString(), 11);
            GUILayout.EndHorizontal();
            if (!int.TryParse(seedText, out int next)) return value;
            if (next != value) refreshRequested = true;
            seedValue = next;
            return next;
        }

        float Slider(string label, float value, float min = 0f, float max = 1f)
        {
            GUILayout.Label(label);
            float next = GUILayout.HorizontalSlider(value, min, max);
            if (next != value) refreshRequested = true;
            return next;
        }

        static int Count(int slots, float ratio) => Mathf.RoundToInt(slots * Mathf.Clamp01(ratio));

        internal static void SetLighting(Scene scene, float night)
        {
            if (scene != SceneManager.GetActiveScene()) return;
            var daySky = new Color(.68f, .74f, .79f);
            var nightSky = new Color(.048f, .064f, .10f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.Lerp(new Color(.51f, .54f, .58f),
                new Color(.20f, .23f, .29f), night);
            RenderSettings.fog = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out Camera camera))
                    camera.backgroundColor = Color.Lerp(daySky, nightSky, night);
                if (root.TryGetComponent(out Light light))
                {
                    light.color = Color.Lerp(new Color(1f, .94f, .84f), new Color(.61f, .72f, 1f), night);
                    light.intensity = Mathf.Lerp(.86f, .20f, night);
                }
            }
        }
    }
}
