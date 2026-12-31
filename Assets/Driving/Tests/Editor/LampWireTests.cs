using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Driving.Tests
{
    public class LampWireTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly Type EditorType = typeof(CourtyardObjectEditor);
        CourtyardObjectEditor editor;
        GameObject first, second;

        object Call(string method, params object[] args) =>
            EditorType.GetMethod(method, Private).Invoke(editor, args);

        IList Wires => (IList)EditorType.GetField("lampWires", Private).GetValue(editor);
        LineRenderer Line => (LineRenderer)Wires[0].GetType().GetField("line", Private).GetValue(Wires[0]);

        object Track(GameObject root, string original)
        {
            var item = Activator.CreateInstance(EditorType.GetNestedType("Item", BindingFlags.NonPublic));
            item.GetType().GetField("model").SetValue(item, (int)CourtyardObjectEditor.Model.StreetLamp);
            item.GetType().GetField("original").SetValue(item, original);
            return Call("Track", root, item, null);
        }

        [SetUp]
        public void SetUp()
        {
            var host = new GameObject("Wire test");
            host.SetActive(false);
            editor = host.AddComponent<CourtyardObjectEditor>();
            first = new GameObject("Original");
            second = new GameObject("Copy");
            second.transform.position = Vector3.right * 20;
            var a = Track(first, "lamp:1");
            var b = Track(second, null);
            Call("SelectOne", a, false, false);
            Call("SelectOne", b, true, false);
            Call("ToggleLampWire");
            Call("UpdateLampWires");
        }

        [TearDown]
        public void TearDown()
        {
            Call("ClearLampWires");
            Object.DestroyImmediate(first);
            Object.DestroyImmediate(second);
            Object.DestroyImmediate(editor.gameObject);
        }

        Mesh SpanMesh => Line.GetComponentInChildren<MeshFilter>(true).sharedMesh;

        [TestCase(true)]
        [TestCase(false)]
        public void WalkingViewKeepsVisibleTwistsFromWalkingThroughMaximumRunZoom(bool orthographic)
        {
            var rig = editor.GetComponent<TopDownCamera>();
            var camera = editor.GetComponent<Camera>();
            EditorType.GetField("cameraMode", Private).SetValue(editor, rig);
            EditorType.GetField("view", Private).SetValue(editor, camera);
            rig.target = first.transform;
            camera.orthographic = orthographic;
            camera.orthographicSize = 14;
            camera.fieldOfView = 35;
            var count = SpanMesh.vertexCount;
            var focus = new Vector3(10, 0, 0);
            rig.transform.rotation = Quaternion.Euler(60, 46, 0);
            foreach (float height in new[] { 20f, 25f, 48.5f })
            {
                rig.transform.position = focus - rig.transform.forward * (height / Mathf.Sin(60 * Mathf.Deg2Rad));
                Call("UpdateLampWires");
                Assert.AreEqual(count, SpanMesh.vertexCount);
                Assert.IsFalse(Line.enabled);
                Assert.AreEqual(2, ((IDictionary)EditorType.GetField("clamps", Private).GetValue(editor)).Count);
            }
            rig.transform.position += Vector3.right * 150;
            Call("UpdateLampWires");
            Assert.IsTrue(Line.enabled);
            Assert.AreEqual(0, SpanMesh.vertexCount);
        }

        [Test]
        public void ApproachingFromDistanceRestoresTwistsAtRunningHeight()
        {
            int detailed = SpanMesh.vertexCount;
            editor.transform.position = Vector3.up * 70;
            Call("UpdateLampWires");
            editor.transform.position = new Vector3(10, 25, -15);
            Call("UpdateLampWires");
            Assert.AreEqual(detailed, SpanMesh.vertexCount);
        }

        [Test]
        public void SnowFollowsSliderAndOnlySimpleLineRemainsInDistance()
        {
            var mesh = SpanMesh;
            Assert.AreEqual(2, mesh.subMeshCount);
            Assert.IsNotNull(Line.GetComponentInChildren<MeshRenderer>().sharedMaterials[1]);
            var full = mesh.bounds.max.y;
            Call("SetSnowAmount", .4f);
            Call("UpdateLampWires");
            Assert.Less(mesh.bounds.max.y, full);
            Call("SetSnowAmount", 0f);
            Call("UpdateLampWires");
            Assert.AreEqual(1, mesh.subMeshCount);
            var dryCount = mesh.vertexCount;
            Call("SetSnowAmount", 1f);
            editor.transform.position = new Vector3(10, 5, 37);
            Call("UpdateLampWires");
            Assert.Less(mesh.vertexCount, dryCount);
            Assert.AreEqual(2, mesh.subMeshCount);
            editor.transform.position = Vector3.forward * 70;
            Call("UpdateLampWires");
            Assert.IsTrue(Line.enabled);
            Assert.LessOrEqual(Line.positionCount, 8);
            Assert.AreEqual(0, mesh.vertexCount);
            editor.transform.position = Vector3.zero;
            Call("UpdateLampWires");
            Assert.IsFalse(Line.enabled);
            Assert.Greater(mesh.vertexCount, dryCount);
        }

        [Test]
        public void PairSpreadsNearPostAndMeetsInsideSharedClamp()
        {
            Call("SetSnowAmount", 0f);
            Call("UpdateLampWires");
            var points = SpanMesh.vertices;
            int half = points.Length / 2;
            Assert.Less(Vector3.Distance(points[0], points[half]), .025f);
            Assert.Greater(Vector3.Distance(points[42], points[half + 42]), .1f);
            var third = new GameObject("Third");
            try
            {
                third.transform.position = Vector3.right * 36;
                var selection = (IList)EditorType.GetField("selection", Private).GetValue(editor);
                Call("SelectOne", selection[1], false, false);
                Call("SelectOne", Track(third, null), true, false);
                Call("ToggleLampWire");
                Call("UpdateLampWires");
                var clamps = (IDictionary)EditorType.GetField("clamps", Private).GetValue(editor);
                Assert.AreEqual(3, clamps.Count);
                var other = (LineRenderer)Wires[1].GetType().GetField("line", Private).GetValue(Wires[1]);
                Assert.AreEqual(Line.GetPosition(Line.positionCount - 1), other.GetPosition(0));
            }
            finally { Object.DestroyImmediate(third); }
        }

        [Test]
        public void ReverseSelectionRemovesTheSameWireAndSingleSelectionDoesNothing()
        {
            var selection = (IList)EditorType.GetField("selection", Private).GetValue(editor);
            var firstPost = selection[0];
            var secondPost = selection[1];
            Call("SelectOne", secondPost, false, false);
            Call("ToggleLampWire");
            Assert.AreEqual(1, Wires.Count);
            Call("SelectOne", firstPost, true, false);
            Call("ToggleLampWire");
            Assert.IsEmpty(Wires);
        }

        [Test]
        public void SpanSagsFollowsBothPostsAndHidesWithEitherPost()
        {
            var line = Line;
            Assert.Less(line.GetPosition(line.positionCount / 2).y, line.GetPosition(0).y);
            float before = line.GetPosition(0).z;
            first.transform.position += Vector3.forward;
            second.transform.position += Vector3.up;
            Call("UpdateLampWires");
            Assert.AreEqual(1, line.GetPosition(0).z - before, .002f);
            Assert.AreEqual(1, line.GetPosition(line.positionCount - 1).y - line.GetPosition(0).y, .001f);
            second.SetActive(false);
            Call("UpdateLampWires");
            Assert.IsFalse(line.gameObject.activeSelf);
            second.SetActive(true);
            Call("UpdateLampWires");
            Assert.IsTrue(line.gameObject.activeSelf);
        }

        [Test]
        public void LayoutKeepsBothIdsAndDeletingBothPostsCanBeUndone()
        {
            var layout = Call("CaptureLayout");
            var saved = JsonUtility.FromJson(JsonUtility.ToJson(layout), layout.GetType());
            var wires = (IList)saved.GetType().GetField("lampWires").GetValue(saved);
            var items = (IList)saved.GetType().GetField("items").GetValue(saved);
            var copyId = (string)items[0].GetType().GetField("copyId").GetValue(items[0]);
            Assert.IsNotEmpty(copyId);
            Assert.AreEqual(1, wires.Count);
            Assert.IsTrue((bool)wires[0].GetType().GetMethod("Connects").Invoke(wires[0], new object[] { copyId, "lamp:1" }));
            var selection = (IList)EditorType.GetField("selection", Private).GetValue(editor);
            var targets = Activator.CreateInstance(selection.GetType(), selection);
            Call("DeleteWithUndo", targets);
            Assert.IsEmpty(Wires);
            // Invoke the history entry directly so tests never write a player's layout.
            var history = EditorType.GetField("undoHistory", Private).GetValue(editor);
            var last = history.GetType().GetProperty("Last").GetValue(history);
            var entry = ((Func<bool> revert, Action discard))last.GetType().GetProperty("Value").GetValue(last);
            Assert.IsTrue(entry.revert());
            Call("UpdateLampWires");
            Assert.AreEqual(1, Wires.Count);
            Assert.IsTrue(Line.gameObject.activeSelf);
        }
    }
}
