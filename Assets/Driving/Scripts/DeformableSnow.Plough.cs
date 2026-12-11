using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        public const float PloughThreshold = .12f;
        const int CutCells = 16;
        const float CutStep = TileSize / CutCells;
        readonly Dictionary<Vector2Int,float> offsets = new();
        readonly Dictionary<Tile,Mesh> cutMeshes = new();
        readonly HashSet<Tile> dirtyCuts = new();
        readonly Dictionary<Vector2Int, BankSupport> bankSupports = new();
        static readonly int[] cutIndices = BuildCutIndices();

        // A shallow packed shoulder supports a tyre. A deeper bank collapses under it.
        static float PackedSupport(float layer) => Mathf.Lerp(layer, .025f,
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.09f,.15f,layer+Residual)));

        sealed class BankSupport
        {
            readonly MeshCollider collider;
            readonly Mesh mesh;
            readonly Vector3[] vertices;
            readonly float[] layers;
            public BankSupport(MeshCollider collider, Mesh mesh)
            {
                this.collider=collider;
                this.mesh=mesh;
                vertices=mesh.vertices;
                layers=System.Array.ConvertAll(vertices,v=>v.y);
            }
            public void Release()
            {
                if (collider)
                {
                    collider.enabled = false;
                    DeformableSnow.Release(collider.gameObject);
                }
                DeformableSnow.Release(mesh);
            }
            public void Update(float depth)
            {
                for(int i=0;i<vertices.Length;i++) vertices[i].y=PackedSupport(depth*layers[i]);
                mesh.vertices=vertices;
                mesh.RecalculateBounds();
                collider.sharedMesh=mesh;
            }
        }
        void UpdateBankSupport()
        {
            foreach(var bank in bankSupports.Values) bank.Update(MaximumDepth);
        }
        public float UndisturbedDepthAt(float x,float z) =>
            network==null ? snowHeight : Residual+MaximumDepth*network.LayerAt(x,z);
        internal float TireGripAt(Vector3 point)
        {
            // Packed snow still covers a cleared street. Loose, deeper snow shears more easily.
            if (OnSnowRoad(point)) return .80f;
            float depth = Mathf.Max(0f, UndisturbedDepthAt(point.x, point.z) - SampleDepth(point));
            return Mathf.Lerp(.80f, .48f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Residual, .15f, depth)));
        }

        float OriginalLayer(Vector2Int key) => UndisturbedDepthAt(key.x*CutStep,key.y*CutStep);
        void SetOffset(Vector2Int key,float value)
        {
            offsets[key]=value;
            int tx=Mathf.FloorToInt(key.x/(float)CutCells),tz=Mathf.FloorToInt(key.y/(float)CutCells);
            int left=key.x%CutCells==0 ? tx-1 : tx, bottom=key.y%CutCells==0 ? tz-1 : tz;
            for(int z=bottom;z<=tz;z++) for(int x=left;x<=tx;x++)
                if(tiles.TryGetValue(new Vector2Int(x,z),out var tile)) dirtyCuts.Add(tile);
        }
        float SurfaceAtVertex(int x,int z)
        {
            var key=new Vector2Int(x,z);
            offsets.TryGetValue(key,out float offset);
            return VisualBaseHeight(x*CutStep,z*CutStep)+OriginalLayer(key)+offset;
        }
        Vector4 SurfaceCorners(int x,int z) => new Vector4(
            SurfaceAtVertex(x,z),SurfaceAtVertex(x+1,z),SurfaceAtVertex(x,z+1),SurfaceAtVertex(x+1,z+1));
        static float InterpolateSurface(Vector4 corners,float u,float v) =>
            Mathf.Lerp(Mathf.Lerp(corners.x,corners.y,u),Mathf.Lerp(corners.z,corners.w,u),v);
        float VehicleSurfaceY(Vector2 point)
        {
            var grid=point/CutStep;
            int x=Mathf.FloorToInt(grid.x),z=Mathf.FloorToInt(grid.y);
            return InterpolateSurface(SurfaceCorners(x,z),grid.x-x,grid.y-z);
        }
        internal float SnowSurfaceY(Vector2 point)
        {
            float surface=VehicleSurfaceY(point);
            float sink=GrooveSink(surface,point.x,point.y);
            if (counterTiles.Count != 0 && tiles.TryGetValue(Vector2Int.FloorToInt(point / TileSize), out var tile) &&
                counterTiles.TryGetValue(tile, out var patches))
            {
                float packed = CounterSink(CounterWeight(patches,point.x,point.y),surface-VisualBaseHeight(point.x,point.y));
                if (packed > 0) sink = Mathf.Max(sink,packed);
            }
            return surface - sink;
        }
        internal float PloughDepthAt(Vector2 point, float wheelBottom, out Vector3 contact)
        {
            contact = new Vector3(point.x, wheelBottom, point.y);
            if (network == null) return 0;
            contact.y = SnowSurfaceY(point);
            return Mathf.Max(0, contact.y-wheelBottom-PloughThreshold-1e-6f);
        }
        internal Vector3 LimitWalkingStep(Vector3 feet,Vector3 step,float radius,float waist)
        {
            if(step.sqrMagnitude<1e-10f) return Vector3.zero;
            Vector2 start=new Vector2(feet.x,feet.z),travel=new Vector2(step.x,step.z);
            var direction=travel.normalized;
            var side=new Vector2(-direction.y,direction.x);
            // Sweep the front of the capsule, also for a long frame or running step.
            int samples=Mathf.Max(1,Mathf.CeilToInt(travel.magnitude/(CutStep*.4f)));
            for(int i=1;i<=samples;i++)
            {
                var centre=start+travel*((float)i/samples);
                for(int j=-1;j<=1;j++)
                {
                    var nose=centre+radius*((j==0?1f:.6f)*direction+j*.8f*side);
                    if(!WithinMap(nose.x,nose.y) || SnowSurfaceY(nose)<=feet.y+waist) continue;
                    return step*((i-1f)/samples);
                }
            }
            return step;
        }
        internal void PressWalkingPath(Vector3 from,Vector3 to,float radius,float waist)
        {
            Vector2 a=new Vector2(from.x,from.z),b=new Vector2(to.x,to.z);
            var delta=b-a;float length2=delta.sqrMagnitude;
            if(length2<1e-9f) return;
            Vector2 side=new Vector2(delta.y,-delta.x).normalized*Mathf.Min(radius*.32f,.093f);
            var shift=new Vector3(side.x,0,side.y);
            PressLegPath(from-shift,to-shift,waist);
            PressLegPath(from+shift,to+shift,waist);
        }
        public float SnowInFront(Vector2 bumper,Vector2 direction,float halfWidth,Vector2 wheelBottoms,float track,
            out Vector3 contact,out float peakDepth)
        {
            contact=default;
            peakDepth=0;
            if(network==null) return 0;
            var side=new Vector2(direction.y,-direction.x);
            float excess=0;
            // Sample just ahead of the cut, including the heap from previous passes.
            for(int i=0;i<5;i++)
            {
                float lateral=(i-2)*.4f*halfWidth;
                float bottom=Mathf.Lerp(wheelBottoms.x,wheelBottoms.y,.5f+lateral/track);
                float depth=PloughDepthAt(bumper+side*lateral,bottom,out var sample);
                excess+=depth;
                if(depth>peakDepth || (depth==peakDepth && i==2))
                {
                    peakDepth=depth;
                    contact=sample;
                }
            }
            return excess/5;
        }
        public void PushSnow(Vector2 bumper,Vector2 direction,float halfWidth, Vector2 wheelBottoms, float wheelTrack,float airborneFraction=0f)
        {
            if(network==null) return;
            var side=new Vector2(direction.y,-direction.x);
            float radius=halfWidth+.6f;
            float moved=0;
            for(int z=Mathf.CeilToInt((bumper.y-radius)/CutStep);z<=Mathf.FloorToInt((bumper.y+radius)/CutStep);z++)
            for(int x=Mathf.CeilToInt((bumper.x-radius)/CutStep);x<=Mathf.FloorToInt((bumper.x+radius)/CutStep);x++)
            {
                var key=new Vector2Int(x,z);
                var delta=new Vector2(x*CutStep,z*CutStep)-bumper;
                float along=Vector2.Dot(delta,direction),across=Mathf.Abs(Vector2.Dot(delta,side));
                // Keep the transition under the body, so a coarse grid cell cannot
                // uncover a strip of ground between the bumper and the bank.
                if(along>-CutStep || along<-(CutStep+.55f) || across>=halfWidth) continue;
                float original=OriginalLayer(key);
                offsets.TryGetValue(key,out float offset);
                float layer=original+offset;
                float lateral=Vector2.Dot(delta,side);
                float wheelY=Mathf.Lerp(wheelBottoms.x,wheelBottoms.y,.5f+lateral/wheelTrack);
                float surfaceY=VisualBaseHeight(x*CutStep,z*CutStep)+layer;
                if(surfaceY<=wheelY+PloughThreshold+1e-6f) continue;
                float target=Mathf.Lerp(.035f,original,Mathf.SmoothStep(0,1,Mathf.InverseLerp(halfWidth-.24f,halfWidth,across)));
                if(layer<=target+.001f) continue;
                SetOffset(key,target-original);
                float displaced=layer-target;
                moved+=displaced*(1f-airborneFraction);
            }
            if(moved<=0) return;
            // Distribute the displaced volume across the nose; spill the excess to either side.
            int count=Mathf.Max(3,Mathf.CeilToInt(2*halfWidth/CutStep));
            for(int i=0;i<count;i++)
            {
                float t=(i+.5f)/count*2-1;
                var point=bumper+side*(halfWidth*t);
                var key=Vector2Int.RoundToInt(point/CutStep);
                offsets.TryGetValue(key,out float old);
                float amount=moved/count;
                float heap=Mathf.Min(amount,Mathf.Max(0,.38f-Mathf.Max(0,old)));
                if(heap>0) SetOffset(key,old+heap);
                if(amount<=heap) continue;
                point=bumper+side*(Mathf.Sign(t==0?1:t)*(halfWidth+.05f))+direction*(.4f-Mathf.Abs(t)*.8f);
                key=Vector2Int.RoundToInt(point/CutStep);
                offsets.TryGetValue(key,out old);
                SetOffset(key,Mathf.Min(.55f,old+amount-heap));
            }
        }
        [SerializeField] Material snowClodMaterial;
        ParticleSystem impactSnow,impactClods,tyreDirt,tyreSnow,wheelPowder;
        struct Landing
        {
            public Vector3 point,rotation;
            public float size;
            public double due;
        }
        sealed class Deposits
        {
            public readonly List<Landing> pending=new();
            public ParticleSystem settled;
            public void Clear()
            {
                pending.Clear();
                if(settled) settled.Clear();
            }
        }
        readonly Deposits impactDeposits=new(),tyreDirtDeposits=new(),tyreSnowDeposits=new();
        static readonly Color32 RoadDirt=new(69,49,36,255);
        double landingTime;
        int landingCredit,wheelCredit;
        internal bool SettlingEnabled { get; private set; } = true;
        internal int SettlingDensity { get; set; } = 50;
        internal bool WheelSprayEnabled { get; private set; } = true;
        internal int WheelSettlingDensity { get; set; } = 50;

        internal void SetSettlingEnabled(bool enabled)
        {
            if(enabled==SettlingEnabled) return;
            SettlingEnabled=enabled;
            if(enabled) return;
            landingCredit=0;
            impactDeposits.Clear();
        }

        internal void SetWheelSprayEnabled(bool enabled)
        {
            if(enabled==WheelSprayEnabled) return;
            WheelSprayEnabled=enabled;
            if(enabled) return;
            wheelCredit=0;
            tyreDirtDeposits.Clear();
            tyreSnowDeposits.Clear();
            if(tyreDirt) tyreDirt.Clear();
            if(tyreSnow) tyreSnow.Clear();
            if(wheelPowder) wheelPowder.Clear();
        }
        Mesh clodMesh;
        float sprayRemainder,clodRemainder;

        ParticleSystem CreateSpray(string label,int limit,Material sharedMaterial,float gravity=1f)
        {
            var obj=new GameObject(label);
            obj.transform.SetParent(transform,false);
            var particles=obj.AddComponent<ParticleSystem>();
            particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=particles.main;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=limit;
            main.gravityModifier=gravity;
            var emission=particles.emission; emission.enabled=false;
            var shape=particles.shape; shape.enabled=false;
            obj.GetComponent<ParticleSystemRenderer>().sharedMaterial=sharedMaterial;
            particles.Play();
            return particles;
        }
        static Mesh BuildSnowClod()
        {
            // Two offset rings give the tumbling clod an uneven, rounded silhouette.
            const int sides=6;
            var vertices=new Vector3[2*sides+2];
            var triangles=new List<int>(sides*12);
            vertices[12]=new Vector3(.08f,.44f,-.04f);
            vertices[13]=new Vector3(-.05f,-.36f,.06f);
            for(int i=0;i<sides;i++)
            {
                float angle=i*Mathf.PI*2/sides;
                float radius=.45f+.05f*Mathf.Sin(i*2.1f);
                vertices[i]=new Vector3(radius*Mathf.Cos(angle),.17f+.06f*Mathf.Cos(i),radius*Mathf.Sin(angle));
                vertices[i+sides]=new Vector3(.43f*Mathf.Cos(angle+.27f),-.18f,.39f*Mathf.Sin(angle+.27f));
                int j=(i+1)%sides;
                triangles.AddRange(new[]{12,j,i, i,j,i+sides, j,j+sides,i+sides, 13,i+sides,j+sides});
            }
            var mesh=new Mesh {name="Packed snow clod", vertices=vertices, triangles=triangles.ToArray()};
            mesh.RecalculateNormals();
            return mesh;
        }
        internal bool OnSnowRoad(Vector3 point) => network!=null && network.OnCarriageway(point.x,point.z);

        bool EnsureSnowPowder(ref ParticleSystem powder,string label,int limit)
        {
            if(powder) return true;
            var world=FindFirstObjectByType<WorldAtmosphere>();
            if(!world || !world.snow) return false;
            powder=CreateSpray(label,limit,world.snow.GetComponent<ParticleSystemRenderer>().sharedMaterial,PowderGravity);
            powder.gameObject.AddComponent<SnowfallLighting>().GroundSpray=true;
            return true;
        }

        ParticleSystem CreateClods(string label,int limit,float gravity=1f)
        {
            var particles=CreateSpray(label,limit,snowClodMaterial ? snowClodMaterial : material,gravity);
            var renderer=particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode=ParticleSystemRenderMode.Mesh;
            if(!clodMesh) clodMesh=BuildSnowClod();
            renderer.mesh=clodMesh;
            return particles;
        }

        void QueueLanding(ParticleSystem.EmitParams particle,Deposits deposits,int percent,ref int credit)
        {
            credit+=percent;
            if(credit<100) return;
            credit-=100;
            float flight=particle.startLifetime;
            deposits.pending.Add(new Landing {
                point=particle.position+particle.velocity*flight,
                rotation=particle.rotation3D+particle.angularVelocity3D*flight,
                size=particle.startSize, due=landingTime+flight
            });
        }

        internal void SettleVehicleClods(float elapsed)
        {
            landingTime+=elapsed;
            Settle(impactDeposits,false);
            Settle(tyreDirtDeposits,true);
            Settle(tyreSnowDeposits,false);
        }

        void Settle(Deposits deposits,bool dirt)
        {
            var pending=deposits.pending;
            ParticleSystem settled=null;
            for(int i=pending.Count-1;i>=0;i--)
            {
                var landing=pending[i];
                if(landing.due>landingTime) continue;
                // Reserve once for this batch instead of querying Unity for every landing.
                if(!settled) settled=PrepareDeposits(deposits,pending.Count,dirt);
                Deposit(settled,landing);
                int last=pending.Count-1;
                pending[i]=pending[last];
                pending.RemoveAt(last);
            }
        }

        void TintRoadDirt(ParticleSystem system)
        {
            var tint=new MaterialPropertyBlock();
            tint.SetColor("_Color",RoadDirt);
            system.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(tint);
        }

        ParticleSystem PrepareDeposits(Deposits deposits,int incoming,bool dirt)
        {
            var settled=deposits.settled;
            if(!settled)
            {
                settled=deposits.settled=CreateClods(dirt?"Settled road dirt":"Settled snow",128,0);
                if(dirt) TintRoadDirt(settled);
                var size=settled.sizeOverLifetime;
                size.enabled=true;
                size.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(
                    new Keyframe(0,1),new Keyframe(.7f,1),new Keyframe(1,0)));
            }
            var main=settled.main;
            int required=settled.particleCount+incoming;
            if(required>main.maxParticles) main.maxParticles=Mathf.NextPowerOfTwo(required);
            return settled;
        }

        void Deposit(ParticleSystem settled,Landing landing)
        {
            var point=landing.point;
            point.y=(WithinMap(point.x,point.z) ? SnowSurfaceY(new Vector2(point.x,point.z)) : BaseHeight(point.x,point.z))+landing.size*.22f;
            if(network==null) point.y-=SampleDepth(point);
            settled.Emit(new ParticleSystem.EmitParams {
                position=point, velocity=Vector3.zero, rotation3D=landing.rotation,
                startSize=landing.size, startLifetime=Random.Range(4f,7f)
            },1);
        }

        internal void ThrowWheelSpray(Vector3 origin,Vector3 velocity,bool dirt,int count,float jet = 0f)
        {
            if(!WheelSprayEnabled || count<=0) return;
            if (jet > 0f)
            {
                if (!EnsureSnowPowder(ref wheelPowder, "Wheelspin powder", 512)) return;
                count = Mathf.Min(count, wheelPowder.main.maxParticles - wheelPowder.particleCount);
                for (int i = 0; i < count; i++)
                {
                    float rise = Random.Range(1.9f, 3.3f) * Mathf.Sqrt(jet);
                    var spread = Random.insideUnitCircle * .55f;
                    wheelPowder.Emit(new ParticleSystem.EmitParams {
                        position = origin + Vector3.up * .04f,
                        velocity = velocity * Random.Range(.35f, .68f) + new Vector3(spread.x, rise, spread.y),
                        startSize = Random.Range(.045f, .14f),
                        startColor = dirt ? RoadDirt : new Color32(245, 248, 255, 225),
                        startLifetime = 2f * rise / (9.81f * PowderGravity)
                    }, 1);
                }
                return;
            }
            var flying = WheelClods(dirt);
            count=Mathf.Min(count,flying.main.maxParticles-flying.particleCount);
            origin.y = SnowSurfaceY(new Vector2(origin.x,origin.z)) + .025f;
            for(int i=0;i<count;i++)
            {
                float rise = Random.Range(.65f,1.7f);
                var particle=new ParticleSystem.EmitParams {
                    position=origin,velocity=velocity*Random.Range(.7f,1.2f)+
                        new Vector3(Random.Range(-.6f,.6f),rise,Random.Range(-.6f,.6f)),
                    startLifetime=2f*rise/9.81f,startSize=Random.Range(.035f,.085f),
                    rotation3D=Random.insideUnitSphere*180f
                };
                flying.Emit(particle,1);
                QueueLanding(particle,dirt?tyreDirtDeposits:tyreSnowDeposits,WheelSettlingDensity,ref wheelCredit);
            }
        }

        internal void ThrowBurnoutSpray(Vector3 origin, Vector3 backward, Vector3 side, float spin, bool dirt, int count)
        {
            float strength = Mathf.Sqrt(spin);
            for (int i = 0; i < count; i++)
            {
                bool powder = Random.value < .65f && EnsureSnowPowder(ref wheelPowder, "Wheelspin powder", 512);
                var flying = powder ? wheelPowder : WheelClods(dirt);
                if (flying.particleCount >= flying.main.maxParticles) continue;

                float gravity = powder ? PowderGravity : 1f;
                float launch = strength * Mathf.Sqrt(gravity);
                float rise = Random.Range(2.8f, 3.8f) * launch;
                var particle = new ParticleSystem.EmitParams {
                    position = origin + Vector3.up * .035f + side * Random.Range(-.07f, .07f),
                    velocity = backward * (Random.Range(2.8f, 3.6f) * launch)
                        + Vector3.up * rise + side * Random.Range(-.15f, .15f),
                    startLifetime = 2f * rise / (9.81f * gravity),
                    startSize = powder ? Random.Range(.18f, .30f) : Random.Range(.05f, .095f),
                    startColor = powder && dirt ? (Color)RoadDirt : Color.white,
                    rotation3D = Random.insideUnitSphere * 180f
                };
                flying.Emit(particle, 1);
                if (!powder)
                    QueueLanding(particle, dirt ? tyreDirtDeposits : tyreSnowDeposits, WheelSettlingDensity, ref wheelCredit);
            }
        }

        ParticleSystem WheelClods(bool dirt)
        {
            ref var flying=ref (dirt ? ref tyreDirt : ref tyreSnow);
            if(!flying)
            {
                flying=CreateClods(dirt?"Wheel road dirt":"Wheel snow",512);
                if(dirt) TintRoadDirt(flying);
            }
            return flying;
        }

        internal void ThrowDriftSpray(Vector3 origin, Vector3 lateralVelocity, bool dirt, int count)
        {
            if (!WheelSprayEnabled || count <= 0) return;
            var flying = WheelClods(dirt);
            count = Mathf.Min(count, flying.main.maxParticles - flying.particleCount);
            float speed = lateralVelocity.magnitude;
            var side = lateralVelocity.normalized;
            var tangent = Vector3.Cross(Vector3.up, side).normalized;
            float impact = BankImpact(speed);
            float pace = Mathf.InverseLerp(.35f, 22f, speed);
            for (int i = 0; i < count; i++)
            {
                float launch = BankLaunch(speed, impact);
                float rise = BankRise(pace, impact);
                flying.Emit(new ParticleSystem.EmitParams {
                    position = origin + Vector3.up * .035f,
                    velocity = side * launch + tangent * (Random.Range(-.2f, .2f) * launch) + Vector3.up * rise,
                    startLifetime = 2f * rise / 9.81f,
                    startSize = Random.Range(.035f, .085f),
                    rotation3D = Random.insideUnitSphere * 180f
                }, 1);
            }
        }

        static float BankImpact(float speed) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f / 3.6f, 40f / 3.6f, speed));

        static float BankLaunch(float speed, float impact) =>
            (Random.Range(.72f, .98f) * speed + .35f) * Mathf.Lerp(.32f, 1f, impact);

        static float BankRise(float pace, float impact) =>
            Random.Range(1.7f, 3.9f) * (.76f + .36f * pace) * Mathf.Lerp(.22f, 1f, impact);

        const float PowderGravity = .46f, ClodGravity = .64f;

        internal void ThrowImpactSnow(Vector3 contact, Vector2 normal, float speed, float depth,
            float segmentWidth, bool entering)
        {
            float pace = Mathf.InverseLerp(.35f, 22f, speed);
            float looseSnow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(depth / .035f))
                * Mathf.Lerp(.55f, 1f, Mathf.Clamp01(depth / .30f));
            // speed is the velocity into the bank at this point on the hull, in m/s.
            // Creep pushes snow into a heap; a fast entry also throws the crest into the air.
            float impact = BankImpact(speed);
            float advance = speed * Time.fixedDeltaTime;
            float crest = entering ? 9f * pace * impact : 0f;
            float swept = advance * (.65f + 1.4f * pace) * Mathf.Lerp(.14f, 1f, impact);
            float volume = segmentWidth * looseSnow * (crest + swept);
            sprayRemainder += volume * 85f;
            clodRemainder += volume * 18f;
            int powderCount = Mathf.FloorToInt(sprayRemainder), clodCount = Mathf.FloorToInt(clodRemainder);
            sprayRemainder -= powderCount;
            clodRemainder -= clodCount;
            if (powderCount + clodCount == 0 || !EnsureSnowPowder(ref impactSnow,"Vehicle snow powder",3200)) return;
            if (!impactClods) impactClods = CreateClods("Bumper snow clods", 480, ClodGravity);
            powderCount=Mathf.Min(powderCount,impactSnow.main.maxParticles-impactSnow.particleCount);
            clodCount=Mathf.Min(clodCount,impactClods.main.maxParticles-impactClods.particleCount);
            var tangent = new Vector2(normal.y, -normal.x);
            for (int i=0; i<powderCount+clodCount; i++)
            {
                bool clod = i >= powderCount;
                bool large = clod && Random.value < .27f * impact;
                float launch = BankLaunch(speed, impact);
                float spread = Random.Range(-3.5f, 3.5f) * (.45f+pace) * Mathf.Lerp(.16f, 1f, impact);
                var horizontal = normal*launch + tangent*spread;
                float rise = BankRise(pace, impact) * (large ? .82f : 1f);
                float size = large ? Random.Range(.14f,.23f) : clod ? Random.Range(.045f,.095f) : Random.Range(.035f,.12f);
                size *= Mathf.Lerp(.55f, 1f, impact);
                float jitter = Random.Range(-.35f, .35f)*segmentWidth;
                var particle = new ParticleSystem.EmitParams {
                    position = contact + new Vector3(tangent.x*jitter, size*.5f, tangent.y*jitter),
                    velocity = new Vector3(horizontal.x, rise, horizontal.y),
                    startSize = size, startColor = Color.white,
                    startLifetime = 2f*rise / (9.81f*(clod ? ClodGravity : PowderGravity))
                };
                if (clod)
                {
                    particle.rotation3D = Random.insideUnitSphere*180f;
                    particle.angularVelocity3D = Random.insideUnitSphere*(large ? 260f : 500f);
                }
                if(SettlingEnabled) QueueLanding(particle,impactDeposits,SettlingDensity,ref landingCredit);
                (clod ? impactClods : impactSnow).Emit(particle,1);
            }
        }
        static int[] BuildCutIndices()
        {
            var result=new int[CutCells*CutCells*6];
            int k=0,n=CutCells+1;
            for(int z=0;z<CutCells;z++) for(int x=0;x<CutCells;x++)
            {
                int i=z*n+x;
                result[k++]=i; result[k++]=i+n; result[k++]=i+1;
                result[k++]=i+1; result[k++]=i+n; result[k++]=i+n+1;
            }
            return result;
        }
        readonly Vector3[] cutVertices=new Vector3[(CutCells+1)*(CutCells+1)];
        void FlushPloughedSnow()
        {
            foreach(var tile in dirtyCuts)
            {
                bool fresh=!cutMeshes.TryGetValue(tile,out var mesh);
                if(fresh) { mesh=new Mesh { name="Snow pushed by vehicles" }; mesh.MarkDynamic(); cutMeshes.Add(tile,mesh); }
                for(int z=0;z<=CutCells;z++) for(int x=0;x<=CutCells;x++)
                {
                    var key=new Vector2Int(tile.x*CutCells+x,tile.z*CutCells+z);
                    offsets.TryGetValue(key,out float offset);
                    float wx = key.x * CutStep, wz = key.y * CutStep;
                    float ground = VisualBaseHeight(wx, wz);
                    float layer = network == null ? snowHeight : Residual + MaximumDepth * network.RenderLayerAt(wx, wz);
                    cutVertices[z*(CutCells+1)+x]=new Vector3(x*CutStep,ground-tile.baseY+layer-snowHeight+offset,z*CutStep);
                }
                mesh.vertices=cutVertices;
                if(fresh) { mesh.triangles=cutIndices; mesh.colors=new Color[cutVertices.Length]; tile.filter.sharedMesh=mesh; }
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
            foreach(var tile in dirtyCuts) if(tile.bootMesh) dirtyBoots.Add(tile);
            if(dirtyCuts.Count>0) FlushBootMeshes();
            dirtyCuts.Clear();
        }
        void ClearPloughedSnow()
        {
            landingCredit=wheelCredit=0;
            foreach(var deposits in new[]{impactDeposits,tyreSnowDeposits,tyreDirtDeposits})
            {
                deposits.pending.Clear();
                if(deposits.settled) Release(deposits.settled.gameObject);
                deposits.settled=null;
            }
            if(tyreSnow) Release(tyreSnow.gameObject);
            if(wheelPowder) Release(wheelPowder.gameObject);
            if(tyreDirt) Release(tyreDirt.gameObject);
            if(impactClods) Release(impactClods.gameObject);
            if(impactSnow) Release(impactSnow.gameObject);
            foreach(var pair in cutMeshes)
            {
                if(pair.Key.filter) pair.Key.filter.sharedMesh=pair.Key.mesh ? pair.Key.mesh : flat;
                Release(pair.Value);
            }
            cutMeshes.Clear(); dirtyCuts.Clear(); offsets.Clear(); walkingGrooves.Clear();
        }
    }
}
