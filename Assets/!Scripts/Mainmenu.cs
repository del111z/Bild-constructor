using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

/// <summary>Одна модель в меню. Список заполняется в инспекторе (или импортом из старого меню).</summary>
[Serializable]
public class MenuEntry
{
    [Tooltip("Название вкладки. Вкладки создаются автоматически по этим названиям, в порядке появления в списке.")]
    public string category = "Блоки";
    public string title;
    [Tooltip("Префаб, который ставится через призрак (GhostPlacing).")]
    public GameObject prefab;
    [Tooltip("Картинка на кнопке. Если пусто - на кнопке будет название.")]
    public Sprite icon;
    [Tooltip("Большая картинка справа при наведении. Если пусто - берётся иконка.")]
    public Sprite preview;
    [TextArea] public string description;
    [Tooltip("Ставить через призрак. Выключай только для кнопок, которые раньше работали без призрака.")]
    public bool useGhostPlacement = true;
}

/// <summary>
/// Главное меню (замена старого меню в UI.cs), сделано по образцу Mainmenu из «идеального» проекта.
/// - открывается/закрывается по X на левом контроллере (на ПК - X или M);
/// - появляется перед лицом, следует за игроком на distance метров, перетаскивается за нижнюю ручку;
/// - всё рисуется кодом: EventSystem, GraphicRaycaster и настройки луча в инспекторе не нужны;
/// - наведение и клик - правый луч (VR) или центр экрана (ПК), клик - правый Trigger / ЛКМ (через RightPointer);
/// - клик по модели сразу запускает призрак (GhostPlacing.BeginPlacement), наведение показывает превью и описание.
/// </summary>
[DefaultExecutionOrder(-100)]   // раньше GhostPlacing/Blockselector, чтобы LastMenuClickFrame был выставлен до их проверок
public class Mainmenu : MonoBehaviour
{
    public static Mainmenu Instance { get; private set; }

    /// <summary>Меню открыто и луч смотрит на панель или ручку (GhostPlacing и Blockselector в это время не работают).</summary>
    public static bool PointerBusy => Instance != null && Instance.IsOpen && Instance.IsPointerOverMenu;

    /// <summary>В этом кадре Trigger был нажат на меню - ставить блок или выбирать модель в этом кадре нельзя.</summary>
    public static bool ClickedThisFrame => Instance != null && Instance.LastMenuClickFrame == Time.frameCount;

    public bool IsOpen { get; private set; }
    public bool IsPointerOverMenu { get; private set; }
    public bool IsDragging { get; private set; }
    public int LastMenuClickFrame { get; private set; } = -1;

    /// <summary>true - меню открыто, false - закрыто.</summary>
    public event Action<bool> OpenStateChanged;

    [Header("Ссылки (если пусто - найдутся сами)")]
    [Tooltip("Правый VRHandRay (Hand Side = Right).")]
    public VRHandRay rightRay;
    [Tooltip("Запасной вариант. Если на сцене есть Camera.main (тег MainCamera) - всегда берётся она, а не это поле.")]
    public Transform head;

    [Header("Положение")]
    public float distance = 2f;
    [Tooltip("Смещение центра меню по высоте относительно глаз при открытии (м).")]
    public float startHeightOffset = -0.3f;
    public float minHeightOffset = -1.2f;
    public float maxHeightOffset = 0.4f;
    [Tooltip("Скорость следования за игроком (больше - резче).")]
    public float followSpeed = 12f;

    [Header("Размер и луч")]
    [Tooltip("Холст 1800 x 1100 пикселей. 0.001 -> 1.8 x 1.1 м. Хочешь меньше/больше - меняй это число.")]
    public float pixelsToMeters = 0.001f;
    public float maxRayDistance = 15f;

    [Header("Поведение")]
    [Tooltip("Закрывать меню, когда выбрана модель и запущен призрак.")]
    public bool closeOnPick = true;
    [Tooltip("Расстояние спавна для кнопок без призрака (Use Ghost Placement выключен).")]
    public float spawnDistance = 2f;
    public float groundY = 0f;

