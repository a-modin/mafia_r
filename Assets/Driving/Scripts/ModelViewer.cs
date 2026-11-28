using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Driving
{
    public sealed class ModelViewer : MonoBehaviour
    {
        [Serializable] public class Entry { public string category, label; public GameObject prefab; public AnimationClip[] animations; }
        public Entry[] entries;
        public Material heroMaterial;
        public Shader wireShader;
        enum DisplayMode { Textured, Solid, Wire, ClayWire }
        DisplayMode displayMode;
        Material solidMaterial;
        readonly List<Renderer> modelRenderers = new List<Renderer>();
        readonly List<Material[]> originalMaterials = new List<Material[]>();
        Camera viewCamera;
        GameObject current;
        VehicleInteractions interactions;
        Animator animator;
        PlayableGraph graph;
        readonly OrbitCamera orbit = new();
        int selected = -1, animationIndex = -1;
        Vector2 listScroll, controlsScroll;
        bool headlights;
        GUIStyle heading, small, button, selectedButton, panel;
        static float Sidebar => Mathf.Min(420f, Screen.width * .28f);
        static float RightPanel => Mathf.Min(420f, Screen.width * .28f);

        public static float FitDistance(Vector3 size, float fieldOfView, float aspect)
        {
            float radius = Mathf.Max(.1f, size.magnitude * .5f);
            float halfVertical = fieldOfView * Mathf.Deg2Rad * .5f;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(halfVertical) * Mathf.Max(.1f, aspect));
            return radius / Mathf.Sin(Mathf.Min(halfVertical, halfHorizontal)) * 1.12f;
        }
        void Start()
        {
            viewCamera = Camera.main;
            if (entries != null && entries.Length > 0) Select(0);
        }
        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); if (solidMaterial) Destroy(solidMaterial); }
        void Select(int index)
        {
            if (graph.IsValid()) graph.Destroy();
            modelRenderers.Clear(); originalMaterials.Clear();
            if (current) Destroy(current);
            selected = index; animationIndex = -1; headlights = false;
            var entry = entries[index];
            if (!entry.prefab) return;
            current = Instantiate(entry.prefab);
            current.name = entry.label;
            current.transform.position = Vector3.zero;
            current.transform.rotation = Quaternion.identity;
            foreach (var behaviour in current.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = behaviour is VehicleInteractions || behaviour is VehicleEffects;
            foreach (var body in current.GetComponentsInChildren<Rigidbody>(true)) { body.isKinematic = true; body.detectCollisions = false; }
            foreach (var collider in current.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var particle in current.GetComponentsInChildren<ParticleSystem>(true)) particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            interactions = current.GetComponentInChildren<VehicleInteractions>();
            animator = current.GetComponentInChildren<Animator>();
            foreach (var renderer in current.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer) continue;
                if (entry.label == "Герой" && heroMaterial && renderer is SkinnedMeshRenderer)
                    renderer.sharedMaterial = heroMaterial;
                modelRenderers.Add(renderer); originalMaterials.Add(renderer.sharedMaterials);
            }
            ApplyDisplayMode();
            if (animator) { animator.runtimeAnimatorController = null; animator.applyRootMotion = false; }
            SetHeadlights(false);
            Frame();
        }
        void Frame()
        {
            if (!current || !viewCamera) return;
            var renderers = current.GetComponentsInChildren<Renderer>();
            Bounds bounds = new Bounds(current.transform.position, Vector3.one);
            bool found = false;
            foreach (var r in renderers) if (r.enabled && !(r is ParticleSystemRenderer)) { if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds); }
            float usableWidth = Mathf.Max(100, Screen.width - Sidebar - RightPanel);
            float baseDistance = FitDistance(bounds.size, viewCamera.fieldOfView, usableWidth / Mathf.Max(1f, Screen.height));
            orbit.SetTarget(bounds.center, baseDistance);
            viewCamera.nearClipPlane = Mathf.Max(.01f, baseDistance / 1000f);
            viewCamera.farClipPlane = Mathf.Max(500f, baseDistance * 10f);
        }
        void Update()
        {
            if (!viewCamera || !current) return;
            Vector3 mouse = Input.mousePosition;
            bool overView = !SceneModeSwitch.InterfaceVisible || (mouse.x > Sidebar && mouse.x < Screen.width - RightPanel);
            orbit.ReadInput(viewCamera, overView && (Input.GetMouseButton(0) || Input.GetMouseButton(1)), overView);
            // Center the model in the viewport between the two panels.
            float offset = (Sidebar - RightPanel) / (2f * Mathf.Max(1, Screen.width));
            viewCamera.lensShift = new Vector2(-offset * 2f, 0);
        }
        void ApplyDisplayMode()
        {
            if (!viewCamera) return;
            if (!solidMaterial) { solidMaterial=new Material(Shader.Find("Standard")); solidMaterial.color=Color.gray; }
            for (int i=0;i<modelRenderers.Count;i++)
            {
                var renderer=modelRenderers[i];
                if (!renderer) continue;
                var mats=originalMaterials[i];
                if (displayMode==DisplayMode.Solid)
                {
                    mats=new Material[mats.Length];
                    for (int j=0;j<mats.Length;j++) mats[j]=solidMaterial;
                }
                renderer.sharedMaterials=mats;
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
            heading = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = Color.white } };
            small = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true, normal = { textColor = new Color(.7f,.76f,.8f) } };
            button = new GUIStyle(GUI.skin.button) { fontSize = 23, fixedHeight = 64, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 12, 12, 12), wordWrap = true };
            selectedButton = new GUIStyle(button) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(.4f,.85f,1f) } };
            panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(14,14,16,12) };
        }
        void OnGUI()
        {
            if(!SceneModeSwitch.InterfaceVisible) return;
            Styles();
            GUILayout.BeginArea(new Rect(0,0,Sidebar,Screen.height), panel);
            GUILayout.Label("КАТАЛОГ МОДЕЛЕЙ", heading); GUILayout.Label("Выбери объект для просмотра", small); GUILayout.Space(12);
            listScroll = GUILayout.BeginScrollView(listScroll);
            string category = null;
            if (entries != null) for (int i=0; i<entries.Length; i++)
            {
                if (entries[i].category != category) { category = entries[i].category; GUILayout.Space(10); GUILayout.Label(category.ToUpperInvariant(), small); }
                if (GUILayout.Button(entries[i].label, selected == i ? selectedButton : button, GUILayout.MinHeight(64))) Select(i);
            }
            GUILayout.EndScrollView(); GUILayout.EndArea();
            GUILayout.BeginArea(new Rect(Screen.width-RightPanel,0,RightPanel,Screen.height), panel);
            controlsScroll = GUILayout.BeginScrollView(controlsScroll);
            GUILayout.Label(selected >= 0 ? entries[selected].label : "Просмотр", heading);
            GUILayout.Space(8); GUILayout.Label("Мышь или правый стик — вращение\nКолесо — масштаб", small);
            if (GUILayout.Button("Вернуть в кадр", button)) { orbit.SetAngles(135, 18); Frame(); }
            GUILayout.Space(12); GUILayout.Label("ОТОБРАЖЕНИЕ", small);
            if (GUILayout.Button("С текстурой", displayMode == DisplayMode.Textured ? selectedButton : button)) { displayMode = DisplayMode.Textured; ApplyDisplayMode(); }
            if (GUILayout.Button("Серый без сетки", displayMode == DisplayMode.Solid ? selectedButton : button)) { displayMode = DisplayMode.Solid; ApplyDisplayMode(); }
            if (GUILayout.Button("Материалы + сетка", displayMode == DisplayMode.Wire ? selectedButton : button)) { displayMode = DisplayMode.Wire; ApplyDisplayMode(); }
            if (GUILayout.Button("Серый + сетка", displayMode == DisplayMode.ClayWire ? selectedButton : button)) { displayMode = DisplayMode.ClayWire; ApplyDisplayMode(); }
            if (interactions)
            {
                GUILayout.Space(12); GUILayout.Label("ДЕТАЛИ", small);
                string[] names = { "Передняя левая дверь", "Передняя правая дверь", "Задняя левая дверь", "Задняя правая дверь", "Капот", "Багажник" };
                for (int i=0; i<interactions.panels.Length && i<names.Length; i++) if (interactions.panels[i])
                    if (GUILayout.Button(names[i] + (interactions.IsPanelOpen(i) ? "  ·  открыто" : ""), button)) interactions.SetPanelOpen(i, !interactions.IsPanelOpen(i));
                if (interactions.windows.Length > 0 && GUILayout.Button("Боковые стёкла", button)) interactions.SetWindowsOpen(!interactions.WindowsOpen);
                if (interactions.vents.Length > 0 && GUILayout.Button("Форточки", button)) interactions.SetVentsOpen(!interactions.VentsOpen);
                if (GUILayout.Button("Закрыть всё", button)) interactions.CloseAll();
                if (GUILayout.Button("Фары  ·  " + (headlights ? "вкл" : "выкл"), button)) SetHeadlights(!headlights);
                if (GUILayout.Button("Аварийка  ·  " + (interactions.HazardsEnabled ? "вкл" : "выкл"), button)) interactions.SetHazards(!interactions.HazardsEnabled);
            }
            if (selected >= 0 && animator && entries[selected].animations != null && entries[selected].animations.Length > 0)
            {
                GUILayout.Space(12); GUILayout.Label("АНИМАЦИИ", small);
                for (int i=0; i<entries[selected].animations.Length; i++) if (entries[selected].animations[i] && GUILayout.Button((entries[selected].animations[i].name.StartsWith("walk", StringComparison.OrdinalIgnoreCase) ? "Ходьба" : entries[selected].animations[i].name.StartsWith("run", StringComparison.OrdinalIgnoreCase) ? "Бег" : entries[selected].animations[i].name), animationIndex == i ? selectedButton : button)) PlayAnimation(i);
            }
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }
    }
}
