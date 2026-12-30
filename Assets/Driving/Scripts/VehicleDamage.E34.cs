using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class VehicleDamage
    {
        // The E34 has a single stamped nose and four independent round headlights.
        // Each rigid assembly follows two bolts on the deformable lower lip.
        [System.Serializable]
        sealed class FrontModule
        {
            [SerializeReference] public Panel rail;
            public int left, right;
            public Vector3 pivot;
            public Renderer lens;
            public bool fog, visible, strained;
            public List<MountPose> parts = new();
        }

        [System.Serializable]
        struct MountPose
        {
            public Transform view;
            public Vector3 position;
            public Quaternion rotation;
        }

        bool isE34;
        List<FrontModule> e34Modules;
        bool HasE34Front => e34Modules is { Count: > 0 };

        static bool IsE34RearOptic(string name)
        {
            if (!name.StartsWith("Reflector_") && !name.StartsWith("Optic_")) return false;
            return name.Contains("_Tail_") || name.Contains("_Reverse_") || name.Contains("_Stop_")
                || name.Contains("_FogRear_") || name.Contains("_TurnRear_");
        }

        // Rectangular lamp sections are part of the rear panel or the moving lid.
        // Bend the lenses, bowls and bulbs together and carry each light on its lens.
        void PrepareE34Rear()
        {
            void Bind(Renderer lens, Light light)
            {
                if (!lens || !light) return;
                var panel = panelState.panels.Find(p => p.filter.transform == lens.transform);
                panel?.BindFitting(light.transform, lens.bounds.center);
                var lamp = lamps.Find(l => l.lens == lens);
                if (lamp != null) lamp.beam = light;
            }
            foreach (var signal in indicators)
                if (signal.lens.name.StartsWith("RearIndicator_")) Bind(signal.lens, signal.light);
            if (!TryGetComponent<VehicleEffects>(out var effects)) return;
            for (int i = 0; i < effects.brakeLenses.Length && i < effects.brakeLights.Length; i++)
                Bind(effects.brakeLenses[i], effects.brakeLights[i]);
            for (int i = 0; i < effects.reverseLenses.Length && i < effects.reverseLights.Length; i++)
                Bind(effects.reverseLenses[i], effects.reverseLights[i]);
            if (effects.exhaust)
                panelState.panels.Find(p => p.filter.name == "Exhaust_Inner")?.BindFitting(
                    effects.exhaust.transform, effects.exhaust.transform.position);
        }

        void PrepareE34Front(Transform model)
        {
            var rail = panelState.frontSupport;
            var bumper = panelState.panels.Find(p => p.filter.name == "Bumper_Front");
            if (rail == null || bumper == null) return;
            e34Modules = new List<FrontModule>(8);
            var hood = panelState.hoodPanel;
            if (hood != null && hood.filter.transform.Find("Badge_Wings") is Transform badge)
            {
                hood.BindFitting(badge, badge.position);
            }

            void Bind(Renderer lens, Panel support, Light beam, params Transform[] fittings)
            {
                if (!lens) return;
                var pivot = transform.InverseTransformPoint(lens.transform.position);
                var seat = pivot;
                bool fog = support == bumper;
                seat.y = fog ? .33f : .557f;
                seat.z += fog ? .1f : 0f;
                var module = new FrontModule {
                    rail = support, lens = lens, visible = lens.enabled, fog = fog, pivot = pivot,
                    left = ClosestVertex(support, transform.TransformPoint(seat - Vector3.right * .072f)),
                    right = ClosestVertex(support, transform.TransformPoint(seat + Vector3.right * .072f))
                };
                void Include(Transform t)
                {
                    if (t) module.parts.Add(new MountPose { view = t, position = t.localPosition, rotation = t.localRotation });
                }
                Include(lens.transform);
                if (beam) Include(beam.transform);
                foreach (var t in fittings) Include(t);
                e34Modules.Add(module);
            }

            foreach (var lamp in lamps)
            {
                if (lamp.lens.name != "Headlight") continue;
                float x = model.InverseTransformPoint(lamp.lens.transform.position).x;
                string unit = (Mathf.Abs(x) > .45f ? "Low_" : "High_") + (x < 0 ? "L" : "R");
                Bind(lamp.lens, rail, lamp.beam, model.Find("Bezel_" + unit),
                    model.Find("Reflector_" + unit), model.Find("Optic_" + unit));
            }
            foreach (var indicator in indicators)
            {
                if (indicator.lens.name is not ("PositionLamp_L" or "PositionLamp_R")) continue;
                string side = indicator.lens.name.EndsWith("_L") ? "L" : "R";
                Bind(indicator.lens, rail, indicator.light, model.Find("Reflector_Turn_" + side), model.Find("Optic_Turn_" + side));
            }
            var lower = bumper.filter.transform;
            foreach (string side in new[] { "L", "R" })
                Bind(lower.Find("Lens_Fog_" + side)?.GetComponent<Renderer>(), bumper, null,
                    lower.Find("Fog_Rim_" + side), lower.Find("Reflector_Fog_" + side), lower.Find("Optic_Fog_" + side));
        }

        void UpdateE34Front()
        {
            foreach (var unit in e34Modules)
            {
                var rail = unit.rail;
                if (!rail.deformed || !rail.filter || !unit.lens) continue;
                var toCar = transform.worldToLocalMatrix * rail.filter.transform.localToWorldMatrix;
                Vector3 Shift(int i) => toCar.MultiplyVector(rail.vertices[i] - rail.rest[i]);
                var a = Shift(unit.left);
                var b = Shift(unit.right);
                if (a == Vector3.zero && b == Vector3.zero && !unit.strained) continue;
                var offset = (a + b) * .5f;
                var span = toCar.MultiplyVector(rail.rest[unit.right] - rail.rest[unit.left]);
                // A skewed bracket twists the whole reflector, not the circular glass.
                var bentSpan = span + b - a;
                var twist = span.sqrMagnitude < 1e-8f || bentSpan.sqrMagnitude < 1e-8f
                    ? Quaternion.identity
                    : Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(span, bentSpan), 32f);
                var tilt = Quaternion.AngleAxis(Mathf.Clamp(-offset.z * 28f, 0, 12f), Vector3.right);
                var rotation = transform.rotation * (twist * tilt) * Quaternion.Inverse(transform.rotation);
                var pivot = transform.TransformPoint(unit.pivot);
                var moved = pivot + transform.TransformVector(offset);
                foreach (var part in unit.parts)
                {
                    if (!part.view) continue;
                    var parent = part.view.parent;
                    part.view.SetPositionAndRotation(moved + rotation * (parent.TransformPoint(part.position) - pivot),
                        rotation * parent.rotation * part.rotation);
                }
                unit.strained = offset.sqrMagnitude > .10f * .10f || (a - b).sqrMagnitude > .12f * .12f;
                if (unit.fog && unit.strained) unit.lens.enabled = false;
            }
        }

        bool E34LensStrained(Renderer lens)
        {
            foreach (var unit in e34Modules)
                if (unit.lens == lens) return unit.strained;
            return false;
        }

        void RestoreE34Front()
        {
            foreach (var unit in e34Modules)
            {
                foreach (var part in unit.parts)
                    if (part.view) part.view.SetLocalPositionAndRotation(part.position, part.rotation);
                if (unit.fog && unit.lens) unit.lens.enabled = unit.visible;
                unit.strained = false;
            }
        }
    }
}
