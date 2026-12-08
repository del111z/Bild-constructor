using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Edit Mode: лимиты размера, якоря, отражение и оси PlacedBlock без полного Init.
/// </summary>
public class PlacedBlockEditModeTests
{
    private GameObject _container;
    private PlacedBlock _block;

    [SetUp]
    public void SetUp()
    {
        _container = new GameObject("PlacedBlock_EditMode");
        _block = _container.AddComponent<PlacedBlock>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_container);
    }

    [Test]
    public void MaxSize_IsTenMeters()
    {
        Assert.AreEqual(10f, PlacedBlock.MaxSize);
    }

    [Test]
    public void GetSize_BeforeInit_IsZero()
    {
        Assert.AreEqual(Vector3.zero, _block.GetSize());
    }

    [TestCase(11f)]
    [TestCase(50f)]
    [TestCase(100f)]
    public void SetSize_ExceedsMax_ReturnsTooBig(float oversize)
    {
        ResizeResult result = _block.SetSize(new Vector3(oversize, oversize, oversize));
        Assert.AreEqual(ResizeResult.TooBig, result);
        Assert.AreEqual(Vector3.zero, _block.GetSize());
    }

    [Test]
    public void GetTile_ReflectsAxisFlags()
    {
        _block.tileX = true;
        _block.tileY = false;
        _block.tileZ = true;

        Assert.IsTrue(_block.GetTile(0));
        Assert.IsFalse(_block.GetTile(1));
        Assert.IsTrue(_block.GetTile(2));
    }

    [Test]
    public void SetMirrored_FlipsLocalScaleX_AndKeepsFlag()
    {
        _block.SetMirrored(true);

        Assert.IsTrue(_block.mirrored);
        Assert.AreEqual(-1f, _block.transform.localScale.x, 1e-4f);

        _block.SetMirrored(false);

        Assert.IsFalse(_block.mirrored);
        Assert.AreEqual(1f, _block.transform.localScale.x, 1e-4f);
    }

    [Test]
    public void ToggleMirrored_InvertsCurrentState()
    {
        Assert.IsFalse(_block.mirrored);
        _block.ToggleMirrored();
        Assert.IsTrue(_block.mirrored);
        _block.ToggleMirrored();
        Assert.IsFalse(_block.mirrored);
    }

    [Test]
    public void AxisFromWorldNormal_PicksDominantLocalAxis()
    {
        Assert.AreEqual(0, _block.AxisFromWorldNormal(Vector3.right));
        Assert.AreEqual(1, _block.AxisFromWorldNormal(Vector3.up));
        Assert.AreEqual(2, _block.AxisFromWorldNormal(Vector3.forward));
    }

    [Test]
    public void SetMaterial_AndClearColor_UpdateIndices()
    {
        Material material = new Material(Shader.Find("Sprites/Default"));
        _block.SetMaterial(material, 2);
        Assert.AreEqual(2, _block.materialIndex);
        Assert.AreSame(material, _block.customMaterial);

        _block.SetColor(Color.red, 3);
        Assert.AreEqual(3, _block.colorIndex);
        Assert.AreEqual(Color.red, _block.customColor);

        _block.ClearColor();
        Assert.AreEqual(-1, _block.colorIndex);

        _block.SetMaterial(null, -1);
        Assert.AreEqual(-1, _block.materialIndex);
        Assert.IsNull(_block.customMaterial);

        Object.DestroyImmediate(material);
    }

    [Test]
    public void DetachFromWall_ClearsHostReference()
    {
        GameObject wallObject = new GameObject("Wall");
        PlacedBlock wall = wallObject.AddComponent<PlacedBlock>();
        _block.hostWall = wall;

        _block.DetachFromWall();

        Assert.IsNull(_block.hostWall);
        Object.DestroyImmediate(wallObject);
    }
}
