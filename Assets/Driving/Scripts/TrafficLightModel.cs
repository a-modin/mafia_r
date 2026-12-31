using UnityEngine;

namespace Driving
{
    [ExecuteAlways]
    public sealed class TrafficLightModel : MonoBehaviour
    {
        internal static readonly string[] Labels = { "Красный", "Жёлтый", "Зелёный" };
        [SerializeField, InspectorName("Сигнал")] SignalColour signal;
        [Tooltip("Red, amber, green in order from top to bottom")]
        public MeshRenderer[] lenses;
        [SerializeField] MeshFilter housing, post;
        public Light glow, spill;
        public MeshRenderer halo;
        public SignalColour Signal => signal;
        static readonly int Lit = Shader.PropertyToID("_Lit");
        MaterialPropertyBlock block;

        [System.Serializable]
        internal struct Settings
        {
            public int visorMm, heightCm, lightPercent, haloPercent;
            public static Settings Default => new() { visorMm = 58, heightCm = 316, lightPercent = 100, haloPercent = 100 };

            internal Settings Normalized()
            {
                // Older layouts have no dimensions. Zero light and halo are valid choices.
                if (heightCm == 0) return Default;
                return new Settings {
                    visorMm = Mathf.Clamp(visorMm, 15, 160), heightCm = Mathf.Clamp(heightCm, 200, 500),
                    lightPercent = Mathf.Clamp(lightPercent, 0, 300), haloPercent = Mathf.Clamp(haloPercent, 0, 300)
                };
            }

            internal bool Draw(GUIStyle label, GUIStyle button, out Settings next)
            {
                next = this;
                int Slider(string text, int value, int min, int max)
                {
                    GUILayout.Label(text, label);
                    return Mathf.RoundToInt(GUILayout.HorizontalSlider(value, min, max));
                }
                next.visorMm = Slider($"Длина козырька · {visorMm * .1f:0.0} см", visorMm, 15, 160);
                next.heightCm = Slider($"Высота столба · {heightCm * .01f:0.00} м", heightCm, 200, 500);
                next.lightPercent = Slider($"Яркость света · {lightPercent}%", lightPercent, 0, 300);
                next.haloPercent = Slider($"Сила свечения · {haloPercent}%", haloPercent, 0, 300);
                if (GUILayout.Button("Сбросить размеры и свет", button)) next = Default;
                return next.visorMm != visorMm || next.heightCm != heightCm ||
                    next.lightPercent != lightPercent || next.haloPercent != haloPercent;
            }
        }

        internal Settings Current { get; private set; } = Settings.Default;
        float HeightOffset => (Current.heightCm - Settings.Default.heightCm) * .01f;
        float VisorScale => (float)Current.visorMm / Settings.Default.visorMm;
        Mesh customPost, customHousing;
        Mesh originalPost, originalHousing;

        internal void Apply(Settings settings, SignalColour colour)
        {
            var previous = Current;
            Current = settings.Normalized();
            bool resize = previous.heightCm != Current.heightCm;
            bool extend = previous.visorMm != Current.visorMm;
            if (resize)
            {
                float offset = HeightOffset;
                // The head, brackets and pole share a parent. Keep the foot and bolts at ground level.
                post.transform.parent.localPosition = Vector3.up * offset;
                if (!customPost)
                {
                    originalPost = post.sharedMesh;
                    post.sharedMesh = customPost = Instantiate(originalPost);
                }
                var vertices = originalPost.vertices;
                for (int i = 0; i < vertices.Length; i++)
                    if (vertices[i].y < .3f) vertices[i].y -= offset;
                customPost.vertices = vertices;
                customPost.RecalculateBounds();
                var pole = GetComponent<CapsuleCollider>();
                pole.height = Current.heightCm * .01f;
                pole.center = Vector3.up * (pole.height * .5f);
                GetComponent<BoxCollider>().center = new Vector3(-.288f, 2.7f + offset, .005f);
            }
            if (extend)
            {
                if (!customHousing)
                {
                    originalHousing = housing.sharedMesh;
                    housing.sharedMesh = customHousing = Instantiate(originalHousing);
                }
                // In the rotated FBX only the three visors project beyond the 10 cm bezels.
                var vertices = originalHousing.vertices;
                float scale = VisorScale;
                for (int i = 0; i < vertices.Length; i++)
                    if (vertices[i].z > .105f) vertices[i].z = .09f + (vertices[i].z - .09f) * scale;
                customHousing.vertices = vertices;
                customHousing.RecalculateBounds();
                customHousing.RecalculateNormals();
            }
            if ((resize || extend) && TryGetComponent<CourtyardPropSnow>(out var snow)) snow.SurfaceChanged();
            SetSignal(colour);
        }

