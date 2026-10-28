using System.Collections.Generic;
using TMPro;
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

    [Header("Цвета текста для клавиатуры")]
    [SerializeField] private Color normalTextColor = Color.white;
    [SerializeField] private Color selectedTextColor = new Color(0.5f, 1f, 0.5f, 1f);

    private int categoryIndex = 0;
    private int modelIndex = 0;
    private bool isNavigatingModels = false;
    private List<Button> activePanelButtons = new List<Button>();
    private bool wasLeftMenuButtonPressed;

    public static UI Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
        if (mainPanelObject != null) mainPanelObject.SetActive(false);
        InitMenuButtonsLogic();
    }

    private void Update()
    {
        // X на левом XR-контроллере. Не полагаемся на имя устройства в Input System:
        // оно отличается между OpenXR/runtime/моделями контроллеров.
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

        // Стрелки/Enter остаются резервным управлением на ПК.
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

        // Enter/Space теперь нажимает кнопку, если мы выбрали её клавиатурой
        if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            ClickCurrentSelection();
        }
    }

    private void MoveVertical(int direction)
    {
        if (!isNavigatingModels)
        {
            categoryIndex = (categoryIndex + direction + menuTabs.Count) % menuTabs.Count;
            HighlightCurrentCategory();

            if (menuTabs[categoryIndex].button != null)
                menuTabs[categoryIndex].button.onClick.Invoke();
        }
        else
        {
            if (activePanelButtons.Count > 0)
            {
                modelIndex = (modelIndex + direction + activePanelButtons.Count) % activePanelButtons.Count;
                HighlightCurrentModel();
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
                    HighlightCurrentModel();
                }
            }
        }
        else
        {
            if (direction > 0)
            {
                isNavigatingModels = false;
                ResetModelsColor();
                HighlightCurrentCategory();
            }
        }
    }

    private void ClickCurrentSelection()
    {
        if (!isNavigatingModels)
        {
            if (menuTabs[categoryIndex].button != null)
                menuTabs[categoryIndex].button.onClick.Invoke();
        }
        else
        {
            if (activePanelButtons.Count > 0 && activePanelButtons[modelIndex] != null)
                activePanelButtons[modelIndex].onClick.Invoke();
        }
    }

    private void HighlightCurrentCategory()
    {
        for (int i = 0; i < menuTabs.Count; i++)
        {
            if (menuTabs[i].button == null) continue;
            TMP_Text text = menuTabs[i].button.GetComponentInChildren<TMP_Text>();
            if (text != null)
                text.color = (i == categoryIndex && !isNavigatingModels) ? selectedTextColor : normalTextColor;
        }
    }

    private void HighlightCurrentModel()
    {
        ResetModelsColor();
        if (activePanelButtons.Count > 0 && modelIndex >= 0 && modelIndex < activePanelButtons.Count)
        {
            var btn = activePanelButtons[modelIndex];
            if (btn != null)
            {
                TMP_Text text = btn.GetComponentInChildren<TMP_Text>();
                if (text != null) text.color = selectedTextColor;
            }
        }
    }

    private void ResetModelsColor()
    {
        foreach (var btn in activePanelButtons)
        {
            if (btn == null) continue;
            TMP_Text text = btn.GetComponentInChildren<TMP_Text>();
            if (text != null) text.color = normalTextColor;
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

        // Если мы ОТКРЫВАЕМ меню — перемещаем его перед игроком
        if (!isCurrentlyActive)
        {
            MoveMenuToPlayer();
        }
        else
        {
            // Если закрываем — сбрасываем фокус
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }

    private void MoveMenuToPlayer()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null) return;

        // Находим корневой объект Canvas (родитель панели)
        Transform canvasTransform = mainPanelObject.transform.parent;
        if (canvasTransform == null) return;

        // Берем направление взгляда без наклона
        Vector3 forwardFlat = mainCam.transform.forward;
        forwardFlat.y = 0f;
        if (forwardFlat.sqrMagnitude < 0.0001f) forwardFlat = mainCam.transform.up;
        forwardFlat.Normalize();

        // Расстояние и высота (можно вынести в переменные, если нужно)
        float distance = 2.0f;
        float height = 1.5f;

        Vector3 spawnPos = mainCam.transform.position + forwardFlat * distance;
        spawnPos.y = height;

        // Поворачиваем лицом к игроку
        Vector3 lookDir = mainCam.transform.position - spawnPos;
        lookDir.y = 0f;
        Quaternion spawnRot = Quaternion.identity;
        if (lookDir.sqrMagnitude > 0.0001f)
            spawnRot = Quaternion.LookRotation(lookDir.normalized);

        // Применяем позицию и поворот
        canvasTransform.position = spawnPos;
        canvasTransform.rotation = spawnRot;

        // Учитываем наш разворот на 180 градусов, который мы делали в MenuLauncher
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
                    HighlightCurrentCategory();
                }
            }
        }
    }
}