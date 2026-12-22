using System;
using UnityEngine;

namespace Driving
{
    // Dimensions in metres, relative to the garage pivot. The roof spans the standing seams.
    internal static class MetalGarageSnow
    {
        const float Pitch = .3633f;
        const float RoofZ = -.023f, HalfLength = 2.59f, Lip = .095f;

        // A parabola tangent to both slopes. A thinner layer hugs the metal more closely.
        internal static float RidgeSettle(Vector3 point, float depth)
        {
            float width = 3.8f * depth;
            float inset = width - Mathf.Abs(point.x);
            if (inset <= 0 || point.y < 2.4f) return 0;
            float end = Mathf.Clamp01((Mathf.Abs(point.z - RoofZ) - HalfLength + Lip) / Lip);
            float roll = Mathf.Sqrt(1 - end*end);
            return .5f * Pitch * inset * inset / width * roll;
        }

        internal static void Build(Transform root, bool shell, bool hasLock, Func<Vector3, float, int> vertex, Action<int,int,int> triangle)
        {
            // Sample a different part of the same stable field for neighbouring roofs.
            float u = 121.7f + root.position.x;
            float v = 137.4f + root.position.z;
            var row = new int[65];
            void Patch(Vector3 centre, float rx, float rz, int nx, int nz, float height, float radius, bool roof = false)
            {
                for (int j = 0; j <= nz; j++)
                {
                    int previous = 0;
                    for (int i = 0; i <= nx; i++)
                    {
                        // Cluster samples around the eaves to roll the cap over the lip.
                        float x = rx * Mathf.Sin(Mathf.PI * (i / (float)nx - .5f));
                        float z = rz * Mathf.Sin(Mathf.PI * (j / (float)nz - .5f));
                        float dx = Mathf.Max(0, Mathf.Abs(x) - rx + radius);
                        float dz = Mathf.Max(0, Mathf.Abs(z) - rz + radius);
                        float edge = Mathf.Max(dx,dz);
                        if (dx > 0 && dz > 0)
                        {
                            float scale = edge / Mathf.Sqrt(dx*dx + dz*dz);
                            x -= Mathf.Sign(x)*dx*(1-scale);
                            z -= Mathf.Sign(z)*dz*(1-scale);
                        }
                        float roll = Mathf.Sqrt(Mathf.Max(0, 1 - edge*edge/(radius*radius)));
                        float y = 0;
                        float thickness = height * (.08f + .92f*roll);
                        if (roof)
                        {
                            float drift = Mathf.PerlinNoise(u + x*.85f, v + z*.61f);
                            float mounds = Mathf.PerlinNoise(u + x*1.92f + .38f*z, v + z*1.53f + 32);
                            float ripples = Mathf.PerlinNoise(u + x*3.7f, v + z*3.2f + 14);
                            float depth = Mathf.Clamp(.33f + .78f*drift + .56f*mounds + .19f*ripples, .65f, 1.65f);
                            if (shell)
                            {
                                float along = centre.z + z;
                                y = ShellGarage.RoofHeight(along) - .020f*(1-roll);
                                // The rounded nose sheds snow as its slope steepens.
                                thickness *= 1f - .8f*Mathf.SmoothStep(0, 1, (along-1.42f)/.51f);
                            }
                            else
                            {
                                y = -Pitch*Mathf.Abs(x) - .036f*(1-roll);
                                // Snow caught on either shoulder keeps the crest covered as it settles.
                                depth += .45f * Mathf.Exp(-x*x*3f);
                            }
                            thickness *= depth;
                        }
                        int top = vertex(root.TransformVector(centre + new Vector3(x,y,z)), thickness);
                        int above = row[i];
                        if (i > 0 && j > 0)
                        {
                            triangle(previous,row[i-1],top);
                            triangle(previous,top,above);
                        }
                        previous = above;
                        row[i] = top;
                    }
                }
            }

            if (shell)
            {
                Patch(new Vector3(0,0,-.21f),1.254f,2.15f,48,88,1,.085f,true);
                return;
            }
            Patch(new Vector3(0,2.716f,RoofZ),1.713f,HalfLength,64,80,1,Lip,true);
            Patch(new Vector3(0,2.088f,2.517f),1.59f,.021f,32,6,.22f,.02f);
            // Barrel hinges stay on the jambs. Each pair sits at a different height.
            foreach (float y in new[] { .636f, 1.813f })
                Patch(new Vector3(1.233f,y,2.521f),.044f,.027f,10,8,.24f,.027f);
            foreach (float y in new[] { .681f, 1.849f })
                Patch(new Vector3(-1.145f,y,2.523f),.045f,.027f,10,8,.24f,.027f);
            if (hasLock)
            {
                Patch(new Vector3(-.354f,1.082f,2.567f),.074f,.031f,16,8,.23f,.025f);
                Patch(new Vector3(-.355f,1.209f,2.564f),.014f,.026f,6,8,.12f,.014f);
            }
        }
    }
}
