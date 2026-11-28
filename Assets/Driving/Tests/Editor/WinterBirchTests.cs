using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Driving.Editor;
namespace Driving.Tests
{
    public class WinterBirchTests
    {
        [Test] public void MatureCourtyardBirchesReachUpperFloorsOfFiveStoreyHouses()
        {
            CourtyardTreesBuilder.Create();
            foreach(var tree in GameObject.Find("Courtyard trees").GetComponentsInChildren<LODGroup>()) {
                var bark=tree.GetLODs()[0].renderers.First(r=>r.name.EndsWith("Bark"));
                Assert.That(bark.bounds.size.y,Is.InRange(12f,15.5f),"Mature birch should reach the upper floors: "+tree.name);
            }
        }
        [Test] public void ThreePersistentBirchPrefabsHaveSnowAndReducingLods()
        {
            for(int v=0;v<3;v++) {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/WinterBirch/Winter Birch {v}.prefab");
                Assert.That(prefab,Is.Not.Null,"Missing snowy Sapling prefab "+v);
                var group=prefab.GetComponent<LODGroup>(); Assert.That(group,Is.Not.Null);
                var lods=group.GetLODs(); Assert.That(lods.Length,Is.EqualTo(3));
                int previous=int.MaxValue;
                foreach(var lod in lods) {
                    Assert.That(lod.renderers.Length,Is.EqualTo(2),"Each LOD needs bark and snow");
                    int triangles=0;
                    foreach(var renderer in lod.renderers) {
                        Assert.That(renderer,Is.Not.Null);
                        var mesh=renderer.GetComponent<MeshFilter>().sharedMesh; Assert.That(mesh,Is.Not.Null);
                        Assert.That(AssetDatabase.Contains(mesh),Is.True,"Mesh must survive scene reload");
                        Assert.That(renderer.sharedMaterials.All(m=>m&&m.shader&&m.shader.isSupported),Is.True);
                        triangles+=mesh.triangles.Length/3;
                    }
                    Assert.That(triangles,Is.LessThan(previous));previous=triangles;
                }
                Assert.That(previous,Is.LessThan(12000));
                var bark=lods[0].renderers.First(r=>r.name.EndsWith("Bark"));
                Assert.That(bark.bounds.size.y,Is.InRange(8f,10.5f),"FBX unit/up-axis conversion");
                Assert.That(bark.sharedMaterials[0].mainTexture,Is.Not.Null,"Bark texture missing");
            }
        }
        [Test] public void CourtyardRebuildUsesSnowyModelsAndTrunkCollision()
        {
            CourtyardTreesBuilder.Create();
            var root=GameObject.Find("Courtyard trees");Assert.That(root,Is.Not.Null);
            var trees=root.GetComponentsInChildren<LODGroup>();Assert.That(trees.Length,Is.GreaterThan(60));
            Assert.That(root.GetComponentsInChildren<Renderer>().Any(r=>r.sharedMaterials.Any(m=>m.name.Contains("foliage"))),Is.False);
            Assert.That(root.GetComponentsInChildren<Collider>().Length,Is.EqualTo(trees.Length));
            foreach(var tree in trees) {
                var col=tree.GetComponent<CapsuleCollider>();Assert.That(col,Is.Not.Null);
                Assert.That(col.isTrigger,Is.False);Assert.That(col.radius,Is.EqualTo(.23f).Within(.001f));
                Assert.That(col.height,Is.GreaterThan(5f));
                Assert.That(PrefabUtility.IsPartOfPrefabInstance(tree),Is.True);
            }
        }
    }
}
