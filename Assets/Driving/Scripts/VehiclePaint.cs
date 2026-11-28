using UnityEngine;
namespace Driving
{
    public sealed class VehiclePaint : MonoBehaviour
    {
        public Material[] palette;
        public int colourIndex;
        public string ColourName=>palette!=null&&palette.Length>0&&palette[colourIndex%palette.Length]?palette[colourIndex%palette.Length].name.Replace("VAZ2106 Paint ",""):"";
        public void Apply(int index)
        {
            if(palette==null||palette.Length==0) return;
            colourIndex=((index%palette.Length)+palette.Length)%palette.Length;
            foreach(var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials=renderer.sharedMaterials; bool changed=false;
                for(int i=0;i<materials.Length;i++) if(materials[i]&&(materials[i].name=="Factory White"||materials[i].name.StartsWith("VAZ2106 Paint ")))
                { materials[i]=palette[colourIndex]; changed=true; }
                if(changed) renderer.sharedMaterials=materials;
            }
        }
    }
}
