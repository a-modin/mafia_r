using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // R stores distance to the nearest street centre. GB stores its tangent for tread detail.
    // A shared field lets intersecting strips form one surface even as wheel stamps replace tiles.
    internal sealed partial class SnowRoadNetwork
    {
        // Cleared parking surface, connected to the south end of the courtyard street.
        internal static readonly Rect PracticeLot = new Rect(-299, -157, 600, 50);
        internal static Vector2 PracticeLotEntrance => new Vector2(11, PracticeLot.yMax - 2);
        internal const int HalfWidth=350, HalfHeight=205;
        internal const float Texel=.3125f;
        const float Reach=7;
        const float TileSize=5f;
        const int Width=(int)(2*HalfWidth/Texel), Height=(int)(2*HalfHeight/Texel);
        internal static readonly Vector4 FieldMapping = new Vector4(HalfWidth, HalfHeight, 1f/(2*HalfWidth), 1f/(2*HalfHeight));
        const float TrafficLaneOffset=2.05f;
        readonly Color32[] pixels=new Color32[Width*Height];
        readonly HashSet<Vector2Int> roadTiles=new HashSet<Vector2Int>();
        readonly HashSet<Vector2Int> surfaceTiles=new HashSet<Vector2Int>();
        public readonly Texture2D field, oldTracks, ringTracks;
        readonly bool[,] wornStreets, wornRing;
        const int WearBlock = 8;
        const float TrackTexelsPerMetre=14f;
        public readonly Vector4 trackMapping;
        readonly List<(List<Vector2> path,bool closed,float lane,int seed)> passes=new();
        Color32[] wear;
        int trackWidth,trackHeight;
        Vector2 trackOrigin;
        public bool OverlapsTile(int x,int z) => roadTiles.Contains(new Vector2Int(x,z));
        public bool OverlapsSurfaceTile(int x,int z) => surfaceTiles.Contains(new Vector2Int(x,z));

        // Signed distance from the road edge, in metres. Shared with the street editor.
        internal static float BankLayer(float wx, float wz, float distance)
        {
            float pile=Mathf.PerlinNoise(wx*.39f+81,wz*.39f+91);
            float chips=Mathf.PerlinNoise(wx*3.6f+35,wz*3.6f+45);
            float mound=Mathf.PerlinNoise(wx*.18f+47,wz*.18f+12);
            float clumps=Mathf.PerlinNoise(wx*1.55f+23,wz*1.55f+56);
            float edge=distance+(pile-.5f)*1.12f+(chips-.5f)*.32f;
            float shoulder=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.36f,.28f,edge));
            // Windrows have staggered crests and an apron of loose snow behind them.
            float crest=.27f+.58f*mound;
            float ridge=Mathf.SmoothStep(0,1,Mathf.Clamp01(1-Mathf.Abs(edge-crest)/(.67f+.77f*pile)));
            float apron=Mathf.Exp(-3.2f*(edge-1.12f)*(edge-1.12f));
            float outerFade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(5.65f,6.75f,distance+4.65f));
            return shoulder*(1+outerFade*(ridge*(.32f+1.52f*mound)*(.77f+.44f*clumps)
                +apron*(.14f+.30f*clumps)));
        }

        // Broad wind drifts sampled on a 2.5 m lattice. Physics and the sparse
        // off-road mesh interpolate the same two triangles in each cell.
        const int DriftColumns=2*HalfWidth*2/5, DriftRows=2*HalfHeight*2/5;
        readonly float[,] drift=new float[DriftColumns+1,DriftRows+1];
        float DriftAt(float x,float z)
        {
            float u=Mathf.Clamp((x+HalfWidth)*.4f,0,DriftColumns);
            float v=Mathf.Clamp((z+HalfHeight)*.4f,0,DriftRows);
            int i=Mathf.Min((int)u,DriftColumns-1),j=Mathf.Min((int)v,DriftRows-1);
            float a=u-i,b=v-j;
            if(a+b<=1)
                return drift[i,j]*(1-a-b)+drift[i+1,j]*a+drift[i,j+1]*b;
            return drift[i+1,j+1]*(a+b-1)+drift[i+1,j]*(1-b)+drift[i,j+1]*(1-a);
        }

        public SnowRoadNetwork(IReadOnlyList<GroundEdit> edits = null, float snowDepth = DeformableSnow.DefaultSnowHeight - DeformableSnow.Residual)
        {
            for(int z=0;z<=DriftRows;z++) for(int x=0;x<=DriftColumns;x++)
            {
                float wx=x*2.5f-HalfWidth,wz=z*2.5f-HalfHeight;
                float bend=Mathf.PerlinNoise(wx*.046f+51,wz*.046f+13);
                float phase=wx*.39f+wz*.23f+5f*bend;
                drift[x,z]=1f+.62f*Mathf.Sin(phase)+.14f*Mathf.Sin(wz*.48f-wx*.11f);
            }
            for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(255,128,255,255);
            // The northern circuit runs west at z=94, with its centre one lane to the south.
            var south=new Vector2(5.5f,-94);
            var north=new Vector2(south.x,94f-TrafficLaneOffset);
            Segment(south,north);
            Segment(south, PracticeLotEntrance);
            ClearPracticeLot();
            var ring=RingRoad.Centreline;
            for(int i=0;i<ring.Length;i++)
                Segment(ring[i],ring[(i+1)%ring.Length],RingRoad.RoadHalfWidth);
            Segment(north,new Vector2(RingRoad.NorthExitX,RingRoad.HalfLength));
            foreach(int side in new[]{-1,1})
                Segment(new Vector2(side<0 ? PracticeLot.xMin+2 : PracticeLot.xMax-2,RingRoad.LotExitZ),
                    new Vector2(side*RingRoad.HalfWidth,RingRoad.LotExitZ));
            for(int turn=-1;turn<=1;turn+=2)
            {
                const float radius=5;
                var approach=north-Vector2.up*radius;
                var path=new List<Vector2>{south,approach};
                for(int k=1;k<=12;k++)
                {
                    float angle=k*Mathf.PI/24;
                    path.Add(approach+new Vector2(turn*radius*(1-Mathf.Cos(angle)),radius*Mathf.Sin(angle)));
                }
                path.Add(north+Vector2.right*(turn*13));
                passes.Add((path,false,-turn*2,turn>0 ? 11 : 33));
            }
            RoundedLoop(5.5f,41,-60,8,7);
            var seen=new HashSet<(Vector3,Vector3)>();
            var drivers = Object.FindObjectsByType<TrafficDriver>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            // Equal-strength stamps keep the first tread. Keep route order stable across loads.
            System.Array.Sort(drivers, CompareRoutes);
            foreach(var car in drivers)
            {
                var route=car.waypoints;
                if(route==null || route.Length<2) continue;
                if(route.Length>=3 && !seen.Contains((route[0],route[1])))
                {
                    var path=new List<Vector2>();
                    for(int i=0;i<route.Length;i++)
                    {
                        Vector2 At(int j) { var v=route[(j+route.Length)%route.Length]; return new Vector2(v.x,v.z); }
                        var prev=At(i-1); var point=At(i); var next=At(i+1);
                        float cut=Mathf.Min(4f,.42f*Mathf.Min(Vector2.Distance(prev,point),Vector2.Distance(next,point)));
                        var entry=Vector2.MoveTowards(point,prev,cut); var exit=Vector2.MoveTowards(point,next,cut);
                        for(int k=0;k<=8;k++)
                        {
                            float t=k/8f;
                            path.Add(Vector2.Lerp(Vector2.Lerp(entry,point,t),Vector2.Lerp(point,exit,t),t));
                        }
                    }
                    passes.Add((path,true,0,57));
                    // Waypoints run through the driven lane. From the reversed path,
                    // the oncoming lane lies two lane offsets to the right.
                    var oncoming=new List<Vector2>(path);
                    oncoming.Reverse();
                    passes.Add((oncoming,true,-2*TrafficLaneOffset,83));
                }
                for(int i=0;i<route.Length;i++)
                {
                    var a=route[i]; var b=route[(i+1)%route.Length];
                    if(!seen.Add((a,b))) continue;
                    var from=new Vector2(a.x,a.z); var to=new Vector2(b.x,b.z);
                    // The route is a lane centre, 2.05 m to the right of the street centre.
                    var dir=(to-from).normalized;
                    var offset=new Vector2(-dir.y,dir.x)*TrafficLaneOffset;
                    Segment(from+offset,to+offset);
                }
            }
            var atmosphere=Object.FindFirstObjectByType<WorldAtmosphere>();
            ClearEntranceWalkways(atmosphere ? atmosphere.ConfiguredHouseCount : CourtyardHouseLayout.DefaultHouseCount);
            // Alpha is the common height field for both the rendered surface and wheel suspension.
            for(int z=0;z<Height;z++) for(int x=0;x<Width;x++)
            {
                int i=z*Width+x;
                if(pixels[i].r==255) { pixels[i].a=64; continue; }
                float wx=(x+.5f)*Texel-HalfWidth,wz=(z+.5f)*Texel-HalfHeight;
                // Keep the same mesh resolution and material through the bilinear
                // height field's border and the samples used for its normals.
                const float margin=2*Texel;
                int left=Mathf.FloorToInt((wx-margin)/TileSize), right=Mathf.FloorToInt((wx+margin)/TileSize);
                int bottom=Mathf.FloorToInt((wz-margin)/TileSize), top=Mathf.FloorToInt((wz+margin)/TileSize);
                for(int tz=bottom;tz<=top;tz++)
                for(int tx=left;tx<=right;tx++) surfaceTiles.Add(new Vector2Int(tx,tz));
                float height=BankLayer(wx,wz,pixels[i].r*Reach/255-4.65f);
                // A cleared pedestrian path retains a little powder for boot impressions.
                if (pixels[i].a == 0) height = Mathf.Max(height, 3f / 64f);
                pixels[i].a=(byte)Mathf.Clamp(Mathf.RoundToInt(height*64),0,255);
            }
            var playground = GameObject.Find(CourtyardHouseLayout.PlaygroundName);
            if (playground) PackPlaygroundSnow(playground.transform.position);
            var lo=south; var hi=south;
            foreach(var run in passes) foreach(var point in run.path)
            {
                var margin=Vector2.one*Mathf.Abs(run.lane);
                lo=Vector2.Min(lo,point-margin); hi=Vector2.Max(hi,point+margin);
            }
            trackOrigin=lo-Vector2.one*6;
            var span=hi+Vector2.one*6-trackOrigin;
            trackWidth=Mathf.CeilToInt(span.x*TrackTexelsPerMetre);
            trackHeight=Mathf.CeilToInt(span.y*TrackTexelsPerMetre);
            trackMapping=new Vector4(trackOrigin.x,trackOrigin.y,TrackTexelsPerMetre/trackWidth,TrackTexelsPerMetre/trackHeight);
            wear=new Color32[trackWidth*trackHeight];
            LoadStreetTracks();
            passes.Clear();
            oldTracks=new Texture2D(trackWidth,trackHeight,TextureFormat.RGBA32,true,true)
                {name="Past wheel paths",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            wornStreets = WornLanes(wear, trackWidth, trackHeight);
            oldTracks.SetPixelData(wear,0); oldTracks.Apply(true,true); wear=null;
            ringTracks=RingRoad.BuildTrafficTracks(out wornRing);
            // These channels are reserved for authored asphalt and snow overrides.
            for (int i = 0; i < pixels.Length; i++) { pixels[i].g = 0; pixels[i].b = 0; }
            ApplyEdits(edits, snowDepth: snowDepth);
            field=new Texture2D(Width,Height,TextureFormat.RGBA32,false,true)
                {name="Courtyard and traffic road distances",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            field.SetPixels32(pixels); field.Apply(false,false);
        }

        void RoundedLoop(float left,float right,float bottom,float top,float r)
        {
            var corners=new[]{new Vector2(right-r,top-r),new Vector2(left+r,top-r),
                new Vector2(left+r,bottom+r),new Vector2(right-r,bottom+r)};
            var loop=new List<Vector2>();
            Vector2 first=default, previous=default;
            for(int c=0;c<4;c++) for(int i=0;i<=8;i++)
            {
                float angle=(c+i/8f)*Mathf.PI*.5f;
                var next=corners[c]+r*new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                if(c==0 && i==0) first=next; else Segment(previous,next);
                loop.Add(next); previous=next;
            }
            Segment(previous,first);
            passes.Add((loop,true,-2,21)); passes.Add((loop,true,2,45));
        }

        // Both wheels follow the same continuous vehicle path through every junction.
        // Composite each pass independently so a crossing cannot redirect an existing rut.
        void Trace(List<Vector2> path,bool closed,float lane,int seed)
        {
            for(int pass=0;pass<6;pass++)
            {
                float phase=seed+pass*31;
                int tread=(seed+pass)%3;
                float halfGauge=.64f+.025f*((seed+pass*3)%7);
                float travelled=phase;
                for(int i=0;i<(closed?path.Count:path.Count-1);i++)
                {
                    int j=(i+1)%path.Count;
                    var a=path[i]; var b=path[j]; var dir=(b-a).normalized;
                    if(dir.sqrMagnitude<.5f) continue;
                    Vector2 Heading(int k)
                    {
                        if(!closed && (k==0 || k==path.Count-1)) return dir;
                        var before=path[(k+path.Count-1)%path.Count]; var after=path[(k+1)%path.Count];
                        return ((path[k]-before).normalized+(after-path[k]).normalized).normalized;
                    }
                    var start=Heading(i); var end=Heading(j);
                    int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)/.05f));
                    for(int k=0;k<=steps;k++)
                    {
                        float t=k/(float)steps; var p=Vector2.Lerp(a,b,t);
                        var heading=Vector2.Lerp(start,end,t).normalized;
                        var side=new Vector2(-heading.y,heading.x);
                        float drift=TrafficWander(p,phase);
                        var centre=p+side*(lane+(pass-2.5f)*.38f+drift);
                        float opacity=(.99f-.085f*((pass*5)%6))*(.65f+.35f*Mathf.PerlinNoise(p.x*.53f+phase,p.y*.53f+9));
                        float along=travelled+Vector2.Distance(a,p);
                        StampWear(centre-side*halfGauge,opacity,along,heading,tread);
                        StampWear(centre+side*halfGauge,opacity,along+.32f,heading,tread);
                    }
                    travelled+=Vector2.Distance(a,b);
                }
            }
        }
        internal static float TrafficWander(Vector2 p,float phase) =>
            (Mathf.PerlinNoise(p.x*.095f+phase,p.y*.095f+67)-.5f)*1.15f
            +(Mathf.PerlinNoise(p.x*.031f+19,p.y*.031f+phase)-.5f)*1.05f;

        void StampWear(Vector2 p,float opacity,float along,Vector2 heading,int tread)
        {
            const float scale=TrackTexelsPerMetre;
            float u=(p.x-trackOrigin.x)*scale-.5f,v=(p.y-trackOrigin.y)*scale-.5f;
            int ix=Mathf.FloorToInt(u),iz=Mathf.FloorToInt(v);
            for(int z=Mathf.Max(0,iz-2);z<=Mathf.Min(trackHeight-1,iz+3);z++)
                for(int x=Mathf.Max(0,ix-2);x<=Mathf.Min(trackWidth-1,ix+3);x++)
                {
                    float r=Mathf.Sqrt((x-u)*(x-u)+(z-v)*(z-v))/scale;
                    byte value=(byte)Mathf.RoundToInt(255*opacity*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.065f,.18f,r))));
                    int index=z*trackWidth+x;
                    if(value<=wear[index].r) continue;
                    var delta=new Vector2(x-u,z-v)/scale;
                    float angle=(along+Vector2.Dot(delta,heading))*(2*Mathf.PI/1.6f);
                    float lateral=delta.y*heading.x-delta.x*heading.y;
                    wear[index]=new Color32(value,(byte)Mathf.RoundToInt(value*(.5f+.5f*Mathf.Cos(angle))),
                        (byte)Mathf.RoundToInt(value*(.5f+.5f*Mathf.Sin(angle))),
                        (byte)Mathf.RoundToInt(value*(tread+.15f+.7f*Mathf.Clamp01(.5f+lateral/.36f))/3f));
                }
        }

        void ClearPracticeLot()
        {
            // Encode the distance to the rectangle so rendering and wheel support share its banks.
            var lot = PracticeLot;
            const float roadRadius = 4.65f;
            for (int z = Row(lot.yMin - Reach); z <= Row(lot.yMax + Reach); z++)
            for (int x = Column(lot.xMin - Reach); x <= Column(lot.xMax + Reach); x++)
            {
                float wx = (x + .5f) * Texel - HalfWidth;
                float wz = (z + .5f) * Texel - HalfHeight;
                float dx = wx - Mathf.Clamp(wx, lot.xMin + roadRadius, lot.xMax - roadRadius);
                float dz = wz - Mathf.Clamp(wz, lot.yMin + roadRadius, lot.yMax - roadRadius);
                int distance = Mathf.RoundToInt(Mathf.Sqrt(dx * dx + dz * dz) * 255 / Reach);
                int index = z * Width + x;
                if (distance >= pixels[index].r) continue;
                pixels[index] = new Color32((byte)distance, 255, 128, 255);
                roadTiles.Add(new Vector2Int(Mathf.FloorToInt(wx / TileSize), Mathf.FloorToInt(wz / TileSize)));
            }
        }

        void Segment(Vector2 a,Vector2 b,float halfWidth=RingRoad.StreetHalfWidth)
        {
            var delta=b-a;
            float length=delta.magnitude;
            if(length<.001f) return;
            roadSegments.Add(new RoadSegment(a, b, halfWidth));
            var tangent=delta/length;
            float extra=halfWidth-RingRoad.StreetHalfWidth;
            var margin=Vector2.one*(Reach+extra);
            var lo=Vector2.Min(a,b)-margin;
            var hi=Vector2.Max(a,b)+margin;
            for(int z=Mathf.Max(0,Row(lo.y));z<=Mathf.Min(Height-1,Row(hi.y));z++)
            for(int x=Mathf.Max(0,Column(lo.x));x<=Mathf.Min(Width-1,Column(hi.x));x++)
            {
                var world=new Vector2((x+.5f)*Texel-HalfWidth,(z+.5f)*Texel-HalfHeight);
                var d=world-a;
                float distance=(d-tangent*Mathf.Clamp(Vector2.Dot(d,tangent),0,length)).magnitude;
                int encoded=Mathf.RoundToInt(Mathf.Max(0,distance-extra)*255/Reach), index=z*Width+x;
                if(encoded>=pixels[index].r) continue;
                pixels[index]=new Color32((byte)encoded,(byte)Mathf.RoundToInt((tangent.x+1)*127.5f),
                    (byte)Mathf.RoundToInt((tangent.y+1)*127.5f),255);
                roadTiles.Add(new Vector2Int(Mathf.FloorToInt(world.x/TileSize),Mathf.FloorToInt(world.y/TileSize)));
            }
        }

        void PackPlaygroundSnow(Vector3 center)
        {
            // The well-trodden area under the props keeps only a dusting of snow.
            const float feather = 2f;
            var halfSize = new Vector2(4f, 7.5f);
            var extent = halfSize + Vector2.one * feather;
            for (int z = Row(center.z - extent.y); z <= Row(center.z + extent.y); z++)
            for (int x = Column(center.x - extent.x); x <= Column(center.x + extent.x); x++)
            {
                float wx = (x + .5f) * Texel - HalfWidth;
                float wz = (z + .5f) * Texel - HalfHeight;
                float edge = Mathf.Max(Mathf.Abs(wx - center.x) - halfSize.x, Mathf.Abs(wz - center.z) - halfSize.y);
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / feather));
                int index = z * Width + x;
                byte depth = pixels[index].a;
                pixels[index].a = (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Min(depth, 2), depth, blend));

                const float margin = 2f * Texel;
                for (int tz = Mathf.FloorToInt((wz - margin) / TileSize); tz <= Mathf.FloorToInt((wz + margin) / TileSize); tz++)
                for (int tx = Mathf.FloorToInt((wx - margin) / TileSize); tx <= Mathf.FloorToInt((wx + margin) / TileSize); tx++)
                    surfaceTiles.Add(new Vector2Int(tx, tz));
            }
        }

        void ClearEntranceWalkways(int houseCount)
        {
            for (int houseIndex = 0; houseIndex < Mathf.Min(houseCount, CourtyardHouseLayout.Houses.Length); houseIndex++)
            {
                var house = CourtyardHouseLayout.Houses[houseIndex];
                if (!house.roadX.HasValue) continue;
                float roadside = house.roadX.Value + Mathf.Sign(house.position.x - house.roadX.Value)
                    * (RingRoad.StreetHalfWidth + .75f);
                // The existing two-metre feather forms the snowbank outside the pedestrian strip.
                ClearWalkway(new Vector2(roadside, house.position.z - 28f),
                    new Vector2(roadside, house.position.z + 28f), .35f);
                var rotation = Quaternion.Euler(0, house.yaw, 0);
                for (int entrance = 0; entrance < 4; entrance++)
                {
                    float doorX = (1 + entrance * 4 - 7.5f) * 3.5f;
                    var start = house.position + rotation * new Vector3(doorX, 0, -6.65f);
                    var end = new Vector2(house.roadX.Value, start.z);
                    ClearWalkway(new Vector2(start.x, start.z), end, 1.18f);
                    var bench = house.position + rotation * CourtyardHouseLayout.BenchPosition(doorX);
                    ClearWalkway(new Vector2(start.x, start.z), new Vector2(bench.x, bench.z), 1.35f);
                }
            }
        }

        void ClearWalkway(Vector2 a, Vector2 b, float halfWidth)
        {
            var segment = b - a;
            float length2 = segment.sqrMagnitude;
            if (length2 < .01f) return;
            var margin = Vector2.one * (halfWidth + 2.2f);
            var lo = Vector2.Min(a, b) - margin;
            var hi = Vector2.Max(a, b) + margin;
            for (int z = Mathf.Max(0, Row(lo.y)); z <= Mathf.Min(Height - 1, Row(hi.y)); z++)
            for (int x = Mathf.Max(0, Column(lo.x)); x <= Mathf.Min(Width - 1, Column(hi.x)); x++)
            {
                var point = new Vector2((x + .5f) * Texel - HalfWidth, (z + .5f) * Texel - HalfHeight);
                float t = Vector2.Dot(point - a, segment) / length2;
                if (t > 1f) continue; // A straight junction at the street.
                t = Mathf.Max(0f, t);
                float distance = Vector2.Distance(point, a + t * segment);
                float encoded = distance < halfWidth ? 0 : (distance - halfWidth) * 255f / 2f;
                int index = z * Width + x;
                if (encoded >= pixels[index].r) continue;
                pixels[index] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(encoded), 0, 255), 128, 255, 0);
                roadTiles.Add(new Vector2Int(Mathf.FloorToInt(point.x / TileSize), Mathf.FloorToInt(point.y / TileSize)));
            }
        }
        static int Column(float x)=>Mathf.FloorToInt((x+HalfWidth)/Texel);
        static int Row(float z)=>Mathf.FloorToInt((z+HalfHeight)/Texel);

        public bool OnCarriageway(float x,float z)
        {
            int col=Column(x),row=Row(z);
            return (uint)col<Width && (uint)row<Height && pixels[row*Width+col].r*(Reach/255f)<4.65f;
        }

        // DeformableSnow.shader uses mip 3 of the old tyre tracks for traffic wear.
        // Keep only a coarse mask before discarding both full-resolution CPU textures.
        internal static bool[,] WornLanes(Color32[] tracks, int width, int height)
        {
            var lanes = new bool[height / WearBlock, width / WearBlock];
            for (int z = 0; z < height / WearBlock; z++)
            for (int x = 0; x < width / WearBlock; x++)
            {
                int total = 0;
                for (int j = 0; j < WearBlock; j++)
                for (int i = 0; i < WearBlock; i++)
                    total += tracks[(z * WearBlock + j) * width + x * WearBlock + i].r;
                lanes[z, x] = total > .24f * 255f * WearBlock * WearBlock;
            }
            return lanes;
        }

        internal bool DirtyAt(float x, float z)
        {
            int col = Column(x), row = Row(z);
            if ((uint)col >= Width || (uint)row >= Height) return false;
            int index = row * Width + col;
            var surface = pixels[index];
            // The lot and freshly packed streets can look white even at residual depth.
            // The blue channel exposes paving only where the snow has been cleared.
            if (gradedHeights != null && gradedHeights[index] < 0f) return false;
            if (surface.b > 127 && surface.a < 6) return true;
            if (footpathPixels != null && footpathPixels[index].wear > 175) return true;
            if (surface.a >= 36 || surface.r * (Reach / 255f) >= 4.65f) return false;
            if (surface.g > 127 && authoredRoadPixels != null)
            {
                var track = authoredRoadPixels[index];
                float halfWidth = track.a * (20f / 255f);
                float lane = Mathf.Clamp(halfWidth * .46f, .75f, 2.25f);
                float across = Mathf.Abs(track.r * (26f / 255f) - 13f);
                if (Mathf.Abs(Mathf.Abs(across - lane) - Mathf.Min(.68f, halfWidth * .38f)) < .68f)
                    return true;
            }

            // Match the straight and curved sections of the shader's unrolled ring.
            const float radius = RingRoad.TurnRadius;
            const float straightX = RingRoad.HalfWidth - radius, straightZ = RingRoad.HalfLength - radius;
            float dx = Mathf.Abs(x) - straightX, dz = Mathf.Abs(z) - straightZ;
            var arc = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dz, 0f));
            float offset = arc.magnitude + Mathf.Min(Mathf.Max(dx, dz), 0f) - radius;
            if (Mathf.Abs(offset) < RingRoad.RoadHalfWidth)
            {
                const float quarter = straightX + straightZ + radius * Mathf.PI * .5f;
                float station = straightZ + Mathf.Min(dz, 0f) - Mathf.Min(dx, 0f) + radius * Mathf.Atan2(arc.y, arc.x);
                if (x < 0f) station = 2f * quarter - station;
                if (z < 0f) station = 4f * quarter - station;
                int along = (int)(station / (4f * quarter) * wornRing.GetLength(1)) % wornRing.GetLength(1);
                int across = (int)((.5f + .5f * offset / RingRoad.RoadHalfWidth) * wornRing.GetLength(0));
                return wornRing[Mathf.Min(across, wornRing.GetLength(0) - 1), along];
            }
            int u = Mathf.FloorToInt((x - trackOrigin.x) * (TrackTexelsPerMetre / WearBlock));
            int v = Mathf.FloorToInt((z - trackOrigin.y) * (TrackTexelsPerMetre / WearBlock));
            return (uint)u < wornStreets.GetLength(1) && (uint)v < wornStreets.GetLength(0) && wornStreets[v, u];
        }

        public float LayerAt(float x,float z) => HeightAt(x,z,false);
        public float SupportAt(float x,float z) => HeightAt(x,z,true);
        internal float RenderLayerAt(float x, float z) => HeightAt(x, z, false, render: true);

        float HeightAt(float x,float z,bool collision,bool render = false)
        {
            float u=(x+HalfWidth)/Texel-.5f,v=(z+HalfHeight)/Texel-.5f;
            int ix=Mathf.Clamp(Mathf.FloorToInt(u),0,Width-2),iz=Mathf.Clamp(Mathf.FloorToInt(v),0,Height-2);
            int i=iz*Width+ix;
            float drift = DriftAt(x,z);
            float Sample(int index)
            {
                float graded = gradedHeights == null ? 0f : gradedHeights[index];
                if (graded != 0f)
                {
                    // Keep the visual snow skin clear of the asphalt at world height zero.
                    float height = DecodeGradedHeight(graded);
                    if (render) height = Mathf.Max(height, .01f);
                    float layer = (height - DeformableSnow.Residual) / snowDepthMetres;
                    return collision ? Mathf.Max(0f, layer) : layer;
                }
                Color32 p = pixels[index];
                float layerScale = collision ? Support(p) : p.a / 64f;
                if (apronCoverage.Count != 0 && apronCoverage.ContainsKey(index))
                    layerScale *= p.b / 255f; // Bare by default; keep snow added with the brush.
                return layerScale * drift;
            }
            float a=Sample(i),b=Sample(i+1);
            float c=Sample(i+Width),d=Sample(i+Width+1);
            float result=Mathf.Lerp(Mathf.Lerp(a,b,u-ix),Mathf.Lerp(c,d,u-ix),v-iz);
            if (!render || footpathPixels == null || result <= 0f) return result;
            // A low ridge of displaced powder. Sample after interpolation so even a narrow
            // shoulder has a crest between texels. Keep the walking surface smooth.
            var tl=footpathPixels[i];
            var tr=footpathPixels[i+1];
            var bl=footpathPixels[i+Width];
            var br=footpathPixels[i+Width+1];
            float SamplePath(float a,float b,float c,float d) =>
                Mathf.Lerp(Mathf.Lerp(a,b,u-ix),Mathf.Lerp(c,d,u-ix),v-iz)/255f;
            float profile=SamplePath(tl.profile,tr.profile,bl.profile,br.profile);
            if (profile <= 0f || profile >= .48f) return result;
            float strength=SamplePath(tl.wear,tr.wear,bl.wear,br.wear)/profile;
            float ridge=Ease(0f,.14f,profile)*(1f-Ease(.14f,.48f,profile))*strength;
            return result+Mathf.Min(result,.85f)*ridge*(.035f+.16f*Mathf.PerlinNoise(x*2f,z*2f));
        }

        // Outside the bank, blend back down to the district's original collision plane.
        static float Support(Color32 p) => p.a / 64f * Mathf.Max(p.b / 255f,
            1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(6, 7, p.r * Reach / 255)));

        public Mesh MakeShoulder(int tx,int tz)
        {
            const int n=16;
            var verts=new Vector3[(n+1)*(n+1)];
            var indices=new List<int>();
            for(int z=0;z<=n;z++) for(int x=0;x<=n;x++)
            {
                float wx=tx*5+x*5f/n,wz=tz*5+z*5f/n;
                int i=z*(n+1)+x;
                verts[i]=new Vector3(wx,SupportAt(wx,wz),wz);
                if(x==0 || z==0) continue;
                int j=i-n-2;
                if(verts[i].y+verts[j].y+verts[j+1].y+verts[i-1].y<.001f) continue;
                indices.Add(j); indices.Add(i-1); indices.Add(j+1);
                indices.Add(j+1); indices.Add(i-1); indices.Add(i);
            }
            if(indices.Count==0) return null;
            return new Mesh{name="Wheel contact on packed snow",vertices=verts,triangles=indices.ToArray()};
        }

        // Merge contiguous level cells, keeping the original samples across banks and steps.
        public Mesh MakeSurface(int tx,int tz,float size,float baseY,bool road,bool patchBoundary,System.Func<float,float,float> ground,
            out Vector2[] roadHeights,out Vector4[] roadSlopes)
        {
            roadHeights=null;
            roadSlopes=null;
            int cells=road || patchBoundary ? 16 : 2, stride=cells+1;
            float step=size/cells;
            Vector2 Sample(float wx,float wz) => new Vector2(ground(wx,wz)-baseY,RenderLayerAt(wx,wz));
            var heights=new Vector2[stride*stride];
            for(int z=0;z<=cells;z++) for(int x=0;x<=cells;x++)
            {
                float wx=tx*size+x*step,wz=tz*size+z*step;
                heights[z*stride+x]=Sample(wx,wz);
            }
            bool Level(int x,int z,Vector2 height)
            {
                int i=z*stride+x;
                return heights[i].Equals(height) && heights[i+1].Equals(height)
                    && heights[i+stride].Equals(height) && heights[i+stride+1].Equals(height);
            }
            var used=new bool[cells*cells];
            var vertices=new List<Vector3>(); var indices=new List<int>();
            var samples=new List<Vector2>();
            var slopes=new List<Vector4>();
            var corners=new Dictionary<int,int>();
            int Corner(int x,int z)
            {
                int key=z*stride+x;
                if(corners.TryGetValue(key,out int existing)) return existing;
                int index=vertices.Count;
                corners.Add(key,index);
                samples.Add(heights[key]);
                // A slope uses neighbours in world space, including across tile boundaries.
                float wx=tx*size+x*step,wz=tz*size+z*step;
                var dx=(Sample(wx+Texel,wz)-Sample(wx-Texel,wz))/(2*Texel);
                var dz=(Sample(wx,wz+Texel)-Sample(wx,wz-Texel))/(2*Texel);
                slopes.Add(new Vector4(dx.x,dz.x,dx.y,dz.y));
                vertices.Add(new Vector3(x*step,heights[key].x,z*step));
                return index;
            }
            for(int z=0;z<cells;z++) for(int x=0;x<cells;x++)
            {
                if(used[z*cells+x]) continue;
                var level=heights[z*stride+x];
                int w=1,h=1;
                if(Level(x,z,level))
                {
                    while(x+w<cells && !used[z*cells+x+w] && Level(x+w,z,level)) w++;
                    while(z+h<cells)
                    {
                        int k=0;
                        while(k<w && !used[(z+h)*cells+x+k] && Level(x+k,z+h,level)) k++;
                        if(k<w) break;
                        h++;
                    }
                    if(w==cells && h==cells && level.x==0 && level.y==1) return null; // shared quad
                }
                for(int row=z;row<z+h;row++) for(int col=x;col<x+w;col++) used[row*cells+col]=true;
                int a=Corner(x,z), b=Corner(x,z+h), c=Corner(x+w,z), d=Corner(x+w,z+h);
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(c); indices.Add(b); indices.Add(d);
            }
            var mesh=new Mesh {name="Snow surface relief"};
            roadHeights=samples.ToArray();
            roadSlopes=slopes.ToArray();
            mesh.SetVertices(vertices); mesh.SetTriangles(indices,0);
            mesh.colors=new Color[vertices.Count];
            var bounds=mesh.bounds; bounds.Expand(new Vector3(0,6,0)); mesh.bounds=bounds;
            return mesh;
        }
    }
}
