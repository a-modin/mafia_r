using UnityEngine;

namespace Driving
{
    public sealed class VehicleLightbar : MonoBehaviour
    {
        public Renderer blueLens, redLens;
        public Light blueLight, redLight;
        public bool Flashing { get; private set; }

        static readonly int Pulse = Shader.PropertyToID("_Pulse");
        static Cubemap leftSpill, rightSpill;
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
                MaskRoof(blueLight);
                MaskRoof(redLight);
            }
            Flashing = flashing;
            phase = 0;
            SetLamp(blueLens, blueLight, flashing ? 1f : 0f);
            SetLamp(redLens, redLight, 0f);
        }

        // The two reflectors are fixed relative to the roof. Share their angular
        // masks across cars instead of rendering six point shadows per flash.
        static void MaskRoof(Light lamp)
        {
            bool right = lamp.transform.localPosition.x > 0;
            ref Cubemap spill = ref (right ? ref rightSpill : ref leftSpill);
            if (!spill) spill = RoofCookie(right ? 1 : -1);
            // At roof height the first unobstructed patch of ground is already
            // several metres from the bulb. Leave room for the light to fade.
            lamp.range = 9f;
            lamp.cookie = spill;
            // Vertex lights ignore cookies when the pixel light budget is full.
            lamp.renderMode = LightRenderMode.ForcePixel;
        }

        static Cubemap RoofCookie(int side)
        {
            const int size = 32;
            var map = new Cubemap(size, TextureFormat.RGBA32, false)
            {
                name = "Lightbar roof mask",
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            for (int face = 0; face < 6; face++)
            {
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (2*x + 1f)/size - 1, v = (2*y + 1f)/size - 1;
                    Vector3 ray = (CubemapFace)face switch
                    {
                        CubemapFace.PositiveX => new Vector3(1,-v,-u),
                        CubemapFace.NegativeX => new Vector3(-1,-v,u),
                        CubemapFace.PositiveY => new Vector3(u,1,v),
                        CubemapFace.NegativeY => new Vector3(u,-1,-v),
                        CubemapFace.PositiveZ => new Vector3(u,-v,1),
                        _ => new Vector3(-u,-v,-1)
                    };
                    // At the near drip rail the light clears the roof at a
                    // steeper angle than across the cabin or over the glass.
                    float outward = ray.x * side;
                    float clearance = Mathf.Max(outward * 1.12f, -.22f * outward);
                    clearance = Mathf.Max(clearance, .36f * Mathf.Abs(ray.z));
                    float transmission = Mathf.SmoothStep(0, 1, (ray.y + clearance) / .34f);
                    pixels[y*size+x] = Color.white * transmission;
                }
                map.SetPixels(pixels, (CubemapFace)face);
            }
            map.Apply(false, true);
            return map;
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
            lamp.intensity = 5f * strength;
            lamp.enabled = strength > .01f;
        }
    }
}
