using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem; // Используем стандартный пакет Unity
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

public class UI : MonoBehaviour
{
    [System.Serializable]
    public struct MenuTab
    {
        public Button button;
        public GameObject panel;
    }

    [Header("Управление главным меню")]
    [SerializeField] private Button menuToggleButton;
    [SerializeField] private GameObject mainPanelObject;

    [Header("Настройки подпанелей категорий")]
    [SerializeField] private RectTransform subPanelsContainer;
    [SerializeField] private List<MenuTab> menuTabs = new List<MenuTab>();

    [Header("Настройка цветов текста для ПК-выбора")]
    [SerializeField] private Color normalTextColor = Color.white;
    [SerializeField] private Color selectedTextColor = new Color(0f, 1f, 0f, 1f);

    private int currentSelectedIndex = 0;
    private enum FocusArea { Categories, Models }
    private FocusArea currentFocus = FocusArea.Categories;
    private int categoryIndex = 0;
    private int modelIndex = 0;
    private List<Button> activePanelButtons = new List<Button>();

    // Переменные для сглаживания ввода со стика в VR
    private bool vrStickMoved = false;
    private const float stickThreshold = 0.5f;

    private void Awake()
    {
        if (mainPanelObject != null)
        {
            mainPanelObject.SetActive(false);
        }
        InitMenuButtonsLogic();
    }

    private void Update()
    {
        bool menuButtonPressed = false;

        // 1. ОПРОС КНОПКИ МЕНЮ (VR и ПК)
        var leftHand = InputSystem.GetDevice<InputDevice>("LeftHandXRController");
        if (leftHand != null)
        {
            var menuButton = leftHand.GetChildControl<ButtonControl>("menu");
            if (menuButton != null && menuButton.wasPressedThisFrame)
            {
                menuButtonPressed = true;
            }
        }

        if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
        {
            menuButtonPressed = true;
        }

        if (menuButtonPressed)
        {
            ToggleMainMenu();
            return;
        }

        // Если меню закрыто — прерываем обработку
        if (mainPanelObject == null || !mainPanelObject.activeSelf)
        {
            return;
        }

        // Переменные для считывания направления движения
        bool moveUp = false;
        bool moveDown = false;
        bool moveLeft = false;
        bool moveRight = false;
        bool submitAction = false;

        // 2. СЧИТЫВАНИЕ С VR-КОНТРОЛЛЕРА (Сглаженный ввод со стика)
        if (leftHand != null)
        {
            var joystick = leftHand.GetChildControl<Vector2Control>("thumbstick");
            if (joystick != null)
            {
                Vector2 stickValue = joystick.ReadValue();

                if (Mathf.Abs(stickValue.y) < 0.2f && Mathf.Abs(stickValue.x) < 0.2f)
                {
                    vrStickMoved = false; // Сброс блокировки в центре
                }
                else if (!vrStickMoved)
                {
                    if (stickValue.y > stickThreshold) { moveUp = true; vrStickMoved = true; }
                    if (stickValue.y < -stickThreshold) { moveDown = true; vrStickMoved = true; }
                    if (stickValue.x < -stickThreshold) { moveLeft = true; vrStickMoved = true; }
                    if (stickValue.x > stickThreshold) { moveRight = true; vrStickMoved = true; }
                }
            }

            var trigger = leftHand.GetChildControl<ButtonControl>("triggerPressed") ?? leftHand.GetChildControl<ButtonControl>("trigger");
            var primaryButton = leftHand.GetChildControl<ButtonControl>("primaryButton");
            if ((trigger != null && trigger.wasPressedThisFrame) || (primaryButton != null && primaryButton.wasPressedThisFrame))
            {
                submitAction = true;
            }
        }

        // СЧИТЫВАНИЕ С КЛАВИАТУРЫ (Для тестов на ПК стрелочками)
        if (Keyboard.current != null)
        {
            if (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.leftBracketKey.wasPressedThisFrame) moveUp = true;
            if (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.rightBracketKey.wasPressedThisFrame) moveDown = true;
            if (Keyboard.current.leftArrowKey.wasPressedThisFrame) moveLeft = true;
            if (Keyboard.current.rightArrowKey.wasPressedThisFrame) moveRight = true;
            if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame) submitAction = true;
        }

        // 3. АВТОМАТИЧЕСКАЯ УМНАЯ ЛОГИКА НАПРАВЛЕНИЙ

