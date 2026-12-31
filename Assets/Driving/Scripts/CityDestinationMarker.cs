using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // Zero is the default for cities saved before marker sizes were introduced.
    internal enum MarkerSize { Medium = 0, Small = 1, Large = 2 }

    // Submitted only to the city camera. No scene object, collider or shadow caster.
    internal static class CityDestinationMarker
    {
        internal const float Height = 5f;
        internal static readonly MarkerSize[] Sizes = { MarkerSize.Small, MarkerSize.Medium, MarkerSize.Large };
        internal static string Label(MarkerSize size) => size switch
        {
            MarkerSize.Small => "Small · 1 м",
            MarkerSize.Large => "Large · 5 м",
            _ => "Medium · 3 м"
        };

        internal static float Diameter(MarkerSize size) => size switch
        {
            MarkerSize.Small => 1,
            MarkerSize.Large => 5,
            _ => 3
        };

        internal static Mesh CreateMesh()
        {
            const int count = 64;
            // Each sector has two wall vertices and one vertex on the outer glow disc.
            var points = new Vector3[count*3+1];
            var uv = new Vector2[points.Length];
            var triangles = new int[count*9];
            for (int i = 0; i < count; i++)
            {
                float angle = i * (2*Mathf.PI/count);
                var edge = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                int a = 3*i, b = 3*((i+1)%count);
                points[a] = edge - Vector3.up*.05f;
                points[a+1] = edge + Vector3.up;
                points[a+2] = edge*1.35f;
                uv[a] = uv[a+1] = Vector2.right;
                int t = i*9;
                triangles[t] = a;
                triangles[t+1] = a+1;
                triangles[t+2] = b;
                triangles[t+3] = b;
                triangles[t+4] = a+1;
                triangles[t+5] = b+1;
                triangles[t+6] = points.Length-1;
                triangles[t+7] = b+2;
                triangles[t+8] = a+2;
            }
            return new Mesh { name = "City destination", vertices = points, uv = uv, triangles = triangles };
        }

        internal static void Draw(Camera camera, Mesh mesh, Material material, Vector3 position, MarkerSize size)
        {
            var parameters = new RenderParams(material)
            {
                camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            float radius = Diameter(size)*.5f;
            Graphics.RenderMesh(parameters,mesh,0,Matrix4x4.TRS(position,Quaternion.identity,new Vector3(radius,Height,radius)));
        }
    }
}
