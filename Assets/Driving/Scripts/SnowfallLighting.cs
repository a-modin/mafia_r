using UnityEngine;
namespace Driving
{
    // Scattering uses nearby existing lights, evaluated per particle vertex in the shader.
    [RequireComponent(typeof(ParticleSystemRenderer))]
    public sealed class SnowfallLighting : MonoBehaviour
    {
        const int Limit=16;
        internal bool GroundSpray { get; set; }
        const float HeadlightSnowRange = 2f;
        readonly Vector4[] positions=new Vector4[Limit],colours=new Vector4[Limit],directions=new Vector4[Limit];
        readonly Light[] selected=new Light[Limit];
        readonly float[] scatteringRanges = new float[Limit];
        readonly float[] scores=new float[Limit];
        WorldAtmosphere world;
        ParticleSystemRenderer target;
        MaterialPropertyBlock block;
        LightSnowFlurries fineSnow;
        Camera view;
        void LateUpdate()
        {
            if(!world) world=Object.FindFirstObjectByType<WorldAtmosphere>();
            if(!world) return;
            if(!target) target=GetComponent<ParticleSystemRenderer>();
            if(block==null) block=new MaterialPropertyBlock();
            var focus=world.follow&&world.follow.target?world.follow.target.position:transform.position;
            for(int i=0;i<Limit;i++) { selected[i]=null; scores[i]=float.MaxValue; }
            // Short-range beams in a packed car park must leave room for street lamps.
            int beams=Select(world.headlights,focus,HeadlightSnowRange,0,Limit/2);
            Select(world.streetLights,focus,8f,beams,Limit);
            int count=0;
            for(int i=0;i<Limit;i++) {
                var lamp=selected[i]; if(!lamp) break;
                var p=lamp.transform.position; var d=lamp.transform.forward;
                positions[i]=new Vector4(p.x,p.y,p.z,1/Mathf.Max(.1f,scatteringRanges[i]));
                Color c=lamp.color.linear*Mathf.Min(lamp.intensity,6)*1.3f;
                bool head=i<beams;
                float outerAngle=Mathf.Min(lamp.spotAngle,85f);
                float innerAngle=Mathf.Min(lamp.innerSpotAngle,outerAngle*.85f);
                colours[i]=new Vector4(c.r,c.g,c.b,head ? Mathf.Cos(innerAngle*.5f*Mathf.Deg2Rad) : 0f);
                directions[i]=new Vector4(d.x,d.y,d.z,head ? Mathf.Cos(outerAngle*.5f*Mathf.Deg2Rad) : -2f);
                count++;
            }
            float daylight=Mathf.Clamp01(world.sun?world.sun.intensity:0);
            target.GetPropertyBlock(block);
            block.SetInteger("_SnowLightCount",count);
            block.SetVector("_SnowOpacity",GroundSpray ? new Vector4(.4176f,.72f,0,0) : new Vector4(.25f,.98f,0,0));
            block.SetVectorArray("_SnowLightPosition",positions); block.SetVectorArray("_SnowLightColour",colours); block.SetVectorArray("_SnowLightDirection",directions);
            block.SetColor("_SnowAmbient",Color.Lerp(new Color(.52f,.57f,.64f),new Color(.75f,.79f,.84f),daylight));
            target.SetPropertyBlock(block);
            if(Application.isPlaying && world.snow && world.snow.gameObject==gameObject)
            {
                float rate=world.SnowfallActive ? world.SnowfallRate : 0f;
                if(fineSnow==null && count>0 && rate>0f) fineSnow=new LightSnowFlurries(world.snow,Limit);
                if (!view && world.follow) view = world.follow.GetComponent<Camera>();
                fineSnow?.Draw(selected,count,beams,focus,rate,block,view);
            }
        }
        int Select(Light[] lights,Vector3 focus,float maxRange,int start,int end)
        {
            if(lights==null) return 0;
            int count=0;
            foreach(var lamp in lights) {
                if(!lamp||!lamp.isActiveAndEnabled||lamp.intensity<=0) continue;
                var position=lamp.transform.position;
                float range=Mathf.Min(lamp.range,maxRange);
                // The snow shader scatters light only within this short radius.
                // Cull before sorting, so off-screen lamps cannot displace visible ones.
                if (world.follow)
                {
                    // Street flakes are below the fixture, in an 8 m high pool
                    // of radius 3.4 m. Headlights scatter around their origin.
                    bool beam = maxRange == HeadlightSnowRange;
                    var centre = beam ? position : position - Vector3.up * 4f;
                    if (!world.follow.SphereReachesView(centre, beam ? range : 5.26f)) continue;
                }
                float score=(position-focus).sqrMagnitude;
                for(int i=start;i<end;i++) if(score<scores[i]) {
                    for(int j=end-1;j>i;j--) { scores[j]=scores[j-1]; selected[j]=selected[j-1]; scatteringRanges[j]=scatteringRanges[j-1]; }
                    count=Mathf.Min(count+1,end-start);
                    scores[i]=score; selected[i]=lamp; scatteringRanges[i]=range; break;
                }
            }
            return count;
        }
    }
}
