using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Play Mode: выделение блока (рамка), скрытие VerticalGrid при старте, BuildGrid.
/// </summary>
public class BlockselectorAndGridPlayModeTests
{
    [UnityTest]
    public IEnumerator Blockselector_Select_CreatesOutlineChild()
    {
        GameObject prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        prefab.SetActive(false);

        GameObject blockObject = new GameObject("SelectableBlock");
        PlacedBlock block = blockObject.AddComponent<PlacedBlock>();
        block.Init(prefab, true, false, true, 0.5f, null, null);

        GameObject selectorObject = new GameObject("Selector");
        Blockselector selector = selectorObject.AddComponent<Blockselector>();

        yield return null;

        selector.Select(block);
        yield return null;

        Assert.AreSame(block, selector.Selected);
        Transform outline = blockObject.transform.Find("SelectionOutline");
        Assert.IsNotNull(outline, "После Select должна появиться рамка SelectionOutline");
        Assert.IsNotNull(outline.GetComponent<LineRenderer>());

        selector.Deselect();
        yield return null;

        Assert.IsNull(selector.Selected);
        Assert.IsNull(blockObject.transform.Find("SelectionOutline"));

        Object.Destroy(selectorObject);
        Object.Destroy(blockObject);
        Object.Destroy(prefab);
        yield return null;
    }

    [UnityTest]
    public IEnumerator VerticalGrid_StartsHiddenInPlayMode()
    {
        GameObject gridObject = new GameObject("VerticalGrid_Play");
        VerticalGrid grid = gridObject.AddComponent<VerticalGrid>();

        // Awake в Play Mode принудительно гасит сетку сразу при AddComponent
        Assert.IsFalse(grid.IsGridVisible);
        yield return null;
        Assert.IsFalse(grid.IsGridVisible);

        grid.SetGridActive(true);
        Assert.IsTrue(grid.IsGridVisible);

        Object.Destroy(gridObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator BuildGrid_SetGridActive_SurvivesPlayFrames()
    {
        GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.name = "BuildPlane";

        GameObject gridObject = new GameObject("BuildGrid_Play");
        BuildGrid grid = gridObject.AddComponent<BuildGrid>();
        grid.buildPlane = plane.transform;
        grid.gridStep = 0.4f;
        grid.viewRadius = 2f;

        grid.SetGridActive(true);
        yield return null;
        Assert.IsTrue(grid.isGridVisible);

        grid.SetGridActive(false);
        yield return null;
        Assert.IsFalse(grid.isGridVisible);

        Object.Destroy(gridObject);
        Object.Destroy(plane);
        yield return null;
    }

}

