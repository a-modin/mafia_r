using System;
using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    internal static class VehicleMeshNormals
    {
        internal static Vector3[] Calculate(Vector3[] vertices, int[] triangles)
        {
            // Area-weighted face normals; weld shading across duplicated UV vertices
            // without changing positions, indices, UVs or the damage simulation.
            var weighted=new Vector3[vertices.Length];
            for(int i=0;i<triangles.Length;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                var face=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                weighted[a]+=face;weighted[b]+=face;weighted[c]+=face;
            }
            var groups=new Dictionary<(int,int,int),List<int>>();
            for(int i=0;i<vertices.Length;i++)
            {
                var p=vertices[i];
                var key=((int)Math.Round(p.x*10000),(int)Math.Round(p.y*10000),(int)Math.Round(p.z*10000));
                if(!groups.TryGetValue(key,out var group))groups.Add(key,group=new List<int>());
                group.Add(i);
            }
            var normals=new Vector3[vertices.Length];
            float crease=(float)Math.Cos(55*Math.PI/180);
            foreach(var group in groups.Values)
            {
                foreach(int index in group)
                {
                    var normal=Unit(weighted[index]);
                    var sum=weighted[index];
                    foreach(int other in group)
                        if(other!=index && Vector3.Dot(normal,Unit(weighted[other]))>=crease)
                            sum+=weighted[other];
                    normals[index]=sum.sqrMagnitude>1e-24f ? Unit(sum) : Vector3.up;
                }
            }
            return normals;
        }
        static Vector3 Unit(Vector3 v) => v.sqrMagnitude>1e-24f ? v/(float)Math.Sqrt(v.sqrMagnitude) : Vector3.zero;
        internal static void Recalculate(Mesh mesh) => mesh.normals=Calculate(mesh.vertices,mesh.triangles);
    }
}
