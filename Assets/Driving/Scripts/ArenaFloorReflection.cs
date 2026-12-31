using UnityEngine;

namespace Driving
{
    // VehicleLod submits the combined body at 500. Render the mirror after that
    // submission so it sees the same parts as the main camera in this frame.
    [DefaultExecutionOrder(600), RequireComponent(typeof(Camera))]
    public sealed class ArenaFloorReflection : MonoBehaviour
    {
        public Renderer floorRenderer;
        internal Transform first, second;
        static readonly int ReflectionFeet = Shader.PropertyToID("_ReflectionFeet");
        Camera view, mirror;
        TopDownCamera follow;
        RenderTexture reflection;
        Material surface;

        void Start()
        {
            view = GetComponent<Camera>();
            follow = GetComponent<TopDownCamera>();
            surface = floorRenderer.material;
            var child = new GameObject("Отражение пола");
            child.transform.SetParent(transform, false);
            mirror = child.AddComponent<Camera>();
            mirror.enabled = false;
            mirror.clearFlags = CameraClearFlags.SolidColor;
            mirror.backgroundColor = Color.clear;
            mirror.allowHDR = false;
            mirror.useOcclusionCulling = false;
        }

        void LateUpdate()
        {
            if (!floorRenderer || !view.enabled || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            int width = Mathf.Clamp(view.pixelWidth, 512, 1920);
            int height = Mathf.Max(1, Mathf.RoundToInt(width / view.aspect));
            if (!reflection || reflection.width != width || reflection.height != height)
            {
                ReleaseTexture();
                reflection = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32)
                {
                    wrapMode = TextureWrapMode.Clamp, name = "Sparring floor reflection",
                    useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear
                };
                mirror.targetTexture = reflection;
                surface.SetTexture("_Reflection", reflection);
            }
            var subject = follow ? follow.target : first;
            var feet = subject ? subject.position : Vector3.zero;
            var other = second ? second.position : feet;
            surface.SetVector(ReflectionFeet, new Vector4(feet.x, feet.z, other.x, other.z));
            var eye = view.transform;
            mirror.orthographic = view.orthographic;
            mirror.cullingMask = view.cullingMask;
            mirror.nearClipPlane = view.nearClipPlane;
            mirror.farClipPlane = view.farClipPlane;
            mirror.transform.SetPositionAndRotation(Vector3.Reflect(eye.position, Vector3.up),
                Quaternion.LookRotation(Vector3.Reflect(eye.forward, Vector3.up), Vector3.Reflect(eye.up, Vector3.up)));
            // Keep the underside of the track markings out of the reflected image.
            var plane = mirror.cameraToWorldMatrix.transpose * new Vector4(0f, 1f, 0f, -.02f);
            mirror.projectionMatrix = view.CalculateObliqueMatrix(plane);
            // The mirrored camera reverses the horizontal axis. The shader flips it back.
            floorRenderer.forceRenderingOff = true;
            try { mirror.Render(); }
            finally { floorRenderer.forceRenderingOff = false; }
        }

        void ReleaseTexture()
        {
            if (!reflection) return;
            mirror.targetTexture = null;
            surface.SetTexture("_Reflection", null);
            Destroy(reflection);
            reflection = null;
        }

        void OnDisable() => ReleaseTexture();

        void OnDestroy()
        {
            if (surface) Destroy(surface);
        }
    }
}
