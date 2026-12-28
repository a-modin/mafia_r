// Copy with IkarusSnow.cs and IkarusExhaust.cs and run in the Unity Editor from an Editor folder after exporting Ikarus 280.fbx.
// Reuses the existing vehicle objects, physics, wheel bindings and BusBellows.
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Driving;

public static class InstallIkarus
{
    const string Dir = "Assets/Driving/Models/Ikarus/";
    const string Model = Dir + "Ikarus 280.fbx";
    const string Vehicle = Dir + "Ikarus 280.prefab";

    static Material Surface(string name)
    {
        var path = Dir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        var shader = name switch {
            "Glass" => "Driving/Vehicle Glass",
            "Trim" or "Metal" => "Driving/Coach hardware",
            "Tyre" => "Driving/Winter tyre",
            "Mirror" or "Headlamp" or "Ruby" or "Amber" or "Clear" => "Standard",
            _ => throw new Exception("Missing material " + name)
        };
        m = new Material(Shader.Find(shader)) { name = name, enableInstancing = true };
        if (name=="Glass")
        {
            m.SetFloat("_Cull",2);
            m.color = new Color(.22f,.30f,.35f,.34f);
            m.SetFloat("_Glossiness",.87f);
        }
        if (name=="Tyre")
        {
            m.color = new Color(.142f,.145f,.152f,1);
            m.SetFloat("_Glossiness",.29f);
            var rubber = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Vehicles/Wheel Rubber.mat");
            m.SetTexture("_Tread", rubber.GetTexture("_Tread"));
            m.SetFloat("_TwinSpacing",.299f);
        }
        if (name=="Mirror")
        {
            m.color = new Color(.84f,.89f,.93f,1);
            m.SetFloat("_Glossiness",.95f);
            m.SetFloat("_Metallic",.9f);
        }
        if (name=="Metal") m.SetFloat("_Metallic",.62f);
        if (name is "Headlamp" or "Ruby" or "Amber" or "Clear")
        {
            m.color = name switch {
                "Headlamp" => new Color(.56f,.59f,.61f),
                "Ruby" => new Color(.28f,.012f,.008f),
                "Amber" => new Color(.97f,.38f,.04f),
                _ => new Color(.48f,.50f,.52f)
            };
            m.SetFloat("_Glossiness",.8f);
            m.SetFloat("_Metallic",.23f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.EnableKeyword("_EMISSION");
        }
        AssetDatabase.CreateAsset(m,path);
        return m;
    }

    public static void Install()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
        importer.isReadable = true;
        importer.importCameras = importer.importLights = importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.importNormals = ModelImporterNormals.Import;
        importer.SaveAndReimport();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        var source = model.GetComponentsInChildren<MeshFilter>();
        if (source.Length!=84) throw new Exception("Unexpected mesh count "+source.Length);
        using var edit = new PrefabUtility.EditPrefabContentsScope(Vehicle);
        var root = edit.prefabContentsRoot;
        var bus = root.GetComponent<ArticulatedBus>();
        var wheels = root.GetComponent<VehicleVisuals>();
        var enamel = Surface("Ochre");
        enamel.shader = Shader.Find("Driving/Vehicle enamel");
        enamel.SetFloat("_TopGrime", .35f);
        EditorUtility.SetDirty(enamel);
        var parts = new System.Collections.Generic.Dictionary<string,Transform>();
        foreach (var src in source)
        {
            var n = src.name;
            bool wheel = n.StartsWith("Axle");
            var parent = n.StartsWith("Rear ") ? bus.trailer.transform : bus.tractor.transform;
            Transform target;
            if (wheel)
            {
                int i = 2*(n[4]-'1') + (n.EndsWith("L") ? 0 : 1);
                target = wheels.visuals[i];
                if ((target.localPosition-src.transform.localPosition).sqrMagnitude>.00001f)
                    throw new Exception("Wrong wheel pivot "+n+" "+src.transform.localPosition);
            }
            else
            {
                string label = n.Substring(n.IndexOf(' ')+1);
                target = parent.Find(label);
                if (label.StartsWith("Pane "))
                    target = parent.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f.name==label)?.transform;
                if (label.StartsWith("Door ") && label[^1] is 'C' or 'D')
                    target = parent.Find(label[..^1]+(label[^1]=='C' ? "A/" : "B/")+label);
                if (label.StartsWith("Headlight "))
                    target = parent.GetComponentsInChildren<MeshFilter>(true)
                        .FirstOrDefault(f=>f.name=="Headlight" && f.sharedMesh==src.sharedMesh)?.transform;
                if (target) target.SetParent(parent,false);
                if (!target)
                {
                    target = new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer)).transform;
                    target.SetParent(parent,false);
                }
                if (label=="Body" && target.localScale!=Vector3.one)
                {
                    // Transfer the old box dimensions to its collider. Render in metres about the hinge.
                    var box=target.GetComponent<BoxCollider>();
                    box.center=target.localPosition+Vector3.Scale(box.center,target.localScale);
                    box.size=Vector3.Scale(box.size,target.localScale);
                }
                target.localPosition=src.transform.localPosition;
            }
            parts.Add(n,target);
            target.localScale=Vector3.one;
            target.localRotation=Quaternion.identity;
            if (Quaternion.Angle(src.transform.localRotation,Quaternion.identity)>.01f ||
                (src.transform.localScale-Vector3.one).sqrMagnitude>.0001f)
                throw new Exception("Unbaked "+n+" "+src.transform.localRotation+" "+src.transform.localScale);
            target.GetComponent<MeshFilter>().sharedMesh=src.sharedMesh;
            var renderer=target.GetComponent<MeshRenderer>();
            var materials=src.GetComponent<MeshRenderer>().sharedMaterials.Select(m=>Surface(m.name)).ToArray();
            renderer.sharedMaterials=materials;
            if (materials.Any(m=>m.name=="Glass")) renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Debug.Log($"FIT {n} {src.sharedMesh.vertexCount} {src.sharedMesh.bounds} {string.Join(",",materials.Select(m=>m.name))}");
        }
        T Ensure<T>() where T:Component => root.GetComponent<T>() ?? root.AddComponent<T>();
        var equipment = Ensure<IkarusEquipment>();
        var controls = Ensure<VehicleInteractions>();
        var effects = Ensure<VehicleEffects>();
        controls.ikarus = equipment;
        controls.doorOpenClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Driving/Audio/Ikarus/DoorOpen.wav");
        controls.doorCloseClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Driving/Audio/Ikarus/DoorClose.wav");
        equipment.effects = effects;
        effects.vehicle = root.GetComponent<VehicleController>();
        equipment.jambLeaves = new Transform[8];
        equipment.foldingLeaves = new Transform[8];
        for (int j=0; j<8; j++)
        {
            string key = (j<4 ? "Front" : "Rear")+" Door "+(1+j/2);
            var post = equipment.jambLeaves[j] = parts[key+(j%2==0?"A":"B")];
            var wing = equipment.foldingLeaves[j] = parts[key+(j%2==0?"C":"D")];
            Vector3 offset = wing.localPosition - post.localPosition;
            wing.SetParent(post,false);
            wing.localPosition = offset;
        }
        foreach (var part in parts.Where(p=>p.Key.Contains(" Pane ")))
        {
            var leaf=parts[part.Key.Replace(" Pane ", " Door ")];
            part.Value.SetParent(leaf,false);
            part.Value.localPosition=Vector3.zero;
        }
        Light Lamp(Transform parent, string name, Vector3 position, Color color, float range)
        {
            var node = parent.Find(name);
            if (!node)
            {
                node = new GameObject(name,typeof(Light)).transform;
                node.SetParent(parent,false);
            }
            node.localPosition = position;
            var lamp = node.GetComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = range;
            lamp.color = color;
            lamp.intensity = 0;
            return lamp;
        }
        Renderer Lens(string key) => parts[key].GetComponent<MeshRenderer>();
        equipment.amberMarkers = new[]{Lens("Front Roof lamps"), Lens("Front Side lamps"), Lens("Rear Side lamps")};
        equipment.redMarkers = new[]{Lens("Rear Roof lamps")};
        equipment.beams = new Light[2];
        equipment.headlamps = new Renderer[2];
        controls.indicatorLenses = new Renderer[4];
        controls.indicatorLights = new Light[4];
        effects.brakeLenses = new Renderer[2];
        effects.brakeLights = new Light[2];
        effects.reverseLenses = new Renderer[2];
        effects.reverseLights = new Light[2];
        for (int i=0; i<2; i++)
        {
            int side = i==0 ? -1 : 1;
            string suffix = i==0 ? " L" : " R";
            var head = equipment.headlamps[i] = Lens("Front Headlight"+suffix);
            head.name = "Headlight";
            var beam = equipment.beams[i] = Lamp(head.transform,"Headlight beam",
                Vector3.forward*.085f, WorldAtmosphere.HalogenColour, 40);
            beam.type = LightType.Spot;
            beam.spotAngle = 60;
            beam.innerSpotAngle = 29;
            beam.transform.localRotation = Quaternion.Euler(6, side*4, 0);
            beam.renderMode = LightRenderMode.ForcePixel;
            effects.brakeLenses[i] = Lens("Rear Brake"+suffix);
            effects.reverseLenses[i] = Lens("Rear Reverse"+suffix);
            effects.brakeLights[i] = Lamp(effects.brakeLenses[i].transform,"Brake glow",
                new Vector3(side*.85f,-.028f,-7.08f), new Color(1,.03f,.01f), 2.4f);
            effects.reverseLights[i] = Lamp(effects.reverseLenses[i].transform,"Reverse glow",
                new Vector3(side*.663f,-.028f,-7.08f), Color.white, 2.2f);
            for (int k=0;k<2;k++)
            {
                var turn = controls.indicatorLenses[i+2*k] = Lens((k==0 ? "Front" : "Rear")+" Indicator"+suffix);
                controls.indicatorLights[i+2*k] = Lamp(turn.transform,"Indicator glow", k==0 ?
                    new Vector3(side*1.058f,.35f,9.66f) : new Vector3(side*1.037f,-.028f,-7.08f),
                    new Color(1,.33f,.01f), 1.65f);
            }
        }
        foreach (var section in new[]{bus.tractor,bus.trailer})
        {
            var damage = section.GetComponent<IkarusDamage>() ?? section.gameObject.AddComponent<IkarusDamage>();
            damage.rear = section == bus.trailer;
            var sectionMeshes = parts.Where(p=>p.Key.StartsWith(damage.rear ? "Rear " : "Front ")).Select(p=>p.Value);
            damage.panels = sectionMeshes.Where(t=>t.name is "Body" or "Hatch" or "Side lamps" or "Headlight" ||
                t.name is "Chassis" or "Interior" || t.name.StartsWith("Entry ") ||
                t.name.StartsWith("Door ") || t.name.StartsWith("Brake ") || t.name.StartsWith("Indicator ") ||
                t.name.StartsWith("Reverse "))
                .Select(t=>t.GetComponent<MeshFilter>()).ToArray();
            damage.panes = sectionMeshes.Select(t=>t.GetComponent<Renderer>())
                .Where(r=>r.sharedMaterial.name=="Glass" && (damage.rear || r.name!="Glass")).ToArray();
            damage.lamps = sectionMeshes.Where(t=>t.name=="Headlight" || t.name.StartsWith("Brake ") ||
                t.name.StartsWith("Indicator ") || t.name.StartsWith("Reverse ")).Select(t=>t.GetComponent<Renderer>()).ToArray();
            if (damage.panes.Length!=(damage.rear?16:20) || damage.lamps.Length!=(damage.rear?6:4))
                throw new Exception("Incomplete Ikarus damage bindings");
        }
        var finish = Ensure<VehicleGrime>();
        finish.Percent = 50;
        finish.BusSnowPercent = 35;
        Ensure<SnowWheelTracks>();
        var marks = Ensure<TireMarks>();
        marks.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Tire Marks.mat");
        if (!marks.material) throw new Exception("Missing tyre mark material");
        marks.width = .21f;
        marks.capacity = 2800;
        IkarusSnow.Apply(root);
        IkarusExhaust.Apply(root);
        AssetDatabase.SaveAssets();
    }
}
