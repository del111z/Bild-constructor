using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Edit Mode: PlayArea (пол / «ниже пола»), BuildGrid и VerticalGrid — публичное состояние.
/// </summary>
public class PlayAreaAndGridEditModeTests
{
    [Test]
    public void PlayArea_FindFloor_FromNamedPlane_SetsHasFloorAndTopY()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Plane";
        floor.transform.position = new Vector3(0f, 1.5f, 0f);

        GameObject playAreaObject = new GameObject("PlayArea");
        PlayArea playArea = playAreaObject.AddComponent<PlayArea>();
        playArea.floor = floor.transform;

        playArea.FindFloor();

        Assert.IsTrue(playArea.HasFloor);
        Assert.AreEqual(floor.GetComponent<Collider>().bounds.max.y, playArea.FloorTopY, 1e-3f);

        Object.DestroyImmediate(playAreaObject);
        Object.DestroyImmediate(floor);
    }

    [Test]
    public void PlayArea_IsBelowFloor_TrueWhenMinYUnderFloorTop()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";

        GameObject playAreaObject = new GameObject("PlayArea");
        PlayArea playArea = playAreaObject.AddComponent<PlayArea>();
        playArea.floor = floor.transform;
        playArea.FindFloor();

        Assert.IsTrue(playArea.IsBelowFloor(playArea.FloorTopY - 0.05f));
        Assert.IsFalse(playArea.IsBelowFloor(playArea.FloorTopY + 0.05f));

        Object.DestroyImmediate(playAreaObject);
        Object.DestroyImmediate(floor);
    }

    [Test]
    public void PlayArea_IsBelowFloor_WithoutFloor_AlwaysFalse()
    {
        GameObject playAreaObject = new GameObject("PlayArea");
        PlayArea playArea = playAreaObject.AddComponent<PlayArea>();
        playArea.FindFloor();

        Assert.IsFalse(playArea.HasFloor);
        Assert.IsFalse(playArea.IsBelowFloor(-100f));

        Object.DestroyImmediate(playAreaObject);
    }

    [Test]
    public void BuildGrid_SetGridActive_UpdatesVisibilityFlag()
    {
        GameObject gridObject = new GameObject("BuildGrid");
        BuildGrid grid = gridObject.AddComponent<BuildGrid>();

        grid.SetGridActive(false);
        Assert.IsFalse(grid.isGridVisible);

        grid.SetGridActive(true);
        Assert.IsTrue(grid.isGridVisible);

        Object.DestroyImmediate(gridObject);
    }

    [Test]
    public void VerticalGrid_SetGridActive_TogglesIsGridVisible()
    {
        GameObject gridObject = new GameObject("VerticalGrid");
        VerticalGrid grid = gridObject.AddComponent<VerticalGrid>();

        grid.SetGridActive(true);
        Assert.IsTrue(grid.IsGridVisible);

        grid.SetGridActive(false);
        Assert.IsFalse(grid.IsGridVisible);

        Object.DestroyImmediate(gridObject);
    }

    [Test]
    public void VerticalGrid_CopySettingsFrom_CopiesStepAndColor()
    {
        GameObject sourceObject = new GameObject("SourceGrid");
        VerticalGrid source = sourceObject.AddComponent<VerticalGrid>();
        source.gridStep = 0.35f;
        source.gridColor = Color.cyan;
        source.offsetZ = 0.02f;

        GameObject targetObject = new GameObject("TargetGrid");
        VerticalGrid target = targetObject.AddComponent<VerticalGrid>();
        target.CopySettingsFrom(source);

        Assert.AreEqual(0.35f, target.gridStep);
        Assert.AreEqual(Color.cyan, target.gridColor);
        Assert.AreEqual(0.02f, target.offsetZ);

        Object.DestroyImmediate(sourceObject);
        Object.DestroyImmediate(targetObject);
    }

    [Test]
    public void BuildElement_DefaultType_IsFoundation()
    {
        GameObject elementObject = new GameObject("BuildElement");
        BuildElement element = elementObject.AddComponent<BuildElement>();

        Assert.AreEqual(BuildElementType.Foundation, element.type);

        Object.DestroyImmediate(elementObject);
    }

    [Test]
    public void Blockselector_SelectNull_DoesNothing()
    {
        GameObject selectorObject = new GameObject("Selector");
        Blockselector selector = selectorObject.AddComponent<Blockselector>();

        selector.Select(null);
        Assert.IsNull(selector.Selected);

        Object.DestroyImmediate(selectorObject);
    }
}
