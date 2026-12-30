using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    /// <summary>Visual-only, sparse CPU height field. No colliders or vehicle forces.</summary>
    [DefaultExecutionOrder(200)]
    public sealed partial class DeformableSnow : MonoBehaviour
    {
        public const float Thickness = 0.05f, Residual = 0.004f, Spacing = 1f / 12f;
        public const int Cells = 60;
        const float TileSize = Cells * Spacing;
        public Material material;
        [Tooltip("Clear this material to restore the original courtyard snow on the next Play.")]
        public Material courtyardRoadSnow;
        public bool extendRoads = true;
        // A smaller, flat test area can use the same deformation and tracks as the city.
        [SerializeField, HideInInspector] internal float squareSide;
        SnowRoadNetwork network;
        Material networkMaterial;
        bool restoreRoadAppearance;
        Transform bankColliders;


        public const float MinSnowHeight=0.01f,MaxSnowHeight=1.5f;
        public const float DefaultSnowHeight=0.3f;
        [SerializeField] float snowHeight=DefaultSnowHeight;
        public float SnowHeight => snowHeight;
        float MaximumDepth => snowHeight-Residual;
        // Stored impressions are reference-depth compaction; changing height is reversible.
        float DepthScale => MaximumDepth/(Thickness-Residual);
        public void SetSnowHeight(float metres)
        {
            if(float.IsNaN(metres)||float.IsInfinity(metres)) return;
            metres=Mathf.Clamp(metres,MinSnowHeight,MaxSnowHeight);
            if(Mathf.Abs(metres-snowHeight)<0.00001f) return;
            snowHeight=metres;
            if(!flat) return;
            UpdateBankSupport();
            ClearPloughedSnow();
            if (network != null)
            {
                network.SetTerrainSnowDepth(MaximumDepth);
                if (network.GradedTiles.Count > 0) RebuildEditedTerrain(network.GradedTiles);
            }
            
            var started=System.Diagnostics.Stopwatch.GetTimestamp();
            foreach(var tile in tiles.Values)
            {
                var position=tile.filter.transform.localPosition; position.y=tile.baseY+snowHeight;
                tile.filter.transform.localPosition=position;
                tile.ApplyRoadHeight(MaximumDepth);
                if(tile.profile!=null)
                {
                    tile.minX=tile.minZ=0; tile.maxX=tile.maxZ=Cells;
                    dirty.Add(tile);
                    continue;
                }
                if(!tile.hasTracks || network!=null) continue;
                tile.minX=Mathf.Min(tile.minX,tile.trackMinX); tile.maxX=Mathf.Max(tile.maxX,tile.trackMaxX);
                tile.minZ=Mathf.Min(tile.minZ,tile.trackMinZ); tile.maxZ=Mathf.Max(tile.maxZ,tile.trackMaxZ);
                dirty.Add(tile);
            }
            stampingMilliseconds+=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            foreach (var tile in bootTiles) InvalidateBootMesh(tile);
            Flush();
        }
        [System.Serializable] public struct SurfacePatch
        {
            public Rect bounds;
            public float height;
        }
        public SurfacePatch[] surfacePatches = new SurfacePatch[0];
        double stampingMilliseconds;
        public float VisualBaseHeight(float x,float z)
        {
            // Street bank heights are absolute. The lowered ground outside the
            // courtyard belongs only to the courtyard mesh.
            if (streets != null) return 0f;
            float y=BaseHeight(x,z);
            foreach(var patch in surfacePatches)
                if(x>=patch.bounds.xMin && x<=patch.bounds.xMax && z>=patch.bounds.yMin && z<=patch.bounds.yMax) y=Mathf.Max(y,patch.height);
            return y;
        }
        float Height(int x,int z) => VisualBaseHeight(x*Spacing,z*Spacing)-Depth(x,z);
        public static DeformableSnow Active { get; private set; }
        // Street banks belong to the workshop and deliberately do not replace the legacy Active map.
        static DeformableSnow streetBanks;
        internal static DeformableSnow SpraySurface(GameObject source)
        {
            var scene = source.scene;
            if (streetBanks && streetBanks.gameObject.scene == scene) return streetBanks;
            return Active && Active.gameObject.scene == scene ? Active : null;
        }

        internal static DeformableSnow FireSurface(GameObject source)
        {
            var scene = source.scene;
            if (streetBanks && streetBanks.gameObject.scene == scene)
                return streetBanks.HasStreetSnow ? streetBanks : null;
            return Active && Active.gameObject.scene == scene ? Active : null;
        }
        readonly SnowSamples<float> depths = new(Spacing);
        readonly Dictionary<Vector2Int, Tile> tiles = new Dictionary<Vector2Int, Tile>();
        readonly SnowSamples<byte> skidMarks = new(Spacing);
        readonly HashSet<Tile> dirty = new HashSet<Tile>();
        Mesh flat;
        public int DeformedVertexCount => depths.Count;
        public int DetailedTileCount { get; private set; }
        public double LastUpdateMilliseconds { get; private set; }
        public long ContactSegments { get; private set; }
        internal bool WithinSnowBounds(float x, float z) => streets != null
            ? Mathf.Abs(x) <= Streets.StreetPlan.Limit && Mathf.Abs(z) <= Streets.StreetPlan.Limit
            : WithinMap(x,z);
        internal static bool WithinMap(float x,float z) => Mathf.Abs(x)<=SnowRoadNetwork.HalfWidth && Mathf.Abs(z)<=SnowRoadNetwork.HalfHeight;
        public static float BaseHeight(float x,float z) => WithinMap(x,z) ? 0f : -.3f;
        public static bool Covers(Vector3 p) => WithinMap(p.x,p.z) && (Mathf.Abs(p.y-BaseHeight(p.x,p.z)) < 0.065f ||
            (Active && Active.network!=null && Mathf.Abs(p.y-Residual-PackedSupport(Active.MaximumDepth*Active.network.SupportAt(p.x,p.z)))<.045f));
        float StoredDepth(int x,int z) => depths.TryGetValue(new Vector2Int(x,z),out float d)?d:0;
        float Depth(int x,int z) => StoredDepth(x,z)*DepthScale;
        public float SampleDepth(Vector3 p) => Mathf.Max(Depth(Mathf.RoundToInt(p.x/Spacing),Mathf.RoundToInt(p.z/Spacing)),BootDepth(p.x,p.z));
        void Awake() { if (!streetOwner) { Active=this; Initialize(); } }
        void OnEnable()
        {
            if(!Application.isPlaying) return;
            if (streetOwner)
            {
                streetBanks = this;
#if UNITY_EDITOR
                if (streets == null)
                {
                    streets = streetOwner.RestoreGround(this);
                    ResetStreetBanks();
                }
#endif
                return;
            }
            Active=this;
#if UNITY_EDITOR
            // A script reload preserves Unity objects, but drops the procedural tile index.
            if(tiles.Count==0)
            {
                for(int i=transform.childCount-1;i>=0;i--)
                {
                    var child=transform.GetChild(i);
                    if(child.name.StartsWith("Snow ",System.StringComparison.Ordinal) ||
                        child.name=="Packed snow shoulders")
                    {
                        child.gameObject.SetActive(false);
                        Release(child.gameObject);
                    }
                }
                Release(flat);
                flat=null;
                Initialize();
            }
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload+=BeforeScriptReload;
#endif
        }
        void OnDisable()
        {
            cratePrints.Clear();
            if (Active == this) Active = null;
            if (streetBanks == this) streetBanks = null;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload-=BeforeScriptReload;
#endif
        }
#if UNITY_EDITOR
        void BeforeScriptReload()
        {
            // Release native meshes/textures while their owning dictionaries still exist.
            if(Application.isPlaying && tiles.Count>0) ReleaseSurface();
        }
#endif
        public void Initialize()
        {
            if(flat) return;
            if (courtyardRoadSnow && extendRoads)
            {
                var edits = gameObject.scene.path == SceneModeSwitch.GamePath
                    ? CourtyardObjectEditor.LoadSavedGroundEdits() : null;
                network = new SnowRoadNetwork(edits, MaximumDepth);
                networkMaterial = new Material(courtyardRoadSnow);
                BindRoadMaterial();
                if(Application.isPlaying)
                {
                    bankColliders=new GameObject("Packed snow shoulders").transform;
                    bankColliders.SetParent(transform,false);
                    bankColliders.localPosition=Vector3.up*Residual;
                    bankColliders.localScale=Vector3.one;
                }
            }
            flat=new Mesh { name="Untouched snow · shared quad" };
            flat.vertices=new[]{Vector3.zero,new Vector3(0,0,TileSize),new Vector3(TileSize,0,0),new Vector3(TileSize,0,TileSize)};
            flat.normals=new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up};
            flat.colors=new[]{Color.black,Color.black,Color.black,Color.black};
            flat.triangles=new[]{0,1,2,2,1,3};
            int columns=Mathf.RoundToInt(SnowRoadNetwork.HalfWidth/TileSize);
            int rows=Mathf.RoundToInt(SnowRoadNetwork.HalfHeight/TileSize);
            if (squareSide > 0) columns = rows = Mathf.CeilToInt(squareSide / (2f * TileSize));
            for(int z=-rows;z<rows;z++) for(int x=-columns;x<columns;x++)
            {
                var go=new GameObject("Snow "+x+","+z); go.transform.SetParent(transform,false);
                float baseY=VisualBaseHeight((x+0.5f)*TileSize,(z+0.5f)*TileSize);
                go.transform.localPosition=new Vector3(x*TileSize,baseY+snowHeight,z*TileSize);
                var filter=go.AddComponent<MeshFilter>(); filter.sharedMesh=flat;
                var renderer=go.AddComponent<MeshRenderer>(); renderer.sharedMaterial=material;
                renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=true;
                var tile=new Tile { x=x,z=z,filter=filter,baseY=baseY };
                if(network!=null && network.OverlapsSurfaceTile(x,z))
                {
                    renderer.sharedMaterial=networkMaterial;
                    if (network.OverlapsTile(x,z)) RebuildBank(new Vector2Int(x,z));
                    renderer.shadowCastingMode=ShadowCastingMode.On;
                }
                else if(network==null && courtyardRoadSnow && x>=-1 && x<3 && z>=-16 && z<9)
                {
                    renderer.sharedMaterial=courtyardRoadSnow;
                    renderer.shadowCastingMode=ShadowCastingMode.On;
                    tile.BuildRoadProfile();
                    dirty.Add(tile);
                }
                tiles.Add(new Vector2Int(x,z),tile);
                var rect=new Rect(x*TileSize-Spacing,z*TileSize-Spacing,TileSize+2*Spacing,TileSize+2*Spacing);
                foreach(var patch in surfacePatches)
                {
                    if(!rect.Overlaps(patch.bounds)) continue;
                    // Only the boundary tiles need a dense mesh before a wheel visits.
                    if(patch.bounds.xMin>rect.xMin || patch.bounds.xMax<rect.xMax || patch.bounds.yMin>rect.yMin || patch.bounds.yMax<rect.yMax)
                    { tile.varyingHeight=true; break; }
                }
                if (network!=null)
                {
                    var relief=network.MakeSurface(x,z,TileSize,baseY,renderer.sharedMaterial==networkMaterial,tile.varyingHeight,VisualBaseHeight,
                        out tile.roadHeights,out tile.roadSlopes);
                    if(relief) { tile.mesh=relief; tile.ApplyRoadHeight(MaximumDepth); filter.sharedMesh=relief; }
                }
                else if(tile.varyingHeight)
                {
                    tile.minX=tile.minZ=0; tile.maxX=tile.maxZ=Cells; dirty.Add(tile);
                }
            }
            Flush();
        }
        // Swept oriented contact patches, including reverse motion. The stored value is max
        // compaction, never accumulated displacement: another pass cannot dig below the road.
        public void Stamp(Vector3 from, Vector3 to, Vector3 fromSide, Vector3 toSide, float width=0.26f,float skid=0f,float? fromSkid=null,
            bool tyre=false)
        {
            using var profileWheelStamp = WheelStampMarker.Auto();
            if(!Covers(to)) return;
            Initialize(); var started=System.Diagnostics.Stopwatch.GetTimestamp(); ContactSegments++;
            float startSkid=Mathf.Clamp01(fromSkid ?? skid), endSkid=Mathf.Clamp01(skid);
            float distance=Vector3.Distance(from,to);
            int steps=Mathf.Max(1,Mathf.CeilToInt(distance/(Spacing*0.65f)));
            float radius=width*.5f, halfLength=tyre ? radius : .13f;
            float extent=tyre ? radius : radius+halfLength;
            for(int i=0;i<=steps;i++)
            {
                float t=i/(float)steps;
                float markStrength=Mathf.Lerp(startSkid,endSkid,t);
                Vector3 p=Vector3.Lerp(from,to,t);
                if(!Covers(p)) continue;
                Vector3 side=Vector3.Lerp(fromSide,toSide,t); side.y=0;
                if(side.sqrMagnitude<0.01f) side=Vector3.right;
                side.Normalize(); Vector3 forward=new Vector3(-side.z,0,side.x);
                float compression=tyre ? Mathf.Lerp(.5f,1f,markStrength) : 1f;
                int minX=Mathf.FloorToInt((p.x-extent)/Spacing), maxX=Mathf.CeilToInt((p.x+extent)/Spacing);
                int minZ=Mathf.FloorToInt((p.z-extent)/Spacing), maxZ=Mathf.CeilToInt((p.z+extent)/Spacing);
                for(int z=minZ;z<=maxZ;z++) for(int x=minX;x<=maxX;x++)
                {
                    var delta=new Vector3(x*Spacing-p.x,0,z*Spacing-p.z);
                    float cross=Vector3.Dot(delta,side)/radius;
                    float across=Mathf.Abs(cross);
                    float length=Vector3.Dot(delta,forward);
                    float along=Mathf.Abs(length)/halfLength;
                    float q=Mathf.Max(across,along);
                    if(q>=1) continue;
                    if(tyre)
                    {
                        float radialSquared=across*across+along*along;
                        if(radialSquared>=1f) continue;
                        q=Mathf.Sqrt(radialSquared);
                    }
                    float d=(Thickness-Residual)*compression*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.40f,1f,q)));
                    var key=new Vector2Int(x,z);
                    bool deeper=d>StoredDepth(x,z)+.00001f;
                    byte mark=(byte)Mathf.RoundToInt(255*markStrength*d/(Thickness-Residual));
                    bool darker=mark>0 && (!skidMarks.TryGetValue(key,out byte prior) || mark>prior);
                    if(!deeper && !darker) continue;
                    if(deeper) depths[key]=d;
                    if(darker) skidMarks[key]=mark;
                    if(network!=null)
                    {
                        // The road uses a texture mask. MarkDirty already includes tiles sharing this texel.
                        MarkDirty(x,z,darker);
                    }
                    else
                    {
                        // The legacy snow mesh needs adjacent vertices for the normal calculation.
                        for(int nz=z-1;nz<=z+1;nz++) for(int nx=x-1;nx<=x+1;nx++) MarkDirty(nx,nz,darker);
                    }
                }
            }
            stampingMilliseconds+=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        }
        void MarkDirty(int gx,int gz,bool skid=false)
        {
            int tx=Mathf.FloorToInt(gx/(float)Cells), tz=Mathf.FloorToInt(gz/(float)Cells);
            MarkTile(tx,tz,gx,gz,skid);
            if(gx%Cells==0) MarkTile(tx-1,tz,gx,gz,skid);
            if(gz%Cells==0) MarkTile(tx,tz-1,gx,gz,skid);
            if(gx%Cells==0 && gz%Cells==0) MarkTile(tx-1,tz-1,gx,gz,skid);
        }
        void MarkTile(int x,int z,int gx,int gz,bool skid)
        {
            if(!tiles.TryGetValue(new Vector2Int(x,z),out var tile)) return;
            tile.minX=Mathf.Min(tile.minX,gx-x*Cells); tile.maxX=Mathf.Max(tile.maxX,gx-x*Cells);
            tile.minZ=Mathf.Min(tile.minZ,gz-z*Cells); tile.maxZ=Mathf.Max(tile.maxZ,gz-z*Cells);
            tile.hasTracks=true;
            tile.hasSkidMarks|=skid;
            tile.trackMinX=Mathf.Min(tile.trackMinX,gx-x*Cells); tile.trackMaxX=Mathf.Max(tile.trackMaxX,gx-x*Cells);
            tile.trackMinZ=Mathf.Min(tile.trackMinZ,gz-z*Cells); tile.trackMaxZ=Mathf.Max(tile.trackMaxZ,gz-z*Cells);
            dirty.Add(tile);
        }
        void OnApplicationFocus(bool focused)
        {
            if (focused && networkMaterial) restoreRoadAppearance = true;
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused && networkMaterial) restoreRoadAppearance = true;
        }

        // Snapshot the contact, not the body. Fragments can move or be
        // recycled before a burst of simultaneous landings has been painted.
        readonly Queue<(Vector3 point, Vector2 axis, Vector2 half)> cratePrints = new(96);

        internal void QueueCratePrint(Vector3 point, Vector2 axis, Vector2 half)
        {
            if (cratePrints.Count < 96 && isActiveAndEnabled && (streets == null || HasStreetSnow))
                cratePrints.Enqueue((point, axis, half));
        }

        internal int FlushCratePrints()
        {
            int count = Mathf.Min(cratePrints.Count, streets != null ? 2 : 1);
            for (int i = 0; i < count; i++)
            {
                var (point, axis, half) = cratePrints.Dequeue();
                if (!WithinSnowBounds(point.x, point.z)) continue;
                if (streets != null)
                {
                    streets.StampCrate(point, axis, half);
                    continue;
                }
                Initialize();
                // The old courtyard uses a height field instead of a track mask.
                // Cut a shallow rounded patch relative to the undisturbed layer.
                float top = VehicleSurfaceY(new Vector2(point.x, point.z));
                if (point.y > top + .03f) continue;
                point.y = top - .018f;
                var span = new Vector3(axis.x, 0, axis.y) * (half.x - half.y);
                PressGroove(point - span, point + span, 1.5f, half.y, Residual, .01f, 0, false);
            }
            return count;
        }

        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureSnowSurface = DriveMarkers.Measure(DrivePart.SnowSurface);
