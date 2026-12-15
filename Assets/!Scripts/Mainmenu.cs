using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

/// <summary>Данные одной модели для меню (заполняет BuildPlacer).</summary>
public class MenuItemData
{
    public string title;
    public string category;
    public Sprite icon;
    public Sprite preview;
    public string description;
    public Action onBuild;
}

/// <summary>
/// Главное меню: вкладки с иконками, превью и описание, кнопка «Строить».
/// - Открытие/закрытие по X на левом контроллере (или X на клавиатуре);
/// - следует за игроком на distance метров, перетаскивается за нижнюю ручку;
/// - правый луч (VRHandRay) наводится на кнопки, нажатие - правый Trigger.
/// Меню строится кодом, EventSystem не нужен.
/// </summary>
public class Mainmenu : MonoBehaviour
{
    public static Mainmenu Instance { get; private set; }

    public bool IsOpen { get; private set; }
    public bool IsPointerOverMenu { get; private set; }
    public bool IsDragging { get; private set; }

    /// <summary>true - X не открывает основное меню (пока выбран объект, X вызывает меню редактирования EditMenu).</summary>
    public bool SuppressOpen { get; set; }

    /// <summary>true - меню открыто, false - закрыто.</summary>
    public event Action<bool> OpenStateChanged;

    [Header("Ссылки")]
    [Tooltip("Объект с VRHandRay (Handside = Right). Если пусто - ищется автоматически.")]
    public VRHandRay rightRay;
    [Tooltip("Голова игрока. Если пусто - Camera.main.")]
    public Transform head;

    [Header("Положение")]
    public float distance = 2f;
    [Tooltip("Смещение центра меню по высоте относительно глаз при открытии (м).")]
    public float startHeightOffset = -0.5f;
    public float minHeightOffset = -1.2f;
    public float maxHeightOffset = 0.4f;
    [Tooltip("Скорость следования за игроком (больше - резче).")]
    public float followSpeed = 12f;

    [Header("Размер и луч")]
    [Tooltip("Меню рисуется на холсте 2400x2000. 0.001 -> 2.4 x 2 м. Хочешь меньше/больше - меняй это число.")]
    public float pixelsToMeters = 0.001f;
    public float maxRayDistance = 15f;

    [Header("Вкладки (имена категорий)")]
    [Tooltip("Добавляй/удаляй названия вкладок. Если список пустой - будет одна вкладка без панели вкладок.")]
    public List<string> tabs = new List<string> { "Блоки" };

    [Header("Цвета")]
    public Color panelColor = new Color(0.07f, 0.09f, 0.13f, 0.95f);
    public Color buttonColor = new Color(0.18f, 0.24f, 0.34f, 1f);
    public Color hoverColor = new Color(0.27f, 0.45f, 0.65f, 1f);
    public Color pressedColor = new Color(0.20f, 0.60f, 0.50f, 1f);
    public Color handleColor = new Color(0.40f, 0.40f, 0.46f, 1f);
    public Color tabActiveColor = new Color(0.25f, 0.38f, 0.56f, 1f);
    public Color selectedColor = new Color(0.30f, 0.55f, 0.45f, 1f);
    public Color buildColor = new Color(0.16f, 0.50f, 0.42f, 1f);
    public Color disabledColor = new Color(0.14f, 0.17f, 0.22f, 1f);
    public Color previewBackColor = new Color(0.04f, 0.05f, 0.08f, 1f);

    [Header("Оформление")]
    public bool catEars = true;
    public Color earColor = new Color(0.07f, 0.09f, 0.13f, 1f);
    public Color earInnerColor = new Color(0.95f, 0.62f, 0.72f, 1f);
    [Tooltip("Расстояние от центра до каждого ушка (в пикселях холста)")]
    public float earSpacing = 240f;
    [Tooltip("Наклон ушек наружу, градусы")]
    public float earTilt = 10f;

    private static readonly Dictionary<int, Sprite> _RoundedCache = new Dictionary<int, Sprite>();
    private static Sprite _EarSprite;

