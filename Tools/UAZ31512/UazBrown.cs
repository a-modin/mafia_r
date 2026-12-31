// Run in a disposable copy with this file in Assets/Driving/Editor.
// -executeMethod UazBrown.Build creates the variant. UazBrown.Verify only checks it.
using System;
using System.Linq;
using Driving;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class UazBrown
{
    const string Dir = "Assets/Driving/Models/UAZ31512/";
    const string Source = Dir + "UAZ31512Parked.prefab";
    const string Name = "UAZ31512BrownParked";
    const string Output = Dir + Name + ".prefab";

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    public static void Build()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        try
        {
            instance.name = Name;
            var paint = instance.GetComponent<VehiclePaint>();
            Check(paint.colourIndex == 0 && paint.palette[1].name == "ППС • Коричневый", "Unexpected UAZ palette");
            var panels = instance.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.sharedMaterials.Contains(paint.palette[0])).ToArray();
            paint.Apply(1);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            PrefabUtility.RecordPrefabInstancePropertyModifications(paint);
            foreach (var panel in panels)
                PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
            Check(PrefabUtility.SaveAsPrefabAsset(instance, Output), "Variant could not be saved");
        }
        finally { Object.DestroyImmediate(instance); }
        AssetDatabase.ImportAsset(Output, ImportAssetOptions.ForceUpdate);
        Verify();
    }

    public static void Verify()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
        var variant = AssetDatabase.LoadAssetAtPath<GameObject>(Output);
        Check(PrefabUtility.GetPrefabAssetType(variant) == PrefabAssetType.Variant, "Not a prefab variant");
        Check(PrefabUtility.GetCorrespondingObjectFromSource(variant) == source, "Invalid source");
        Check(source.GetComponent<VehiclePaint>().colourIndex == 0, "Base paint changed");
        var clone = Object.Instantiate(variant);
        try
        {
            var paint = clone.GetComponent<VehiclePaint>();
            Check(paint.colourIndex == 1, "Default paint must be brown");
            Check(paint.palette[1].GetTexture("_SideMask").name == "PatrolBrown", "Missing brown markings");
            var originals = source.GetComponentsInChildren<MeshRenderer>(true);
            var renderers = clone.GetComponentsInChildren<MeshRenderer>(true);
            Check(originals.Length == renderers.Length, "Renderer count changed");
            int slots = 0;
            foreach (int colour in new[] { 1, 0, 1 })
            {
                if (paint.colourIndex != colour) paint.Apply(colour);
                slots = 0;
                for (int i = 0; i < originals.Length; i++)
                {
                    var src = originals[i];
                    var dst = renderers[i];
                    Check(src.name == dst.name && src.GetComponent<MeshFilter>().sharedMesh ==
                        dst.GetComponent<MeshFilter>().sharedMesh, "Mesh mismatch on " + src.name);
                    var mats = src.sharedMaterials;
                    var actual = dst.sharedMaterials;
                    Check(mats.Length == actual.Length, "Slot count changed");
                    for (int j = 0; j < mats.Length; j++)
                    {
                        bool coated = mats[j] == paint.palette[0];
                        if (coated) slots++;
                        Check(actual[j] == (coated ? paint.palette[colour] : mats[j]), dst.name + " material " + j);
                    }
                }
                Check(slots >= 6, "Missing painted panels");
            }
            var rig = clone.GetComponent<VehicleInteractions>();
            foreach (var panel in rig.panels)
                Check(panel && panel.IsChildOf(clone.transform), "Missing panel");
            Check(rig.panels.Length == 6 && rig.driverWheel && rig.useUazDrivingPose, "Cabin mismatch");
            Check(clone.GetComponent<VehicleAudio>().engineBank == source.GetComponent<VehicleAudio>().engineBank,
                "Unexpected engine bank");
            Debug.Log($"UAZ BROWN verified {slots} body slots, {renderers.Length} renderers, six panels, both paints");
        }
        finally { Object.DestroyImmediate(clone); }
    }
}