#endif
            if (cratePrints.Count > 0) FlushCratePrints();
            if (streets != null)
            {
                var view = streetOwner && streetOwner.view && streetOwner.view.isActiveAndEnabled ? streetOwner.view : Camera.main;
                streets.FlushTracks(view);
                streets.FlushRelief(this);
                if (streetOwner && streets.HasSnowLod)
                    streets.UpdateSnowLod(view, this, WorldAtmosphere.DetailedSnow);
                SettleVehicleClods(Time.deltaTime);
                return;
            }
            if (restoreRoadAppearance)
            {
                restoreRoadAppearance = false;
                if (networkMaterial)
                {
                    network.RestoreSurfaceTextures();
                    BindRoadMaterial();
                }
            }
            Flush();
            FlushPloughedSnow();
            SettleVehicleClods(Time.deltaTime);
        }
        public void Flush()
        {
            using var profileFlushTracks = FlushTracksMarker.Auto();
            var started=System.Diagnostics.Stopwatch.GetTimestamp();
            foreach(var tile in dirty)
            {
                if(tile.bootMesh && network==null) InvalidateBootMesh(tile);
                if(tile.hasTracks && (network!=null || tile.hasSkidMarks)) UpdateTrackMask(tile);
                if(network!=null && tile.hasTracks)
                {
                    // Surface patch boundaries build their static shape during Initialize.
                    // Wheel and foot stamps only update the mask afterwards.
                    tile.minX=tile.minZ=Cells; tile.maxX=tile.maxZ=0;
                    continue;
                }
                if(tile.mesh==null) { tile.Create(); DetailedTileCount++; tile.minX=tile.minZ=0; tile.maxX=tile.maxZ=Cells; }
                for(int z=tile.minZ;z<=tile.maxZ;z++) for(int x=tile.minX;x<=tile.maxX;x++)
                {
                    int gx=tile.x*Cells+x,gz=tile.z*Cells+z,index=z*(Cells+1)+x;
                    float d=Depth(gx,gz);
                    tile.vertices[index].y=tile.varyingHeight?VisualBaseHeight(gx*Spacing,gz*Spacing)-tile.baseY-d:-d;
                    tile.normals[index]=tile.varyingHeight
                        ? new Vector3(Height(gx-1,gz)-Height(gx+1,gz),2*Spacing,Height(gx,gz-1)-Height(gx,gz+1)).normalized
                        : new Vector3(Depth(gx+1,gz)-Depth(gx-1,gz),2*Spacing,Depth(gx,gz+1)-Depth(gx,gz-1)).normalized;
                    float compact=d/MaximumDepth;
                    if(tile.profile!=null)
                    {
                        int stride=Cells+3, k=(z+1)*stride+x+1;
                        var sample=tile.profile[k];
                        float remaining=snowHeight-d;
                        tile.vertices[index].y+=(remaining-Residual)*(sample.x-1);
                        var normal=tile.normals[index];
                        var slope=new Vector3(normal.x/normal.y,1,normal.z/normal.y);
                        slope.x+=(tile.profile[k-1].x-tile.profile[k+1].x)*(remaining-Residual)/(2*Spacing);
                        slope.z+=(tile.profile[k-stride].x-tile.profile[k+stride].x)*(remaining-Residual)/(2*Spacing);
                        tile.normals[index]=slope.normalized;
                        tile.colors[index]=new Color(compact,sample.y,sample.z,sample.w);
                    }
                    else tile.colors[index]=new Color(compact,compact,compact,1);
                }
                tile.mesh.SetVertices(tile.vertices); tile.mesh.SetNormals(tile.normals); tile.mesh.SetColors(tile.colors);
                tile.minX=tile.minZ=Cells; tile.maxX=tile.maxZ=0;
            }
            dirty.Clear();
            FlushBootMeshes();
            LastUpdateMilliseconds=stampingMilliseconds+(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            stampingMilliseconds=0;
        }
        static readonly Unity.Profiling.ProfilerMarker WheelStampMarker = new("Snow.WheelStamp");
        static readonly Unity.Profiling.ProfilerMarker FlushTracksMarker = new("Snow.FlushTracks");
        static readonly Unity.Profiling.ProfilerMarker TrackMaskMarker = new("Snow.TrackMask");
        static readonly Unity.Profiling.ProfilerMarker UploadMaskMarker = new("Snow.UploadMask");
        static readonly int TrackMask=Shader.PropertyToID("_TrackMask");
        static readonly int TrackMap=Shader.PropertyToID("_TrackMap");
        void UpdateTrackMask(Tile tile)
        {
            using var profileTrackMask = TrackMaskMarker.Auto();
            const int size=Cells+1;
            if (!tile.mask)
            {
                tile.mask=new Texture2D(size,size,TextureFormat.RG16,false,true)
                    {name="Snow impressions",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                tile.maskPixels=new byte[size*size*2];
                var block=new MaterialPropertyBlock();
                var renderer=tile.filter.GetComponent<Renderer>();
                renderer.GetPropertyBlock(block);
                block.SetTexture(TrackMask,tile.mask);
                block.SetVector(TrackMap,new Vector4(tile.x*TileSize,tile.z*TileSize,1/(Spacing*size),.5f/size));
                renderer.SetPropertyBlock(block);
            }
            for(int z=tile.minZ;z<=tile.maxZ;z++) for(int x=tile.minX;x<=tile.maxX;x++)
            {
                int pixel=(z*size+x)*2;
                int gx=tile.x*Cells+x,gz=tile.z*Cells+z;
                if(network!=null) tile.maskPixels[pixel]=(byte)Mathf.RoundToInt(255*StoredDepth(gx,gz)/(Thickness-Residual));
                skidMarks.TryGetValue(new Vector2Int(gx,gz),out tile.maskPixels[pixel+1]);
            }
            using var profileUploadMask = UploadMaskMarker.Auto();
            tile.mask.SetPixelData(tile.maskPixels,0);
            tile.mask.Apply(false,false);
        }
        void OnDestroy()
        {
            if(Active==this) Active=null;
            ReleaseSurface();
        }
        void ReleaseSurface()
        {
            counters.Clear(); counterTiles.Clear();
            System.Array.Clear(bootCaches, 0, bootCaches.Length);
            ClearPloughedSnow(); soles.Clear(); dirtyBoots.Clear(); bootTiles.Clear(); pendingDetail.Clear();
            foreach(var tile in tiles.Values) { Release(tile.mesh); Release(tile.bootMesh); Release(tile.mask); if(tile.filter) Release(tile.filter.gameObject); }
            foreach (var support in bankSupports.Values) support.Release();
            bankSupports.Clear();
            if(bankColliders) Release(bankColliders.gameObject);
            if(network!=null) { Release(network.field); Release(network.oldTracks); Release(network.ringTracks); Release(network.Footpaths); Release(network.AuthoredRoads); Release(network.JunctionTracks); }
            Release(clodMesh); Release(networkMaterial); Release(flat); flat=null; tiles.Clear(); depths.Clear(); skidMarks.Clear(); dirty.Clear();
        }
        static void Release(Object o) { if(!o) return; if(Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        sealed class Tile
        {
            public int x,z,minX=Cells,minZ=Cells,maxX,maxZ;
            // Thickness multiplier, packed-road coverage and worn tyre paths.
            // Cache a one-vertex halo so lighting is continuous across tile boundaries.
            public Vector4[] profile;
            public void BuildRoadProfile()
            {
                int stride=Cells+3;
                profile=new Vector4[stride*stride];
                for(int row=-1;row<=Cells+1;row++) for(int col=-1;col<=Cells+1;col++)
                {
                    float wx=(x*Cells+col)*Spacing,wz=(z*Cells+row)*Spacing;
                    float ends=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-80,-75,wz))
                        *Mathf.SmoothStep(0,1,Mathf.InverseLerp(45,40,wz));
                    float clumps=Mathf.PerlinNoise(wx*2+19,wz*2+91);
                    float side=wx<5.5f?19:74;
                    float pile=Mathf.PerlinNoise(side,wz*.33f+119);
                    float chips=Mathf.PerlinNoise(wx*6+51,wz*5+138);
                    float edge=Mathf.Abs(wx-5.5f)-4.65f
                        +1.1f*(Mathf.PerlinNoise(side,wz*.095f+77)-.5f)
                        +.85f*(pile-.5f)+.38f*(clumps-.5f)+.09f*(chips-.5f);
                    float road=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.14f,.10f,edge)))*ends;
                    float width=.17f+.68f*pile;
                    float ridge=Mathf.Clamp01(1-Mathf.Abs(edge-.16f)/width)*ends;
                    float lane=wx<5.5f?3.35f:7.45f;
                    float rut=0;
                    for(int pass=0;pass<4;pass++)
                    {
                        float seed=side+pass*13.6f;
                        float bend=Mathf.PerlinNoise(seed,wz*(.052f+.016f*pass)+93)-.5f;
                        float offset=(pass-1.5f)*.38f+bend*(1.05f+.16f*pass);
                        float wheel=Mathf.Abs(Mathf.Abs(wx-lane-offset)-(.63f+.016f*pass));
                        float track=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.044f,.136f,wheel));
                        float surviving=.35f+.65f*Mathf.PerlinNoise(seed+35,wz*.27f+81);
                        rut=Mathf.Max(rut,track*surviving);
                    }
                    float layer=Mathf.Lerp(1,.23f+.08f*(clumps-.5f)-.15f*rut,road)
                        +ridge*(.15f+1.65f*pile)*(.25f+1.35f*clumps+.6f*chips);
                    profile[(row+1)*stride+col+1]=new Vector4(layer,road,rut*road,ridge);
                }
            }
            public float baseY;
            public bool varyingHeight,hasTracks,hasSkidMarks;
            public int trackMinX=Cells,trackMinZ=Cells,trackMaxX,trackMaxZ;
            public Vector2[] roadHeights;
            public Vector4[] roadSlopes;
            public void ApplyRoadHeight(float depth)
            {
                if(roadHeights==null) return;
                vertices??=mesh.vertices;
                normals??=new Vector3[vertices.Length];
                for(int i=0;i<vertices.Length;i++)
                {
                    vertices[i].y=roadHeights[i].x+depth*(roadHeights[i].y-1);
                    var slope=roadSlopes[i];
                    normals[i]=new Vector3(-slope.x-depth*slope.z,1,-slope.y-depth*slope.w).normalized;
                }
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.RecalculateBounds();
            }
            public BootMeshCache bootCache;
            public Mesh bootMesh;
            public int bootLod;
            public byte[,] bootBlocks;
            public Texture2D mask;
            public byte[] maskPixels;
            public MeshFilter filter;
            public Mesh mesh;
            public Vector3[] vertices,normals;
            public Color[] colors;
            static int[] indices;
            public void Create()
            {
                int count=(Cells+1)*(Cells+1);
                vertices=new Vector3[count]; normals=new Vector3[count]; colors=new Color[count];
                for(int z=0;z<=Cells;z++) for(int x=0;x<=Cells;x++)
                { int i=z*(Cells+1)+x; vertices[i]=new Vector3(x*Spacing,0,z*Spacing); normals[i]=Vector3.up; colors[i]=new Color(0,0,0,1); }
                if(indices==null)
                {
                    indices=new int[Cells*Cells*6]; int t=0;
                    for(int z=0;z<Cells;z++) for(int x=0;x<Cells;x++)
                    { int i=z*(Cells+1)+x; indices[t++]=i; indices[t++]=i+Cells+1; indices[t++]=i+1; indices[t++]=i+1; indices[t++]=i+Cells+1; indices[t++]=i+Cells+2; }
                }
                mesh=new Mesh { name="Deformed snow · 8.3 cm grid" }; mesh.MarkDynamic();
                mesh.vertices=vertices; mesh.normals=normals; mesh.colors=colors; mesh.triangles=indices;
                mesh.bounds=new Bounds(new Vector3(TileSize/2,-MaxSnowHeight/2,TileSize/2),new Vector3(TileSize,MaxSnowHeight+1f,TileSize));
                filter.sharedMesh=mesh;
            }
        }
    }
}
