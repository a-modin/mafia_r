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
        SnowWheelTracks snowTracks;
        GameObject marks;
        Mesh mesh;
        Vector3[] vertices;
        Color[] colors;
        Vector2[] uv;
        readonly Vector3[] previous=new Vector3[VehicleController.MaxTrackWheels];
        readonly Vector3[] previousSide=new Vector3[VehicleController.MaxTrackWheels];
        readonly bool[] connected=new bool[VehicleController.MaxTrackWheels];
        readonly float[] distance=new float[VehicleController.MaxTrackWheels];
        int cursor;
        static readonly System.Collections.Generic.List<TireMarks> activeTracks = new();
        public static bool ShouldMark(float speed,float slip,float brake)
            => speed>7f && (slip>0.22f||brake>0.65f);
        void Start()
        {
            vehicle = GetComponent<VehicleController>();
            snowTracks = GetComponent<SnowWheelTracks>();
        }

        void CreateMesh()
        {
            activeTracks.Add(this);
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
            if(!vehicle) return;
            if (snowTracks && !snowTracks.DrawDetail(Camera.main))
            {
                System.Array.Clear(connected, 0, connected.Length);
                return;
            }
            bool changed=false;
            var wheels = vehicle.TrackWheels;
            for(int i=0;i<Mathf.Min(wheels.Length, connected.Length);i++)
            {
                var wheel=wheels[i];
                if(!wheel || !wheel.enabled || vehicle.OnRim(i) || !wheel.GetGroundHit(out WheelHit hit)) { connected[i]=false; continue; }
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
                        AddSegment(previous[i], point, previousSide[i], side, distance[i], intensity);
                        float offset = vehicle.TwinOffset(i);
                        if (offset != 0f)
                            AddSegment(previous[i] + previousSide[i].normalized * offset,
                                point + side.normalized * offset, previousSide[i], side, distance[i], intensity);
                        distance[i] += step / .28f;
                        changed=true;
                    }
                }
                previous[i]=point; previousSide[i]=side; connected[i]=true;
            }
            if(changed) { mesh.vertices=vertices; mesh.colors=colors; mesh.uv=uv; mesh.RecalculateBounds(); }
        }
        internal void AddSegment(Vector3 from, Vector3 to, Vector3 fromSide, Vector3 side, float start, float intensity)
        {
            if (!mesh) CreateMesh();
            int v = cursor * 4;
            cursor = (cursor + 1) % capacity;
            vertices[v] = from - fromSide;
            vertices[v+1] = from + fromSide;
            vertices[v+2] = to - side;
            vertices[v+3] = to + side;
            float end = start + Vector3.Distance(from, to) / .28f;
            uv[v] = new Vector2(0, start);
            uv[v+1] = new Vector2(1, start);
            uv[v+2] = new Vector2(0, end);
            uv[v+3] = new Vector2(1, end);
            for (int j = 0; j < 4; j++)
                colors[v+j] = new Color(.045f, .04f, .035f, Mathf.Lerp(.25f, .85f, intensity));
        }

        // A parked or recalled vehicle can still own marks elsewhere on the road.
        internal static void TrimTracks(UnityEngine.SceneManagement.Scene scene, Vector3 focus, Plane[] planes)
        {
            for (int i = activeTracks.Count - 1; i >= 0; i--)
            {
                var track = activeTracks[i];
                if (!track || track.gameObject.scene != scene) continue;
                bool kept = false, changed = false;
                for (int v = 0; v < track.vertices.Length; v += 4)
                {
                    if (track.colors[v].a == 0) continue;
                    var centre = (track.vertices[v] + track.vertices[v+3]) * .5f;
                    if (NearbyActors.Keep(new Bounds(centre, Vector3.one * 5f), focus, planes))
                    {
                        kept = true;
                        continue;
                    }
                    System.Array.Clear(track.vertices, v, 4);
                    System.Array.Clear(track.colors, v, 4);
                    changed = true;
                }
                if (!kept) track.ReleaseMesh();
                else if (changed)
                {
                    track.mesh.vertices = track.vertices;
                    track.mesh.colors = track.colors;
                    track.mesh.RecalculateBounds();
                }
            }
        }

        public void BreakTrails()
        {
            System.Array.Clear(connected, 0, connected.Length);
            var snow=GetComponent<SnowWheelTracks>(); if(snow) snow.BreakTrails();
        }
        void OnDestroy() => ReleaseMesh();

        void ReleaseMesh()
        {
            activeTracks.Remove(this);
            vertices = null;
            colors = null;
            uv = null;
            cursor = 0;
            if(marks) { if(Application.isPlaying) Destroy(marks); else DestroyImmediate(marks); }
            if(mesh) { if(Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            marks = null;
            mesh = null;
        }
    }
}
