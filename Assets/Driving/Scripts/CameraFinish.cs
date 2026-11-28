using UnityEngine;
namespace Driving
{
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFinish : MonoBehaviour
    {
        public Material finish;
        bool requestedDepth;
        public bool WinterTwilight { get; private set; }

        public void SetWinterTwilight(bool enabled)
        {
            if (WinterTwilight == enabled) return;
            var camera = GetComponent<Camera>();
            if (enabled)
            {
                requestedDepth = (camera.depthTextureMode & DepthTextureMode.Depth) == 0;
                camera.depthTextureMode |= DepthTextureMode.Depth;
            }
            else if (requestedDepth)
            {
                camera.depthTextureMode &= ~DepthTextureMode.Depth;
                requestedDepth = false;
            }
            WinterTwilight = enabled;
        }

        void OnDisable() => SetWinterTwilight(false);

        void OnRenderImage(RenderTexture source,RenderTexture destination)
        {
            if(finish&&finish.shader.isSupported) Graphics.Blit(source,destination,finish,WinterTwilight ? 1 : 0);
            else Graphics.Blit(source,destination);
        }
    }
}
