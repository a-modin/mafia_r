using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class VehicleDamage : MonoBehaviour
    {
        public float dentRadius=1.55f;
        public float maximumDent=0.48f;
        public float detachSpeed=9f;
        public Material brokenLampMaterial;
        class Lamp { public Renderer lens; public Material intact; public bool broken; }
        readonly List<Lamp> lamps=new List<Lamp>();
        class Indicator { public Renderer lens; public Light light; public bool lensEnabled,lightEnabled,broken; }
        readonly List<Indicator> indicators=new List<Indicator>();
        public bool IsLampBroken(Renderer lens) { foreach(var lamp in lamps) if(lamp.lens==lens) return lamp.broken; return false; }
        class Panel { public MeshFilter filter; public Mesh mesh,original; public Vector3[] rest,vertices,restNormals; }
        class Part { public Transform view; public Vector3 position,scale; public Quaternion rotation; public bool detached; }
        readonly List<Panel> panels=new List<Panel>();
        readonly List<Part> parts=new List<Part>();
        class Glass { public Renderer pane; public bool enabled,broken; }
        readonly List<Glass> glass=new List<Glass>();
        GlassDebris debris;
        Material ownedBrokenLampMaterial;
        public int BrokenGlassCount { get { int count=0; foreach(var pane in glass) if(pane.broken) count++; return count; } }
        public bool IsGlassBroken(Renderer pane) { foreach(var g in glass) if(g.pane==pane) return g.broken; return false; }
        Rigidbody body;
        AudioSource crash;
        AudioClip crashClip;
        float nextSound;
        bool prepared;
        void Start() => Prepare();
        void Prepare()
        {
            if(prepared) return;
            prepared=true; body=GetComponent<Rigidbody>();
            foreach(var filter in GetComponentsInChildren<MeshFilter>())
            {
                string name=filter.name;
                if(name=="Trim_Fixed"||name=="Body_Inner"||name.EndsWith("_Fittings")||name=="Headlight"||name=="Tail light"||name=="Reverse light"||name=="Body"||name=="Cabin"||name=="Roof"||name=="Hood"||name=="Trunk"||name=="Lower cladding"||name.StartsWith("Door_")||name.StartsWith("Bumper_")||name.Contains("bumper"))
                {
                    if(!filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                    // Legacy primitive cars need subdivided cubes; imported panels keep their authored topology.
                    var mesh=filter.sharedMesh.name=="Cube"?PanelMesh():Instantiate(filter.sharedMesh);
                    mesh.name=filter.sharedMesh.name+" · damaged instance";
                    panels.Add(new Panel{filter=filter,mesh=mesh,original=filter.sharedMesh,rest=mesh.vertices,vertices=mesh.vertices,restNormals=mesh.normals});
                    filter.sharedMesh=mesh;
                }
                if(name=="Front bumper"||name=="Rear bumper"||name=="Mirror")
                    parts.Add(new Part{view=filter.transform,position=filter.transform.localPosition,rotation=filter.transform.localRotation,scale=filter.transform.localScale});
            }
                foreach(var lens in GetComponentsInChildren<Renderer>())
                    if(lens.name=="Headlight"||lens.name=="Tail light"||lens.name=="Reverse light") lamps.Add(new Lamp{lens=lens,intact=lens.sharedMaterial});
            foreach(var pane in GetComponentsInChildren<Renderer>(true))
                if(pane.name.StartsWith("Glass_")) glass.Add(new Glass{pane=pane,enabled=pane.enabled});
            var controls=GetComponent<VehicleInteractions>();
            if(controls)
                for(int i=0;i<controls.indicatorLenses.Length;i++)
                {
                    var lens=controls.indicatorLenses[i];
                    var light=i<controls.indicatorLights.Length?controls.indicatorLights[i]:null;
                    if(lens) indicators.Add(new Indicator { lens=lens,light=light,lensEnabled=lens.enabled,lightEnabled=light&&light.enabled });
                }
            if(!brokenLampMaterial)
            {
                ownedBrokenLampMaterial=new Material(Shader.Find("Standard"));
                ownedBrokenLampMaterial.color=new Color(.07f,.085f,.09f); ownedBrokenLampMaterial.SetFloat("_Glossiness",.15f);
                brokenLampMaterial=ownedBrokenLampMaterial;
            }
            crash=gameObject.AddComponent<AudioSource>(); crash.playOnAwake=false; crash.spatialBlend=1; crash.minDistance=10; crash.maxDistance=65; crash.volume=0.6f;
            var samples=new float[22050]; uint state=71; float low=0;
            for(int i=0;i<samples.Length;i++)
            {
                state=state*1664525+1013904223;
                float n=((state>>8)/16777215f)*2f-1f; low+=0.16f*(n-low);
                float t=i/44100f;
                samples[i]=(low*1.4f+Mathf.Sin(t*430f)*0.28f)*Mathf.Exp(-t*13f);
            }
            crashClip=AudioClip.Create("Metal impact",samples.Length,1,44100,false); crashClip.SetData(samples,0);
        }
        public float LastCollisionSpeed { get; private set; }
        public float LastCollisionImpulse { get; private set; }
        void OnCollisionEnter(Collision collision)
        {
            if(collision.contactCount==0) return;
            Prepare();
            var contact=collision.GetContact(0);
            float speed=Mathf.Abs(Vector3.Dot(collision.relativeVelocity,contact.normal));
            // A light cone should yield without crushing a much heavier car.
            if(collision.rigidbody&&body) speed*=Mathf.Sqrt(Mathf.Min(1f,collision.rigidbody.mass/body.mass));
            LastCollisionSpeed=speed; LastCollisionImpulse=collision.impulse.magnitude;
            var controller=GetComponent<VehicleController>(); if(controller) controller.ReactToImpact(speed,contact.point,contact.normal);
            ApplyImpact(contact.point,contact.normal,speed);
        }
        public void ApplyImpact(Vector3 point,Vector3 direction,float speed)
        {
            if(speed<2.5f) return;
            Prepare();
            direction=direction.normalized;
            float depth=Mathf.Clamp((speed-2.5f)*0.04f,0,0.34f);
            foreach(var indicator in indicators)
                if(!indicator.broken && indicator.lens && Vector3.Distance(indicator.lens.bounds.ClosestPoint(point),point)<dentRadius)
                {
                    indicator.broken=true; indicator.lens.enabled=false;
                    if(indicator.light) indicator.light.enabled=false;
                }
            foreach(var panel in panels)
            {
                if(!panel.filter||!panel.filter.transform.IsChildOf(transform)) continue;
                var view=panel.filter.transform; bool changed=false;
                for(int i=0;i<panel.vertices.Length;i++)
                {
                    var world=view.TransformPoint(panel.vertices[i]);
                    float weight=Mathf.Clamp01(1f-Vector3.Distance(world,point)/dentRadius);
                    if(weight<=0) continue;
                    var offset=view.InverseTransformVector(direction*depth*Mathf.SmoothStep(0,1,weight));
                    var candidate=panel.vertices[i]+offset;
                    var displacement=view.TransformVector(candidate-panel.rest[i]);
                    if(displacement.magnitude>maximumDent)
                        candidate=panel.rest[i]+view.InverseTransformVector(displacement.normalized*maximumDent);
                    panel.vertices[i]=candidate; changed=true;
                }
                if(changed) { panel.mesh.vertices=panel.vertices; panel.mesh.RecalculateNormals(); panel.mesh.RecalculateBounds(); }
            }
            if(speed>=7f)
                foreach(var pane in glass)
                    if(!pane.broken && pane.pane && pane.pane.enabled && pane.pane.gameObject.activeInHierarchy
                        && Vector3.Distance(pane.pane.bounds.ClosestPoint(point),point)<Mathf.Lerp(.95f,1.65f,Mathf.InverseLerp(7,18,speed)))
                    {
                        pane.broken=true; pane.pane.enabled=false;
                        if(Application.isPlaying) EmitGlass(pane.pane.bounds,point,direction,speed);
                    }
            if(speed>=5f)
                foreach(var lamp in lamps)
                    if(!lamp.broken && lamp.lens && Vector3.Distance(lamp.lens.bounds.ClosestPoint(point),point)<.95f)
                    {
                        lamp.broken=true; lamp.lens.sharedMaterial=brokenLampMaterial?brokenLampMaterial:lamp.intact;
                        lamp.lens.SetPropertyBlock(null);
                    }
            if(speed>=detachSpeed)
                foreach(var part in parts)
                    if(!part.detached && part.view && Vector3.Distance(part.view.position,point)<1.4f)
                    {
                        part.detached=true; part.view.SetParent(null,true);
                        part.view.gameObject.AddComponent<BoxCollider>();
                        var debris=part.view.gameObject.AddComponent<Rigidbody>(); debris.mass=8;
                        debris.linearVelocity=(body?body.linearVelocity:Vector3.zero)+direction*speed*0.12f+Vector3.up;
                        debris.angularVelocity=new Vector3(2,3,1);
                    }
            if(Application.isPlaying&&Time.time>=nextSound)
            {
                crash.pitch=Random.Range(0.8f,1.12f); crash.PlayOneShot(crashClip,Mathf.Clamp01(speed/14f)); nextSound=Time.time+0.12f;
            }
        }
        public void Restore()
        {
            if(!prepared) return;
            foreach(var part in parts)
                if(part.detached && part.view)
                {
                    var debris=part.view.GetComponent<Rigidbody>(); if(debris) { debris.isKinematic=true; Release(debris); }
                    var collider=part.view.GetComponent<BoxCollider>(); if(collider) Release(collider);
                    part.view.SetParent(transform,false); part.view.localPosition=part.position;
                    part.view.localRotation=part.rotation; part.view.localScale=part.scale; part.detached=false;
                }
            foreach(var panel in panels)
                if(panel.filter)
                {
                    panel.vertices=(Vector3[])panel.rest.Clone(); panel.mesh.vertices=panel.vertices;
                    if(panel.restNormals.Length==panel.vertices.Length) panel.mesh.normals=panel.restNormals;
                    else panel.mesh.RecalculateNormals();
                    panel.mesh.RecalculateBounds();
                }
            foreach(var lamp in lamps) if(lamp.lens) { lamp.lens.sharedMaterial=lamp.intact; lamp.lens.SetPropertyBlock(null); lamp.broken=false; }
            foreach(var indicator in indicators)
            {
                if(indicator.lens) indicator.lens.enabled=indicator.lensEnabled;
                if(indicator.light) indicator.light.enabled=indicator.lightEnabled;
                indicator.broken=false;
            }
            foreach(var pane in glass) if(pane.pane) { pane.pane.enabled=pane.enabled; pane.broken=false; }
            if(debris) { Release(debris.gameObject); debris=null; }
            if(crash) crash.Stop();
        }
        void EmitGlass(Bounds bounds,Vector3 point,Vector3 direction,float speed)
        {
            if(!debris)
            {
                var root=new GameObject("Settled glass · "+name);
                debris=root.AddComponent<GlassDebris>();
            }
            debris.Emit(bounds,point,(body?body.linearVelocity:Vector3.zero)+direction*Mathf.Min(speed*.12f,2));
        }
        static Mesh PanelMesh()
        {
            const int n=8;
            var vertices=new List<Vector3>(); var uv=new List<Vector2>(); var triangles=new List<int>();
            Vector3[] normals={Vector3.forward,Vector3.back,Vector3.right,Vector3.left,Vector3.up,Vector3.down};
            foreach(var normal in normals)
            {
                var u=Vector3.Cross(Mathf.Abs(normal.y)>0.5f?Vector3.forward:Vector3.up,normal);
                var v=Vector3.Cross(normal,u); int start=vertices.Count;
                for(int y=0;y<=n;y++) for(int x=0;x<=n;x++)
                { vertices.Add(normal*0.5f+u*(x/(float)n-0.5f)+v*(y/(float)n-0.5f)); uv.Add(new Vector2(x/(float)n,y/(float)n)); }
                for(int y=0;y<n;y++) for(int x=0;x<n;x++)
                {
                    int a=start+y*(n+1)+x,b=a+1,c=a+n+1,d=c+1;
                    triangles.Add(a); triangles.Add(b); triangles.Add(c); triangles.Add(b); triangles.Add(d); triangles.Add(c);
                }
            }
            var mesh=new Mesh{name="Deformable body panel"}; mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        static void Release(Object o) { if(Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        void OnDestroy()
        {
            foreach(var panel in panels) { if(panel.filter) panel.filter.sharedMesh=panel.original; if(panel.mesh) Release(panel.mesh); }
            foreach(var part in parts) if(part.detached&&part.view) Release(part.view.gameObject);
            if(debris) Release(debris.gameObject);
            if(ownedBrokenLampMaterial) Release(ownedBrokenLampMaterial);
            if(crashClip) Release(crashClip);
        }
    }
}
