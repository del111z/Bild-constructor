using UnityEngine;
using UnityEngine.InputSystem;

// Перечисление режимов приложения
public enum AppMode
{
    Build,   // Режим строительства / редактирования
    Observe  // Режим наблюдателя
}

public class AppModeManager : MonoBehaviour
{
    [Header("Ссылки")]
    [Tooltip("Ссылка на скрипт Grid.cs (перетащить объект с сеткой)")]
    [SerializeField] private BuildGrid gridSystem;

    [Header("Текущее состояние")]
    public AppMode currentMode = AppMode.Build;

    private void Start()
    {
        // Устанавливаем начальное состояние при запуске
        SetMode(currentMode);
    }

    private void Update()
    {
        // Новая Input System: проверяем Tab через Keyboard.current
        if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
        {
            AppMode nextMode = (currentMode == AppMode.Build) ? AppMode.Observe : AppMode.Build;
            SetMode(nextMode);
        }
    }

    // Установить режим и применить его к сетке
    public void SetMode(AppMode newMode)
    {
        currentMode = newMode;

        // Одна строка вместо switch (рекомендация тимлида)
        if (gridSystem != null)
        {
            gridSystem.SetGridActive(currentMode == AppMode.Build);
        }

        Debug.Log($"Режим: {currentMode}");
    }
}