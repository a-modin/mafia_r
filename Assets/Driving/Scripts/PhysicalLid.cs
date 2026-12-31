using UnityEngine;

namespace Driving
{
    // A damaged hood or trunk lives outside the vehicle hierarchy, even while hinged.
    [DefaultExecutionOrder(550)]
    internal sealed class PhysicalLid : MonoBehaviour
    {
        // The hinge carries a visual copy. The car still controls the original
        // renderers, including lights broken by a second collision.
        [System.Serializable]
        struct LensPair
        {
            public Renderer source, copy;
            public Light glow, copiedGlow;
            public Vector3 glowOffset;
        }
        LensPair[] lenses;
        MaterialPropertyBlock block;

        internal void BindTailLights(Transform source)
        {
            var pairs = new System.Collections.Generic.List<LensPair>();
            var effects = source.GetComponentInParent<VehicleEffects>(true);
            foreach (Transform child in source)
            {
                if (child.name is not ("TailLamp_L" or "TailLamp_R" or "Reverse light")) continue;
                // Both reverse lights have the same name. The plate was removed
                // before cloning and appended after the other children.
                var copy = transform.GetChild(child.GetSiblingIndex());
                var pair = new LensPair { source = child.GetComponent<Renderer>(), copy = copy.GetComponent<Renderer>() };
                if (effects && child.name == "Reverse light")
                {
                    int index = System.Array.IndexOf(effects.reverseLenses, pair.source);
                    if (index >= 0 && index < effects.reverseLights.Length && effects.reverseLights[index])
                    {
                        pair.glow = effects.reverseLights[index];
                        // On the Audi the emitter rides on the operable lid. Its
                        // original becomes inactive when the hinge copy takes over.
                        if (pair.glow.transform.parent == source)
                            pair.copiedGlow = transform.GetChild(pair.glow.transform.GetSiblingIndex()).GetComponent<Light>();
                        pair.glowOffset = child.InverseTransformPoint(pair.glow.transform.position) - pair.source.localBounds.center;
                    }
                }
                pairs.Add(pair);
            }
            lenses = pairs.ToArray();
        }

        void LateUpdate()
        {
            if (lenses == null) return;
            foreach (var lens in lenses)
            {
                if (!lens.source || !lens.copy) continue;
                lens.copy.enabled = lens.source.enabled;
                if (lens.copiedGlow)
                {
                    lens.copiedGlow.enabled = lens.copy.enabled && lens.glow.enabled;
                    lens.copiedGlow.intensity = lens.glow.intensity;
                }
                if (!lens.copy.enabled) continue;
                if (lens.glow)
                {
                    var emitter = lens.copiedGlow ? lens.copiedGlow : lens.glow;
                    emitter.transform.position = lens.copy.transform.TransformPoint(lens.copy.localBounds.center + lens.glowOffset);
                }
                block ??= new MaterialPropertyBlock();
                lens.source.GetPropertyBlock(block);
                lens.copy.SetPropertyBlock(block);
            }
        }
    }
}
