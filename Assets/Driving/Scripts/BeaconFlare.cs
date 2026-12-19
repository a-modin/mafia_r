using UnityEngine;

namespace Driving
{
    // Test the emitter as well as the individual pixels of the wide lens streak.
    // This keeps the ends from leaking around a building that hides the lightbar.
    [ExecuteAlways, RequireComponent(typeof(MeshRenderer))]
    internal sealed class BeaconFlare : MonoBehaviour
    {
        static readonly int Visibility = Shader.PropertyToID("_FlareVisibility");
        MeshRenderer glare;
        MaterialPropertyBlock block;

        void OnWillRenderObject()
        {
            var camera = Camera.current;
            if (!camera) return;
            var source = transform.position;
            var view = camera.WorldToViewportPoint(source);
            float strength = 0f;
            if (view.z > camera.nearClipPlane && view.x > 0 && view.x < 1 && view.y > 0 && view.y < 1)
            {
                var ray = camera.ViewportPointToRay(view);
                float distance = Vector3.Distance(source, ray.origin);
                if (distance > .25f && !Physics.Raycast(ray, distance - .16f, camera.cullingMask, QueryTriggerInteraction.Ignore))
                {
                    float edge = Mathf.Min(Mathf.Min(view.x, 1f - view.x), Mathf.Min(view.y, 1f - view.y));
                    strength = Mathf.SmoothStep(0f, 1f, edge / .06f);
                }
            }
            if (!glare) glare = GetComponent<MeshRenderer>();
            block ??= new MaterialPropertyBlock();
            glare.GetPropertyBlock(block);
            block.SetFloat(Visibility, strength);
            glare.SetPropertyBlock(block);
        }
    }
}
