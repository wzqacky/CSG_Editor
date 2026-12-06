#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using SimpleFileBrowser;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public class CSGStateTests
{
    [Test]
    public void HistorySupportsUndoRedoAndDiscardingFutureEdits()
    {
        var storage = new CSGStorage();
        var history = new CSGHistory(CSGState.Serialize(storage));
        storage.Add(new SphereNode());
        history.Record(CSGState.Serialize(storage));
        storage.Add(new BoxNode());
        history.Record(CSGState.Serialize(storage));
        Assert.AreEqual(1, CSGState.Deserialize(history.Undo()).Entities.Count);
        Assert.AreEqual(0, CSGState.Deserialize(history.Undo()).Entities.Count);
        Assert.IsFalse(history.CanUndo);
        Assert.AreEqual(1, CSGState.Deserialize(history.Redo()).Entities.Count);
        storage = CSGState.Deserialize(history.Undo());
        storage.Add(new UnionNode());
        history.Record(CSGState.Serialize(storage));
        Assert.IsFalse(history.CanRedo);
        history.Undo();
        Assert.IsInstanceOf<UnionNode>(CSGState.Deserialize(history.Redo()).Entities[0].node);
    }

    [Test]
    public void StateRoundTripPreservesSharedConnectionsAndNextId()
    {
        var storage = new CSGStorage();
        var sphere = new SphereNode { center = new Vector3(1, 2, 3), rotation = new Vector3(20, 30, 40), radius = 2, color = Color.red };
        var sphereEntity = storage.Add(sphere);
        sphereEntity.graphPosition = new Vector2(40, 80);
        sphereEntity.hasGraphPosition = true;
        sphereEntity.hidden = true;
        var operation = new UnionNode { leftChild = sphere, rightChild = sphere, colorSource = OperationColorSource.Custom, customColor = Color.blue };
        storage.Add(operation);
        storage.Remove(operation);
        storage.Add(operation);

        var restored = CSGState.Deserialize(CSGState.Serialize(storage));
        var restoredSphere = (SphereNode)restored.Entities[0].node;
        var restoredOperation = (UnionNode)restored.Entities[1].node;
        Assert.AreEqual(sphere.center, restoredSphere.center);
        Assert.AreEqual(sphere.rotation, restoredSphere.rotation);
        Assert.AreEqual(sphere.radius, restoredSphere.radius);
        Assert.AreEqual(Color.red, restoredSphere.color);
        Assert.AreEqual(sphereEntity.graphPosition, restored.Entities[0].graphPosition);
        Assert.IsTrue(restored.Entities[0].hasGraphPosition);
        Assert.IsTrue(restored.Entities[0].hidden);
        Assert.IsFalse(restored.Entities[1].hidden);
        Assert.AreSame(restoredSphere, restoredOperation.leftChild);
        Assert.AreSame(restoredSphere, restoredOperation.rightChild);
        Assert.AreEqual(Color.blue, restoredOperation.customColor);
        Assert.AreEqual(4, restored.Add(new BoxNode()).id);
    }

    [Test]
    public void InvalidConnectionsAndCyclesAreRejected()
    {
        var storage = new CSGStorage();
        var operation = new UnionNode();
        storage.Add(operation);
        operation.leftChild = operation;
        string cyclic = CSGState.Serialize(storage);
        Assert.Throws<FormatException>(() => CSGState.Deserialize(cyclic));
        string missing = cyclic.Replace("\"left\": 1", "\"left\": 999");
        Assert.AreNotEqual(cyclic, missing);
        Assert.Throws<FormatException>(() => CSGState.Deserialize(missing));
        Assert.Throws<FormatException>(() => CSGState.Deserialize("{}"));
        Assert.AreEqual(0, CSGState.Deserialize("{\"version\":1,\"nextId\":1,\"nodes\":[]}").CustomShapes.Count);
    }

    [Test]
    public void CustomShapeSnapshotsKeepInputsAndRemainIndependent()
    {
        var storage = new CSGStorage();
        var sphere = new SphereNode { center = Vector3.right, radius = 2 };
        var box = new BoxNode { center = Vector3.up, rotation = Vector3.up * 30f };
        var union = new UnionNode { leftChild = sphere, rightChild = box };
        storage.Add(sphere);
        storage.Add(box).hidden = true;
        storage.Add(union);
        string snapshot = CSGCustomShapes.Capture(storage, new CSGNode[] { union, sphere });
        storage.AddCustomShape("Pair", snapshot);
        sphere.radius = 5;
        var restored = CSGState.Deserialize(CSGState.Serialize(storage));
        Assert.AreEqual(1, restored.CustomShapes.Count);
        var copies = CSGCustomShapes.AddCopy(restored, restored.CustomShapes[0]);
        Assert.AreEqual(3, copies.Count);
        var copiedSphere = (SphereNode)copies[0].node;
        var copiedBox = (BoxNode)copies[1].node;
        var copiedUnion = (UnionNode)copies[2].node;
        Assert.IsTrue(copies[1].hidden);
        Assert.AreEqual(2, copiedSphere.radius);
        Assert.AreEqual(box.rotation, copiedBox.rotation);
        Assert.AreSame(copiedSphere, copiedUnion.leftChild);
        Assert.AreSame(copiedBox, copiedUnion.rightChild);
        copiedSphere.radius = 3;
        Assert.AreEqual(5, ((SphereNode)restored.Entities[0].node).radius);
        Assert.Throws<ArgumentException>(() => storage.AddCustomShape("pair", snapshot));
        Assert.Throws<ArgumentException>(() => CSGCustomShapes.Capture(storage, new CSGNode[] { sphere }));
    }

    [Test]
    public void RotatedBoxUsesItsLocalAxesAndWorldBounds()
    {
        var box = new BoxNode { center = new Vector3(1, 2, 3), size = new Vector3(4, 2, 1), rotation = Vector3.forward * 90f };
        Assert.Less(box.SignedDistance(box.center + Vector3.up * 1.5f), 0);
        Assert.Greater(box.SignedDistance(box.center + Vector3.right * 1.5f), 0);
        Assert.Less(Vector3.Distance(box.GetBounds().size, new Vector3(2, 4, 1)), 0.0001f);

        box.rotation = Vector3.zero;
        Assert.Less(box.SignedDistance(box.center + Vector3.right * 1.5f), 0);
        Assert.AreEqual(box.size, box.GetBounds().size);
    }

    [TestCase(1f, 8_000_000, 65, 513, 129)]
    [TestCase(0.5f, 8_000_000, 50, 785, 197)]
    [TestCase(0.5f, 500_000, 20, 305, 77)]
    public void SamplingUsesTheLargestGridThatFits(float width, int budget, int xPoints, int yPoints, int zPoints)
    {
        var bounds = new Bounds(Vector3.zero, new Vector3(width, 8, 2));
        var grid = Sdf.Sample(point => point.y, bounds, 64, budget);

        Assert.AreEqual(xPoints, grid.GetLength(0));
        Assert.AreEqual(yPoints, grid.GetLength(1));
        Assert.AreEqual(zPoints, grid.GetLength(2));
        Assert.AreEqual(bounds.max.y, grid[xPoints - 1, yPoints - 1, zPoints - 1], 0.0001f);
    }

    [Test]
    public void OperationTransformsItsOutputAndKeepsThatGeometryWhenItsGroupRotates()
    {
        var storage = new CSGStorage();
        var box = new BoxNode { center = Vector3.right * 3, size = new Vector3(4, 2, 1) };
        var sphere = new SphereNode { center = Vector3.left * 3 };
        var operation = new UnionNode { leftChild = box, rightChild = box };
        storage.Add(box);
        storage.Add(sphere);
        storage.Add(operation);
        Assert.AreEqual(box.center, operation.Position);
        Vector3 movedCenter = box.center + new Vector3(1, 2, 3);
        operation.MoveTo(movedCenter);
        Assert.AreEqual(movedCenter, operation.GetBounds().center);
        Assert.Less(operation.SignedDistance(movedCenter), 0);
        Assert.Greater(box.SignedDistance(movedCenter), 0);

        operation.scale = new Vector3(2, 1, 1);
        operation.rotation = Vector3.forward * 90f;
        Vector3 inside = movedCenter + Vector3.up * 3;
        Vector3 outside = movedCenter + Vector3.right * 1.5f;
        Assert.Less(operation.SignedDistance(inside), 0);
        Assert.Greater(operation.SignedDistance(outside), 0);
        Assert.Less(Vector3.Distance(operation.GetBounds().size, new Vector3(2, 8, 1)), 0.0001f);

        storage.AddCustomShape("Transformed operation", CSGCustomShapes.Capture(storage, new CSGNode[] { operation, sphere }));
        var instance = (CustomShapeNode)CSGCustomShapes.AddInstance(storage, storage.CustomShapes[0], out _).node;
        Vector3 pivot = instance.Position;
        Vector3 originalSize = instance.GetBounds().size;
        var size = new Vector3(2f, 1.5f, 0.5f);
        instance.ScaleTo(size);
        Assert.Less(Vector3.Distance(Vector3.Scale(originalSize, size), instance.GetBounds().size), 0.0001f);
        var angles = new Vector3(25, 50, 30);
        instance.RotateTo(angles);
        var restored = CSGState.Deserialize(CSGState.Serialize(storage));
        var restoredInstance = (CustomShapeNode)restored.Entities[6].node;
        var restoredOperation = (UnionNode)restoredInstance.members[2];
        Quaternion rotation = Quaternion.Euler(angles);
        Assert.AreEqual(operation.scale, restoredOperation.scale);
        Assert.AreEqual(operation.rotation, restoredOperation.rotation);
        Assert.AreEqual(size, restoredInstance.Scale);
        Assert.Less(Vector3.Distance(restoredOperation.Position, pivot + rotation * (movedCenter - pivot)), 0.0001f);
        Assert.Less(restoredInstance.SignedDistance(pivot + rotation * Vector3.Scale(inside - pivot, size)), 0);
        Assert.Greater(restoredInstance.SignedDistance(pivot + rotation * Vector3.Scale(outside - pivot, size)), 0);
        restoredInstance.ScaleTo(Vector3.one);
        Assert.Less(restoredInstance.SignedDistance(pivot + rotation * (inside - pivot)), 0);
    }

    [Test]
    public void LegacyCustomShapeSizePreservesBakedGeometry()
    {
        const string json = "{\"version\":1,\"nextId\":3,\"nodes\":[" +
            "{\"id\":1,\"type\":\"SphereNode\",\"radius\":2}," +
            "{\"id\":2,\"type\":\"CustomShapeNode\",\"shapeName\":\"Example\",\"shapeScale\":2,\"members\":[1]}]}";
        var storage = CSGState.Deserialize(json);
        var shape = (CustomShapeNode)storage.Entities[1].node;
        Assert.AreEqual(Vector3.one * 2f, shape.Scale);
        Assert.AreEqual(Vector3.one * 4f, shape.GetBounds().size);
        shape.ScaleTo(new Vector3(1, 2, 2));
        Assert.AreEqual(new Vector3(2, 4, 4), shape.GetBounds().size);
    }

    [Test]
    public void CustomShapeInstanceCombinesItsOutputsAndRoundTripsAsAnInput()
    {
        var storage = new CSGStorage();
        var sphere = new SphereNode { center = Vector3.left * 3 };
        var box = new BoxNode { center = Vector3.right * 3 };
        storage.Add(sphere);
        storage.Add(box);
        storage.AddCustomShape("Pair", CSGCustomShapes.Capture(storage, new CSGNode[] { sphere, box }));
        var instance = (CustomShapeNode)CSGCustomShapes.AddInstance(storage, storage.CustomShapes[0], out _).node;
        var union = new UnionNode { leftChild = instance, rightChild = sphere };
        storage.Add(union);
        var offset = new Vector3(2, 4, -3);
        instance.MoveTo(instance.GetBounds().center + offset);
        Vector3 pivot = instance.Position;
        var angles = new Vector3(0, 35, 45);
        instance.RotateTo(angles);
        instance.SetColor(Color.magenta);

        var restored = CSGState.Deserialize(CSGState.Serialize(storage));
        var restoredInstance = (CustomShapeNode)restored.Entities[4].node;
        Assert.AreSame(restoredInstance, ((UnionNode)restored.Entities[5].node).leftChild);
        Assert.AreEqual(2, restoredInstance.members.Count);
        Assert.AreEqual(pivot, restoredInstance.Position);
        Assert.AreEqual(angles, restoredInstance.Rotation);
        Quaternion rotation = Quaternion.Euler(angles);
        Assert.Less(restoredInstance.SignedDistance(pivot + rotation * (sphere.center + offset - pivot)), 0);
        Assert.Less(restoredInstance.SignedDistance(pivot + rotation * (box.center + offset - pivot)), 0);
        Assert.Greater(restoredInstance.SignedDistance(pivot), 0);
        Assert.AreEqual(Color.magenta, restoredInstance.GetColor());
        foreach (var member in restoredInstance.members)
            Assert.AreEqual(Color.magenta, member.GetColor());
        Assert.AreEqual(Color.gray, sphere.color);
        Assert.AreEqual(Color.gray, box.color);
        restoredInstance.RotateTo(Vector3.zero);
        Assert.AreEqual(pivot, restoredInstance.Position);
        Assert.Less(Vector3.Distance(((BoxNode)restoredInstance.members[1]).center, box.center + offset), 0.0001f);

        var snapshot = CSGState.Deserialize(CSGCustomShapes.Capture(storage, new CSGNode[] { union, instance }));
        Assert.AreEqual(5, snapshot.Entities.Count);
        Assert.AreSame(snapshot.Entities[3].node, ((UnionNode)snapshot.Entities[4].node).leftChild);
    }

    [Test]
    public void ObjIndicesUseSeparateVertexAndNormalOffsets()
    {
        var first = new Mesh();
        var second = new Mesh();
        try
        {
            var vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            first.vertices = vertices;
            first.triangles = new[] { 0, 1, 2 };
            second.vertices = vertices;
            second.triangles = new[] { 0, 1, 2 };
            second.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward };
            string obj = CSGObjExporter.Serialize(new[]
            {
                new KeyValuePair<string, Mesh>("first", first),
                new KeyValuePair<string, Mesh>("second", second)
            });
            StringAssert.Contains("f 1 2 3\n", obj);
            StringAssert.Contains("f 4//1 5//2 6//3\n", obj);
            Assert.Throws<InvalidOperationException>(() => CSGObjExporter.Serialize(new KeyValuePair<string, Mesh>[0]));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(first);
            UnityEngine.Object.DestroyImmediate(second);
        }
    }

    [UnityTest]
    public IEnumerator RuntimeHistoryAndFilesRestoreTheGraph()
    {
        yield return new EnterPlayMode();
        EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/SampleScene.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        yield return null;
        var ui = UnityEngine.Object.FindAnyObjectByType<CSGRuntimeUI>();
        if (ui == null)
            ui = new GameObject("CSG Runtime UI Test").AddComponent<CSGRuntimeUI>();
        Assert.IsTrue(ui.enabled);
        string prefix = Path.Combine(Path.GetTempPath(), "csg-test-" + Guid.NewGuid().ToString("N"));
        string statePath = prefix + ".json";
        string objPath = prefix + ".obj";
        try
        {
            Call(ui, "AddNode", new SphereNode(), (Vector2?)new Vector2(30, 30));
            Call(ui, "AddNode", new UnionNode(), (Vector2?)new Vector2(350, 30));
            var storage = (CSGStorage)Field(ui, "m_storage");
            var operation = (UnionNode)storage.Entities[1].node;
            operation.leftChild = storage.Entities[0].node;
            operation.rightChild = storage.Entities[0].node;
            Call(ui, "RecordHistory");
            SendShortcut(ui, KeyCode.Z);
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.IsNull(((UnionNode)storage.Entities[1].node).leftChild);
            SendShortcut(ui, KeyCode.Y);
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreSame(storage.Entities[0].node, ((UnionNode)storage.Entities[1].node).leftChild);
            operation = (UnionNode)storage.Entities[1].node;
            var operationCard = NodeCard(ui, operation);
            var positionX = operationCard.Q("position-fields").Q<FloatField>();
            Assert.IsTrue(positionX.enabledInHierarchy);
            positionX.value = 2f;
            operationCard.Q("size-fields").Q<FloatField>().value = 1.25f;
            operationCard.Q("rotation-fields").Q<FloatField>().value = 30f;
            Assert.AreEqual(2f, operation.Position.x);
            Assert.AreEqual(Vector3.zero, ((SphereNode)operation.leftChild).center);
            Assert.AreEqual(1.25f, operation.scale.x);
            Assert.AreEqual(30f, operation.rotation.x);
            Assert.AreEqual("Input A (Left)", operationCard.Q<DropdownField>().value);
            Assert.IsNotNull(operationCard.Q<Button>(className: "color-picker-button"));
            var previews = (IDictionary)Field(ui, "m_previews");
            var inputVisibility = NodeCard(ui, operation.leftChild).Q<Toggle>("scene-visibility");
            inputVisibility.value = false;
            Assert.IsTrue(previews.Contains(operation));
            inputVisibility.value = true;
            var operationVisibility = operationCard.Q<Toggle>("scene-visibility");
            Assert.IsTrue(operationVisibility.value);
            operationVisibility.value = false;
            Assert.AreEqual(0, previews.Count);
            operationVisibility.value = true;
            Assert.IsTrue(previews.Contains(operation));
            Call(ui, "OpenAddMenu", Vector2.zero);
            Assert.AreEqual(DisplayStyle.Flex, ((VisualElement)Field(ui, "m_addMenu")).style.display.value);
            Assert.IsTrue(((Button)Field(ui, "m_undoButton")).enabledSelf);
            Assert.IsFalse(((Button)Field(ui, "m_redoButton")).enabledSelf);
            Call(ui, "CloseAddMenu");
            Call(ui, "ShowSaveStateDialog");
            Assert.IsTrue(FileBrowser.IsOpen);
            SendShortcut(ui, KeyCode.Z);
            Assert.AreSame(storage, Field(ui, "m_storage"));
            FileBrowser.HideDialog(true);
            Assert.IsFalse(FileBrowser.IsOpen);
            Call(ui, "ShowSaveStateDialog");
            SelectFile(statePath);
            Assert.IsTrue(File.Exists(statePath));
            Call(ui, "ShowExportObjDialog");
            Assert.IsTrue(FileBrowser.IsOpen);
            SelectFile(objPath);
            Assert.IsTrue(File.Exists(objPath));
            StringAssert.Contains("\nf ", File.ReadAllText(objPath));
            var operationMesh = PreviewMesh(previews, operation);
            Bounds operationBounds = operationMesh.bounds;
            var markerBounds = new Bounds(operationBounds.center + Vector3.back * 10, operationBounds.size);
            operationMesh.bounds = markerBounds;
            var longBox = new BoxNode { size = new Vector3(3, 1, 1) };
            Call(ui, "AddNode", longBox, (Vector2?)new Vector2(700, 30));
            Assert.AreEqual(markerBounds, operationMesh.bounds);
            operationMesh.bounds = operationBounds;
            var boxMesh = PreviewMesh(previews, longBox);
            int editingVertices = boxMesh.vertexCount;
            var root = ((UIDocument)Field(ui, "m_document")).rootVisualElement;
            Click(root.Q<Button>("build-full-detail"));
            int fullDetailVertices = boxMesh.vertexCount;
            Assert.Greater(fullDetailVertices, editingVertices);
            NodeCard(ui, longBox).Q<FloatField>().value = 0.25f;
            int editedVertices = boxMesh.vertexCount;
            Assert.Less(editedVertices, fullDetailVertices);
            Call(ui, "ExportObj", objPath);
            Assert.Greater(boxMesh.vertexCount, editedVertices);
            Bounds boxBounds = boxMesh.bounds;
            markerBounds = new Bounds(boxBounds.center + Vector3.back * 10, boxBounds.size);
            boxMesh.bounds = markerBounds;
            float operationHeight = operationMesh.bounds.size.y;
            NodeCard(ui, operation.leftChild).Q<FloatField>("radius-field").value += 0.25f;
            Assert.Greater(operationMesh.bounds.size.y, operationHeight);
            Assert.AreEqual(markerBounds, boxMesh.bounds);

            var operationInput = operation.leftChild;
            Click(operationCard.Q<Button>(className: "node-disconnect"));
            Assert.IsNull(operation.leftChild);
            Assert.IsFalse(previews.Contains(operation));
            Assert.IsTrue(previews.Contains(operationInput));
            Assert.AreEqual(markerBounds, boxMesh.bounds);
            Call(ui, "ChangeOperationInput", operation, true, operationInput);
            Assert.IsTrue(previews.Contains(operation));
            Assert.IsFalse(previews.Contains(operationInput));
            Assert.AreEqual(markerBounds, boxMesh.bounds);
            boxMesh.bounds = boxBounds;
            Call(ui, "ShowImportStateDialog");
            Assert.IsTrue(FileBrowser.IsOpen);
            SelectFile(statePath);
            Assert.AreEqual(2, ((CSGStorage)Field(ui, "m_storage")).Entities.Count);
            Call(ui, "Undo");
            Assert.AreEqual(3, ((CSGStorage)Field(ui, "m_storage")).Entities.Count);
            File.WriteAllText(statePath, "{}");
            LogAssert.Expect(LogType.Error, "Import failed: Invalid or unsupported CSG state file.");
            Call(ui, "ImportState", statePath);
            Assert.AreEqual(3, ((CSGStorage)Field(ui, "m_storage")).Entities.Count);
            storage = (CSGStorage)Field(ui, "m_storage");
            Call(ui, "SelectNode", storage.Entities[0].node, false);
            ShiftClickNode(ui, storage.Entities[2].node, true);
            Assert.AreEqual(2, ((HashSet<CSGNode>)Field(ui, "m_selected")).Count);
            ShiftClickNode(ui, storage.Entities[2].node);
            Assert.AreEqual(1, ((HashSet<CSGNode>)Field(ui, "m_selected")).Count);
            ShiftClickNode(ui, storage.Entities[2].node);
            Call(ui, "ShowCreateShapeDialog");
            ((TextField)Field(ui, "m_dialogName")).value = "";
            Call(ui, "CreateCustomShape");
            Assert.AreEqual(0, storage.CustomShapes.Count);
            Assert.IsNotEmpty(((Label)Field(ui, "m_dialogError")).text);
            ((TextField)Field(ui, "m_dialogName")).value = "My shape";
            Call(ui, "CreateCustomShape");
            Assert.AreEqual(1, storage.CustomShapes.Count);
            Assert.AreEqual(1, CSGState.Deserialize(CSGState.Serialize(storage)).CustomShapes.Count);
            Call(ui, "Undo");
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(0, storage.CustomShapes.Count);
            Call(ui, "Redo");
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(1, storage.CustomShapes.Count);
            float originalSpacing = storage.Entities[2].graphPosition.x - storage.Entities[0].graphPosition.x;
            var customMenu = (VisualElement)Field(ui, "m_customMenu");
            var addShape = customMenu.Q<Button>(className: "custom-shape-add");
            Assert.AreEqual("My shape", addShape.text);
            Click(addShape);
            Assert.AreEqual(6, storage.Entities.Count);
            Assert.AreEqual(originalSpacing, storage.Entities[4].graphPosition.x - storage.Entities[3].graphPosition.x);
            var instance = (CustomShapeNode)storage.Entities[5].node;
            var instanceView = NodeCard(ui, instance);
            var mergedCard = instanceView.Q("custom-shape-card");
            var toolbar = instanceView.Q("custom-shape-toolbar");
            var expand = mergedCard.Q<Button>("custom-shape-toggle");
            var memberCard = NodeCard(ui, instance.members[0]);
            var member = (PrimitiveNode)instance.members[0];
            float originalMemberX = member.center.x;
            Assert.AreEqual(DisplayStyle.Flex, mergedCard.style.display.value);
            Assert.AreEqual(DisplayStyle.None, memberCard.style.display.value);
            var mergedX = mergedCard.Q<FloatField>();
            mergedX.value += 2f;
            Assert.AreEqual(originalMemberX + 2f, member.center.x);
            mergedCard.Q("rotation-fields").Q<FloatField>().value = 45f;
            Assert.AreEqual(45f, instance.Rotation.x);
            var sizeField = mergedCard.Q("size-fields").Q<FloatField>();
            Assert.AreEqual(1f, sizeField.value);
            var memberMesh = PreviewMesh(previews, member);
            Vector3 originalMeshSize = memberMesh.bounds.size;
            operationMesh = PreviewMesh(previews, storage.Entities[1].node);
            operationBounds = operationMesh.bounds;
            markerBounds = new Bounds(operationBounds.center + Vector3.back * 10, operationBounds.size);
            operationMesh.bounds = markerBounds;
            sizeField.value = 2f;
            Assert.Less(Vector3.Distance(Vector3.Scale(originalMeshSize, new Vector3(2, 1, 1)),
                memberMesh.bounds.size), 0.0001f);
            Assert.AreEqual(markerBounds, operationMesh.bounds);
            operationMesh.bounds = operationBounds;
            Click(expand);
            Assert.AreEqual(DisplayStyle.None, mergedCard.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, toolbar.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, memberCard.style.display.value);
            var memberX = memberCard.Q<FloatField>();
            Assert.AreEqual(member.center.x, memberX.value);
            Assert.AreEqual(member.rotation.x, memberCard.Q("rotation-fields").Q<FloatField>().value);
            memberX.value -= 1f;
            Click(toolbar.Q<Button>("custom-shape-collapse"));
            Assert.AreEqual(DisplayStyle.Flex, mergedCard.style.display.value);
            Assert.AreEqual(DisplayStyle.None, toolbar.style.display.value);
            Assert.AreEqual(DisplayStyle.None, memberCard.style.display.value);
            Assert.AreEqual(instance.Position.x, mergedCard.Q<FloatField>().value);
            Assert.AreEqual(45f, mergedCard.Q("rotation-fields").Q<FloatField>().value);
            Assert.AreEqual(2f, mergedCard.Q("size-fields").Q<FloatField>().value);
            Call(ui, "Undo");
            Call(ui, "Undo");
            Call(ui, "Undo");
            Call(ui, "Undo");
            Call(ui, "Undo");
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(3, storage.Entities.Count);
            Assert.AreEqual(1, storage.CustomShapes.Count);
            Call(ui, "Redo");
            storage = (CSGStorage)Field(ui, "m_storage");
            instance = (CustomShapeNode)storage.Entities[5].node;
            Assert.AreEqual(DisplayStyle.None, NodeCard(ui, instance.members[0]).style.display.value);
            instanceView = NodeCard(ui, instance);
            var groupVisibility = instanceView.Q<Toggle>("scene-visibility");
            groupVisibility.value = false;
            foreach (var part in instance.members)
                Assert.IsFalse(previews.Contains(part));
            Click(instanceView.Q<Button>("custom-shape-toggle"));
            Assert.AreSame(groupVisibility, instanceView.Q("custom-shape-toolbar").Q<Toggle>("scene-visibility"));
            groupVisibility.value = true;
            foreach (var part in instance.members)
                Assert.IsTrue(previews.Contains(part));
            Call(ui, "Undo");
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.IsTrue(storage.Entities[5].hidden);
            Call(ui, "Undo");
            storage = (CSGStorage)Field(ui, "m_storage");
            instance = (CustomShapeNode)storage.Entities[5].node;
            Click(NodeCard(ui, instance).Q<Button>(className: "node-delete"));
            Assert.AreEqual(3, storage.Entities.Count);
            Call(ui, "Undo");
            Assert.AreEqual(6, ((CSGStorage)Field(ui, "m_storage")).Entities.Count);
            Call(ui, "Undo");
            storage = (CSGStorage)Field(ui, "m_storage");
            Click(((VisualElement)Field(ui, "m_customMenu")).Q<Button>(className: "node-delete"));
            Assert.AreEqual(0, storage.CustomShapes.Count);
            Assert.AreEqual(3, storage.Entities.Count);
            Call(ui, "Undo");
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(1, storage.CustomShapes.Count);

            var removeSelected = (Button)Field(ui, "m_removeButton");
            Assert.IsFalse(removeSelected.enabledSelf);
            Call(ui, "SelectNode", storage.Entities[0].node, false);
            ShiftClickNode(ui, storage.Entities[2].node);
            Call(ui, "OpenAddMenu", Vector2.zero);
            Assert.IsTrue(removeSelected.enabledSelf);
            Click(removeSelected);
            Assert.IsFalse(removeSelected.enabledSelf);
            Assert.AreEqual(1, storage.Entities.Count);
            operation = (UnionNode)storage.Entities[0].node;
            Assert.IsNull(operation.leftChild);
            Assert.IsNull(operation.rightChild);
            Call(ui, "Undo");
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(3, storage.Entities.Count);
            operation = (UnionNode)storage.Entities[1].node;
            Assert.AreSame(storage.Entities[0].node, operation.leftChild);
            Assert.AreSame(storage.Entities[0].node, operation.rightChild);

            var source = storage.Entities[0];
            Vector2 sourceStart = source.graphPosition;
            Vector2 operationStart = storage.Entities[1].graphPosition;
            Vector2 otherStart = storage.Entities[2].graphPosition;
            Vector2 movement = new Vector2(30, 40);
            Call(ui, "SelectNode", source.node, false);
            ShiftClickNode(ui, operation);
            DragCard(ui, source, movement);
            Assert.Less(Vector2.Distance(sourceStart + movement, source.graphPosition), 0.01f);
            Assert.Less(Vector2.Distance(operationStart + movement, storage.Entities[1].graphPosition), 0.01f);
            Assert.AreEqual(otherStart, storage.Entities[2].graphPosition);

            string previousClipboard = GUIUtility.systemCopyBuffer;
            try
            {
                SendShortcut(ui, KeyCode.C);
                SendShortcut(ui, KeyCode.V);
                Assert.AreEqual(5, storage.Entities.Count);
                var pastedInput = storage.Entities[3];
                var pastedOperation = storage.Entities[4];
                Assert.AreNotEqual(source.id, pastedInput.id);
                Assert.AreSame(pastedInput.node, ((UnionNode)pastedOperation.node).leftChild);
                Assert.AreSame(pastedInput.node, ((UnionNode)pastedOperation.node).rightChild);
                Assert.Less(Vector2.Distance(operationStart - sourceStart,
                    pastedOperation.graphPosition - pastedInput.graphPosition), 0.01f);
                Assert.AreEqual(2, ((HashSet<CSGNode>)Field(ui, "m_selected")).Count);
            }
            finally
            {
                GUIUtility.systemCopyBuffer = previousClipboard;
            }
            SendShortcut(ui, KeyCode.Z);
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(3, storage.Entities.Count);
            Assert.Less(Vector2.Distance(sourceStart + movement, storage.Entities[0].graphPosition), 0.01f);
            SendShortcut(ui, KeyCode.Z);
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(sourceStart, storage.Entities[0].graphPosition);
            Assert.AreEqual(operationStart, storage.Entities[1].graphPosition);

            Call(ui, "NewDocument");
            Assert.AreEqual(DisplayStyle.Flex, ((VisualElement)Field(ui, "m_dialog")).style.display.value);
            Call(ui, "CloseDialog");
            Assert.AreEqual(3, ((CSGStorage)Field(ui, "m_storage")).Entities.Count);
            Call(ui, "NewDocument");
            ((Action)Field(ui, "m_dialogAction"))();
            storage = (CSGStorage)Field(ui, "m_storage");
            Assert.AreEqual(0, storage.Entities.Count);
            Assert.AreEqual(0, storage.CustomShapes.Count);
            Assert.IsFalse(((CSGHistory)Field(ui, "m_history")).CanUndo);
            Assert.IsFalse(((CSGHistory)Field(ui, "m_history")).CanRedo);
            Call(ui, "NewDocument");
            Assert.AreEqual(DisplayStyle.None, ((VisualElement)Field(ui, "m_dialog")).style.display.value);
        }
        finally
        {
            if (FileBrowser.IsOpen) FileBrowser.HideDialog(true);
            if (File.Exists(statePath)) File.Delete(statePath);
            if (File.Exists(objPath)) File.Delete(objPath);
        }
        yield return new ExitPlayMode();
    }

    private static object Field(object target, string name)
    {
        return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    private static void Call(object target, string name, params object[] arguments)
    {
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, arguments);
    }

    private static void SelectFile(string path)
    {
        Call(FileBrowser.Instance, "OnOperationSuccessful", (object)new[] { path });
        Assert.IsFalse(FileBrowser.IsOpen);
    }

    private static void Click(Button button)
    {
        typeof(Clickable).GetMethod("Invoke", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(button.clickable, new object[] { null });
    }

    private static void ShiftClickNode(CSGRuntimeUI ui, CSGNode node, bool field = false)
    {
        var card = NodeCard(ui, node);
        VisualElement target = field ? (VisualElement)card.Q<FloatField>() : card.Q<Label>(className: "node-title");
        Assert.IsNotNull(target);
        using (var evt = PointerDownEvent.GetPooled(new Event
        {
            type = EventType.MouseDown, button = 0, modifiers = EventModifiers.Shift
        }))
        {
            Assert.IsTrue(evt.shiftKey);
            evt.target = target;
            target.SendEvent(evt);
        }
    }

    private static VisualElement NodeCard(CSGRuntimeUI ui, CSGNode node)
    {
        var nodes = Field(ui, "m_nodes");
        var item = nodes.GetType().GetProperty("Item").GetValue(nodes, new object[] { node });
        return (VisualElement)item.GetType().GetField("element").GetValue(item);
    }

    private static Mesh PreviewMesh(IDictionary previews, CSGNode node)
    {
        var preview = previews[node];
        return (Mesh)preview.GetType().GetField("mesh").GetValue(preview);
    }

    private static void DragCard(CSGRuntimeUI ui, CSGStorage.Entity entity, Vector2 delta)
    {
        var canvas = (VisualElement)Field(ui, "m_canvas");
        var title = NodeCard(ui, entity.node).Q<Label>(className: "node-title");
        Vector2 start = canvas.LocalToWorld(entity.graphPosition);
        Vector2 end = canvas.LocalToWorld(entity.graphPosition + delta);
        using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = start }))
        {
            down.target = title;
            title.SendEvent(down);
        }
        using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = end }))
        {
            move.target = canvas;
            canvas.SendEvent(move);
        }
        using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = end }))
        {
            up.target = canvas;
            canvas.SendEvent(up);
        }
    }

    private static void SendShortcut(CSGRuntimeUI ui, KeyCode key)
    {
        var root = ((UIDocument)Field(ui, "m_document")).rootVisualElement;
        var canvas = (VisualElement)Field(ui, "m_canvas");
        canvas.Focus();
        using (var evt = KeyDownEvent.GetPooled(new Event
        {
            type = EventType.KeyDown, keyCode = key,
            modifiers = Application.platform == RuntimePlatform.OSXEditor ? EventModifiers.Command : EventModifiers.Control
        }))
        {
            Assert.IsTrue(evt.actionKey);
            Assert.IsNotNull(root.panel);
            canvas.SendEvent(evt);
        }
    }
}
#endif
