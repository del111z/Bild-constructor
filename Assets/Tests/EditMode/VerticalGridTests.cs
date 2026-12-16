using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode-тесты публичного API VerticalGrid (состояние и настройки).
/// </summary>
public class VerticalGridTests
{
    private GameObject _gameObject;
    private VerticalGrid _grid;

    [SetUp]
    public void SetUp()
    {
        _gameObject = new GameObject("TestVerticalGrid");
        _grid = _gameObject.AddComponent<VerticalGrid>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_gameObject);
    }

    [Test]
    public void NewGrid_IsHiddenByDefault()
    {
        Assert.IsFalse(_grid.IsGridVisible);
    }

    [Test]
    public void SetGridActive_TogglesVisibility()
    {
        _grid.SetGridActive(true);
        Assert.IsTrue(_grid.IsGridVisible);

        _grid.SetGridActive(false);
        Assert.IsFalse(_grid.IsGridVisible);
    }

    [Test]
    public void CopySettingsFrom_CopiesStepColorAndOffset()
    {
        GameObject otherObject = new GameObject("OtherGrid");
        VerticalGrid other = otherObject.AddComponent<VerticalGrid>();
        other.gridStep = 0.5f;
        other.gridColor = Color.red;
        other.offsetZ = 0.05f;

        _grid.CopySettingsFrom(other);

        Assert.AreEqual(0.5f, _grid.gridStep, 1e-6f);
        Assert.AreEqual(Color.red, _grid.gridColor);
        Assert.AreEqual(0.05f, _grid.offsetZ, 1e-6f);

        Object.DestroyImmediate(otherObject);
    }

    [Test]
    public void CopySettingsFrom_Null_DoesNotChangeOrThrow()
    {
        float stepBefore = _grid.gridStep;

        Assert.DoesNotThrow(() => _grid.CopySettingsFrom(null));
        Assert.AreEqual(stepBefore, _grid.gridStep, 1e-6f);
    }

    [Test]
    public void BoundsAndFocusApi_DoesNotThrow()
    {
        Assert.DoesNotThrow(() => _grid.SetBounds(Vector3.zero, Vector3.one));
        Assert.DoesNotThrow(() => _grid.SetFocusBox(Vector3.zero, Quaternion.identity, Vector3.one, 1f));
        Assert.DoesNotThrow(() => _grid.SetFocusBox(Vector3.zero, default, Vector3.one, 1f)); // нулевой кватернион
        Assert.DoesNotThrow(() => _grid.ClearFocus());
        Assert.DoesNotThrow(() => _grid.ClearBounds());
        Assert.DoesNotThrow(() => _grid.RebuildGrid());
    }
}