    [Header("Каталог моделей")]
    [Tooltip("Правый клик по компоненту -> «Импортировать модели из старого меню» заберёт всё из старых ModelSpawner/PreviewData.")]
    public List<MenuEntry> catalog = new List<MenuEntry>();

    [Header("Цвета (по скриншоту)")]
    public Color panelColor = new Color(0.33f, 0.50f, 0.60f, 0.78f);
    public Color gridBackColor = new Color(0.05f, 0.12f, 0.18f, 0.18f);
    public Color buttonColor = new Color(0.10f, 0.14f, 0.19f, 0.95f);
    public Color hoverColor = new Color(0.22f, 0.42f, 0.60f, 1f);
    public Color pressedColor = new Color(0.20f, 0.60f, 0.50f, 1f);
    public Color tabActiveColor = new Color(0.20f, 0.34f, 0.48f, 1f);
    public Color handleColor = new Color(0.85f, 0.90f, 0.93f, 0.85f);
    public Color previewBackColor = new Color(0.56f, 0.85f, 0.88f, 1f);

    public string defaultInfoText = "Выберите модель";

    // ----- раскладка (холст 1800 x 1100, центр в (0,0), панель сдвинута вверх на 50) -----
    private const float W = 1800f;
    private const float H = 1100f;
    private const float PanelH = 1000f;
    private const float PanelCenterY = 50f;

    private const float GridLeft = -840f;
    private const float GridW = 1100f;
    private const float GridTop = 380f;
    private const float GridBottom = -400f;
    private const float IconSize = 150f;
    private const float IconGap = 24f;
    private const int Cols = 6;
    private const int Rows = 4;                 // 24 иконки на странице, дальше - листание
    private const float TabY = 470f;
    private const float TabH = 100f;
    private const float TabGap = 16f;
    private const float InfoX = 570f;

    private class MenuButton
    {
        public string label;
        public RectTransform rect;
        public Image image;
        public Action onClick;
        public Color normal;
        public MenuEntry entry;
    }

    private class ItemInfo
    {
        public MenuEntry data;
        public MenuButton button;
        public int page;
    }

    private class TabInfo
    {
        public string name;
        public RectTransform page;
        public MenuButton button;
        public readonly List<ItemInfo> items = new List<ItemInfo>();
        public int pageIndex;
    }

    private static readonly Dictionary<int, Sprite> roundedCache = new Dictionary<int, Sprite>();

    private readonly List<MenuButton> buttons = new List<MenuButton>();
    private readonly List<TabInfo> tabInfos = new List<TabInfo>();
    private int activeTab;

    private RectTransform canvasRect;
    private RectTransform panelRect;
    private RectTransform handleRect;
    private Image handleImage;
    private Image cursorDot;
    private Image previewImage;
    private Text nameText;
    private Text descText;
    private Text pageLabel;
    private MenuButton prevPageButton;
    private MenuButton nextPageButton;
    private Font font;

    private MenuEntry shownEntry;
    private bool infoInit;

    private float yaw;
    private float heightOffset;
    private float grabOffsetY;
    private float grabDistance;
    private bool prevX;
    private bool prevTrigger;
    private bool triggerHeld, triggerDown;

