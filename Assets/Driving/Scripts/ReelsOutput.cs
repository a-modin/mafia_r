#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using Klak.Spout;
using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(10000)]
    internal sealed class ReelsOutput : MonoBehaviour
    {
        RenderTexture frame, previousTarget;
        Camera view;
        bool previousDynamic;
        float previousAspect;

        internal static ReelsOutput Create()
        {
            var root = new GameObject("Mafia R Reels") { hideFlags = HideFlags.DontSave };
            root.SetActive(false);
            var output = root.AddComponent<ReelsOutput>();
            output.frame = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32)
                { name = "Reels 1080x1920", hideFlags = HideFlags.DontSave };
            output.frame.Create();
            var sender = root.AddComponent<SpoutSender>();
            sender.SetResources(Resources.Load<SpoutResources>("SpoutResources"));
            sender.spoutName = root.name;
            sender.captureMethod = CaptureMethod.Texture;
            sender.sourceTexture = output.frame;

            // The game camera renders only once. This camera clears the preview margins.
            var preview = root.AddComponent<Camera>();
            preview.cullingMask = 0;
            preview.clearFlags = CameraClearFlags.SolidColor;
            preview.backgroundColor = Color.black;
            preview.allowHDR = preview.allowMSAA = false;
            preview.depth = 100;
            root.SetActive(true);
            output.Bind(Camera.main);
            return output;
        }

        void LateUpdate() => Bind(Camera.main);

        internal void Bind(Camera next)
        {
            if (next == view) return;
            Restore();
            view = next;
            if (!view) return;
            previousTarget = view.targetTexture;
            previousDynamic = view.allowDynamicResolution;
            previousAspect = view.aspect;
            view.allowDynamicResolution = false;
            view.targetTexture = frame;
            view.aspect = 9f / 16;
        }

        void Restore()
        {
            if (!view) return;
            view.targetTexture = previousTarget;
            view.allowDynamicResolution = previousDynamic;
            view.ResetAspect();
            if (previousTarget) view.aspect = previousAspect;
            view = null;
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Repaint && frame)
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), frame, ScaleMode.ScaleToFit, false);
        }

        internal void StopOutput()
        {
            gameObject.SetActive(false);
            Release();
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        void OnDestroy() => Release();

        void Release()
        {
            Restore();
            if (!frame) return;
            if (Application.isPlaying) Destroy(frame);
            else DestroyImmediate(frame);
            frame = null;
        }
    }
}
#endif
