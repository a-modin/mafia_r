using UnityEngine;

namespace Driving
{
    public sealed class VehicleLightbar : MonoBehaviour
    {
        public Renderer blueLens, redLens;
        public Light blueLight, redLight;
        public bool Flashing { get; private set; }

        static readonly int Pulse = Shader.PropertyToID("_Pulse");
        MaterialPropertyBlock block;
        VehicleController vehicle;
        float phase;

        public void SetFlashing(bool flashing)
        {
            if (Flashing == flashing) return;
            if (flashing)
            {
                if (!isActiveAndEnabled) return;
                vehicle = GetComponentInParent<VehicleController>();
                if (vehicle && vehicle.EquipmentDisabled) return;
            }
            Flashing = flashing;
            phase = 0;
            SetLamp(blueLens, blueLight, flashing ? 1f : 0f);
            SetLamp(redLens, redLight, 0f);
        }

        void OnDisable() => SetFlashing(false);
        void Update() => Advance(Time.deltaTime);

        internal void Advance(float dt)
        {
            if (!Flashing) return;
            if (vehicle && vehicle.EquipmentDisabled)
            {
                SetFlashing(false);
                return;
            }

            // Two out-of-phase sweeps of the rotating reflectors.
            phase = Mathf.Repeat(phase + dt, 1f);
            float sweep = Mathf.Cos(phase * 2f * Mathf.PI);
            SetLamp(blueLens, blueLight, Mathf.Pow(Mathf.Max(0, .35f + .65f * sweep), 3));
            SetLamp(redLens, redLight, Mathf.Pow(Mathf.Max(0, .35f - .65f * sweep), 3));
        }

        void SetLamp(Renderer lens, Light lamp, float strength)
        {
            block ??= new MaterialPropertyBlock();
            lens.GetPropertyBlock(block);
            block.SetFloat(Pulse, strength);
            lens.SetPropertyBlock(block);
            lamp.intensity = 3.5f * strength;
            lamp.enabled = strength > .01f;
        }
    }
}
