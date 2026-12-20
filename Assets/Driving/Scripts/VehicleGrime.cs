using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class VehicleGrime : MonoBehaviour
    {
        [SerializeField, Range(0, 100), InspectorName("Грязь (%)")]
        int percent = 100;

        [SerializeField, Range(0, 100), InspectorName("Копоть (%)")]
        int sootPercent;
        static readonly int Soot = Shader.PropertyToID("_BodySoot");
        int appliedSoot;
        readonly List<Transform> physicalPanels = new();
        readonly List<(MeshRenderer renderer, int slot, Material material, MaterialPropertyBlock original)> finishes = new();
        internal static readonly Color CharColor = new(.035f, .034f, .033f);
        internal const float CharMetallic = .9f;
        internal const float CharGloss = .08f;
        static readonly int Tint = Shader.PropertyToID("_Color");
        static readonly int Metallic = Shader.PropertyToID("_Metallic");
        static readonly int Gloss = Shader.PropertyToID("_Glossiness");
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        public int SootPercent
        {
            get => sootPercent;
            set
            {
                sootPercent = Mathf.Clamp(value, 0, 100);
                if (isActiveAndEnabled && appliedSoot != sootPercent) ApplySoot(sootPercent);
            }
        }

        void ApplySoot(int value)
        {
            appliedSoot = value;
            foreach (var panel in panels)
            {
                if (!panel) continue;
                panel.GetPropertyBlock(block);
                block.SetFloat(Soot, value * .01f);
                panel.SetPropertyBlock(block);
            }
            if (value == 0)
            {
                foreach (var (renderer, slot, _, original) in finishes)
                    if (renderer) renderer.SetPropertyBlock(original, slot);
                finishes.Clear();
                return;
            }

            // Collect once when burning starts, after runtime fittings such as plates are installed.
            if (finishes.Count == 0)
            {
                CollectFinishes(transform);
                foreach (var copy in physicalPanels)
                    if (copy && !copy.IsChildOf(transform)) CollectFinishes(copy);
            }
            float amount = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value / 70f));
            foreach (var (renderer, slot, material, _) in finishes)
            {
                if (!renderer || !material) continue;
                renderer.GetPropertyBlock(block, slot);
                var color = material.GetColor(Tint);
                block.SetColor(Tint, Color.Lerp(color, new Color(CharColor.r, CharColor.g, CharColor.b, color.a), amount));
                // Standard retains a bright dielectric reflection even on black in gamma space.
                // Tint that reflection with the soot colour and keep the surface rough.
                block.SetFloat(Metallic, Mathf.Lerp(material.GetFloat(Metallic), CharMetallic, amount));
                block.SetFloat(Gloss, Mathf.Lerp(material.GetFloat(Gloss), CharGloss, amount));
                block.SetColor(Emission, Color.Lerp(material.GetColor(Emission), Color.black, amount));
                renderer.SetPropertyBlock(block, slot);
            }
        }

        void CollectFinishes(Transform root)
        {
            // Enamel, windows, snow and fire have their own shaders. Standard slots
            // can share a renderer with enamel, so only override the individual slot.
            var standard = Shader.Find("Standard");
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.GetComponentInParent<WalkingPlayer>(true)) continue;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (!slots[i] || slots[i].shader != standard) continue;
                    renderer.GetPropertyBlock(block, i);
                    MaterialPropertyBlock original = null;
                    if (!block.isEmpty)
                    {
                        original = new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(original, i);
                    }
                    finishes.Add((renderer, i, slots[i], original));
                }
            }
        }

        static readonly int Amount = Shader.PropertyToID("_RoadGrime");
        static readonly int PanelToCar = Shader.PropertyToID("_GrimePanelToCar");
        readonly List<MeshRenderer> panels = new();
        internal static readonly int WindowAmount = Shader.PropertyToID("_WindowGrime");
        readonly List<(MeshRenderer pane, int index)> windows = new();
        MaterialPropertyBlock block;
        int applied;

        public int Percent
        {
            get => percent;
            set
            {
                percent = Mathf.Clamp(value, 0, 100);
                if (isActiveAndEnabled && applied != percent) Apply(percent);
            }
        }

        void OnEnable()
        {
            block = new MaterialPropertyBlock();
            panels.Clear();
            windows.Clear();
            foreach (var panel in GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = panel.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] && materials[i].HasProperty(WindowAmount)) windows.Add((panel, i));
                }
                foreach (var material in materials)
                {
                    if (!material || !material.HasProperty(Amount)) continue;
                    panels.Add(panel);
                    // Capture the closed panel pose so dirt follows doors as they swing.
                    panel.GetPropertyBlock(block);
                    block.SetMatrix(PanelToCar, transform.worldToLocalMatrix * panel.localToWorldMatrix);
                    block.SetFloat("_IsTrunk", panel.name == "Trunk" ? 1f : 0f);
                    panel.SetPropertyBlock(block);
                    break;
                }
            }
            Apply(percent);
            ApplySoot(sootPercent);
        }

        internal void BindPhysicalPanel(Transform source, Transform copy)
        {
            physicalPanels.Add(copy);
            var original = source.GetComponentsInChildren<MeshRenderer>(true);
            var copies = copy.GetComponentsInChildren<MeshRenderer>(true);
            int finishCount = finishes.Count;
            for (int i = 0; i < original.Length; i++)
            {
                original[i].GetPropertyBlock(block);
                copies[i].SetPropertyBlock(block);
                if (panels.Contains(original[i])) panels.Add(copies[i]);
                for (int j = 0; j < finishCount; j++)
                {
                    var entry = finishes[j];
                    if (entry.renderer != original[i]) continue;
                    original[i].GetPropertyBlock(block, entry.slot);
                    copies[i].SetPropertyBlock(block, entry.slot);
                    finishes.Add((copies[i], entry.slot, entry.material, entry.original));
                }
            }
        }

        internal void UnbindPhysicalPanel(Transform copy)
        {
            physicalPanels.Remove(copy);
            foreach (var panel in copy.GetComponentsInChildren<MeshRenderer>(true))
            {
                panels.Remove(panel);
                finishes.RemoveAll(entry => entry.renderer == panel);
            }
        }

        void Update()
        {
            if (applied != percent) Apply(percent);
            if (appliedSoot != sootPercent) ApplySoot(sootPercent);
        }

        void OnDisable() { Apply(0); ApplySoot(0); }

        void Apply(int value)
        {
            applied = value;
            foreach (var (pane, index) in windows)
            {
                if (!pane) continue;
                pane.GetPropertyBlock(block, index);
                block.SetFloat(WindowAmount, value * .01f);
                pane.SetPropertyBlock(block, index);
            }
            foreach (var panel in panels)
            {
                if (!panel) continue;
                panel.GetPropertyBlock(block);
                block.SetFloat(Amount, value * .01f);
                panel.SetPropertyBlock(block);
            }
        }
    }
}
