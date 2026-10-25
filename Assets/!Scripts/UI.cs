using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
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

    private enum FocusArea { Categories, Models }
    private FocusArea currentFocus = FocusArea.Categories;
    private int categoryIndex = 0;
    private int modelIndex = 0;
    private List<Button> activePanelButtons = new List<Button>();

    private bool vrStickMoved = false;
    private const float stickThreshold = 0.5f;
    public static UI Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
        if (mainPanelObject != null)
            mainPanelObject.SetActive(false);

        InitMenuButtonsLogic();
    }

    private void Update()
    {
        // 1. Кнопка меню (VR / ПК)
        bool menuButtonPressed = false;
        var leftHand = InputSystem.GetDevice<InputDevice>("LeftHandXRController");
        if (leftHand != null)
        {
            var menuButton = leftHand.GetChildControl<ButtonControl>("menu");
            if (menuButton != null && menuButton.wasPressedThisFrame)
                menuButtonPressed = true;
        }
        if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            menuButtonPressed = true;

        if (menuButtonPressed)
        {
            ToggleMainMenu();
            return;
        }

        if (mainPanelObject == null || !mainPanelObject.activeSelf) return;

        bool moveUp = false, moveDown = false, moveLeft = false, moveRight = false, submitAction = false;

        // 2. VR
        if (leftHand != null)
        {
            var joystick = leftHand.GetChildControl<Vector2Control>("thumbstick");
            if (joystick != null)
            {
                Vector2 stickValue = joystick.ReadValue();
                if (Mathf.Abs(stickValue.y) < 0.2f && Mathf.Abs(stickValue.x) < 0.2f)
                    vrStickMoved = false;
                else if (!vrStickMoved)
                {
                    if (stickValue.y > stickThreshold) { moveUp = true; vrStickMoved = true; }
                    else if (stickValue.y < -stickThreshold) { moveDown = true; vrStickMoved = true; }
                    else if (stickValue.x < -stickThreshold) { moveLeft = true; vrStickMoved = true; }
                    else if (stickValue.x > stickThreshold) { moveRight = true; vrStickMoved = true; }
                }
            }

            var triggerPressed = leftHand.GetChildControl<ButtonControl>("triggerPressed");
            var triggerAxis = leftHand.GetChildControl<ButtonControl>("trigger");
            var primaryButton = leftHand.GetChildControl<ButtonControl>("primaryButton");

            if ((triggerPressed != null && triggerPressed.wasPressedThisFrame) ||
                (triggerAxis != null && triggerAxis.wasPressedThisFrame) ||
                (primaryButton != null && primaryButton.wasPressedThisFrame))
                submitAction = true;
        }

        // 3. Клавиатура
        if (Keyboard.current != null)
        {
            if (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.leftBracketKey.wasPressedThisFrame) moveUp = true;
            if (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.rightBracketKey.wasPressedThisFrame) moveDown = true;
            if (Keyboard.current.leftArrowKey.wasPressedThisFrame) moveLeft = true;
            if (Keyboard.current.rightArrowKey.wasPressedThisFrame) moveRight = true;
            if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame) submitAction = true;
        }

        // 4. Навигация
        if (menuTabs.Count == 0) return;

        if (currentFocus == FocusArea.Categories)
        {
            if (moveUp) MoveCategory(-1);
            if (moveDown) MoveCategory(+1);
            if (moveLeft) TryEnterModels();
        }
        else // Models
        {
            if (moveLeft)
            {
                if (activePanelButtons.Count > 0)
                {
                    modelIndex = (modelIndex - 1 + activePanelButtons.Count) % activePanelButtons.Count;
                    HighlightCurrentModel();
                }
            }
            if (moveRight)
            {
                if (activePanelButtons.Count > 0)
                {
                    if (modelIndex == activePanelButtons.Count - 1)
                    {
                        currentFocus = FocusArea.Categories;
                        ResetModelsColor();
                        HighlightCurrentCategory();
                    }
                    else
                    {
                        modelIndex = (modelIndex + 1) % activePanelButtons.Count;
                        HighlightCurrentModel();
                    }
                }
            }
            // (опционально) moveUp/moveDown в Models — например, выход в Categories
        }

        // 5. Подтверждение
        if (submitAction)
        {
            if (currentFocus == FocusArea.Categories)
            {
                // не дублируем Invoke — OpenTab уже подписан на onClick
                if (menuTabs[categoryIndex].button != null)
                    menuTabs[categoryIndex].button.onClick.Invoke();
            }
            else if (activePanelButtons.Count > 0 && activePanelButtons[modelIndex] != null)
            {
                activePanelButtons[modelIndex].onClick.Invoke();
            }
        }
    }

    private void MoveCategory(int delta)
    {
        if (menuTabs.Count == 0) return;
        categoryIndex = (categoryIndex + delta + menuTabs.Count) % menuTabs.Count;
        HighlightCurrentCategory();
        if (menuTabs[categoryIndex].button != null)
            menuTabs[categoryIndex].button.onClick.Invoke(); // откроет панель через OnTabButtonClicked
    }

    private void TryEnterModels()
    {
        UpdateActivePanelButtons();
        if (activePanelButtons.Count > 0)
        {
            currentFocus = FocusArea.Models;
            modelIndex = activePanelButtons.Count - 1;
            HighlightCurrentModel();
        }
    }

    private void HighlightCurrentCategory()
    {
        for (int i = 0; i < menuTabs.Count; i++)
        {
            if (menuTabs[i].button == null) continue;
            var txt = menuTabs[i].button.GetComponentInChildren<TMP_Text>();
            bool selected = (i == categoryIndex && currentFocus == FocusArea.Categories);
            if (selected) menuTabs[i].button.Select();
            if (txt != null) txt.color = selected ? selectedTextColor : normalTextColor;
        }
    }

    private void HighlightCurrentModel()
    {
        ResetModelsColor();
        if (activePanelButtons.Count == 0 || modelIndex < 0 || modelIndex >= activePanelButtons.Count) return;
        var btn = activePanelButtons[modelIndex];
        if (btn == null) return;
        btn.Select();
        var txt = btn.GetComponentInChildren<TMP_Text>();
        if (txt != null) txt.color = selectedTextColor;
    }

    private void ResetModelsColor()
    {
        foreach (var btn in activePanelButtons)
        {
            if (btn == null) continue;
            var txt = btn.GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.color = normalTextColor;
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
            // сброс фокуса на категории
            currentFocus = FocusArea.Categories;
            categoryIndex = 0;
            HighlightCurrentCategory();
            UpdateActivePanelButtons();
        }
    }

    public void CloseMenuAfterSelection()
    {
        if (mainPanelObject != null)
            mainPanelObject.SetActive(false);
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
                    currentFocus = FocusArea.Categories;
                    UpdateActivePanelButtons();
                    ResetModelsColor();
                    HighlightCurrentCategory();
                }
            }
        }
    }
}