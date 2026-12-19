using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    internal sealed class WindupOutline : System.IDisposable
    {
        const CameraEvent Stage = CameraEvent.AfterForwardOpaque;
        static readonly int Offset = Shader.PropertyToID("_WindupOffset");
        readonly CommandBuffer commands = new() { name = "Opponent windup" };
        readonly Material ink = new(Resources.Load<Shader>("WindupOutline")) { hideFlags = HideFlags.HideAndDontSave };
        readonly SkinnedMeshRenderer[] skins;
        readonly SkinnedMeshRenderer[] selected;
        int count;
        Camera view;

        internal WindupOutline(Animator rig)
        {
            skins = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            selected = new SkinnedMeshRenderer[skins.Length];
        }

        internal void Show(Camera camera)
        {
            if (view == camera) return;
            Hide();
            if (!camera) return;
            view = camera;
            view.AddCommandBuffer(Stage, commands);
            Camera.onPreCull += Prepare;
        }

        // Draw the same skinned renderer as the camera. A culled LOD can still hold an older pose.
        void Prepare(Camera camera)
        {
            if (camera != view || !view) return;
            commands.Clear();
            count = 0;
            foreach (var skin in skins)
            {
                if (!skin || !skin.enabled || !skin.gameObject.activeInHierarchy || !skin.sharedMesh ||
                    skin.forceRenderingOff || skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                    (view.cullingMask & (1 << skin.gameObject.layer)) == 0) continue;
                var lod = skin.GetComponentInParent<CharacterLod>();
                if (lod && !lod.SelectedForCamera(skin, view)) continue;
                selected[count++] = skin;
            }
            // Mask the whole figure first so clothing and overlapping limbs have no interior seams.
            Draw(0);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                commands.SetGlobalVector(Offset, new Vector4(Mathf.Cos(angle), Mathf.Sin(angle), 0, 0));
                Draw(1);
            }
        }

        void Draw(int pass)
        {
            for (int i = 0; i < count; i++)
            {
                var skin = selected[i];
                for (int sub = 0; sub < skin.sharedMesh.subMeshCount; sub++)
                    commands.DrawRenderer(skin, ink, sub, pass);
            }
        }

        internal void Hide()
        {
            if (ReferenceEquals(view, null)) return;
            Camera.onPreCull -= Prepare;
            if (view) view.RemoveCommandBuffer(Stage, commands);
            commands.Clear();
            view = null;
        }

        public void Dispose()
        {
            Hide();
            commands.Release();
            if (Application.isPlaying) Object.Destroy(ink);
            else Object.DestroyImmediate(ink);
        }
    }
}
