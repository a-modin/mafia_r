using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class StreetLampOptics : MonoBehaviour
    {
        const string GlassMaterialName="Street lamp luminous glass";
        [System.Serializable] sealed class FaceMask { public string[] keys; public int triangleCount; }
        Material lensMaterial;
        readonly Dictionary<Mesh,Mesh> splitMeshes=new();
        HashSet<string> glassFaces,boltFaces;
        public int RemovedBoltTriangles { get; private set; }
        public int ConfiguredLights { get; private set; }
        // A streamed neighbour must not move a light that has already bent
        // in a collision. Keep bindings only for the current set of posts.
        Dictionary<Light, Renderer[]> bindings = new(), spare = new();
        Renderer[] configuredBulbs;
        internal bool TryGetBulbs(Light light, Renderer[] bulbs, out Renderer[] local)
        {
            local = null;
            return configuredBulbs == bulbs && bindings.TryGetValue(light, out local);
        }

        public void Configure(WorldAtmosphere world) => Configure(world, false);
        internal void Configure(WorldAtmosphere world, bool streaming)
        {
            if(world.streetLights==null) return;
            if(glassFaces==null)
            {
                var data=Resources.Load<TextAsset>("StreetLampGlassFaces");
                if(!data) { Debug.LogError("Street lamp glass face mask is missing."); return; }
                glassFaces=new HashSet<string>(JsonUtility.FromJson<FaceMask>(data.text).keys);
            }
            if(boltFaces==null)
            {
                var data=Resources.Load<TextAsset>("StreetLampBoltFaces");
                if(!data) { Debug.LogError("Street lamp bolt face mask is missing."); return; }
                boltFaces=new HashSet<string>(JsonUtility.FromJson<FaceMask>(data.text).keys);
            }
            if(lensMaterial && lensMaterial.name!=GlassMaterialName) { Destroy(lensMaterial); lensMaterial=null; }
            if(!lensMaterial)
            {
                lensMaterial=new Material(Shader.Find("Standard")) { name=GlassMaterialName };
                lensMaterial.color=new Color(.94f,.84f,.62f);
                lensMaterial.SetFloat("_Glossiness",.25f); lensMaterial.EnableKeyword("_EMISSION");
                lensMaterial.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
            }
            var bulbs = new List<Renderer>(world.streetLights.Length);
            ConfiguredLights = 0;
            spare.Clear();
            foreach(var light in world.streetLights)
            {
                if(!light) continue;
                if (streaming && bindings.TryGetValue(light, out var existing))
                {
                    spare[light] = existing;
                    bulbs.AddRange(existing);
                    ConfiguredLights++;
                    continue;
                }
                int firstBulb = bulbs.Count;
                var post=light.transform.parent;
                var model=post?post.Find("Imported lamp visual"):null;
                if(!model) continue;
                var obsolete=post.Find("Luminous lamp lens");
                if(obsolete) { obsolete.gameObject.SetActive(false); Destroy(obsolete.gameObject); }
                bool configured=false;
                var glassBounds=new Bounds();
                foreach(var filter in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    var source=filter.sharedMesh; var renderer=filter.GetComponent<Renderer>();
                    if(!source || !source.isReadable || !renderer) continue;
                    Mesh split;
                    if(source.name.EndsWith(" / glass without bolts")) split=source;
                    else if(!splitMeshes.TryGetValue(source,out split))
                    {
                        split=SplitGlass(source);
                        if(!split) continue;
                        splitMeshes.Add(source,split);
                    }
                    filter.sharedMesh=split;
                    renderer.sharedMaterials=new[]{renderer.sharedMaterial,lensMaterial};
                    // Emission is assigned to the existing glass triangles, not an overlay mesh.
                    bool first=!configured;
                    var splitVertices=split.vertices;
                    foreach(int index in split.GetTriangles(1))
                    {
                        var point=post.InverseTransformPoint(filter.transform.TransformPoint(splitVertices[index]));
                        if(first) { glassBounds=new Bounds(point,Vector3.zero); first=false; }
                        else glassBounds.Encapsulate(point);
                    }
                    bulbs.Add(renderer); configured=true;
                }
                if(!configured) continue;
                light.transform.localPosition=new Vector3(glassBounds.center.x,glassBounds.min.y-.12f,glassBounds.center.z);
                light.type=LightType.Spot; light.spotAngle=145f; light.innerSpotAngle=100f;
                light.transform.localRotation=Quaternion.Euler(90,0,0);
                var local = new Renderer[bulbs.Count - firstBulb];
                bulbs.CopyTo(firstBulb, local, 0, local.Length);
                spare[light] = local;
                ConfiguredLights++;
            }
            (bindings, spare) = (spare, bindings);
            spare.Clear();
            if (bulbs.Count > 0 || (configuredBulbs != null && configuredBulbs == world.streetBulbs))
                world.streetBulbs = configuredBulbs = bulbs.ToArray();
        }
        Mesh SplitGlass(Mesh source)
        {
            var vertices=source.vertices; var triangles=source.triangles;
            var bounds=source.bounds;
            // FBX import may reflect axes for handedness; match exact source faces in
            // normalized mesh coordinates, independent of Unity's vertex ordering.
            int bestCount=0,bestSigns=0;
            for(int signs=0;signs<8;signs++)
            {
                int count=0;
                for(int i=0;i<triangles.Length;i+=3)
                    if(glassFaces.Contains(TriangleKey(vertices,bounds,triangles,i,signs))) count++;
                if(count>bestCount) { bestCount=count; bestSigns=signs; }
            }
            if(bestCount<100 || bestCount>160)
            { Debug.LogError($"Cannot identify lamp glass in {source.name}: {bestCount} matching triangles."); return null; }
            var metal=new List<int>(); var glass=new List<int>();
            int removed=0;
            for(int i=0;i<triangles.Length;i+=3)
            {
                string key=TriangleKey(vertices,bounds,triangles,i,bestSigns);
                if(boltFaces.Contains(key)) { removed++; continue; }
                var target=glassFaces.Contains(key)?glass:metal;
                target.Add(triangles[i]); target.Add(triangles[i+1]); target.Add(triangles[i+2]);
            }
            RemovedBoltTriangles=removed;
            var mesh=Instantiate(source); mesh.name=source.name+" / glass without bolts";
            mesh.subMeshCount=2; mesh.SetTriangles(metal,0); mesh.SetTriangles(glass,1);
            return mesh;
        }
        static string TriangleKey(Vector3[] vertices,Bounds bounds,int[] triangles,int offset,int signs)
        {
            string a=VertexKey(vertices[triangles[offset]],bounds,signs);
            string b=VertexKey(vertices[triangles[offset+1]],bounds,signs);
            string c=VertexKey(vertices[triangles[offset+2]],bounds,signs);
            if(string.CompareOrdinal(a,b)>0) (a,b)=(b,a);
            if(string.CompareOrdinal(b,c)>0) (b,c)=(c,b);
            if(string.CompareOrdinal(a,b)>0) (a,b)=(b,a);
            return a+"|"+b+"|"+c;
        }
        static string VertexKey(Vector3 p,Bounds bounds,int signs)
        {
            int x=Mathf.RoundToInt((p.x-bounds.min.x)/bounds.size.x*10000);
            int y=Mathf.RoundToInt((p.y-bounds.min.y)/bounds.size.y*10000);
            int z=Mathf.RoundToInt((p.z-bounds.min.z)/bounds.size.z*10000);
            return ((signs&1)!=0?10000-x:x)+","+((signs&2)!=0?10000-y:y)+","+((signs&4)!=0?10000-z:z);
        }
        internal static bool TryHeadBounds(Transform post,Transform model,out Bounds head)
        {
            var points=new List<Vector3>();
            var bounds=new Bounds(); bool first=true;
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=filter.sharedMesh;
                if(!mesh || !mesh.isReadable) continue;
                foreach(var vertex in mesh.vertices)
                {
                    var point=post.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                    points.Add(point);
                    if(first) { bounds=new Bounds(point,Vector3.zero); first=false; } else bounds.Encapsulate(point);
                }
            }
            head=new Bounds(); first=true;
            // Imported lamp arms point along local +X, as established by the installer.
            float tip=bounds.min.x+bounds.size.x*.82f;
            foreach(var point in points)
            {
                if(point.y<bounds.min.y+bounds.size.y*.8f || point.x<tip) continue;
                if(first) { head=new Bounds(point,Vector3.zero); first=false; } else head.Encapsulate(point);
            }
            return !first && head.size.x>.05f && head.size.z>.05f;
        }
        void OnDestroy()
        {
            if(lensMaterial) Destroy(lensMaterial);
            foreach(var mesh in splitMeshes.Values) if(mesh) Destroy(mesh);
        }
    }
}
