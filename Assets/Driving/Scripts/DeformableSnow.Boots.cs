using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace Driving
{
    public sealed partial class DeformableSnow
    {
        // 480 samples across a 5 m tile. Only samples inside a sole are stored.
        const float BootStep=TileSize/480;
        const int BootBlocks=48; // Smaller marking cells keep fine triangles closer to the actual trail.
        internal const float GrooveStep=TileSize/160;
        internal int GrooveDetail { get; private set; }=0;
        readonly HashSet<Tile> pendingDetail=new();
        internal void SetGrooveDetail(int level)
        {
            level=Mathf.Clamp(level,0,2);
            if(level==GrooveDetail) return;
            GrooveDetail=level;
            pendingDetail.UnionWith(bootTiles);
        }
        // Four recent tiles cover both fighters even at a tile corner.
        // Older trails retain only their rendered mesh and the original sparse depth samples.
        sealed class BootMeshCache
        {
            public Tile owner;
            public float soleStep, trailStep;
            public bool refine;
            public readonly bool[] changed = new bool[BootBlocks * BootBlocks];
            public readonly List<BootVertex> basis = new();
            public readonly List<Vector3> positions = new(), shading = new();
            public readonly List<Color> tint = new();
            public readonly List<int> indices = new();
            public readonly List<int> coarseTriangles = new();
            public readonly Dictionary<Vector3,int> vertices = new();

            public void Reset(Tile tile, float sole, float trail)
            {
                if (owner != null) owner.bootCache = null;
                owner = tile;
                tile.bootCache = this;
                soleStep = sole;
                trailStep = trail;
                basis.Clear();
                positions.Clear();
                shading.Clear();
                tint.Clear();
                indices.Clear();
                coarseTriangles.Clear();
                vertices.Clear();
            }
        }

        readonly BootMeshCache[] bootCaches = new BootMeshCache[4];
        int nextBootCache;
        readonly List<Vector3> sourceVertices=new(),sourceNormals=new();
        readonly List<Color> sourceColors=new();
        readonly List<int> sourceIndices=new();
        readonly List<int> pendingTriangles = new();
        void InvalidateBootMesh(Tile tile)
        {
            if (tile.bootCache != null)
            {
                tile.bootCache.owner = null;
                tile.bootCache = null;
            }
            dirtyBoots.Add(tile);
        }
        readonly SnowSamples<float> walkingGrooves = new(GrooveStep);
        readonly SnowSamples<float> soles = new(BootStep);
        readonly HashSet<Tile> dirtyBoots=new();
        readonly HashSet<Tile> bootTiles=new();

        // Half-widths along the heel, waist, ball and toe, measured on the hero's boot.
        static readonly float[] widths={.025f,.042f,.046f,.041f,.036f,.048f,.055f,.054f,.047f,.033f,.009f};
        internal static float SoleDepth(float along,float across,bool left)
        {
            float t=along/.278f+.5f;
            if(t<=0 || t>=1) return 0;
            float u=t*(widths.Length-1);int k=(int)u;
            float w=Mathf.Lerp(widths[k],widths[k+1],u-k);
            float lateral=across*(left?-1f:1f);
            float edge=w-Mathf.Abs(lateral-.009f*Mathf.Sin(t*Mathf.PI*2f));
            edge=Mathf.Min(edge,.278f*Mathf.Min(t,1-t));
            if(edge<=0) return 0;
            float arch=Mathf.Clamp01(1-Mathf.Abs(t-.34f)/.13f);
            float tread=Mathf.Min(Mathf.Abs(t-.66f),Mathf.Abs(t-.81f));
            return .02f*Mathf.SmoothStep(0,1,Mathf.Clamp01(edge/.017f))*(1-.75f*arch)
                *(1-.24f*Mathf.Clamp01(1-tread/.035f));
        }
        public void StampFootprint(Vector3 point,Vector3 forward)=>StampBoot(point,forward,true);
        public void StampBoot(Vector3 point,Vector3 forward,bool left)
        {
            if (streets != null)
            {
                if (!HasStreetSnow) return;
                streets.StampBoot(point,forward,left);
                if (SnowSurfaceY(new Vector2(point.x,point.z)) > point.y + .05f)
                    PressPlantedBoot(point,forward,1f);
                return;
            }
            if(!Covers(point)) return;
            Initialize();
            forward.y=0;forward=forward.sqrMagnitude>.001f?forward.normalized:Vector3.forward;
            var side=new Vector3(forward.z,0,-forward.x);
            const float reach=.17f;
            bool changed=false;
            for(int z=Mathf.CeilToInt((point.z-reach)/BootStep);z<=Mathf.FloorToInt((point.z+reach)/BootStep);z++)
            for(int x=Mathf.CeilToInt((point.x-reach)/BootStep);x<=Mathf.FloorToInt((point.x+reach)/BootStep);x++)
            {
                var delta=new Vector3(x*BootStep-point.x,0,z*BootStep-point.z);
                float d=SoleDepth(Vector3.Dot(delta,forward),Vector3.Dot(delta,side),left);
                if(d<=0) continue;
                var key=new Vector2Int(x,z);
                if(soles.TryGetValue(key,out float prior) && prior>=d) continue;
                soles[key]=d;
                changed=true;
            }
            if(changed)
            {
                float halfX=.14f*Mathf.Abs(forward.x)+.065f*Mathf.Abs(side.x)+3*BootStep;
                float halfZ=.14f*Mathf.Abs(forward.z)+.065f*Mathf.Abs(side.z)+3*BootStep;
                MarkBootArea(point.x-halfX,point.z-halfZ,point.x+halfX,point.z+halfZ,true);
            }
        }
        void MarkBootArea(float left,float bottom,float right,float top,bool planted=false)
        {
            float size=TileSize/BootBlocks;
            for(int j=Mathf.FloorToInt(bottom/size);j<=Mathf.FloorToInt(top/size);j++)
            for(int i=Mathf.FloorToInt(left/size);i<=Mathf.FloorToInt(right/size);i++)
            {
                int tx=Mathf.FloorToInt(i/(float)BootBlocks),tz=Mathf.FloorToInt(j/(float)BootBlocks);
                if(!tiles.TryGetValue(new Vector2Int(tx,tz),out var tile)) continue;
                tile.bootBlocks??=new byte[BootBlocks,BootBlocks];
                int bx=i-tx*BootBlocks,bz=j-tz*BootBlocks;
                byte level = planted ? (byte)2 : (byte)1;
                bool refine = tile.bootBlocks[bx,bz] < level;
                if (refine) tile.bootBlocks[bx,bz] = level;
                var cache = tile.bootCache;
                if (cache != null)
                {
                    cache.refine |= refine;
                    // Neighbouring vertices sample the print too, for normals and powder.
                    for (int z = Mathf.Max(0,bz-1); z <= Mathf.Min(BootBlocks-1,bz+1); z++)
                    for (int x = Mathf.Max(0,bx-1); x <= Mathf.Min(BootBlocks-1,bx+1); x++)
                        cache.changed[z * BootBlocks + x] = true;
                }
                bootTiles.Add(tile);dirtyBoots.Add(tile);
            }
        }
        internal void PressPlantedBoot(Vector3 contact,Vector3 forward,float waist)
        {
            forward.y=0;
            forward=forward.sqrMagnitude>.0001f ? forward.normalized : Vector3.forward;
            // Sweep the measured heel-to-toe profile, leaving packed snow for the tread below it.
            Vector3 heel=contact-forward*.139f;
            for(int i=1;i<widths.Length;i++)
            {
                float spacing=.278f/(widths.Length-1);
                PressLegPath(heel+forward*((i-1)*spacing),heel+forward*(i*spacing),waist,
                    .5f*(widths[i-1]+widths[i]));
            }
        }
        // A painted step uses the same boot cross-section, groove and rolled lip as a live step.
        internal static float TrailPress(float along, float across, float depth)
        {
            float u = Mathf.Clamp01(along / .278f + .5f) * (widths.Length - 1);
            int i = Mathf.Min((int)u, widths.Length - 2);
            float radius = Mathf.Lerp(widths[i], widths[i+1], u-i);
            float end = Mathf.Max(0, Mathf.Abs(along) - .139f);
            return GrooveProfile(Mathf.Sqrt(end * end + across * across), radius, depth);
        }

        const float GrooveLip = .074f;
        static float GrooveProfile(float distance, float radius, float depth)
        {
            float edge = radius + .022f;
            if (distance < edge)
                return depth * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(radius * .42f, edge, distance)));
            float u = Mathf.Clamp01((distance - edge) / GrooveLip);
            float profile = 4 * u * (1 - u);
            return -Mathf.Min(.055f, depth * .22f) * profile * profile;
        }

        internal float PressLegPath(Vector3 from,Vector3 to,float waist,float radius=.06f,
            float floorAboveGround=.027f,float minLayer=.05f,float contactClearance=.025f)
            => PressGroove(from,to,waist,radius,floorAboveGround,minLayer,contactClearance,false);

        float PressGroove(Vector3 from,Vector3 to,float waist,float radius,
            float floorAboveGround,float minLayer,float contactClearance,bool tyre)
        {
            var a=new Vector2(from.x,from.z);var b=new Vector2(to.x,to.z);var delta=b-a;
            float length2=delta.sqrMagnitude;
            float edge=radius+.022f;
            // The signed field stores the channel below zero elevation and its shoulders above it.
            float reach=edge+GrooveLip;
            var lo=Vector2.Min(a,b)-Vector2.one*reach;var hi=Vector2.Max(a,b)+Vector2.one*reach;
            float displacedVolume=0f;
            int cellX=int.MinValue,cellZ=int.MinValue;
            Vector4 corners=default;
            float lowestContact = Mathf.Min(from.y, to.y) + contactClearance;
            // Most sweeps fit in a few coarse cells. Sample their shared vertices
            // once, before visiting the much denser groove grid.
            int minX = Mathf.CeilToInt(lo.x / GrooveStep), maxX = Mathf.FloorToInt(hi.x / GrooveStep);
            int minZ = Mathf.CeilToInt(lo.y / GrooveStep), maxZ = Mathf.FloorToInt(hi.y / GrooveStep);
            int x0 = Mathf.FloorToInt(minX * GrooveStep / CutStep);
            int z0 = Mathf.FloorToInt(minZ * GrooveStep / CutStep);
            int width = Mathf.FloorToInt(maxX * GrooveStep / CutStep) - x0 + 2;
            int rows = Mathf.FloorToInt(maxZ * GrooveStep / CutStep) - z0 + 2;
            System.Span<float> heights = stackalloc float[25];
            bool local = width <= 5 && rows <= 5;
            if (local)
            {
                float highest = float.NegativeInfinity;
                for (int j = 0; j < rows; j++)
                for (int i = 0; i < width; i++)
                {
                    float height = SurfaceAtVertex(x0 + i, z0 + j);
                    heights[j * width + i] = height;
                    highest = Mathf.Max(highest, height);
                }
                // A bilinear surface stays below its highest corner.
                if (highest + .00001f < lowestContact) return 0f;
            }
            bool changed=false;
            for(int z=minZ;z<=maxZ;z++)
            for(int x=minX;x<=maxX;x++)
            {
                var point=new Vector2(x*GrooveStep,z*GrooveStep);
                float t=length2>.000001f?Mathf.Clamp01(Vector2.Dot(point-a,delta)/length2):1f;
                float distance=Vector2.Distance(point,a+t*delta);
                if(distance>=reach || !WithinSnowBounds(point.x,point.y)) continue;
                var grid=point/CutStep;
                int cx=Mathf.FloorToInt(grid.x),cz=Mathf.FloorToInt(grid.y);
                if(cx!=cellX || cz!=cellZ)
                {
                    int k = (cz-z0)*width + cx-x0;
                    corners = local ? new Vector4(heights[k], heights[k+1], heights[k+width], heights[k+width+1])
                        : SurfaceCorners(cx,cz);
                    cellX=cx;cellZ=cz;
                }
                float surface=InterpolateSurface(corners,grid.x-cx,grid.y-cz);
                float ground=VisualBaseHeight(point.x,point.y);
                float feet=Mathf.Lerp(from.y,to.y,t);
                if(surface-ground<minLayer || surface>ground+waist) continue;
                float floor=Mathf.Max(ground+floorAboveGround,feet+contactClearance);
                if(surface<=floor) continue;
                if (streets != null && !tyre && surface - floor > .08f && distance > radius * .42f)
                {
                    // A shin breaks the rim in small clumps. Anchor these to
                    // the ground so the same step never keeps widening a rut.
                    float clump = Mathf.PerlinNoise(point.x * 7f + 421, point.y * 7f + 173) - .5f;
                    distance += clump * Mathf.Min(.045f, reach - distance);
                }
                var key=new Vector2Int(x,z);
                walkingGrooves.TryGetValue(key,out float old);
                if(distance>=edge)
                {
                    // A compacted channel takes precedence over material pushed in from a later step.
                    if(old>0) continue;
                    float bank=-GrooveProfile(distance,radius,surface-floor);
                    if(bank<=-old+.0001f) continue;
                    walkingGrooves[key]=-bank;changed=true;
                    continue;
                }
                float depth=GrooveProfile(distance,radius,surface-floor);
                if(depth<=old+.0001f) continue;
                displacedVolume+=(depth-Mathf.Max(0,old))*GrooveStep*GrooveStep;
                walkingGrooves[key]=depth;changed=true;
            }
            if (changed && streets != null)
                streets.Disturb(lo - Vector2.one * GrooveStep, hi + Vector2.one * GrooveStep, tyre ? .115f : .057f);
            else if (changed) MarkBootArea(lo.x-GrooveStep,lo.y-GrooveStep,hi.x+GrooveStep,hi.y+GrooveStep);
            return displacedVolume;
        }
        float GrooveSink(float surface,float x,float z)
        {
            if(walkingGrooves.Count==0) return 0;
            float u=x/GrooveStep,v=z/GrooveStep;int i=Mathf.FloorToInt(u),j=Mathf.FloorToInt(v);
            walkingGrooves.TryGetValue(new Vector2Int(i,j),out float a);walkingGrooves.TryGetValue(new Vector2Int(i+1,j),out float b);
            walkingGrooves.TryGetValue(new Vector2Int(i,j+1),out float c);walkingGrooves.TryGetValue(new Vector2Int(i+1,j+1),out float d);
            float depression=Mathf.Lerp(Mathf.Lerp(a,b,u-i),Mathf.Lerp(c,d,u-i),v-j);
            if (depression <= 0f) return depression;
            return Mathf.Min(depression,Mathf.Max(0,surface-VisualBaseHeight(x,z)-Residual));
        }
        float BootDepth(float x,float z)
        {
            if (soles.Count == 0) return 0f;
            float u=x/BootStep,v=z/BootStep;
            int i=Mathf.FloorToInt(u),j=Mathf.FloorToInt(v);
            soles.TryGetValue(new Vector2Int(i,j),out float a);soles.TryGetValue(new Vector2Int(i+1,j),out float b);
            soles.TryGetValue(new Vector2Int(i,j+1),out float c);soles.TryGetValue(new Vector2Int(i+1,j+1),out float d);
            return Mathf.Lerp(Mathf.Lerp(a,b,u-i),Mathf.Lerp(c,d,u-i),v-j)*Mathf.Min(DepthScale,1f);
        }
        struct BootVertex
        {
            public Vector3 p,n;
            public Color color;
            public static BootVertex Mid(BootVertex a,BootVertex b)=>new BootVertex{p=(a.p+b.p)*.5f,n=(a.n+b.n)*.5f,color=(a.color+b.color)*.5f};
        }
        readonly Plane[] bootViewPlanes = new Plane[6];
        readonly List<Tile> rebuiltBootTiles = new();
        void FlushBootMeshes() => FlushBootMeshes(Application.isPlaying ? Camera.main : null);

        // A camera move must also update old prints. Limit the extra work to
        // one visible tile per flush and use separate entry and exit distances.
        internal void FlushBootMeshes(Camera camera)
        {
            if (bootTiles.Count == 0 && dirtyBoots.Count == 0) return;
            Vector3 eye = default;
            float scale = 0, span = 0;
            if (camera)
            {
                GeometryUtility.CalculateFrustumPlanes(camera, bootViewPlanes);
                eye = camera.transform.position;
                scale = 2 * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
                span = camera.orthographicSize * 2;
                foreach (var tile in bootTiles)
                {
                    if (dirtyBoots.Contains(tile) || Level(tile) == tile.bootLod || !Visible(tile)) continue;
                    dirtyBoots.Add(tile);
                    break;
                }
            }

            Vector3 Centre(Tile tile) => tile.filter.transform.TransformPoint(new Vector3(TileSize * .5f, 0, TileSize * .5f));
            bool Visible(Tile tile) => GeometryUtility.TestPlanesAABB(bootViewPlanes,
                new Bounds(Centre(tile), new Vector3(TileSize + 6, 10, TileSize + 6)));
            int Level(Tile tile)
            {
                if (!camera) return 0;
                float height = camera.orthographic ? span : Vector3.Distance(eye, Centre(tile)) * scale;
                if (height > (tile.bootLod == 2 ? 28 : 32)) return 2;
                return height > (tile.bootLod >= 1 ? 12 : 15) ? 1 : 0;
            }

            // Spread older trail rebuilds over successive updates while fresh steps stay immediate.
            foreach(var tile in pendingDetail) { dirtyBoots.Add(tile);pendingDetail.Remove(tile);break; }
            if (dirtyBoots.Count == 0) return;
            foreach(var tile in dirtyBoots)
            {
                if (camera && !Visible(tile)) continue;
                tile.bootLod = Level(tile);
                BuildBootMesh(tile);
                rebuiltBootTiles.Add(tile);
            }
            foreach (var tile in rebuiltBootTiles) dirtyBoots.Remove(tile);
            rebuiltBootTiles.Clear();
        }
        static readonly Unity.Profiling.ProfilerMarker BootMeshMarker = new("Snow.BuildBootMesh");
        void BuildBootMesh(Tile tile)
        {
            using var profile = BootMeshMarker.Auto();
            Mesh source=cutMeshes.TryGetValue(tile,out var cut)?cut:(tile.mesh?tile.mesh:flat);
            counterTiles.TryGetValue(tile, out var patches);
            if (patches == null && tile.bootBlocks == null)
            {
                tile.filter.sharedMesh = source;
                Release(tile.bootMesh);
                tile.bootMesh = null;
                bootTiles.Remove(tile);
                return;
            }
            float trailMeshStep=GrooveDetail==0 ? .09f : GrooveDetail==2 ? .032f : .052f;
            float soleMeshStep=trailMeshStep*.35f;
            float minStep = tile.bootLod == 2 ? .18f : tile.bootLod == 1 ? .08f : 0;
            soleMeshStep = Mathf.Max(soleMeshStep, minStep);
            trailMeshStep = Mathf.Max(trailMeshStep, minStep);
            var cache = tile.bootCache;

            bool rebuild = cache == null || Mathf.Abs(cache.soleStep - soleMeshStep) > .1f * cache.soleStep
                || Mathf.Abs(cache.trailStep - trailMeshStep) > .1f * cache.trailStep;
            if (cache == null)
            {
                cache = bootCaches[nextBootCache] ??= new BootMeshCache();
                nextBootCache = (nextBootCache + 1) % bootCaches.Length;
            }
            if (rebuild) cache.Reset(tile, soleMeshStep, trailMeshStep);
            soleMeshStep = cache.soleStep;
            trailMeshStep = cache.trailStep;
            var indices = cache.indices;
            var basis = cache.basis;
            float ox=tile.x*TileSize,oz=tile.z*TileSize;
            int Block(float coord)=>Mathf.Clamp(Mathf.FloorToInt(coord*BootBlocks/TileSize),0,BootBlocks-1);
            int Emit(BootVertex v)
            {
                if (cache.vertices.TryGetValue(v.p,out int index)) return index;
                index = basis.Count;
                cache.vertices.Add(v.p,index);
                basis.Add(v);
                cache.positions.Add(default);
                cache.shading.Add(default);
                cache.tint.Add(default);
                return index;
            }
            void Deform(int index, BootVertex v)
            {
                float x=v.p.x+ox,z=v.p.z+oz;
                float d=BootDepth(x,z);
                float ground=VisualBaseHeight(x,z);
                float top=tile.baseY+snowHeight+v.p.y;
                float wear = CounterWeight(patches,x,z);
                float packed = CounterSink(wear,top-ground);
                if (packed > 0)
                {
                    v.color.r = Mathf.Max(v.color.r, wear * .8f);
                    v.n += new Vector3(CounterWeight(patches,x+.04f,z)-CounterWeight(patches,x-.04f,z),0,
                        CounterWeight(patches,x,z+.04f)-CounterWeight(patches,x,z-.04f)) * (CounterSink(1,top-ground)/.08f);
                }
                float groove=GrooveSink(top,x,z);
                if (packed > 0) groove = Mathf.Max(packed, groove);
                if(groove!=0)
                {
                    v.p.y-=groove;
                    var slope=new Vector3(GrooveSink(top,x+GrooveStep,z)-GrooveSink(top,x-GrooveStep,z),0,
                        GrooveSink(top,x,z+GrooveStep)-GrooveSink(top,x,z-GrooveStep))/(2*GrooveStep);
                    v.n+=Vector3.ClampMagnitude(slope,1.6f);
                    top-=groove;
                }
                if(network!=null && top-ground<.025f)
                {
                    // Loose powder feathers outward about two centimetres beyond the pressure contour.
                    const float radius=2f*BootStep;
                    float blurred=.36f*d+.16f*(BootDepth(x-radius,z)+BootDepth(x+radius,z)
                        +BootDepth(x,z-radius)+BootDepth(x,z+radius));
                    float dust=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(Residual,.025f,top-ground));
                    v.color.b=dust*Mathf.Clamp01(blurred/(.02f*Mathf.Min(DepthScale,1f)));
                }
                if(d>0)
                {
                    // A boot presses the light cover on cleared paths about one centimetre.
                    float layer = UndisturbedDepthAt(x,z);
                    if (network != null && layer < .05f) d *= .5f;
                    float soleFloor=ground+layer-groove-d;
                    float sink=Mathf.Min(Mathf.Clamp(top-soleFloor,0,d),Mathf.Max(0,top-ground-Residual));
                    v.p.y-=sink;
                    if(sink>.00001f)
                    {
                        v.n+=new Vector3(BootDepth(x+BootStep,z)-BootDepth(x-BootStep,z),0,BootDepth(x,z+BootStep)-BootDepth(x,z-BootStep))/(2*BootStep);
                        v.color.r=Mathf.Max(v.color.r,d/MaximumDepth);
                    }
                }
                cache.positions[index] = v.p;
                cache.shading[index] = v.n.normalized;
                cache.tint[index] = v.color;
            }
            void Triangle(BootVertex a,BootVertex b,BootVertex c,int replace = -1)
            {
                var lo=Vector3.Min(a.p,Vector3.Min(b.p,c.p));var hi=Vector3.Max(a.p,Vector3.Max(b.p,c.p));
                bool split=false;
                float span=Mathf.Max(hi.x-lo.x,hi.z-lo.z);
                if (patches != null && span > trailMeshStep)
                    foreach (var patch in patches)
                        if (lo.x+ox < patch.center.x+CounterRadius && hi.x+ox > patch.center.x-CounterRadius &&
                            lo.z+oz < patch.center.y+CounterRadius && hi.z+oz > patch.center.y-CounterRadius) { split=true; break; }
                if(!split && tile.bootBlocks != null && span>soleMeshStep)
                {
                    for(int j=Block(lo.z);j<=Block(hi.z)&&!split;j++)
                    for(int i=Block(lo.x);i<=Block(hi.x);i++)
                        if(tile.bootBlocks[i,j]==2 || (tile.bootBlocks[i,j]==1 && span>trailMeshStep)) { split=true;break; }
                }
                if(split)
                {
                    // Bisect the longest edge. The interpolated base stays on the original road triangle.
                    float ab=(b.p-a.p).sqrMagnitude,bc=(c.p-b.p).sqrMagnitude,ca=(a.p-c.p).sqrMagnitude;
                    if(bc>ab && bc>=ca) { var t=a;a=b;b=c;c=t; }
                    else if(ca>ab && ca>bc) { var t=c;c=b;b=a;a=t; }
                    var m=BootVertex.Mid(a,b);
                    // Reuse the parent triangle's slot for its first child.
                    Triangle(a,m,c,replace);
                    Triangle(m,b,c);
                    return;
                }
                if (span > soleMeshStep) cache.coarseTriangles.Add(replace < 0 ? indices.Count : replace);
                if (replace < 0)
                {
                    indices.Add(Emit(a)); indices.Add(Emit(b)); indices.Add(Emit(c));
                }
                else
                {
                    indices[replace] = Emit(a);
                    indices[replace+1] = Emit(b);
                    indices[replace+2] = Emit(c);
                }
            }
            int previousCount = basis.Count;
            int previousIndices = indices.Count;
            if (rebuild)
            {
                source.GetVertices(sourceVertices);source.GetNormals(sourceNormals);
                source.GetColors(sourceColors);source.GetTriangles(sourceIndices,0);
                BootVertex Read(int i)=>new BootVertex{p=sourceVertices[i],n=sourceNormals[i],color=sourceColors.Count>i?sourceColors[i]:Color.black};
                for(int i=0;i<sourceIndices.Count;i+=3) Triangle(Read(sourceIndices[i]),Read(sourceIndices[i+1]),Read(sourceIndices[i+2]));
            }
            else if (cache.refine)
            {
                // Marks can only increase resolution. Finished sole triangles never split again.
                pendingTriangles.Clear();
                pendingTriangles.AddRange(cache.coarseTriangles);
                cache.coarseTriangles.Clear();
                foreach (int i in pendingTriangles)
                    Triangle(basis[indices[i]], basis[indices[i+1]], basis[indices[i+2]], i);
            }
            for (int i = 0; i < basis.Count; i++)
            {
                var v = basis[i];
                if (i >= previousCount || cache.changed[Block(v.p.z) * BootBlocks + Block(v.p.x)])
                    Deform(i, v);
            }
            cache.refine = false;
            System.Array.Clear(cache.changed, 0, cache.changed.Length);
            if(!tile.bootMesh) {tile.bootMesh=new Mesh{name="Snow with boot impressions"};tile.bootMesh.MarkDynamic();}
            var mesh = tile.bootMesh;
            bool topologyChanged = rebuild || indices.Count != previousIndices;
            if (topologyChanged)
            {
                mesh.Clear();
                mesh.indexFormat = basis.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            }
            mesh.SetVertices(cache.positions);
            mesh.SetNormals(cache.shading);
            mesh.SetColors(cache.tint);
            if (topologyChanged) mesh.SetTriangles(indices,0);
            tile.filter.sharedMesh=mesh;
        }
    }
}
