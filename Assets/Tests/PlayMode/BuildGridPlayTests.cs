using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode-тесты поведения BuildGrid в Update: сетка следит за Camera.main
/// и перестраивается, только когда камера сместилась больше чем на полшага.
/// </summary>
public class BuildGridPlayTests
{
    private GameObject _cameraObject;
    private GameObject _planeObject;
    private GameObject _gridObject;
    private BuildGrid _grid;

    [SetUp]
    public void SetUp()
    {
        _cameraObject = new GameObject("TestCamera");
        _cameraObject.tag = "MainCamera";
        _cameraObject.AddComponent<Camera>();
        _cameraObject.transform.position = Vector3.zero;

        _planeObject = new GameObject("TestPlane");   // без коллайдера -> fallback ±5

        _gridObject = new GameObject("TestGrid");
        _grid = _gridObject.AddComponent<BuildGrid>();
        _grid.buildPlane = _planeObject.transform;
        _grid.gridStep = 1f;
        _grid.viewRadius = 2f;
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(_gridObject);
        Object.Destroy(_planeObject);
        Object.Destroy(_cameraObject);
    }

    private Mesh GetMesh()
    {
        FieldInfo field = typeof(BuildGrid).GetField("_gridMesh", BindingFlags.NonPublic | BindingFlags.Instance);
        return (Mesh)field.GetValue(_grid);
    }

    [UnityTest]
    public IEnumerator Update_FirstFrame_BuildsGridAroundCamera()
    {
        yield return null;

        Mesh mesh = GetMesh();
        Assert.AreEqual(20, mesh.vertexCount);
        Assert.AreEqual(0f, mesh.bounds.center.x, 1e-3f);
        Assert.AreEqual(0f, mesh.bounds.center.z, 1e-3f);
    }

    [UnityTest]
    public IEnumerator Update_CameraMovesMoreThanHalfStep_RebuildsGrid()
    {
        yield return null;

        _cameraObject.transform.position = new Vector3(3f, 0f, 0f);
        yield return null;

        // Центр сетки сместился на x = 3 (диапазон 1..5).
        Assert.AreEqual(3f, GetMesh().bounds.center.x, 1e-3f);
    }

    [UnityTest]
    public IEnumerator Update_CameraMovesLessThanHalfStep_DoesNotRebuild()
    {
        yield return null;

        _cameraObject.transform.position = new Vector3(0.4f, 0f, 0f);   // округляется до 0
        yield return null;

        Assert.AreEqual(0f, GetMesh().bounds.center.x, 1e-3f);
    }

    [UnityTest]
    public IEnumerator Update_WhenHidden_MeshStaysEmpty()
    {
        yield return null;

        _grid.SetGridActive(false);
        _cameraObject.transform.position = new Vector3(3f, 0f, 0f);
        yield return null;

        Assert.AreEqual(0, GetMesh().vertexCount);
    }

    /// <summary>
    /// ВНИМАНИЕ: этот тест, скорее всего, ПАДАЕТ и показывает баг в коде.
    /// SetGridActive(false) очищает меш, а SetGridActive(true) не заставляет его
    /// перестроиться: Update перестраивает сетку только при _isFirstBuild
    /// или сдвиге камеры. Пока камера стоит — сетка не вернётся.
    /// Исправление: в SetGridActive при active == true ставить _isFirstBuild = true.
    /// </summary>
    [UnityTest]
    public IEnumerator SetGridActive_ShowAgain_RebuildsMeshWithoutCameraMove()
    {
        yield return null;
        _grid.SetGridActive(false);
        yield return null;

        _grid.SetGridActive(true);
        yield return null;

        Assert.Greater(GetMesh().vertexCount, 0);
    }
}
