using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
namespace Driving.Editor
{
    public static class TrafficSignalBuilder
    {
        public static void Create()
        {
            var root=new GameObject("City traffic signals").transform;
            Vector3[] positions={new Vector3(90,0,45),new Vector3(0,0,-90),new Vector3(-45,0,-90)};
            for(int i=0;i<positions.Length;i++) Intersection(root,positions[i],i*9);
        }
        static void Intersection(Transform root,Vector3 position,float offset)
        {
            var junction=new GameObject("Signalised intersection").transform; junction.SetParent(root,false); junction.localPosition=position;
            var signal=junction.gameObject.AddComponent<TrafficSignal>(); var heads=new List<SignalHead>();
            var pole=ApartmentBlockBuilder.Mat("Traffic signal pole",new Color(0.19f,0.21f,0.20f),0.3f);
            var housing=ApartmentBlockBuilder.Mat("Traffic signal housing",new Color(0.025f,0.03f,0.025f),0.15f);
            var paint=ApartmentBlockBuilder.Mat("Stop line paint",new Color(0.72f,0.72f,0.65f));
            var lens=ApartmentBlockBuilder.Mat("Traffic signal lenses",new Color(0.1f,0.1f,0.1f),0.35f);
            lens.EnableKeyword("_EMISSION"); lens.globalIlluminationFlags=UnityEngine.MaterialGlobalIlluminationFlags.None; EditorUtility.SetDirty(lens);
            for(int direction=0;direction<4;direction++)
            {
                var approach=new GameObject("Traffic stop line").transform; approach.SetParent(junction,false); approach.localRotation=Quaternion.Euler(0,direction*90,0);
                var forward=approach.forward; var right=approach.right;
                // The existing inner street route approaches this corner along its centre.
                float lane=position.x==-45&&direction==2?0:4;
                approach.position=position-forward*13+right*lane;
                var line=approach.gameObject.AddComponent<TrafficStopLine>(); line.signal=signal; line.northSouth=direction%2==0;
                ApartmentBlockBuilder.Cube(approach,"Stop line",new Vector3(0,0.025f,0),new Vector3(7,0.025f,0.35f),paint);
                var polePosition=new Vector3(5.6f,1.7f,1.3f);
                var post=ApartmentBlockBuilder.Cube(approach,"Signal pole",polePosition,new Vector3(0.13f,3.4f,0.13f),pole);
                post.AddComponent<BoxCollider>();
                ApartmentBlockBuilder.Cube(approach,"Signal backplate",new Vector3(5.6f,3.12f,1.15f),new Vector3(0.64f,1.85f,0.2f),housing);
                var head=new SignalHead{northSouth=line.northSouth,lenses=new Renderer[3]};
                for(int bulb=0;bulb<3;bulb++)
                {
                    var globe=GameObject.CreatePrimitive(PrimitiveType.Sphere); globe.name=((SignalColour)bulb)+" signal lens";
                    Object.DestroyImmediate(globe.GetComponent<SphereCollider>()); globe.transform.SetParent(approach,false);
                    globe.transform.localPosition=new Vector3(5.6f,3.7f-bulb*0.57f,0.96f); globe.transform.localScale=new Vector3(0.48f,0.48f,0.22f);
                    head.lenses[bulb]=globe.GetComponent<Renderer>(); head.lenses[bulb].sharedMaterial=lens;
                    ApartmentBlockBuilder.Cube(approach,"Signal visor",new Vector3(5.6f,3.98f-bulb*0.57f,1.04f),new Vector3(0.55f,0.045f,0.24f),housing);
                }
                head.glow=new GameObject("Signal glow").AddComponent<Light>(); head.glow.transform.SetParent(approach,false);
                head.glow.type=LightType.Point; head.glow.range=2.8f; head.glow.intensity=0.25f; head.glow.renderMode=LightRenderMode.ForcePixel;
                heads.Add(head);
            }
            signal.heads=heads.ToArray(); signal.SetCycleTime(offset);
        }
    }
}
