using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

public class UI : MonoBehaviour
{
    [System.Serializable]
    public struct MenuTab
    {
        public Button button;
        public GameObject panel;
    }

    [Header("Управление главным меню")]
    [SerializeField] private GameObject mainPanelObject;

    [Header("Настройки подпанелей категорий")]
    [SerializeField] private RectTransform subPanelsContainer;
    [SerializeField] private List<MenuTab> menuTabs = new List<MenuTab>();

    [Header("Дополнительное меню модели")]
    [SerializeField] private GameObject modelActionPanel;

    [Header("Тексты для отображения размеров")]
    [SerializeField] private TMPro.TextMeshProUGUI widthText;
    [SerializeField] private TMPro.TextMeshProUGUI heightText;
    [SerializeField] private TMPro.TextMeshProUGUI lengthText;

    [Header("Чекбоксы для умножения")]
    [SerializeField] private UnityEngine.UI.Toggle toggleWidth;
    [SerializeField] private UnityEngine.UI.Toggle toggleHeight;
    [SerializeField] private UnityEngine.UI.Toggle toggleLength;

    private int categoryIndex = 0;
    private int modelIndex = 0;
    private bool isNavigatingModels = false;
    private List<Button> activePanelButtons = new List<Button>();
    private bool wasLeftMenuButtonPressed;
    private GameObject currentlySelectedModel;

