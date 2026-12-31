// Editor-only importer. Copy with Audi80Weather.cs into Assets/Driving/Editor.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Driving;
using Object = UnityEngine.Object;

public static class Audi80Import
{
    const string Dir = "Assets/Driving/Models/Audi80/";
    const string Fbx = Dir + "Audi80.fbx";
    const string Audio = "Assets/Driving/Audio/";
    const string Prefab = Dir + "Audi80 Parked.prefab";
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
        if (key == "Paint" && name.StartsWith("LZ3Z"))
        {
            color = new Color(.363f, .084f, .13f);
            metal = .34f;
            rough = .30f;
        }
        mat.color = color;
        if (mat.HasProperty("_Pearl")) mat.SetFloat("_Pearl", metal);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metal);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 1 - rough);
        if (mat.HasProperty("_LensXY")) mat.SetFloat("_LensXY", 1);
        if (key == "FlutedGlass") mat.SetFloat("_ReflectorSpacing", 0f);
        if (key == "Audi80_Dials") mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "Audi80Dials.png");
        if (key == "Underseal")
        {
            mat.SetFloat("_SpecularHighlights", 0);
            mat.SetFloat("_GlossyReflections", 0);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
        }
        if (key == "TireRubber")
        {
            mat.SetFloat("_TreadRadius", .3003f);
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
        foreach (var f in JsonUtility.FromJson<Finishes>(File.ReadAllText("Artifacts/Audi80/materials.json")).items)
        {
            var c = f.color;
            materials[f.name] = FinishAsset(f.name, f.name == "Paint" ? "LZ3Z Cayenne Perleffekt" : f.name,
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
                Debug.Log($"Audi80 {key}: {t.position:F4} {t.eulerAngles} {t.lossyScale} {mesh.bounds}");
        }
        if (Vector3.Distance(nodes["WheelFront_L"].position, new Vector3(-.7055f, .3003f, 1.273f)) > .001f)
            throw new Exception("FBX axes");
        foreach (var side in new[] { "L", "R" })
        {
            foreach (var row in new[] { "Front", "Rear" })
            {
                var door = nodes["Door_" + row + "_" + side];
                foreach (var part in new[] { "Glass_Door_", "DoorCard_", "Handle_" })
                    nodes[part + row[0] + side].SetParent(door, true);
                nodes["Trim_" + row[0] + side].SetParent(door, true);
                if (row == "Front") nodes["Mirror_" + side].SetParent(door, true);
                nodes["Tire_" + row[0] + side].SetParent(nodes["Wheel" + row + "_" + side], true);
            }
            nodes["HeadlightShell_" + side].SetParent(nodes["Headlight_" + side], true);
            foreach (var part in new[] { "TrunkLamp_", "Running_", "Reverse light_" })
                nodes[part + side].SetParent(nodes["Trunk"], true);
        }
        foreach (var part in new[] { "Trunk", "Hood" })
            if (nodes.TryGetValue(part + "_Fittings", out var trim)) trim.SetParent(nodes[part], true);
        nodes["Plate_Frame_Rear"].SetParent(nodes["Trunk"], true);
    }

    static void Configure(VehicleController car)
    {
        car.body.mass = 1030;
        car.body.centerOfMass = car.centerOfMass = new Vector3(0, .45f, .224f);
        car.frontWheelDrive = true;
        car.allWheelDrive = false;
        car.lowSpeedSteer = 34; car.highSpeedSteer = 8; car.antiRoll = 4400;
        car.rearWheelTorque = 802; // 142 Nm x 3.545 x 4.111 x .775 / 2
        car.maxSpeedKph = 184; car.reverseMaxKph = 42;
        car.brakeTorque = 860; car.handbrakeTorque = 2900;
        car.aerodynamicDrag = .316f;
        var cfg = new SerializedObject(car);
        var gears = cfg.FindProperty("forwardGears");
        float[] ratios = { 3.545f, 2.105f, 1.300f, .943f, .789f };
        gears.arraySize = ratios.Length;
        for (int i = 0; i < ratios.Length; i++) gears.GetArrayElementAtIndex(i).floatValue = ratios[i];
        void Tune(string key, float v) => cfg.FindProperty(key).floatValue = v;
        Tune("idleRpm", 850); Tune("finalDrive", 4.111f); Tune("reverseRatio", 3.50f);
        Tune("upshiftRpm", 5650); Tune("downshiftRpm", 1800);
        Tune("limiterStart", 5900); Tune("limiterEnd", 6150); Tune("speedFadeStart", .987f);
        cfg.FindProperty("relativeTorque").animationCurveValue = new AnimationCurve(
            new Keyframe(850, .6f), new Keyframe(1500, .8f), new Keyframe(2300, .93f),
            new Keyframe(3350, 1), new Keyframe(4200, .965f, -.000074f, -.000074f),
            new Keyframe(5200, .846f, -.00012f, -.00012f),
            // At maximum power the torque slope equals -torque/rpm.
            new Keyframe(5500, .807f, -.00014673f, -.00014673f),
            new Keyframe(6100, .64f, -.00036f, -.00036f));
        cfg.ApplyModifiedPropertiesWithoutUndo();
        var body = car.GetComponent<BoxCollider>();
        body.center = new Vector3(0, .80f, .0035f);
        body.size = new Vector3(1.656f, 1.234f, 4.393f);
        var view = car.GetComponent<VehicleVisuals>();
        view.visuals = new[] { "WheelFront_L", "WheelFront_R", "WheelRear_L", "WheelRear_R" }.Select(n => nodes[n]).ToArray();
        view.wheels = car.wheels; view.preserveImportedOrientation = true;
        for (int i = 0; i < 4; i++)
        {
            var wc = car.wheels[i];
            var p = view.visuals[i].localPosition;
            wc.transform.localPosition = new Vector3(p.x, .412f, p.z);
            wc.radius = .3003f; wc.mass = 17; wc.suspensionDistance = .18f;
            wc.suspensionSpring = new JointSpring { spring = i < 2 ? 32000 : 24200, damper = i < 2 ? 2950 : 2240, targetPosition = .375f };
            wc.forceAppPointDistance = .267f;
            wc.wheelDampingRate = .048f;
            var grip = wc.forwardFriction;
            grip.stiffness = .86f;
            wc.forwardFriction = grip;
        }
    }

    static void Wipers(VehicleInteractions v, Transform model)
    {
        var clip = new AnimationClip { name = "Audi80 Wiper Sweep", legacy = true, frameRate = 30 };
        // Bake the blade lift on the imported glass, including its lateral curvature.
        // The temporary collider is removed before the prefab is serialized.
        var pane = nodes["Glass_Windshield"];
        var glass = new GameObject("Wiper jig").AddComponent<MeshCollider>();
        glass.transform.SetPositionAndRotation(pane.position, pane.rotation);
        glass.transform.localScale = pane.lossyScale;
        glass.sharedMesh = pane.GetComponent<MeshFilter>().sharedMesh;
        Physics.SyncTransforms();
        foreach (string side in new[] { "L", "R" })
        {
            string key = "Wiper_" + side;
            var arm = nodes[key];
            var normal = new Vector3(.375f * arm.localPosition.x, .68f/.428f, 1).normalized;
            var up = new Vector3(0, 1, -.68f/.428f).normalized;
            var across = Vector3.Cross(up, normal);
            var rubber = arm.GetComponent<MeshFilter>().sharedMesh;
            var points = rubber.vertices;
            var blade = rubber.GetTriangles(0).Distinct().Select(k => points[k])
                .Where(p => Vector3.Dot(across, p) > .1f).ToArray();
            var curves = Enumerable.Range(0,4).Select(_ => new AnimationCurve()).ToArray();
            float minGap = float.PositiveInfinity, maxGap = float.NegativeInfinity;
            for (int j = 0; j <= 16; j++)
            {
                float t = j/16f;
                float theta = (side == "L" ? 78f : 74f)*t;
                var pose = Quaternion.AngleAxis(theta, normal);
                for (int pass = 0; pass <= 2; pass++)
                {
                    float tilt = float.PositiveInfinity;
                    foreach (var p in blade)
                    {
                        var ray = new Ray(model.TransformPoint(arm.localPosition + pose*p + .12f*normal),
                            -model.TransformDirection(normal));
                        if (!glass.Raycast(ray, out var hit, .24f)) continue;
                        float gap = hit.distance - .12f;
                        tilt = Mathf.Min(tilt, (gap - .0006f) / Vector3.Dot(across, p));
                        if (pass == 2 && Vector3.Dot(normal, p) + .099f * Mathf.Pow(Vector3.Dot(across,p), 2) < .01f)
                        {
                            minGap = Mathf.Min(minGap, gap);
                            maxGap = Mathf.Max(maxGap, gap);
                        }
                    }
                    if (!float.IsFinite(tilt)) throw new Exception(key + " missed glass");
                    if (pass < 2) pose *= Quaternion.AngleAxis(tilt*Mathf.Rad2Deg, up);
                }
                if (j == 0) arm.localRotation = pose;
                for (int i = 0; i < 4; i++) curves[i].AddKey(t, pose[i]);
            }
            Debug.Log($"Audi80 {key} sampled gaps {minGap*1000:F2} to {maxGap*1000:F2} mm");
            for (int i = 0; i < 4; i++)
                clip.SetCurve(key, typeof(Transform), "localRotation." + "xyzw"[i], curves[i]);
        }
        Object.DestroyImmediate(glass.gameObject);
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
        fx.exhaust.transform.localPosition = new Vector3(-.33f, .235f, -2.15f);
        i.indicatorLenses = Pair("PositionLamp").Concat(Pair("RearIndicator")).ToArray();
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
                case "Headlight beam": l.transform.localPosition = new Vector3(.538f * s, .63f, 2.151f); break;
                case "Brake glow": l.transform.localPosition = new Vector3(.657f * s, .764f, -2.151f); break;
                case "Reverse glow":
                    l.transform.localPosition = new Vector3(.36f * s, .762f, -2.177f);
                    l.transform.SetParent(nodes["Trunk"], true);
                    break;
                case "Rear indicator glow": l.transform.localPosition = new Vector3(.75f * s, .761f, -2.11f); break;
                case "Indicator glow": l.transform.localPosition = new Vector3(.732f * s, .633f, 2.113f); break;
            }
        }
        var paint = root.GetComponent<VehiclePaint>();
        var beacon = root.GetComponentInChildren<VehicleLightbar>(true);
        Set(paint, "lightbarPaint", null); Set(paint, "lightbar", null);
        if (beacon) Object.DestroyImmediate(beacon.gameObject);
        paint.palette = new[] {
            materials["Paint"],
            FinishAsset("Paint", "LY9Z Panthero Metallic", new Color(.075f,.079f,.092f), .38f,.25f),
            FinishAsset("Paint", "L90E Alpinweiss", new Color(.91f,.902f,.86f), 0f,.26f),
            FinishAsset("Paint", "LY1Z Bambus Metallic", new Color(.657f,.58f,.482f), .39f,.27f)
        };
        paint.Apply(0);
    }

    public static void Build()
    {
        var donor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab");
        var root = Object.Instantiate(donor);
        root.name = "Audi80 Parked"; root.SetActive(false);
        var rt = root.transform;
        rt.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var key in new[] { "GAZ3102", "Windshield wipers" })
            Object.DestroyImmediate(rt.Find(key).gameObject);
        var model = new GameObject("Audi80").transform;
        model.SetParent(rt, false);
        Geometry(model);
        Configure(root.GetComponent<VehicleController>());
        var v = root.GetComponent<VehicleInteractions>();
        v.panels = new[] { nodes["Door_Front_L"], nodes["Door_Front_R"], nodes["Door_Rear_L"], nodes["Door_Rear_R"], nodes["Hood"], nodes["Trunk"] };
        v.windows = new[] { "FL", "FR", "RL", "RR" }.Select(k => nodes["Glass_Door_" + k]).ToArray();
        v.vents = Array.Empty<Transform>();
        v.trunkOpenAngle = 82f;
        v.windowDrop = .414f; v.windowOutset = .089f; v.windowTilt = 22f;
        v.rearEngine = false; v.rearSwingAngle = 0; v.hoodOpenAngle = -62;
        v.driverWheel = nodes["Steering_Wheel"];
        v.useW140DrivingPose = false;
        v.driverSeatOffset = new Vector3(-.355f, .49f, .03f) - v.panels[0].position - new Vector3(.34f, -.195f, -.63f);
        v.seatedHipAdjustment = Vector3.zero;
        v.wheelWristOffset = new Vector3(.155f, .070f, .024f);
        Wipers(v, model);
        Lighting(root, v);
        var damage = new SerializedObject(root.GetComponent<VehicleDamage>());
        damage.FindProperty("separateRearGlass").boolValue = true;
        damage.ApplyModifiedPropertiesWithoutUndo();
        var audio = root.GetComponent<VehicleAudio>();
        audio.engineBank = AssetDatabase.LoadAssetAtPath<EngineSoundBank>(Audio + "Zhiguli/Zhiguli Engine.asset");
        audio.ignitionClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "Resources/VAZ2107EngineStart.wav");
        audio.idleEngine.transform.localPosition = audio.loadedEngine.transform.localPosition = new Vector3(0, .55f, 1.50f);
        audio.idleEngine.clip = null; audio.loadedEngine.clip = null;
        if (!audio.engineBank || !audio.ignitionClip) throw new Exception("Missing engine");
        Audi80Weather.Apply(root);
        root.SetActive(true);
        AssetDatabase.SaveAssets();
        var asset = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
        if (!asset) throw new Exception("Audi80 save failed");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long id);
        Debug.Log($"Audi80 SAVED {guid} {id} {model.GetComponentsInChildren<MeshFilter>().Length} parts");
        // Measure the actual saved prefab, including its nested articulated transforms.
        var points = new List<string>();
        foreach (var filter in asset.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.name.Contains("snow") || filter.name.StartsWith("Снег")) continue;
            var toCar = asset.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var vertices = filter.sharedMesh.vertices.Select(v => toCar.MultiplyPoint3x4(v))
                .Select(p => FormattableString.Invariant($"[{-p.x:F6},{-p.z:F6},{p.y:F6}]"));
            points.Add("\"" + filter.sharedMesh.name + "\":[" + string.Join(",", vertices) + "]");
        }
        File.WriteAllText("Artifacts/Audi80/unityPoints.json", "{" + string.Join(",", points) + "}");
        Object.DestroyImmediate(root);
        VehicleLodBuilder.Build();
    }
}
