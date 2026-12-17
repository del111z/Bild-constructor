using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// EditMode-тесты логики пола в PlayArea (FindFloor / IsBelowFloor).
/// Пол всегда назначаем явно, чтобы GameObject.Find("Plane") не подхватил
/// случайный объект из открытой сцены.
/// </summary>
public class PlayAreaFloorTests
{
    private GameObject _floorObject;
    private GameObject _areaObject;

    [TearDown]
    public void TearDown()
    {
        if (_floorObject != null)
        {
            Object.DestroyImmediate(_floorObject);
        }

        if (_areaObject != null)
        {
            Object.DestroyImmediate(_areaObject);
        }
    }

    private PlayArea MakeAreaWithBoxFloor()
    {
        // Пол: бокс 10 x 0.2 x 10 в нуле -> верхняя точка y = 0.1.
        _floorObject = new GameObject("TestFloor");
        _floorObject.transform.localScale = new Vector3(10f, 0.2f, 10f);
        _floorObject.AddComponent<BoxCollider>();
        Physics.SyncTransforms();

        _areaObject = new GameObject("TestPlayArea");
        PlayArea area = _areaObject.AddComponent<PlayArea>();
        area.floor = _floorObject.transform;
        area.FindFloor();
        return area;
    }

    [Test]
    public void FindFloor_WithCollider_SetsFloorTopY()
    {
        PlayArea area = MakeAreaWithBoxFloor();

        Assert.IsTrue(area.HasFloor);
        Assert.AreEqual(0.1f, area.FloorTopY, 1e-4f);
    }

    [TestCase(-0.5f, true)]
    [TestCase(0.0f, true)]
    [TestCase(0.095f, false)]   // допуск 0.01 под верхней гранью
    [TestCase(0.1f, false)]
    [TestCase(2f, false)]
    public void IsBelowFloor_ReturnsExpected(float minY, bool expected)
    {
        PlayArea area = MakeAreaWithBoxFloor();

        Assert.AreEqual(expected, area.IsBelowFloor(minY));
    }

    [Test]
    public void IsBelowFloor_WithoutFloor_IsAlwaysFalse()
    {
        _areaObject = new GameObject("TestPlayArea");
        PlayArea area = _areaObject.AddComponent<PlayArea>();

        Assert.IsFalse(area.HasFloor);
        Assert.IsFalse(area.IsBelowFloor(-100f));
    }

    [Test]
    public void FindFloor_FloorWithoutColliderAndRenderer_HasNoFloorAndWarns()
    {
        _floorObject = new GameObject("EmptyFloor");
        _areaObject = new GameObject("TestPlayArea");
        PlayArea area = _areaObject.AddComponent<PlayArea>();
        area.floor = _floorObject.transform;

        LogAssert.Expect(LogType.Warning, new Regex(@"\[PlayArea\]"));
        area.FindFloor();

        Assert.IsFalse(area.HasFloor);
    }
}
