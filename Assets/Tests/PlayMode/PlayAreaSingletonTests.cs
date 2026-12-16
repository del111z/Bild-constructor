using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode-тесты синглтона PlayArea (Awake / OnDestroy работают только в Play Mode).
/// </summary>
public class PlayAreaSingletonTests
{
    [SetUp]
    public void SetUp()
    {
        // На случай, если AutoCreate или другой тест оставил экземпляр.
        foreach (PlayArea existing in Object.FindObjectsByType<PlayArea>(FindObjectsSortMode.None))
        {
            Object.DestroyImmediate(existing.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator Awake_FirstInstanceBecomesSingleton()
    {
        GameObject firstObject = new GameObject("PlayArea1");
        PlayArea first = firstObject.AddComponent<PlayArea>();

        yield return null;

        Assert.AreSame(first, PlayArea.Instance);

        Object.Destroy(firstObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Awake_SecondInstance_IsDestroyed_FirstStaysInstance()
    {
        GameObject firstObject = new GameObject("PlayArea1");
        PlayArea first = firstObject.AddComponent<PlayArea>();

        GameObject secondObject = new GameObject("PlayArea2");
        PlayArea second = secondObject.AddComponent<PlayArea>();

        yield return null;   // Destroy(this) срабатывает в конце кадра

        Assert.AreSame(first, PlayArea.Instance);
        Assert.IsTrue(second == null, "Второй компонент PlayArea должен быть уничтожен");
        Assert.IsTrue(first != null);

        Object.Destroy(firstObject);
        Object.Destroy(secondObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator OnDestroy_ClearsInstance()
    {
        GameObject areaObject = new GameObject("PlayArea1");
        areaObject.AddComponent<PlayArea>();
        yield return null;

        Object.Destroy(areaObject);
        yield return null;

        Assert.IsNull(PlayArea.Instance);
    }

    [UnityTest]
    public IEnumerator Start_FindsFloorByName()
    {
        GameObject floorObject = new GameObject("Floor");
        floorObject.transform.localScale = new Vector3(10f, 0.2f, 10f);
        floorObject.AddComponent<BoxCollider>();

        GameObject areaObject = new GameObject("PlayArea1");
        PlayArea area = areaObject.AddComponent<PlayArea>();

        yield return null;   // Start -> FindFloor

        Assert.IsTrue(area.HasFloor);
        Assert.AreSame(floorObject.transform, area.floor);
        Assert.AreEqual(0.1f, area.FloorTopY, 1e-3f);

        Object.Destroy(areaObject);
        Object.Destroy(floorObject);
        yield return null;
    }
}
