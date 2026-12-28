using UnityEngine;

namespace Driving
{
    public sealed class RinkFloodlights : MonoBehaviour
    {
        public Light[] lamps;
        public Renderer[] lenses;
        public float intensity = 2.8f;
        WorldAtmosphere atmosphere;
        MaterialPropertyBlock block;
        float previous = -1;
        float nextSearch;

        void OnEnable()
        {
            previous = -1;
            nextSearch = 0;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (!atmosphere && Time.unscaledTime >= nextSearch)
            {
                atmosphere = FindFirstObjectByType<WorldAtmosphere>();
                nextSearch = Time.unscaledTime + 2;
            }
            SetLevel(atmosphere ? atmosphere.RinkLightLevel : 1f);
        }

        void OnDisable() => SetLevel(0);

        public void SetLevel(float level)
        {
            if (Mathf.Approximately(previous, level)) return;
            previous = level;
            foreach (var lamp in lamps)
            {
                lamp.enabled = level > 0;
                lamp.intensity = intensity * level;
            }
            block ??= new MaterialPropertyBlock();
            block.SetColor("_EmissionColor", new Color(2f, 1.48f, .8f) * level);
            foreach (var lens in lenses) lens.SetPropertyBlock(block);
        }
    }
}
