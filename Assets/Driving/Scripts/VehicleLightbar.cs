using UnityEngine;

namespace Driving
{
    public sealed class VehicleLightbar : MonoBehaviour
    {
        public Renderer blueLens, redLens;
        public Light blueLight, redLight;
        [SerializeField] bool playSiren = true;
        public bool Flashing { get; private set; }

        static readonly int Pulse = Shader.PropertyToID("_Pulse");
        static readonly int Axis = Shader.PropertyToID("_RotorAxis");
        // Opposite beams repeat every half turn. Share roof-masked patterns across cars.
        const int Steps = 48;
        static readonly Cubemap[,] spill = new Cubemap[2, Steps];
        MaterialPropertyBlock block;
        VehicleController vehicle;
        const float TurnsPerSecond = .8f;
        static Material glareMaterial;
        MeshRenderer blueGlare, redGlare;
        float phase;
        AudioSource siren;
        static int nextSirenOffset;
        const float SirenRange = 105f;
        // Distance is measured from the listener on the camera, often 20–30 m above the road.
        static readonly AnimationCurve SirenGain = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(2f / SirenRange, 1f),
            new Keyframe(10f / SirenRange, .79f, -2.2f, -2.2f),
            new Keyframe(30f / SirenRange, .45f, -1.35f, -1.35f),
            new Keyframe(60f / SirenRange, .16f, -.65f, -.65f),
            new Keyframe(1f, 0f));

        // Unity normalizes the low-pass cutoff over 10–22000 Hz.
        static readonly AnimationCurve SirenCutoff = new AnimationCurve(
            new Keyframe(0f, (12000f - 10f) / 21990f),
            new Keyframe(30f / SirenRange, (4000f - 10f) / 21990f, -.55f, -.55f),
            new Keyframe(60f / SirenRange, (1800f - 10f) / 21990f, -.15f, -.15f),
            new Keyframe(1f, (900f - 10f) / 21990f));

        static MeshRenderer CreateGlare(Light lamp)
        {
            if (!glareMaterial)
                glareMaterial = new Material(Resources.Load<Shader>("BeaconGlare")) { hideFlags = HideFlags.HideAndDontSave };
            var go = new GameObject("Beacon glare") { layer = lamp.gameObject.layer, hideFlags = HideFlags.DontSave };
            go.transform.SetParent(lamp.transform, false);
            go.transform.localScale = Vector3.one * 1.6f;
            go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = glareMaterial;
            go.AddComponent<BeaconFlare>();
            return renderer;
        }

        [ContextMenu("Toggle flashing (Play Mode)")]
        public void ToggleFlashing()
        {
            if (Application.isPlaying) SetFlashing(!Flashing);
        }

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
            if (flashing && playSiren && Application.isPlaying) StartSiren();
            else if (siren) siren.Stop();
            ApplyRotors();
        }

        void StartSiren()
        {
            if (!siren)
            {
                var clip = Resources.Load<AudioClip>("MilitiaSiren");
                if (!clip) return;
                siren = gameObject.AddComponent<AudioSource>();
                siren.playOnAwake = false;
                siren.loop = true;
                siren.clip = clip;
                siren.spatialBlend = 1f;
                siren.minDistance = 2f;
                siren.maxDistance = SirenRange;
                siren.rolloffMode = AudioRolloffMode.Custom;
                siren.SetCustomCurve(AudioSourceCurveType.CustomRolloff, SirenGain);
                siren.dopplerLevel = 1f;
                siren.volume = .09f;
                if (!TryGetComponent<AudioLowPassFilter>(out var filter))
                    filter = gameObject.AddComponent<AudioLowPassFilter>();
                filter.customCutoffCurve = SirenCutoff;
                GameAudio.Route(siren, SoundGroup.Master);
            }
            // Seven offsets across six sweeps keep simultaneous patrol spawns out of unison.
            siren.timeSamples = siren.clip.samples * nextSirenOffset / 7;
            nextSirenOffset = (nextSirenOffset + 3) % 7;
            siren.PlayOutside();
        }

        void ApplyRotors()
        {
            SetLamp(blueLens, blueLight, phase, ref blueGlare);
            if (redLens && redLight) SetLamp(redLens, redLight, phase + .25f, ref redGlare);
        }

        static Cubemap RoofCookie(int side, float angle)
        {
            var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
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
                    var horizontal = new Vector2(ray.x, ray.z).normalized;
                    float alignment = Vector2.Dot(horizontal, axis);
                    float beam = Mathf.Pow(alignment * alignment, 6);
                    pixels[y*size+x] = Color.white * (transmission * (.075f + .925f * beam));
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

            phase = Mathf.Repeat(phase + dt * TurnsPerSecond, 1f);
            ApplyRotors();
        }

        void SetLamp(Renderer lens, Light lamp, float turn, ref MeshRenderer glare)
        {
            float angle = turn * 2f * Mathf.PI;
            block ??= new MaterialPropertyBlock();
            lens.GetPropertyBlock(block);
            block.SetVector(Axis, new Vector4(Mathf.Cos(angle), 0, Mathf.Sin(angle), 0));
            block.SetFloat(Pulse, Flashing ? 1f : 0f);
            lens.SetPropertyBlock(block);
            if (Flashing && !glare) glare = CreateGlare(lamp);
            if (glare)
            {
                glare.enabled = Flashing;
                block.SetColor("_Tint", lamp == redLight ? new Color(1, .075f, .018f) : new Color(.045f, .46f, 1));
                glare.SetPropertyBlock(block);
            }
            lamp.enabled = Flashing;
            lamp.intensity = Flashing ? 5f : 0f;
            if (!Flashing) return;

            int side = lamp.transform.localPosition.x > 0 ? 1 : 0;
            int frame = Mathf.RoundToInt(turn * 2 * Steps) % Steps;
            ref Cubemap mask = ref spill[side, frame];
            if (!mask) mask = RoofCookie(side * 2 - 1, frame * Mathf.PI / Steps);
            lamp.cookie = mask;
            lamp.range = 9f;
            lamp.renderMode = LightRenderMode.ForcePixel;
        }
    }
}
