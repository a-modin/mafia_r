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
        Camera view;

        internal WindupOutline(Animator rig) => skins = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);

        internal void Show(Camera camera)
        {
            if (view == camera) return;
            Hide();
            if (!camera) return;
            view = camera;
            commands.Clear();
            // Mask the whole figure first so clothing and overlapping limbs have no interior seams.
            Draw(0);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                commands.SetGlobalVector(Offset, new Vector4(Mathf.Cos(angle), Mathf.Sin(angle), 0, 0));
                Draw(1);
            }
            view.AddCommandBuffer(Stage, commands);
        }

        void Draw(int pass)
        {
            foreach (var skin in skins)
            {
                if (!skin || !skin.enabled || !skin.gameObject.activeInHierarchy || !skin.sharedMesh) continue;
                for (int i = 0; i < skin.sharedMesh.subMeshCount; i++)
                    commands.DrawRenderer(skin, ink, i, pass);
            }
        }

        internal void Hide()
        {
            if (view) view.RemoveCommandBuffer(Stage, commands);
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
