using System;
using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class PO2Fence : MonoBehaviour
    {
        public GameObject wire;
        static readonly int WearId = Shader.PropertyToID("_Wear");
        MaterialPropertyBlock block;
        internal float Wear { get; private set; } = .65f;

        internal void SetWear(float value)
        {
            Wear = Mathf.Clamp01(value);
            var panel = GetComponent<MeshRenderer>();
            block ??= new MaterialPropertyBlock();
            panel.GetPropertyBlock(block);
            block.SetFloat(WearId, Wear);
            panel.SetPropertyBlock(block);
        }

        // Separate snow strips keep the vertical facets and the thin wire clear.
        internal void BuildSnow(Func<Vector3,float,int> vertex, Action<int,int,int> triangle)
        {
            Strip(1.25f, 2.25f, -.076f, .076f, 1f, 0);
            Strip(1.14f, .35f, -.015f, .071f, .44f, .015f);
            Strip(1.14f, .098f, -.015f, .071f, .56f, .015f);

            void Strip(float halfWidth, float y, float rear, float front, float amount, float slope)
            {
                const int along = 40, across = 6;
                var previous = new int[across+1];
                for (int i=0; i<=along; i++)
                {
                    float x = Mathf.Lerp(-halfWidth, halfWidth, (float)i/along);
                    int left = 0, diagonal = 0;
                    for (int j=0; j<=across; j++)
                    {
                        float t = (float)j/across;
                        var p = transform.TransformVector(new Vector3(x,y-slope*t,Mathf.Lerp(rear,front,t)));
                        var world = transform.position+p;
                        float drift = Mathf.PerlinNoise(world.x*3.1f+7,world.z*3.1f+13);
                        float round = 1f-.62f*Mathf.Pow(2*t-1,4);
                        int current = vertex(p,amount*round*(.82f+.18f*drift));
                        if (i>0 && j>0)
                        {
                            triangle(diagonal,previous[j],left);
                            triangle(left,previous[j],current);
                        }
                        diagonal = previous[j];
                        previous[j] = left = current;
                    }
                }
            }
        }
    }
}
