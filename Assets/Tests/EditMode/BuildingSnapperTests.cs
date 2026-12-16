using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Utils;

/// <summary>
/// EditMode-тесты статического класса BuildingSnapper.
/// Сцена не нужна: создаём временные GameObject и удаляем их в TearDown.
/// </summary>
public class BuildingSnapperTests
{
    private readonly Vector3EqualityComparer _vectorComparer = new Vector3EqualityComparer(1e-4f);
    private readonly List<GameObject> _created = new List<GameObject>();

    private GameObject Make(string objectName)
    {
        GameObject gameObject = new GameObject(objectName);
        _created.Add(gameObject);
        return gameObject;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject gameObject in _created)
        {
            if (gameObject != null)
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        _created.Clear();
    }

    // ------------------------------------------------------------------
    // CanAttach
    // ------------------------------------------------------------------

    [TestCase(BuildElementType.Foundation, BuildElementType.Wall, true)]
    [TestCase(BuildElementType.Foundation, BuildElementType.Stairs, true)]
    [TestCase(BuildElementType.Foundation, BuildElementType.Window, false)]
    [TestCase(BuildElementType.Foundation, BuildElementType.Roof, false)]
    [TestCase(BuildElementType.Wall, BuildElementType.Wall, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Window, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Balcony, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Overlap, true)]
    [TestCase(BuildElementType.Wall, BuildElementType.Roof, false)]
    [TestCase(BuildElementType.Wall, BuildElementType.Foundation, false)]
    [TestCase(BuildElementType.Overlap, BuildElementType.InterfloorCornice, true)]
    [TestCase(BuildElementType.Overlap, BuildElementType.Wall, true)]
    [TestCase(BuildElementType.Overlap, BuildElementType.Roof, true)]
    [TestCase(BuildElementType.Overlap, BuildElementType.Stairs, true)]
    [TestCase(BuildElementType.Overlap, BuildElementType.Window, false)]
    [TestCase(BuildElementType.Stairs, BuildElementType.Handrail, true)]
    [TestCase(BuildElementType.Stairs, BuildElementType.Wall, false)]
    public void CanAttach_ReturnsExpected(BuildElementType parent, BuildElementType child, bool expected)
    {
        Assert.AreEqual(expected, BuildingSnapper.CanAttach(parent, child));
    }

    [Test]
    public void CanAttach_ElementsWithoutChildren_NeverAttachAnything()
    {
        BuildElementType[] leafTypes =
        {
            BuildElementType.Window,
            BuildElementType.Balcony,
            BuildElementType.InterfloorCornice,
            BuildElementType.Roof,
            BuildElementType.Handrail,
        };

        foreach (BuildElementType parent in leafTypes)
        {
            foreach (BuildElementType child in (BuildElementType[])Enum.GetValues(typeof(BuildElementType)))
            {
                Assert.IsFalse(
                    BuildingSnapper.CanAttach(parent, child),
                    $"{parent} не должен принимать {child}");
            }
        }
    }

    // ------------------------------------------------------------------
    // TrySnapFoundation
    // ------------------------------------------------------------------

    [Test]
    public void TrySnapFoundation_SnapsHitPointToGrid()
    {
        Transform plane = Make("Plane").transform;
        Ray ray = new Ray(new Vector3(0.13f, 5f, 0.07f), Vector3.down);

        bool result = BuildingSnapper.TrySnapFoundation(ray, 100f, plane, 0.2f, out Vector3 snap);

        Assert.IsTrue(result);
        Assert.That(snap, Is.EqualTo(new Vector3(0.2f, 0f, 0f)).Using(_vectorComparer));
    }

    [Test]
    public void TrySnapFoundation_UsesPlaneHeightForY()
    {
        Transform plane = Make("Plane").transform;
        plane.position = new Vector3(0f, 1f, 0f);
        Ray ray = new Ray(new Vector3(0f, 5f, 0f), Vector3.down);

        bool result = BuildingSnapper.TrySnapFoundation(ray, 100f, plane, 0.2f, out Vector3 snap);

        Assert.IsTrue(result);
        Assert.AreEqual(1f, snap.y, 1e-4f);
    }

    [Test]
    public void TrySnapFoundation_RayParallelToPlane_ReturnsFalse()
    {
        Transform plane = Make("Plane").transform;
        Ray ray = new Ray(new Vector3(0f, 5f, 0f), Vector3.right);

        Assert.IsFalse(BuildingSnapper.TrySnapFoundation(ray, 100f, plane, 0.2f, out _));
    }

    [Test]
    public void TrySnapFoundation_RayPointingAwayFromPlane_ReturnsFalse()
    {
        Transform plane = Make("Plane").transform;
        Ray ray = new Ray(new Vector3(0f, 5f, 0f), Vector3.up);

        Assert.IsFalse(BuildingSnapper.TrySnapFoundation(ray, 100f, plane, 0.2f, out _));
    }

    [Test]
    public void TrySnapFoundation_PlaneFartherThanMaxDistance_ReturnsFalse()
    {
        Transform plane = Make("Plane").transform;
        Ray ray = new Ray(new Vector3(0f, 5f, 0f), Vector3.down);

        Assert.IsFalse(BuildingSnapper.TrySnapFoundation(ray, 3f, plane, 0.2f, out _));
    }

    [Test]
    public void TrySnapFoundation_NullPlane_ReturnsFalseAndZeroPosition()
    {
        Ray ray = new Ray(new Vector3(0f, 5f, 0f), Vector3.down);

        bool result = BuildingSnapper.TrySnapFoundation(ray, 100f, null, 0.2f, out Vector3 snap);

        Assert.IsFalse(result);
        Assert.That(snap, Is.EqualTo(Vector3.zero).Using(_vectorComparer));
    }

