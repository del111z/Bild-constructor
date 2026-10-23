using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using TMPro;

public class UI : MonoBehaviour
{
    [System.Serializable]
    public struct MenuTab
    {
        public Button button;        // Ссылка на кнопку категории (находится внутри этого же Canvas)
        public GameObject panel;    // Ссылка на соответствующую подпанель с моделями (внутри этого же Canvas)
    }

    [Header("Управление главным меню")]
    [SerializeField] private Button menuToggleButton; // Можно оставить пустым в инспекторе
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
        if (Keyboard.current == null || mainPanelObject == null || !mainPanelObject.activeSelf)
        {
            if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
                ToggleMainMenu();
            return;
        }

        if (Keyboard.current.mKey.wasPressedThisFrame)
        {
            ToggleMainMenu();
            return;
        }

        if (Keyboard.current.tabKey.wasPressedThisFrame)
        {
            if (currentFocus == FocusArea.Categories)
            {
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
                currentFocus = FocusArea.Categories;
                ResetModelsColor();
                HighlightCurrentCategory();
            }
        }

        if (Keyboard.current.rightBracketKey.wasPressedThisFrame)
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

        if (Keyboard.current.leftBracketKey.wasPressedThisFrame)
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

        if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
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
