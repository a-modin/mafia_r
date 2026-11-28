using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    // Cosmetic ballistic fragments. Settle on the visible snow, never push cars.
    public sealed class GlassDebris : MonoBehaviour
    {
        class Piece { public Transform view; public Vector3 velocity,spin; public bool settled; }
        readonly List<Piece> pieces=new List<Piece>();
        Mesh mesh;
        Material material;
        public int FragmentCount=>pieces.Count;
        public int SettledCount { get { int n=0; foreach(var p in pieces) if(p.settled) n++; return n; } }
        public void Emit(Bounds pane,Vector3 impact,Vector3 velocity)
        {
            if(!mesh)
            {
                mesh=new Mesh{name="Triangular glass shard"};
                mesh.vertices=new[]{new Vector3(-.5f,0,-.4f),new Vector3(.5f,0,-.25f),new Vector3(-.1f,0,.6f),new Vector3(-.5f,.07f,-.4f),new Vector3(.5f,.07f,-.25f),new Vector3(-.1f,.07f,.6f)};
                mesh.triangles=new[]{0,2,1,3,4,5,0,1,4,0,4,3,1,2,5,1,5,4,2,0,3,2,3,5}; mesh.RecalculateNormals();
                material=new Material(Shader.Find("Standard")){color=new Color(.27f,.46f,.48f),enableInstancing=true};
                material.SetFloat("_Glossiness",.7f);
            }
            for(int i=0;i<12 && pieces.Count<128;i++)
            {
                var go=new GameObject("Glass shard"); go.transform.SetParent(transform,false);
                go.transform.position=pane.ClosestPoint(impact+Random.insideUnitSphere*.45f);
                go.transform.rotation=Random.rotation;
                go.transform.localScale=Vector3.one*Random.Range(.045f,.11f);
                go.AddComponent<MeshFilter>().sharedMesh=mesh; go.AddComponent<MeshRenderer>().sharedMaterial=material;
                pieces.Add(new Piece{view=go.transform,velocity=velocity+Random.insideUnitSphere*2+Vector3.up,spin=Random.insideUnitSphere*400});
            }
            enabled=true;
        }
        void Update()=>Advance(Time.deltaTime);
        public void Advance(float deltaTime)
        {
            bool moving=false; float dt=Mathf.Min(deltaTime,.05f);
            foreach(var p in pieces)
            {
                if(p.settled||!p.view) continue;
                p.velocity+=Physics.gravity*dt;
                var next=p.view.position+p.velocity*dt;
                float ground=float.NegativeInfinity;
                foreach(var hit in Physics.RaycastAll(next+Vector3.up*2,Vector3.down,1000,~0,QueryTriggerInteraction.Ignore))
                {
                    if(hit.normal.y<.6f||hit.collider.GetComponentInParent<VehicleController>()||hit.collider.GetComponentInParent<WalkingPlayer>()) continue;
                    float y=hit.point.y;
                    if(DeformableSnow.Active&&DeformableSnow.Covers(hit.point)) y+=DeformableSnow.Active.SnowHeight;
                    ground=Mathf.Max(ground,y+.006f);
                }
                if(next.y<=ground && p.velocity.y<0)
                {
                    next.y=ground;
                    if(Mathf.Abs(p.velocity.y)>1.5f) { p.velocity=new Vector3(p.velocity.x*.35f,-p.velocity.y*.16f,p.velocity.z*.35f); }
                    else { p.settled=true; p.velocity=Vector3.zero; p.view.rotation=Quaternion.Euler(0,Random.Range(0,360),0); }
                }
                p.view.position=next;
                if(!p.settled) { p.view.Rotate(p.spin*dt,Space.World); moving=true; }
            }
            enabled=moving;
        }
        void OnDestroy()
        {
            if(mesh) { if(Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            if(material) { if(Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
        }
    }
}
