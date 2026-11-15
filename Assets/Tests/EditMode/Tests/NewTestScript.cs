using NUnit.Framework;
using UnityEngine;

public class VRProjectComprehensiveTests
{
    private GameObject container;
    private PlacedBlock placedBlock;
    private Blockselector selector;

    [SetUp]
    public void SetUp()
    {
        container = new GameObject("TestContainer");
        placedBlock = container.AddComponent<PlacedBlock>();
        selector = container.AddComponent<Blockselector>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(container);
    }

    [Test]
    public void PlacedBlock_InitialSize_IsZero()
    {
        Vector3 size = placedBlock.GetSize();
        Assert.AreEqual(Vector3.zero, size);
    }

    [Test]
    public void PlacedBlock_MaxSizeConstant_IsTenMeters()
    {
        Assert.AreEqual(10f, PlacedBlock.MaxSize);
    }

    [TestCase(11f)]
    [TestCase(50f)]
    [TestCase(100f)]
    public void PlacedBlock_WhenSizeExceedsMaximum_ReturnsTooBig(float invalidValue)
    {
        Vector3 oversize = new Vector3(invalidValue, invalidValue, invalidValue);
        ResizeResult result = placedBlock.SetSize(oversize);
        Assert.AreEqual(ResizeResult.TooBig, result);
    }

    [Test]
    public void Blockselector_WhenDeselected_SelectedBecomesNull()
    {
        selector.Deselect();
        Assert.IsNull(selector.Selected);
    }

    [Test]
    public void PlayArea_FloorDefaultState_IsHandled()
    {
        var playAreaObj = new GameObject("PlayAreaTest");
        var playArea = playAreaObj.AddComponent<PlayArea>();
        Assert.IsNotNull(playArea);
        Object.DestroyImmediate(playAreaObj);
    }
}