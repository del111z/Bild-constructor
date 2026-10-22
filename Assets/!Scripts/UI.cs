using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using UnityEngine.InputSystem; 
using TMPro; // Подключаем пакет для работы с текстом

public class UI : MonoBehaviour
{
    [System.Serializable]
    public struct MenuTab
    {
        public Button button;           // Ссылка на кнопку категории (например, "Стена")
        public GameObject panel;        // Ссылка на соответствующую подпанель с моделями
    }

    [Header("Управление главным меню")]
    [SerializeField] private Button menuToggleButton;
    [SerializeField] private GameObject mainPanelObject;

    [Header("Настройки подпанелей категорий")]
    [SerializeField] private RectTransform subPanelsContainer;
    [SerializeField] private List<MenuTab> menuTabs = new List<MenuTab>();

    [Header("Настройка цветов текста для ПК-выбора")]
    [SerializeField] private Color normalTextColor = Color.white; // Обычный цвет текста (Белый)
    [SerializeField] private Color selectedTextColor = new Color(0f, 1f, 0f, 1f); // Выбранный цвет текста (Ярко-Зеленый)

    private int currentSelectedIndex = 0;

    private enum FocusArea { Categories, Models }
    private FocusArea currentFocus = FocusArea.Categories;

    private int categoryIndex = 0;
    private int modelIndex = 0;
    private List<Button> activePanelButtons = new List<Button>();


    private void Awake()
    {
        if (menuToggleButton != null)
        {
            menuToggleButton.onClick.AddListener(ToggleMainMenu);
        }

        if (mainPanelObject != null)
        {
            mainPanelObject.SetActive(false);
        }

        InitMenuButtonsLogic();
    }

    private void Update()
    {
        if (Keyboard.current == null || mainPanelObject == null || !mainPanelObject.activeSelf)
        {
            // Открытие меню на M работает всегда
            if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
                ToggleMainMenu();
            return;
        }

        // 1. Закрытие меню на M
        if (Keyboard.current.mKey.wasPressedThisFrame)
        {
            ToggleMainMenu();
            return;
        }

        // 2. ПЕРЕКЛЮЧЕНИЕ МЕЖДУ СПИСКАМИ (Клавиша TAB)
        if (Keyboard.current.tabKey.wasPressedThisFrame)
        {
            if (currentFocus == FocusArea.Categories)
            {
                // Пытаемся уйти в список моделек слева
                UpdateActivePanelButtons();
                if (activePanelButtons.Count > 0)
                {
                    currentFocus = FocusArea.Models;
                    modelIndex = 0;
                    HighlightCurrentModel();
                }
            }
            else
            {
                // Возвращаемся к категориям справа
                currentFocus = FocusArea.Categories;
                ResetModelsColor();
                HighlightCurrentCategory();
            }
        }

        // 3. НАВИГАЦИЯ НА КВАДРАТНЫХ СКОБКАХ [ и ]
        if (Keyboard.current.rightBracketKey.wasPressedThisFrame) // ВНИЗ
        {
            if (currentFocus == FocusArea.Categories)
            {
                categoryIndex = (categoryIndex + 1) % menuTabs.Count;
                HighlightCurrentCategory();
            }
            else if (activePanelButtons.Count > 0)
            {
                modelIndex = (modelIndex + 1) % activePanelButtons.Count;
                HighlightCurrentModel();
            }
        }

        if (Keyboard.current.leftBracketKey.wasPressedThisFrame) // ВВЕРХ
        {
            if (currentFocus == FocusArea.Categories)
            {
                categoryIndex = (categoryIndex - 1 + menuTabs.Count) % menuTabs.Count;
                HighlightCurrentCategory();
            }
            else if (activePanelButtons.Count > 0)
            {
                modelIndex = (modelIndex - 1 + activePanelButtons.Count) % activePanelButtons.Count;
                HighlightCurrentModel();
            }
        }

        // 4. НАЖАТИЕ (Enter / Пробел)
        if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            if (currentFocus == FocusArea.Categories)
            {
                if (menuTabs[categoryIndex].button != null)
                    menuTabs[categoryIndex].button.onClick.Invoke();
            }
            else if (activePanelButtons.Count > 0 && activePanelButtons[modelIndex] != null)
            {
                activePanelButtons[modelIndex].onClick.Invoke(); // Спавним куб!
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
            if (txt != null) txt.color = selectedTextColor; // Загорится зеленым выбранная моделька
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
            // Находим все кнопки-квадратики внутри открытой сейчас панели
            Button[] buttons = menuTabs[categoryIndex].panel.GetComponentsInChildren<Button>(false);
            activePanelButtons.AddRange(buttons);
        }
    }

    // Силовое визуальное перекрашивание ТЕКСТА кнопок, чтобы четко видеть движение
    private void HighlightCurrentButton()
    {
        for (int i = 0; i < menuTabs.Count; i++)
        {
            if (menuTabs[i].button == null) continue;

            // Ищем компонент текста внутри кнопки (работает и с обычным Text, и с TextMeshPro)
            TMP_Text buttonText = menuTabs[i].button.GetComponentInChildren<TMP_Text>();
            
            if (i == currentSelectedIndex)
            {
                menuTabs[i].button.Select(); // Фокус Unity для VR
                if (buttonText != null) buttonText.color = selectedTextColor; // Выбранный текст загорается зеленым
            }
            else
            {
                if (buttonText != null) buttonText.color = normalTextColor; // Остальные возвращаются в белый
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
                // ЖЕСТКОЕ ПЕРЕКЛЮЧЕНИЕ: Включаем только ту панель, 
                // кнопка которой была нажата. Все остальные — выключаем (false)!
                bool isTarget = (menuTabs[i].button == targetButton);
                menuTabs[i].panel.SetActive(isTarget);

                if (isTarget)
                {
                    categoryIndex = i;
                    currentFocus = FocusArea.Categories;
                    ResetModelsColor(); // Сбрасываем старую подсветку моделек
                    HighlightCurrentCategory();
                }
            }
        }
    }
}