    // ----- раскладка (холст 2400 x 2000, центр в (0,0)) -----
    private const float CanvasWidth = 2400f;
    private const float CanvasHeight = 2000f;
    private const float GridLeft = -1140f;
    private const float GridWidth = 1440f;
    private const float GridTop = 620f;
    private const float IconSize = 200f;
    private const float IconGap = 30f;
    private const int Columns = 6;
    private const int Rows = 5;
    private const float TabY = 740f;
    private const float TabHeight = 110f;
    private const float TabGap = 20f;
    private const float InfoX = 740f;
    private const float TabsRight = InfoX + 380f;

    private class MenuButton
    {
        public string label;
        public RectTransform rect;
        public Image image;
        public Action onClick;
        public Color normal;
        public bool enabled = true;
    }

    private class TabInfo
    {
        public string name;
        public RectTransform page;
        public MenuButton button;
        public int count;
    }

    private class ItemInfo
    {
        public MenuItemData data;
        public MenuButton button;
    }

    private readonly List<MenuButton> _buttons = new List<MenuButton>();
    private readonly List<TabInfo> _tabInfos = new List<TabInfo>();
    private readonly List<ItemInfo> _items = new List<ItemInfo>();
    private ItemInfo _selected;
    private int _activeTab;

    private RectTransform _canvasRect;
    private RectTransform _handleRect;
    private Image _handleImage;
    private Image _cursorDot;
    private Image _previewImage;
    private Text _nameText;
    private Text _descText;
    private MenuButton _buildButton;
    private HelpOverlay _helpOverlay;
    private Font _font;

    private float _yaw;
    private float _heightOffset;
    private float _grabOffsetY;
    private float _grabDistance;
    private bool _prevX;
    private bool _prevTrigger;

    /// <summary>Номер кадра, в котором Trigger был нажат на меню (чтобы ничего лишнего не срабатывало).</summary>
    public int LastMenuClickFrame { get; private set; } = -1;

    // ---------- статические методы графики ----------

    /// <summary>Применяет закруглённую рамку к изображению.</summary>
    public static void ApplyRounded(Image image, int radius)
    {
        image.sprite = GetRoundedSprite(radius);
        image.type = Image.Type.Sliced;
    }

