using UnityEngine;

namespace Driving
{
    // Additional fine flakes in nearby light volumes. Their fall is anchored in world
    // space: moving a headlight reveals snow instead of carrying the flakes with it.
    internal sealed class LightSnowFlurries
    {
        const int HeadlightSamples=960, StreetLampSamples=3840;
        readonly Vector3[] seeds=new Vector3[HeadlightSamples];
        const float FullDetailSnowfallRate=2250f;
        const float StreetRadius=3.4f;
        readonly Vector3[] overlappingLamps;
        readonly Plane[] planes = new Plane[6];
        readonly ParticleSystem weather;
        ParticleSystem.Particle[] weatherFlakes;
        struct StreetSample
        {
            internal Vector3 position, velocity;
            internal float size, lod;
            internal byte alpha;
        }
        StreetSample[] streetSamples;
        int streetCount;
        float period;
        const float OverheadSampleInterval = 1f / 15f;
        float sampleTime, sampleRate;
        Vector3 sampleCentre;
        bool reuseSample;
        readonly ParticleSystem.Particle[] flakes;
        readonly ParticleSystem particles;
        readonly ParticleSystemRenderer renderer;

        internal LightSnowFlurries(ParticleSystem parent,int lightLimit)
        {
            weather=parent;
            overlappingLamps=new Vector3[lightLimit];
            flakes=new ParticleSystem.Particle[StreetLampSamples*lightLimit];
            var obj=new GameObject("Fine snow in light");
            obj.layer=parent.gameObject.layer;
            obj.transform.SetParent(parent.transform,false);
            particles=obj.AddComponent<ParticleSystem>();
            particles.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=particles.main;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=flakes.Length;
            var emission=particles.emission; emission.enabled=false;
            var shape=particles.shape; shape.enabled=false;
            renderer=obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=parent.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            var random=new System.Random(2591);
            for(int i=0;i<seeds.Length;i++)
                seeds[i]=new Vector3((float)random.NextDouble(),(float)random.NextDouble(),(float)random.NextDouble());
            particles.Play(false);
        }

