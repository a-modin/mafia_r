using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class BrickKhrushchevkaBuilder
    {
        const string Folder="Artifacts/BrickKhrushchevka/";
        const string Assets="Assets/Driving/Models/BrickKhrushchevka/";
        const string HouseName="Five-storey block · 14";
        static Material brick,concrete,paint,metal,wood,frame,glass,curtain,snow,roof,warm,soft;
        static Transform root;
        static BrickKhrushchevkaBuilder() { EditorApplication.update+=Poll; }
        static void Poll()
        {
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(Folder+"command.txt")) return;
            string command=File.ReadAllText(Folder+"command.txt").Trim(); File.Delete(Folder+"command.txt");
            try { if(command=="install") Install(); else if(command=="preview") Preview(); else if(command=="check") Check(); else if(command=="model") ModelPreview();
                else throw new Exception("Unknown command"); File.WriteAllText(Folder+"result.txt",command+" PASS"); }
            catch(Exception e) { File.WriteAllText(Folder+"result.txt",e.ToString()); Debug.LogException(e); }
        }
        static Material Mat(string name,Color color,float smooth=.15f)
        {
            string path=Assets+name+".mat"; var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) { m=new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m,path); }
            m.color=color; m.SetFloat("_Glossiness",smooth); EditorUtility.SetDirty(m); return m;
        }
        static void Materials()
        {
            Directory.CreateDirectory(Assets);
            brick=Mat("Beige silicate brick",Color.white);
            concrete=Mat("Weathered concrete",new Color(.47f,.48f,.46f));
            paint=Mat("Sage balcony paint",new Color(.29f,.36f,.32f));
            metal=Mat("Zinc gutters and railings",new Color(.4f,.43f,.44f),.38f);
            wood=Mat("Aged timber",new Color(.37f,.27f,.17f));
            frame=Mat("Ivory window frames",new Color(.81f,.8f,.73f),.28f);
            glass=Mat("Recessed cool glass",new Color(.115f,.17f,.2f),.65f);
            curtain=Mat("Curtained glass",new Color(.36f,.39f,.36f),.32f);
            snow=Mat("Ledge snow",new Color(.85f,.89f,.92f));
            roof=Mat("Standing seam roof",new Color(.33f,.36f,.37f),.25f);
            warm=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Apartment lit windows warm.mat");
            soft=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Apartment lit windows soft.mat");
            // One 2 x 2 metre tile; staggered 250 x 83 mm brick courses, subtle deterministic wear.
            const int n=768; var t=new Texture2D(n,n,TextureFormat.RGBA32,true); var p=new Color[n*n];
            for(int y=0;y<n;y++) for(int x=0;x<n;x++) {
                int row=y/32, bx=(x+(row%2)*48)%96, by=y%32;
                float noise=Mathf.PerlinNoise(x*.31f,y*.31f), variation=Mathf.PerlinNoise(Mathf.Floor((x+(row%2)*48)/96f)*8,row*7);
                bool joint=bx<3||by<3; float v=.86f+variation*.16f+noise*.045f;
                p[y*n+x]=joint?new Color(.52f,.51f,.46f):new Color(.72f*v,.665f*v,.54f*v);
            }
            t.SetPixels(p); t.Apply(); File.WriteAllBytes(Assets+"BrickAlbedo.png",t.EncodeToPNG()); Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(Assets+"BrickAlbedo.png",ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(Assets+"BrickAlbedo.png"); importer.wrapMode=TextureWrapMode.Repeat; importer.anisoLevel=8; importer.maxTextureSize=1024; importer.SaveAndReimport();
            brick.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Assets+"BrickAlbedo.png");
        }
        static GameObject Box(string name,Vector3 p,Vector3 s,Material m)
        {
            var go=ApartmentBlockBuilder.Cube(root,name,p,s,m);
            if(m==brick) ApplyBrickUVs(go,p,s);
            return go;
        }
        internal static void ApplyBrickUVs(GameObject go,Vector3 p,Vector3 s)
        {
            var mesh=Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh); var uv=mesh.uv; var verts=mesh.vertices; var normals=mesh.normals;
            for(int i=0;i<uv.Length;i++) { var v=Vector3.Scale(verts[i],s)+p; var normal=normals[i]; uv[i]=Mathf.Abs(normal.x)>.5f?new Vector2(v.z,v.y)/2:Mathf.Abs(normal.y)>.5f?new Vector2(v.x,v.z)/2:new Vector2(v.x,v.y)/2; }
            mesh.uv=uv; go.GetComponent<MeshFilter>().sharedMesh=mesh;
        }
        static void B(string n,float x,float y,float z,float w,float h,float d,Material m) { Box(n,new Vector3(x,y,z),new Vector3(w,h,d),m); }
        static void Pipe(string n,Vector3 a,Vector3 b,float radius,Material m)
        {
            var o=GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(o.GetComponent<Collider>());
            o.name=n; o.transform.SetParent(root,false); o.transform.localPosition=(a+b)*.5f; o.transform.localRotation=Quaternion.FromToRotation(Vector3.up,b-a);
            o.transform.localScale=new Vector3(radius*2,(b-a).magnitude*.5f,radius*2); o.GetComponent<Renderer>().sharedMaterial=m;
        }
        static Material Pane(int f,int c,int side) { int v=(f*17+c*13+(side+1)*7)%11; return v<2?warm:v==3?soft:v%3==0?curtain:glass; }
        static void Window(float x,float y,float z,float w,float h,Material pane,Material trim,int side)
        {
            B("Inset glass",x,y,z,w-.12f,h-.12f,.035f,pane);
            for(int s=-1;s<=1;s+=2) { B("Window jamb",x+s*(w/2-.035f),y,z+side*.035f,.07f,h,.09f,trim); B("Window head and sill frame",x,y+s*(h/2-.035f),z+side*.035f,w,.07f,.09f,trim); }
            if(w>1.4f) B("Additional window mullion",x-w*.24f,y,z+side*.055f,.045f,h,.08f,trim);
            B("Window mullion",x+w*.12f,y,z+side*.055f,.055f,h,.08f,trim);
            B("Opening transom",x+w*.31f,y+h*.22f,z+side*.065f,w*.34f,.045f,.07f,trim);
            B("Metal sill",x,y-h/2-.04f,z+side*.18f,w+.16f,.055f,.42f,metal);
            B("Sill snow",x,y-h/2,z+side*.25f,w+.12f,.04f,.23f,snow);
        }
        static void Balcony(float x,float floorY,int f,int index)
        {
            float y=floorY+.02f,z=-5.12f; int style=(f+index*3)%4; bool enclosed=style<2; Material trim=style==0?wood:frame;
            B("Balcony slab",x,y,z,2.3f,.17f,1.36f,concrete);
            B("Balcony snow",x,y+.105f,z,2.25f,.04f,1.28f,snow);
            B("Front handrail",x,y+1.05f,-5.79f,2.3f,.055f,.055f,paint);
            for(int s=-1;s<=1;s+=2) {
                B("Side handrail",x+s*1.12f,y+1.05f,z,.055f,.055f,1.36f,paint);
                for(int k=0;k<6;k++) B("Side baluster",x+s*1.12f,y+.55f,-4.52f-k*.25f,.032f,1,.032f,paint);
            }
            for(int k=0;k<12;k++) B("Front baluster",x-1.1f+k*.2f,y+.55f,-5.79f,.035f,1,.035f,paint);
            if(enclosed) {
                B("Balcony lower cladding",x,y+.55f,-5.78f,2.23f,.9f,.055f,style==0?wood:paint);
                for(int k=0;k<14;k++) B("Cladding seam",x-1.08f+k*.166f,y+.55f,-5.82f,.018f,.86f,.018f,trim);
                for(int k=0;k<4;k++) Window(x-.84f+k*.56f,y+1.67f,-5.79f,.56f,1.2f,Pane(f,index,-1),trim,-1);
                for(int s=-1;s<=1;s+=2) {
                    B("Enclosure side glass",x+s*1.12f,y+1.67f,z,.04f,1.2f,1.3f,glass);
                    B("Enclosure corner",x+s*1.12f,y+1.62f,-5.8f,.06f,1.3f,.06f,trim);
                    B("Enclosure side panel",x+s*1.12f,y+.55f,z,.055f,.9f,1.3f,paint);
                }
                B("Balcony canopy",x,y+2.33f,z,2.4f,.08f,1.5f,metal); B("Canopy snow",x,y+2.4f,z,2.4f,.06f,1.5f,snow);
            }
        }
        public static GameObject Create(Transform parent,Vector3 position,Quaternion rotation)
        {
            Materials(); root=new GameObject(HouseName).transform; root.SetParent(parent,false); root.localPosition=position; root.localRotation=rotation;
            var collider=root.gameObject.AddComponent<BoxCollider>(); collider.center=new Vector3(0,7.45f,0); collider.size=new Vector3(42,14.9f,11);
            B("Foundation",0,.5f,0,30,1,9,concrete);
            B("Interior shadow core",0,7.85f,0,29.2f,13.7f,8,glass);
            for(int side=-1;side<=1;side+=2) {
                float z=side*4.3f;
                for(int f=0;f<5;f++) {
                    float bottom=1+f*2.75f, wy=bottom+1.35f;

                    for(int c=0;c<12;c++) {
                        float x=-13.75f+c*2.5f,w=c%4==1?1.1f:1.65f;
                        bool balcony=side==-1&&f>0&&c%4==2;
                        float low=balcony?.08f:.55f, high=2.15f, height=high-low, cy=bottom+(low+high)/2;
                        B("Brick spandrel",x,bottom+low/2,z,2.5f,low,.4f,brick);
                        B("Brick above windows",x,bottom+(high+2.75f)/2,z,2.5f,2.75f-high,.4f,brick);
                        B("Left reveal masonry",x-1.25f+(2.5f-w)/4,cy,z,(2.5f-w)/2,height,.4f,brick);
                        B("Right reveal masonry",x+1.25f-(2.5f-w)/4,cy,z,(2.5f-w)/2,height,.4f,brick);
                        Window(x,cy,side*4.19f,w,height,Pane(f,c,side),(c+f)%5==0?wood:frame,side);
                        if(side==-1&&f>0&&c%4==2) Balcony(x,bottom-.04f,f,c);
                    }
                }
                B("Brick cornice",0,14.82f,side*4.4f,30.25f,.22f,.55f,brick);
                B("Gutter",0,14.96f,side*4.79f,30.7f,.14f,.17f,metal);
                for(int c=0;c<3;c++) {
                    float x=-14.7f+c*14.7f;
                    Pipe("Rainwater downpipe",new Vector3(x,.5f,side*4.7f),new Vector3(x,14.95f,side*4.7f),.065f,metal);
                    for(int f=0;f<5;f++) B("Pipe bracket",x,1.3f+f*2.7f,side*4.61f,.22f,.06f,.22f,metal);
                    Pipe("Drain outlet",new Vector3(x,.5f,side*4.7f),new Vector3(x,.3f,side*4.99f),.065f,metal);
                }
            }
            for(int s=-1;s<=1;s+=2) {
                B("Brick end wall",s*14.8f,7.85f,0,.4f,13.7f,8.2f,brick);
                // Gable infill follows the roof, built as narrow bands.
                for(int k=0;k<24;k++) { float z=-4.5f+(k+.5f)*.375f,h=1.15f*(1-Mathf.Abs(z)/4.7f); B("Gable brick",s*14.8f,14.9f+h/2,z,.4f,h,.375f,brick); }
                float a=s*13.75f;
                for(int f=0;f<5;f++) B("Subtle end repair",s*15.006f,1.15f+f*.17f,-2.8f,.01f,.08f,.65f,concrete);
            }
            float slope=Mathf.Atan2(1.15f,4.7f)*Mathf.Rad2Deg;
            for(int s=-1;s<=1;s+=2) {
                var r=Box("Pitched standing seam roof",new Vector3(0,15.48f,s*2.35f),new Vector3(30.7f,.12f,4.84f),roof); r.transform.localRotation=Quaternion.Euler(s*slope,0,0);
                var sn=Box("Roof snow",new Vector3(0,15.56f,s*2.35f),new Vector3(30.65f,.065f,4.78f),snow); sn.transform.localRotation=r.transform.localRotation;
                for(int i=0;i<39;i++) { var seam=Box("Roof standing seam",new Vector3(-15.2f+i*.8f,15.6f,s*2.35f),new Vector3(.025f,.055f,4.85f),metal); seam.transform.localRotation=r.transform.localRotation; }
            }
            B("Ridge cap",0,16.13f,0,30.8f,.14f,.28f,metal);
            for(int e=0;e<3;e++) {
                float x=-11.25f+e*10;
                B("Entrance surround",x,1.6f,-4.63f,1.9f,2.85f,.35f,brick);
                B("Entrance door",x,1.5f,-4.83f,1.18f,2.15f,.09f,wood);
                B("Door panel",x,1.25f,-4.887f,.95f,1.38f,.025f,metal);
                B("Door handle",x+.4f,1.55f,-4.96f,.035f,.24f,.08f,frame);
                B("Intercom",x+.78f,1.65f,-4.84f,.13f,.24f,.06f,metal);
                B("Concrete entrance canopy",x,2.99f,-5.08f,2.35f,.18f,1.65f,concrete);
                B("Canopy snow",x,3.1f,-5.08f,2.35f,.06f,1.65f,snow);
                for(int k=0;k<3;k++) B("Entry step",x,.1f+k*.13f,-5.65f+k*.31f,2.05f,.2f+k*.26f,.65f,concrete);
                B("Porch lamp",x,2.7f,-4.9f,.22f,.17f,.13f,warm);
                B("Brick chimney",x,16.15f,.8f,1.05f,1.85f,.85f,brick); B("Chimney cap",x,17.1f,.8f,1.3f,.12f,1.08f,metal);
                Pipe("Vent pipe",new Vector3(x+3,15.6f,-1),new Vector3(x+3,16.65f,-1),.12f,metal);
                B("Vent hood",x+3,16.7f,-1,.42f,.07f,.42f,metal);
                float bx=x+3.1f;
                for(int k=0;k<4;k++) B("Bench seat slat",bx,.55f,-6.4f+k*.12f,1.7f,.07f,.095f,wood);
                for(int k=0;k<3;k++) B("Bench back slat",bx,.8f+k*.13f,-6.03f,1.7f,.1f,.055f,paint);
                for(int s=-1;s<=1;s+=2) B("Bench legs",bx+s*.65f,.38f,-6.22f,.06f,.65f,.42f,metal);
            }
            for(int side=-1;side<=1;side+=2) for(int k=0;k<9;k++) {
                float x=-13+k*3.2f;
                B("Basement vent",x,.5f,side*4.515f,.6f,.32f,.035f,glass);
                for(int j=0;j<6;j++) B("Vent grille",x-.25f+j*.1f,.5f,side*4.54f,.018f,.3f,.02f,metal);
                if(k%3==0) B("Repaired plinth",x+.85f,.55f,side*4.51f,.7f,.75f,.015f,concrete);
            }
            var temporary=root.GetComponentsInChildren<MeshFilter>().Select(f=>f.sharedMesh).Where(m=>!AssetDatabase.Contains(m)&&m.name.Contains("Clone")).Distinct().ToArray();
            ApartmentBlockBuilder.Combine(root,"Brick Concept 14"); foreach(var m in temporary) Object.DestroyImmediate(m);
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>()) {
                var mesh=filter.sharedMesh; var verts=mesh.vertices; var uv=mesh.uv; var normals=mesh.normals;
                for(int i=0;i<verts.Length;i++) { verts[i]=Vector3.Scale(verts[i],new Vector3(1.4f,1,11f/9));
                    if(filter.GetComponent<Renderer>().sharedMaterial==brick) { var v=verts[i]; var n=normals[i]; uv[i]=Mathf.Abs(n.x)>.5f?new Vector2(v.z,v.y)/2:Mathf.Abs(n.y)>.5f?new Vector2(v.x,v.z)/2:new Vector2(v.x,v.y)/2; }
                }
                mesh.vertices=verts; mesh.uv=uv; mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            }
            return root.gameObject;
        }
        [MenuItem("Driving/Buildings/Install concept brick house")]
        public static void Install()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode first");
            var old=GameObject.Find(HouseName); if(!old) throw new Exception("House 14 missing");
            Directory.CreateDirectory(Folder); Directory.CreateDirectory("Backups/BeforeBrickKhrushchevka");
            if(!File.Exists("Backups/BeforeBrickKhrushchevka/BeforeInstall.unity")) EditorSceneManager.SaveScene(old.scene,"Backups/BeforeBrickKhrushchevka/BeforeInstall.unity",true);
            var pos=old.transform.localPosition; var rot=old.transform.localRotation; var parent=old.transform.parent;
            var replacement=Create(parent,pos,rot);
            Object.DestroyImmediate(old);
            var prefab=PrefabUtility.SaveAsPrefabAssetAndConnect(replacement,Assets+"Brick Khrushchevka.prefab",InteractionMode.AutomatedAction);
            var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            world.nightWindows=parent.GetComponentsInChildren<Renderer>().Where(r=>r.sharedMaterial&&r.sharedMaterial.name.StartsWith("Apartment lit windows")).ToArray();
            world.ApplyLighting(); EditorUtility.SetDirty(world);
            EditorSceneManager.MarkSceneDirty(replacement.scene); EditorSceneManager.SaveScene(replacement.scene); AssetDatabase.SaveAssets();
            Check(); Selection.activeGameObject=replacement;
        }
        static void Require(bool value,string message) { if(!value) throw new Exception(message); }
        static void Check()
        {
            var house=GameObject.Find(HouseName); Require(house,"House missing");
            Require(house.GetComponent<BoxCollider>()&&house.GetComponent<BoxCollider>().size==new Vector3(42,14.9f,11),"Collision bounds");
            Require(Vector3.Distance(house.transform.localPosition,new Vector3(23,0,-26))<.01f,"House moved");
            var filters=house.GetComponentsInChildren<MeshFilter>(); Require(filters.Length>8,"Missing model meshes");
            Require(filters.All(f=>f.sharedMesh&&f.sharedMesh.vertexCount>0&&f.GetComponent<Renderer>().sharedMaterial),"Missing mesh or material");
            var world=Object.FindFirstObjectByType<WorldAtmosphere>(); Require(world.nightWindows.All(r=>r),"Stale night-window reference");
            Require(house.GetComponentsInChildren<Renderer>().Where(r=>r.sharedMaterial.name.StartsWith("Apartment lit windows")).All(r=>world.nightWindows.Contains(r)),"New windows not registered");
            Require(GameObject.Find("Five-storey block · 12"),"Panel house missing");
            File.WriteAllText(Folder+"checks.txt","PASS: persistent meshes, materials, unchanged position, 42x11 collision footprint, night-window references, panel house preserved.\nMeshes="+filters.Length+"; triangles="+filters.Sum(f=>f.sharedMesh.triangles.Length/3)+"; playMode="+EditorApplication.isPlaying);
        }
        static void ModelPreview()
        {
            var house=GameObject.Find(HouseName); var renderers=house.GetComponentsInChildren<Renderer>();
            var layers=renderers.Select(r=>r.gameObject.layer).ToArray();
            var lights=Object.FindObjectsByType<Light>(FindObjectsSortMode.None); var enabled=lights.Select(l=>l.enabled).ToArray();
            var oldAmbient=RenderSettings.ambientMode; var oldColor=RenderSettings.ambientLight;
            var camGo=new GameObject("Asset preview"); var cam=camGo.AddComponent<Camera>(); cam.enabled=false; cam.cullingMask=1<<31;
            cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=new Color(.64f,.69f,.73f); cam.fieldOfView=42;
            cam.transform.position=house.transform.TransformPoint(new Vector3(31,17,-52)); cam.transform.LookAt(house.transform.TransformPoint(new Vector3(0,8,0)));
            var lightGo=new GameObject("Asset key"); var key=lightGo.AddComponent<Light>(); key.type=LightType.Directional; key.intensity=1.25f; key.shadows=LightShadows.Soft;
            key.transform.rotation=house.transform.rotation*Quaternion.Euler(40,-25,0);
            var rt=new RenderTexture(1800,1100,24); var previous=RenderTexture.active; var image=new Texture2D(1800,1100,TextureFormat.RGB24,false);
            try {
                for(int i=0;i<renderers.Length;i++) renderers[i].gameObject.layer=31;
                foreach(var l in lights) l.enabled=false;
                RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight=new Color(.5f,.52f,.56f);
                cam.targetTexture=rt; cam.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,1800,1100),0,0); image.Apply(); File.WriteAllBytes(Folder+"model.png",image.EncodeToPNG());
            } finally {
                for(int i=0;i<renderers.Length;i++) renderers[i].gameObject.layer=layers[i]; for(int i=0;i<lights.Length;i++) lights[i].enabled=enabled[i];
                RenderSettings.ambientMode=oldAmbient; RenderSettings.ambientLight=oldColor;
                cam.targetTexture=null; RenderTexture.active=previous; Object.DestroyImmediate(rt); Object.DestroyImmediate(image); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
            }
        }
        static void Preview()
        {
            var house=GameObject.Find(HouseName); var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            float hour=world.hour; var go=new GameObject("Brick preview camera"); var camera=go.AddComponent<Camera>();
            camera.enabled=false; camera.fieldOfView=48; camera.nearClipPlane=.1f; camera.farClipPlane=300;
            camera.transform.position=house.transform.TransformPoint(new Vector3(33,20,-49)); camera.transform.LookAt(house.transform.TransformPoint(new Vector3(0,7.4f,0)));
            var rt=new RenderTexture(1600,1000,24); var previous=RenderTexture.active; var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);
            try { foreach(var h in new[]{15f,0f}) { world.hour=h; world.ApplyLighting(); camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,1600,1000),0,0); image.Apply(); File.WriteAllBytes(Folder+(h==15?"day.png":"night.png"),image.EncodeToPNG()); } }
            finally { world.hour=hour; world.ApplyLighting(); camera.targetTexture=null; RenderTexture.active=previous; Object.DestroyImmediate(rt); Object.DestroyImmediate(image); Object.DestroyImmediate(go); }
        }
    }
}
