using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Driving
{
    public sealed class ModelViewer : MonoBehaviour
    {
        [Serializable] public class Entry { public string category, label; public GameObject prefab; public bool supportsSandboxDamage, supportsPropSnow; public AnimationClip[] animations; }
        public Entry[] entries;
        public Material heroMaterial;
        public Shader wireShader;
        enum DisplayMode { Textured, Solid, Wire, ClayWire }
        DisplayMode displayMode;
        Material solidMaterial;
        readonly List<Renderer> modelRenderers = new List<Renderer>();
        readonly List<Material[]> originalMaterials = new List<Material[]>();
        Vector2 pressPosition;
        bool pendingPanelClick;
        Camera viewCamera;
        GameObject current;
        VehicleInteractions interactions;
        public Material[] sedanColours;
        VehiclePaint paint;
        SandboxDamage sandboxDamage;
        MarketCrate marketCrate;
        RowanTree rowan;
        int rowanSeed = 1, rowanStems = 3, rowanBunches = 7, rowanLevel, rowanTriangles;
        float rowanHeight = RowanTree.Height, rowanSpread = 1, berrySize = 1, rowanSnowDepth = .05f;
        LindenTree linden;
        int lindenSeed = 1, lindenShoots = 4, lindenLevel, lindenTriangles;
        float lindenHeight = LindenTree.Height, lindenDiameter = LindenTree.Diameter, lindenSpread = 1;
        static readonly string[] TreeLevels = { "LOD 0", "LOD 1", "LOD 2" };
        SpruceTrunk spruce;
        float spruceHeight = 24f, spruceDiameter = .84f;
        int spruceSeed = 1, spruceTiers = 20;
        float branchSpread = 1f;
        bool showBranches = true, showFoliage = true;
        float foliageDensity = 1f;
        bool inspectBark;
        KioskPreview kioskPreview;
        TrafficLightModel trafficLight;
        bool signalCloseUp;
        TrafficLightModel.Settings signalSettings = TrafficLightModel.Settings.Default;
        MetalGarage garage;
        PO2Fence fence;
        PhoneBooth booth;
        ShellGarage shell;
        GarageDents dents;
        int sandboxDamagePercent;
        CourtyardPropSnow propSnow;
        float propSnowDepth;
        float lindenSnowDepth = .05f;
        bool showCrateSnow;
        float crateSnowDepth = .03f;
        float signalSnowDepth = .035f;
        float SnowDepth => rowan ? rowanSnowDepth : linden ? lindenSnowDepth : trafficLight ? signalSnowDepth : marketCrate ? (showCrateSnow ? crateSnowDepth : 0f) : propSnowDepth;
        VehicleGrime grime;
        VehicleSnowCover snow;
        Animator animator;
        PlayableGraph graph;
        readonly OrbitCamera orbit = new();
        int selected = -1, animationIndex = -1;
        Vector2 listScroll, controlsScroll;
        bool headlights;
        GUIStyle heading, small, button, selectedButton, panel;
        static float PanelWidth => Mathf.Min(272f, Screen.width * .22f);

        public static float FitDistance(Vector3 size, float fieldOfView, float aspect)
        {
            float radius = Mathf.Max(.01f, size.magnitude * .5f);
            float halfVertical = fieldOfView * Mathf.Deg2Rad * .5f;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(halfVertical) * Mathf.Max(.1f, aspect));
            return radius / Mathf.Sin(Mathf.Min(halfVertical, halfHorizontal)) * 1.12f;
        }
        void Start()
        {
            viewCamera = Camera.main;
            var catalog = new List<Entry>(entries ?? Array.Empty<Entry>());
            if (!catalog.Exists(e => e.label == SpruceTrunk.Label))
                catalog.Insert(catalog.FindLastIndex(e => e.category == "Деревья") + 1,
                    new Entry { category = "Деревья", label = SpruceTrunk.Label });
            if (!catalog.Exists(e => e.label == RowanTree.Label))
                catalog.Insert(catalog.FindLastIndex(e => e.category == "Деревья") + 1,
                    new Entry { category = "Деревья", label = RowanTree.Label });
            if (!catalog.Exists(e => e.label == LindenTree.Label))
                catalog.Insert(catalog.FindLastIndex(e => e.category == "Деревья") + 1,
                    new Entry { category = "Деревья", label = LindenTree.Label });
            var cratePrefab = Resources.Load<GameObject>("MarketCrate/Crate");
            if (cratePrefab)
            {
                if (!catalog.Exists(e => e.label == "Деревянный ящик"))
                    catalog.Add(new Entry { category = "Окружение", label = "Деревянный ящик", prefab = cratePrefab });
                if (!catalog.Exists(e => e.label == BurntCrate.Label))
                    catalog.Insert(catalog.FindIndex(e => e.label == "Деревянный ящик") + 1,
                        new Entry { category = "Окружение", label = BurntCrate.Label });
            }
            void AddBooth(string resource, string label)
            {
                var prefab = Resources.Load<GameObject>(resource);
                if (prefab && !catalog.Exists(e => e.label == label))
                    catalog.Add(new Entry { category = "Окружение", label = label, prefab = prefab, supportsPropSnow = true });
            }
            AddBooth(PhoneBooth.Resource, PhoneBooth.Label);
            AddBooth(PhoneBooth.OpenResource, PhoneBooth.OpenLabel);
            entries = catalog.ToArray();
            Select(0);
        }
        void OnEnable()
        {
            // After a script reload Unity restores the selection but not the runtime renderer caches.
            if ((spruce || rowan || linden) && modelRenderers.Count == 0)
            {
                Select(selected);
                return;
            }
            if (!marketCrate || modelRenderers.Count != 0) return;
            bool pallet = marketCrate.IsPallet;
            int rows = marketCrate.Rows;
            float wear = marketCrate.Wear;
            int broken = marketCrate.Broken, missing = marketCrate.Missing;
            int layout = marketCrate.LayoutSeed;
            Select(selected, layout);
            marketCrate.SetLayout(rows, layout, broken, missing, pallet);
            marketCrate.SetWear(wear);
            Frame();
        }
        void OnDestroy() { kioskPreview?.Release(); if (graph.IsValid()) graph.Destroy(); if (solidMaterial) Destroy(solidMaterial); }
        internal void Select(int index, int layout = 0)
        {
            if (graph.IsValid()) graph.Destroy();
            pendingPanelClick = false;
            modelRenderers.Clear(); originalMaterials.Clear();
            if (current) Destroy(current);
            selected = index; animationIndex = -1; headlights = false;
            var entry = entries[index];
            sandboxDamage = null;
            marketCrate = null;
            if (spruce || rowan || linden || trafficLight || booth) orbit.SetAngles(135, 18);
            trafficLight = null;
            spruce = null;
            rowan = null;
            linden = null;
            kioskPreview?.Release();
            kioskPreview = null;
            garage = null;
            fence = null;
            booth = null;
            shell = null;
            dents = null;
            controlsScroll = Vector2.zero;
            propSnow = null;
            if (entry.label == SpruceTrunk.Label)
            {
                spruce = SpruceTrunk.Create(spruceHeight, spruceDiameter, spruceSeed, spruceTiers, branchSpread, foliageDensity);
                spruce.ShowBranches = showBranches;
                spruce.ShowFoliage = showFoliage;
                current = spruce.gameObject;
                orbit.SetAngles(-5, 0);
            }
            else if (entry.label == RowanTree.Label)
            {
                rowan = RowanTree.Create();
                GenerateRowan();
                current = rowan.gameObject;
                orbit.SetAngles(-5, 0);
            }
            else if (entry.label == LindenTree.Label)
            {
                linden = LindenTree.Create();
                GenerateLinden();
                current = linden.gameObject;
                orbit.SetAngles(-5, 0);
            }
            else if (entry.label == BurntCrate.Label) current = BurntCrate.Create();
            else if (entry.prefab) current = Instantiate(entry.prefab);
            else return;
            current.name = entry.label;
            current.transform.position = Vector3.zero;
            current.transform.rotation = Quaternion.identity;
            foreach (var behaviour in current.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = behaviour is VehicleInteractions || behaviour is VehicleEffects || behaviour is VehicleGrime || behaviour is VehicleSnowCover || behaviour is BusBellows || behaviour is VehicleLightbar || behaviour is TrafficLightModel;
            trafficLight = current.GetComponent<TrafficLightModel>();
            if (trafficLight) trafficLight.Apply(signalSettings, trafficLight.Signal);
            current.TryGetComponent(out fence);
            if (current.TryGetComponent(out booth))
            {
                booth.InViewer = true;
                booth.enabled = booth.HasDoor;
                orbit.SetAngles(192, 7);
                // Keep mesh picking and wire view on the same geometry as the preview.
                var group = current.GetComponent<LODGroup>();
                var levels = group.GetLODs();
                group.enabled = false;
                for (int i=1; i<levels.Length; i++)
                    foreach (var part in levels[i].renderers)
                        if (Array.IndexOf(levels[0].renderers,part) < 0) part.enabled = false;
            }
            shell = current.GetComponent<ShellGarage>();
            if (current.TryGetComponent(out garage))
            {
                garage.enabled = true;
                garage.InViewer = true;
                garage.Apply(default);
            }
            if (garage || shell)
            {
                dents = current.AddComponent<GarageDents>();
                dents.Apply(System.Guid.NewGuid().GetHashCode(), 0);
            }
            if (current.GetComponent<VehicleController>()) current.AddComponent<VehicleLod>();
            foreach (var body in current.GetComponentsInChildren<Rigidbody>(true)) { body.isKinematic = true; body.detectCollisions = false; }
            foreach (var collider in current.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            // Small props can carry a persistent effect, e.g. a smoking ember.
            if (entry.category != "Предметы")
                foreach (var particle in current.GetComponentsInChildren<ParticleSystem>(true))
                    particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (entry.supportsSandboxDamage)
            {
                sandboxDamage = current.AddComponent<SandboxDamage>();
                sandboxDamage.Initialize(sandboxDamagePercent);
            }
            if (entry.label == "Деревянный ящик")
            {
                marketCrate = current.AddComponent<MarketCrate>();
                marketCrate.Initialize(layout);
                marketCrate.PreparePallet();
            }
            if (current.GetComponent<KioskSnowWear>()) kioskPreview = new KioskPreview(current);
            grime = current.GetComponent<VehicleGrime>();
            snow = current.GetComponent<VehicleSnowCover>();
            paint = current.GetComponent<VehiclePaint>();
            var bodyRenderer = Array.Find(current.GetComponentsInChildren<MeshRenderer>(true), panel => panel.name == "Body");
            if (!paint && bodyRenderer && sedanColours != null)
            {
                int colour = Array.FindIndex(sedanColours, material => material && Array.IndexOf(bodyRenderer.sharedMaterials, material) >= 0);
                if (colour >= 0)
                {
                    paint = current.AddComponent<VehiclePaint>();
                    paint.palette = sedanColours;
                    paint.colourIndex = colour;
                }
            }
            interactions = current.GetComponentInChildren<VehicleInteractions>();
            animator = current.GetComponentInChildren<Animator>();
            foreach (var renderer in current.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer || (trafficLight && renderer == trafficLight.halo)) continue;
                if (entry.label == "Герой" && heroMaterial && renderer is SkinnedMeshRenderer)
                    renderer.sharedMaterial = heroMaterial;
                modelRenderers.Add(renderer); originalMaterials.Add(renderer.sharedMaterials);
            }
            CharacterMeshes.OnSpawn(current);
            if (kioskPreview != null)
                propSnow = current.GetComponentInChildren<CourtyardPropSnow>(true);
            else if (entry.supportsPropSnow || marketCrate)
                propSnow = current.GetComponent<CourtyardPropSnow>() ?? current.AddComponent<CourtyardPropSnow>();
            ApplyDisplayMode();
            if (animator) { animator.runtimeAnimatorController = null; animator.applyRootMotion = false; }
            SetHeadlights(false);
            if (trafficLight) FocusSignal();
            else Frame();
        }
        void FocusSignal()
        {
            signalCloseUp = true;
            orbit.SetAngles(-24, 10);
            float aspect = Mathf.Max(.1f, (Screen.width - PanelWidth * 2f) / Screen.height);
            float distance = Mathf.Max(.55f, .34f / aspect) / Mathf.Tan(viewCamera.fieldOfView * .5f * Mathf.Deg2Rad);
            orbit.SetTarget(trafficLight.lenses[1].transform.position + Vector3.right * .085f, distance);
            viewCamera.nearClipPlane = .01f;
        }
        void DrawTrafficLight()
        {
            if (GUILayout.Button("Светофор целиком", button)) { signalCloseUp = false; orbit.SetAngles(-24, 4); Frame(); }
            if (GUILayout.Button("Крупный план", button)) FocusSignal();
            GUILayout.Space(8);
            GUILayout.Label("СИГНАЛ", small);
            for (int i = 0; i < TrafficLightModel.Labels.Length; i++)
            {
                var colour = (SignalColour)i;
                if (!GUILayout.Button(TrafficLightModel.Labels[i], trafficLight.Signal == colour ? selectedButton : button)) continue;
                trafficLight.SetSignal(colour);
                if (displayMode == DisplayMode.Textured) continue;
                displayMode = DisplayMode.Textured;
                ApplyDisplayMode();
            }
            GUILayout.Space(8);
            if (signalSettings.Draw(small, button, out var next)) ApplySignalSettings(next);
        }
        internal void ApplySignalSettings(TrafficLightModel.Settings next)
        {
            int height = signalSettings.heightCm;
            trafficLight.Apply(next, trafficLight.Signal);
            signalSettings = trafficLight.Current;
            if (height == signalSettings.heightCm) return;
            if (signalCloseUp) orbit.OffsetTarget(Vector3.up * ((signalSettings.heightCm - height) * .01f));
            else Frame();
        }
        void Frame()
        {
            if (!current || !viewCamera) return;
            inspectBark = false;
            var renderers = current.GetComponentsInChildren<Renderer>();
            Bounds bounds = new Bounds(current.transform.position, Vector3.one);
            bool found = false;
            foreach (var r in renderers) if (r.enabled && !(r is ParticleSystemRenderer) && (!trafficLight || r != trafficLight.halo)) { if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds); }
            float usableWidth = Mathf.Max(100, Screen.width - PanelWidth * 2f);
            float baseDistance = FitDistance(bounds.size, viewCamera.fieldOfView, usableWidth / Mathf.Max(1f, Screen.height));
            orbit.SetTarget(bounds.center, baseDistance);
            // Leave room to zoom into centimetre-sized props.
            viewCamera.nearClipPlane = Mathf.Max(Mathf.Clamp(baseDistance * .02f, .001f, .01f), baseDistance / 1000f);
            viewCamera.farClipPlane = Mathf.Max(500f, baseDistance * 10f);
        }
        void Update()
        {
            if (!viewCamera || !current) return;
            Vector3 mouse = DesktopInput.Position;
            bool overView = !SceneModeSwitch.InterfaceVisible || (mouse.x > PanelWidth && mouse.x < Screen.width - PanelWidth);
            if (SceneModeSwitch.InterfaceVisible)
            {
                Vector2 guiPoint = new Vector2(mouse.x, Screen.height - mouse.y);
                overView &= !SceneModeSwitch.ToolbarArea.Contains(guiPoint) &&
                            !new Rect((Screen.width - 160f) / 2, 72, 315, 28).Contains(guiPoint);
            }
            if (DesktopInput.LeftPressed)
            {
                pendingPanelClick = overView && (interactions || garage || (booth && booth.HasDoor));
                pressPosition = mouse;
            }
            if (!overView || DesktopInput.RightHeld || ((Vector2)mouse - pressPosition).sqrMagnitude > 25f)
                pendingPanelClick = false;
            if (DesktopInput.LeftReleased && pendingPanelClick)
            {
                pendingPanelClick = false;
                TogglePanelAt(viewCamera.ScreenPointToRay(mouse));
            }
            bool drag = DesktopInput.RightHeld || (DesktopInput.LeftHeld && !pendingPanelClick);
            orbit.ReadInput(viewCamera, overView && drag, overView);
            viewCamera.lensShift = Vector2.zero;
        }
        void TogglePanelAt(Ray ray)
        {
            // The viewer disables colliders, so pick only the nearest visible mesh.
            float nearest = float.PositiveInfinity;
            Transform surface = null;
            foreach (var renderer in modelRenderers)
            {
                if (MeshPick.Closer(renderer, ray, ref nearest)) surface = renderer.transform;
            }
            if (booth)
            {
                booth.Toggle(surface);
                return;
            }
            if (garage)
            {
                garage.Toggle(garage.Part(surface));
                return;
            }
            if (!surface || !interactions) return;
            for (int i = 0; i < interactions.panels.Length; i++)
            {
                if (!interactions.panels[i] || !surface.IsChildOf(interactions.panels[i])) continue;
                interactions.SetPanelOpen(i, !interactions.IsPanelOpen(i));
                break;
            }
        }
        void ApplyDisplayMode()
        {
            if (!viewCamera) return;
            if (trafficLight)
            {
                bool lit = displayMode == DisplayMode.Textured;
                trafficLight.halo.enabled = trafficLight.glow.enabled = lit;
                if (trafficLight.spill) trafficLight.spill.enabled = lit;
            }
            float depth = displayMode == DisplayMode.Textured ? SnowDepth : 0f;
            if (propSnow) propSnow.SetDepth(depth);
            if (rowan) rowan.SetSnow(depth);
            if (linden) linden.SetSnow(depth);
            if (spruce) spruce.SetSnow(depth, displayMode == DisplayMode.Solid);
            if (!solidMaterial) { solidMaterial=new Material(Shader.Find("Standard")); solidMaterial.color=Color.gray; }
            for (int i=0;i<modelRenderers.Count;i++)
            {
                var renderer=modelRenderers[i];
                if (!renderer) continue;
                var mats=originalMaterials[i];
                if (displayMode == DisplayMode.Solid && !(spruce && renderer == spruce.NeedleRenderer))
                {
                    mats=new Material[mats.Length];
                    for (int j=0;j<mats.Length;j++) mats[j]=solidMaterial;
                }
                renderer.sharedMaterials=mats;
                if (renderer is SkinnedMeshRenderer && mats.Length > 0)
                    renderer.sharedMaterial = CharacterMeshes.ForDetail(mats[0]);
            }
            SceneMeshView.For(viewCamera).SetMode(displayMode==DisplayMode.Wire ? SceneMeshView.Mode.Wire :
                displayMode==DisplayMode.ClayWire ? SceneMeshView.Mode.ClayWire : SceneMeshView.Mode.Normal);
        }
        void SetHeadlights(bool value)
        {
            headlights = value;
            if (!current) return;
            foreach (var light in current.GetComponentsInChildren<Light>(true)) if (light.name == "Headlight beam") light.intensity = value ? 2f : 0f;
            foreach (var lens in current.GetComponentsInChildren<Renderer>(true)) if (lens.name == "Headlight")
            { var block = new MaterialPropertyBlock(); lens.GetPropertyBlock(block); block.SetColor("_EmissionColor", value ? Color.white * 2f : Color.black); lens.SetPropertyBlock(block); }
            if (interactions) while (interactions.Headlights != (value ? VehicleInteractions.HeadlightMode.On : VehicleInteractions.HeadlightMode.Off)) interactions.CycleHeadlights();
        }
        void PlayAnimation(int index)
        {
            if (!animator || entries[selected].animations == null || index < 0 || index >= entries[selected].animations.Length) return;
            if (graph.IsValid()) graph.Destroy();
            graph = PlayableGraph.Create("Model viewer animation");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var clip = AnimationClipPlayable.Create(graph, entries[selected].animations[index]);
            var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
            output.SetSourcePlayable(clip); graph.Play(); animationIndex = index;
        }
        void Styles()
        {
            if (heading != null) return;
            heading = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = Color.white } };
            small = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, normal = { textColor = new Color(.7f,.76f,.8f) } };
            button = new GUIStyle(GUI.skin.button) { fontSize = 15, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 9, 9), wordWrap = true };
            selectedButton = FlatButtons.Highlight(button);
            selectedButton.fontStyle = FontStyle.Bold;
            panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10,10,10,8) };
        }
        void DrawKioskPreview()
        {
            GUILayout.Space(8);
            var settings = kioskPreview.Current;
            if (!settings.Draw(button, small)) return;
            bool surfaceChanged = settings.press != kioskPreview.IsPress || settings.colour != kioskPreview.Current.colour ||
                !Mathf.Approximately(settings.wear, kioskPreview.Wear);
            kioskPreview.Apply(settings);
            if (surfaceChanged && displayMode != DisplayMode.Textured)
            {
                displayMode = DisplayMode.Textured;
                ApplyDisplayMode();
            }
        }

        static float RoundToStep(float value, int steps) => Mathf.Round(value * steps) / steps;

        void GenerateRowan()
        {
            rowanTriangles = rowan.Generate(rowanSeed, rowanHeight, rowanStems, rowanSpread, rowanBunches, berrySize, rowanLevel);
        }

        void DrawRowan()
        {
            GUILayout.Space(8);
            GUILayout.Label($"Высота · {rowanHeight:0.0} м", small);
            float height = RoundToStep(GUILayout.HorizontalSlider(rowanHeight, 2, 9), 10);
            GUILayout.Label($"Стволы · {rowanStems}", small);
            int stems = Mathf.RoundToInt(GUILayout.HorizontalSlider(rowanStems, 2, 4));
            GUILayout.Label($"Ширина кроны · {rowanSpread * 100:0}%", small);
            float spread = RoundToStep(GUILayout.HorizontalSlider(rowanSpread, .6f, 1.35f), 100);
            GUILayout.Label($"Гроздей на ствол · {rowanBunches}", small);
            int bunches = Mathf.RoundToInt(GUILayout.HorizontalSlider(rowanBunches, 0, 7));
            GUILayout.Label($"Размер ягод · {berrySize * 100:0}%", small);
            float size = RoundToStep(GUILayout.HorizontalSlider(berrySize, .65f, 1.45f), 100);
            int level = GUILayout.SelectionGrid(rowanLevel, TreeLevels, 3);
            GUILayout.Label($"Треугольники · {rowanTriangles:N0}", small);
            bool another = GUILayout.Button($"Другая рябина · {rowanSeed}", button);
            bool resize = another || height != rowanHeight || stems != rowanStems || spread != rowanSpread;
            if (!resize && size == berrySize && bunches == rowanBunches && level == rowanLevel) return;
            if (another) rowanSeed++;
            rowanHeight = height;
            rowanStems = stems;
            rowanSpread = spread;
            rowanBunches = bunches;
            berrySize = size;
            rowanLevel = level;
            GenerateRowan();
            if (resize) Frame();
        }

        void GenerateLinden()
        {
            lindenTriangles = linden.Generate(lindenSeed, lindenHeight, lindenDiameter, lindenSpread, lindenShoots, lindenLevel);
        }

        void DrawLinden()
        {
            GUILayout.Space(8);
            GUILayout.Label($"Высота · {lindenHeight:0.0} м", small);
            float height = RoundToStep(GUILayout.HorizontalSlider(lindenHeight, 4, 24), 10);
            GUILayout.Label($"Диаметр ствола · {lindenDiameter * 100:0} см", small);
            float diameter = RoundToStep(GUILayout.HorizontalSlider(lindenDiameter, .25f, 1.4f), 100);
            GUILayout.Label($"Ширина кроны · {lindenSpread * 100:0}%", small);
            float spread = RoundToStep(GUILayout.HorizontalSlider(lindenSpread, .6f, 1.35f), 100);
            GUILayout.Label($"Мелкие побеги · {lindenShoots}", small);
            int shoots = Mathf.RoundToInt(GUILayout.HorizontalSlider(lindenShoots, 0, 4));
            int level = GUILayout.SelectionGrid(lindenLevel, TreeLevels, 3);
            GUILayout.Label($"Треугольники · {lindenTriangles:N0}", small);
            bool another = GUILayout.Button($"Другая липа · {lindenSeed}", button);
            if (!another && height == lindenHeight && diameter == lindenDiameter && spread == lindenSpread &&
                shoots == lindenShoots && level == lindenLevel) return;
            if (another) lindenSeed++;
            bool resize = height != lindenHeight || spread != lindenSpread || another;
            lindenHeight = height;
            lindenDiameter = diameter;
            lindenSpread = spread;
            lindenShoots = shoots;
            lindenLevel = level;
            GenerateLinden();
            if (resize) Frame();
        }

        void DrawSpruce()
        {
            GUILayout.Space(8);
            GUILayout.Label($"Высота · {spruceHeight:0.0} м", small);
            float height = RoundToStep(GUILayout.HorizontalSlider(spruceHeight, 8, 36), 10);
            GUILayout.Label($"Диаметр ствола · {spruceDiameter * 100:0} см", small);
            float diameter = RoundToStep(GUILayout.HorizontalSlider(spruceDiameter, .3f, 1.3f), 100);
            bool visible = GUILayout.Toggle(showBranches, "Основные ветви");
            int tiers = spruceTiers;
            float spread = branchSpread;
            float density = foliageDensity;
            bool foliage = showFoliage;
            if (visible)
            {
                GUILayout.Label($"Ярусы · {tiers}", small);
                tiers = Mathf.RoundToInt(GUILayout.HorizontalSlider(tiers, 10, 28));
                GUILayout.Label($"Длина ветвей · {spread * 100:0}%", small);
                spread = RoundToStep(GUILayout.HorizontalSlider(spread, .6f, 1.4f), 100);
                foliage = GUILayout.Toggle(foliage, "Побеги и хвоя");
                if (foliage)
                {
                    GUILayout.Label($"Густота · {density * 100:0}%", small);
                    density = RoundToStep(GUILayout.HorizontalSlider(density, .4f, 1.6f), 20);
                }
            }
            bool another = GUILayout.Button($"Другая ель · {spruceSeed}", button);
            bool branchesChanged = tiers != spruceTiers || spread != branchSpread;
            bool visibilityChanged = visible != showBranches || foliage != showFoliage;
            bool densityChanged = density != foliageDensity;
            if (densityChanged) spruce.Density = foliageDensity = density;
            if (foliage != showFoliage) spruce.ShowFoliage = showFoliage = foliage;
            if (visibilityChanged) spruce.ShowBranches = showBranches = visible;
            spruceTiers = tiers;
            branchSpread = spread;
            if (another || height != spruceHeight || diameter != spruceDiameter)
            {
                if (another) spruceSeed++;
                bool resize = height != spruceHeight || diameter != spruceDiameter;
                spruceHeight = height;
                spruceDiameter = diameter;
                spruce.Generate(height, diameter, spruceSeed, tiers, spread);
                if (inspectBark && resize) FocusBark();
                else if (!inspectBark) Frame();
            }
            else if (branchesChanged || visibilityChanged || densityChanged)
            {
                if (branchesChanged) spruce.GenerateBranches(height, diameter, spruceSeed, tiers, spread);
                else if (densityChanged) spruce.GenerateFoliage(height, diameter, spruceSeed);
                if (!inspectBark && (branchesChanged || visibilityChanged)) Frame();
            }
            if (GUILayout.Button("Кора крупным планом", button)) FocusBark();
            if (visible && foliage && GUILayout.Button("Хвоя крупным планом", button))
            {
                inspectBark = false;
                orbit.SetAngles(-12, 0);
                orbit.SetTarget(spruce.FoliageFocus(), spruceHeight * .125f);
                viewCamera.nearClipPlane = .01f;
            }
        }

        internal void FocusBark()
        {
            inspectBark = true;
            orbit.SetAngles(-5, 0);
            orbit.SetTarget(Vector3.up * 1.3f, spruceDiameter * 2.25f, spruceDiameter * .8f);
            viewCamera.nearClipPlane = .01f;
        }

        void OnGUI()
        {
            if(!SceneModeSwitch.InterfaceVisible) return;
            using var flatButtons = FlatButtons.Use();
            Styles();
            GUILayout.BeginArea(new Rect(0,0,PanelWidth,Screen.height), panel);
            GUILayout.Label("КАТАЛОГ МОДЕЛЕЙ", heading); GUILayout.Label("Выбери объект для просмотра", small); GUILayout.Space(8);
            listScroll = GUILayout.BeginScrollView(listScroll);
            string category = null;
            if (entries != null) for (int i=0; i<entries.Length; i++)
            {
                if (entries[i].category != category) { category = entries[i].category; GUILayout.Space(6); GUILayout.Label(category.ToUpperInvariant(), small); }
                if (GUILayout.Button(entries[i].label, selected == i ? selectedButton : button)) Select(i);
            }
            GUILayout.EndScrollView(); GUILayout.EndArea();
            GUILayout.BeginArea(new Rect(Screen.width-PanelWidth,0,PanelWidth,Screen.height), panel);
            controlsScroll = GUILayout.BeginScrollView(controlsScroll);
            GUILayout.Label(selected >= 0 ? entries[selected].label : "Просмотр", heading);
            GUILayout.Space(8); GUILayout.Label("Мышь или правый стик — вращение\nКолесо — масштаб", small);
            if (trafficLight) DrawTrafficLight();
            else if (GUILayout.Button("Вернуть в кадр", button)) { orbit.SetAngles(spruce || rowan || linden ? -5 : 135, spruce || rowan || linden ? 0 : 18); Frame(); }
            if (rowan) DrawRowan();
            if (linden) DrawLinden();
            if (spruce) DrawSpruce();
            if (kioskPreview != null) DrawKioskPreview();
            if (fence)
            {
                if (displayMode == DisplayMode.Textured)
                {
                    GUILayout.Label($"Износ · {Mathf.RoundToInt(fence.Wear * 100)}%", small);
                    float wear = GUILayout.HorizontalSlider(fence.Wear, 0f, 1f);
                    if (!Mathf.Approximately(wear, fence.Wear)) fence.SetWear(wear);
                }
                bool enabled = fence.wire.activeSelf;
                if (GUILayout.Button(enabled ? "Колючая проволока · вкл." : "Колючая проволока · выкл.", enabled ? selectedButton : button))
                    fence.wire.SetActive(!enabled);
            }
            if (shell && shell.DrawWear(small, out float shellWear))
            {
                shell.SetWear(shellWear);
                if (displayMode != DisplayMode.Textured)
                {
                    displayMode = DisplayMode.Textured;
                    ApplyDisplayMode();
                }
            }
            if (booth && booth.DrawOpening(small, out float opening)) booth.ApplyOpening(opening);
            if (garage && garage.Draw(button, small, out var garageSettings))
            {
                garage.Apply(garageSettings);
                if (displayMode != DisplayMode.Textured)
                {
                    displayMode = DisplayMode.Textured;
                    ApplyDisplayMode();
                }
            }
            if (dents && dents.Draw(small, button, out int dentCount, out int dentSeed))
                dents.Apply(dentSeed, dentCount);
            GUILayout.Space(8); GUILayout.Label("ОТОБРАЖЕНИЕ", small);
            if (GUILayout.Button("С текстурой", displayMode == DisplayMode.Textured ? selectedButton : button)) { displayMode = DisplayMode.Textured; ApplyDisplayMode(); }
            if (GUILayout.Button("Серый без сетки", displayMode == DisplayMode.Solid ? selectedButton : button)) { displayMode = DisplayMode.Solid; ApplyDisplayMode(); }
            if (GUILayout.Button("Материалы + сетка", displayMode == DisplayMode.Wire ? selectedButton : button)) { displayMode = DisplayMode.Wire; ApplyDisplayMode(); }
            if (GUILayout.Button("Серый + сетка", displayMode == DisplayMode.ClayWire ? selectedButton : button)) { displayMode = DisplayMode.ClayWire; ApplyDisplayMode(); }
            if (marketCrate)
            {
                var crate = marketCrate;
                bool pallet = GUILayout.Toggle(crate.IsPallet, "Палет");
                if (pallet != crate.IsPallet)
                {
                    crate.SetLayout(crate.Rows, crate.LayoutSeed, crate.Broken, crate.Missing, pallet);
                    Frame();
                }
                if (!pallet)
                {
                    GUILayout.Label($"Досок по высоте · {crate.Rows}", small);
                    int rows = Mathf.RoundToInt(GUILayout.HorizontalSlider(crate.Rows, 3, 5));
                    if (rows != crate.Rows) { crate.SetRows(rows); Frame(); }
                }
                GUILayout.Label($"Износ · {Mathf.RoundToInt(marketCrate.Wear * 100)}%", small);
                float wear = GUILayout.HorizontalSlider(marketCrate.Wear, 0, 1);
                if (wear != marketCrate.Wear) marketCrate.SetWear(wear);
                int limit = marketCrate.DamageLimit;
                GUILayout.Space(8);
                GUILayout.Label($"Повреждено · {marketCrate.Broken + marketCrate.Missing} из {limit} возможных", small);
                GUILayout.Label($"Сломано пополам · {marketCrate.Broken}", small);
                int broken = Mathf.RoundToInt(GUILayout.HorizontalSlider(marketCrate.Broken, 0, limit));
                if (broken != marketCrate.Broken) marketCrate.SetDamage(broken, marketCrate.Missing);
                GUILayout.Label($"Отсутствует досок · {marketCrate.Missing}", small);
                int missing = Mathf.RoundToInt(GUILayout.HorizontalSlider(marketCrate.Missing, 0, limit));
                if (missing != marketCrate.Missing)
                    marketCrate.SetDamage(Mathf.Min(marketCrate.Broken, limit - missing), missing);
                bool enabledBefore = GUI.enabled;
                GUI.enabled = enabledBefore && marketCrate.Broken + marketCrate.Missing > 0;
                if (GUILayout.Button("Перемешать доски", button)) marketCrate.ShuffleDamage();
                GUI.enabled = enabledBefore;
            }
            if (sandboxDamage)
            {
                GUILayout.Label($"Разрушение {sandboxDamagePercent}%", small);
                sandboxDamagePercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(sandboxDamagePercent, 0, 100));
                sandboxDamage.SetPercent(sandboxDamagePercent);
            }
            if ((propSnow || rowan || linden || (spruce && spruce.ShowBranches)) && displayMode == DisplayMode.Textured)
            {
                if (marketCrate && GUILayout.Button(showCrateSnow ? "Убрать снег" : "Показать снег", button))
                {
                    showCrateSnow = !showCrateSnow;
                    propSnow.SetDepth(SnowDepth);
                }
                GUILayout.Label($"Снег · {SnowDepth * 100f:0.0} см", small);
                float depth = GUILayout.HorizontalSlider(SnowDepth, 0f, trafficLight ? TrafficLightModel.MaxSnowDepth : BenchSnow.MaxDepth);
                if (!Mathf.Approximately(depth, SnowDepth))
                {
                    if (marketCrate)
                    {
                        showCrateSnow = depth > 0;
                        if (showCrateSnow) crateSnowDepth = depth;
                    }
                    else if (trafficLight) signalSnowDepth = depth;
                    else if (rowan) rowanSnowDepth = depth;
                    else if (linden) lindenSnowDepth = depth;
                    else propSnowDepth = depth;
                    if (rowan) rowan.SetSnow(depth);
                    else if (linden) linden.SetSnow(depth);
                    else if (spruce) spruce.SetSnow(depth);
                    else propSnow.SetDepth(depth);
                }
            }
            if (grime)
            {
                if (paint && paint.palette?.Length > 1 && GUILayout.Button("Цвет: " + paint.ColourName + "  ›", button))
                {
                    displayMode = DisplayMode.Textured;
                    ApplyDisplayMode();
                    paint.Apply(paint.colourIndex + 1);
                    for (int i = 0; i < modelRenderers.Count; i++)
                        originalMaterials[i] = modelRenderers[i].sharedMaterials;
                }
                if (paint && paint.SupportsBrushGuard)
                    paint.BrushGuardInstalled = GUILayout.Toggle(paint.BrushGuardInstalled, "Кенгурятник");
                if (paint && paint.HasRemovableBeacon)
                    paint.SetBeaconInstalled(GUILayout.Toggle(paint.Lightbar != null, "Мигалка на крыше"));
                if (paint && paint.Lightbar)
                {
                    var bar = paint.Lightbar;
                    bar.SetFlashing(GUILayout.Toggle(bar.Flashing, paint.HasRemovableBeacon ? "Включить мигание" : "Мигалки"));
                }
                else if (current.TryGetComponent<VehicleEffects>(out var effects) && effects.taxiSign)
                    effects.TaxiSignOn = GUILayout.Toggle(effects.TaxiSignOn, "Шашка");
                if (interactions && interactions.ikarus)
                {
                    GUILayout.Label($"Снег на стёклах и днище {grime.BusSnowPercent}%", small);
                    grime.BusSnowPercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(grime.BusSnowPercent, 0, 100));
                }
                GUILayout.Label($"Грязь {grime.Percent}%", small);
                grime.Percent = Mathf.RoundToInt(GUILayout.HorizontalSlider(grime.Percent, 0, 100));
                grime.Tinting = grime.Tinting.DrawControls(small);
                GUILayout.Label($"Копоть {grime.SootPercent}%", small);
                grime.SootPercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(grime.SootPercent, 0, 100));
            }
            if (snow && interactions && interactions.ikarus)
            {
                int currentLayer = snow.InitialPercent;
                GUILayout.Label($"Шапка снега {currentLayer}%", small);
                int next = Mathf.RoundToInt(GUILayout.HorizontalSlider(currentLayer, 0, 100));
                if (next != currentLayer) snow.SetInitialPercent(next);
            }
            else if (snow && GUILayout.Button(snow.covered ? "Снежная шапка · вкл" : "Снежная шапка · выкл", button))
                snow.covered = !snow.covered;
            if (interactions)
            {
                GUILayout.Space(8); GUILayout.Label("ДЕТАЛИ", small);
                if (interactions.ikarus)
                {
                    var doors = interactions.ikarus;
                    if (GUILayout.Button(doors.AllOpen ? "Закрыть все двери" : "Открыть все двери", button))
                        doors.SetAll(!doors.AllOpen);
                    for (int i = 0; i < IkarusEquipment.DoorCount; i++)
                        if (GUILayout.Button($"Дверь {i+1}" + (doors.IsOpen(i) ? "  ·  открыто" : ""), button))
                            doors.SetDoor(i, !doors.IsOpen(i));
                }
                else GUILayout.Label("Клик по двери, капоту или багажнику открывает и закрывает их.", small);
                string[] names = { "Передняя левая дверь", "Передняя правая дверь", "Задняя левая дверь", "Задняя правая дверь", "Капот", "Багажник" };
                for (int i=0; i<interactions.panels.Length && i<names.Length; i++) if (interactions.panels[i])
                    if (GUILayout.Button(names[interactions.PanelLabelIndex(i)] + (interactions.IsPanelOpen(i) ? "  ·  открыто" : ""), button)) interactions.SetPanelOpen(i, !interactions.IsPanelOpen(i));
                if (interactions.windows.Length > 0 && GUILayout.Button("Боковые стёкла", button)) interactions.SetWindowsOpen(!interactions.WindowsOpen);
                if (interactions.vents.Length > 0 && GUILayout.Button("Форточки", button)) interactions.SetVentsOpen(!interactions.VentsOpen);
                if (GUILayout.Button("Закрыть всё", button)) interactions.CloseAll();
                if (GUILayout.Button("Фары  ·  " + (headlights ? "вкл" : "выкл"), button)) SetHeadlights(!headlights);
                if (GUILayout.Button("Аварийка  ·  " + (interactions.HazardsEnabled ? "вкл" : "выкл"), button)) interactions.SetHazards(!interactions.HazardsEnabled);
            }
            if (selected >= 0 && animator && entries[selected].animations != null && entries[selected].animations.Length > 0)
            {
                GUILayout.Space(8); GUILayout.Label("АНИМАЦИИ", small);
                for (int i = 0; i < entries[selected].animations.Length; i++)
                {
                    var clip = entries[selected].animations[i];
                    if (!clip) continue;
                    string label = clip.name.StartsWith("walk", StringComparison.OrdinalIgnoreCase) ? "Ходьба"
                        : clip.name.StartsWith("run", StringComparison.OrdinalIgnoreCase) ? "Бег"
                        : clip.name == "Sniff" ? "Нюхает землю" : clip.name;
                    if (GUILayout.Button(label, animationIndex == i ? selectedButton : button)) PlayAnimation(i);
                }
            }
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }
    }
}
