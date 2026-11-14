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

    [Header("Дополнительное меню: когда открывать")]
    [Tooltip("Открывать доп. меню сразу при выборе блока. По канвасу выключено: доп. меню вызывается кнопкой X, когда блок выбран.")]
    [SerializeField] private bool openModelPanelOnSelect = false;

    [Header("Ручка перемещения меню")]
    [Tooltip("Ручка снизу, за которую меню перетаскивается. Если пусто - ищется объект с 'drag'/'ручка' в имени, иначе создаётся автоматически.")]
    [SerializeField] private RectTransform dragHandle;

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
    private bool triggerHeld, triggerDown;

    private Blockselector selector;
    private Button hoveredButton;
    private Toggle hoveredToggle;
    private PreviewData hoveredPreview;

    // перетаскивание меню за ручку
    private bool draggingMenu;
    private float grabYaw, grabHeight, grabHitAngle, grabHitY;

    public static UI Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
        canvasRect = GetComponent<RectTransform>();
        if (mainPanelObject != null) mainPanelObject.SetActive(false);
        // доп. меню тоже закрыто, пока не выбран блок (иначе IsOpen = true с самого старта)
        if (modelActionPanel != null) modelActionPanel.SetActive(false);
        InitMenuButtonsLogic();

        CreateCursorDot();
    }

    private void Start()
    {
        selector = FindFirstObjectByType<Blockselector>();
        if (selector != null)
        {
            selector.SelectionChanged += OnBlockSelectionChanged;
        }
    }

    private void OnDestroy()
    {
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

            // если блок выбрали при открытом основном меню - оно закрывается, чтобы меню не конфликтовали
            if (mainPanelObject != null && mainPanelObject.activeSelf)
            {
                mainPanelObject.SetActive(false);
                ResetPointerOverMenu();
            }

            if (openModelPanelOnSelect) OpenModelActionPanel();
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

        // курок читаем каждый кадр (раньше - только при открытом меню, и "нажатие" могло потеряться)
        ReadRightTrigger(out triggerHeld, out triggerDown);

        if (menuButtonPressed)
        {
            // Явная проверка режима: если выбран блок - X вызывает/убирает доп. меню, основное не вызывается
            if (selector != null && selector.Selected != null) ToggleModelActionPanel();
            else ToggleMainMenu();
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
            EnsureDefaultTab();
            MoveMenuToPlayer();
        }
        else
        {
            ResetPointerOverMenu();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }

    // Если ни одна вкладка не открыта - показываем первую (иначе меню открывается пустым)
    private void EnsureDefaultTab()
    {
        if (menuTabs == null || menuTabs.Count == 0) return;
        foreach (var tab in menuTabs)
            if (tab.panel != null && tab.panel.activeSelf) return;

        if (menuTabs[0].button != null)
            OnTabButtonClicked(menuTabs[0].button);
    }

    private void ToggleModelActionPanel()
    {
        if (modelActionPanel == null) return;

        if (modelActionPanel.activeSelf)
        {
            CloseModelActionPanel();
            return;
        }

        if (selector != null && selector.Selected != null)
            SetSelectedModel(selector.Selected.gameObject);

        OpenModelActionPanel();
    }

    private void MoveMenuToPlayer()
    {
        // Голова - это камера игрока. Если в поле head случайно назначен другой объект (рига, рука),
        // меню появлялось сбоку, поэтому камера из Camera.main всегда главнее.
        if (Camera.main != null)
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

    // Видимая сейчас панель меню (основная или доп.)
    private RectTransform ActivePanelRect()
    {
        if (mainPanelObject != null && mainPanelObject.activeSelf)
            return mainPanelObject.GetComponent<RectTransform>();
        if (modelActionPanel != null && modelActionPanel.activeSelf)
            return modelActionPanel.GetComponent<RectTransform>();
        return null;
    }

    private void UpdatePlacement(bool snap)
    {
        if (head == null) return;

        Transform targetTransform = canvasRect != null ? canvasRect : transform;
        Vector3 hp = head.position;

        // Меню лицом к игроку: ось +Z канваса смотрит от игрока (лицо канваса - со стороны -Z)
        Quaternion faceRotation = Quaternion.Euler(0f, yaw, 0f);
        Vector3 dir = faceRotation * Vector3.forward;
        Vector3 panelTarget = new Vector3(hp.x, hp.y + heightOffset, hp.z) + dir * menuDistance;

        // Видимая панель лежит внутри Canvas не по центру (сдвиг, якоря, pivot), поэтому раньше меню
        // оказывалось сбоку. Сдвигаем сам Canvas так, чтобы перед лицом был центр ПАНЕЛИ.
        Vector3 target = panelTarget;
        RectTransform panel = ActivePanelRect();
        if (panel != null)
        {
            Vector3 panelCenterLocal = targetTransform.InverseTransformPoint(panel.TransformPoint(panel.rect.center));
            Vector3 panelOffset = Vector3.Scale(panelCenterLocal, targetTransform.lossyScale);
            target = panelTarget - faceRotation * panelOffset;
        }

        if (snap)
            targetTransform.position = target;
        else
            targetTransform.position = Vector3.Lerp(targetTransform.position, target,
                1f - Mathf.Exp(-followSpeed * Time.deltaTime));

        targetTransform.rotation = faceRotation;
    }

    private void UpdatePointer()
    {
        if (rightRay == null)
        {
            foreach (var r in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
                if (r.handSide == VRHandRay.Handside.Right) { rightRay = r; break; }
        }

        // VR - луч правой руки, ПК - луч из центра экрана (клик - ЛКМ)
        if (!RightPointer.TryGetRay(rightRay, out Ray ray))
        {
            ResetPointerOverMenu();
            return;
        }

        Transform cTransform = canvasRect != null ? canvasRect : transform;

        // 1. Пересечение луча с плоскостью меню (чистая геометрия, слои не важны)
        Plane plane = new Plane(cTransform.forward, cTransform.position);
        if (!plane.Raycast(ray, out float d) || d > 15f)
        {
            if (draggingMenu && !triggerHeld) draggingMenu = false;
            ResetPointerOverMenu();
            return;
        }

        Vector3 hit = ray.GetPoint(d);

        // 1.1 Перетаскивание меню за ручку: работает, пока курок зажат, даже если луч ушёл с панели
        if (draggingMenu)
        {
            if (triggerHeld) DragMenu(hit);
            else draggingMenu = false;
            LastMenuClickFrame = Time.frameCount;   // пока тащим меню, луч не должен ни выбирать блоки, ни ставить призрак
            return;
        }

        // 2. Точка попадания в локальных координатах Canvas
        Vector3 local = cTransform.InverseTransformPoint(hit);

        // Навелись на меню только если луч попал в видимую панель или ручку, а не в пустую часть Canvas
        EnsureDragHandle();
        bool overHandle = IsOverHandle(hit);
        if (!overHandle && !IsOverActivePanels(hit))
        {
            ResetPointerOverMenu();
            return;
        }

        IsPointerOverMenu = true;
        if (rightRay != null && RightPointer.IsVR)
            rightRay.SetLineLength(d); // Луч упирается ровно в меню!

        // Показываем точечку-курсор
        if (cursorDot != null)
        {
            cursorDot.gameObject.SetActive(true);
            cursorDot.rectTransform.anchoredPosition = local;
        }

        // 3. Ручка: зажали курок на ней - начинаем тащить меню
        if (overHandle)
        {
            UpdateHover(null, null);
            if (triggerDown)
            {
                LastMenuClickFrame = Time.frameCount;
                BeginDragMenu(hit);
            }
            return;
        }

        // 4. Поиск кнопки / галочки под лучом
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

        Toggle hoveredT = null;
        if (hovered == null)
        {
            foreach (var tg in GetComponentsInChildren<Toggle>())
            {
                if (!tg.gameObject.activeInHierarchy || !tg.interactable) continue;
                RectTransform trt = tg.GetComponent<RectTransform>();
                if (trt.rect.Contains(trt.InverseTransformPoint(hit)))
                {
                    hoveredT = tg;
                    break;
                }
            }
        }

        // Наведение: подсветка кнопки и предпросмотр модели (PreviewData ждёт события наведения, а луч их сам не шлёт)
        UpdateHover(hovered, hoveredT);

        // 5. Клик курком
        if (triggerDown && hovered != null)
        {
            LastMenuClickFrame = Time.frameCount;
            hovered.onClick.Invoke();
            Debug.Log("[UI] Нажата кнопка лучом: " + hovered.name);
        }
        else if (triggerDown && hoveredT != null)
        {
            LastMenuClickFrame = Time.frameCount;
            hoveredT.isOn = !hoveredT.isOn;
        }
    }

    // ---------- наведение ----------

    private void UpdateHover(Button button, Toggle toggle)
    {
        if (button == hoveredButton && toggle == hoveredToggle) return;

        PointerEventData ped = new PointerEventData(EventSystem.current);

        if (hoveredButton != null) hoveredButton.OnPointerExit(ped);
        if (hoveredToggle != null) hoveredToggle.OnPointerExit(ped);

        PreviewData oldPreview = hoveredPreview;
        PreviewData newPreview = button != null ? button.GetComponentInParent<PreviewData>() : null;
        if (oldPreview != newPreview)
        {
            if (oldPreview != null) oldPreview.OnPointerExit(ped);
            if (newPreview != null) newPreview.OnPointerEnter(ped);
        }
        hoveredPreview = newPreview;

        if (button != null) button.OnPointerEnter(ped);
        if (toggle != null) toggle.OnPointerEnter(ped);

        hoveredButton = button;
        hoveredToggle = toggle;
    }

    // Попадание луча в одну из открытых панелей (по её RectTransform, а не по всему Canvas)
    private bool IsOverActivePanels(Vector3 worldHit)
    {
        if (mainPanelObject != null && mainPanelObject.activeSelf && RectContainsWorld(mainPanelObject, worldHit))
            return true;
        if (modelActionPanel != null && modelActionPanel.activeSelf && RectContainsWorld(modelActionPanel, worldHit))
            return true;
        return false;
    }

    private static bool RectContainsWorld(GameObject go, Vector3 worldPoint)
    {
        RectTransform rt = go.GetComponent<RectTransform>();
        if (rt == null) return true;   // нет RectTransform - считаем, что панель занимает весь Canvas
        return rt.rect.Contains(rt.InverseTransformPoint(worldPoint));
    }

    // ---------- ручка перетаскивания ----------

    private void EnsureDragHandle()
    {
        if (dragHandle != null) return;

        // 1) уже нарисованная ручка в Canvas
        Transform root = canvasRect != null ? canvasRect : transform;
        foreach (RectTransform rt in root.GetComponentsInChildren<RectTransform>(true))
        {
            string n = rt.name.ToLowerInvariant();
            if (n.Contains("draghandle") || n.Contains("menuhandle") || n.Contains("drag") || n.Contains("ручк"))
            {
                dragHandle = rt;
                return;
            }
        }

        // 2) создаём сами под открытой панелью
        GameObject panel = mainPanelObject != null && mainPanelObject.activeSelf ? mainPanelObject
                         : modelActionPanel != null && modelActionPanel.activeSelf ? modelActionPanel : null;
        if (panel == null) return;

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        if (panelRect == null) return;

        GameObject go = new GameObject("MenuDragHandle", typeof(RectTransform));
        RectTransform hr = go.GetComponent<RectTransform>();
        hr.SetParent(panelRect, false);
        hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0f);
        hr.pivot = new Vector2(0.5f, 1f);
        float h = Mathf.Max(30f, panelRect.rect.height * 0.06f);
        hr.sizeDelta = new Vector2(panelRect.rect.width * 0.4f, h);
        hr.anchoredPosition = new Vector2(0f, -h * 0.3f);

        Image img = go.AddComponent<Image>();
        img.color = new Color(0.85f, 0.85f, 0.85f, 0.9f);
        img.raycastTarget = false;

        dragHandle = hr;
    }

    private bool IsOverHandle(Vector3 worldHit)
    {
        if (dragHandle == null || !dragHandle.gameObject.activeInHierarchy) return false;
        return dragHandle.rect.Contains(dragHandle.InverseTransformPoint(worldHit));
    }

    private void BeginDragMenu(Vector3 hit)
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (head == null) return;

        draggingMenu = true;
        grabYaw = yaw;
        grabHeight = heightOffset;
        grabHitAngle = HorizontalAngle(hit - head.position);
        grabHitY = hit.y;
    }

    // Меню остаётся на расстоянии menuDistance; ручка двигает его вокруг игрока (yaw) и по высоте
    private void DragMenu(Vector3 hit)
    {
        if (head == null) return;

        float angle = HorizontalAngle(hit - head.position);
        yaw = grabYaw + Mathf.DeltaAngle(grabHitAngle, angle);
        heightOffset = Mathf.Clamp(grabHeight + (hit.y - grabHitY), minHeightOffset, maxHeightOffset);
    }

    private static float HorizontalAngle(Vector3 v)
    {
        return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
    }

    private void ResetPointerOverMenu()
    {
        UpdateHover(null, null);
        if (IsPointerOverMenu)
        {
            IsPointerOverMenu = false;
            if (rightRay != null) rightRay.ClearLineLength();
            if (cursorDot != null) cursorDot.gameObject.SetActive(false);
        }
    }

    private void ReadRightTrigger(out bool held, out bool down)
    {
        held = RightPointer.TriggerHeld();   // правый Trigger (VR) или ЛКМ (ПК)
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
        if (modelActionPanel != null)
        {
            modelActionPanel.SetActive(true);
            MoveMenuToPlayer();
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