    // ------------------------------------------------------------------
    // IsInsideBuildPlane (Plane 10x10, т.е. от -5 до +5)
    // ------------------------------------------------------------------

    [TestCase(0f, 0f, true)]
    [TestCase(4.4f, 0f, true)]
    [TestCase(4.5f, 0f, true)]     // ровно на границе (5 - 0.5)
    [TestCase(4.6f, 0f, false)]
    [TestCase(-4.6f, 0f, false)]
    [TestCase(0f, 4.6f, false)]
    [TestCase(0f, -4.6f, false)]
    public void IsInsideBuildPlane_UnitGhost(float x, float z, bool expected)
    {
        Transform plane = Make("Plane").transform;

        bool result = BuildingSnapper.IsInsideBuildPlane(new Vector3(x, 0f, z), Vector3.one, plane);

        Assert.AreEqual(expected, result);
    }

    [Test]
    public void IsInsideBuildPlane_GhostBiggerThanPlane_IsNeverInside()
    {
        Transform plane = Make("Plane").transform;

        Assert.IsFalse(BuildingSnapper.IsInsideBuildPlane(Vector3.zero, new Vector3(11f, 1f, 11f), plane));
    }

    [Test]
    public void IsInsideBuildPlane_FollowsPlanePosition()
    {
        Transform plane = Make("Plane").transform;
        plane.position = new Vector3(10f, 0f, 0f);

        Assert.IsTrue(BuildingSnapper.IsInsideBuildPlane(new Vector3(10f, 0f, 0f), Vector3.one, plane));
        Assert.IsFalse(BuildingSnapper.IsInsideBuildPlane(Vector3.zero, Vector3.one, plane));
    }

    [Test]
    public void IsInsideBuildPlane_NullPlane_ReturnsFalse()
    {
        Assert.IsFalse(BuildingSnapper.IsInsideBuildPlane(Vector3.zero, Vector3.one, null));
    }

    // ------------------------------------------------------------------
    // SnapCorniceToOverlapSide
    // Перекрытие: BoxCollider 4 x 0.2 x 2 в начале координат -> bounds.max.y = 0.1
    // Карниз: extents (0.5, 0.05, 0.1)
    // ------------------------------------------------------------------

    private BoxCollider MakeSlab()
    {
        GameObject slab = Make("Slab");
        slab.transform.localScale = new Vector3(4f, 0.2f, 2f);
        BoxCollider collider = slab.AddComponent<BoxCollider>();
        Physics.SyncTransforms();
        return collider;
    }

    private static readonly Vector3 CorniceExtents = new Vector3(0.5f, 0.05f, 0.1f);

    [Test]
    public void SnapCornice_AlignsTopOfCorniceWithTopOfSlab()
    {
        BoxCollider slab = MakeSlab();
        Vector3 center = new Vector3(0f, 5f, 0f);

        BuildingSnapper.SnapCorniceToOverlapSide(Vector3.forward, slab, CorniceExtents, ref center);

        Assert.AreEqual(0.05f, center.y, 1e-4f);   // 0.1 - 0.05
    }

    [Test]
    public void SnapCornice_InsideSlab_KeepsPositionAlongSide()
    {
        BoxCollider slab = MakeSlab();
        Vector3 center = new Vector3(0.7f, 0f, 0f);

        BuildingSnapper.SnapCorniceToOverlapSide(Vector3.forward, slab, CorniceExtents, ref center);

        Assert.AreEqual(0.7f, center.x, 1e-4f);
    }

    [TestCase(3f, 1.5f)]     // вылезает вправо -> прижимается к краю (2 - 0.5)
    [TestCase(-3f, -1.5f)]   // вылезает влево
    public void SnapCornice_FrontFace_ClampsToSlabEdges(float startX, float expectedX)
    {
        BoxCollider slab = MakeSlab();
        Vector3 center = new Vector3(startX, 0f, 0f);

        BuildingSnapper.SnapCorniceToOverlapSide(Vector3.forward, slab, CorniceExtents, ref center);

        Assert.AreEqual(expectedX, center.x, 1e-4f);
    }

    [Test]
    public void SnapCornice_DoesNotMoveAcrossTheNormal()
    {
        BoxCollider slab = MakeSlab();
        Vector3 center = new Vector3(3f, 0f, 0.8f);

        BuildingSnapper.SnapCorniceToOverlapSide(Vector3.forward, slab, CorniceExtents, ref center);

        Assert.AreEqual(0.8f, center.z, 1e-4f);
    }

    [Test]
    public void SnapCornice_NullCollider_LeavesCenterUntouched()
    {
        Vector3 center = new Vector3(3f, 5f, 1f);

        BuildingSnapper.SnapCorniceToOverlapSide(Vector3.forward, null, CorniceExtents, ref center);

        Assert.That(center, Is.EqualTo(new Vector3(3f, 5f, 1f)).Using(_vectorComparer));
    }

    /// <summary>
    /// ВНИМАНИЕ: этот тест, скорее всего, ПАДАЕТ и показывает баг в коде.
    /// Для задней грани (normal = back) направление sideDirection = (-1,0,0),
    /// и Vector3.Dot(overlapBounds.size, sideDirection) даёт отрицательную
    /// "половину длины" -> Clamp получает min > max, карниз вылетает за плиту.
    /// Исправление в BuildingSnapper: брать extents по модулю компонент направления.
    /// </summary>
    [Test]
    public void SnapCornice_BackFace_StaysInsideSlab()
    {
        BoxCollider slab = MakeSlab();
        Vector3 center = new Vector3(3f, 0f, 0f);

        BuildingSnapper.SnapCorniceToOverlapSide(Vector3.back, slab, CorniceExtents, ref center);

        Assert.That(center.x, Is.InRange(-1.5f, 1.5f));
    }
}
