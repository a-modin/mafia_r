// Editor-only importer. Copy with ZjWeather.cs into Assets/Driving/Editor.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Driving;
using Object = UnityEngine.Object;

public static class ZjImport
{
    const string Dir = "Assets/Driving/Models/ZJ/";
    const string Fbx = Dir + "ZJ.fbx";
    const string Audio = "Assets/Driving/Audio/";
    const string Prefab = Dir + "ZJ Parked.prefab";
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
        if (key == "Paint" && name.StartsWith("PJN")) color = new Color(.322f, .356f, .249f);
        mat.color = color;
        if (mat.HasProperty("_Pearl")) mat.SetFloat("_Pearl", metal);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metal);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 1 - rough);
        if (mat.HasProperty("_LensXY")) mat.SetFloat("_LensXY", 1);
        if (key == "FlutedGlass") mat.SetFloat("_ReflectorSpacing", 0f);
        if (key == "ZJ_Dials") mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "ZJDials.png");
        if (key == "ZJ wheel liner")
        {
            mat.SetFloat("_SpecularHighlights", 0);
            mat.SetFloat("_GlossyReflections", 0);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
        }
        if (key == "TireRubber")
        {
            mat.SetFloat("_TreadRadius", .3607f);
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
        foreach (var f in JsonUtility.FromJson<Finishes>(File.ReadAllText("Artifacts/ZJ/materials.json")).items)
        {
            var c = f.color;
            materials[f.name] = FinishAsset(f.name, f.name == "Paint" ? "PJN Moss Green Pearl" : f.name,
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
                Debug.Log($"ZJ {key}: {t.position:F4} {t.eulerAngles} {t.lossyScale} {mesh.bounds}");
        }
        if (Vector3.Distance(nodes["WheelFront_L"].position, new Vector3(-.7365f, .3607f, 1.345f)) > .001f)
            throw new Exception("FBX axes");
        foreach (var side in new[] { "L", "R" })
        {
            foreach (var row in new[] { "Front", "Rear" })
            {
                var door = nodes["Door_" + row + "_" + side];
                foreach (var part in new[] { "Glass_Door_", "DoorCard_", "Handle_" })
                    nodes[part + row[0] + side].SetParent(door, true);
                if (row == "Front")
                {
                    nodes["Mirror_" + side].SetParent(door, true);
                    nodes["Trim_F" + side].SetParent(door, true);
                }
            }
            foreach (var axle in new[] { "Front", "Rear" })
                nodes["Tire_" + axle[0] + side].SetParent(nodes["Wheel" + axle + "_" + side], true);
            foreach (var fog in new[] { "Fog_", "FogShell_" })
                nodes[fog + side].SetParent(nodes["Bumper_Front"], true);
            nodes["HeadlightShell_" + side].SetParent(nodes["Headlight_" + side], true);
        }
        foreach (var part in new[] { "Trunk", "Hood" })
            if (nodes.TryGetValue(part + "_Fittings", out var trim)) trim.SetParent(nodes[part], true);
        nodes["Plate_Frame_Rear"].SetParent(nodes["Trunk"], true);
        nodes["StopStrip"].SetParent(nodes["Trunk"], true);
        nodes["Glass_Rear"].SetParent(nodes["Trunk"], true);
    }

    static void Configure(VehicleController car)
    {
        car.body.mass = 1783;
        car.body.centerOfMass = car.centerOfMass = new Vector3(0, .65f, .094f);
        car.frontWheelDrive = false;
        car.allWheelDrive = true;
        car.lowSpeedSteer = 32; car.highSpeedSteer = 8; car.antiRoll = 7850;
        car.rearWheelTorque = 857; // 407 Nm x 2.74 x 3.73 x .824 / 4
        car.maxSpeedKph = 185; car.reverseMaxKph = 42;
        car.brakeTorque = 1510; car.handbrakeTorque = 4500;
        car.aerodynamicDrag = .68f;
        var cfg = new SerializedObject(car);
        var gears = cfg.FindProperty("forwardGears");
        float[] ratios = { 2.74f, 1.54f, 1f, .69f };
        gears.arraySize = ratios.Length;
        for (int i = 0; i < ratios.Length; i++) gears.GetArrayElementAtIndex(i).floatValue = ratios[i];
        void Tune(string key, float v) => cfg.FindProperty(key).floatValue = v;
        Tune("idleRpm", 700); Tune("finalDrive", 3.73f); Tune("reverseRatio", 2.21f);
        Tune("upshiftRpm", 4750); Tune("downshiftRpm", 1600);
        Tune("limiterStart", 5000); Tune("limiterEnd", 5250); Tune("speedFadeStart", .987f);
        cfg.FindProperty("relativeTorque").animationCurveValue = new AnimationCurve(
            new Keyframe(700, .60f), new Keyframe(1300, .85f), new Keyframe(1900, .94f),
            new Keyframe(3200, 1), new Keyframe(3800, .96f), new Keyframe(4400, .875f), new Keyframe(5100, .7f));
        cfg.ApplyModifiedPropertiesWithoutUndo();
        var body = car.GetComponent<BoxCollider>();
        body.center = new Vector3(0, .991f, -.095f);
        body.size = new Vector3(1.75f, 1.277f, 4.5f);
        var view = car.GetComponent<VehicleVisuals>();
        view.visuals = new[] { "WheelFront_L", "WheelFront_R", "WheelRear_L", "WheelRear_R" }.Select(n => nodes[n]).ToArray();
        view.wheels = car.wheels; view.preserveImportedOrientation = true;
        for (int i = 0; i < 4; i++)
        {
            var wc = car.wheels[i];
            var p = view.visuals[i].localPosition;
            wc.transform.localPosition = new Vector3(p.x, .425f, p.z);
            wc.radius = .3607f; wc.mass = 28; wc.suspensionDistance = .224f;
            wc.suspensionSpring = new JointSpring { spring = i < 2 ? 51200 : 44500, damper = i < 2 ? 4390 : 3880, targetPosition = .68f };
            wc.forceAppPointDistance = .336f;
            wc.wheelDampingRate = .235f;
            var grip = wc.forwardFriction;
            grip.stiffness = .86f;
            wc.forwardFriction = grip;
        }
    }

    static void Wipers(VehicleInteractions v, Transform model)
    {
        var clip = new AnimationClip { name = "ZJ Wiper Sweep", legacy = true, frameRate = 30 };
        foreach (string side in new[] { "L", "R" })
        {
            string key = "Wiper_" + side;
            var normal = new Vector3(.165f * nodes[key].localPosition.x, .577f/.426f, 1).normalized;
            var up = new Vector3(0, 1, -.577f/.426f).normalized;
            var curves = Enumerable.Range(0,4).Select(_ => new AnimationCurve()).ToArray();
            for (int j = 0; j <= 16; j++)
            {
                float t = j/16f;
                float theta = (side == "L" ? 81f : 76f)*t;
                float sin = Mathf.Sin(theta*Mathf.Deg2Rad);
                var pose = Quaternion.AngleAxis(theta, normal) * Quaternion.AngleAxis(-1.78f*sin*sin, up);
                for (int i = 0; i < 4; i++) curves[i].AddKey(t, pose[i]);
            }
            for (int i = 0; i < 4; i++)
                clip.SetCurve(key, typeof(Transform), "localRotation." + "xyzw"[i], curves[i]);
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
        fx.brakeLenses = Pair("Tail light").Append(nodes["StopStrip"].GetComponent<Renderer>()).ToArray();
        fx.runningLenses = Pair("Running");
        fx.reverseLenses = Pair("Reverse light");
        fx.exhaust.transform.localPosition = new Vector3(.608f, .397f, -2.317f);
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
                case "Headlight beam": l.transform.localPosition = new Vector3(.596f * s, .878f, 2.091f); break;
                case "Brake glow": l.transform.localPosition = new Vector3(.748f * s, .954f, -2.319f); break;
                case "Reverse glow": l.transform.localPosition = new Vector3(.748f * s, .87f, -2.319f); break;
                case "Rear indicator glow": l.transform.localPosition = new Vector3(.748f * s, .82f, -2.319f); break;
                case "Indicator glow": l.transform.localPosition = new Vector3(.639f * s, .75f, 2.091f); break;
            }
        }
        var paint = root.GetComponent<VehiclePaint>();
        var beacon = root.GetComponentInChildren<VehicleLightbar>(true);
        Set(paint, "lightbarPaint", null); Set(paint, "lightbar", null);
        if (beacon) Object.DestroyImmediate(beacon.gameObject);
        var guard = nodes["BrushGuard"];
        Set(paint, "brushGuard", guard.gameObject);
        guard.gameObject.layer = root.layer;
        var bar = guard.gameObject.AddComponent<BoxCollider>();
        bar.center = guard.InverseTransformPoint(new Vector3(0, .726f, 2.205f));
        bar.size = new Vector3(.805f, .56f, .12f);
        guard.gameObject.SetActive(false);
        SetPalette(paint, materials["Paint"]);
    }

    static void SetPalette(VehiclePaint paint, Material moss)
    {
        paint.palette = new[] {
            moss,
            FinishAsset("Paint", "PX8 Black", new Color(.046f,.047f,.051f), 0f,.215f),
            FinishAsset("Paint", "PFA Driftwood Satin Metallic", new Color(.61f,.576f,.505f), .46f,.29f),
            FinishAsset("Paint", "PW1 Stone White", new Color(.90f,.89f,.85f), 0f,.25f),
            FinishAsset("Paint", "PG8 Forest Green Pearl", new Color(.076f,.205f,.171f), .41f,.245f)
        };
        paint.Apply(0);
    }

    public static void Build()
    {
        var donor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab");
        var root = Object.Instantiate(donor);
        root.name = "ZJ Parked"; root.SetActive(false);
        var rt = root.transform;
        rt.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var key in new[] { "GAZ3102", "Windshield wipers" })
            Object.DestroyImmediate(rt.Find(key).gameObject);
        var model = new GameObject("ZJ").transform;
        model.SetParent(rt, false);
        Geometry(model);
        Configure(root.GetComponent<VehicleController>());
        var v = root.GetComponent<VehicleInteractions>();
        v.panels = new[] { nodes["Door_Front_L"], nodes["Door_Front_R"], nodes["Door_Rear_L"], nodes["Door_Rear_R"], nodes["Hood"], nodes["Trunk"] };
        v.windows = new[] { "FL", "FR", "RL", "RR" }.Select(k => nodes["Glass_Door_" + k]).ToArray();
        v.vents = Array.Empty<Transform>();
        v.trunkOpenAngle = 96f;
        v.windowDrop = .454f; v.windowOutset = .072f;
        v.rearEngine = false; v.rearSwingAngle = 0; v.hoodOpenAngle = -62;
        v.driverWheel = nodes["Steering_Wheel"];
        v.useW140DrivingPose = false;
        v.driverSeatOffset = new Vector3(-.403f, .692f, .012f) - v.panels[0].position - new Vector3(.34f, -.195f, -.63f);
        v.seatedHipAdjustment = Vector3.zero;
        v.wheelWristOffset = new Vector3(.171f, .074f, .024f);
        Wipers(v, model);
        Lighting(root, v);
        var damage = new SerializedObject(root.GetComponent<VehicleDamage>());
        damage.FindProperty("separateRearGlass").boolValue = true;
        damage.ApplyModifiedPropertiesWithoutUndo();
        var audio = root.GetComponent<VehicleAudio>();
        audio.engineBank = AssetDatabase.LoadAssetAtPath<EngineSoundBank>(Audio + "Zhiguli/Zhiguli Engine.asset");
        audio.ignitionClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "Resources/VAZ2107EngineStart.wav");
        audio.idleEngine.transform.localPosition = audio.loadedEngine.transform.localPosition = new Vector3(0, .75f, 1.34f);
        audio.idleEngine.clip = null; audio.loadedEngine.clip = null;
        if (!audio.engineBank || !audio.ignitionClip) throw new Exception("Missing engine");
        ZjWeather.Apply(root);
        root.SetActive(true);
        AssetDatabase.SaveAssets();
        var asset = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
        if (!asset) throw new Exception("ZJ save failed");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long id);
        Debug.Log($"ZJ SAVED {guid} {id} {model.GetComponentsInChildren<MeshFilter>().Length} parts");
        Object.DestroyImmediate(root);
        VehicleLodBuilder.Build();
    }
}
