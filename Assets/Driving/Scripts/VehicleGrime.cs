using UnityEngine;

namespace Driving
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class VehicleGrime : MonoBehaviour
    {
        [SerializeField, Range(0, 100), InspectorName("Грязь (%)")]
        int percent = 100;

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
            foreach (var panel in GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = panel.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] && materials[i].HasProperty(WindowAmount)) windows.Add((panel, i));
                foreach (var material in materials)
                {
                    if (!material || !material.HasProperty(Amount)) continue;
                    panels.Add(panel);
                    // Capture the closed panel pose so dirt follows doors as they swing.
                    panel.GetPropertyBlock(block);
                    block.SetMatrix(PanelToCar, transform.worldToLocalMatrix * panel.localToWorldMatrix);
                    panel.SetPropertyBlock(block);
                    break;
                }
            }
            Apply(percent);
        }

        void Update()
        {
            if (applied != percent) Apply(percent);
        }

        void OnDisable() => Apply(0);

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