        void OnDestroy()
        {
            void Release(Mesh mesh)
            {
                if (!mesh) return;
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
            Release(customHousing);
            Release(customPost);
        }

        internal const float MaxSnowDepth = .055f;

        // Local dimensions of the T.1 housing and the three sloping visors, in metres.
        internal void BuildSnow(System.Func<Vector3, float, int> vertex, System.Action<int, int, int> triangle)
        {
            float heightOffset = HeightOffset, visorScale = VisorScale;
            void Cap(int width, int length, float amount, System.Func<float, float, Vector3> surface)
            {
                var row = new int[width + 1];
                for (int j = 0; j <= length; j++)
                {
                    float v = 2f * j / length - 1f;
                    int corner = 0;
                    for (int i = 0; i <= width; i++)
                    {
                        float u = 2f * i / width - 1f;
                        var p = surface(u, v);
                        p.y += heightOffset;
                        float edge = Mathf.Sqrt(Mathf.Max(0, (1 - u*u) * (1 - v*v)));
                        float noise = Mathf.PerlinNoise(p.x * 23 + p.y, p.z * 23 + p.y * 8);
                        float thickness = amount * (.19f + .81f * edge) * (.88f + .24f * noise);
                        int current = vertex(transform.TransformVector(p), thickness);
                        if (i > 0 && j > 0)
                        {
                            triangle(corner, row[i - 1], row[i]);
                            triangle(row[i], row[i - 1], current);
                        }
                        corner = row[i];
                        row[i] = current;
                    }
                }
            }

            Cap(20, 14, 1f, (u, v) => new Vector3(
                -.288f + .135f * u * (1 - .07f * Mathf.Pow(v, 8)),
                3.110f - .005f * Mathf.Pow(u, 8) - .004f * Mathf.Pow(v, 8),
                .004f + .093f * v * (1 - .08f * Mathf.Pow(u, 8))));

            void Visor(float front, float back, float amount)
            {
                Cap(18, 8, amount, (u, v) =>
                {
                    float x = .099f * u * (1 - .06f * Mathf.Pow(v, 6));
                    float z = -.119f + .0285f * v * (1 - .05f * Mathf.Pow(u, 6));
                    float crown = Mathf.Lerp(front, back, (z + .148f) / .058f);
                    float drop = .126f - Mathf.Sqrt(.126f * .126f - x * x);
                    return new Vector3(-.2907f + x, crown - drop, -.09f + (z + .09f) * visorScale);
                });
            }
            Visor(3.079f, 3.091f, .73f);
            Visor(2.816f, 2.828f, .41f);
            Visor(2.540f, 2.556f, .34f);

            Cap(8, 8, .26f, (u, v) => new Vector3(
                .045f * u * Mathf.Sqrt(1 - .5f * v*v), 3.161f,
                .045f * v * Mathf.Sqrt(1 - .5f * u*u)));
        }

        void OnEnable() => SetSignal(signal);

#if UNITY_EDITOR
        void OnValidate()
        {
            // Renderer changes must run on the main thread after deserialization.
            UnityEditor.EditorApplication.delayCall -= Refresh;
            UnityEditor.EditorApplication.delayCall += Refresh;
        }

        void Refresh()
        {
            if (this && isActiveAndEnabled && !UnityEditor.EditorUtility.IsPersistent(this))
                SetSignal(signal);
        }
#endif

        public void SetSignal(SignalColour colour)
        {
            signal = colour is SignalColour.Amber or SignalColour.Green ? colour : SignalColour.Red;
            if (lenses == null) return;
            block ??= new MaterialPropertyBlock();
            for (int i = 0; i < lenses.Length; i++)
            {
                if (!lenses[i]) continue;
                lenses[i].GetPropertyBlock(block);
                block.SetFloat(Lit, i == (int)signal ? 1f : 0f);
                lenses[i].SetPropertyBlock(block);
            }
            if (!glow || (int)signal >= lenses.Length || !lenses[(int)signal]) return;
            glow.color = signal switch
            {
                SignalColour.Red => new Color(1f, .045f, .008f),
                SignalColour.Amber => new Color(1f, .52f, .015f),
                _ => new Color(.015f, 1f, .29f)
            };
            float brightness = Current.lightPercent * .01f;
            glow.intensity = 1.2f * brightness;
            if (spill)
            {
                spill.color = glow.color;
                // Compensate for the lower lamps being closer to the snow.
                float power = signal switch { SignalColour.Red => 3.35f, SignalColour.Amber => 2.55f, _ => 1.95f };
                spill.intensity = power * brightness / 3f;
            }
            if (halo)
            {
                block.Clear();
                block.SetColor("_Tint", glow.color * (Current.haloPercent * .01f));
                halo.SetPropertyBlock(block);
            }
            glow.transform.position = lenses[(int)signal].transform.position - transform.forward * .065f;
        }
    }
}

