using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        public const float PloughThreshold = .12f;
        const int CutCells = 16;
        const float CutStep = TileSize / CutCells;
        readonly SnowSamples<float> offsets = new(CutStep);
        readonly Dictionary<Tile,Mesh> cutMeshes = new();
        readonly HashSet<Tile> dirtyCuts = new();
        readonly Dictionary<Vector2Int, BankSupport> bankSupports = new();
        static readonly int[] cutIndices = BuildCutIndices();

        // A shallow packed shoulder supports a tyre. A deeper bank collapses under it.
        internal static float PackedSupport(float layer) => Mathf.Lerp(layer, .025f,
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
            float depth = streets != null ? SnowSurfaceY(new Vector2(point.x,point.z)) - point.y :
                Mathf.Max(0f, UndisturbedDepthAt(point.x, point.z) - SampleDepth(point));
            return Mathf.Lerp(.80f, .48f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Residual, .15f, depth)));
        }

        // Cache only the authored layer, including the street bank elevation.
        // Cuts and raised surfaces are read live. ResetStreetBanks invalidates
        // the cache after a map edit. Hash collisions replace one entry.
        struct LayerSample
        {
            public Vector2Int key;
            public float height;
            public bool valid;
        }
        LayerSample[] layerCache;
        void InvalidateLayers()
        {
            if (layerCache != null) System.Array.Clear(layerCache, 0, layerCache.Length);
        }
        float OriginalLayer(Vector2Int key)
        {
            if (streets == null && network == null) return snowHeight;
            layerCache ??= new LayerSample[8192];
            int slot = unchecked(key.x * 73856093 ^ key.y * 19349663) & (layerCache.Length - 1);
            ref var sample = ref layerCache[slot];
            if (!sample.valid || sample.key != key)
            {
                sample.height = streets != null ? BankProfile(key).x :
                    UndisturbedDepthAt(key.x * CutStep, key.y * CutStep);
                sample.key = key;
                sample.valid = true;
            }
            return sample.height;
        }
        void SetOffset(Vector2Int key,float value)
        {
            if (streets != null) { WriteBankCut(key, value); return; }
            offsets[key]=value;
            int tx=Mathf.FloorToInt(key.x/(float)CutCells),tz=Mathf.FloorToInt(key.y/(float)CutCells);
            int left=key.x%CutCells==0 ? tx-1 : tx, bottom=key.y%CutCells==0 ? tz-1 : tz;
            for(int z=bottom;z<=tz;z++) for(int x=left;x<=tx;x++)
                if(tiles.TryGetValue(new Vector2Int(x,z),out var tile)) dirtyCuts.Add(tile);
        }
        // Use the plough height field without pushing a ridge of displaced snow outwards.
        // Overlapping sources use the deepest cut, so stacks melt at the same rate as a single crate.
        readonly HashSet<Vector2Int> meltedRegions = new();
        internal bool MeltUnderCrate(Vector3 foot, float progress)
        {
            if (progress <= 0 || !WithinSnowBounds(foot.x, foot.z)) return false;
            var centre = new Vector2(foot.x, foot.z);
            if (foot.y > VehicleSurfaceY(centre) + .25f) return false;
            const float radius = 1.32f;
            var span = Vector2.one * radius;
            var min = Vector2Int.CeilToInt((centre - span) / CutStep);
            var max = Vector2Int.FloorToInt((centre + span) / CutStep);
            bool changed = false;
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                var key = new Vector2Int(x, z);
                var point = (Vector2)key * CutStep;
                float distance = (point - centre).magnitude;
                if (distance >= radius) continue;
                float original = OriginalLayer(key);
                float support = streets != null ? original - BankProfile(key).y :
                    network == null ? Residual : Residual + PackedSupport(MaximumDepth * network.SupportAt(point.x, point.y));
                float weight = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(.82f, radius, distance));
                float target = -Mathf.Max(0, original - support - .004f) * progress * weight;
                offsets.TryGetValue(key, out float previous);
                if (previous <= target + .0005f) continue;
                if (streets != null) offsets[key] = target;
                else SetOffset(key, target);
                changed = true;
            }
            if (!changed) return false;
            span += Vector2.one * CutStep;
            var low = Vector2Int.FloorToInt((centre - span) / RegionSize);
            var high = Vector2Int.FloorToInt((centre + span) / RegionSize);
            for (int z = low.y; z <= high.y; z++)
            for (int x = low.x; x <= high.x; x++)
                meltedRegions.Add(new Vector2Int(x, z));
            streets?.Disturb(centre - span, centre + span, .16f, melt: true);
            return true;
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
        internal float VehicleSurfaceY(Vector2 point)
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
            if (network == null && !HasStreetSnow) return 0;
            contact.y = SnowSurfaceY(point);
            return Mathf.Max(0, contact.y-wheelBottom-PloughThreshold-1e-6f);
        }
        internal Vector3 LimitWalkingStep(Vector3 feet,Vector3 step,float radius,float waist)
            => LimitWalkingStep(feet,step,radius,waist,out _);

        internal Vector3 LimitWalkingStep(Vector3 feet,Vector3 step,float radius,float waist,out float frontDepth)
        {
            frontDepth = 0f;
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
                    if (!WithinSnowBounds(nose.x,nose.y)) continue;
                    float surface = SnowSurfaceY(nose);
                    if (surface > feet.y + waist) return step*((i-1f)/samples);
                    // Read ahead of the boots before they compact the snow. Ignore banks beside a clear path.
                    if (j == 0) frontDepth = Mathf.Max(0f, surface - feet.y);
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
            if(network==null && !HasStreetSnow) return 0;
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
            if(network==null && !HasStreetSnow) return;
            var side=new Vector2(direction.y,-direction.x);
            float radius=halfWidth+.6f;
            // Intersect the original search square with the rotated strip
            // behind the bumper. The exact contact tests below still decide.
            var lo = bumper - Vector2.one * radius;
            var hi = bumper + Vector2.one * radius;
            float length2 = direction.sqrMagnitude;
            if (length2 > .0001f)
            {
                var centre = bumper - direction * ((CutStep + .275f) / length2);
                var extent = new Vector2(
                    Mathf.Abs(direction.x) * .275f + Mathf.Abs(side.x) * halfWidth,
                    Mathf.Abs(direction.y) * .275f + Mathf.Abs(side.y) * halfWidth) / length2;
                extent += Vector2.one * .001f;
                lo = Vector2.Max(lo, centre - extent);
                hi = Vector2.Min(hi, centre + extent);
            }
            int minX = Mathf.CeilToInt(lo.x / CutStep), maxX = Mathf.FloorToInt(hi.x / CutStep);
            int minZ = Mathf.CeilToInt(lo.y / CutStep), maxZ = Mathf.FloorToInt(hi.y / CutStep);
            float moved=0;
            for(int z=minZ;z<=maxZ;z++)
            for(int x=minX;x<=maxX;x++)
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
                if (streets != null)
                {
                    // The bumper packs a shallow bed. The tyres cut their own
                    // narrow tracks further down towards the support beneath it.
                    float support = original - BankProfile(key).y;
                    target = Mathf.Max(target, support + .075f);
                }
                if(layer<=target+.001f) continue;
                SetOffset(key,target-original);
                float displaced=layer-target;
                moved+=displaced*(1f-airborneFraction);
            }
            if(moved<=0) return;
            if (streets != null)
            {
                SpreadStreetSnow(bumper, direction, side, halfWidth, moved);
                return;
            }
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
        ParticleSystem impactSnow,impactClods,impactDust,tyreDirt,tyreSnow,wheelPowder,driftGrains;
        ParticleSystem spruceClods, sprucePowder, spruceDust;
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
            if(driftGrains) driftGrains.Clear();
        }
        Mesh clodMesh;
        float sprayRemainder,clodRemainder,dustRemainder;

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
        internal bool PacksTyre(Vector3 contact)
        {
            if (streets != null) return streets.SnowDepth(contact) > 0;
            // A packed white lane still coats the rubber. Exclude exposed paving and dirty ruts.
            return network == null || (!network.DirtyAt(contact.x, contact.z) &&
                network.RenderLayerAt(contact.x, contact.z) > 0);
        }

        internal bool OnSnowRoad(Vector3 point) => streets != null
            ? BankProfile(Vector2Int.RoundToInt(new Vector2(point.x,point.z) / CutStep)).y <= 0
            : network!=null && network.OnCarriageway(point.x,point.z);
        internal bool DirtyAt(Vector3 point) => network != null && network.DirtyAt(point.x, point.z);

        bool EnsureSnowPowder(ref ParticleSystem powder, string label, int limit,
            float gravity = PowderGravity, float fadeStart = 1f)
        {
            if(powder) return true;
            var powderMaterial = streetPowder;
            if (!powderMaterial)
            {
                var world=FindFirstObjectByType<WorldAtmosphere>();
                if(!world || !world.snow) return false;
                powderMaterial=world.snow.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            }
            powder=CreateSpray(label,limit,powderMaterial,gravity);
            powder.gameObject.AddComponent<SnowfallLighting>().GroundSpray=true;
            if (fadeStart < 1f) FadePowder(powder, fadeStart);
            return true;
        }

        static void FadePowder(ParticleSystem powder, float fadeStart)
        {
            var fade = powder.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, fadeStart), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
        }

        bool EnsureDriftGrains()
        {
            if (driftGrains) return true;
            if (!EnsureSnowPowder(ref driftGrains, "Drift grains", 768, fadeStart: .25f)) return false;
            // Keep a firmer edge on the grains without changing wheelspin or snowfall.
            var properties = new MaterialPropertyBlock();
            properties.SetFloat("_FlakeFalloff", 1.15f);
            driftGrains.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(properties);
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
            point.y=(WithinSnowBounds(point.x,point.z) ? SnowSurfaceY(new Vector2(point.x,point.z)) : BaseHeight(point.x,point.z))+landing.size*.22f;
            if(network==null) point.y-=SampleDepth(point);
            settled.Emit(new ParticleSystem.EmitParams {
                position=point, velocity=Vector3.zero, rotation3D=landing.rotation,
                startSize=landing.size, startLifetime=Random.Range(4f,7f)
            },1);
        }

        internal void ThrowWheelSpray(Vector3 origin,Vector3 velocity,bool dirt,int count)
        {
            if(!WheelSprayEnabled || count<=0) return;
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

        internal void ThrowSpinSpray(Vector3 origin, Vector3 backward, Vector3 outward, float spin, bool dirt, int count)
        {
            if (!WheelSprayEnabled || count <= 0 || spin <= 0f) return;
            bool hasPowder = EnsureSnowPowder(ref wheelPowder, "Wheelspin powder", 1536, fadeStart: .35f);
            float strength = Mathf.Sqrt(spin);
            // Packed road snow throws pale slush along with darker chunks of grit.
            Color32 mist = dirt ? new Color32(193, 195, 191, 205) : new Color32(245, 248, 255, 225);
            for (int i = 0; i < count; i++)
            {
                bool powder = hasPowder && Random.value < .88f;
                var flying = powder ? wheelPowder : WheelClods(dirt);
                if (flying.particleCount >= flying.main.maxParticles) continue;

                float gravity = powder ? PowderGravity : 1f;
                float launch = strength * Mathf.Sqrt(gravity);
                float rise = Random.Range(1.6f, 4.1f) * launch;
                float spread = powder ? Random.Range(-.55f, 2.1f) : Random.Range(-.25f, 1.25f);
                var particle = new ParticleSystem.EmitParams {
                    position = origin + Vector3.up * .05f + outward * Random.Range(-.09f, .09f),
                    velocity = (backward * Random.Range(3.2f, 6.2f) + outward * spread) * launch
                        + Vector3.up * rise,
                    startLifetime = 2f * rise / (9.81f * gravity),
                    startSize = powder ? Random.Range(.20f, .46f) : Random.Range(.055f, .115f),
                    startColor = powder ? mist : (Color32)Color.white,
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

        internal void ThrowDriftSpray(Vector3 origin, Vector3 contactVelocity, Vector3 lateralVelocity, bool dirt, int count)
        {
            if (!WheelSprayEnabled || count <= 0 || lateralVelocity.sqrMagnitude <= .8f * .8f) return;
            var flying = WheelClods(dirt);
            float speed = lateralVelocity.magnitude;
            var side = lateralVelocity.normalized;
            var tangent = Vector3.Cross(Vector3.up, side).normalized;
            // Emit in the moving contact frame. A world-space sideways velocity alone
            // leaves the spray behind the wheel, especially in a fast, shallow drift.
            float strength = Mathf.Sqrt(Mathf.InverseLerp(.8f, 5f, speed));
            var carry = Vector3.Lerp(contactVelocity, lateralVelocity, .06f);
            float kick = strength * Mathf.Lerp(4f, 8f, Mathf.InverseLerp(1f, 12f, speed));
            // Keep individual grains visible instead of overlapping large, soft billboards.
            int grains = Mathf.RoundToInt(count * 1.6f * strength);
            if (grains > 0 && EnsureDriftGrains())
            {
                grains = Mathf.Min(grains, driftGrains.main.maxParticles - driftGrains.particleCount);
                Color32 colour = dirt ? new Color32(142, 93, 58, 185) : new Color32(248, 250, 255, 215);
                for (int i = 0; i < grains; i++)
                {
                    float rise = Random.Range(.85f, 2.1f) * strength;
                    float launch = kick * Random.Range(.65f, 1.25f);
                    driftGrains.Emit(new ParticleSystem.EmitParams {
                        position = origin + side * .09f + tangent * Random.Range(-.14f, .14f) + Vector3.up * .05f,
                        velocity = carry + side * launch + tangent * (Random.Range(-1.6f, 1.6f) * strength) + Vector3.up * rise,
                        startLifetime = 2f * rise / (9.81f * PowderGravity),
                        startSize = Random.Range(.055f, .135f) * strength,
                        startColor = colour
                    }, 1);
                }
            }
            count = Mathf.Min(count, flying.main.maxParticles - flying.particleCount);
            for (int i = 0; i < count; i++)
            {
                float launch = kick * Random.Range(.55f, 1f);
                float rise = Random.Range(1f, 2.5f) * strength;
                flying.Emit(new ParticleSystem.EmitParams {
                    position = origin + Vector3.up * .035f,
                    velocity = carry + side * launch + tangent * (Random.Range(-.2f, .2f) * launch) + Vector3.up * rise,
                    startLifetime = 2f * rise / 9.81f,
                    startSize = Random.Range(.025f, .065f),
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
        const float DustGravity = .08f;
        const int SpruceGroups = 38, SpruceDensity = 5, PowderPerGroup = 6;

        static float FallTime(float height, float fall, float gravity) =>
            2f * height / (Mathf.Sqrt(fall * fall + 2f * gravity * height) + fall);

        internal void DropSpruceSnow(Transform tree, Mesh cover, float amount, bool upperBranches = false)
        {
            if (!cover || cover.vertexCount == 0 || amount <= 0f) return;
            // Reserve room for overlapping falls without crowding out wheel and bumper spray.
            const int fullBurst = SpruceGroups * SpruceDensity;
            if (!spruceClods) spruceClods = CreateClods("Spruce snow clods", 5 * fullBurst, ClodGravity);
            bool powder = EnsureSnowPowder(ref sprucePowder, "Spruce snow powder", 3 * fullBurst * PowderPerGroup, fadeStart: .35f);
            bool dust = powder && EnsureSnowDust(ref spruceDust, "Spruce snow dust", 1.5f);
            var vertices = cover.vertices;
            int samples = vertices.Length;
            if (upperBranches)
            {
                // A bare crown has no separate cap mesh. Sample only snow-bearing faces.
                var normals = cover.normals;
                var up = tree.InverseTransformDirection(Vector3.up);
                samples = 0;
                for (int i = 0; i < vertices.Length; i++)
                    if (vertices[i].y > 1 && Vector3.Dot(normals[i], up) > .88f - .7f * Mathf.Sqrt(amount))
                        vertices[samples++] = vertices[i];
                if (samples == 0) return;
            }
            int count = SpruceDensity * Mathf.CeilToInt(SpruceGroups * amount);
            for (int i = 0; i < count; i++)
            {
                var point = tree.TransformPoint(vertices[Random.Range(0, samples)]);
                float height = point.y - tree.position.y;
                if (height < .15f) continue;
                var outward = Vector3.ProjectOnPlane(point - tree.position, Vector3.up).normalized;
                // One expanding puff per group of falling clods, starting on the same branch.
                if (dust && i % SpruceDensity == 0)
                {
                    float fall = Random.Range(1.25f, 2.4f);
                    float flight = FallTime(height, fall, -Physics.gravity.y * DustGravity);
                    EmitSnowDust(spruceDust, point, Vector3.down * fall + outward * Random.Range(.25f, .8f),
                        1f, Mathf.Min(flight, Random.Range(1.1f, 1.7f)));
                }
                for (int j = 0; j <= (powder ? PowderPerGroup : 0); j++)
                {
                    bool chunk = j == 0;
                    float fall = Random.Range(.15f, 1.1f);
                    float gravity = -Physics.gravity.y * (chunk ? ClodGravity : PowderGravity);
                    float flight = FallTime(height, fall, gravity);
                    var drift = Random.insideUnitCircle * (chunk ? .25f : .7f);
                    var particle = new ParticleSystem.EmitParams {
                        position = point,
                        velocity = outward * Random.Range(.25f, 1.1f) + new Vector3(drift.x, -fall, drift.y),
                        startLifetime = chunk ? flight : Mathf.Min(flight, Random.Range(.65f, 1.65f)),
                        startSize = chunk ? Random.Range(.045f, .115f) : Random.Range(.09f, .24f),
                        startColor = Color.white
                    };
                    if (chunk) particle.angularVelocity3D = Random.insideUnitSphere * 480f;
                    (chunk ? spruceClods : sprucePowder).Emit(particle, 1);
                }
            }
        }

        internal bool ThrowBulletSnow(Vector3 point, Vector3 normal, Vector3 along)
        {
            if (!EnsureSnowPowder(ref impactSnow, "Vehicle snow powder", 3200)) return false;
            if (!impactClods) impactClods = CreateClods("Bumper snow clods", 480, ClodGravity);
            EmitBulletSnow(impactSnow, impactClods, point, normal, along);
            return true;
        }

        internal static void EmitBulletSnow(ParticleSystem powder, ParticleSystem clods,
            Vector3 point, Vector3 normal, Vector3 along)
        {
            var side = Vector3.Cross(normal, along);
            for (int i = 0; i < 22; i++)
            {
                bool clod = clods && i >= 18;
                float rise = Random.Range(.65f, 1.65f);
                float spread = Random.Range(.35f, 1.4f) * (i % 2 == 0 ? 1f : -1f);
                var particle = new ParticleSystem.EmitParams {
                    position = point + normal * .018f,
                    velocity = normal * rise + side * spread + along * Random.Range(-.45f, .95f),
                    startSize = clod ? Random.Range(.022f, .046f) : Random.Range(.045f, .105f),
                    startColor = Color.white,
                    startLifetime = 2f * rise / (9.81f * (clod ? ClodGravity : PowderGravity))
                };
                if (clod) particle.angularVelocity3D = Random.insideUnitSphere * 500f;
                (clod ? clods : powder).Emit(particle, 1);
            }
        }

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
            ThrowImpactDust(contact, normal, speed, impact, volume);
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
        bool EnsureSnowDust(ref ParticleSystem dust, string label, float drag)
        {
            if (dust) return true;
            if (!EnsureSnowPowder(ref dust, label, 384, gravity: DustGravity, fadeStart: .12f)) return false;
            var size = dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .55f, .75f, 1.5f));
            var air = dust.limitVelocityOverLifetime;
            air.enabled = true;
            air.drag = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0f, .65f, drag));
            air.multiplyDragByParticleVelocity = false;
            air.multiplyDragByParticleSize = false;
            air.dampen = 0f;
            return true;
        }

        static void EmitSnowDust(ParticleSystem dust, Vector3 position, Vector3 velocity, float strength, float lifetime)
        {
            dust.Emit(new ParticleSystem.EmitParams {
                position = position,
                velocity = velocity,
                startSize = Random.Range(1.1f, 1.9f) * strength,
                startColor = new Color(1f, 1f, 1f, Random.Range(.24f, .4f)),
                startLifetime = lifetime
            }, 1);
        }

        void ThrowImpactDust(Vector3 contact, Vector2 normal, float speed, float impact, float volume)
        {
            dustRemainder += volume * 9f;
            int count = Mathf.FloorToInt(dustRemainder);
            if (count == 0) return;
            dustRemainder -= count;
            if (!EnsureSnowDust(ref impactDust, "Impact snow dust", 16f)) return;
            count = Mathf.Min(count, impactDust.main.maxParticles - impactDust.particleCount);
            var forward = new Vector3(normal.x, 0f, normal.y);
            var side = Vector3.Cross(Vector3.up, forward);
            float strength = Mathf.Lerp(.35f, 1f, impact);
            for (int i = 0; i < count; i++)
            {
                var position = contact + Vector3.up * .08f + side * Random.Range(-.1f, .1f);
                var velocity = forward * (speed * Random.Range(.98f, 1.34f))
                    + (side * Random.Range(-4.5f, 4.5f) + Vector3.up * Random.Range(1.6f, 4.8f)) * strength;
                EmitSnowDust(impactDust, position, velocity, strength, Random.Range(.85f, 1.45f) * strength);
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
            foreach(var tile in dirtyCuts) if(tile.bootMesh) InvalidateBootMesh(tile);
            if(dirtyCuts.Count>0) FlushBootMeshes();
            dirtyCuts.Clear();
        }
        void ClearPloughedSnow()
        {
            cratePrints.Clear();
            landingCredit=wheelCredit=0;
            sprayRemainder=clodRemainder=dustRemainder=0f;
            foreach(var deposits in new[]{impactDeposits,tyreSnowDeposits,tyreDirtDeposits})
            {
                deposits.pending.Clear();
                if(deposits.settled) Release(deposits.settled.gameObject);
                deposits.settled=null;
            }
            if(tyreSnow) Release(tyreSnow.gameObject);
            if(wheelPowder) Release(wheelPowder.gameObject);
            if(driftGrains) Release(driftGrains.gameObject);
            if(tyreDirt) Release(tyreDirt.gameObject);
            if(impactClods) Release(impactClods.gameObject);
            if(spruceClods) Release(spruceClods.gameObject);
            if(sprucePowder) Release(sprucePowder.gameObject);
            if(spruceDust) Release(spruceDust.gameObject);
            if(impactDust) Release(impactDust.gameObject);
            if(impactSnow) Release(impactSnow.gameObject);
            foreach(var pair in cutMeshes)
            {
                if(pair.Key.filter) pair.Key.filter.sharedMesh=pair.Key.mesh ? pair.Key.mesh : flat;
                Release(pair.Value);
            }
            InvalidateLayers();
            cutMeshes.Clear(); dirtyCuts.Clear(); offsets.Clear(); meltedRegions.Clear(); walkingGrooves.Clear();
        }
    }
}
