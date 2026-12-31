using UnityEngine;
namespace Driving
{
    public sealed class VehiclePaint : MonoBehaviour
    {
        public Material[] palette;
        public int colourIndex;
        [SerializeField] Material lightbarPaint;
        [SerializeField] VehicleLightbar lightbar;
        public VehicleLightbar Lightbar => lightbar && lightbar.gameObject.activeSelf ? lightbar : null;

        [SerializeField] GameObject brushGuard;
        internal bool SupportsBrushGuard => brushGuard;
        internal bool BrushGuardInstalled
        {
            get => brushGuard && brushGuard.activeSelf;
            set
            {
                if (brushGuard && brushGuard.activeSelf != value) brushGuard.SetActive(value);
            }
        }

        internal bool HasRemovableBeacon => lightbar && !lightbarPaint;

        internal void SetBeaconInstalled(bool installed)
        {
            if (!HasRemovableBeacon || lightbar.gameObject.activeSelf == installed) return;
            if (!installed) lightbar.SetFlashing(false);
            lightbar.gameObject.SetActive(installed);
        }

        internal void ApplyLightbarPaint()
        {
            if (lightbarPaint) Apply(System.Array.IndexOf(palette, lightbarPaint));
        }

        public string ColourName => palette is { Length: > 0 } ? ColourNameAt(colourIndex % palette.Length) : "";
        internal string ColourNameAt(int index) =>
            palette[index] ? palette[index].name.Replace("VAZ2106 Paint ", "") : "";
        public void Apply(int index)
        {
            if(palette==null||palette.Length==0) return;
            colourIndex=((index%palette.Length)+palette.Length)%palette.Length;
            // Standalone beacon installation is independent of paint.
            if (lightbar && lightbarPaint)
            {
                bool fitted = palette[colourIndex] == lightbarPaint;
                if (!fitted) lightbar.SetFlashing(false);
                lightbar.gameObject.SetActive(fitted);
            }
            foreach(var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials=renderer.sharedMaterials; bool changed=false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var current = materials[i];
                    if (!current) continue;
                    // Model-specific palettes use the factory colour code and name directly.
                    if (System.Array.IndexOf(palette, current) < 0 && current.name != "Factory White" &&
                        !current.name.StartsWith("VAZ2106 Paint ")) continue;
                    materials[i] = palette[colourIndex];
                    changed = true;
                }
                if(changed) renderer.sharedMaterials=materials;
            }
        }
    }
}
