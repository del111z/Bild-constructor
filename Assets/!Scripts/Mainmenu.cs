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
    /// <summary>Номер модели в BuildPlacer (нужен, чтобы положить модель в МБС). -1 - модель нельзя переносить в МБС.</summary>
    public int modelIndex = -1;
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

    /// <summary>true - игрок тащит иконку модели (Trigger зажат на иконке, луч ушёл с неё), чтобы положить её в МБС.</summary>
    public bool IsDraggingItem { get; private set; }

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
    public Color earColor = new Color(0.07f, 0.09f, 0.13f, 1f);          // как у панели, но без прозрачности
    public Color earInnerColor = new Color(0.95f, 0.62f, 0.72f, 1f);     // розовая серединка
    [Tooltip("Расстояние от центра до каждого ушка (в пикселях холста)")]
    public float earSpacing = 240f;
    [Tooltip("Наклон ушек наружу, градусы")]
    public float earTilt = 10f;

    private static readonly Dictionary<int, Sprite> roundedCache = new Dictionary<int, Sprite>();
    private static Sprite earSprite;

    public static void ApplyRounded(Image img, int radius)
    {
        img.sprite = GetRoundedSprite(radius);
        img.type = Image.Type.Sliced;
    }

    public static Sprite GetRoundedSprite(int radius)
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

    public static Sprite GetEarSprite()
    {
        if (earSprite != null) return earSprite;

        const int N = 128;
        const float rad = 10f;
        Vector2 a = new Vector2(64, 108), b = new Vector2(20, 20), c = new Vector2(108, 20);

        Color32[] px = new Color32[N * N];
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float d = SdTriangle(new Vector2(x + 0.5f, y + 0.5f), a, b, c);
                float al = Mathf.Clamp01(rad - d + 0.5f);
                px[y * N + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(al * 255f));
            }
        }

        Texture2D tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.SetPixels32(px);
        tex.Apply();
        earSprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        return earSprite;
    }

    // расстояние до треугольника со знаком (отрицательное - внутри)
    private static float SdTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
        Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
        Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
        Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
        Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
        float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
        float d0 = Vector2.Dot(pq0, pq0), d1 = Vector2.Dot(pq1, pq1), d2 = Vector2.Dot(pq2, pq2);
        float s0 = s * (v0.x * e0.y - v0.y * e0.x);
        float s1 = s * (v1.x * e1.y - v1.y * e1.x);
        float s2 = s * (v2.x * e2.y - v2.y * e2.x);
        float dx = Mathf.Min(d0, Mathf.Min(d1, d2));
        float dy = Mathf.Min(s0, Mathf.Min(s1, s2));
        return -Mathf.Sqrt(dx) * (dy >= 0f ? 1f : -1f);
    }

    private void BuildEars()
    {
        const float size = 300f;
        const float panelTop = 1000f;
        float margin = size * 10f / 128f;          // пустое поле внутри спрайта
        float baseY = panelTop - 14f - margin;     // основание ушка чуть заходит за рамку

        Sprite sp = GetEarSprite();
        for (int i = 0; i < 2; i++)
        {
            float sgn = i == 0 ? -1f : 1f;

            RectTransform ear = MakeRect(i == 0 ? "Ear_L" : "Ear_R", canvasRect, Vector2.zero, new Vector2(size, size));
            ear.pivot = new Vector2(0.5f, 0f);
            ear.anchoredPosition = new Vector2(sgn * earSpacing, baseY);
            ear.localRotation = Quaternion.Euler(0f, 0f, -sgn * earTilt);
            Image eImg = ear.gameObject.AddComponent<Image>();
            eImg.sprite = sp;
            eImg.color = earColor;
            eImg.raycastTarget = false;

            float innerSize = 150f;
            float innerMargin = innerSize * 10f / 128f;
            float off = margin + 54f - innerMargin;
            RectTransform inner = MakeRect("Inner", ear, Vector2.zero, new Vector2(innerSize, innerSize));
            inner.anchorMin = inner.anchorMax = new Vector2(0.5f, 0f);
            inner.anchoredPosition = new Vector2(0f, off + innerSize * 0.5f);
            Image iImg = inner.gameObject.AddComponent<Image>();
            iImg.sprite = sp;
            iImg.color = earInnerColor;
            iImg.raycastTarget = false;
        }
    }

    // ----- раскладка (холст 2400 x 2000, центр в (0,0)) -----
    private const float W = 2400f;
    private const float H = 2000f;
    private const float GridLeft = -1140f;
    private const float GridW = 1440f;
    private const float GridTop = 620f;
    private const float IconSize = 200f;
    private const float IconGap = 30f;
    private const int Cols = 6;
    private const int Rows = 5;          // 30 иконок на вкладку
    private const float TabY = 740f;
    private const float TabH = 110f;
    private const float TabGap = 20f;
    private const float InfoX = 740f;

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

    private readonly List<MenuButton> buttons = new List<MenuButton>();
    private readonly List<TabInfo> tabInfos = new List<TabInfo>();
    private readonly List<ItemInfo> items = new List<ItemInfo>();
    private ItemInfo selected;
    private int activeTab;

    private RectTransform canvasRect;
    private RectTransform handleRect;
    private Image handleImage;
    private Image cursorDot;
    private Image previewImage;
    private Text nameText;
    private Text descText;
    private MenuButton buildButton;
    private Font font;
    private ItemInfo pressedItem;        // иконка, на которой зажат Trigger
    private SpriteRenderer dragIcon;     // иконка, которая летит за лучом при переносе в МБС

    private float yaw;
    private float heightOffset;
    private float grabOffsetY;
    private float grabDistance;
    private bool prevX;
    private bool prevTrigger;

    /// <summary>Номер кадра, в котором Trigger был нажат на меню (чтобы ничего лишнего не срабатывало).</summary>
    public int LastMenuClickFrame { get; private set; } = -1;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        BuildUI();
        canvasRect.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (canvasRect != null) Destroy(canvasRect.gameObject);
        if (dragIcon != null) Destroy(dragIcon.gameObject);
    }

    private void Update()
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (rightRay == null) FindRightRay();
        if (head == null) return;

        if (ReadLeftXDown())
        {
            if (IsOpen) Close();
            else if (!SuppressOpen) Open();
        }
        if (!IsOpen) return;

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
        UpdatePlacement(true);
        OpenStateChanged?.Invoke(true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        IsDragging = false;
        ResetItemDrag();
        IsPointerOverMenu = false;
        if (rightRay != null) rightRay.ClearLineLength();
        canvasRect.gameObject.SetActive(false);
        OpenStateChanged?.Invoke(false);
    }

    // ---------- размещение ----------

    private void UpdatePlacement(bool snap)
    {
        Vector3 hp = head.position;
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 target = new Vector3(hp.x, hp.y + heightOffset, hp.z) + dir * distance;

        if (snap || IsDragging)
            canvasRect.position = target;
        else
            canvasRect.position = Vector3.Lerp(canvasRect.position, target,
                1f - Mathf.Exp(-followSpeed * Time.deltaTime));

        Vector3 away = canvasRect.position - new Vector3(hp.x, canvasRect.position.y, hp.z);
        if (away.sqrMagnitude > 0.0001f)
            canvasRect.rotation = Quaternion.LookRotation(away, Vector3.up);
    }

    // ---------- работа луча с меню ----------

    private void UpdatePointer()
    {
        IsPointerOverMenu = false;
        foreach (var b in buttons) b.image.color = b.enabled ? b.normal : disabledColor;
        handleImage.color = handleColor;
        cursorDot.gameObject.SetActive(false);

        ReadRightTrigger(out bool held, out bool down);
        if (rightRay == null)
        {
            IsDragging = false;
            return;
        }

        rightRay.ClearLineLength();
        Ray ray = rightRay.GetPointerRay();

        if (IsDragging)
        {
            if (!held)
            {
                IsDragging = false;
            }
            else
            {
                handleImage.color = pressedColor;
                IsPointerOverMenu = true;
                rightRay.SetLineLength(grabDistance);

                Vector3 p = ray.origin + ray.direction * grabDistance;
                Vector3 flat = new Vector3(p.x - head.position.x, 0f, p.z - head.position.z);
                if (flat.sqrMagnitude > 0.04f)
                    yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                heightOffset = Mathf.Clamp(p.y + grabOffsetY - head.position.y,
                    minHeightOffset, maxHeightOffset);
                return;
            }
        }

        // перенос иконки модели в МБС (меню остаётся открытым, пока Trigger зажат)
        if (UpdateItemDrag(ray, held)) return;

        // луч над МБС (окно у левой руки): Trigger принадлежит ему, а не меню позади
        QuickBuildMenu quick = QuickBuildMenu.Instance;
        if (quick != null && quick.RaycastPanel(ray, out _)) return;

        Plane plane = new Plane(canvasRect.forward, canvasRect.position);
        if (!plane.Raycast(ray, out float d) || d > maxRayDistance) return;

        Vector3 hit = ray.GetPoint(d);
        Vector3 local = canvasRect.InverseTransformPoint(hit);
        if (!canvasRect.rect.Contains(local)) return;

        IsPointerOverMenu = true;
        rightRay.SetLineLength(d);
        cursorDot.gameObject.SetActive(true);
        cursorDot.rectTransform.anchoredPosition = local;

        bool overHandle = handleRect.rect.Contains(handleRect.InverseTransformPoint(hit));
        MenuButton hovered = null;
        if (!overHandle)
        {
            foreach (var b in buttons)
            {
                if (!b.rect.gameObject.activeInHierarchy) continue;   // кнопки неактивной вкладки
                if (b.rect.rect.Contains(b.rect.InverseTransformPoint(hit)))
                {
                    hovered = b;
                    break;
                }
            }
        }

        if (overHandle) handleImage.color = held ? pressedColor : hoverColor;
        if (hovered != null && hovered.enabled) hovered.image.color = held ? pressedColor : hoverColor;

        if (down)
        {
            LastMenuClickFrame = Time.frameCount;
            if (overHandle)
            {
                IsDragging = true;
                grabDistance = d;
                grabOffsetY = canvasRect.position.y - hit.y;
            }
            else if (hovered != null && hovered.enabled)
            {
                Debug.Log("[Mainmenu] нажата кнопка: " + hovered.label);
                hovered.onClick?.Invoke();
                pressedItem = FindItem(hovered);     // если это иконка модели, её можно утащить в МБС
            }
        }
    }

    // ---------- перенос иконки в МБС ----------

    private ItemInfo FindItem(MenuButton b)
    {
        foreach (var it in items)
            if (it.button == b) return it;
        return null;
    }

    /// <summary>
    /// Trigger зажат на иконке: пока луч над ней - это обычное нажатие (иконка уже выбрана).
    /// Как только луч ушёл с иконки, начинается перенос; отпустили над МБС - модель ложится в МБС.
    /// В пустом месте ничего не происходит. Возвращает true, если идёт перенос (дальше меню луч не обрабатывает).
    /// </summary>
    private bool UpdateItemDrag(Ray ray, bool held)
    {
        if (pressedItem == null) return false;

        if (!held)
        {
            ItemInfo item = pressedItem;
            bool wasDrag = IsDraggingItem;
            ResetItemDrag();
            if (wasDrag) DropItem(item, ray);
            return false;
        }

        if (!IsDraggingItem)
        {
            if (RayOverRect(ray, pressedItem.button.rect, 30f)) return false;
            IsDraggingItem = true;
        }

        IsPointerOverMenu = true;      // пока тащим, Trigger принадлежит меню (призрак скрыт, выбор блоков не срабатывает)
        ShowDragIcon(ray, pressedItem.data.icon);
        return true;
    }

    private void DropItem(ItemInfo item, Ray ray)
    {
        QuickBuildMenu quick = QuickBuildMenu.Instance;
        if (quick == null || !quick.RaycastPanel(ray, out _)) return;     // отпустили в пустом месте - ничего не происходит
        if (item == null || item.data == null) return;

        if (quick.TryAssign(item.data.modelIndex))
            Close();                                                       // меню закрывается после отпускания курка
    }

    private bool RayOverRect(Ray ray, RectTransform rt, float margin)
    {
        Plane plane = new Plane(canvasRect.forward, canvasRect.position);
        if (!plane.Raycast(ray, out float d) || d > maxRayDistance) return false;

        Vector3 p = rt.InverseTransformPoint(ray.GetPoint(d));
        Rect r = rt.rect;
        r.xMin -= margin;
        r.xMax += margin;
        r.yMin -= margin;
        r.yMax += margin;
        return r.Contains(p);
    }

    private void ShowDragIcon(Ray ray, Sprite icon)
    {
        if (dragIcon == null)
        {
            GameObject go = new GameObject("Mainmenu_DragIcon");
            dragIcon = go.AddComponent<SpriteRenderer>();
        }

        Sprite sp = icon != null ? icon : GetRoundedSprite(40);
        dragIcon.sprite = sp;
        dragIcon.color = icon != null ? Color.white : buttonColor;
        dragIcon.gameObject.SetActive(true);

        // иконка висит на луче; над МБС - прямо на его окне
        float dist = 1.2f;
        QuickBuildMenu quick = QuickBuildMenu.Instance;
        if (quick != null && quick.RaycastPanel(ray, out float qd)) dist = Mathf.Max(0.1f, qd - 0.01f);

        Vector3 pos = ray.origin + ray.direction * dist;
        Transform t = dragIcon.transform;
        t.position = pos;
        if (head != null && (pos - head.position).sqrMagnitude > 1e-4f)
            t.rotation = Quaternion.LookRotation(pos - head.position, Vector3.up);

        float size = Mathf.Max(sp.bounds.size.x, sp.bounds.size.y);
        float target = quick != null && quick.IsOpen ? 0.12f : 0.08f;
        t.localScale = Vector3.one * (size > 0.0001f ? target / size : 1f);
    }

    private void ResetItemDrag()
    {
        pressedItem = null;
        IsDraggingItem = false;
        if (dragIcon != null) dragIcon.gameObject.SetActive(false);
    }

    // ---------- ввод ----------

    private bool ReadLeftXDown()
    {
        bool now = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool b)) now = b;

        bool down = now && !prevX;
        prevX = now;

        if (Keyboard.current != null && Keyboard.current.xKey.wasPressedThisFrame) down = true;
        return down;
    }

    private void ReadRightTrigger(out bool held, out bool down)
    {
        held = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool b)) held = b;

        down = held && !prevTrigger;
        prevTrigger = held;
    }

    private void FindRightRay()
    {
        var rays = FindObjectsByType<VRHandRay>(FindObjectsSortMode.None);
        foreach (var r in rays)
        {
            if (r.handSide == VRHandRay.Handside.Right)
            {
                rightRay = r;
                return;
            }
        }
    }

    // ---------- публичный API ----------

    /// <summary>Добавить модель в меню (вызывает BuildPlacer).</summary>
    public void AddItem(MenuItemData data)
    {
        if (data == null) return;

        int ti = FindTab(data.category);
        TabInfo tab = tabInfos[ti];
        if (tab.count >= Cols * Rows)
        {
            Debug.LogWarning("[Mainmenu] На вкладке \"" + tab.name + "\" уже " + (Cols * Rows)
                + " иконок, \"" + data.title + "\" не поместилась.");
            return;
        }

        int n = tab.count++;
        int col = n % Cols;
        int row = n / Cols;
        Vector2 pos = new Vector2(
            GridLeft + IconSize * 0.5f + col * (IconSize + IconGap),
            GridTop - IconSize * 0.5f - row * (IconSize + IconGap));

        ItemInfo info = new ItemInfo { data = data };
        bool noIcon = data.icon == null;
        MenuButton b = CreateButton(data.title, tab.page, pos, new Vector2(IconSize, IconSize),
            30, () => SelectItem(info), noIcon);

        if (!noIcon)
        {
            RectTransform ic = MakeRect("Icon", b.rect, Vector2.zero,
                new Vector2(IconSize - 30f, IconSize - 30f));
            Image im = ic.gameObject.AddComponent<Image>();
            im.sprite = data.icon;
            im.preserveAspect = true;
            im.raycastTarget = false;
        }

        info.button = b;
        items.Add(info);
    }

    /// <summary>Добавить обычную кнопку. Позиция и размер - в пикселях холста (2400x2000, центр в (0,0)).</summary>
    public void AddButton(string label, Vector2 pos, Vector2 size, Action onClick)
    {
        CreateButton(label, canvasRect, pos, size, 40, onClick, true);
    }

    // ---------- вкладки и выбор ----------

    private int FindTab(string category)
    {
        if (string.IsNullOrWhiteSpace(category)) return 0;
        string c = category.Trim();
        for (int i = 0; i < tabInfos.Count; i++)
            if (string.Equals(tabInfos[i].name, c, StringComparison.OrdinalIgnoreCase)) return i;

        Debug.LogWarning("[Mainmenu] Нет вкладки \"" + c + "\" - модель попадёт в первую вкладку. "
            + "Проверь список Tabs у Mainmenu и поле Category у модели.");
        return 0;
    }

    private void SelectTab(int index)
    {
        activeTab = index;
        for (int i = 0; i < tabInfos.Count; i++)
        {
            tabInfos[i].page.gameObject.SetActive(i == index);
            if (tabInfos[i].button != null)
                tabInfos[i].button.normal = i == index ? tabActiveColor : buttonColor;
        }
    }

    private void SelectItem(ItemInfo info)
    {
        selected = info;
        foreach (var it in items)
            it.button.normal = it == info ? selectedColor : buttonColor;

        Sprite pv = info.data.preview != null ? info.data.preview : info.data.icon;
        previewImage.sprite = pv;
        previewImage.enabled = pv != null;
        nameText.text = info.data.title;
        descText.text = info.data.description ?? "";

        buildButton.enabled = true;
        buildButton.normal = buildColor;
    }

    private void ClearInfo()
    {
        selected = null;
        previewImage.enabled = false;
        nameText.text = "";
        descText.text = "Выбери модель слева";
        buildButton.enabled = false;
        buildButton.normal = disabledColor;
    }

    private void BuildSelected()
    {
        if (selected == null) return;
        selected.data.onBuild?.Invoke();
    }

    // ---------- построение интерфейса ----------

    private void BuildUI()
    {
        font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Segoe UI" }, 48);

        GameObject go = new GameObject("Mainmenu_Canvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasRect = go.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(W, H);
        canvasRect.pivot = new Vector2(0.5f, 0.5f);
        canvasRect.localScale = Vector3.one * pixelsToMeters;

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        if (catEars) BuildEars();
        // фон
        RectTransform panel = MakeRect("Panel", canvasRect, new Vector2(0, 100), new Vector2(W, 1800));
        Image panelImg = panel.gameObject.AddComponent<Image>();
        panelImg.color = panelColor;
        ApplyRounded(panelImg, 90);
        panelImg.raycastTarget = false;

        // заголовок
        RectTransform title = MakeRect("Title", canvasRect, new Vector2(0, 900), new Vector2(1800, 120));
        MakeLabel(title, "Выберите блок", 72);

        // вкладки + страницы
        List<string> names = new List<string>();
        foreach (var t in tabs)
            if (!string.IsNullOrWhiteSpace(t)) names.Add(t.Trim());
        bool showTabBar = names.Count > 0;
        if (!showTabBar) names.Add("Все");

        float tabW = Mathf.Min(360f, (GridW - (names.Count - 1) * TabGap) / names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            RectTransform page = MakeRect("Page_" + names[i], canvasRect, Vector2.zero, new Vector2(W, H));
            TabInfo tab = new TabInfo { name = names[i], page = page };
            if (showTabBar)
            {
                int idx = i;
                Vector2 pos = new Vector2(GridLeft + tabW * 0.5f + i * (tabW + TabGap), TabY);
                tab.button = CreateButton(names[i], canvasRect, pos, new Vector2(tabW, TabH), 44,
                    () => SelectTab(idx), true);
            }
            tabInfos.Add(tab);
        }

        // панель справа: превью, название, описание
        RectTransform previewBack = MakeRect("PreviewBack", canvasRect, new Vector2(InfoX, 440), new Vector2(680, 680));
        Image pbImg = previewBack.gameObject.AddComponent<Image>();
        pbImg.color = previewBackColor;
        ApplyRounded(pbImg, 60);
        pbImg.raycastTarget = false;

        RectTransform pv = MakeRect("Preview", previewBack, Vector2.zero, new Vector2(640, 640));
        previewImage = pv.gameObject.AddComponent<Image>();
        previewImage.preserveAspect = true;
        previewImage.raycastTarget = false;

        RectTransform nameRt = MakeRect("Name", canvasRect, new Vector2(InfoX, 20), new Vector2(760, 100));
        nameText = MakeLabel(nameRt, "", 60);
        nameText.fontStyle = FontStyle.Bold;

        RectTransform descRt = MakeRect("Description", canvasRect, new Vector2(InfoX, -290), new Vector2(760, 480));
        descText = MakeLabel(descRt, "", 40, TextAnchor.UpperLeft);

        // кнопки внизу
        buildButton = CreateButton("Строить", canvasRect, new Vector2(InfoX, -680), new Vector2(760, 150), 56,
            BuildSelected, true);
        CreateButton("Закрыть", canvasRect, new Vector2(-420, -680), new Vector2(700, 150), 56, Close, true);

        // ручка внизу
        handleRect = MakeRect("Handle", canvasRect, new Vector2(0, -900), new Vector2(1000, 140));
        handleImage = handleRect.gameObject.AddComponent<Image>();
        handleImage.color = handleColor;
        ApplyRounded(handleImage, 70);
        handleImage.raycastTarget = false;

        // точка-курсор, показывающая, куда попал луч
        RectTransform dot = MakeRect("Cursor", canvasRect, Vector2.zero, new Vector2(40, 40));
        cursorDot = dot.gameObject.AddComponent<Image>();
        cursorDot.color = Color.white;
        ApplyRounded(cursorDot, 20);
        cursorDot.raycastTarget = false;
        cursorDot.gameObject.SetActive(false);

        SelectTab(0);
        ClearInfo();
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
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = fontSize;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.color = Color.white;
        t.text = text;
        t.raycastTarget = false;
        return t;
    }
}