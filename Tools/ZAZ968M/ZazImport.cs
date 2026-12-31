// Editor-only importer. Copy with ZazWeather.cs into Assets/Driving/Editor.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Driving;
using Object = UnityEngine.Object;

public static class ZazImport
{
    const string Dir = "Assets/Driving/Models/ZAZ968M/";
    const string Fbx = Dir + "ZAZ968M.fbx";
    const string Audio = "Assets/Driving/Audio/ZAZ968M/";
    const string Prefab = Dir + "ZAZ968M Parked.prefab";
    [Serializable] class Finish { public string name; public float[] color; public float metal, rough; }
    [Serializable] class Finishes { public Finish[] items; }
    static readonly Dictionary<string, Transform> nodes = new();
    static readonly Dictionary<string, Material> materials = new();

    static void Set(Component c, string name, Object value)
    {
        var so = new SerializedObject(c);
        so.FindProperty(name).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static Material FinishAsset(string key, string name, Color color, float metal, float rough)
    {
        string shader = key switch
        {
            "Paint" => "Driving/Vehicle enamel",
            "Glass" => "Driving/Vehicle Glass",
            "TireRubber" => "Driving/Winter tyre",
            "FlutedGlass" => "Driving/Fluted headlight glass",
            "RedLens" or "AmberLens" or "ClearLens" or "RubyReflector" => "Driving/Amber indicator",
            _ => "Standard"
        };
        var mat = new Material(Shader.Find(shader)) { name = name };
        if (key == "Glass") color = new Color(.27f, .345f, .38f, .19f);
        if (key == "FlutedGlass") color = new Color(.74f, .79f, .84f, .34f);
        mat.color = color;
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metal);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 1 - rough);
        if (mat.HasProperty("_LensXY")) mat.SetFloat("_LensXY", 1);
        if (key == "ZC_Dials") mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "Dials.png");
        if (key == "TireRubber")
        {
            mat.SetFloat("_TreadRadius", .302f);
            mat.SetTexture("_Tread", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Driving/Materials/Vehicles/Winter tread.png"));
        }
        var path = Dir + name + ".mat";
        var old = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (old) { EditorUtility.CopySerialized(mat, old); Object.DestroyImmediate(mat); mat = old; }
        else AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static void Geometry(Transform model)
    {
        nodes.Clear(); materials.Clear();
        var importer = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        importer.isReadable = true;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        importer.SaveAndReimport();
        foreach (var f in JsonUtility.FromJson<Finishes>(File.ReadAllText("Artifacts/ZAZ968M/materials.json")).items)
        {
            var c = f.color;
            materials[f.name] = FinishAsset(f.name, f.name == "Paint" ? "Охра" : f.name,
                new Color(c[0], c[1], c[2], c[3]).gamma, f.metal, f.rough);
        }
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        foreach (var filter in source.GetComponentsInChildren<MeshFilter>())
        {
            string key = filter.name;
            var t = nodes[key] = new GameObject(key).transform;
            t.SetParent(model, false);
            t.localPosition = filter.transform.position;
            t.localRotation = filter.transform.rotation;
            t.localScale = filter.transform.lossyScale;
            var mesh = filter.sharedMesh;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterials = filter.GetComponent<Renderer>().sharedMaterials.Select(m => materials[m.name]).ToArray();
            if (key.StartsWith("Headlight_")) t.name = "Headlight";
            if (key.StartsWith("Tail light_")) t.name = "Tail light";
            if (key.StartsWith("Reverse light_")) t.name = "Reverse light";
            if (key.StartsWith("Running_")) t.name = "TailLamp_" + key[^1];
            if (key.StartsWith("Tire_")) t.name = "Tire";
            if (key == "Body" || key == "WheelFront_L" || key == "Trunk")
                Debug.Log($"ZAZ {key}: {t.position:F4} {t.eulerAngles} {t.lossyScale} {mesh.bounds}");
        }
        if (Vector3.Distance(nodes["WheelFront_L"].position, new Vector3(-.614f, .302f, 1.08f)) > .001f)
            throw new Exception("FBX axes");
        foreach (var side in new[] { "L", "R" })
        {
            foreach (var part in new[] { "Glass_Door_", "Glass_Vent_", "DoorCard_", "Handle_", "Mirror_" })
                if (nodes.TryGetValue(part + side, out var child)) child.SetParent(nodes["Door_Front_" + side], true);
            foreach (var axle in new[] { "Front", "Rear" })
                nodes["Tire_" + axle[0] + side].SetParent(nodes["Wheel" + axle + "_" + side], true);
            nodes["HeadlightShell_" + side].SetParent(nodes["Headlight_" + side], true);
        }
        foreach (var part in new[] { "Trunk", "Hood" }) nodes[part + "_Fittings"].SetParent(nodes[part], true);
    }

    static void Configure(VehicleController car)
    {
        car.body.mass = 840;
        car.body.centerOfMass = car.centerOfMass = new Vector3(0, .485f, -.21f);
        car.frontWheelDrive = false;
        car.lowSpeedSteer = 29; car.highSpeedSteer = 8; car.antiRoll = 2650;
        car.rearWheelTorque = 464; // 74 Nm x 3.8 x 4.125 x 0.80 / 2
        car.maxSpeedKph = 118; car.reverseMaxKph = 26;
        car.brakeTorque = 1410; car.handbrakeTorque = 2000;
        car.aerodynamicDrag = .485f;
        var cfg = new SerializedObject(car);
        var gears = cfg.FindProperty("forwardGears");
        float[] ratios = { 3.8f, 2.118f, 1.409f, .964f };
        gears.arraySize = ratios.Length;
        for (int i = 0; i < ratios.Length; i++) gears.GetArrayElementAtIndex(i).floatValue = ratios[i];
        void Tune(string key, float v) => cfg.FindProperty(key).floatValue = v;
        Tune("idleRpm", 800); Tune("finalDrive", 4.125f); Tune("reverseRatio", 4.156f);
        Tune("upshiftRpm", 4100); Tune("limiterStart", 4220); Tune("limiterEnd", 4450); Tune("speedFadeStart", .986f);
        cfg.FindProperty("relativeTorque").animationCurveValue = new AnimationCurve(
            new Keyframe(800, .64f), new Keyframe(1500, .84f), new Keyframe(2700, 1), new Keyframe(3200, .99f), new Keyframe(4200, .904f));
        cfg.ApplyModifiedPropertiesWithoutUndo();
        var body = car.GetComponent<BoxCollider>();
        body.center = new Vector3(0, .805f, -.0825f);
        body.size = new Vector3(1.46f, 1.09f, 3.765f);
        var view = car.GetComponent<VehicleVisuals>();
        view.visuals = new[] { "WheelFront_L", "WheelFront_R", "WheelRear_L", "WheelRear_R" }.Select(n => nodes[n]).ToArray();
        view.wheels = car.wheels; view.preserveImportedOrientation = true;
        for (int i = 0; i < 4; i++)
        {
            var wc = car.wheels[i];
            var p = view.visuals[i].localPosition;
            wc.transform.localPosition = new Vector3(p.x, .342f, p.z);
            wc.radius = .302f; wc.mass = 13; wc.suspensionDistance = .16f;
            wc.suspensionSpring = new JointSpring { spring = i < 2 ? 29000 : 41000, damper = i < 2 ? 2650 : 3400, targetPosition = .74f };
            wc.forceAppPointDistance = .19f;
            wc.wheelDampingRate = .136f;
            var grip = wc.forwardFriction;
            grip.stiffness = .82f;
            wc.forwardFriction = grip;
        }
    }

    static void Wipers(VehicleInteractions v, Transform model)
    {
        var clip = new AnimationClip { name = "ZAZ Wiper Sweep", legacy = true, frameRate = 30 };
        foreach (string side in new[] { "L", "R" })
        {
            var open = Quaternion.AngleAxis(-72, new Vector3(0, .78f, 1).normalized);
            for (int i = 0; i < 4; i++)
                clip.SetCurve("Wiper_" + side, typeof(Transform), "localRotation." + "xyzw"[i], AnimationCurve.Linear(0, Quaternion.identity[i], 1, open[i]));
        }
        clip.EnsureQuaternionContinuity();
        var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(Dir + "Sweep.anim");
        if (saved) { EditorUtility.CopySerialized(clip, saved); Object.DestroyImmediate(clip); clip = saved; }
        else AssetDatabase.CreateAsset(clip, Dir + "Sweep.anim");
        Set(v, "wiperRig", model); Set(v, "wiperSweep", clip);
    }

    static void Lighting(GameObject root, VehicleInteractions i)
    {
        Renderer[] Pair(string key) => new[] { "L", "R" }.Select(s => nodes[key + "_" + s].GetComponent<Renderer>()).ToArray();
        var fx = root.GetComponent<VehicleEffects>();
        fx.brakeLenses = Pair("Tail light");
        fx.runningLenses = Pair("Running");
        fx.reverseLenses = Pair("Reverse light");
        fx.exhaust.transform.localPosition = new Vector3(-.485f, .234f, -1.96f);
        i.indicatorLenses = Pair("PositionLamp").Concat(Pair("RearIndicator")).Concat(Pair("SideMarker")).ToArray();
        var lights = root.GetComponentsInChildren<Light>(true);
        Light[] Lights(string key) => lights.Where(l => l.name == key).OrderBy(l => l.transform.localPosition.x).ToArray();
        fx.brakeLights = Lights("Brake glow");
        fx.reverseLights = Lights("Reverse glow");
        i.indicatorLights = Lights("Indicator glow").Concat(Lights("Rear indicator glow")).ToArray();
        foreach (var l in lights)
        {
            float s = Mathf.Sign(l.transform.localPosition.x);
            switch (l.name)
            {
                case "Headlight beam": l.transform.localPosition = new Vector3(.578f * s, .704f, 1.707f); break;
                case "Brake glow": l.transform.localPosition = new Vector3(.472f * s, .689f, -1.99f); break;
                case "Reverse glow": l.transform.localPosition = new Vector3(.49f * s, .65f, -1.99f); break;
                case "Rear indicator glow": l.transform.localPosition = new Vector3(.617f * s, .69f, -1.99f); break;
                case "Indicator glow": l.transform.localPosition = new Vector3(.36f * s, .704f, 1.69f); break;
            }
        }
        var paint = root.GetComponent<VehiclePaint>();
        var beacon = root.GetComponentInChildren<VehicleLightbar>(true);
        Set(paint, "lightbarPaint", null); Set(paint, "lightbar", null);
        if (beacon) Object.DestroyImmediate(beacon.gameObject);
        paint.palette = new[]{materials["Paint"],
            FinishAsset("Paint","Серо-белый",new Color(.84f,.835f,.775f),.1f,.27f),
            FinishAsset("Paint","Светло-зелёный",new Color(.57f,.735f,.637f),.1f,.27f),
            FinishAsset("Paint","Жёлтый",new Color(1f,.76f,.065f),.1f,.27f)};
        paint.Apply(0);
    }
    public static void Build()
    {
        var donor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab");
        var root = Object.Instantiate(donor);
        root.name = "ZAZ968M Parked"; root.SetActive(false);
        var rt = root.transform;
        rt.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var key in new[] { "GAZ3102", "Windshield wipers" })
            Object.DestroyImmediate(rt.Find(key).gameObject);
        var model = new GameObject("ZAZ968M").transform;
        model.SetParent(rt, false);
        Geometry(model);
        Configure(root.GetComponent<VehicleController>());
        var v = root.GetComponent<VehicleInteractions>();
        v.panels = new[] { nodes["Door_Front_L"], nodes["Door_Front_R"], null, null, nodes["Hood"], nodes["Trunk"] };
        v.windows = new[] { nodes["Glass_Door_L"], nodes["Glass_Door_R"] };
        v.vents = new[] { nodes["Glass_Vent_L"], nodes["Glass_Vent_R"] };
        v.rearEngine = true; v.rearSwingAngle = 0; v.hoodOpenAngle = -62;
        v.driverWheel = nodes["Steering_Wheel"];
        v.useW140DrivingPose = false;
        v.driverSeatOffset = new Vector3(-.315f, .515f, -.105f) - v.panels[0].position - new Vector3(.34f, -.195f, -.63f);
        v.seatedHipAdjustment = Vector3.zero;
        v.wheelWristOffset = new Vector3(.179f, .055f, .027f);
        Wipers(v, model);
        Lighting(root, v);
        var damage = new SerializedObject(root.GetComponent<VehicleDamage>());
        damage.FindProperty("separateRearGlass").boolValue = true;
        damage.ApplyModifiedPropertiesWithoutUndo();
        var audio = root.GetComponent<VehicleAudio>();
        audio.engineBank = AssetDatabase.LoadAssetAtPath<EngineSoundBank>(Audio + "ZAZ968M Engine.asset");
        audio.ignitionClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "MeMZ968Start.wav");
        audio.idleEngine.transform.localPosition = audio.loadedEngine.transform.localPosition = new Vector3(0, .54f, -1.53f);
        audio.idleEngine.clip = null; audio.loadedEngine.clip = null;
        if (!audio.engineBank || !audio.ignitionClip) throw new Exception("Missing engine");
        ZazWeather.Apply(root);
        root.SetActive(true);
        AssetDatabase.SaveAssets();
        var asset = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
        if (!asset) throw new Exception("ZAZ save failed");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long id);
        Debug.Log($"ZAZ SAVED {guid} {id} {model.GetComponentsInChildren<MeshFilter>().Length} parts");
        Object.DestroyImmediate(root);
        VehicleLodBuilder.Build();
    }
}
