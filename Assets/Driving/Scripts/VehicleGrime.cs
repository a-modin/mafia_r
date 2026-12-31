using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class VehicleGrime : MonoBehaviour
    {
        [SerializeField, Range(0, 100), InspectorName("Грязь (%)")]
        int percent = 100;

        internal const int DefaultBusSnow = 35;
        [SerializeField, Range(0, 100), InspectorName("Снег на автобусе (%)")]
        int busSnowPercent;
        static readonly int CoachSnow = Shader.PropertyToID("_CoachSnow");
        static readonly int CoachFinish = Shader.PropertyToID("_CoachFinish");
        readonly List<MeshRenderer> chassis = new();
        bool coach;
        int appliedSnow;
        public int BusSnowPercent
        {
            get => busSnowPercent;
            set
            {
                busSnowPercent = Mathf.Clamp(value, 0, 100);
                if (isActiveAndEnabled && appliedSnow != busSnowPercent) Apply(percent);
            }
        }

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
        static readonly int WindowTint = Shader.PropertyToID("_WindowTint");
        readonly List<(MeshRenderer pane, int index, VehicleWindowTint.Group group)> windows = new();
        [SerializeField, InspectorName("Тонировка стёкол")] VehicleWindowTint tint;
        VehicleWindowTint appliedTint;

        public VehicleWindowTint Tinting
        {
            get => tint;
            set
            {
                value.Clamp();
                tint = value;
                if (isActiveAndEnabled && !appliedTint.Matches(tint)) ApplyWindows(percent);
            }
        }

        MaterialPropertyBlock block;
        int applied;
        bool pooled;

        // The street pool retains the same body and glazing. Detached panels
        // already update these lists through Bind/UnbindPhysicalPanel.
        internal void KeepTrafficBindings() => pooled = true;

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
            if (pooled && block != null)
            {
                // OnDisable zeroes the finish. Reapply it without enumerating
                // every shared material, including the newly seated occupant.
                Apply(percent);
                ApplySoot(sootPercent);
                return;
            }
            block = new MaterialPropertyBlock();
            panels.Clear();
            windows.Clear();
            var bus = GetComponent<ArticulatedBus>();
            coach = bus;
            chassis.Clear();
            foreach (var panel in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (coach && panel.name == "Chassis") chassis.Add(panel);
                var materials = panel.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] && materials[i].HasProperty(WindowAmount))
                        windows.Add((panel, i, VehicleWindowTint.Classify(panel.transform, coach)));
                }
                foreach (var material in materials)
                {
                    if (!material || !material.HasProperty(Amount)) continue;
                    panels.Add(panel);
                    // Capture the closed panel pose so dirt follows doors as they swing.
                    panel.GetPropertyBlock(block);
                    var closed = transform.worldToLocalMatrix * panel.localToWorldMatrix;
                    if (bus)
                    {
                        // Both FBX sections have unit scale and identity rotations at rest.
                        // Use the rest pose even if the trailer is bent or doors are open
                        // when the parking row is shown again. The sill is 60 cm below the pivot.
                        Vector3 origin = Vector3.up * .60f;
                        for (var t = panel.transform; t != transform && t != bus.trailer.transform; t = t.parent)
                            origin += t.localPosition;
                        closed = Matrix4x4.Translate(origin);
                    }
                    block.SetMatrix(PanelToCar, closed);
                    if (coach) block.SetFloat(CoachFinish, 1f);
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
                for (int j = windows.Count - 1; j >= 0; j--)
                {
                    var (pane, slot, group) = windows[j];
                    if (pane != original[i]) continue;
                    pane.GetPropertyBlock(block, slot);
                    copies[i].SetPropertyBlock(block, slot);
                    windows.Add((copies[i], slot, group));
                }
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
                windows.RemoveAll(entry => entry.pane == panel);
                finishes.RemoveAll(entry => entry.renderer == panel);
            }
        }

        void Update()
        {
            if (applied != percent || appliedSnow != busSnowPercent) Apply(percent);
            else if (!appliedTint.Matches(tint)) ApplyWindows(percent);
            if (appliedSoot != sootPercent) ApplySoot(sootPercent);
        }

        void OnDisable() { Apply(0); ApplySoot(0); }

        void ApplyWindows(int value)
        {
            tint.Clamp();
            appliedTint = tint;
            foreach (var (pane, index, group) in windows)
            {
                if (!pane) continue;
                pane.GetPropertyBlock(block, index);
                block.SetFloat(WindowAmount, value * .01f);
                block.SetFloat(WindowTint, tint.Amount(group));
                if (coach) block.SetFloat(CoachSnow, appliedSnow * .01f);
                pane.SetPropertyBlock(block, index);
            }
        }

        void Apply(int value)
        {
            applied = value;
            appliedSnow = isActiveAndEnabled ? busSnowPercent : 0;
            float snow = appliedSnow * .01f;
            foreach (var bottom in chassis)
            {
                if (!bottom) continue;
                bottom.GetPropertyBlock(block);
                block.SetFloat(CoachSnow, snow);
                block.SetMatrix(PanelToCar, Matrix4x4.Translate(Vector3.up * .60f));
                bottom.SetPropertyBlock(block);
            }
            ApplyWindows(value);
            foreach (var panel in panels)
            {
                if (!panel) continue;
                panel.GetPropertyBlock(block);
                block.SetFloat(Amount, value * .01f);
                if (coach) block.SetFloat(CoachSnow, snow);
                panel.SetPropertyBlock(block);
            }
        }
    }
}
