using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Driving;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class BenchCourtyardValidation
{
    [MenuItem("Tools/Driving/Bench/Validate active courtyard")]
    public static void Validate()
    {
        if (!EditorApplication.isPlaying)
        {
            Debug.LogError("Bench validation requires Play Mode.");
            return;
        }
        var houses = Object.FindObjectsByType<KhrushchevkaWorkshop>(FindObjectsSortMode.None);
        int activeHouses = 0, entrances = 0, benches = 0, damaged = 0;
        var variants = new System.Collections.Generic.HashSet<int>();
        foreach (var house in houses)
        {
            if (!house.placedInWorld || !house.gameObject.activeInHierarchy) continue;
            activeHouses++;
            var finishes = house.GetComponentsInChildren<BenchMetalWear>();
            entrances += house.Sections;
            if (finishes.Length == 0 || finishes.Length >= house.Sections)
                throw new Exception($"House {house.houseNumber}: expected benches at some entrances, got {finishes.Length}/{house.Sections}");
            benches += finishes.Length;
            foreach (var finish in finishes)
            {
                variants.Add(finish.variantSeed);
                var lowest = BenchDetail.Variant(BenchDetail.Minimum);
                if (!lowest || BenchDetail.Castings(finish.gameObject).Any(filter => filter.sharedMesh != lowest))
                    throw new Exception($"Bench beside house {house.houseNumber} does not use minimum detail");
                int missing = finish.Boards.Count(r => !r.enabled);
                if (missing > 3 || finish.BrokenBoardCount > 3) throw new Exception($"Too much damage on {finish.name}: missing={missing}, broken={finish.BrokenBoardCount}");
                if (missing > 0) damaged++;
                if (Vector3.Angle(finish.transform.right, house.transform.forward) > 10.01f)
                    throw new Exception($"Bench beside house {house.houseNumber} is not perpendicular to its facade");
            }
        }
        if (activeHouses == 0 || variants.Count < 2 || damaged == 0)
            throw new Exception($"Invalid courtyard count: {activeHouses} houses, {variants.Count} finish variants");
        var snow = DeformableSnow.Active;
        var field = typeof(DeformableSnow).GetField("network", BindingFlags.NonPublic | BindingFlags.Instance);
        var network = snow && field != null ? field.GetValue(snow) as SnowRoadNetwork : null;
        if (network == null) throw new Exception("Snow road network is missing");
        int paths = 0;
        for (int h = 0; h < activeHouses; h++)
        {
            var layout = CourtyardHouseLayout.Houses[h];
            if (!layout.roadX.HasValue) continue;
            var rotation = Quaternion.Euler(0, layout.yaw, 0);
            for (int entrance = 0; entrance < 4; entrance++)
            {
                float doorX = (1 + entrance * 4 - 7.5f) * 3.5f;
                var start = layout.position + rotation * new Vector3(doorX, 0, -6.65f);
                float x = (start.x + layout.roadX.Value) * .5f;
                if (network.LayerAt(x, start.z) > .10f)
                    throw new Exception($"Walkway at ({x:F1}, {start.z:F1}) has a snowbank");
                var bench = layout.position + rotation * CourtyardHouseLayout.BenchPosition(doorX);
                if (network.LayerAt(bench.x, bench.z) > .10f)
                    throw new Exception($"Bench at ({bench.x:F1}, {bench.z:F1}) is buried in snow");
                paths++;
            }
        }
        Directory.CreateDirectory("Artifacts/Bench");
        File.WriteAllText("Artifacts/Bench/validation.txt",
            $"PASS houses={activeHouses} benches={benches}/{entrances} damaged={damaged} variants={variants.Count} clear_paths={paths}\n");
        CapturePreview();
        Debug.Log($"BENCH_COURTYARD_PASS houses={activeHouses} benches={benches}/{entrances} damaged={damaged} variants={variants.Count} clear_paths={paths}");
    }

    static void CapturePreview()
    {
        var reference = Camera.main;
        var objectCamera = new GameObject("Bench validation camera");
        var camera = objectCamera.AddComponent<Camera>();
        if (reference) camera.CopyFrom(reference);
        camera.enabled = false;
        camera.orthographic = false;
        camera.fieldOfView = 56;
        camera.nearClipPlane = .05f;
        camera.farClipPlane = 120;
        camera.transform.position = new Vector3(-31.8f, 1.85f, -10.4f);
        camera.transform.LookAt(new Vector3(-26.0f, .8f, -9.2f));
        var fill = new GameObject("Temporary bench preview light");
        var light = fill.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        fill.transform.rotation = Quaternion.Euler(42, -35, 0);
        var target = new RenderTexture(1400, 900, 24);
        var image = new Texture2D(1400, 900, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0);
            image.Apply();
            File.WriteAllBytes("Artifacts/Bench/entrance-preview.png", image.EncodeToPNG());
            camera.orthographic = true;
            camera.orthographicSize = 7.5f;
            camera.transform.position = new Vector3(-30, 24, -9.5f);
            camera.transform.LookAt(new Vector3(-30, 0, -9.5f));
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0);
            image.Apply();
            File.WriteAllBytes("Artifacts/Bench/entrance-topdown.png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(fill);
            Object.DestroyImmediate(objectCamera);
        }
    }
}