    private Blockselector selector;
    private AppModeManager appMode;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        roundedCache.Clear();
    }

    // ---------- жизненный цикл ----------

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[Mainmenu] На сцене уже есть Mainmenu - этот компонент удалён.");
            Destroy(this);
            return;
        }
        Instance = this;

        BuildUI();
        foreach (MenuEntry e in catalog) AddItem(e);
        SelectTab(0);
        canvasRect.gameObject.SetActive(false);
    }

    private void Start()
    {
        FindRefs();
    }

    private void OnDestroy()
    {
        if (selector != null) selector.SelectionChanged -= OnSelectionChanged;
        if (Instance == this) Instance = null;
        if (canvasRect != null) Destroy(canvasRect.gameObject);
    }

    private void FindRefs()
    {
        if (selector == null)
        {
            selector = FindFirstObjectByType<Blockselector>();
            if (selector != null) selector.SelectionChanged += OnSelectionChanged;
        }
        if (appMode == null) appMode = FindFirstObjectByType<AppModeManager>();
    }

    // выбрали блок на сцене - меню закрывается (дальше X открывает доп. меню блока)
    private void OnSelectionChanged(PlacedBlock block)
    {
        if (block != null) Close();
    }

    private void Update()
    {
        // Камера игрока всегда главнее поля head: если там случайно рука или риг, меню появляется сбоку
        Camera cam = Camera.main;
        if (cam != null) head = cam.transform;
        if (rightRay == null) FindRightRay();

        // курок читаем каждый кадр, чтобы зажатый курок не превращался в "нажатие" при открытии меню
        triggerHeld = RightPointer.TriggerHeld();
        triggerDown = triggerHeld && !prevTrigger;
        prevTrigger = triggerHeld;

        if (head == null) return;

        if (ReadMenuButtonDown())
        {
            if (IsOpen) Close();
            else
            {
                FindRefs();
                bool blockSelected = selector != null && selector.Selected != null;   // тогда X вызывает доп. меню блока
                bool observe = appMode != null && appMode.currentMode != AppMode.Build;
                if (!blockSelected && !observe) Open();
            }
        }

        if (!IsOpen) return;

        if (appMode != null && appMode.currentMode != AppMode.Build)
        {
            Close();
            return;
        }

        UpdatePointer();
    }

    private void LateUpdate()
    {
        if (!IsOpen || head == null) return;
        UpdatePlacement(false);
    }

    // ---------- открытие / закрытие ----------

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (IsOpen || head == null) return;

        Vector3 f = head.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;
        yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        heightOffset = Mathf.Clamp(startHeightOffset, minHeightOffset, maxHeightOffset);

        canvasRect.gameObject.SetActive(true);
        IsOpen = true;
        infoInit = false;
        UpdatePlacement(true);
        OpenStateChanged?.Invoke(true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        IsDragging = false;
        IsPointerOverMenu = false;
        if (rightRay != null) rightRay.ClearLineLength();
        canvasRect.gameObject.SetActive(false);
        OpenStateChanged?.Invoke(false);
    }

    /// <summary>Для совместимости со старым UI.CloseMenuAfterSelection().</summary>
    public void CloseMenuAfterSelection() { Close(); }

    // ---------- размещение перед лицом ----------

    private void UpdatePlacement(bool snap)
    {
        Vector3 hp = head.position;
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        // центр ПАНЕЛИ (а не холста) должен оказаться перед глазами - панель сдвинута на PanelCenterY
        Vector3 target = new Vector3(hp.x, hp.y + heightOffset - PanelCenterY * pixelsToMeters, hp.z) + dir * distance;

        if (snap || IsDragging)
            canvasRect.position = target;
        else
            canvasRect.position = Vector3.Lerp(canvasRect.position, target,
                1f - Mathf.Exp(-followSpeed * Time.deltaTime));

        // лицо холста (сторона -Z) смотрит на игрока
        Vector3 away = canvasRect.position - new Vector3(hp.x, canvasRect.position.y, hp.z);
        if (away.sqrMagnitude > 0.0001f)
            canvasRect.rotation = Quaternion.LookRotation(away, Vector3.up);
    }

    // ---------- луч и клики ----------

    private void UpdatePointer()
    {
        IsPointerOverMenu = false;
        foreach (var b in buttons) b.image.color = b.normal;
        handleImage.color = handleColor;
        cursorDot.gameObject.SetActive(false);

        // VR - луч правой руки, ПК - луч из центра экрана
        if (!RightPointer.TryGetRay(rightRay, out Ray ray))
        {
            IsDragging = false;
            ShowInfo(null);
            return;
        }

        if (rightRay != null) rightRay.ClearLineLength();

        // перетаскивание за ручку: работает, пока курок зажат, даже если луч ушёл с ручки
        if (IsDragging)
        {
            if (!triggerHeld)
            {
                IsDragging = false;
            }
            else
            {
                handleImage.color = pressedColor;
                IsPointerOverMenu = true;
                LastMenuClickFrame = Time.frameCount;     // пока тащим меню, ничего другое не срабатывает
                if (rightRay != null && RightPointer.IsVR) rightRay.SetLineLength(grabDistance);

                Vector3 p = ray.origin + ray.direction * grabDistance;
                Vector3 flat = new Vector3(p.x - head.position.x, 0f, p.z - head.position.z);
                if (flat.sqrMagnitude > 0.04f)
                    yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                heightOffset = Mathf.Clamp(p.y + grabOffsetY - head.position.y,
                    minHeightOffset, maxHeightOffset);
                return;
            }
        }

        // пересечение луча с плоскостью меню (чистая геометрия: слои, коллайдеры и EventSystem не нужны)
        Plane plane = new Plane(canvasRect.forward, canvasRect.position);
        if (!plane.Raycast(ray, out float d) || d > maxRayDistance)
        {
            ShowInfo(null);
            return;
        }

        Vector3 hit = ray.GetPoint(d);

        // навелись на меню, только если луч попал в видимую панель или ручку, а не в пустую часть холста
        bool overHandle = handleRect.rect.Contains(handleRect.InverseTransformPoint(hit));
        bool overPanel = panelRect.rect.Contains(panelRect.InverseTransformPoint(hit));
        if (!overHandle && !overPanel)
        {
            ShowInfo(null);
            return;
        }

        IsPointerOverMenu = true;
        if (rightRay != null && RightPointer.IsVR) rightRay.SetLineLength(d);   // луч упирается ровно в меню

        Vector3 local = canvasRect.InverseTransformPoint(hit);
        cursorDot.gameObject.SetActive(true);
        cursorDot.rectTransform.anchoredPosition = new Vector2(local.x, local.y);

        MenuButton hovered = null;
        if (!overHandle)
        {
            foreach (var b in buttons)
            {
                if (!b.rect.gameObject.activeInHierarchy) continue;   // кнопки неактивной вкладки/страницы
                if (b.rect.rect.Contains(b.rect.InverseTransformPoint(hit)))
                {
                    hovered = b;
                    break;
                }
            }
        }

        ShowInfo(hovered != null ? hovered.entry : null);

        if (overHandle) handleImage.color = triggerHeld ? pressedColor : hoverColor;
        if (hovered != null) hovered.image.color = triggerHeld ? pressedColor : hoverColor;

        if (triggerDown)
        {
            LastMenuClickFrame = Time.frameCount;
            if (overHandle)
            {
                IsDragging = true;
                grabDistance = d;
                grabOffsetY = canvasRect.position.y - hit.y;
            }
            else if (hovered != null)
            {
                Debug.Log("[Mainmenu] нажата кнопка: " + hovered.label);
                hovered.onClick?.Invoke();
            }
        }
    }

    // ---------- ввод ----------

    private bool ReadMenuButtonDown()
    {
        bool now = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool b)) now = b;   // X

        bool down = now && !prevX;
        prevX = now;

        if (Keyboard.current != null &&
            (Keyboard.current.mKey.wasPressedThisFrame || Keyboard.current.xKey.wasPressedThisFrame))
            down = true;
        return down;
    }

    private void FindRightRay()
    {
        foreach (var r in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
        {
            if (r.handSide == VRHandRay.Handside.Right)
            {
                rightRay = r;
                return;
            }
        }
    }

    // ---------- публичный API ----------

    /// <summary>Добавить модель в меню во время игры.</summary>
    public void AddItem(MenuEntry data)
    {
        if (data == null) return;

        int ti = FindTab(data.category);
        TabInfo tab = tabInfos[ti];

        int perPage = Cols * Rows;
        int n = tab.items.Count;
        int page = n / perPage;
        int slot = n % perPage;
        int col = slot % Cols;
        int row = slot / Cols;

        Vector2 pos = new Vector2(
            GridLeft + 40f + IconSize * 0.5f + col * (IconSize + IconGap),
            GridTop - 20f - IconSize * 0.5f - row * (IconSize + IconGap));

        ItemInfo info = new ItemInfo { data = data, page = page };
        string label = !string.IsNullOrEmpty(data.title) ? data.title
                     : data.prefab != null ? data.prefab.name : "?";
        bool noIcon = data.icon == null;

        MenuButton b = CreateButton(label, tab.page, pos, new Vector2(IconSize, IconSize),
            30, () => Pick(data), noIcon);
        b.entry = data;

        if (!noIcon)
        {
            RectTransform ic = MakeRect("Icon", b.rect, Vector2.zero, new Vector2(IconSize - 24f, IconSize - 24f));
            Image im = ic.gameObject.AddComponent<Image>();
            im.sprite = data.icon;
            im.preserveAspect = true;
            im.raycastTarget = false;
        }

        info.button = b;
        tab.items.Add(info);
        if (ti == activeTab) UpdatePager();
    }

    /// <summary>Выбрать модель: запустить призрак (или поставить сразу, если Use Ghost Placement выключен).</summary>
    public void Pick(MenuEntry e)
    {
        if (e == null || e.prefab == null)
        {
            Debug.LogWarning("[Mainmenu] У кнопки не назначен префаб: " + (e != null ? e.title : "null"));
            return;
        }

        if (e.useGhostPlacement)
        {
            GhostPlacing placer = GhostPlacing.Instance;
            if (placer == null || !placer.isActiveAndEnabled)
                placer = FindFirstObjectByType<GhostPlacing>();

            if (placer == null || !placer.isActiveAndEnabled)
            {
                Debug.LogError("[Mainmenu] На сцене нет активного GhostPlacing - призрак для '" + e.prefab.name + "' не создан.");
                return;
            }

            placer.BeginPlacement(e.prefab);
            if (!placer.IsActive)
            {
                Debug.LogError("[Mainmenu] GhostPlacing не начал размещение для '" + e.prefab.name
                    + "'. Проверь BuildGrid и Build Plane.");
                return;
            }
        }
        else
        {
            SpawnInstant(e.prefab);
        }

        if (closeOnPick) Close();
    }

    private void SpawnInstant(GameObject prefab)
    {
        Vector3 pos = new Vector3(0f, groundY, 2f);
        Quaternion rot = Quaternion.identity;
        if (head != null)
        {
            Vector3 f = head.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;
            f.Normalize();
            pos = head.position + f * spawnDistance;
            pos.y = groundY;
            rot = Quaternion.LookRotation(-f);
        }
        Instantiate(prefab, pos, rot);
    }

    // ---------- вкладки, страницы, информация ----------

    private int FindTab(string category)
    {
        if (string.IsNullOrWhiteSpace(category)) return 0;
        string c = category.Trim();
        for (int i = 0; i < tabInfos.Count; i++)
            if (string.Equals(tabInfos[i].name, c, StringComparison.OrdinalIgnoreCase)) return i;

        Debug.LogWarning("[Mainmenu] Нет вкладки \"" + c + "\" - модель попадёт в первую вкладку.");
        return 0;
    }

    private void SelectTab(int index)
    {
        activeTab = Mathf.Clamp(index, 0, tabInfos.Count - 1);
        for (int i = 0; i < tabInfos.Count; i++)
        {
            tabInfos[i].page.gameObject.SetActive(i == activeTab);
            if (tabInfos[i].button != null)
                tabInfos[i].button.normal = i == activeTab ? tabActiveColor : buttonColor;
        }
        infoInit = false;
        UpdatePager();
        ShowInfo(null);
    }

    private void ChangePage(int delta)
    {
        TabInfo tab = tabInfos[activeTab];
        tab.pageIndex = Mathf.Clamp(tab.pageIndex + delta, 0, PageCount(tab) - 1);
        UpdatePager();
    }

    private static int PageCount(TabInfo tab)
    {
        return Mathf.Max(1, Mathf.CeilToInt(tab.items.Count / (float)(Cols * Rows)));
    }

    private void UpdatePager()
    {
        if (tabInfos.Count == 0) return;
        TabInfo tab = tabInfos[activeTab];
        int pages = PageCount(tab);
        tab.pageIndex = Mathf.Clamp(tab.pageIndex, 0, pages - 1);

        foreach (var it in tab.items)
            it.button.rect.gameObject.SetActive(it.page == tab.pageIndex);

        bool multi = pages > 1;
        prevPageButton.rect.gameObject.SetActive(multi);
        nextPageButton.rect.gameObject.SetActive(multi);
        pageLabel.gameObject.SetActive(multi);
        pageLabel.text = (tab.pageIndex + 1) + " / " + pages;
    }

    private void ShowInfo(MenuEntry e)
    {
        if (infoInit && e == shownEntry) return;
        infoInit = true;
        shownEntry = e;

        if (e == null)
        {
            previewImage.sprite = null;
            previewImage.enabled = false;
            nameText.text = "";
            descText.text = defaultInfoText;
            return;
        }

        Sprite pv = e.preview != null ? e.preview : e.icon;
        previewImage.sprite = pv;
        previewImage.enabled = pv != null;
        nameText.text = !string.IsNullOrEmpty(e.title) ? e.title : (e.prefab != null ? e.prefab.name : "");
        descText.text = e.description ?? "";
    }

    // ---------- построение интерфейса ----------

    private void BuildUI()
    {
        font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Segoe UI", "Roboto" }, 48);
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        GameObject go = new GameObject("Mainmenu_Canvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasRect = go.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(W, H);
        canvasRect.pivot = new Vector2(0.5f, 0.5f);
        canvasRect.localScale = Vector3.one * pixelsToMeters;

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;

        // фон: полупрозрачная панель
        panelRect = MakeRect("Panel", canvasRect, new Vector2(0f, PanelCenterY), new Vector2(W, PanelH));
        Image panelImg = panelRect.gameObject.AddComponent<Image>();
        panelImg.color = panelColor;
        ApplyRounded(panelImg, 70);
        panelImg.raycastTarget = false;

        // подложка под сетку моделей
        RectTransform gridBack = MakeRect("GridBack", canvasRect,
            new Vector2(GridLeft + GridW * 0.5f, (GridTop + GridBottom) * 0.5f),
            new Vector2(GridW, GridTop - GridBottom));
        Image gbImg = gridBack.gameObject.AddComponent<Image>();
        gbImg.color = gridBackColor;
        ApplyRounded(gbImg, 40);
        gbImg.raycastTarget = false;

        // вкладки (по категориям каталога) + страницы
        List<string> names = new List<string>();
        foreach (var e in catalog)
        {
            if (e == null || string.IsNullOrWhiteSpace(e.category)) continue;
            string c = e.category.Trim();
            if (!names.Exists(n => string.Equals(n, c, StringComparison.OrdinalIgnoreCase))) names.Add(c);
        }
        if (names.Count == 0) names.Add("Блоки");

        float tabW = Mathf.Min(260f, (GridW - (names.Count - 1) * TabGap) / names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            RectTransform page = MakeRect("Page_" + names[i], canvasRect, Vector2.zero, new Vector2(W, H));
            TabInfo tab = new TabInfo { name = names[i], page = page };
            int idx = i;
            Vector2 pos = new Vector2(GridLeft + tabW * 0.5f + i * (tabW + TabGap), TabY);
            tab.button = CreateButton(names[i], canvasRect, pos, new Vector2(tabW, TabH), 38, () => SelectTab(idx), true);
            tabInfos.Add(tab);
        }

        // листание страниц (видно, только если моделей больше 24 на вкладке)
        float arrowY = GridBottom + 42f;
        float gridCx = GridLeft + GridW * 0.5f;
        prevPageButton = CreateButton("<", canvasRect, new Vector2(gridCx - 130f, arrowY), new Vector2(110f, 70f), 44, () => ChangePage(-1), true);
        nextPageButton = CreateButton(">", canvasRect, new Vector2(gridCx + 130f, arrowY), new Vector2(110f, 70f), 44, () => ChangePage(1), true);
        RectTransform plRt = MakeRect("PageLabel", canvasRect, new Vector2(gridCx, arrowY), new Vector2(160f, 70f));
        pageLabel = MakeLabel(plRt, "1 / 1", 40);

        // справа: светлый квадрат превью, название и описание
        RectTransform previewBack = MakeRect("PreviewBack", canvasRect, new Vector2(InfoX, 240f), new Vector2(540f, 540f));
        Image pbImg = previewBack.gameObject.AddComponent<Image>();
        pbImg.color = previewBackColor;
        ApplyRounded(pbImg, 40);
        pbImg.raycastTarget = false;

        RectTransform pv = MakeRect("Preview", previewBack, Vector2.zero, new Vector2(500f, 500f));
        previewImage = pv.gameObject.AddComponent<Image>();
        previewImage.preserveAspect = true;
        previewImage.raycastTarget = false;

        RectTransform nameRt = MakeRect("Name", canvasRect, new Vector2(InfoX, -90f), new Vector2(540f, 90f));
        nameText = MakeLabel(nameRt, "", 52);
        nameText.fontStyle = FontStyle.Bold;

        RectTransform descRt = MakeRect("Description", canvasRect, new Vector2(InfoX, -245f), new Vector2(540f, 180f));
        descText = MakeLabel(descRt, "", 36, TextAnchor.UpperCenter);

        CreateButton("Закрыть", canvasRect, new Vector2(InfoX, -392f), new Vector2(540f, 76f), 40, Close, true);

        // ручка под панелью - за неё меню перетаскивается
        handleRect = MakeRect("Handle", canvasRect, new Vector2(0f, -505f), new Vector2(700f, 70f));
        handleImage = handleRect.gameObject.AddComponent<Image>();
        handleImage.color = handleColor;
        ApplyRounded(handleImage, 35);
        handleImage.raycastTarget = false;

        // точка-курсор, показывающая, куда попал луч
        RectTransform dot = MakeRect("Cursor", canvasRect, Vector2.zero, new Vector2(34f, 34f));
        cursorDot = dot.gameObject.AddComponent<Image>();
        cursorDot.color = Color.white;
        ApplyRounded(cursorDot, 17);
        cursorDot.raycastTarget = false;
        cursorDot.gameObject.SetActive(false);
    }

    private MenuButton CreateButton(string label, Transform parent, Vector2 pos, Vector2 size,
        int fontSize, Action onClick, bool showLabel)
    {
        RectTransform rt = MakeRect(label, parent, pos, size);
        Image img = rt.gameObject.AddComponent<Image>();
        ApplyRounded(img, Mathf.RoundToInt(Mathf.Min(size.x, size.y) * 0.22f));
        img.color = buttonColor;
        img.raycastTarget = false;
        if (showLabel) MakeLabel(rt, label, fontSize);

        MenuButton b = new MenuButton
        {
            label = label,
            rect = rt,
            image = img,
            onClick = onClick,
            normal = buttonColor
        };
        buttons.Add(b);
        return b;
    }

    private static RectTransform MakeRect(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    private Text MakeLabel(RectTransform parent, string text, int fontSize,
        TextAnchor align = TextAnchor.MiddleCenter)
    {
        GameObject go = new GameObject("Label", typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(8f, 4f);
        rt.offsetMax = new Vector2(-8f, -4f);

        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = fontSize;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;      // длинные названия вкладок сжимаются, а не вылезают
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = fontSize;
        t.color = Color.white;
        t.text = text;
        t.raycastTarget = false;
        return t;
    }

    // ---------- скруглённые спрайты (как в образце) ----------

    private static void ApplyRounded(Image img, int radius)
    {
        img.sprite = GetRoundedSprite(radius);
        img.type = Image.Type.Sliced;
    }

    private static Sprite GetRoundedSprite(int radius)
    {
        radius = Mathf.Max(2, radius);
        if (roundedCache.TryGetValue(radius, out Sprite cached) && cached != null) return cached;

        int s = radius * 2 + 2;
        Color32[] px = new Color32[s * s];
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float cx = Mathf.Clamp(fx, radius, s - radius);
                float cy = Mathf.Clamp(fy, radius, s - radius);
                float dist = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - cy) * (fy - cy));
                float a = Mathf.Clamp01(radius - dist + 0.5f);
                px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.SetPixels32(px);
        tex.Apply();

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        roundedCache[radius] = sp;
        return sp;
    }

#if UNITY_EDITOR
    // ---------- импорт моделей из старого меню (только в редакторе, до удаления старой панели) ----------

    [ContextMenu("Импортировать модели из старого меню")]
    private void ImportFromOldMenu()
    {
        UnityEditor.Undo.RecordObject(this, "Импорт каталога меню");

        ModelSpawner[] all = FindObjectsByType<ModelSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (all.Length == 0)
        {
            Debug.LogWarning("[Mainmenu] Старых кнопок ModelSpawner на сцене не найдено.");
            return;
        }

        // порядок и названия вкладок берём из старого UI.menuTabs
        var ordered = new List<ModelSpawner>();
        var category = new Dictionary<ModelSpawner, string>();

        global::UI oldUi = FindFirstObjectByType<global::UI>(FindObjectsInactive.Include);
        if (oldUi != null)
        {
            var f = typeof(global::UI).GetField("menuTabs",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var tabsList = f != null ? f.GetValue(oldUi) as List<global::UI.MenuTab> : null;
            if (tabsList != null)
            {
                foreach (var tab in tabsList)
                {
                    if (tab.panel == null) continue;
                    string cat = LabelOf(tab.button, tab.panel.name);
                    foreach (var s in tab.panel.GetComponentsInChildren<ModelSpawner>(true))
                    {
                        if (category.ContainsKey(s)) continue;
                        category[s] = cat;
                        ordered.Add(s);
                    }
                }
            }
        }
        foreach (var s in all)
        {
            if (category.ContainsKey(s)) continue;
            category[s] = "Блоки";
            ordered.Add(s);
        }

        int added = 0;
        foreach (var s in ordered)
        {
            GameObject prefab = ReadField(s, "modelPrefab") as GameObject;
            if (prefab == null) continue;

            string cat = category[s];
            bool dup = catalog.Exists(e => e != null && e.prefab == prefab &&
                string.Equals(e.category, cat, StringComparison.OrdinalIgnoreCase));
            if (dup) continue;

            object ghostObj = ReadField(s, "useGhostPlacement");
            PreviewData pd = s.GetComponentInParent<PreviewData>(true);

            Sprite icon = null;
            foreach (var im in s.GetComponentsInChildren<Image>(true))
            {
                if (im.gameObject == s.gameObject || im.sprite == null) continue;
                icon = im.sprite;
                break;
            }
            Sprite preview = pd != null ? pd.previewImage : null;
            if (icon == null) icon = preview;

            catalog.Add(new MenuEntry
            {
                category = cat,
                title = LabelOf(s, prefab.name),
                prefab = prefab,
                icon = icon,
                preview = preview != null ? preview : icon,
                description = pd != null ? pd.description : "",
                useGhostPlacement = ghostObj is bool g ? g : true
            });
            added++;
        }

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[Mainmenu] Импортировано моделей: " + added + ". Проверь список Catalog.");
    }

    private static object ReadField(object o, string name)
    {
        var f = o.GetType().GetField(name,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.Instance);
        return f != null ? f.GetValue(o) : null;
    }

    private static string LabelOf(Component c, string fallback)
    {
        if (c == null) return fallback;
        var tmp = c.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (tmp != null && !string.IsNullOrWhiteSpace(tmp.text)) return tmp.text.Trim();
        var t = c.GetComponentInChildren<Text>(true);
        if (t != null && !string.IsNullOrWhiteSpace(t.text)) return t.text.Trim();
        return fallback;
    }
#endif
}