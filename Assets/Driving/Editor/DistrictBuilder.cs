using System.Collections.Generic;
using UnityEngine;
namespace Driving.Editor
{
    public static class DistrictBuilder
    {
        public static void Create()
        {
            var root=new GameObject("District streets and lawns").transform;
            var stripe=ApartmentBlockBuilder.Mat("Street paint",new Color(0.77f,0.77f,0.67f));
            // The existing driving yard occupies the middle; streets continue around it.
            foreach(float x in new[]{-90f,-45f,90f})
                for(int z=-150;z<=150;z+=10)
                    if(!NearIntersection(z)) ApartmentBlockBuilder.Cube(root,"Street centre dash",new Vector3(x,0.018f,z),new Vector3(0.16f,0.025f,4),stripe);
            foreach(float z in new[]{-90f,45f,90f})
                for(int x=-150;x<=150;x+=10)
                    if(Mathf.Abs(x+90)>11&&Mathf.Abs(x+45)>11&&Mathf.Abs(x-90)>11&&Mathf.Abs(x)>11)
                        ApartmentBlockBuilder.Cube(root,"Street centre dash",new Vector3(x,0.018f,z),new Vector3(4,0.025f,0.16f),stripe);
            ApartmentBlockBuilder.Combine(root,"District surfaces");
        }
        static bool NearIntersection(float z) => Mathf.Abs(z+90)<11||Mathf.Abs(z-45)<11||Mathf.Abs(z-90)<11;
        public static Vector3[] TrafficRoute()
        {
            // An urban loop with a turn into the middle street, rather than a skid circle.
            Vector3[] corners={new Vector3(94,0,-94),new Vector3(94,0,94),new Vector3(-94,0,94),
                new Vector3(-94,0,45),new Vector3(-45,0,45),new Vector3(-45,0,-94)};
            var route=new List<Vector3>(); const float radius=14;
            for(int i=0;i<corners.Length;i++)
            {
                var c=corners[i]; var previous=corners[(i+corners.Length-1)%corners.Length]; var next=corners[(i+1)%corners.Length];
                var entry=c+(previous-c).normalized*radius; var exit=c+(next-c).normalized*radius;
                for(int j=0;j<7;j++) { float t=j/6f; route.Add((1-t)*(1-t)*entry+2*(1-t)*t*c+t*t*exit); }
                var nextEntry=next+(c-next).normalized*radius;
                int steps=Mathf.CeilToInt(Vector3.Distance(exit,nextEntry)/8);
                for(int j=1;j<steps;j++) route.Add(Vector3.Lerp(exit,nextEntry,j/(float)steps));
            }
            return route.ToArray();
        }
    }
}
