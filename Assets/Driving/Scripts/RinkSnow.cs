using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    // Narrow, rounded snow strips follow the actual upper faces, leaving the gate clear.
    internal static class RinkSnow
    {
        internal static void Build(Transform rink, Func<Vector3,float,int> vertex, Action<int,int,int> triangle)
        {
            var origin = rink.position;
            var row = new int[5];
            void Strip(Transform part, Vector3 start, Vector3 end, float width, float depth, bool curve = false)
            {
                var across = Vector3.Cross(Vector3.up, end - start).normalized;
                int steps = CeilToInt(Vector3.Distance(start,end) / .064f);
                for (int i = 0; i <= steps; i++)
                {
                    var center = Vector3.Lerp(start,end,(float)i/steps);
                    int left = 0;
                    for (int j = 0; j < 5; j++)
                    {
                        float t = (j - 2) * .5f;
                        var p = center + across * (t * width * .5f);
                        if (curve)
                            p = Vector3.forward * 5f + Quaternion.Euler(0,-11.25f*p.x,0) * new Vector3(0,p.y,p.z-5f);
                        int top = vertex(part.TransformPoint(p) - origin, depth * (1 - .73f*t*t));
                        if (i > 0 && j > 0)
                        {
                            triangle(left,row[j-1],top);
                            triangle(top,row[j],left);
                        }
                        left = row[j];
                        row[j] = top;
                    }
                }
            }

            void Rails(Transform part, float a, float b, bool curve, bool door)
            {
                void Rail(float height, float z, float width, float depth) =>
                    Strip(part,new Vector3(a,height,z),new Vector3(b,height,z),width,depth,curve);
                if (door) Rail(.94f,0,.043f,.68f);
                else Rail(1,-.02f,.106f,1);
                Rail(.865f,-.039f,.046f,.58f);
                Rail(.155f,-.039f,.046f,.46f);
            }

            foreach (Transform part in rink)
            {
                if (part.name == "Gate")
                {
                    Rails(part,-1,-.28f,false,false);
                    Rails(part.Find("Gate Leaf/Gate Boards"),0,1.2f,false,true);
                    Strip(part,new Vector3(-.325f,.965f,-.115f),new Vector3(-.325f,.965f,-.065f),.09f,.48f);
                }
                else if (part.Find("Brace"))
                {
                    bool curve = part.name == "Curved Section";
                    Rails(part,-1,1,curve,false);
                    Strip(part,new Vector3(-.55f,.965f,-.118f),new Vector3(-.55f,.965f,-.067f),.114f,.5f,curve);
                    Strip(part,new Vector3(-.55f,.58f,-.124f),new Vector3(-.55f,.032f,-.646f),.094f,.53f,curve);
                }
                else if (part.Find("Goal Frame"))
                {
                    Strip(part,new Vector3(-.91f,1.267f,0),new Vector3(.91f,1.267f,0),.051f,.69f);
                    Strip(part,new Vector3(-.94f,1.258f,-.4f),new Vector3(.94f,1.258f,-.4f),.035f,.46f);
                    foreach (float x in new[]{-.94f,.94f})
                        Strip(part,new Vector3(x,1.258f,0),new Vector3(x,1.258f,-.4f),.035f,.46f);
                    // Follow occasional cords on the sagging top net, leaving open cells.
                    for (int k = 1; k < 30; k += 3)
                    {
                        Vector3 Cord(int i)
                        {
                            float u=(k+i)/32f, v=i/7f;
                            return new Vector3(.94f*(2*u-1),1.245f-.036f*Sin(PI*u)*Sin(PI*v),-.4f*v);
                        }
                        int end=Min(32-k, k%2==0 ? 6 : 3);
                        for (int i=0;i<end;i+=3)
                            Strip(part,Cord(i),Cord(Min(end,i+3)),.012f,.16f);
                    }
                }
            }
        }
    }
}
