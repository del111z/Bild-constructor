using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode-тесты BuildGrid. Класс помечен [ExecuteAlways], поэтому OnEnable
/// вызывается сразу при AddComponent и создаёт меш.
/// Приватный меш достаём через рефлексию.
/// </summary>
public class BuildGridTests
{
    private GameObject _planeObject;
    private GameObject _gridObject;

    [SetUp]
    public void SetUp()
    {
        // Пустой объект без Collider/Renderer -> BuildGrid использует fallback ±5.
        _planeObject = new GameObject("TestPlane");
        _gridObject = new GameObject("TestGrid");
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_gridObject);
        Object.DestroyImmediate(_planeObject);
    }

    private BuildGrid MakeGrid(float step, float radius, bool withPlane = true)
    {
        BuildGrid grid = _gridObject.AddComponent<BuildGrid>();
        grid.buildPlane = withPlane ? _planeObject.transform : null;
        grid.gridStep = step;
        grid.viewRadius = radius;
        return grid;
    }

    private static Mesh GetMesh(BuildGrid grid)
    {
        FieldInfo field = typeof(BuildGrid).GetField("_gridMesh", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, "Поле _gridMesh не найдено — переименовали?");
        return (Mesh)field.GetValue(grid);
    }

    [Test]
    public void OnEnable_CreatesEmptyMesh()
    {
        BuildGrid grid = MakeGrid(1f, 2f);

        Mesh mesh = GetMesh(grid);

        Assert.IsNotNull(mesh);
        Assert.AreEqual(0, mesh.vertexCount);
    }

    [Test]
    public void Rebuild_CenteredInsidePlane_CreatesExpectedLineCount()
    {
        BuildGrid grid = MakeGrid(1f, 2f);

        grid.RebuildGridAround(Vector2.zero);

        // X: -2..2 -> 5 линий, Z: -2..2 -> 5 линий, по 2 вершины на линию.
        Mesh mesh = GetMesh(grid);
        Assert.AreEqual(20, mesh.vertexCount);
        Assert.AreEqual(MeshTopology.Lines, mesh.GetTopology(0));
    }

    [Test]
    public void Rebuild_NearPlaneEdge_IsClampedToPlane()
    {
        BuildGrid grid = MakeGrid(1f, 2f);

        grid.RebuildGridAround(new Vector2(4f, 0f));

        // X: 2..5 (обрезано плоскостью) -> 4 линии, Z: -2..2 -> 5 линий.
        Assert.AreEqual((4 + 5) * 2, GetMesh(grid).vertexCount);
        Assert.LessOrEqual(GetMesh(grid).bounds.max.x, 5f + 1e-3f);
    }

    [Test]
    public void Rebuild_AllVerticesLieOnPlaneLocalY0()
    {
        BuildGrid grid = MakeGrid(1f, 2f);

        grid.RebuildGridAround(Vector2.zero);

        foreach (Vector3 vertex in GetMesh(grid).vertices)
        {
            Assert.AreEqual(0f, vertex.y, 1e-6f);
        }
    }

    [Test]
    public void Rebuild_CenterFarOutsidePlane_ClearsMesh()
    {
        BuildGrid grid = MakeGrid(1f, 2f);
        grid.RebuildGridAround(Vector2.zero);
        Assert.Greater(GetMesh(grid).vertexCount, 0);

        grid.RebuildGridAround(new Vector2(20f, 0f));

        Assert.AreEqual(0, GetMesh(grid).vertexCount);
    }

    [Test]
    public void Rebuild_WithoutPlane_DoesNothing()
    {
        BuildGrid grid = MakeGrid(1f, 2f, withPlane: false);

        Assert.DoesNotThrow(() => grid.RebuildGridAround(Vector2.zero));
        Assert.AreEqual(0, GetMesh(grid).vertexCount);
    }

    [Test]
    public void SetGridActive_False_HidesAndClearsMesh()
    {
        BuildGrid grid = MakeGrid(1f, 2f);
        grid.RebuildGridAround(Vector2.zero);

        grid.SetGridActive(false);

        Assert.IsFalse(grid.isGridVisible);
        Assert.AreEqual(0, GetMesh(grid).vertexCount);
    }

    [Test]
    public void SetGridActive_True_SetsVisibleFlag()
    {
        BuildGrid grid = MakeGrid(1f, 2f);
        grid.SetGridActive(false);

        grid.SetGridActive(true);

        Assert.IsTrue(grid.isGridVisible);
    }

    [Test]
    public void OnDisable_DestroysMesh()
    {
        BuildGrid grid = MakeGrid(1f, 2f);
        grid.RebuildGridAround(Vector2.zero);

        grid.enabled = false;

        Assert.IsNull(GetMesh(grid));
    }
}
