using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// ������� EditMode-����� ��� �������������� ������ ������������.
/// ��� ����� �� ��������� ����, �� ���������� VR � �� �������� �������� �����.
/// </summary>
public class EditModeTest
{
    private readonly List<GameObject> createdObjects = new List<GameObject>();

    [SetUp]
    public void SetUp()
    {
        createdObjects.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        // ������� ������ �������, ��������� ���������� ������.
        // ������� �������� ����� �� �������������.
        for (int i = createdObjects.Count - 1; i >= 0; i--)
        {
            if (createdObjects[i] != null)
                Object.DestroyImmediate(createdObjects[i]);
        }

        createdObjects.Clear();
    }

    private GameObject CreateObject(string objectName)
    {
        GameObject go = new GameObject(objectName);
        createdObjects.Add(go);
        return go;
    }

    // ------------------------------------------------------------
    // 1. BuildingSnapper: ������ ���������� �������� � �����
    // ------------------------------------------------------------

    /* [Test]
    public void SnapFoundation_RoundsCoordinatesToGridStep()
    {
        Vector3 input = new Vector3(1.13f, 7f, -2.26f);

        Vector3 result = BuildingSnapper.SnapFoundation(input, 0.2f);

        Assert.AreEqual(1.2f, result.x, 0.001f, "���������� X ������ ����������� �� ���� 0.2.");
        Assert.AreEqual(-2.2f, result.z, 0.001f, "���������� Z ������ ����������� �� ���� 0.2.");
        Assert.AreEqual(0.01f, result.y, 0.001f, "��������� ������ ����������� �� ������ 0.01.");
    }

    [Test]
    public void SnapFoundation_DoesNotChangeInputVector()
    {
        Vector3 input = new Vector3(0.37f, 4f, 0.63f);
        Vector3 original = input;

        BuildingSnapper.SnapFoundation(input, 0.2f);

        Assert.AreEqual(original, input, "����� �� ������ �������� �������� Vector3.");
    }

    [TestCase(BuildElementType.Foundation, BuildElementType.Wall, true)]
    [TestCase(BuildElementType.Foundation, BuildElementType.Window, false)]
    [TestCase(BuildElementType.Foundation, BuildElementType.Balcony, false)]
    [TestCase(BuildElementType.Wall, BuildElementType.Window, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Balcony, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Wall, false)]
    [TestCase(BuildElementType.Window, BuildElementType.Wall, false)]
    [TestCase(BuildElementType.Window, BuildElementType.Window, false)]
    [TestCase(BuildElementType.Balcony, BuildElementType.Wall, false)]
    public void CanAttach_ReturnsExpectedCompatibility(
        BuildElementType parent,
        BuildElementType child,
        bool expected)
    {
        Assert.AreEqual(expected, BuildingSnapper.CanAttach(parent, child));
    } */

    // ------------------------------------------------------------
    // 2. BuildElement: ������� �������� � ����� ���������
    // ------------------------------------------------------------

    [Test]
    public void BuildElement_NewComponent_HasFoundationTypeByDefault()
    {
        GameObject go = CreateObject("BuildElement_Test");
        BuildElement element = go.AddComponent<BuildElement>();

        Assert.AreEqual(BuildElementType.Foundation, element.type);
    }

    [Test]
    public void BuildElement_CanStoreWallAndWindowAnchors()
    {
        GameObject root = CreateObject("BuildElement_Root");
        BuildElement element = root.AddComponent<BuildElement>();

        GameObject wallAnchorObject = CreateObject("WallAnchor");
        GameObject windowAnchorObject = CreateObject("WindowAnchor");

        wallAnchorObject.transform.SetParent(root.transform);
        windowAnchorObject.transform.SetParent(root.transform);

        element.wallAnchors = new[] { wallAnchorObject.transform };
        element.windowAnchors = new[] { windowAnchorObject.transform };

        Assert.AreEqual(1, element.wallAnchors.Length);
        Assert.AreSame(wallAnchorObject.transform, element.wallAnchors[0]);

        Assert.AreEqual(1, element.windowAnchors.Length);
        Assert.AreSame(windowAnchorObject.transform, element.windowAnchors[0]);
    }

    // ------------------------------------------------------------
    // 3. Slab.Measure: ���������� ��������� MeshFilter
    // ------------------------------------------------------------

    /* [Test]
    public void SlabMeasure_Cube_ReturnsUnitSizeAndZeroCenter()
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        createdObjects.Add(cube);

        bool measured = Slab.Measure(cube.transform, out Vector3 size, out Vector3 center);

        Assert.IsTrue(measured, "��� ������� � MeshFilter ��������� ������ ���� ��������.");
        Assert.That(size.x, Is.EqualTo(1f).Within(0.001f));
        Assert.That(size.y, Is.EqualTo(1f).Within(0.001f));
        Assert.That(size.z, Is.EqualTo(1f).Within(0.001f));
        Assert.That(center.x, Is.EqualTo(0f).Within(0.001f));
        Assert.That(center.y, Is.EqualTo(0f).Within(0.001f));
        Assert.That(center.z, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void SlabMeasure_ObjectWithoutMesh_ReturnsFalse()
    {
        GameObject empty = CreateObject("Object_Without_Mesh");

        bool measured = Slab.Measure(empty.transform, out Vector3 size, out Vector3 center);

        Assert.IsFalse(measured, "���� MeshFilter �����������, ��������� ������ ������� false.");
    }

    [Test]
    public void SlabMeasure_IncludesChildMeshPosition()
    {
        GameObject root = CreateObject("Slab_Root");
        GameObject child = GameObject.CreatePrimitive(PrimitiveType.Cube);
        createdObjects.Add(child);
        child.transform.SetParent(root.transform, false);
        child.transform.localPosition = new Vector3(2f, 0f, 0f);

        bool measured = Slab.Measure(root.transform, out Vector3 size, out Vector3 center);

        Assert.IsTrue(measured);
        Assert.That(size.x, Is.EqualTo(1f).Within(0.001f));
        Assert.That(center.x, Is.EqualTo(2f).Within(0.001f));
    } */

    // ------------------------------------------------------------
    // 4. Wall: ������� ��������� � �������
    /*     // ------------------------------------------------------------

    [Test]
    public void Wall_SizeMatchesMeshSizeMultipliedByLocalScale()
    {
        GameObject wallObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        createdObjects.Add(wallObject);

        wallObject.transform.localScale = new Vector3(2f, 3f, 0.5f);
        Wall wall = wallObject.AddComponent<Wall>();

        Assert.That(wall.Size.x, Is.EqualTo(2f).Within(0.001f));
        Assert.That(wall.Size.y, Is.EqualTo(3f).Within(0.001f));
        Assert.That(wall.Size.z, Is.EqualTo(0.5f).Within(0.001f));
    }

    [Test]
    public void Wall_GetPoint_ReturnsExpectedLowerLeftPoint()
    {
        GameObject wallObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        createdObjects.Add(wallObject);

        wallObject.transform.position = new Vector3(10f, 5f, 3f);
        wallObject.transform.localScale = new Vector3(4f, 2f, 1f);

        Wall wall = wallObject.AddComponent<Wall>();

        Vector3 point = wall.GetPoint(-1f, -1f);

        Assert.That(point.x, Is.EqualTo(8f).Within(0.001f));
        Assert.That(point.y, Is.EqualTo(4f).Within(0.001f));
        Assert.That(point.z, Is.EqualTo(3f).Within(0.001f));
    } */
}
