// Copy into the validation project's Assets/Driving/Editor only. See README.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Driving;
using Object = UnityEngine.Object;

public static class UazImport
{
    const string Dir="Assets/Driving/Models/UAZ31512/";
    static BinaryReader input;
    static float F()=>input.ReadSingle();
    static int I()=>input.ReadInt32();
    static string S()=>Encoding.UTF8.GetString(input.ReadBytes(I()));
    static Vector3 Point()=>new Vector3(F(),F(),F());
    static readonly Dictionary<string,Transform> nodes=new();
    static readonly Dictionary<string,Material> palette=new();
    static void Set(Component c,string name,Object value)
    {
        var so=new SerializedObject(c);
        so.FindProperty(name).objectReferenceValue=value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
    static void Configure(VehicleController car)
    {
        car.body.mass=1870;
        car.body.centerOfMass=car.centerOfMass=new Vector3(0,.733f,.018f);
        car.frontWheelDrive=false;
        car.lowSpeedSteer=32;car.highSpeedSteer=10;car.antiRoll=5100;
        car.rearWheelTorque=1498; // 172 Nm * 4.12 * 5.125 * .825 / 2
        car.maxSpeedKph=118;car.reverseMaxKph=23;
        car.brakeTorque=3360;car.handbrakeTorque=4500;
        car.aerodynamicDrag=.88f;
        var cfg=new SerializedObject(car);
        var gears=cfg.FindProperty("forwardGears");
        float[] ratios={4.12f,2.64f,1.58f,1f};
        gears.arraySize=ratios.Length;
        for(int i=0;i<ratios.Length;i++)gears.GetArrayElementAtIndex(i).floatValue=ratios[i];
        void Tune(string key,float v)=>cfg.FindProperty(key).floatValue=v;
        Tune("idleRpm",700);Tune("finalDrive",5.125f);Tune("reverseRatio",5.224f);
        Tune("upshiftRpm",3670);Tune("limiterStart",3890);Tune("limiterEnd",4000);
        cfg.FindProperty("relativeTorque").animationCurveValue=new AnimationCurve(
            new Keyframe(700,.69f),new Keyframe(1350,.892f),new Keyframe(2200,1),new Keyframe(2850,.99f),new Keyframe(4000,.915f));
        cfg.ApplyModifiedPropertiesWithoutUndo();
        var body=car.GetComponent<BoxCollider>();
        body.center=new Vector3(0,1.095f,-.015f);
        body.size=new Vector3(1.743f,1.46f,3.763f);
        var view=car.GetComponent<VehicleVisuals>();
        view.visuals=new[]{"WheelFront_L","WheelFront_R","WheelRear_L","WheelRear_R"}.Select(n=>nodes[n]).ToArray();
        view.wheels=car.wheels;view.preserveImportedOrientation=true;
        for(int i=0;i<4;i++)
        {
            var wc=car.wheels[i];
            var p=view.visuals[i].localPosition;
            wc.transform.localPosition=new Vector3(p.x,.429f,p.z);
            wc.radius=.384f;wc.mass=32;wc.suspensionDistance=.22f;
            wc.suspensionSpring=new JointSpring{spring=61000,damper=5800,targetPosition=.5f};
            wc.forceAppPointDistance=.25f;
        }
    }
    static Material ReadMat(int id)
    {
        var name=S();
        var col=new Color(F(),F(),F(),F());
        float metal=F(),rough=F();
        var tex=S();
        bool coated=name.StartsWith("ППС");
        bool glass=name.StartsWith("Триплекс");
        var shader=Shader.Find(coated?"Driving/Vehicle enamel":glass?"Driving/Vehicle Glass":"Standard");
        var mat=new Material(shader);
        mat.color=glass?new Color(.285f,.37f,.41f,.177f):col.gamma;
        if(coated)mat.SetFloat("_TopGrime",.9f);
        if(mat.HasProperty("_Metallic"))mat.SetFloat("_Metallic",metal);
        mat.SetFloat("_Glossiness",1-rough);
        if(tex.Length>0)
        {
            var image=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+"Textures/"+tex);
            if(!image)throw new Exception(tex);
            mat.color=Color.white;
            if(coated)
            {
                mat.EnableKeyword("_SIDE_LIVERY");
                mat.SetFloat("_SideLivery",1);
                mat.SetFloat("_PaintAtlas",1);
                mat.SetTexture("_SideMask",image);
            }
            else mat.mainTexture=image;
        }
        if(name.StartsWith("УМ |")&&!coated)mat.EnableKeyword("_EMISSION");
        mat.name=name;
        string stem=name.Replace("|","-");
        string path=Dir+stem+".mat";
        var old=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(old){EditorUtility.CopySerialized(mat,old);Object.DestroyImmediate(mat);mat=old;}
        else AssetDatabase.CreateAsset(mat,path);
        if(coated)palette[name]=mat;
        return mat;
    }
    static Transform ReadPart(Material[] mats, Transform model)
    {
        string name=S(),parent=S();
        Vector3 origin=Point();
        var transform=new GameObject(name).transform;
        transform.SetParent(model,false);
        transform.localPosition=origin;
        if(parent.Length>0)transform.SetParent(nodes[parent],true);
        nodes[parent.Length>0?parent+"/"+name:name]=transform;
        var m=new Mesh{name=name};
        int count=I(),subs=I();
        var pts=new Vector3[count];var ns=new Vector3[count];var uv=new Vector2[count];
        for(int i=0;i<count;i++){pts[i]=Point();ns[i]=Point();uv[i]=new Vector2(F(),F());}
        m.vertices=pts;m.normals=ns;m.uv=uv;m.subMeshCount=subs;
        var materials=new Material[subs];
        for(int i=0;i<subs;i++)
        {
            materials[i]=mats[I()];
            var indices=new int[I()];
            for(int j=0;j<indices.Length;j++)indices[j]=I();
            m.SetTriangles(indices,i,false);
        }
        m.RecalculateBounds();
        m.RecalculateTangents();
        string path=Dir+"Meshes/"+parent+(parent.Length>0?"-":"")+name+".asset";
        var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(old){EditorUtility.CopySerialized(m,old);Object.DestroyImmediate(m);m=old;}
        else AssetDatabase.CreateAsset(m,path);
        transform.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
        transform.gameObject.AddComponent<MeshRenderer>().sharedMaterials=materials;
        if(name.StartsWith("Headlight_"))transform.name="Headlight";
        if(name.StartsWith("Tail light_"))transform.name="Tail light";
        return transform;
    }
    static void Wipers(VehicleInteractions v,Transform model)
    {
        var clip=new AnimationClip{name="UM Wiper Sweep",legacy=true,frameRate=30};
        foreach(string side in new[]{"L","R"})
        {
            string key="Wiper_"+side;
            var axis=new Vector3(0,.392f,.92f).normalized;
            var open=Quaternion.AngleAxis(-64,axis);
            for(int i=0;i<4;i++)
            {
                var curve=AnimationCurve.Linear(0,Quaternion.identity[i],1,open[i]);
                clip.SetCurve(key,typeof(Transform),"localRotation."+"xyzw"[i],curve);
            }
        }
        clip.EnsureQuaternionContinuity();
        AssetDatabase.CreateAsset(clip,Dir+"Sweep.anim");
        Set(v,"wiperRig",model);Set(v,"wiperSweep",clip);
    }
    static void Lighting(GameObject root,VehicleInteractions i)
    {
        Renderer R(string n)=>nodes[n].GetComponent<Renderer>();
        var fx=root.GetComponent<VehicleEffects>();
        fx.brakeLenses=new[]{R("Tail light_L"),R("Tail light_R")};
        fx.runningLenses=new[]{R("Running_L"),R("Running_R")};
        fx.reverseLenses=Array.Empty<Renderer>();
        foreach(var l in fx.reverseLights)if(l)Object.DestroyImmediate(l.gameObject);
        fx.reverseLights=Array.Empty<Light>();
        fx.exhaust.transform.localPosition=new Vector3(-.515f,.345f,-1.84f);
        i.indicatorLenses=new[]{R("PositionLamp_L"),R("PositionLamp_R"),R("RearIndicator_L"),R("RearIndicator_R"),
            R("Hood/SideMarker_L"),R("Hood/SideMarker_R")};
        foreach(var l in root.GetComponentsInChildren<Light>(true))
        {
            float s=Mathf.Sign(l.transform.localPosition.x);
            switch(l.name)
            {
                case "Headlight beam":l.transform.localPosition=new Vector3(.568f*s,.925f,1.835f); break;
                case "Brake glow":l.transform.localPosition=new Vector3(.728f*s,.842f,-1.895f); break;
                case "Rear indicator glow":l.transform.localPosition=new Vector3(.728f*s,.916f,-1.895f); break;
                case "Indicator glow":l.transform.localPosition=new Vector3(.595f*s,.746f,1.824f); break;
            }
        }
        var beacon=root.GetComponentInChildren<VehicleLightbar>(true);
        beacon.gameObject.SetActive(true);
        beacon.transform.localPosition=new Vector3(0,1.995f,-.177f);
        var siren=new SerializedObject(beacon);
        siren.FindProperty("playSiren").boolValue=true;
        siren.ApplyModifiedPropertiesWithoutUndo();
        var paint=root.GetComponent<VehiclePaint>();
        Set(paint,"lightbarPaint",null);
        paint.palette=new[]{palette["ППС • Белый"],palette["ППС • Коричневый"]};
        paint.Apply(0);
    }
    public static void Build()
    {
        var donor=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab");
        var root=Object.Instantiate(donor);
        root.name="UAZ31512Parked";root.SetActive(false);
        var rt=root.transform;
        rt.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        foreach(var key in new[]{"GAZ3102","Windshield wipers"})
            Object.DestroyImmediate(rt.Find(key).gameObject);
        var model=new GameObject("UAZ31512").transform;
        model.SetParent(rt,false);
        nodes.Clear();palette.Clear();
        using(input=new BinaryReader(File.OpenRead("Uaz.meshbin")))
        {
            var mats=Enumerable.Range(0,I()).Select(ReadMat).ToArray();
            int n=I();
            for(int i=0;i<n;i++)ReadPart(mats,model);
        }
        var car=root.GetComponent<VehicleController>();
        Configure(car);
        var v=root.GetComponent<VehicleInteractions>();
        v.panels=new[]{"Door_Front_L","Door_Front_R","Door_Rear_L","Door_Rear_R","Hood","Trunk"}.Select(key=>nodes[key]).ToArray();
        v.windows=v.vents=Array.Empty<Transform>();
        // Front is +Z. A rear-hinged hood lifts with negative pitch around +X.
        v.rearSwingAngle=-96;v.hoodOpenAngle=-62;
        v.driverWheel=nodes["Steering_Wheel"];
        v.useW140DrivingPose=false;
        v.useUazDrivingPose=true;
        v.driverSeatOffset=new Vector3(.102f,.317f,.161f);
        v.seatedHipAdjustment=Vector3.zero;
        v.wheelWristOffset=new Vector3(.188f,.067f,-.001f);
        Wipers(v,model);
        Lighting(root,v);
        var bank=root.GetComponent<VehicleAudio>();
        bank.engineBank=AssetDatabase.LoadAssetAtPath<EngineSoundBank>("Assets/Driving/Audio/UAZ31512/UAZ31512 Engine.asset");
        bank.ignitionClip=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Driving/Audio/UAZ31512/UMZ4178Start.wav");
        bank.idleEngine.clip=null;bank.loadedEngine.clip=null;
        if(!bank.engineBank||!bank.ignitionClip)throw new Exception("Missing engine");
        UazWeather.Apply(root);
        root.SetActive(true);
        AssetDatabase.SaveAssets();
        var asset=PrefabUtility.SaveAsPrefabAsset(root,Dir+"UAZ31512Parked.prefab");
        if(!asset)throw new Exception("UAZ save failed");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset,out string guid,out long id);
        Debug.Log($"UAZ SAVED {guid} {id} {model.GetComponentsInChildren<MeshFilter>().Length} parts");
        Object.DestroyImmediate(root);
    }
}
