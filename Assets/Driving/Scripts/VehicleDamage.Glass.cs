using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class VehicleDamage
    {
        public enum GlassType { Laminated, Tempered }

        [System.Serializable]
        public struct PaneOverride
        {
            public Renderer pane;
            public GlassType type;
        }

        internal const int DefaultTemperedHits = 5;
        internal const float DefaultTemperedCellSize = .027f;
        internal const float DefaultCrumbleDelay = .19f;

        [Header("Vehicle glass")]
        public GlassType windshieldType = GlassType.Laminated;
        public GlassType rearGlassType = GlassType.Tempered;
        public GlassType sideGlassType = GlassType.Tempered;
        public PaneOverride[] paneOverrides = System.Array.Empty<PaneOverride>();
        [Min(1)] public int laminatedCriticalHits = 5;
        [Min(1)] public int temperedShatterHits = DefaultTemperedHits;
        [Min(2.5f), Tooltip("Скорость удара при ДТП, м/с")] public float glassImpactSpeed = 7f;
        [Range(.08f, .8f), Tooltip("Длина радиальных трещин, м")] public float crackReach = .175f;
        [Range(.04f, .32f), Tooltip("Радиус разрыва плёнки, м")] public float criticalHoleRadius = .14f;
        [Range(0, 1)] public float laminatedHaze = .5f;
        [Range(.01f, .08f), Tooltip("Размер ячеек закалённого стекла, м")] public float temperedCellSize = DefaultTemperedCellSize;
        [Range(0, 1), Tooltip("Задержка до осыпания, с")] public float crumbleDelay = DefaultCrumbleDelay;

        [System.Serializable]
        sealed class Glass
        {
            public Renderer pane;
            public bool enabled, broken, cracked;
            public float heat;
            public int hits;
            public PaneFracture fracture;
            public float fallAt;
            public Vector3 localPoint, localImpulse;
            public Collider[] disabledShapes;
        }

        readonly List<Glass> glass = new();
        Glass windshield;
        GlassDebris debris;
        int crumbling;
        internal int GlassRevision { get; private set; }
        internal bool WindshieldBroken => windshield != null && windshield.broken;

        public GlassType TypeOfGlass(Renderer pane)
        {
            foreach (var entry in paneOverrides)
                if (entry.pane == pane) return entry.type;
            return pane.name switch
            {
                "Glass_Windshield" => windshieldType,
                "Glass_Rear" => rearGlassType,
                _ => sideGlassType
            };
        }

        // A retained laminate can be struck again even after the film tears.
        internal enum GlassHit { Decal, Fractured, Miss }

        internal GlassHit HitGlassWithBullet(Renderer surface, Vector3 point, Vector3 direction)
        {
            Prepare();
            foreach (var pane in glass)
            {
                if (pane.pane != surface) continue;
                if (!surface.enabled || pane.fallAt > 0 || PaneFracture.Open(surface, point)) return GlassHit.Miss;
                pane.hits++;
                if (TypeOfGlass(surface) == GlassType.Tempered && pane.hits < temperedShatterHits)
                    return GlassHit.Decal;
                DamageGlass(pane, point, direction, 7f, bullet: true);
                return pane.broken ? GlassHit.Fractured : GlassHit.Decal;
            }
            return GlassHit.Decal;
        }

        void DamageGlass(Glass pane, Vector3 point, Vector3 direction, float speed, bool bullet = false)
        {
            var view = pane.pane;
            if (pane.fallAt > 0 || !view || !view.enabled) return;
            bool laminated = TypeOfGlass(view) == GlassType.Laminated;
            var impulse = direction * Mathf.Min(speed * .12f, 2f);
            if (laminated)
            {
                // Frame distortion cracks the laminate across the pane. Only a
                // projectile punctures the film and counts toward local tearing.
                if (!bullet)
                {
                    if (speed >= LaminateReleaseSpeed(pane))
                    {
                        DropPane(pane, view.bounds.center, impulse);
                        return;
                    }
                    pane.broken = pane.cracked = true;
                    pane.fracture ??= new PaneFracture(view);
                    pane.fracture.CrackWindshield(point, Mathf.InverseLerp(glassImpactSpeed, 22f, speed));
                    return;
                }
                float load = Mathf.Clamp01((float)pane.hits / Mathf.Max(1, laminatedCriticalHits));
                bool torn = load >= 1;
                pane.broken |= torn;
                float radius = torn ? criticalHoleRadius : .013f;
                pane.fracture ??= new PaneFracture(view);
                pane.fracture.Puncture(point, radius, crackReach, load * laminatedHaze, pane.hits, torn);
                if (torn && Application.isPlaying && !view.forceRenderingOff)
                    GetDebris().Emit(new Bounds(point, Vector3.one * radius * 2), point,
                        (body ? body.linearVelocity : Vector3.zero) + impulse, laminate: true);
                return;
            }

            pane.broken = true;
            if (Application.isPlaying && crumbleDelay > 0)
            {
                pane.fracture ??= new PaneFracture(view);
                pane.fracture.Craze(point, temperedCellSize);
                pane.fallAt = Time.time + crumbleDelay;
                pane.localPoint = view.transform.InverseTransformPoint(point);
                pane.localImpulse = view.transform.InverseTransformDirection(impulse);
                crumbling++;
            }
            else DropPane(pane, point, impulse);
        }

        static float LaminateReleaseSpeed(Glass pane) => pane.cracked ? 16f : 22f;

        bool CanDamageGlassInCrash(Glass pane, float speed) =>
            !pane.broken || (TypeOfGlass(pane.pane) == GlassType.Laminated &&
                (!pane.cracked || speed >= LaminateReleaseSpeed(pane)));

        void AdvanceGlass()
        {
            if (crumbling == 0) return;
            foreach (var pane in glass)
            {
                if (pane.fallAt <= 0 || Time.time < pane.fallAt) continue;
                if (!pane.pane) { RemoveGlass(pane); continue; }
                var t = pane.pane.transform;
                DropPane(pane, t.TransformPoint(pane.localPoint), t.TransformDirection(pane.localImpulse));
            }
        }

        void DropPane(Glass pane, Vector3 point, Vector3 impulse)
        {
            var bounds = pane.pane.bounds;
            RemoveGlass(pane);
            if (!Application.isPlaying || pane.pane.forceRenderingOff) return;
            var velocity = (body ? body.linearVelocity : Vector3.zero) + impulse;
            GetDebris().Emit(bounds, point, velocity);
            if (TypeOfGlass(pane.pane) == GlassType.Tempered) debris.Crumble(pane.pane, velocity);
        }

        void RemoveGlass(Glass pane)
        {
            if (pane.fallAt > 0) crumbling--;
            pane.fallAt = 0;
            pane.broken = true;
            pane.fracture?.Release();
            pane.fracture = null;
            if (!pane.pane) return;
            pane.pane.enabled = false;
            // Production cars share chassis/door boxes. Only switch dedicated shapes.
            pane.disabledShapes = pane.pane.GetComponents<Collider>();
            for (int i = 0; i < pane.disabledShapes.Length; i++)
            {
                var shape = pane.disabledShapes[i];
                if (shape.enabled) shape.enabled = false;
                else pane.disabledShapes[i] = null;
            }
        }

        void RestoreGlass()
        {
            GlassRevision++;
            crumbling = 0;
            foreach (var pane in glass)
            {
                pane.fracture?.Release();
                pane.fracture = null;
                if (pane.pane) pane.pane.enabled = pane.enabled;
                if (pane.disabledShapes != null)
                    foreach (var shape in pane.disabledShapes)
                        if (shape) shape.enabled = true;
                pane.disabledShapes = null;
                pane.broken = pane.cracked = false;
                pane.heat = pane.fallAt = 0f;
                pane.hits = 0;
            }
            if (debris) { Release(debris.gameObject); debris = null; }
        }
    }
}
