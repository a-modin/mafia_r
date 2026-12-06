using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class FireVolumeTests
    {
        // Sample the actual advected soot, including the solid cells and the wake past the plate.
        internal static Color MeanGas(FireVolume volume, Vector3 lo, Vector3 hi)
        {
            var request = AsyncGPUReadback.Request(volume.Gas, 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            Assert.That(request.hasError, Is.False);
            var n = FireVolume.Grid;
            int samples = 0;
            Color sum = Color.clear;
            var origin = volume.GridMin;
            float cell = volume.Cell;
            for (int z = 0; z < n.z; ++z)
            {
                var density = request.GetData<Color>(request.layerCount == 1 ? 0 : z);
                int offset = request.layerCount == 1 ? z*n.x*n.y : 0;
                for (int y = 0; y < n.y; ++y)
                for (int x = 0; x < n.x; ++x)
                {
                    var p = origin + new Vector3(x+.5f,y+.5f,z+.5f)*cell;
                    if (p.x<lo.x || p.y<lo.y || p.z<lo.z || p.x>hi.x || p.y>hi.y || p.z>hi.z) continue;
                    sum += density[offset + x + n.x*y];
                    ++samples;
                }
            }
            Assert.That(samples, Is.Positive);
            return sum/samples;
        }

        internal static float Soot(FireVolume volume, Vector3 lo, Vector3 hi) => MeanGas(volume, lo, hi).g;

        [UnityTest]
        public IEnumerator PlateDivertsThePlumeAndRemovingItReopensTheFlow()
        {
            if (!FireVolume.Supported || !SystemInfo.supportsAsyncGPUReadback) Assert.Ignore("Requires GPU volume readback");
            yield return new EnterPlayMode();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position = new Vector3(100f,20f,100f);
            Physics.SyncTransforms();
            Assert.That(FireVolume.TryCreate(cube.GetComponent<BoxCollider>()));
            var volume = cube.GetComponentInChildren<FireVolume>();
            volume.enabled = false; // Advance equal, fixed intervals independent of editor frame rate.
            var middleLo = new Vector3(-.22f,.58f,-.22f);
            var middleHi = new Vector3(.22f,.69f,.22f);
            var sideLo = new Vector3(-.73f,.44f,-.23f);
            var sideHi = new Vector3(-.47f,.58f,.23f);
            for (int i=0; i<65; ++i) volume.Step();
            float unobstructed = Soot(volume, middleLo, middleHi);
            float sideBefore = Soot(volume, sideLo, sideHi);
            Assert.That(unobstructed, Is.GreaterThan(.025f));
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.transform.position = cube.transform.position + Vector3.up*1.14f;
            plate.transform.localScale = new Vector3(1f,.17f,.92f);
            Physics.SyncTransforms();
            for (int i=0; i<75; ++i) volume.Step();
            Assert.That(Soot(volume, middleLo, middleHi), Is.LessThan(unobstructed*.01f));
            float sideWithPlate = Soot(volume, sideLo, sideHi);
            Assert.That(sideWithPlate, Is.GreaterThan(sideBefore+.012f), "Soot should spread laterally under the plate");
            plate.SetActive(false);
            Physics.SyncTransforms();
            for (int i=0; i<65; ++i) volume.Step();
            Assert.That(Soot(volume, middleLo, middleHi), Is.GreaterThan(unobstructed*.28f));
            Object.Destroy(cube);
            Object.Destroy(plate);
            yield return new ExitPlayMode();
        }
    }
}