        // --- Если мы находимся в меню категорий (справа) ---
        if (currentFocus == FocusArea.Categories)
        {
            if (moveUp)
            {
                categoryIndex = (categoryIndex - 1 + menuTabs.Count) % menuTabs.Count;
                HighlightCurrentCategory();
                if (menuTabs[categoryIndex].button != null) menuTabs[categoryIndex].button.onClick.Invoke();
            }
            if (moveDown)
            {
                categoryIndex = (categoryIndex + 1) % menuTabs.Count;
                HighlightCurrentCategory();
                if (menuTabs[categoryIndex].button != null) menuTabs[categoryIndex].button.onClick.Invoke();
            }
            // Переход НАЛЕВО в панель моделей (встаем на самую правую/ближнюю к категориям модельку)
            if (moveLeft)
            {
                UpdateActivePanelButtons();
                if (activePanelButtons.Count > 0)
                {
                    currentFocus = FocusArea.Models;
                    modelIndex = activePanelButtons.Count - 1; // Конец списка (ближний к категориям)
                    HighlightCurrentModel();
                }
            }
        }
        // --- Если мы перешли в панель моделей (слева, горизонтальный ряд) ---
        else if (currentFocus == FocusArea.Models)
        {
            // Листаем ВЛЕВО по экрану (уменьшаем индекс, идем к круглому окну)
            if (moveLeft)
            {
                if (activePanelButtons.Count > 0)
                {
                    modelIndex = (modelIndex - 1 + activePanelButtons.Count) % activePanelButtons.Count;
                    HighlightCurrentModel();
                }
            }
            // Листаем ВПРАВО по экрану (идем к прямоугольному окну)
            if (moveRight)
            {
                if (activePanelButtons.Count > 0)
                {
                    // Если мы стоим на самой крайней правой модели (конец списка) и жмем ВПРАВО — уходим в категории
                    if (modelIndex == activePanelButtons.Count - 1)
                    {
                        currentFocus = FocusArea.Categories;
                        ResetModelsColor();
                        HighlightCurrentCategory();
                    }
                    else
                    {
                        modelIndex = (modelIndex + 1) % activePanelButtons.Count; // Движение вправо
                        HighlightCurrentModel();
                    }
                }
            }
        }

        // Клик (Подтверждение)
        if (submitAction)
        {
            if (currentFocus == FocusArea.Categories)
            {
                if (menuTabs[categoryIndex].button != null)
                    menuTabs[categoryIndex].button.onClick.Invoke();
            }
            else if (activePanelButtons.Count > 0 && activePanelButtons[modelIndex] != null)
            {
                activePanelButtons[modelIndex].onClick.Invoke();
            }
        }
    }

    private void HighlightCurrentCategory()
    {
        for (int i = 0; i < menuTabs.Count; i++)
        {
            if (menuTabs[i].button == null) continue;
            TMP_Text buttonText = menuTabs[i].button.GetComponentInChildren<TMP_Text>();
            if (i == categoryIndex && currentFocus == FocusArea.Categories)
            {
                menuTabs[i].button.Select();
                if (buttonText != null) buttonText.color = selectedTextColor;
            }
            else
            {
                if (buttonText != null) buttonText.color = normalTextColor;
            }
        }
    }

    private void HighlightCurrentModel()
    {
        ResetModelsColor();
        if (activePanelButtons.Count > 0 && activePanelButtons[modelIndex] != null)
        {
            activePanelButtons[modelIndex].Select();
            TMP_Text txt = activePanelButtons[modelIndex].GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.color = selectedTextColor;
        }
    }

    private void ResetModelsColor()
    {
        foreach (var btn in activePanelButtons)
        {
            if (btn == null) continue;
            TMP_Text txt = btn.GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.color = normalTextColor;
        }
    }

    private void UpdateActivePanelButtons()
    {
        activePanelButtons.Clear();
        if (menuTabs[categoryIndex].panel != null)
        {
            Button[] buttons = menuTabs[categoryIndex].panel.GetComponentsInChildren<Button>(false);
            activePanelButtons.AddRange(buttons);
        }
    }

    private void HighlightCurrentButton()
    {
        for (int i = 0; i < menuTabs.Count; i++)
        {
            if (menuTabs[i].button == null) continue;
            TMP_Text buttonText = menuTabs[i].button.GetComponentInChildren<TMP_Text>();
            if (i == currentSelectedIndex)
            {
                menuTabs[i].button.Select();
                if (buttonText != null) buttonText.color = selectedTextColor;
            }
            else
            {
                if (buttonText != null) buttonText.color = normalTextColor;
            }
        }
    }

    private void ToggleMainMenu()
    {
        if (mainPanelObject == null) return;
        bool isCurrentlyActive = mainPanelObject.activeSelf;
        mainPanelObject.SetActive(!isCurrentlyActive);
        if (!isCurrentlyActive)
        {
            currentSelectedIndex = 0;
            Invoke("HighlightCurrentButton", 0.05f);
        }
    }

    public void CloseMenuAfterSelection()
    {
        if (mainPanelObject != null)
        {
            mainPanelObject.SetActive(false);
        }
    }

    private void InitMenuButtonsLogic()
    {
        if (menuTabs == null || menuTabs.Count == 0) return;
        foreach (var tab in menuTabs)
        {
            if (tab.panel != null)
            {
                RectTransform panelRect = tab.panel.GetComponent<RectTransform>();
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
                    currentFocus = FocusArea.Categories;
                    ResetModelsColor();
                    HighlightCurrentCategory();
                }
            }
        }
    }
}