        internal void Draw(Light[] lights,int count,int headlights,Vector3 focus,float rate,MaterialPropertyBlock lighting, Camera view)
        {
            int used=0;
            float time=Time.time;
            // Keep a bounded sample budget even at the maximum snowfall setting.
            float density=Mathf.Clamp01(rate/(FullDetailSnowfallRate));
            bool sampledWeather=false;
            float sampleAge=0;
            if (view) GeometryUtility.CalculateFrustumPlanes(view, planes);
            float height = view ? view.transform.position.y - focus.y : 0;
            // At rooftop height individual subpixel flakes merge. Thin only
            // the extra copies in the pools of light, keeping the main storm.
            float distant = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(9, 23, height));
            for(int i=0;i<count && density>0f;i++)
            {
                var lamp=lights[i];
                var centre=lamp.transform.position;
                float distance=(centre-focus).magnitude;
                if(distance>45f) continue;
                if (view && !GeometryUtility.TestPlanesAABB(planes,
                    new Bounds(centre - Vector3.up * 3, new Vector3(8, 11, 8)))) continue;
                if(i>=headlights)
                {
                    float detail=1f-.70f*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(18f,45f,distance));
                    if(!sampledWeather)
                    {
                        // Only the additional overhead specks can use a short
                        // prediction. The main snowfall still runs every frame.
                        bool overhead = distant >= .99f;
                        var origin = weather.transform.position;
                        sampleAge = time - sampleTime;
                        if (!overhead || !reuseSample || sampleAge < 0 || sampleAge >= OverheadSampleInterval ||
                            rate != sampleRate || (origin - sampleCentre).sqrMagnitude > 1f)
                        {
                            SampleWeather(rate, distant);
                            sampleTime = time;
                            sampleRate = rate;
                            sampleCentre = origin;
                            sampleAge = 0;
                        }
                        reuseSample = overhead;
                        sampledWeather=true;
                    }
                    AddStreetFlakes(centre,detail,lights,headlights,i,focus,sampleAge,ref used);
                    continue;
                }
                var offset=seeds[(lamp.GetInstanceID()&int.MaxValue)%HeadlightSamples];
                int samples=Mathf.RoundToInt(HeadlightSamples*density*(1 - .65f*distant));
                var size=new Vector3(3.8f,2.5f,3.8f);
                centre+=lamp.transform.forward*.85f+Vector3.down*.35f;
                var min=centre-size*.5f;
                for(int j=0;j<samples;j++)
                {
                    var seed=seeds[j];
                    var p=new Vector3(
                        min.x+Mathf.Repeat((seed.x+offset.x)*size.x+time*.18f-min.x,size.x),
                        min.y+Mathf.Repeat((seed.y+offset.y)*size.y-time*(1.1f+.8f*seed.z)-min.y,size.y),
                        min.z+Mathf.Repeat((seed.z+offset.z)*size.z-time*.12f-min.z,size.z));
                    // Clip the detail layer at the street surface, including raised streets.
                    if(p.y<DeformableSnow.BaseHeight(p.x,p.z)+.04f) continue;
                    flakes[used++]=new ParticleSystem.Particle { position=p, startSize=Mathf.Lerp(.028f,.055f,seed.y),
                        startColor=Color.white, startLifetime=2f, remainingLifetime=1f };
                }
            }
            if (!sampledWeather) reuseSample = false;
            particles.SetParticles(flakes,used);
            // These additional flakes fade out at the edge of the beam. The primary
            // snowfall already supplies the dim flakes in the rest of the scene.
            lighting.SetVector("_SnowOpacity",new Vector4(0,.94f,0,0));
            renderer.SetPropertyBlock(lighting);
        }

        // Tile horizontal copies of the live snowfall. Every copy keeps the source
        // flake's height, wind, gravity and noise throughout its entire flight.
        void SampleWeather(float rate, float distant)
        {
            int capacity=Mathf.NextPowerOfTwo(Mathf.Max(256, weather.particleCount));
            if(weatherFlakes==null || weatherFlakes.Length<capacity)
                weatherFlakes=new ParticleSystem.Particle[capacity];
            int count=weather.GetParticles(weatherFlakes);
            // An exact divisor keeps copies continuous when SnowfallVolume wraps.
            float width=Mathf.Max(16f,weather.shape.scale.x);
            period=width/Mathf.Max(1,Mathf.FloorToInt(width/(2f*StreetRadius+.2f)));
            float fraction=Mathf.Min(1f,FullDetailSnowfallRate/rate) * (1 - .82f*distant);
            float ceiling = weather.transform.position.y;
            streetCount=0;
            for(int i=0;i<count;i++)
            {
                ref var source=ref weatherFlakes[i];
                var p=source.position;
                if(p.y < -.3f || p.y > ceiling) continue;
                uint seed=source.randomSeed;
                if((seed & 65535u)/65536f>=fraction) continue;
                if(streetSamples==null || streetCount==streetSamples.Length)
                    System.Array.Resize(ref streetSamples,streetCount==0?4096:streetCount*2);
                // Random but constant translations prevent repeating constellations.
                p.x=Mathf.Repeat(p.x+period*((seed>>16)/65536f),period);
                p.z=Mathf.Repeat(p.z+period*((seed & 65535u)/65536f),period);
                float age=source.startLifetime-source.remainingLifetime;
                streetSamples[streetCount++]=new StreetSample { position=p, velocity=source.totalVelocity,
                    size=Mathf.Lerp(.028f,.055f,((seed>>8)&255u)/255f)*(1 + .38f*distant),
                    lod=((seed>>24)&255u)/256f,
                    alpha=(byte)(255f*Mathf.Clamp01(Mathf.Min(age,source.remainingLifetime)*5f)) };
            }
        }

        void AddStreetFlakes(Vector3 lamp,float detail,Light[] lights,int first,int index,Vector3 focus,float sampleAge,ref int used)
        {
            // Wrap at the sides of a fixed box outside the lit area. Only the
            // shader cone widens below the lamp; the trajectories never fan out.
            float originX=lamp.x-period*.5f, originZ=lamp.z-period*.5f;
            float phaseX=Mathf.Repeat(originX,period), phaseZ=Mathf.Repeat(originZ,period);
            int overlaps=0;
            for(int j=first;j<index;j++)
            {
                var other=lights[j].transform.position;
                float dx=other.x-lamp.x, dz=other.z-lamp.z;
                if(dx*dx+dz*dz<4f*StreetRadius*StreetRadius && (other-focus).sqrMagnitude<=45f*45f)
                    overlappingLamps[overlaps++]=other;
            }
            for(int i=0;i<streetCount && used<flakes.Length;i++)
            {
                var sample=streetSamples[i];
                var p=sample.position + sample.velocity * sampleAge;
                if(sample.lod>=detail || p.y<=lamp.y-8f || p.y>=lamp.y) continue;
                for(int copy=0;copy<3 && used<flakes.Length;copy++)
                {
                    float x=p.x+period*(copy/3f)-phaseX;
                    float z=p.z+period*((2*copy%3)/3f)-phaseZ;
                    x=originX+(x<0f?x+period:x>=period?x-period:x);
                    z=originZ+(z<0f?z+period:z>=period?z-period:z);
                    var position=new Vector3(x,p.y,z);
                    if(!InPool(position,lamp) || p.y<=DeformableSnow.BaseHeight(x,z)+.04f) continue;
                    // Nearby lamps can share a flake; submit it once in the overlap.
                    bool shared=false;
                    for(int j=0;j<overlaps;j++)
                    {
                        if(InPool(position,overlappingLamps[j]))
                        { shared=true; break; }
                    }
                    if(shared) continue;
                    flakes[used++]=new ParticleSystem.Particle { position=position,startSize=sample.size,
                        startColor=new Color32(255,255,255,sample.alpha),startLifetime=2f,remainingLifetime=1f };
                }
            }
        }

        static bool InPool(Vector3 p,Vector3 lamp)
        {
            float down=lamp.y-p.y;
            float dx=p.x-lamp.x, dz=p.z-lamp.z;
            return down>0f && down<8f && dx*dx+dz*dz<StreetRadius*StreetRadius;
        }
    }
}
