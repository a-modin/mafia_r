using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    internal sealed class PistolFlash
    {
        const float Duration = .055f;
        readonly Light light;
        readonly Material flame;
        float age;
        int shot;

        internal PistolFlash(Transform muzzle)
        {
            var burst = new GameObject("Вспышка ТТ");
            burst.SetActive(false);
            burst.transform.SetParent(muzzle, false);
            burst.transform.localPosition = Vector3.forward * .055f;
            burst.transform.localScale = Vector3.one * .55f;
            burst.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer = burst.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            flame = new Material(Resources.Load<Shader>("PistolFlash"));
            renderer.sharedMaterial = flame;

            light = burst.AddComponent<Light>();
            light.type = LightType.Point;
            light.renderMode = LightRenderMode.ForcePixel;
            light.color = new Color(1f, .61f, .29f);
            light.range = 2.4f;
            light.shadows = LightShadows.None;
        }

        internal void Ignite()
        {
            age = 0f;
            flame.SetFloat("_Seed", (++shot % 97) * 7.31f);
            light.gameObject.SetActive(true);
            Advance(0f);
        }

        internal void Advance(float dt)
        {
            if (!light.gameObject.activeSelf) return;
            age += dt;
            if (age >= Duration)
            {
                light.intensity = 0f;
                light.gameObject.SetActive(false);
                return;
            }
            float phase = age / Duration;
            float energy = 1f - Mathf.SmoothStep(0f, 1f, phase);
            flame.SetFloat("_Phase", phase);
            light.intensity = 2.1f * energy * energy;
        }

        internal void Dispose() => Object.Destroy(flame);
    }
}
