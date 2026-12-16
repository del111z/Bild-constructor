using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode-тесты InputManager. Проверки режима делаем СРАЗУ после вызова,
/// до следующего кадра: в Update менеджер сам переключает режим по вводу,
/// и на машине с мышью результат мог бы «прыгнуть».
/// </summary>
public class InputManagerTests
{
    private GameObject _managerObject;

    [SetUp]
    public void SetUp()
    {
        foreach (InputManager existing in Object.FindObjectsByType<InputManager>(FindObjectsSortMode.None))
        {
            Object.DestroyImmediate(existing.gameObject);
        }

        _managerObject = new GameObject("InputManager");
    }

    [TearDown]
    public void TearDown()
    {
        if (_managerObject != null)
        {
            Object.DestroyImmediate(_managerObject);
        }

        // InputManager блокирует курсор в Desktop-режиме — возвращаем как было.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    [Test]
    public void NewManager_StartsInDesktopMode()
    {
        InputManager manager = _managerObject.AddComponent<InputManager>();

        Assert.IsFalse(manager.IsVRMode());
        Assert.AreSame(manager, InputManager.Instance);
    }

    [Test]
    public void SetVRMode_ThenSetDesktopMode_SwitchesMode()
    {
        InputManager manager = _managerObject.AddComponent<InputManager>();

        manager.SetVRMode();
        Assert.IsTrue(manager.IsVRMode());

        manager.SetDesktopMode();
        Assert.IsFalse(manager.IsVRMode());
    }

    [Test]
    public void SetVRMode_UnlocksAndShowsCursor()
    {
        InputManager manager = _managerObject.AddComponent<InputManager>();

        manager.SetVRMode();

        Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
        Assert.IsTrue(Cursor.visible);
    }

    [Test]
    public void SetVRMode_Twice_StaysInVRMode()
    {
        InputManager manager = _managerObject.AddComponent<InputManager>();

        manager.SetVRMode();
        manager.SetVRMode();

        Assert.IsTrue(manager.IsVRMode());
    }

    [UnityTest]
    public IEnumerator Awake_SecondManager_IsDestroyed()
    {
        InputManager first = _managerObject.AddComponent<InputManager>();
        GameObject secondObject = new GameObject("InputManager2");
        secondObject.AddComponent<InputManager>();

        yield return null;   // Destroy(gameObject) срабатывает в конце кадра

        Assert.IsTrue(secondObject == null, "Объект второго менеджера должен быть уничтожен");
        Assert.AreSame(first, InputManager.Instance);
    }
}
