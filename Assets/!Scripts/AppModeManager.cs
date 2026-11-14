using UnityEngine;
using UnityEngine.InputSystem; // Важно для новой системы ввода

// Перечисление режимов приложения
public enum AppMode
{
    Build,   // Режим строительства / редактирования
    Observe  // Режим наблюдателя
}

public class AppModeManager : MonoBehaviour
{
    [Header("Ссылки")]
    [Tooltip("Ссылка на скрипт BuildGrid (перетащить объект Plane)")]
    [SerializeField] private BuildGrid gridSystem;

    [Tooltip("Панель меню, которая должна появляться только в режиме редактора")]
    public GameObject buildMenu; // Сюда перетащить UI launcher

    [Tooltip("Показывать вертикальные сетки на всех блоках в режиме строительства. По канвасу выключено: сетка появляется только у выбранного блока и вокруг призрака.")]
    [SerializeField] private bool showVerticalGridsInBuildMode = false;

    [Header("Текущее состояние")]
    public AppMode currentMode = AppMode.Build;

    private void Start()
    {
        // Устанавливаем начальное состояние при запуске
        SetMode(currentMode);
    }

    private void Update()
    {
        // Проверка Tab через новую Input System
        if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
        {
            ToggleMode();
        }
    }

    // Публичный метод для вызова из VR-кнопки или UI
    public void ToggleMode()
    {
        AppMode nextMode = (currentMode == AppMode.Build) ? AppMode.Observe : AppMode.Build;
        SetMode(nextMode);
    }

    // Установить режим, применить его к сетке и меню
    public void SetMode(AppMode newMode)
    {
        currentMode = newMode;

        // 1. Включаем/выключаем сетку
        if (gridSystem != null)
        {
            gridSystem.SetGridActive(currentMode == AppMode.Build);
        }
        // 1.1. Включаем/выключаем вертикальные сетки на всех стенах на сцене
        VerticalGrid[] verticalGrids = FindObjectsByType<VerticalGrid>(FindObjectsSortMode.None);
        foreach (VerticalGrid vGrid in verticalGrids)
        {
            if (vGrid != null)
            {
                vGrid.SetGridActive(showVerticalGridsInBuildMode && currentMode == AppMode.Build);
            }
        }

        // 2. Включаем/выключаем меню (появляется только в режиме редактора)
        if (buildMenu != null)
        {
            buildMenu.SetActive(currentMode == AppMode.Build);
        }

        Debug.Log($"Режим: {currentMode}");
    }
}