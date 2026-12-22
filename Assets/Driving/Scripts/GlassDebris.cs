using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    // Cosmetic ballistic fragments. Settle on the visible snow, never push cars.
    public sealed class GlassDebris : MonoBehaviour
    {
        class Piece { public Transform view; public Vector3 velocity,spin; public bool settled; }
        readonly List<Piece> pieces=new List<Piece>();
        readonly RaycastHit[] groundHits = new RaycastHit[24];
        Mesh mesh;
        Material material, scrapMaterial;
        internal static int BlastScrapCount => 3 * Mathf.RoundToInt(180 * FireGraphicsQuality.ExplosionDebrisScale);
        internal static int BlastGlassCount => Mathf.RoundToInt(60 * FireGraphicsQuality.ExplosionDebrisScale);

        internal void EmitWood(Material wood, Vector3 motion)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var right = Vector3.Cross(Vector3.up, motion.normalized);
            var props = new MaterialPropertyBlock();
            props.SetFloat("_Fragment", 1f);
            for (int i = 0; i < 5; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var chip = new GameObject("Щепка").transform;
                chip.SetParent(transform, false);
                chip.localPosition = right * side * Random.Range(.04f, .18f);
                chip.localScale = new Vector3(Random.Range(.07f, .24f), .012f, Random.Range(.015f, .04f));
                chip.rotation = Random.rotation;
                chip.gameObject.AddComponent<MeshFilter>().sharedMesh = cube;
                var renderer = chip.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = wood;
                renderer.SetPropertyBlock(props);
                pieces.Add(new Piece {
                    view = chip, spin = Random.insideUnitSphere * 640f,
                    velocity = Vector3.ClampMagnitude(motion, 24f) * Random.Range(.15f, .42f)
                        + right * side * Random.Range(1f, 4f) + Vector3.up * Random.Range(.3f, 1.8f)
                });
            }
        }

        internal void ScatterScrap(Transform car, Vector3 inheritedVelocity)
        {
            var chipMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            scrapMaterial = new Material(Shader.Find("Standard")) { color = new Color(.21f,.19f,.17f), enableInstancing = true };
            scrapMaterial.SetFloat("_Metallic", .35f);
            scrapMaterial.SetFloat("_Glossiness", .22f);
            for (int i = 0; i < BlastScrapCount; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var chip = new GameObject("Обломок обшивки");
                chip.transform.SetParent(transform, false);
                chip.transform.position = car.TransformPoint(radial.x * .75f, Random.Range(.6f,1.15f), radial.z * 1.7f);
                chip.transform.rotation = Random.rotation;
                float length = Mathf.Lerp(.04f,.21f,Random.value * Random.value);
                chip.transform.localScale = new Vector3(length * Random.Range(.25f,.85f), Random.Range(.008f,.023f), length);
                chip.AddComponent<MeshFilter>().sharedMesh = chipMesh;
                chip.AddComponent<MeshRenderer>().sharedMaterial = scrapMaterial;
                pieces.Add(new Piece { view = chip.transform, spin = Random.insideUnitSphere * 520f,
                    velocity = inheritedVelocity + car.TransformDirection(radial) * Random.Range(2f,7f) + Vector3.up * Random.Range(1.3f,4.8f) });
            }
            enabled = true;
        }
        public int FragmentCount=>pieces.Count;
        public int SettledCount { get { int n=0; foreach(var p in pieces) if(p.settled) n++; return n; } }
        public void Emit(Bounds pane,Vector3 impact,Vector3 velocity,bool explosion = false)
        {
            if(!mesh)
            {
                mesh=new Mesh{name="Triangular glass shard"};
                mesh.vertices=new[]{new Vector3(-.5f,0,-.4f),new Vector3(.5f,0,-.25f),new Vector3(-.1f,0,.6f),new Vector3(-.5f,.07f,-.4f),new Vector3(.5f,.07f,-.25f),new Vector3(-.1f,.07f,.6f)};
                mesh.triangles=new[]{0,2,1,3,4,5,0,1,4,0,4,3,1,2,5,1,5,4,2,0,3,2,3,5}; mesh.RecalculateNormals();
                material=new Material(Shader.Find("Standard")){color=new Color(.27f,.46f,.48f),enableInstancing=true};
                material.SetFloat("_Glossiness",.7f);
            }
            int count = explosion ? BlastGlassCount : 12;
            int limit = explosion ? Mathf.Max(128, Mathf.RoundToInt(640 * FireGraphicsQuality.ExplosionDebrisScale)) : 128;
            for(int i=0;i<count && pieces.Count<limit;i++)
            {
                var go=new GameObject("Glass shard"); go.transform.SetParent(transform,false);
                go.transform.position=pane.ClosestPoint(impact+Random.insideUnitSphere*.45f);
                go.transform.rotation=Random.rotation;
                if (explosion)
                {
                    float size = Mathf.Lerp(.012f,.19f,Mathf.Pow(Random.value,2.6f));
                    go.transform.localScale = new Vector3(size*Random.Range(.35f,1f),.025f,size);
                }
                else go.transform.localScale = Vector3.one*Random.Range(.045f,.11f);
                go.AddComponent<MeshFilter>().sharedMesh=mesh; go.AddComponent<MeshRenderer>().sharedMaterial=material;
                pieces.Add(new Piece{view=go.transform,velocity=velocity+Random.insideUnitSphere*2+Vector3.up,spin=Random.insideUnitSphere*400});
            }
            enabled=true;
        }
        internal void PushFromBlast(Vector3 centre)
        {
            foreach (var piece in pieces)
            {
                if (!piece.view) continue;
                Vector3 kick = VehicleDamage.BlastKick(centre, piece.view.position, 4f);
                if (kick == Vector3.zero) continue;
                piece.velocity += kick;
                piece.settled = false;
                enabled = true;
            }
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
                int hits = Physics.RaycastNonAlloc(new Vector3(next.x,Mathf.Max(next.y,p.view.position.y)+.12f,next.z),Vector3.down,groundHits,5f,~0,QueryTriggerInteraction.Ignore);
                for (int i=0;i<hits;i++)
                {
                    var hit = groundHits[i];
                    if(hit.rigidbody || hit.normal.y<.6f||hit.collider.GetComponentInParent<VehicleController>()||hit.collider.GetComponentInParent<WalkingPlayer>()) continue;
                    float y=hit.point.y;
                    if(DeformableSnow.Active && DeformableSnow.Covers(hit.point))
                        y=Mathf.Max(y,DeformableSnow.Active.SnowSurfaceY(new Vector2(next.x,next.z)));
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
            if(scrapMaterial) { if(Application.isPlaying) Destroy(scrapMaterial); else DestroyImmediate(scrapMaterial); }
            if(material) { if(Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
        }
    }
}
