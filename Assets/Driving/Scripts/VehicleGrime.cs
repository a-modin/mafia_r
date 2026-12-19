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
        readonly System.Collections.Generic.List<(MeshRenderer renderer, int slot, Color color)> interior = new();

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
            float charAmount = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value / 70f));
            foreach (var (renderer, slot, color) in interior)
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(block, slot);
                block.SetColor("_Color", Color.Lerp(color, new Color(.035f, .034f, .033f, color.a), charAmount));
                renderer.SetPropertyBlock(block, slot);
            }
        }

        static readonly int Amount = Shader.PropertyToID("_RoadGrime");
        static readonly int PanelToCar = Shader.PropertyToID("_GrimePanelToCar");
        readonly System.Collections.Generic.List<MeshRenderer> panels = new();
        internal static readonly int WindowAmount = Shader.PropertyToID("_WindowGrime");
        readonly System.Collections.Generic.List<(MeshRenderer pane, int index)> windows = new();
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
            interior.Clear();
            foreach (var panel in GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = panel.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] && materials[i].HasProperty(WindowAmount)) windows.Add((panel, i));
                    if (materials[i] && (materials[i].name == "Interior" || materials[i].name == "Car interior"
                        || materials[i].name is "VAZ2107 Engine" or "Bay Liner")
                        && materials[i].HasProperty("_Color"))
                        interior.Add((panel, i, materials[i].GetColor("_Color")));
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
            var original = source.GetComponentsInChildren<MeshRenderer>(true);
            var copies = copy.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < original.Length; i++)
            {
                original[i].GetPropertyBlock(block);
                copies[i].SetPropertyBlock(block);
                if (panels.Contains(original[i])) panels.Add(copies[i]);
                foreach (var (renderer, slot, color) in interior.ToArray())
                    if (renderer == original[i])
                    {
                        original[i].GetPropertyBlock(block, slot);
                        copies[i].SetPropertyBlock(block, slot);
                        interior.Add((copies[i], slot, color));
                    }
            }
        }

        internal void UnbindPhysicalPanel(Transform copy)
        {
            foreach (var panel in copy.GetComponentsInChildren<MeshRenderer>(true))
            {
                panels.Remove(panel);
                interior.RemoveAll(entry => entry.renderer == panel);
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
