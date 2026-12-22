using UnityEngine;

namespace Driving
{
    // Keep the original prefab lightweight until a kiosk is customized.
    [DisallowMultipleComponent]
    internal sealed class KioskAppearance : MonoBehaviour
    {
        [SerializeField] KioskPreview preview;

        internal static void ApplyTo(GameObject root, KioskPreview.Settings settings)
        {
            if (!root.TryGetComponent<KioskAppearance>(out var appearance))
            {
                if (!settings.press && settings.Colour == 0 && settings.wear == 0 &&
                    settings.Width == KioskPreview.BaseWidth) return;
                appearance = root.AddComponent<KioskAppearance>();
                appearance.preview = new KioskPreview(root);
            }
            appearance.preview.Apply(settings);
        }

        void OnDestroy() => preview?.Release();
    }
}