    /// <summary>Генерирует спрайт скруглённого прямоугольника с кэшированием.</summary>
    public static Sprite GetRoundedSprite(int radius)
    {
        radius = Mathf.Max(2, radius);
        if (_RoundedCache.TryGetValue(radius, out Sprite cached) && cached != null)
        {
            return cached;
        }

        int size = radius * 2 + 2;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float fx = x + 0.5f;
                float fy = y + 0.5f;
                float cx = Mathf.Clamp(fx, radius, size - radius);
                float cy = Mathf.Clamp(fy, radius, size - radius);
                float distance = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - cy) * (fy - cy));
                float alpha = Mathf.Clamp01(radius - distance + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        texture.SetPixels32(pixels);
        texture.Apply();

        Sprite sprite = Sprite.Create(
            texture,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(radius, radius, radius, radius));

        _RoundedCache[radius] = sprite;
        return sprite;
    }

    /// <summary>Генерирует спрайт "кошачьего ушка" (треугольник со скруглениями).</summary>
    public static Sprite GetEarSprite()
    {
        if (_EarSprite != null)
        {
            return _EarSprite;
        }

        const int TextureSize = 128;
        const float Radius = 10f;
        Vector2 a = new Vector2(64, 108);
        Vector2 b = new Vector2(20, 20);
        Vector2 c = new Vector2(108, 20);

        Color32[] pixels = new Color32[TextureSize * TextureSize];

        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float distance = SdTriangle(new Vector2(x + 0.5f, y + 0.5f), a, b, c);
                float alpha = Mathf.Clamp01(Radius - distance + 0.5f);
                pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        texture.SetPixels32(pixels);
        texture.Apply();
        _EarSprite = Sprite.Create(texture, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), 100f);
        return _EarSprite;
    }

    /// <summary>Расстояние до треугольника со знаком (отрицательное - внутри).</summary>
    private static float SdTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        Vector2 e0 = b - a;
        Vector2 e1 = c - b;
        Vector2 e2 = a - c;
        Vector2 v0 = p - a;
        Vector2 v1 = p - b;
        Vector2 v2 = p - c;

        Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
        Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
        Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));

        float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
        float d0 = Vector2.Dot(pq0, pq0);
        float d1 = Vector2.Dot(pq1, pq1);
        float d2 = Vector2.Dot(pq2, pq2);

        float s0 = s * (v0.x * e0.y - v0.y * e0.x);
        float s1 = s * (v1.x * e1.y - v1.y * e1.x);
        float s2 = s * (v2.x * e2.y - v2.y * e2.x);

        float dx = Mathf.Min(d0, Mathf.Min(d1, d2));
        float dy = Mathf.Min(s0, Mathf.Min(s1, s2));

        return -Mathf.Sqrt(dx) * (dy >= 0f ? 1f : -1f);
    }

    // ---------- жизненный цикл ----------

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        BuildUI();
        _canvasRect.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (_canvasRect != null)
        {
            Destroy(_canvasRect.gameObject);
        }
    }

    private void Update()
    {
        if (head == null && Camera.main != null)
        {
            head = Camera.main.transform;
        }

        if (rightRay == null)
        {
            FindRightRay();
        }

        if (head == null)
        {
            return;
        }

        if (ReadLeftXDown())
        {
            if (IsOpen)
            {
                Close();
            }
            else if (!SuppressOpen)
            {
                Open();
            }
        }

        if (!IsOpen)
        {
            return;
        }

        UpdatePointer();
    }

    private void LateUpdate()
    {
        if (!IsOpen || head == null)
        {
            return;
        }

        UpdatePlacement(false);
    }

    // ---------- открытие / закрытие ----------

    /// <summary>Переключает состояние меню (открыто / закрыто).</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    /// <summary>Открывает меню перед игроком.</summary>
    public void Open()
    {
        if (IsOpen || head == null)
        {
            return;
        }

        Vector3 forward = head.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.forward;
        }

        _yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        _heightOffset = Mathf.Clamp(startHeightOffset, minHeightOffset, maxHeightOffset);

        _canvasRect.gameObject.SetActive(true);
        IsOpen = true;
        UpdatePlacement(true);
        OpenStateChanged?.Invoke(true);
    }

    /// <summary>Закрывает меню.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        IsDragging = false;
        IsPointerOverMenu = false;

        if (rightRay != null)
        {
            rightRay.ClearLineLength();
        }

        if (_helpOverlay != null) _helpOverlay.Close();
        _canvasRect.gameObject.SetActive(false);
        OpenStateChanged?.Invoke(false);
    }

    // ---------- размещение ----------

    private void UpdatePlacement(bool snap)
    {
        Vector3 headPosition = head.position;
        Vector3 direction = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
        Vector3 target = new Vector3(headPosition.x, headPosition.y + _heightOffset, headPosition.z)
                         + direction * distance;

        if (snap || IsDragging)
        {
            _canvasRect.position = target;
        }
        else
        {
            _canvasRect.position = Vector3.Lerp(
                _canvasRect.position,
                target,
                1f - Mathf.Exp(-followSpeed * Time.deltaTime));
        }

        Vector3 away = _canvasRect.position
                       - new Vector3(headPosition.x, _canvasRect.position.y, headPosition.z);
        if (away.sqrMagnitude > 0.0001f)
        {
            _canvasRect.rotation = Quaternion.LookRotation(away, Vector3.up);
        }
    }

    // ---------- работа луча с меню ----------

    private void UpdatePointer()
    {
        IsPointerOverMenu = false;
        if (_helpOverlay != null) _helpOverlay.ResetHover();

        foreach (MenuButton button in _buttons)
        {
            button.image.color = button.enabled ? button.normal : disabledColor;
        }

        _handleImage.color = handleColor;
        _cursorDot.gameObject.SetActive(false);

        ReadRightTrigger(out bool isHeld, out bool isDown);
        if (rightRay == null)
        {
            IsDragging = false;
            return;
        }

        rightRay.ClearLineLength();
        Ray ray = rightRay.GetPointerRay();

        // Сначала проверяем отдельную плоскость справки справа от меню.
        // Она является дочерней тому же Canvas-корню и движется вместе с меню.
        if (_helpOverlay != null && _helpOverlay.HandleOpenRay(ray, isDown, out float helpHitDistance))
        {
            IsPointerOverMenu = true;
            if (helpHitDistance > 0f)
            {
                rightRay.SetLineLength(helpHitDistance);
            }
            if (isDown) LastMenuClickFrame = Time.frameCount;
            return;
        }

        if (IsDragging)
        {
            if (!isHeld)
            {
                IsDragging = false;
            }
            else
            {
                _handleImage.color = pressedColor;
                IsPointerOverMenu = true;
                rightRay.SetLineLength(_grabDistance);

                Vector3 point = ray.origin + ray.direction * _grabDistance;
                Vector3 flat = new Vector3(
                    point.x - head.position.x,
                    0f,
                    point.z - head.position.z);

                if (flat.sqrMagnitude > 0.04f)
                {
                    _yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                }

                _heightOffset = Mathf.Clamp(
                    point.y + _grabOffsetY - head.position.y,
                    minHeightOffset,
                    maxHeightOffset);
                return;
            }
        }

        Plane plane = new Plane(_canvasRect.forward, _canvasRect.position);
        if (!plane.Raycast(ray, out float distanceToHit) || distanceToHit > maxRayDistance)
        {
            return;
        }

        Vector3 hit = ray.GetPoint(distanceToHit);
        Vector3 local = _canvasRect.InverseTransformPoint(hit);
        if (!_canvasRect.rect.Contains(local))
        {
            return;
        }

        IsPointerOverMenu = true;
        rightRay.SetLineLength(distanceToHit);
        _cursorDot.gameObject.SetActive(true);
        _cursorDot.rectTransform.anchoredPosition = local;

        if (_helpOverlay != null && _helpOverlay.HandlePointer(local, isDown))
        {
            if (isDown) LastMenuClickFrame = Time.frameCount;
            return;
        }

        bool isOverHandle = _handleRect.rect.Contains(_handleRect.InverseTransformPoint(hit));
        MenuButton hovered = null;

        if (!isOverHandle)
        {
            foreach (MenuButton button in _buttons)
            {
                if (!button.rect.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (button.rect.rect.Contains(button.rect.InverseTransformPoint(hit)))
                {
                    hovered = button;
                    break;
                }
            }
        }

        if (isOverHandle)
        {
            _handleImage.color = isHeld ? pressedColor : hoverColor;
        }

        if (hovered != null && hovered.enabled)
        {
            hovered.image.color = isHeld ? pressedColor : hoverColor;
        }

        if (isDown)
        {
            LastMenuClickFrame = Time.frameCount;

            if (isOverHandle)
            {
                IsDragging = true;
                _grabDistance = distanceToHit;
                _grabOffsetY = _canvasRect.position.y - hit.y;
            }
            else if (hovered != null && hovered.enabled)
            {
                Debug.Log("[Mainmenu] нажата кнопка: " + hovered.label);
                hovered.onClick?.Invoke();
            }
        }
    }

    // ---------- ввод ----------

    private bool ReadLeftXDown()
    {
        bool isNow = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out bool isPressed))
        {
            isNow = isPressed;
        }

        bool isDown = isNow && !_prevX;
        _prevX = isNow;

        if (Keyboard.current != null && Keyboard.current.xKey.wasPressedThisFrame)
        {
            isDown = true;
        }

        return isDown;
    }

    private void ReadRightTrigger(out bool isHeld, out bool isDown)
    {
        isHeld = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (device.isValid && device.TryGetFeatureValue(CommonUsages.triggerButton, out bool isPressed))
        {
            isHeld = isPressed;
        }

        isDown = isHeld && !_prevTrigger;
        _prevTrigger = isHeld;
    }

    private void FindRightRay()
    {
        VRHandRay[] rays = FindObjectsByType<VRHandRay>(FindObjectsSortMode.None);
        foreach (VRHandRay ray in rays)
        {
            if (ray.handSide == VRHandRay.HandSide.Right)
            {
                rightRay = ray;
                return;
            }
        }
    }

    // ---------- публичный API ----------

    /// <summary>Добавить модель в меню (вызывает BuildPlacer).</summary>
    public void AddItem(MenuItemData data)
    {
        if (data == null)
        {
            return;
        }

        int tabIndex = FindTab(data.category);
        TabInfo tab = _tabInfos[tabIndex];

        if (tab.count >= Columns * Rows)
        {
            Debug.LogWarning("[Mainmenu] На вкладке \"" + tab.name + "\" уже " + (Columns * Rows)
                + " иконок, \"" + data.title + "\" не поместилась.");
            return;
        }

        int index = tab.count++;
        int column = index % Columns;
        int row = index / Columns;
        Vector2 position = new Vector2(
            GridLeft + IconSize * 0.5f + column * (IconSize + IconGap),
            GridTop - IconSize * 0.5f - row * (IconSize + IconGap));

        ItemInfo info = new ItemInfo { data = data };
        bool noIcon = data.icon == null;

        MenuButton button = CreateButton(
            data.title,
            tab.page,
            position,
            new Vector2(IconSize, IconSize),
            30,
            () => SelectItem(info),
            noIcon);

        if (!noIcon)
        {
            RectTransform iconRect = MakeRect(
                "Icon",
                button.rect,
                Vector2.zero,
                new Vector2(IconSize - 30f, IconSize - 30f));

            Image iconImage = iconRect.gameObject.AddComponent<Image>();
            iconImage.sprite = data.icon;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
        }

        info.button = button;
        _items.Add(info);
    }

    /// <summary>Добавить обычную кнопку. Позиция и размер - в пикселях холста (2400x2000, центр в (0,0)).</summary>
    public void AddButton(string label, Vector2 position, Vector2 size, Action onClick)
    {
        CreateButton(label, _canvasRect, position, size, 40, onClick, true);
    }

    // ---------- вкладки и выбор ----------

    private int FindTab(string category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return 0;
        }

        string trimmed = category.Trim();
        for (int i = 0; i < _tabInfos.Count; i++)
        {
            if (string.Equals(_tabInfos[i].name, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        Debug.LogWarning("[Mainmenu] Нет вкладки \"" + trimmed + "\" - модель попадёт в первую вкладку. "
            + "Проверь список Tabs у Mainmenu и поле Category у модели.");
        return 0;
    }

    private void SelectTab(int index)
    {
        _activeTab = index;
        for (int i = 0; i < _tabInfos.Count; i++)
        {
            _tabInfos[i].page.gameObject.SetActive(i == index);

            if (_tabInfos[i].button != null)
            {
                _tabInfos[i].button.normal = i == index ? tabActiveColor : buttonColor;
            }
        }
    }

    private void SelectItem(ItemInfo info)
    {
        _selected = info;
        foreach (ItemInfo item in _items)
        {
            item.button.normal = item == info ? selectedColor : buttonColor;
        }

        Sprite preview = info.data.preview != null ? info.data.preview : info.data.icon;
        _previewImage.sprite = preview;
        _previewImage.enabled = preview != null;
        _nameText.text = info.data.title;
        _descText.text = info.data.description ?? "";

        _buildButton.enabled = true;
        _buildButton.normal = buildColor;
    }

    private void ClearInfo()
    {
        _selected = null;
        _previewImage.enabled = false;
        _nameText.text = "";
        _descText.text = "Выбери модель слева";
        _buildButton.enabled = false;
        _buildButton.normal = disabledColor;
    }

    private void BuildSelected()
    {
        if (_selected == null)
        {
            return;
        }

        _selected.data.onBuild?.Invoke();
    }

    // ---------- построение интерфейса ----------

    private void BuildUI()
    {
        _font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Segoe UI" }, 48);

        GameObject canvasObject = new GameObject(
            "Mainmenu_Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler));

        _canvasRect = canvasObject.GetComponent<RectTransform>();
        _canvasRect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
        _canvasRect.pivot = new Vector2(0.5f, 0.5f);
        _canvasRect.localScale = Vector3.one * pixelsToMeters;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;

        if (catEars)
        {
            BuildEars();
        }

        BuildPanel();
        BuildTabs();
        BuildInfoPanel();
        BuildBottomControls();
        _helpOverlay = HelpOverlay.Create(_canvasRect, _font, new Vector2(1110f, -730f), new Vector2(1200f, 1780f), 56, panelColor);

        SelectTab(0);
        ClearInfo();
    }

    private void BuildEars()
    {
        const float EarSize = 300f;
        const float PanelTop = 1000f;
        float margin = EarSize * 10f / 128f;
        float baseY = PanelTop - 14f - margin;

        Sprite earSprite = GetEarSprite();

        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? -1f : 1f;

            RectTransform ear = MakeRect(
                i == 0 ? "Ear_L" : "Ear_R",
                _canvasRect,
                Vector2.zero,
                new Vector2(EarSize, EarSize));

            ear.pivot = new Vector2(0.5f, 0f);
            ear.anchoredPosition = new Vector2(sign * earSpacing, baseY);
            ear.localRotation = Quaternion.Euler(0f, 0f, -sign * earTilt);

            Image earImage = ear.gameObject.AddComponent<Image>();
            earImage.sprite = earSprite;
            earImage.color = earColor;
            earImage.raycastTarget = false;

            const float InnerSize = 150f;
            float innerMargin = InnerSize * 10f / 128f;
            float offset = margin + 54f - innerMargin;

            RectTransform inner = MakeRect("Inner", ear, Vector2.zero, new Vector2(InnerSize, InnerSize));
            inner.anchorMin = inner.anchorMax = new Vector2(0.5f, 0f);
            inner.anchoredPosition = new Vector2(0f, offset + InnerSize * 0.5f);

            Image innerImage = inner.gameObject.AddComponent<Image>();
            innerImage.sprite = earSprite;
            innerImage.color = earInnerColor;
            innerImage.raycastTarget = false;
        }
    }

    private void BuildPanel()
    {
        RectTransform panel = MakeRect("Panel", _canvasRect, new Vector2(0, 100), new Vector2(CanvasWidth, 1800));
        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = panelColor;
        ApplyRounded(panelImage, 90);
        panelImage.raycastTarget = false;

        RectTransform title = MakeRect("Title", _canvasRect, new Vector2(0, 900), new Vector2(1800, 120));
        MakeLabel(title, "Выберите блок", 72);
    }

    private void BuildTabs()
    {
        List<string> names = new List<string>();
        foreach (string tab in tabs)
        {
            if (!string.IsNullOrWhiteSpace(tab))
            {
                names.Add(tab.Trim());
            }
        }

        bool showTabBar = names.Count > 0;
        if (!showTabBar)
        {
            names.Add("Все");
        }

        float tabWidth = (TabsRight - GridLeft - (names.Count - 1) * TabGap) / names.Count;

        for (int i = 0; i < names.Count; i++)
        {
            RectTransform page = MakeRect("Page_" + names[i], _canvasRect, Vector2.zero, new Vector2(CanvasWidth, CanvasHeight));
            TabInfo tab = new TabInfo { name = names[i], page = page };

            if (showTabBar)
            {
                int index = i;
                Vector2 position = new Vector2(GridLeft + tabWidth * 0.5f + i * (tabWidth + TabGap), TabY);
                tab.button = CreateButton(
                    names[i],
                    _canvasRect,
                    position,
                    new Vector2(tabWidth, TabHeight),
                    44,
                    () => SelectTab(index),
                    true,
                    true);
            }

            _tabInfos.Add(tab);
        }
    }

    private void BuildInfoPanel()
    {
        RectTransform previewBack = MakeRect("PreviewBack", _canvasRect, new Vector2(InfoX, 350), new Vector2(620, 620));
        Image previewBackImage = previewBack.gameObject.AddComponent<Image>();
        previewBackImage.color = previewBackColor;
        ApplyRounded(previewBackImage, 60);
        previewBackImage.raycastTarget = false;

        RectTransform previewRect = MakeRect("Preview", previewBack, Vector2.zero, new Vector2(580, 580));
        _previewImage = previewRect.gameObject.AddComponent<Image>();
        _previewImage.preserveAspect = true;
        _previewImage.raycastTarget = false;

        RectTransform nameRect = MakeRect("Name", _canvasRect, new Vector2(InfoX, -40), new Vector2(760, 100));
        _nameText = MakeLabel(nameRect, "", 60);
        _nameText.fontStyle = FontStyle.Bold;

        RectTransform descRect = MakeRect("Description", _canvasRect, new Vector2(InfoX, -340), new Vector2(760, 460));
        _descText = MakeLabel(descRect, "", 40, TextAnchor.UpperLeft);
    }

    private void BuildBottomControls()
    {
        _buildButton = CreateButton(
            "Строить",
            _canvasRect,
            new Vector2(InfoX, -560),
            new Vector2(760, 150),
            56,
            BuildSelected,
            true);

        CreateButton(
            "Закрыть",
            _canvasRect,
            new Vector2(-420, -680),
            new Vector2(700, 150),
            56,
            Close,
            true);

        _handleRect = MakeRect("Handle", _canvasRect, new Vector2(0, -900), new Vector2(1000, 140));
        _handleImage = _handleRect.gameObject.AddComponent<Image>();
        _handleImage.color = handleColor;
        ApplyRounded(_handleImage, 70);
        _handleImage.raycastTarget = false;

        RectTransform cursorRect = MakeRect("Cursor", _canvasRect, Vector2.zero, new Vector2(40, 40));
        _cursorDot = cursorRect.gameObject.AddComponent<Image>();
        _cursorDot.color = Color.white;
        ApplyRounded(_cursorDot, 20);
        _cursorDot.raycastTarget = false;
        _cursorDot.gameObject.SetActive(false);
    }

    private MenuButton CreateButton(
        string label,
        Transform parent,
        Vector2 position,
        Vector2 size,
        int fontSize,
        Action onClick,
        bool showLabel,
        bool fitText = false)
    {
        RectTransform rect = MakeRect(label, parent, position, size);

        Image image = rect.gameObject.AddComponent<Image>();
        ApplyRounded(image, Mathf.RoundToInt(Mathf.Min(size.x, size.y) * 0.22f));
        image.color = buttonColor;
        image.raycastTarget = false;

        if (showLabel)
        {
            Text text = MakeLabel(rect, label, fontSize, TextAnchor.MiddleCenter, fitText ? 16f : 0f);
            if (fitText)
            {
                FitLabel(text, fontSize, 22);
            }
        }

        MenuButton button = new MenuButton
        {
            label = label,
            rect = rect,
            image = image,
            onClick = onClick,
            normal = buttonColor
        };

        _buttons.Add(button);
        return button;
    }

    private static RectTransform MakeRect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform));
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    /// <summary>
    /// Подбирает наибольший размер шрифта, при котором самое длинное слово целиком влезает в строку
    /// (перенос идёт только по пробелам, слова не рвутся) и весь текст помещается по высоте.
    /// </summary>
    private static void FitLabel(Text text, int maxSize, int minSize)
    {
        string fullText = text.text;
        if (string.IsNullOrEmpty(fullText))
        {
            return;
        }

        string[] words = fullText.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        float width = text.rectTransform.rect.width;
        float height = text.rectTransform.rect.height;

        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        int bestSize = minSize;
        for (int size = maxSize; size >= minSize; size -= 2)
        {
            text.fontSize = size;

            bool wordsFit = true;
            foreach (string word in words)
            {
                text.text = word;
                if (text.preferredWidth > width)
                {
                    wordsFit = false;
                    break;
                }
            }

            text.text = fullText;

            if (wordsFit && text.preferredHeight <= height)
            {
                bestSize = size;
                break;
            }
        }

        text.fontSize = bestSize;
        text.text = fullText;
        text.verticalOverflow = VerticalWrapMode.Truncate;
    }

    private Text MakeLabel(
        RectTransform parent,
        string text,
        int fontSize,
        TextAnchor alignment = TextAnchor.MiddleCenter,
        float paddingX = 0f)
    {
        GameObject gameObject = new GameObject("Label", typeof(RectTransform));
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(paddingX, 0f);
        rect.offsetMax = new Vector2(-paddingX, 0f);

        Text label = gameObject.AddComponent<Text>();
        label.font = _font;
        label.fontSize = fontSize;
        label.alignment = alignment;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.color = Color.white;
        label.text = text;
        label.raycastTarget = false;
        return label;
    }
}