    public static UI Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
        if (mainPanelObject != null) mainPanelObject.SetActive(false);
        InitMenuButtonsLogic();
    }

    private void Update()
    {
        // 1. Открытие/закрытие по X (VR) или M (ПК)
        UnityEngine.XR.InputDevice leftHand = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        bool leftPrimaryPressed = leftHand.isValid &&
                                  leftHand.TryGetFeatureValue(CommonUsages.primaryButton, out bool xPressed) && xPressed;
        bool menuButtonPressed = leftPrimaryPressed && !wasLeftMenuButtonPressed;
        wasLeftMenuButtonPressed = leftPrimaryPressed;

        if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            menuButtonPressed = true;

        if (menuButtonPressed)
        {
            ToggleMainMenu();
            return;
        }

        if (mainPanelObject == null || !mainPanelObject.activeSelf) return;

        // 2. Управление стрелками для ПК (чтобы можно было переключать панели без лучей)
        if (Keyboard.current != null)
            HandleKeyboardNavigation();
    }

    private void HandleKeyboardNavigation()
    {
        if (menuTabs.Count == 0) return;

        if (Keyboard.current.upArrowKey.wasPressedThisFrame) MoveVertical(-1);
        if (Keyboard.current.downArrowKey.wasPressedThisFrame) MoveVertical(1);
        if (Keyboard.current.leftArrowKey.wasPressedThisFrame) MoveHorizontal(-1);
        if (Keyboard.current.rightArrowKey.wasPressedThisFrame) MoveHorizontal(1);
    }

    private void MoveVertical(int direction)
    {
        if (!isNavigatingModels)
        {
            categoryIndex = (categoryIndex + direction + menuTabs.Count) % menuTabs.Count;
            if (menuTabs[categoryIndex].button != null)
                menuTabs[categoryIndex].button.onClick.Invoke();
        }
        else
        {
            if (activePanelButtons.Count > 0)
            {
                modelIndex = (modelIndex + direction + activePanelButtons.Count) % activePanelButtons.Count;
            }
        }
    }

    private void MoveHorizontal(int direction)
    {
        if (!isNavigatingModels)
        {
            if (direction < 0)
            {
                UpdateActivePanelButtons();
                if (activePanelButtons.Count > 0)
                {
                    isNavigatingModels = true;
                    modelIndex = 0;
                }
            }
        }
        else
        {
            if (direction > 0)
            {
                isNavigatingModels = false;
            }
        }
    }

    private void UpdateActivePanelButtons()
    {
        activePanelButtons.Clear();
        if (categoryIndex < 0 || categoryIndex >= menuTabs.Count) return;

        var panel = menuTabs[categoryIndex].panel;
        if (panel != null)
        {
            var buttons = panel.GetComponentsInChildren<Button>(false);
            activePanelButtons.AddRange(buttons);
        }
    }

    private void ToggleMainMenu()
    {
        if (mainPanelObject == null) return;

        bool isCurrentlyActive = mainPanelObject.activeSelf;
        mainPanelObject.SetActive(!isCurrentlyActive);

        if (!isCurrentlyActive)
        {
            MoveMenuToPlayer();
        }
        else
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }

    private void MoveMenuToPlayer()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null) return;
        Transform canvasTransform = mainPanelObject.transform.parent;
        if (canvasTransform == null) return;

        Vector3 forwardFlat = mainCam.transform.forward;
        forwardFlat.y = 0f;
        if (forwardFlat.sqrMagnitude < 0.0001f) forwardFlat = mainCam.transform.up;
        forwardFlat.Normalize();

        float distance = 2.0f;

        Vector3 spawnPos = mainCam.transform.position + forwardFlat * distance;

        // Берем высоту прямо из позиции камеры (уровень глаз игрока)
        spawnPos.y = mainCam.transform.position.y;

        Vector3 lookDir = mainCam.transform.position - spawnPos;
        lookDir.y = 0f;
        Quaternion spawnRot = Quaternion.identity;
        if (lookDir.sqrMagnitude > 0.0001f)
            spawnRot = Quaternion.LookRotation(lookDir.normalized);

        canvasTransform.position = spawnPos;
        canvasTransform.rotation = spawnRot;
        canvasTransform.Rotate(0f, 180f, 0f);
    }

    public void CloseMenuAfterSelection()
    {
        if (mainPanelObject != null) mainPanelObject.SetActive(false);
    }

    private void InitMenuButtonsLogic()
    {
        if (menuTabs == null || menuTabs.Count == 0) return;

        foreach (var tab in menuTabs)
        {
            if (tab.panel != null)
            {
                var panelRect = tab.panel.GetComponent<RectTransform>();
                if (panelRect != null && subPanelsContainer != null)
                {
                    panelRect.SetParent(subPanelsContainer, false);
                    panelRect.anchorMin = Vector2.zero;
                    panelRect.anchorMax = Vector2.one;
                    panelRect.offsetMin = Vector2.zero;
                    panelRect.offsetMax = Vector2.zero;
                }
                tab.panel.SetActive(false);
            }
            if (tab.button != null)
            {
                Button clickedButton = tab.button;
                clickedButton.onClick.AddListener(() => OnTabButtonClicked(clickedButton));
            }
        }
    }

    private void OnTabButtonClicked(Button targetButton)
    {
        for (int i = 0; i < menuTabs.Count; i++)
        {
            if (menuTabs[i].panel != null)
            {
                bool isTarget = (menuTabs[i].button == targetButton);
                menuTabs[i].panel.SetActive(isTarget);

                if (isTarget)
                {
                    categoryIndex = i;
                    isNavigatingModels = false;
                    UpdateActivePanelButtons();
                }
            }
        }
    }

    public void SetSelectedModel(GameObject model)
    {
        currentlySelectedModel = model;

        // Синхронизируем чекбоксы с реальными настройками модели
        PlacedBlock block = GetSelectedBlock();
        if (block != null)
        {
            // SetIsOnWithoutNotify обновляет галочку, но НЕ вызывает событие OnValueChanged
            if (toggleWidth != null) toggleWidth.SetIsOnWithoutNotify(block.GetTile(0));
            if (toggleHeight != null) toggleHeight.SetIsOnWithoutNotify(block.GetTile(1));
            if (toggleLength != null) toggleLength.SetIsOnWithoutNotify(block.GetTile(2));
        }

        UpdateSizeTexts();
    }

    public void OpenModelActionPanel()
    {
        if (modelActionPanel != null)
        {
            modelActionPanel.SetActive(true);
        }
    }

    // --- НОВАЯ ЛОГИКА РАЗМЕРОВ ---

    // Вспомогательный метод для получения компонента PlacedBlock у выбранной модели
    private PlacedBlock GetSelectedBlock()
    {
        if (currentlySelectedModel == null) return null;
        return currentlySelectedModel.GetComponent<PlacedBlock>();
    }

    public void IncreaseWidth() { ChangeSizeByAxis(0, 0.1f); }
    public void DecreaseWidth() { ChangeSizeByAxis(0, -0.1f); }
    public void IncreaseHeight() { ChangeSizeByAxis(1, 0.1f); }
    public void DecreaseHeight() { ChangeSizeByAxis(1, -0.1f); }
    public void IncreaseLength() { ChangeSizeByAxis(2, 0.1f); }
    public void DecreaseLength() { ChangeSizeByAxis(2, -0.1f); }

    private void ChangeSizeByAxis(int axis, float amount)
    {
        PlacedBlock block = GetSelectedBlock();
        if (block == null)
        {
            Debug.LogWarning("На выбранной модели нет компонента PlacedBlock!");
            return;
        }

        Vector3 currentSize = block.GetSize();
        currentSize[axis] += amount;

        // ИСПРАВЛЕНО: ResizeResult вместо ResizableResult
        ResizeResult result = block.SetSize(currentSize);

        if (result == ResizeResult.TooBig)
            Debug.Log("Слишком большой размер!");
        else if (result == ResizeResult.Blocked)
            Debug.Log("Мешают соседние блоки!");

        UpdateSizeTexts();
    }


    public void CloseModelActionPanel()
    {
        if (modelActionPanel != null)
        {
            modelActionPanel.SetActive(false);
        }

        // Выключаем контур у выбранной модели
        if (currentlySelectedModel != null)
        {
            Outline outline = currentlySelectedModel.GetComponent<Outline>();
            if (outline == null)
                outline = currentlySelectedModel.GetComponentInChildren<Outline>();

            if (outline != null)
                outline.enabled = false;
        }
    }

    private void UpdateSizeTexts()
    {
        PlacedBlock block = GetSelectedBlock();
        if (block == null) return;

        Vector3 size = block.GetSize();

        if (widthText != null) widthText.text = size.x.ToString("F2");
        if (heightText != null) heightText.text = size.y.ToString("F2");
        if (lengthText != null) lengthText.text = size.z.ToString("F2");
    }

    // Метод для удаления модели (на будущее, если понадобится)
    // Метод для удаления модели
    public void DeleteSelectedModel()
    {
        if (currentlySelectedModel != null)
        {
            // Если у модели есть скрипт сокомандника, лучше удалять через него (если там есть логика очистки)
            // Но если такого метода нет, просто уничтожаем объект:
            Destroy(currentlySelectedModel);

            currentlySelectedModel = null;

            // Автоматически закрываем меню после удаления
            CloseModelActionPanel();
        }
    }

    // Эти методы вызовутся при нажатии на галочки
    public void OnWidthToggleChanged(bool isOn) { SetTileAxis(0, isOn); }
    public void OnHeightToggleChanged(bool isOn) { SetTileAxis(1, isOn); }
    public void OnLengthToggleChanged(bool isOn) { SetTileAxis(2, isOn); }

    private void SetTileAxis(int axis, bool isOn)
    {
        Debug.Log($"Галочка нажата! Ось: {axis}, Включено: {isOn}"); // <--- Добавь эту строку

        PlacedBlock block = GetSelectedBlock();
        if (block != null)
        {
            block.SetTile(axis, isOn);
            UpdateSizeTexts();
        }
        else
        {
            Debug.LogWarning("Модель не выбрана или у неё нет PlacedBlock!");
        }
    }

    public void MirrorSelectedModel()
    {
        PlacedBlock block = GetSelectedBlock();
        if (block != null)
        {
            block.ToggleMirrored();
        }
    }

    // Вызывается при нажатии на кнопку с текстурой
    public void ApplyMaterialToSelectedModel(Material mat, int index)
    {
        PlacedBlock block = GetSelectedBlock();
        if (block != null)
        {
            // Вызываем метод сокомандника
            block.SetMaterial(mat, index);
        }
        else
        {
            Debug.LogWarning("Модель не выбрана, некуда применять материал!");
        }
    }


}