using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Play Mode: Init блока, модульный размер, VerticalGrid и проёмы в рантайме.
/// </summary>
public class PlacedBlockPlayModeTests
{
    private GameObject _prefab;
    private GameObject _blockObject;
    private PlacedBlock _block;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        _prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _prefab.name = "UnitPrefab";
        _prefab.SetActive(false);

        _blockObject = new GameObject("PlacedBlock_PlayMode");
        _block = _blockObject.AddComponent<PlacedBlock>();
        _block.Init(_prefab, true, false, true, 0.5f, null, null);

        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_blockObject != null)
        {
            Object.Destroy(_blockObject);
        }

        if (_prefab != null)
        {
            Object.Destroy(_prefab);
        }

        yield return null;
    }

    [UnityTest]
    public IEnumerator Init_AddsVerticalGridAutomatically()
    {
        VerticalGrid grid = _blockObject.GetComponent<VerticalGrid>();
        Assert.IsNotNull(grid);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Init_SetsInitialSizeFromUnitPrefab()
    {
        Vector3 size = _block.GetSize();
        Assert.Greater(size.x, 0.5f);
        Assert.Greater(size.y, 0.5f);
        Assert.Greater(size.z, 0.5f);
        Assert.AreEqual(Vector3Int.one, _block.GetCounts());
        yield return null;
    }

    [UnityTest]
    public IEnumerator SetSize_ValidGrowAlongX_ReturnsOkAndIncreasesWidth()
    {
        Vector3 before = _block.GetSize();
        ResizeResult result = _block.SetSize(new Vector3(before.x * 2f, before.y, before.z));

        Assert.AreEqual(ResizeResult.Ok, result);
        Assert.Greater(_block.GetSize().x, before.x);
        yield return null;
    }

    [UnityTest]
    public IEnumerator SetSize_OverMax_ReturnsTooBig_AndKeepsPreviousSize()
    {
        Vector3 before = _block.GetSize();
        ResizeResult result = _block.SetSize(new Vector3(50f, 50f, 50f));

        Assert.AreEqual(ResizeResult.TooBig, result);
        Assert.AreEqual(before.x, _block.GetSize().x, 1e-3f);
        Assert.AreEqual(before.y, _block.GetSize().y, 1e-3f);
        Assert.AreEqual(before.z, _block.GetSize().z, 1e-3f);
        yield return null;
    }

    [UnityTest]
    public IEnumerator SetMirrored_KeepsWorldCenterStable()
    {
        Vector3 centerBefore = _block.WorldCenter;
        _block.SetMirrored(true);
        Vector3 centerAfter = _block.WorldCenter;

        Assert.AreEqual(centerBefore.x, centerAfter.x, 1e-3f);
        Assert.AreEqual(centerBefore.y, centerAfter.y, 1e-3f);
        Assert.AreEqual(centerBefore.z, centerAfter.z, 1e-3f);
        yield return null;
    }

    [UnityTest]
    public IEnumerator AttachToWall_ThenDetach_ClearsHostWithoutErrors()
    {
        GameObject wallObject = new GameObject("HostWall");
        PlacedBlock wall = wallObject.AddComponent<PlacedBlock>();
        wall.Init(_prefab, true, false, true, 0.5f, null, null);
        yield return null;

        _block.AttachToWall(wall, 0.01f, Vector3.forward);
        Assert.AreSame(wall, _block.hostWall);

        _block.DetachFromWall();
        Assert.IsNull(_block.hostWall);

        Object.Destroy(wallObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator CopyEditFrom_CopiesMirrorAndSizeFlags()
    {
        GameObject sourceObject = new GameObject("SourceBlock");
        PlacedBlock source = sourceObject.AddComponent<PlacedBlock>();
        source.Init(_prefab, true, true, true, 0.5f, null, null);
        source.SetMirrored(true);
        source.SetSize(new Vector3(1.5f, 1.2f, 1.5f));
        yield return null;

        _block.CopyEditFrom(source);

        Assert.IsTrue(_block.mirrored);
        Assert.IsTrue(_block.tileY);
        Assert.AreEqual(source.GetSize().x, _block.GetSize().x, 0.05f);

        Object.Destroy(sourceObject);
        yield return null;
    }
}
