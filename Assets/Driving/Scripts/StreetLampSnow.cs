using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class StreetLampSnow : MonoBehaviour
    {
        sealed class Cover
        {
            public Mesh mesh;
            public Vector3[] surface;
            public int[] triangles;
        }
        readonly Dictionary<Mesh,Cover> covers=new();
        readonly List<MeshRenderer> renderers=new();
        MaterialPropertyBlock snowFinish;
        public float Amount { get; private set; }=1f;
        public int LampCount => renderers.Count;
        Dictionary<Light, MeshRenderer> installed = new(), spare = new();
        public void Configure(WorldAtmosphere world) => Configure(world, false);
        internal void Configure(WorldAtmosphere world, bool streaming)
        {
            renderers.Clear();
            spare.Clear();
            snowFinish ??=new MaterialPropertyBlock();
            snowFinish.SetFloat("_SnowBrightness",1.5f);
            if(world.streetLights==null) return;
            foreach(var light in world.streetLights)
            {
                if(!light || !light.transform.parent) continue;
                if (streaming && installed.TryGetValue(light, out var existing) && existing)
                {
                    spare[light] = existing;
                    renderers.Add(existing);
                    continue;
                }
                var post=light.transform.parent;
                var model=post.Find("Imported lamp visual");
                if(!model) continue;
                var source=model.GetComponentInChildren<MeshFilter>(true);
                if(!source || !source.sharedMesh || !source.sharedMesh.isReadable) continue;
                if(!covers.TryGetValue(source.sharedMesh,out var cover))
                {
                    cover=CreateCover(source,post);
                    if(cover==null) continue;
                    covers.Add(source.sharedMesh,cover); Rebuild(cover);
                }
                var visual=post.Find("Снег на плафоне");
                if(!visual)
                {
                    visual=new GameObject("Снег на плафоне").transform;
                    visual.SetParent(post,false);
                    visual.gameObject.AddComponent<MeshFilter>();
                    visual.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Resources.Load<Material>("Bench Snow");
                }
                visual.GetComponent<MeshFilter>().sharedMesh=cover.mesh;
                var renderer=visual.GetComponent<MeshRenderer>();
                renderer.SetPropertyBlock(snowFinish);
                var impact=post.GetComponent<StreetLampImpact>();
                if(!impact) impact=post.gameObject.AddComponent<StreetLampImpact>();
                impact.Configure(world,renderer);
                renderer.enabled=Amount>0 && !impact.SnowShed;
                renderers.Add(renderer);
                spare[light] = renderer;
            }
            (installed, spare) = (spare, installed);
            spare.Clear();
        }
        public void SetAmount(float amount)
        {
            if(float.IsNaN(amount) || float.IsInfinity(amount)) return;
            amount=Mathf.Clamp01(amount);
            if(Mathf.Approximately(Amount,amount)) return;
            Amount=amount;
            foreach(var cover in covers.Values) Rebuild(cover);
            foreach(var renderer in renderers)
                if(renderer) renderer.enabled=Amount>0 && !renderer.GetComponentInParent<StreetLampImpact>(true).SnowShed;
        }
        static Cover CreateCover(MeshFilter filter,Transform post)
        {
            var source=filter.sharedMesh;
            var vertices=source.vertices;
            var normals=source.normals;
            var normalMatrix=(post.worldToLocalMatrix*filter.transform.localToWorldMatrix).inverse.transpose;
            var points=new Vector3[vertices.Length];
            var bounds=new Bounds();
            for(int i=0;i<points.Length;i++)
            {
                points[i]=post.InverseTransformPoint(filter.transform.TransformPoint(vertices[i]));
                if(i==0) bounds=new Bounds(points[i],Vector3.zero); else bounds.Encapsulate(points[i]);
            }
            var welded=new Dictionary<Vector3Int,int>();
            var surface=new List<Vector3>(); var triangles=new List<int>();
            int Add(Vector3 point)
            {
                var key=new Vector3Int(Mathf.RoundToInt(point.x*10000),Mathf.RoundToInt(point.y*10000),Mathf.RoundToInt(point.z*10000));
                if(!welded.TryGetValue(key,out int index)) { index=surface.Count; welded.Add(key,index); surface.Add(point); }
                return index;
            }
            // Submesh zero is the metal housing. Glass is excluded from snow coverage.
            var metal=source.GetTriangles(0);
            for(int i=0;i<metal.Length;i+=3)
            {
                var a=points[metal[i]]; var b=points[metal[i+1]]; var c=points[metal[i+2]];
                var centre=(a+b+c)/3;
                if(centre.y<bounds.min.y+bounds.size.y*.955f) continue;
                // Imported FBX transforms may reflect an axis. Use authored normals
                // to select the exterior roof, then orient baked triangles upward.
                var normal=normalMatrix.MultiplyVector(normals[metal[i]]+normals[metal[i+1]]+normals[metal[i+2]]).normalized;
                if(normal.y<.2f) continue;
                if(Vector3.Cross(b-a,c-a).y<0) (b,c)=(c,b);
                triangles.Add(Add(a)); triangles.Add(Add(b)); triangles.Add(Add(c));
            }
            if(triangles.Count==0) { Debug.LogError("No upper lamp housing faces found for snow."); return null; }
            return new Cover { mesh=new Mesh { name="Снежная шапка плафона" },surface=surface.ToArray(),triangles=triangles.ToArray() };
        }
        void Rebuild(Cover cover)
        {
            int count=cover.surface.Length;
            var vertices=new Vector3[count*2];
            float depth=BenchSnow.MaxDepth*Amount;
            var triangles=new List<int>(cover.triangles);
            var edges=new Dictionary<(int,int),int>();
            for(int i=0;i<count;i++)
            {
                var point=cover.surface[i];
                float lump=.85f+.15f*Mathf.PerlinNoise(point.x*5,point.z*5);
                vertices[i]=point+Vector3.up*(.001f+depth*lump);
                vertices[i+count]=point;
            }
            for(int i=0;i<cover.triangles.Length;i+=3)
                for(int j=0;j<3;j++)
                {
                    int a=cover.triangles[i+j], b=cover.triangles[i+(j+1)%3];
                    var edge=a<b?(a,b):(b,a);
                    edges.TryGetValue(edge,out int uses); edges[edge]=uses+1;
                }
            // Close the rim down to the actual housing; no floating layer or detached oval.
            for(int i=0;i<cover.triangles.Length;i+=3)
                for(int j=0;j<3;j++)
                {
                    int a=cover.triangles[i+j],b=cover.triangles[i+(j+1)%3];
                    if(edges[a<b?(a,b):(b,a)]!=1) continue;
                    triangles.Add(a); triangles.Add(a+count); triangles.Add(b);
                    triangles.Add(b); triangles.Add(a+count); triangles.Add(b+count);
                }
            cover.mesh.Clear(); cover.mesh.vertices=vertices; cover.mesh.SetTriangles(triangles,0);
            cover.mesh.RecalculateNormals(); cover.mesh.RecalculateBounds();
        }
        void OnDestroy() { foreach(var cover in covers.Values) if(cover.mesh) Destroy(cover.mesh); }
    }
}
