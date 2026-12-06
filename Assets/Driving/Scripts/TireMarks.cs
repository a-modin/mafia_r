using UnityEngine;
using UnityEngine.Rendering;
namespace Driving
{
    [RequireComponent(typeof(VehicleController))]
    public sealed class TireMarks : MonoBehaviour
    {
        public Material material;
        public int capacity=1400;
        public float width=0.23f;
        VehicleController vehicle;
        GameObject marks;
        Mesh mesh;
        Vector3[] vertices;
        Color[] colors;
        Vector2[] uv;
        readonly Vector3[] previous=new Vector3[4];
        readonly Vector3[] previousSide=new Vector3[4];
        readonly bool[] connected=new bool[4];
        readonly float[] distance=new float[4];
        int cursor;
        public static bool ShouldMark(float speed,float slip,float brake)
            => speed>7f && (slip>0.22f||brake>0.65f);
        void Start()
        {
            vehicle=GetComponent<VehicleController>();
            marks=new GameObject(name+" · tire tracks");
            mesh=new Mesh{name="Bounded tire track mesh"}; mesh.MarkDynamic();
            marks.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=marks.AddComponent<MeshRenderer>(); renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
            vertices=new Vector3[capacity*4]; colors=new Color[capacity*4]; uv=new Vector2[capacity*4];
            var triangles=new int[capacity*6];
            for(int i=0;i<capacity;i++)
            {
                int v=i*4,t=i*6; triangles[t]=v; triangles[t+1]=v+2; triangles[t+2]=v+1;
                triangles[t+3]=v+1; triangles[t+4]=v+2; triangles[t+5]=v+3;
            }
            mesh.vertices=vertices; mesh.colors=colors; mesh.uv=uv; mesh.triangles=triangles;
        }
        void LateUpdate()
        {
            if(!vehicle||!mesh) return;
            bool changed=false;
            for(int i=0;i<4;i++)
            {
                var wheel=vehicle.wheels[i];
                if(!wheel || !wheel.enabled || !wheel.GetGroundHit(out WheelHit hit)) { connected[i]=false; continue; }
                float slip=Mathf.Max(Mathf.Abs(hit.sidewaysSlip),Mathf.Abs(hit.forwardSlip));
                if(!ShouldMark(vehicle.SpeedKph,slip,vehicle.BrakeAmount)) { connected[i]=false; continue; }
                if(DeformableSnow.Active && DeformableSnow.Covers(hit.point)) { connected[i]=false; continue; }
                var point=hit.point+hit.normal*0.04f;
                var side=hit.sidewaysDir.normalized*width*0.5f;
                if(connected[i])
                {
                    float step=Vector3.Distance(previous[i],point);
                    if(step<0.1f) continue;
                    if(step<2.5f)
                    {
                        float intensity=Mathf.Max(Mathf.InverseLerp(0.16f,0.75f,slip),vehicle.BrakeAmount*0.55f);
                        int v=cursor*4; cursor=(cursor+1)%capacity;
                        vertices[v]=previous[i]-previousSide[i]; vertices[v+1]=previous[i]+previousSide[i];
                        vertices[v+2]=point-side; vertices[v+3]=point+side;
                        float start=distance[i]; distance[i]+=step/0.28f;
                        uv[v]=new Vector2(0,start); uv[v+1]=new Vector2(1,start);
                        uv[v+2]=new Vector2(0,distance[i]); uv[v+3]=new Vector2(1,distance[i]);
                        for(int j=0;j<4;j++) colors[v+j]=new Color(0.045f,0.04f,0.035f,Mathf.Lerp(0.25f,0.85f,intensity));
                        changed=true;
                    }
                }
                previous[i]=point; previousSide[i]=side; connected[i]=true;
            }
            if(changed) { mesh.vertices=vertices; mesh.colors=colors; mesh.uv=uv; mesh.RecalculateBounds(); }
        }
        public void BreakTrails()
        {
            for(int i=0;i<4;i++) connected[i]=false;
            var snow=GetComponent<SnowWheelTracks>(); if(snow) snow.BreakTrails();
        }
        void OnDestroy()
        {
            if(marks) { if(Application.isPlaying) Destroy(marks); else DestroyImmediate(marks); }
            if(mesh) { if(Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
        }
    }
}
