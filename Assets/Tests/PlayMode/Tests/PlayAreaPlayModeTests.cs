using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Play Mode: поиск пола и проверка «ниже пола» после старта сцены.
/// </summary>
public class PlayAreaPlayModeTests
{
    private GameObject _floor;
    private GameObject _playAreaObject;
    private PlayArea _playArea;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        _floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        _floor.name = "Plane";
        _floor.transform.position = new Vector3(0f, 0.25f, 0f);

        _playAreaObject = new GameObject("PlayArea_PlayMode");
        _playArea = _playAreaObject.AddComponent<PlayArea>();
        _playArea.floor = _floor.transform;

        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_playAreaObject != null)
        {
            Object.DestroyImmediate(_playAreaObject);
        }

        if (_floor != null)
        {
            Object.DestroyImmediate(_floor);
        }

        yield return null;
    }

    [UnityTest]
    public IEnumerator Start_FindsAssignedFloor_AndExposesTopY()
    {
        // Start() вызывает FindFloor; даём кадр на Awake/Start
        yield return null;

        Assert.IsTrue(_playArea.HasFloor);
        Assert.AreEqual(
            _floor.GetComponent<Collider>().bounds.max.y,
            _playArea.FloorTopY,
            1e-3f);
    }

    [UnityTest]
    public IEnumerator IsBelowFloor_BlocksPlacementUnderSurface()
    {
        yield return null;

        float under = _playArea.FloorTopY - 0.2f;
        float above = _playArea.FloorTopY + 0.2f;

        Assert.IsTrue(_playArea.IsBelowFloor(under));
        Assert.IsFalse(_playArea.IsBelowFloor(above));
    }

    [UnityTest]
    public IEnumerator FindFloor_ByName_WhenFieldEmpty()
    {
        _playArea.floor = null;
        _playArea.FindFloor();
        yield return null;

        Assert.IsTrue(_playArea.HasFloor);
        Assert.AreSame(_floor.transform, _playArea.floor);
    }
}
