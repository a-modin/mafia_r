using UnityEngine;

namespace Driving
{
    public sealed partial class VehicleDamage
    {
        [SerializeField] float lowerStrikeOffset;

        // Use the solid collider only to find the car. Its boxes span several doors and windows.
        internal readonly struct StrikeHit
        {
            readonly VehicleDamage car;
            readonly Renderer surface;
            readonly Vector3 localPoint;

            internal StrikeHit(VehicleDamage car, Renderer surface, Vector3 point)
            {
                this.car = car;
                this.surface = surface;
                localPoint = surface.transform.InverseTransformPoint(point);
            }

            internal Vector3 Point => surface.transform.TransformPoint(localPoint);
            internal bool Valid => car && surface && surface.enabled && surface.gameObject.activeInHierarchy;
            internal void Apply(Vector3 direction, bool kick) => car.StrikeSurface(surface, Point, direction, kick);
        }

        internal static StrikeHit FindStrike(Transform actor, bool kick)
        {
            // Check the centre first, then allow a small steering correction to a visible
            // pane or lens. Each ray must clear obstacles and hit the same car.
            const float reach = 1.15f;
            if (!kick && CastBand(1.12f, out var upper)) return upper;
            CastBand(.69f, out var lower, low: true);
            return lower;

            bool CastBand(float height, out StrikeHit result, bool low = false)
            {
                result = default;
                var origin = actor.position + Vector3.up * height;
                var ray = new Ray(origin, actor.forward);
                var car = FindCar(ray);
                if (!car || car.HasExploded) return false;
                if (low && car.lowerStrikeOffset != 0f)
                {
                    // The Samara lamps sit below the sedan strike line. Recheck occlusion at lens height.
                    origin.y += car.lowerStrikeOffset;
                    ray.origin = origin;
                    if (FindCar(ray) != car) return false;
                }
                car.Prepare();
                result = Pick(car, ray, out bool fragile);
                if (fragile) return true;

                float best = .18f;
                for (int side = -1; side <= 1; side += 2)
                {
                    var edge = new Ray(origin, actor.forward + actor.right * (.27f * side));
                    if (FindCar(edge) != car) continue;
                    var candidate = Pick(car, edge, out fragile, breakablesOnly: true);
                    if (!fragile) continue;
                    float offset = Mathf.Abs(Vector3.Dot(candidate.Point - origin, actor.right));
                    if (offset >= best) continue;
                    best = offset;
                    result = candidate;
                }
                return result.Valid;
            }

            static VehicleDamage FindCar(Ray ray)
            {
                // The chassis collider can end below the glass. Only use a lower probe
                // when the strike line was clear, and still pick the mesh at strike height.
                if (!Physics.Raycast(ray, out var hit, reach, ~0, QueryTriggerInteraction.Ignore) &&
                    !Physics.Raycast(ray.origin - Vector3.up * .4f, ray.direction, out hit, reach, ~0,
                        QueryTriggerInteraction.Ignore)) return null;
                return hit.collider.GetComponentInParent<VehicleDamage>();
            }

            static StrikeHit Pick(VehicleDamage car, Ray ray, out bool fragile, bool breakablesOnly = false)
            {
                float nearest = reach;
                Renderer surface = null;
                void Check(Renderer candidate)
                {
                    if (candidate && candidate.transform.IsChildOf(car.transform) &&
                        MeshPick.Closer(candidate, ray, ref nearest)) surface = candidate;
                }
                foreach (var pane in car.glass)
                    if (pane.fallAt <= 0) Check(pane.pane);
                foreach (var lamp in car.lamps)
                    if (!lamp.broken) Check(lamp.lens);
                fragile = false;
                if (breakablesOnly && !surface) return default;
                var breakable = surface;
                foreach (var panel in car.panelState.panels)
                    if (panel.filter && panel.filter.TryGetComponent<Renderer>(out var renderer)) Check(renderer);
                fragile = surface && surface == breakable;
                return surface ? new StrikeHit(car, surface, ray.GetPoint(nearest)) : default;
            }
        }

        void StrikeSurface(Renderer surface, Vector3 point, Vector3 direction, bool kick)
        {
            var audio = GetComponent<VehicleAudio>();
            foreach (var pane in glass)
            {
                if (pane.pane != surface || pane.fallAt > 0 || PaneFracture.Open(surface, point)) continue;
                DamageGlass(pane, point, direction, 7f);
                if (audio) audio.PlayWindowBreak(point, pane == windshield, strike: true);
                return;
            }
            foreach (var lamp in lamps)
            {
                if (lamp.lens != surface || lamp.broken) continue;
                BreakLamp(lamp);
                if (audio) audio.PlayHeadlightBreak(point, 1, strike: true);
                return;
            }
            foreach (var panel in panelState.panels)
            {
                if (!panel.filter || panel.filter.transform != surface.transform) continue;
                if (DentPanel(panel, point, direction, kick) && audio) audio.PlayBodyStrike(point, kick);
                return;
            }
        }

        // Work in metres even on scaled or hinged doors. Never undo existing crash damage.
        static bool DentPanel(Panel panel, Vector3 point, Vector3 direction, bool kick)
        {
            var view = panel.filter.transform;
            var toWorld = view.localToWorldMatrix;
            var inward = view.InverseTransformVector(direction);
            float radius = kick ? .30f : .26f;
            float depth = kick ? .05f : .035f;
            bool changed = false;
            for (int i = 0; i < panel.vertices.Length; i++)
            {
                var vertex = panel.vertices[i];
                float distance = (toWorld.MultiplyPoint3x4(vertex) - point).sqrMagnitude;
                if (distance >= radius * radius) continue;
                float weight = 1f - distance / (radius * radius);
                float used = toWorld.MultiplyVector(vertex - panel.rest[i]).magnitude;
                float amount = Mathf.Min(depth * weight * weight, .085f - used);
                if (amount <= 0f) continue;
                panel.vertices[i] += inward * amount;
                changed = true;
            }
            if (changed) RefreshPanel(panel);
            return changed;
        }
    }
}
