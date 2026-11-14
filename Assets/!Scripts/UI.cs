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

    [Header("Префаб доп. меню (перетащи ActionCanvas)")]
    [SerializeField] private GameObject actionCanvasPrefab;
    private GameObject spawnedActionCanvas;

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

    [Header("Появление перед лицом и луч")]
    [Tooltip("Голова игрока (если пусто — найдется Camera.main)")]
    public Transform head;
    [Tooltip("Правый луч VR")]
    public VRHandRay rightRay;
    private Image cursorDot;

    [Header("Настройки положения")]
    public float menuDistance = 2.0f;
    public float startHeightOffset = -0.3f;
    public float minHeightOffset = -1.2f;
    public float maxHeightOffset = 0.4f;
    public float followSpeed = 12f;

    public bool IsOpen => (mainPanelObject != null && mainPanelObject.activeSelf) ||
                          (modelActionPanel != null && modelActionPanel.activeSelf);
    public bool IsPointerOverMenu { get; private set; }
    public int LastMenuClickFrame { get; private set; } = -1;

    private float yaw;
    private float heightOffset;
    private RectTransform canvasRect;
    private bool prevTrigger;

    public static UI Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
        canvasRect = GetComponent<RectTransform>();
        if (mainPanelObject != null) mainPanelObject.SetActive(false);
        InitMenuButtonsLogic();

        CreateCursorDot();
    }

    private void Start()
    {
        Blockselector selector = FindFirstObjectByType<Blockselector>();
        if (selector != null)
        {
            selector.SelectionChanged += OnBlockSelectionChanged;
        }
    }

    private void OnDestroy()
    {
        Blockselector selector = FindFirstObjectByType<Blockselector>();
        if (selector != null)
        {
            selector.SelectionChanged -= OnBlockSelectionChanged;
        }
    }

    private void OnBlockSelectionChanged(PlacedBlock block)
    {
        if (block != null)
        {
            SetSelectedModel(block.gameObject);
            OpenModelActionPanel();
        }
        else
        {
            CloseModelActionPanel();
        }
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

        if (!IsOpen)
        {
            ResetPointerOverMenu();
            return;
        }

        // Обновляем наведение луча, точечку и клики по кнопкам
        UpdatePointer();

        // 2. Управление стрелками для ПК (чтобы можно было переключать панели без лучей)
        if (Keyboard.current != null)
            HandleKeyboardNavigation();
    }
    private void LateUpdate()
    {
        if (!IsOpen || head == null) return;
        UpdatePlacement(false);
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
            ResetPointerOverMenu();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }

    private void MoveMenuToPlayer()
    {
        if (head == null && Camera.main != null)
            head = Camera.main.transform;
        if (head == null) return;

        // 1. Горизонтальный срез взгляда головы (без наклона вверх-вниз)
        Vector3 f = head.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;

        yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        heightOffset = Mathf.Clamp(startHeightOffset, minHeightOffset, maxHeightOffset);

        // 2. Мгновенно выставляем меню перед лицом
        UpdatePlacement(true);
    }

    private void UpdatePlacement(bool snap)
    {
        if (head == null) return;

        Transform targetTransform = canvasRect != null ? canvasRect : transform;
        Vector3 hp = head.position;
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 target = new Vector3(hp.x, hp.y + heightOffset, hp.z) + dir * menuDistance;

        if (snap)
            targetTransform.position = target;
        else
            targetTransform.position = Vector3.Lerp(targetTransform.position, target,
                1f - Mathf.Exp(-followSpeed * Time.deltaTime));

        // Разворачиваем Canvas лицевой стороной к игроку (у Canvas лицо по -Z)
        Vector3 away = targetTransform.position - new Vector3(hp.x, targetTransform.position.y, hp.z);
        if (away.sqrMagnitude > 0.0001f)
            targetTransform.rotation = Quaternion.LookRotation(away, Vector3.up);
    }

    private void UpdatePointer()
    {
        if (rightRay == null)
        {
            foreach (var r in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
                if (r.handSide == VRHandRay.Handside.Right) { rightRay = r; break; }
        }

        ReadRightTrigger(out bool held, out bool down);

        if (rightRay == null) return;

        Ray ray = rightRay.GetPointerRay();
        Transform cTransform = canvasRect != null ? canvasRect : transform;

        // 1. Пересечение луча с плоскостью меню (чистая геометрия, слои не важны)
        Plane plane = new Plane(cTransform.forward, cTransform.position);
        if (!plane.Raycast(ray, out float d) || d > 15f)
        {
            ResetPointerOverMenu();
            return;
        }

        // 2. Точка попадания в локальных координатах Canvas
        Vector3 hit = ray.GetPoint(d);
        Vector3 local = cTransform.InverseTransformPoint(hit);
        if (canvasRect != null && !canvasRect.rect.Contains(local))
        {
            ResetPointerOverMenu();
            return;
        }

        // Навелись на меню:
        IsPointerOverMenu = true;
        rightRay.SetLineLength(d); // Луч упирается ровно в меню!

        // Показываем точечку-курсор
        if (cursorDot != null)
        {
            cursorDot.gameObject.SetActive(true);
            cursorDot.rectTransform.anchoredPosition = local;
        }

        // 3. Поиск кнопки под лучом
        Button[] buttons = GetComponentsInChildren<Button>();
        Button hovered = null;
        foreach (var b in buttons)
        {
            if (!b.gameObject.activeInHierarchy || !b.interactable) continue;
            RectTransform brt = b.GetComponent<RectTransform>();
            if (brt.rect.Contains(brt.InverseTransformPoint(hit)))
            {
                hovered = b;
                break;
            }
        }

        // 4. Клик по кнопке курком
        if (down && hovered != null)
        {
            LastMenuClickFrame = Time.frameCount;
            hovered.onClick.Invoke();
            Debug.Log("[UI] Нажата кнопка лучом: " + hovered.name);
        }
    }

    private void ResetPointerOverMenu()
    {
        if (IsPointerOverMenu)
        {
            IsPointerOverMenu = false;
            if (rightRay != null) rightRay.ClearLineLength();
            if (cursorDot != null) cursorDot.gameObject.SetActive(false);
        }
    }

    private void ReadRightTrigger(out bool held, out bool down)
    {
        held = false;
        UnityEngine.XR.InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid)
        {
            if (dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool b) && b) held = true;
            else if (dev.TryGetFeatureValue(CommonUsages.trigger, out float t) && t > 0.5f) held = true;
        }

        down = held && !prevTrigger;
        prevTrigger = held;
    }

    public void CloseMenuAfterSelection()
    {
        if (mainPanelObject != null) mainPanelObject.SetActive(false);
        ResetPointerOverMenu();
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
        // Если панели нет — создаем
        if (spawnedActionCanvas == null && actionCanvasPrefab != null)
        {
            spawnedActionCanvas = Instantiate(actionCanvasPrefab);

            // Передаем модель в панель
            var actionUI = spawnedActionCanvas.GetComponent<ActionPanelUI>();
            if (actionUI != null && currentlySelectedModel != null)
            {
                actionUI.Setup(currentlySelectedModel);
            }
        }
        else if (spawnedActionCanvas != null)
        {
            // Если панель уже есть — обновляем на неё данные и включаем
            var actionUI = spawnedActionCanvas.GetComponent<ActionPanelUI>();
            if (actionUI != null && currentlySelectedModel != null)
            {
                actionUI.Setup(currentlySelectedModel);
            }
        }

        // Двигаем Canvas к игроку (оставляем код перемещения как был)
        if (spawnedActionCanvas != null)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                Vector3 forwardFlat = mainCam.transform.forward;
                forwardFlat.y = 0f;
                forwardFlat.Normalize();

                Vector3 spawnPos = mainCam.transform.position + forwardFlat * 1.5f;
                spawnPos.y -= 0.3f;

                Vector3 lookDir = mainCam.transform.position - spawnPos;
                lookDir.y = 0f;
                Quaternion spawnRot = Quaternion.LookRotation(lookDir.normalized);

                spawnedActionCanvas.transform.position = spawnPos;
                spawnedActionCanvas.transform.rotation = spawnRot;
            }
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
        ResetPointerOverMenu();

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

    // ---------- Создание точки-курсора из эталона ----------
    private static Sprite circleSpriteCache;

    private void CreateCursorDot()
    {
        Transform parentTransform = canvasRect != null ? canvasRect : transform;

        // Создаем объект точки размером 30x30 пикселей
        GameObject dotGo = new GameObject("CursorDot", typeof(RectTransform));
        RectTransform rt = dotGo.GetComponent<RectTransform>();
        rt.SetParent(parentTransform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(30f, 30f);

        cursorDot = dotGo.AddComponent<Image>();
        cursorDot.color = Color.white;
        cursorDot.sprite = GetCircleSprite(15); // радиус 15 = диаметр 30
        cursorDot.raycastTarget = false;        // чтобы точка сама не блокировала луч

        // По умолчанию скрыта
        dotGo.SetActive(false);
    }

    // Алгоритм из эталона: процедурная генерация идеально гладкого белого кружка
    private static Sprite GetCircleSprite(int radius)
    {
        if (circleSpriteCache != null) return circleSpriteCache;

        int size = radius * 2 + 2;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float fx = x + 0.5f;
                float fy = y + 0.5f;
                float dist = Mathf.Sqrt((fx - (radius + 1)) * (fx - (radius + 1)) + (fy - (radius + 1)) * (fy - (radius + 1)));
                float alpha = Mathf.Clamp01(radius - dist + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        texture.SetPixels32(pixels);
        texture.Apply();

        circleSpriteCache = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return circleSpriteCache;
    }
}