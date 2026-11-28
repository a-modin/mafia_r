using System.IO;
using UnityEngine;
namespace Driving.Editor
{
    public static class CityLightingPreview
    {
        public static void Render()
        {
            DrivingSceneBuilder.Build();
            var world=Object.FindFirstObjectByType<WorldAtmosphere>(); world.hour=0; world.ApplyLighting();
            foreach(var effects in world.vehicleEffects) effects.UpdateEffects(1);
            var camera=Object.FindFirstObjectByType<TopDownCamera>().GetComponent<Camera>();
            camera.orthographicSize=22; camera.aspect=1.5f;
            var image=new Texture2D(1500,1000,TextureFormat.RGB24,false); var rt=new RenderTexture(1500,1000,24,RenderTextureFormat.ARGBHalf);
            var previous=RenderTexture.active; camera.targetTexture=rt;
            const string folder="Artifacts/CityLighting"; Directory.CreateDirectory(folder);
            try
            {
                foreach(var view in new[]{new Vector3(0,1,-43),new Vector3(90,1,38)})
                {
                    camera.transform.position=view-camera.transform.forward*45;
                    camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,1500,1000),0,0); image.Apply();
                    File.WriteAllBytes(folder+(view.x==0?"/night-windows.png":"/traffic-signals.png"),image.EncodeToPNG());
                }
            }
            finally { RenderTexture.active=previous; camera.targetTexture=null; Object.DestroyImmediate(rt); Object.DestroyImmediate(image); }
        }
    }
}
