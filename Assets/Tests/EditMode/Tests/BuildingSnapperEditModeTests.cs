using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Edit Mode: чистая логика привязки и совместимости элементов без Play Mode.
/// </summary>
public class BuildingSnapperEditModeTests
{
    private GameObject _planeObject;
    private Transform _buildPlane;

    [SetUp]
    public void SetUp()
    {
        _planeObject = new GameObject("BuildPlane");
        _buildPlane = _planeObject.transform;
        _buildPlane.position = Vector3.zero;
        _buildPlane.rotation = Quaternion.identity;
        _buildPlane.localScale = Vector3.one;
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_planeObject);
    }

    [TestCase(BuildElementType.Foundation, BuildElementType.Wall, true)]
    [TestCase(BuildElementType.Foundation, BuildElementType.Stairs, true)]
    [TestCase(BuildElementType.Foundation, BuildElementType.Window, false)]
    [TestCase(BuildElementType.Wall, BuildElementType.Window, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Balcony, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Overlap, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Roof, false)]
    [TestCase(BuildElementType.Overlap, BuildElementType.InterfloorCornice, true)]
    [TestCase(BuildElementType.Overlap, BuildElementType.Roof, true)]
    [TestCase(BuildElementType.Stairs, BuildElementType.Handrail, true)]
    [TestCase(BuildElementType.Stairs, BuildElementType.Wall, false)]
    [TestCase(BuildElementType.Roof, BuildElementType.Wall, false)]
    public void CanAttach_ReturnsExpectedCompatibility(
        BuildElementType parent,
        BuildElementType child,
        bool expected)
    {
        Assert.AreEqual(expected, BuildingSnapper.CanAttach(parent, child));
    }

    [Test]
    public void TrySnapFoundation_WithoutPlane_ReturnsFalse()
    {
        Ray ray = new Ray(Vector3.up * 2f, Vector3.down);

        bool snapped = BuildingSnapper.TrySnapFoundation(
            ray,
            10f,
            null,
            0.4f,
            out Vector3 position);

        Assert.IsFalse(snapped);
        Assert.AreEqual(Vector3.zero, position);
    }

    [Test]
    public void TrySnapFoundation_HitsPlane_SnapsToGridStep()
    {
        const float gridStep = 0.4f;
        // Точка попадания ~ (0.23, 0, 0.57) → округление к (0.4, 0, 0.4) или (0.0, 0, 0.4)
        Vector3 origin = new Vector3(0.23f, 5f, 0.57f);
        Ray ray = new Ray(origin, Vector3.down);

        bool snapped = BuildingSnapper.TrySnapFoundation(
            ray,
            20f,
            _buildPlane,
            gridStep,
            out Vector3 position);

        Assert.IsTrue(snapped);
        Assert.AreEqual(Mathf.Round(0.23f / gridStep) * gridStep, position.x, 1e-4f);
        Assert.AreEqual(_buildPlane.position.y, position.y, 1e-4f);
        Assert.AreEqual(Mathf.Round(0.57f / gridStep) * gridStep, position.z, 1e-4f);
    }

    [Test]
    public void TrySnapFoundation_RayMissesPlane_ReturnsFalse()
    {
        Ray ray = new Ray(Vector3.up * 2f, Vector3.up);

        bool snapped = BuildingSnapper.TrySnapFoundation(
            ray,
            10f,
            _buildPlane,
            0.4f,
            out _);

        Assert.IsFalse(snapped);
    }

    [Test]
    public void IsInsideBuildPlane_CenterInside_ReturnsTrue()
    {
        bool inside = BuildingSnapper.IsInsideBuildPlane(
            Vector3.zero,
            new Vector3(1f, 0.2f, 1f),
            _buildPlane);

        Assert.IsTrue(inside);
    }

    [Test]
    public void IsInsideBuildPlane_GhostTooLargeForPlane_ReturnsFalse()
    {
        // Unity Plane локально ±5; фундамент 12×12 не помещается целиком
        bool inside = BuildingSnapper.IsInsideBuildPlane(
            Vector3.zero,
            new Vector3(12f, 0.2f, 12f),
            _buildPlane);

        Assert.IsFalse(inside);
    }

    [Test]
    public void IsInsideBuildPlane_WithoutPlane_ReturnsFalse()
    {
        Assert.IsFalse(
            BuildingSnapper.IsInsideBuildPlane(Vector3.zero, Vector3.one, null));
    }

    [Test]
    public void SnapCorniceToOverlapSide_AlignsTopAndClampsAlongEdge()
    {
        GameObject overlapObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        overlapObject.transform.position = new Vector3(0f, 2f, 0f);
        overlapObject.transform.localScale = new Vector3(4f, 0.2f, 2f);
        Collider overlapCollider = overlapObject.GetComponent<Collider>();

        Vector3 hitNormal = Vector3.forward;
        Vector3 corniceExtents = new Vector3(0.1f, 0.15f, 0.5f);
        Vector3 center = new Vector3(10f, 0f, 1f); // далеко по X — должен зажать вдоль грани

        BuildingSnapper.SnapCorniceToOverlapSide(
            hitNormal,
            overlapCollider,
            corniceExtents,
            ref center);

        Bounds overlapBounds = overlapCollider.bounds;
        Assert.AreEqual(overlapBounds.max.y - corniceExtents.y, center.y, 1e-3f);

        Object.DestroyImmediate(overlapObject);
    }
}
