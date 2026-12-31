// Editor-only importer. Copy with Lc80Weather.cs into Assets/Driving/Editor.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Driving;
using Object = UnityEngine.Object;

public static class Lc80Import
{
    const string Dir = "Assets/Driving/Models/LC80/";
    const string Fbx = Dir + "LC80.fbx";
    const string Audio = "Assets/Driving/Audio/LC80/";
    const string Prefab = Dir + "LC80 Parked.prefab";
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
        if (name.StartsWith("6M1")) color = new Color(.073f, .215f, .225f);
        mat.color = color;
        if (mat.HasProperty("_Pearl")) mat.SetFloat("_Pearl", metal);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metal);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 1 - rough);
        if (mat.HasProperty("_LensXY")) mat.SetFloat("_LensXY", 1);
        if (key == "FlutedGlass") mat.SetFloat("_ReflectorSpacing", .168f);
        if (key == "LC_Dials") mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "LC80Dials.png");
        if (key == "TireRubber")
        {
            mat.SetFloat("_TreadRadius", .3957f);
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
        foreach (var f in JsonUtility.FromJson<Finishes>(File.ReadAllText("Artifacts/LC80/materials.json")).items)
        {
            var c = f.color;
            materials[f.name] = FinishAsset(f.name, f.name == "Paint" ? "6M1 Dark Emerald Pearl" : f.name,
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
                Debug.Log($"LC80 {key}: {t.position:F4} {t.eulerAngles} {t.lossyScale} {mesh.bounds}");
        }
        if (Vector3.Distance(nodes["WheelFront_L"].position, new Vector3(-.7975f, .3957f, 1.425f)) > .001f)
            throw new Exception("FBX axes");
        foreach (var side in new[] { "L", "R" })
        {
            foreach (var row in new[] { "Front", "Rear" })
            {
                var door = nodes["Door_" + row + "_" + side];
                foreach (var part in new[] { "Glass_Door_", "DoorCard_", "Handle_", "Trim_" })
                    nodes[part + row[0] + side].SetParent(door, true);
                if (row == "Front") nodes["Mirror_" + side].SetParent(door, true);
            }
            foreach (var axle in new[] { "Front", "Rear" })
                nodes["Tire_" + axle[0] + side].SetParent(nodes["Wheel" + axle + "_" + side], true);
            nodes["HeadlightShell_" + side].SetParent(nodes["Headlight_" + side], true);
        }
        foreach (var part in new[] { "Trunk", "Hood", "Tailgate" })
            if (nodes.TryGetValue(part + "_Fittings", out var trim)) trim.SetParent(nodes[part], true);
        nodes["Plate_Frame_Rear"].SetParent(nodes["Tailgate"], true);
        nodes["Glass_Rear"].SetParent(nodes["Trunk"], true);
    }

    static void Configure(VehicleController car)
    {
        car.body.mass = 2250;
        car.body.centerOfMass = car.centerOfMass = new Vector3(0, .736f, .105f);
        car.frontWheelDrive = false;
        car.allWheelDrive = true;
        car.lowSpeedSteer = 32; car.highSpeedSteer = 8; car.antiRoll = 7850;
        car.rearWheelTorque = 1191; // 380 Nm x 4.081 x 3.727 x .8235 / 4
        car.maxSpeedKph = 170; car.reverseMaxKph = 34;
        car.brakeTorque = 1780; car.handbrakeTorque = 4500;
        car.aerodynamicDrag = .84f;
        var cfg = new SerializedObject(car);
        var gears = cfg.FindProperty("forwardGears");
        float[] ratios = { 4.081f, 2.294f, 1.49f, 1f, .881f };
        gears.arraySize = ratios.Length;
        for (int i = 0; i < ratios.Length; i++) gears.GetArrayElementAtIndex(i).floatValue = ratios[i];
        void Tune(string key, float v) => cfg.FindProperty(key).floatValue = v;
        Tune("idleRpm", 700); Tune("finalDrive", 3.727f); Tune("reverseRatio", 4.313f);
        Tune("upshiftRpm", 3920); Tune("downshiftRpm", 1570);
        Tune("limiterStart", 4050); Tune("limiterEnd", 4250); Tune("speedFadeStart", .987f);
        cfg.FindProperty("relativeTorque").animationCurveValue = new AnimationCurve(
            new Keyframe(700, .60f), new Keyframe(1300, .79f), new Keyframe(1900, .957f),
            new Keyframe(2500, 1), new Keyframe(3200, .953f), new Keyframe(3600, .874f), new Keyframe(4100, .72f));
        cfg.ApplyModifiedPropertiesWithoutUndo();
        var body = car.GetComponent<BoxCollider>();
        body.center = new Vector3(0, 1.137f, -.165f);
        body.size = new Vector3(1.81f, 1.45f, 4.82f);
        var view = car.GetComponent<VehicleVisuals>();
        view.visuals = new[] { "WheelFront_L", "WheelFront_R", "WheelRear_L", "WheelRear_R" }.Select(n => nodes[n]).ToArray();
        view.wheels = car.wheels; view.preserveImportedOrientation = true;
        for (int i = 0; i < 4; i++)
        {
            var wc = car.wheels[i];
            var p = view.visuals[i].localPosition;
            wc.transform.localPosition = new Vector3(p.x, .46f, p.z);
            wc.radius = .3957f; wc.mass = 32; wc.suspensionDistance = .224f;
            wc.suspensionSpring = new JointSpring { spring = i < 2 ? 65500 : 56700, damper = i < 2 ? 5500 : 4900, targetPosition = .68f };
            wc.forceAppPointDistance = .37f;
            wc.wheelDampingRate = .235f;
            var grip = wc.forwardFriction;
            grip.stiffness = .86f;
            wc.forwardFriction = grip;
        }
    }

    static void Wipers(VehicleInteractions v, Transform model)
    {
        var clip = new AnimationClip { name = "LC80 Wiper Sweep", legacy = true, frameRate = 30 };
        foreach (string side in new[] { "L", "R" })
        {
            string key = "Wiper_" + side;
            var normal = new Vector3(.142f * nodes[key].localPosition.x, .564f/.569f, 1).normalized;
            var up = new Vector3(0, 1, -.564f/.569f).normalized;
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
        fx.brakeLenses = Pair("Tail light");
        fx.runningLenses = Pair("Running");
        fx.reverseLenses = Pair("Reverse light");
        fx.exhaust.transform.localPosition = new Vector3(.55f, .381f, -2.546f);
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
                case "Headlight beam": l.transform.localPosition = new Vector3(.674f * s, 1.02f, 2.185f); break;
                case "Brake glow": l.transform.localPosition = new Vector3(.818f * s, .866f, -2.496f); break;
                case "Reverse glow": l.transform.localPosition = new Vector3(.818f * s, .976f, -2.496f); break;
                case "Rear indicator glow": l.transform.localPosition = new Vector3(.818f * s, 1.057f, -2.496f); break;
                case "Indicator glow": l.transform.localPosition = new Vector3(.619f * s, .853f, 2.18f); break;
            }
        }
        var paint = root.GetComponent<VehiclePaint>();
        var beacon = root.GetComponentInChildren<VehicleLightbar>(true);
        Set(paint, "lightbarPaint", null); Set(paint, "lightbar", null);
        if (beacon) Object.DestroyImmediate(beacon.gameObject);
        SetPalette(paint, materials["Paint"]);
    }

    // HDJ80 VX, Europe, 1996. Saved layouts store these positions, not paint codes.
    public static void SetPalette(VehiclePaint paint, Material emerald)
    {
        var grey = new Color(.515f, .52f, .515f);
        Material TwoTone(string name, Color upper, float pearl)
        {
            var mat = FinishAsset("Paint", name, upper, pearl, .245f);
            mat.SetFloat("_SideLivery", 1f);
            mat.EnableKeyword("_SIDE_LIVERY");
            mat.SetColor("_StripeColor", grey);
            // The dividing line runs behind the door mouldings and over the flares.
            mat.SetVector("_LowerBody", new Vector4(.8f, .897f, 1.025f, .74f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        paint.palette = new[] {
            emerald,
            FinishAsset("Paint", "045 White", new Color(.90f,.89f,.85f), 0f,.29f),
            FinishAsset("Paint", "8K0 Nightshadow Pearl", new Color(.126f,.20f,.30f), .39f,.245f),
            FinishAsset("Paint", "3H4 Medium Red Pearl", new Color(.46f,.106f,.135f), .365f,.255f),
            FinishAsset("Paint", "202 Black", new Color(.049f,.049f,.052f), 0f,.205f),
            FinishAsset("Paint", "1A6 Moonglow Pearl", grey, .47f,.245f),
            TwoTone("2AB Beige - Gray", new Color(.735f,.659f,.539f), .41f),
            TwoTone("2AC Green - Gray", emerald.color, emerald.GetFloat("_Pearl"))
        };
        paint.Apply(0);
    }

    public static void Build()
    {
        var donor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab");
        var root = Object.Instantiate(donor);
        root.name = "LC80 Parked"; root.SetActive(false);
        var rt = root.transform;
        rt.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var key in new[] { "GAZ3102", "Windshield wipers" })
            Object.DestroyImmediate(rt.Find(key).gameObject);
        var model = new GameObject("LC80").transform;
        model.SetParent(rt, false);
        Geometry(model);
        Configure(root.GetComponent<VehicleController>());
        var v = root.GetComponent<VehicleInteractions>();
        v.panels = new[] { nodes["Door_Front_L"], nodes["Door_Front_R"], nodes["Door_Rear_L"], nodes["Door_Rear_R"], nodes["Hood"], nodes["Trunk"] };
        v.windows = new[] { "FL", "FR", "RL", "RR" }.Select(k => nodes["Glass_Door_" + k]).ToArray();
        v.vents = Array.Empty<Transform>();
        v.lowerTailgate = nodes["Tailgate"];
        v.windowDrop = .424f; v.windowOutset = .064f;
        v.rearEngine = false; v.rearSwingAngle = 0; v.hoodOpenAngle = -62;
        v.driverWheel = nodes["Steering_Wheel"];
        v.useW140DrivingPose = false;
        v.driverSeatOffset = new Vector3(-.435f, .843f, -.055f) - v.panels[0].position - new Vector3(.34f, -.195f, -.63f);
        v.seatedHipAdjustment = Vector3.zero;
        v.wheelWristOffset = new Vector3(.171f, .074f, .024f);
        Wipers(v, model);
        Lighting(root, v);
        var damage = new SerializedObject(root.GetComponent<VehicleDamage>());
        damage.FindProperty("separateRearGlass").boolValue = true;
        damage.ApplyModifiedPropertiesWithoutUndo();
        var audio = root.GetComponent<VehicleAudio>();
        audio.engineBank = AssetDatabase.LoadAssetAtPath<EngineSoundBank>(Audio + "LC80 Engine.asset");
        audio.ignitionClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "1HDFTStart.wav");
        audio.idleEngine.transform.localPosition = audio.loadedEngine.transform.localPosition = new Vector3(0, .91f, 1.47f);
        audio.idleEngine.clip = null; audio.loadedEngine.clip = null;
        if (!audio.engineBank || !audio.ignitionClip) throw new Exception("Missing engine");
        Lc80Weather.Apply(root);
        root.SetActive(true);
        AssetDatabase.SaveAssets();
        var asset = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
        if (!asset) throw new Exception("LC80 save failed");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long id);
        Debug.Log($"LC80 SAVED {guid} {id} {model.GetComponentsInChildren<MeshFilter>().Length} parts");
        Object.DestroyImmediate(root);
        VehicleLodBuilder.Build();
    }
}
