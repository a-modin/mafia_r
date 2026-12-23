using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    // Run before the volume samples the source in LateUpdate.
    [DefaultExecutionOrder(-50), DisallowMultipleComponent]
    public sealed class Burnable : MonoBehaviour
    {
        [Tooltip("Optional moving attachment, e.g. a bone. Defaults to this transform.")]
        public Transform anchor;
        public Vector3 localOffset;
        [Tooltip("Enable for surface emitters. An internal source can be blocked by its own collider.")]
        public bool collideWithOwner;
        [Tooltip("Distance in metres to cast light from opposite sides of the object. Zero uses a single central light.")]
        [Min(0f)] public float surfaceLightOffset;
        [Tooltip("World-space size of the emitting region in metres. Applied on ignition.")]
        public Vector3 size = new Vector3(.8f, .25f, .8f);
        [Range(.05f, 2f)] public float intensity = 1f;
        [Range(0f, 4f)] public float smoke = 1f;
        [Tooltip("Seconds until burnout. Zero burns until extinguished.")]
        [Min(0f)] public float duration;
        [Min(.01f)] public float ignitionHeat = 1f;
        [Min(0f)] public float coolingPerSecond = .2f;
        internal bool ashHandledByStack;
        internal float emberSmoke;
        float visibility = 1f;
        Vector3 stackFrom, stackTo;
        float stackStart, stackInterval;

        // Group membership is sampled at 4 Hz. Keep the light and fuel continuous between samples.
        internal void SetStackFire(float flame, float embers, float opacity, float interval)
        {
            stackTo = new Vector3(flame * flame, embers, opacity);
            stackFrom = IsBurning ? new Vector3(intensity, emberSmoke, visibility) : stackTo;
            stackStart = Time.time;
            stackInterval = interval;
            if (!IsBurning)
            {
                UpdateStackFire();
                Ignite();
            }
        }

        void UpdateStackFire()
        {
            var state = Vector3.Lerp(stackFrom, stackTo, (Time.time - stackStart) / stackInterval);
            intensity = state.x;
            emberSmoke = state.y;
            visibility = state.z;
        }

        public bool IsBurning => effect;
        public event System.Action<bool> BurningChanged;

        Transform effect;
        Light frontLight, backLight;
        float heat, elapsed;
        internal Vector3 Position => (anchor ? anchor : transform).TransformPoint(localOffset);

        public void AddHeat(float amount)
        {
            if (!isActiveAndEnabled || IsBurning) return;
            heat = Mathf.Max(0f, heat + amount);
            if (heat >= ignitionHeat) Ignite();
        }

        public void Ignite()
        {
            if (!isActiveAndEnabled || IsBurning) return;
            heat = elapsed = 0f;
            // A separate root keeps scaled or animated parents from stretching the grid.
            effect = new GameObject("Fire · " + name).transform;
            SceneManager.MoveGameObjectToScene(effect.gameObject, gameObject.scene);
            effect.position = Position;
            var extent = Vector3.Max(size, Vector3.one * .15f);
            FireVolume.TryCreate(effect, new ObjectSource(this, extent), "Flames");
            if (!ashHandledByStack) effect.gameObject.AddComponent<GroundAsh>().strength = intensity;
            if (surfaceLightOffset > 0f)
            {
                var central = effect.GetComponentInChildren<Light>();
                if (central) central.enabled = false;
                frontLight = CreateSurfaceLight();
                backLight = CreateSurfaceLight();
                UpdateLighting();
            }
            if (TryGetComponent<WalkingPlayer>(out _)) CrateFire.Source(this, true);
            BurningChanged?.Invoke(true);
        }

        Light CreateSurfaceLight()
        {
            var lamp = new GameObject("Fire reflection").AddComponent<Light>();
            lamp.transform.SetParent(effect, false);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, .42f, .12f);
            lamp.range = 5.25f;
            lamp.renderMode = LightRenderMode.ForcePixel;
            lamp.shadows = LightShadows.None;
            return lamp;
        }

        void UpdateLighting()
        {
            var offset = transform.forward * surfaceLightOffset;
            frontLight.transform.localPosition = Vector3.up * .25f + offset;
            backLight.transform.localPosition = Vector3.up * .12f - offset;
            frontLight.intensity = intensity * (1.45f + .7f * Mathf.PerlinNoise(elapsed * 7f, .2f));
            backLight.intensity = intensity * (1.45f + .7f * Mathf.PerlinNoise(elapsed * 6f, 4.2f));
        }

        void LateUpdate()
        {
            if (!effect)
            {
                heat = Mathf.Max(0f, heat - coolingPerSecond * Time.deltaTime);
                return;
            }
            if (stackInterval > 0) UpdateStackFire();
            effect.position = Position;
            elapsed += Time.deltaTime;
            if (frontLight && backLight) UpdateLighting();
            if (duration > 0f && elapsed >= duration) Extinguish();
        }

        void OnDisable() => Extinguish();

        public void Extinguish()
        {
            heat = 0f;
            if (!effect) return;
            CrateFire.Source(this, false);
            effect.gameObject.SetActive(false);
            frontLight = backLight = null;
            Destroy(effect.gameObject);
            effect = null;
            BurningChanged?.Invoke(false);
        }

        sealed class ObjectSource : FireSource
        {
            readonly Burnable owner;
            Vector3 extent;
            readonly float cell;
            internal ObjectSource(Burnable owner, Vector3 extent)
            {
                this.owner = owner;
                this.extent = extent;
                cell = Mathf.Max(.0625f, Mathf.Max(extent.x, Mathf.Max(extent.y, extent.z)) / 32f);
            }

            internal override Vector3 Source => owner.effect.position;
            internal override float Cell => cell;
            internal override float Strength(float clock) => owner.intensity;
            internal override bool Ignore(Collider col) =>
                !owner.collideWithOwner && col.transform.IsChildOf(owner.transform);
            internal override float Smoke => owner.smoke;
            internal override float EmberSmoke => owner.emberSmoke;
            internal override float Visibility => owner.visibility;
            internal override void Configure(ComputeShader solver) =>
                solver.SetVector("EmitterHalfSize", Vector3.Max(extent * .5f, Vector3.one * Cell));
            internal override void Follow(Transform grid, Light glow, Vector3 size, float level)
            {
                grid.SetPositionAndRotation(Source + Vector3.up * (size.y*.5f - extent.y*.5f - .25f), Quaternion.identity);
                if (glow) glow.transform.position = Source + Vector3.up * .2f;
            }
            internal override Vector3 Transport(ComputeShader solver, Vector3 shift, Vector3 size)
            {
                // A burning stack can grow inside the same simulation grid.
                var next = Vector3.Max(owner.size, Vector3.one * .15f);
                if (next != extent)
                {
                    extent = next;
                    Configure(solver);
                }
                return shift * .55f;
            }
        }
    }
}
