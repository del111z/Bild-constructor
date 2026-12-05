using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

[Serializable]
public class EditMaterialOption
{
    public string name = "Материал";
    public Material material;
}

[Serializable]
public class EditColorOption
{
    public string name = "Цвет";
    public Color color = Color.white;
}

/// <summary>
/// Этап 8: дополнительное меню редактирования (ДМ).
/// - открывается по X (левый контроллер), когда на сцене выбран объект; повторный X закрывает;
/// - размеры (кнопки -/+ и ввод точного значения), галочки копирования, "Отразить", "Переместить", "Применить ко всем";
/// - вкладки: похожие модели / материалы / цвета;
/// - поведение как у основного меню: следует за игроком, перетаскивается за ручку снизу, правый луч + Trigger.
/// Меню строится кодом, EventSystem не нужен.
/// </summary>
public class EditMenu : MonoBehaviour
{
    public static EditMenu Instance { get; private set; }

    public bool IsOpen { get; private set; }
    public bool IsPointerOverMenu { get; private set; }
    public bool IsDragging { get; private set; }
    public int LastMenuClickFrame { get; private set; } = -1;

    [Header("Ссылки (если пусто - найдутся сами)")]
    public VRHandRay rightRay;
    public Transform head;
    public Blockselector selector;
    public BuildPlacer placer;

    [Header("Положение")]
    public float distance = 2f;
    public float startHeightOffset = -0.3f;
    public float minHeightOffset = -1.2f;
    public float maxHeightOffset = 0.4f;
    public float followSpeed = 12f;

    [Header("Размер меню и луч")]
    [Tooltip("Холст 1870x1380. 0.001 -> 1.87 x 1.38 м.")]
    public float pixelsToMeters = 0.001f;
    public float maxRayDistance = 15f;

    [Header("Размеры блока")]
    public float sizeStep = 0.2f;
    public float minSize = 0.1f;

    [Header("Материалы (вкладка \"Материалы\")")]
    public List<EditMaterialOption> materials = new List<EditMaterialOption>();

    [Header("Цвета (вкладка \"Цвета\")")]
    public List<EditColorOption> colors = new List<EditColorOption>
    {
        new EditColorOption { name = "Белый",       color = new Color(0.95f, 0.95f, 0.95f) },
        new EditColorOption { name = "Светло-серый",color = new Color(0.75f, 0.75f, 0.77f) },
        new EditColorOption { name = "Серый",       color = new Color(0.45f, 0.45f, 0.48f) },
        new EditColorOption { name = "Чёрный",      color = new Color(0.10f, 0.10f, 0.12f) },
        new EditColorOption { name = "Бежевый",     color = new Color(0.86f, 0.78f, 0.62f) },
        new EditColorOption { name = "Коричневый",  color = new Color(0.45f, 0.29f, 0.18f) },
        new EditColorOption { name = "Кирпичный",   color = new Color(0.65f, 0.28f, 0.22f) },
        new EditColorOption { name = "Красный",     color = new Color(0.85f, 0.15f, 0.15f) },
        new EditColorOption { name = "Оранжевый",   color = new Color(0.95f, 0.55f, 0.12f) },
        new EditColorOption { name = "Жёлтый",      color = new Color(0.95f, 0.85f, 0.20f) },
        new EditColorOption { name = "Зелёный",     color = new Color(0.25f, 0.65f, 0.30f) },
        new EditColorOption { name = "Голубой",     color = new Color(0.45f, 0.75f, 0.90f) },
        new EditColorOption { name = "Синий",       color = new Color(0.18f, 0.32f, 0.75f) },
        new EditColorOption { name = "Фиолетовый",  color = new Color(0.50f, 0.28f, 0.70f) },
        new EditColorOption { name = "Розовый",     color = new Color(0.95f, 0.60f, 0.72f) },
    };

    [Header("Цвета интерфейса (как у основного меню)")]
    public Color panelColor = new Color(0.07f, 0.09f, 0.13f, 0.95f);
    public Color buttonColor = new Color(0.18f, 0.24f, 0.34f, 1f);
    public Color hoverColor = new Color(0.27f, 0.45f, 0.65f, 1f);
    public Color pressedColor = new Color(0.20f, 0.60f, 0.50f, 1f);
    public Color handleColor = new Color(0.40f, 0.40f, 0.46f, 1f);
    public Color tabActiveColor = new Color(0.25f, 0.38f, 0.56f, 1f);
    public Color selectedColor = new Color(0.30f, 0.55f, 0.45f, 1f);
    public Color actionColor = new Color(0.16f, 0.50f, 0.42f, 1f);
    public Color previewBackColor = new Color(0.04f, 0.05f, 0.08f, 1f);
    public Color modalColor = new Color(0.05f, 0.07f, 0.10f, 0.99f);

    [Header("Кошачьи ушки")]
    public bool catEars = true;
    public Color earColor = new Color(0.07f, 0.09f, 0.13f, 1f);
    public Color earInnerColor = new Color(0.95f, 0.62f, 0.72f, 1f);
    public float earSpacing = 180f;
    public float earTilt = 10f;

    // ----- раскладка (холст 1870 x 1380, центр в (0,0)) -----
    // Расположение элементов взято из constructor.canvas, группа "!Обновлённое доп.меню".
    // Координаты в SchemePos/SchemeSize - это координаты узлов из canvas, K - во сколько раз они увеличены в пикселях.
    private const float W = 1870f;
    private const float H = 1380f;
    private const float K = 3f;
    private const float GroupX = 945f, GroupY = 1180f, GroupW = 621f;
    private const float PanelTop = 690f;        // верх панели (внутри него полоска с названием и "Закрыть")
    private const float PanelBottom = -540f;
    private const float ContentTop = 590f;      // здесь начинается область схемы
    private const float Gap = 3f;               // отступ с каждой стороны элемента схемы
    private const int GridCols = 10;
    private const int GridMax = 20;
    private const float CellSize = 130f;
    private const float CellStep = 150f;

    private static Vector2 SchemePos(float x, float y, float w, float h)
    {
        return new Vector2((x + w * 0.5f - GroupX - GroupW * 0.5f) * K,
                           ContentTop - (y + h * 0.5f - GroupY) * K);
    }

    private static Vector2 SchemeSize(float w, float h)
    {
        return new Vector2((w - 2f * Gap) * K, (h - 2f * Gap) * K);
    }

    // порядок переключения кнопкой "Привязка": верх, низ, справа, слева, центр
    private static readonly EditAnchor[] AnchorOrder =
    {
        EditAnchor.TopCenter, EditAnchor.BottomCenter, EditAnchor.RightCenter, EditAnchor.LeftCenter, EditAnchor.Center
    };

    private static readonly string[] AxisNames = { "Ширина", "Высота", "Длина" };
    private static readonly string[] CategoryNames = { "Похожие модели", "Материалы", "Цвета" };

    private class MenuButton
    {
        public string label;
        public RectTransform rect;
        public Image image;
        public Text text;
        public Action onClick;
        public Color normal;
        public bool tint;          // кнопка-образец цвета: при наведении просто светлеет
    }

    private readonly List<MenuButton> buttons = new List<MenuButton>();
    private readonly List<MenuButton> gridButtons = new List<MenuButton>();
    private readonly MenuButton[] sizeButtons = new MenuButton[3];
    private readonly MenuButton[] categoryButtons = new MenuButton[3];
    private MenuButton mirrorButton, applyAllButton, anchorButton, moveButton;
    private readonly MenuButton[] tileButtons = new MenuButton[3];
    private readonly RectTransform[] tileMarks = new RectTransform[3];

    private RectTransform canvasRect, handleRect, gridRoot, modalRoot;
    private Image handleImage, cursorDot;
    private Text titleText, statusText, emptyText, numpadTitle, numpadDisplay;
    private Font font;

    private int activeCategory;
    private int numpadAxis;
    private string numpadBuffer = "";
    private float statusUntil;
    private Vector3 lastShownSize = new Vector3(-1f, -1f, -1f);

    private float yaw, heightOffset, grabOffsetY, grabDistance;
    private bool prevX, prevTrigger;
    private bool subscribed;

    private PlacedBlock Current { get { return selector != null ? selector.Selected : null; } }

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
        canvasRect.gameObject.SetActive(false);
    }

    private void Start()
    {
        ResolveRefs();
    }

    private void OnDestroy()
    {
        if (selector != null && subscribed) selector.SelectionChanged -= OnSelectionChanged;
        if (Mainmenu.Instance != null) Mainmenu.Instance.SuppressOpen = false;
        if (Instance == this) Instance = null;
        if (canvasRect != null) Destroy(canvasRect.gameObject);
    }

    private void ResolveRefs()
    {
        if (selector == null) selector = FindFirstObjectByType<Blockselector>();
        if (placer == null) placer = FindFirstObjectByType<BuildPlacer>();
        if (selector != null && !subscribed)
        {
            selector.SelectionChanged += OnSelectionChanged;
            subscribed = true;
        }
    }

    private void Update()
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (rightRay == null) FindRightRay();
        if (selector == null || placer == null || !subscribed) ResolveRefs();
        if (head == null) return;

        if (ReadLeftXDown())
        {
            if (IsOpen) Close();
            else if (Current != null) Open();
        }
        if (!IsOpen) return;

        if (Current == null)
        {
            Close();
            return;
        }

        if (statusUntil > 0f && Time.time > statusUntil)
        {
            statusUntil = 0f;
            statusText.text = "";
        }

        UpdatePointer();
        RefreshSizeLabels(false);
    }

    private void LateUpdate()
    {
        if (!IsOpen || head == null) return;
        UpdatePlacement(false);
    }

    // ---------- выбор объекта ----------

    private void OnSelectionChanged(PlacedBlock block)
    {
        Mainmenu mm = Mainmenu.Instance;
        if (mm != null)
        {
            mm.SuppressOpen = block != null;          // пока объект выбран, X вызывает ДМ, а не основное меню
            if (block != null && mm.IsOpen) mm.Close();   // чтобы меню не конфликтовали
        }

        if (block == null)
        {
            Close();
            return;
        }
        if (IsOpen) RefreshAll();
    }

    // ---------- открытие / закрытие ----------

    public void Open()
    {
        if (IsOpen || head == null || Current == null) return;

        Vector3 f = head.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;
        yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        heightOffset = Mathf.Clamp(startHeightOffset, minHeightOffset, maxHeightOffset);

        canvasRect.gameObject.SetActive(true);
        IsOpen = true;
        RefreshAll();
        UpdatePlacement(true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        IsDragging = false;
        IsPointerOverMenu = false;
        modalRoot.gameObject.SetActive(false);
        if (rightRay != null) rightRay.ClearLineLength();
        canvasRect.gameObject.SetActive(false);
    }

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

    // ---------- луч ----------

    private void UpdatePointer()
    {
        IsPointerOverMenu = false;
        foreach (var b in buttons) b.image.color = b.normal;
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

        Plane plane = new Plane(canvasRect.forward, canvasRect.position);
        if (!plane.Raycast(ray, out float d) || d > maxRayDistance) return;

        Vector3 hit = ray.GetPoint(d);
        Vector3 local = canvasRect.InverseTransformPoint(hit);
        if (!canvasRect.rect.Contains(local)) return;

        IsPointerOverMenu = true;
        rightRay.SetLineLength(d);
        cursorDot.gameObject.SetActive(true);
        cursorDot.rectTransform.anchoredPosition = local;

        bool modal = modalRoot.gameObject.activeSelf;
        bool overHandle = handleRect.rect.Contains(handleRect.InverseTransformPoint(hit));
        MenuButton hovered = null;
        if (!overHandle)
        {
            foreach (var b in buttons)
            {
                if (!b.rect.gameObject.activeInHierarchy) continue;
                if (modal && !b.rect.IsChildOf(modalRoot)) continue;   // пока открыта цифровая панель, остальное не нажимается
                if (b.rect.rect.Contains(b.rect.InverseTransformPoint(hit)))
                {
                    hovered = b;
                    break;
                }
            }
        }

        if (overHandle) handleImage.color = held ? pressedColor : hoverColor;
        if (hovered != null)
        {
            if (hovered.tint) hovered.image.color = Color.Lerp(hovered.normal, Color.white, held ? 0.5f : 0.25f);
            else hovered.image.color = held ? pressedColor : hoverColor;
        }

        if (down)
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
                Debug.Log("[EditMenu] нажата кнопка: " + hovered.label);
                hovered.onClick?.Invoke();
            }
        }
    }

    // ---------- обновление содержимого ----------

    private void RefreshAll()
    {
        PlacedBlock b = Current;
        if (b == null) return;
        b.EnsureInit();
        CloseNumpad();

        string modelName = b.name;
        if (placer != null && placer.models != null && b.modelIndex >= 0 && b.modelIndex < placer.models.Length)
            modelName = placer.models[b.modelIndex].displayName;
        titleText.text = "Редактирование: " + modelName;

        RefreshSizeLabels(true);
        RefreshToggles();
        SetCategory(activeCategory);
    }

    private void RefreshToggles()
    {
        PlacedBlock b = Current;
        if (b == null) return;
        mirrorButton.normal = b.mirrored ? selectedColor : buttonColor;
        anchorButton.text.text = "Привязка: " + AnchorName(b.anchor);
        for (int i = 0; i < 3; i++)
        {
            bool on = b.GetTile(i);
            tileButtons[i].normal = on ? selectedColor : buttonColor;
            tileMarks[i].gameObject.SetActive(on);
        }
    }

    private void RefreshSizeLabels(bool force)
    {
        PlacedBlock b = Current;
        if (b == null) return;
        Vector3 s = b.GetSize();
        if (!force && (s - lastShownSize).sqrMagnitude < 1e-8f) return;
        lastShownSize = s;
        Vector3Int cnt = b.GetCounts();
        for (int i = 0; i < 3; i++)
        {
            string label = AxisNames[i] + ": " + s[i].ToString("0.00", CultureInfo.InvariantCulture) + " м";
            if (cnt[i] > 1) label += "  x" + cnt[i];       // сколько копий набрано по этой оси
            sizeButtons[i].text.text = label;
        }
    }

    private static string AnchorName(EditAnchor a)
    {
        switch (a)
        {
            case EditAnchor.Center: return "центр";
            case EditAnchor.TopCenter: return "верх";
            case EditAnchor.RightCenter: return "справа";
            case EditAnchor.LeftCenter: return "слева";
            default: return "низ";
        }
    }

    private void ShowStatus(string msg)
    {
        statusText.text = msg;
        statusUntil = Time.time + 3f;
    }

    // ---------- действия ----------

    private void AdjustSize(int axis, float delta)
    {
        PlacedBlock b = Current;
        if (b == null) return;

        Vector3 cur = b.GetSize();
        // если упёрлись в предел растягивания, размер может "прилипнуть" - тогда пробуем шаг побольше
        for (int k = 1; k <= 6; k++)
        {
            Vector3 s = cur;
            s[axis] = Mathf.Clamp(Mathf.Round((cur[axis] + delta * k) * 1000f) / 1000f, minSize, PlacedBlock.MaxSize);
            if (!ApplySize(s)) return;
            if (Mathf.Abs(b.GetSize()[axis] - cur[axis]) > 0.0005f) return;
        }
    }

    private void ReportResize(ResizeResult r)
    {
        if (r == ResizeResult.TooBig) ShowStatus("Максимальный размер - " + PlacedBlock.MaxSize.ToString("0") + " м по каждой стороне");
        else if (r == ResizeResult.Blocked) ShowStatus("Мешает объект рядом - увеличить нельзя");
    }

    /// <summary>Ручки растягивания сообщают сюда результат, чтобы меню показало причину отказа.</summary>
    public void ReportExternalResize(ResizeResult r)
    {
        if (IsOpen) ReportResize(r);
    }

    /// <summary>Применяет размер к выбранному блоку. false - размер не изменён (больше максимума или мешают соседи).</summary>
    private bool ApplySize(Vector3 s)
    {
        PlacedBlock b = Current;
        if (b == null) return false;
        ResizeResult r = b.SetSize(s);
        ReportResize(r);
        if (r == ResizeResult.Ok && selector != null) selector.RebuildOutline();
        RefreshSizeLabels(true);
        return r == ResizeResult.Ok;
    }

    private void ToggleMirror()
    {
        PlacedBlock b = Current;
        if (b == null) return;
        b.ToggleMirrored();
        if (selector != null) selector.RebuildOutline();
        RefreshToggles();
    }

    private void CycleAnchor()
    {
        PlacedBlock b = Current;
        if (b == null) return;
        int i = Array.IndexOf(AnchorOrder, b.anchor);
        b.anchor = AnchorOrder[(i + 1) % AnchorOrder.Length];
        RefreshToggles();
    }

    private void ToggleTile(int axis)
    {
        PlacedBlock b = Current;
        if (b == null) return;
        ResizeResult r = b.SetTile(axis, !b.GetTile(axis));
        ReportResize(r);
        if (r == ResizeResult.Ok && selector != null) selector.RebuildOutline();
        RefreshSizeLabels(true);
        RefreshToggles();
    }

    private void MoveSelected()
    {
        PlacedBlock b = Current;
        if (b == null || placer == null) return;
        placer.BeginMove(b);        // блок станет призраком на конце луча, настройки сохранятся
        Close();
    }

    private void ApplyToAll()
    {
        PlacedBlock src = Current;
        if (src == null) return;
        int count = 0;
        foreach (PlacedBlock p in FindObjectsByType<PlacedBlock>(FindObjectsSortMode.None))
        {
            if (p == src || p.modelIndex != src.modelIndex) continue;
            p.CopyEditFrom(src);
            count++;
        }
        ShowStatus(count == 0 ? "Других таких объектов на сцене нет" : "Применено к объектам: " + count);
    }

    private void ReplaceWith(int index)
    {
        PlacedBlock old = Current;
        if (old == null || placer == null || index == old.modelIndex) return;

        old.EnsureInit();
        Vector3 oldBottom = old.transform.TransformPoint(old.AnchorLocal(EditAnchor.BottomCenter));
        Quaternion rot = Quaternion.Euler(0f, old.transform.eulerAngles.y, 0f);
        bool mir = old.mirrored;

        PlacedBlock nb = placer.SpawnBlock(index, old.transform.position, rot);
        if (nb == null)
        {
            ShowStatus("У этой модели не назначен prefab");
            return;
        }

        nb.EnsureInit();
        if (mir) nb.SetMirrored(true);
        Vector3 newBottom = nb.transform.TransformPoint(nb.AnchorLocal(EditAnchor.BottomCenter));
        nb.transform.position += oldBottom - newBottom;   // низ нового объекта встаёт туда же, где был низ старого

        Destroy(old.gameObject);
        selector.Select(nb);                               // вызовет OnSelectionChanged -> меню обновится
    }

    private void SelectMaterial(int index, Material m)
    {
        PlacedBlock b = Current;
        if (b == null) return;
        b.SetMaterial(m, index);
        RebuildGrid();
    }

    private void SelectColor(int index)
    {
        PlacedBlock b = Current;
        if (b == null) return;
        if (index < 0) b.ClearColor();
        else b.SetColor(colors[index].color, index);
        RebuildGrid();
    }

    // ---------- вкладки и список ----------

    private void SetCategory(int index)
    {
        activeCategory = Mathf.Clamp(index, 0, 2);
        for (int i = 0; i < categoryButtons.Length; i++)
            categoryButtons[i].normal = i == activeCategory ? tabActiveColor : buttonColor;
        RebuildGrid();
    }

    private void RebuildGrid()
    {
        foreach (var gb in gridButtons) buttons.Remove(gb);
        gridButtons.Clear();
        for (int i = gridRoot.childCount - 1; i >= 0; i--) Destroy(gridRoot.GetChild(i).gameObject);
        emptyText.text = "";

        PlacedBlock b = Current;
        if (b == null) return;

        if (activeCategory == 0) BuildSimilarGrid(b);
        else if (activeCategory == 1) BuildMaterialGrid(b);
        else BuildColorGrid(b);
    }

    private MenuButton AddGridButton(int n, string label, Sprite icon, Action onClick)
    {
        if (n >= GridMax)
        {
            Debug.LogWarning("[EditMenu] В списке больше " + GridMax + " элементов, \"" + label + "\" не поместился.");
            return null;
        }
        int col = n % GridCols;
        int row = n / GridCols;
        // область списка - узел "Доступные похожие модели\\материалы\\цвета" из canvas
        Vector2 gc = SchemePos(965f, 1434f, 580f, 100f);
        float gridTop = gc.y + 100f * K * 0.5f;
        Vector2 pos = new Vector2(gc.x - CellStep * GridCols * 0.5f + CellStep * 0.5f + col * CellStep,
                                  gridTop - 4f - CellSize * 0.5f - row * CellStep);

        MenuButton btn = CreateButton(label, gridRoot, pos, new Vector2(CellSize, CellSize), 26, onClick, icon == null);
        if (icon != null)
        {
            RectTransform ic = MakeRect("Icon", btn.rect, Vector2.zero, new Vector2(CellSize - 20f, CellSize - 20f));
            Image im = ic.gameObject.AddComponent<Image>();
            im.sprite = icon;
            im.preserveAspect = true;
            im.raycastTarget = false;
        }
        gridButtons.Add(btn);
        return btn;
    }

    private void BuildSimilarGrid(PlacedBlock b)
    {
        if (placer == null || placer.models == null || b.modelIndex < 0 || b.modelIndex >= placer.models.Length)
        {
            emptyText.text = "Для этого объекта неизвестна модель";
            return;
        }

        string group = placer.GroupOf(b.modelIndex);
        int n = 0;
        int found = 0;
        for (int i = 0; i < placer.models.Length; i++)
        {
            if (placer.GroupOf(i) != group) continue;
            found++;
            int idx = i;
            BuildPlacer.ModelEntry m = placer.models[i];
            MenuButton btn = AddGridButton(n, m.displayName, m.icon, () => ReplaceWith(idx));
            if (btn == null) continue;
            n++;
            if (idx == b.modelIndex) btn.normal = selectedColor;
        }
        if (found <= 1)
            emptyText.text = "Похожих моделей нет. Задай одинаковую Similar Group (или Category) у моделей в BuildPlacer.";
    }

    private void BuildMaterialGrid(PlacedBlock b)
    {
        int n = 0;
        MenuButton none = AddGridButton(n++, "Исходный", null, () => SelectMaterial(-1, null));
        if (none != null && b.materialIndex < 0) none.normal = selectedColor;

        for (int i = 0; i < materials.Count; i++)
        {
            int idx = i;
            EditMaterialOption mo = materials[i];
            if (mo == null || mo.material == null) continue;
            MenuButton btn = AddGridButton(n, mo.name, null, () => SelectMaterial(idx, mo.material));
            if (btn == null) continue;
            n++;
            if (b.materialIndex == idx) btn.normal = selectedColor;
        }
        if (materials.Count == 0)
            emptyText.text = "Список материалов пуст. Добавь материалы в поле Materials у EditMenu.";
    }

    private void BuildColorGrid(PlacedBlock b)
    {
        int n = 0;
        MenuButton none = AddGridButton(n++, "Исходный", null, () => SelectColor(-1));
        if (none != null && b.colorIndex < 0) none.normal = selectedColor;

        for (int i = 0; i < colors.Count; i++)
        {
            int idx = i;
            MenuButton btn = AddGridButton(n, colors[i].name, null, () => SelectColor(idx));
            if (btn == null) continue;
            n++;
            btn.normal = colors[i].color;
            btn.tint = true;
            if (btn.text != null) btn.text.text = "";
            if (b.colorIndex == idx)
            {
                RectTransform mark = MakeRect("Mark", btn.rect, Vector2.zero, new Vector2(44f, 44f));
                Image mi = mark.gameObject.AddComponent<Image>();
                Mainmenu.ApplyRounded(mi, 22);
                mi.color = Color.white;
                mi.raycastTarget = false;
            }
        }
    }

    // ---------- цифровая панель ----------

    private void OpenNumpad(int axis)
    {
        numpadAxis = axis;
        numpadBuffer = "";
        numpadTitle.text = AxisNames[axis] + ", м";
        UpdateNumpadDisplay();
        modalRoot.gameObject.SetActive(true);
    }

    private void CloseNumpad()
    {
        if (modalRoot != null) modalRoot.gameObject.SetActive(false);
    }

    private void UpdateNumpadDisplay()
    {
        numpadDisplay.text = numpadBuffer.Length > 0 ? numpadBuffer : "0";
    }

    private void NumpadKey(string key)
    {
        if (key == "<")
        {
            if (numpadBuffer.Length > 0) numpadBuffer = numpadBuffer.Substring(0, numpadBuffer.Length - 1);
        }
        else if (key == ".")
        {
            if (numpadBuffer.IndexOf('.') >= 0) return;
            numpadBuffer = numpadBuffer.Length == 0 ? "0." : numpadBuffer + ".";
        }
        else
        {
            if (numpadBuffer.Length >= 7) return;
            numpadBuffer += key;
        }
        UpdateNumpadDisplay();
    }

    private void NumpadConfirm()
    {
        PlacedBlock b = Current;
        string txt = numpadBuffer.Replace(',', '.');
        if (b == null || !float.TryParse(txt, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
        {
            CloseNumpad();
            return;
        }

        Vector3 s = b.GetSize();
        s[numpadAxis] = Mathf.Clamp(v, minSize, PlacedBlock.MaxSize);
        ApplySize(s);
        CloseNumpad();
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
        foreach (var r in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
        {
            if (r.handSide == VRHandRay.HandSide.Right)
            {
                rightRay = r;
                return;
            }
        }
    }

    // ---------- построение интерфейса ----------

    private void BuildUI()
    {
        font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Segoe UI" }, 48);

        GameObject go = new GameObject("EditMenu_Canvas",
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
        RectTransform panel = MakeRect("Panel", canvasRect,
            new Vector2(0, (PanelTop + PanelBottom) * 0.5f), new Vector2(W, PanelTop - PanelBottom));
        Image panelImg = panel.gameObject.AddComponent<Image>();
        panelImg.color = panelColor;
        Mainmenu.ApplyRounded(panelImg, 90);
        panelImg.raycastTarget = false;

        // верхняя полоска: название, строка состояния, "Закрыть"
        RectTransform title = MakeRect("Title", canvasRect, new Vector2(-480, 632), new Vector2(720, 90));
        titleText = MakeLabel(title, "", 48, TextAnchor.MiddleLeft);
        RectTransform st = MakeRect("Status", canvasRect, new Vector2(240, 632), new Vector2(700, 90));
        statusText = MakeLabel(st, "", 32);
        CreateButton("Закрыть", canvasRect, new Vector2(740, 632), new Vector2(260, 80), 42, Close, true);

        // --- левый блок: "Изменение размеров" ---
        MakeHeader("Изменение размеров", 965f, 1200f, 235f, 60f, 42);

        for (int i = 0; i < 3; i++)
        {
            int axis = i;
            float y = 1260f + i * 40f;
            CreateButton("-", canvasRect, SchemePos(965f, y, 40f, 40f), SchemeSize(40f, 40f), 64, () => AdjustSize(axis, -sizeStep), true);
            sizeButtons[i] = CreateButton("Размер " + AxisNames[i], canvasRect, SchemePos(1005f, y, 155f, 40f), SchemeSize(155f, 40f), 38, () => OpenNumpad(axis), true);
            CreateButton("+", canvasRect, SchemePos(1160f, y, 40f, 40f), SchemeSize(40f, 40f), 64, () => AdjustSize(axis, sizeStep), true);

            // галочка "копирование" по этой оси - напротив своей строки размера
            tileButtons[i] = CreateButton("Копирование " + AxisNames[i], canvasRect, SchemePos(1215f, y, 40f, 40f), SchemeSize(40f, 40f), 40, () => ToggleTile(axis), false);
            RectTransform mark = MakeRect("Mark", tileButtons[i].rect, Vector2.zero, new Vector2(48f, 48f));
            Image mi = mark.gameObject.AddComponent<Image>();
            Mainmenu.ApplyRounded(mi, 24);
            mi.color = Color.white;
            mi.raycastTarget = false;
            tileMarks[i] = mark;
        }

        // --- колонка галочек ---
        MakeHeader("Копирование", 1200f, 1200f, 70f, 60f, 27);

        // --- правый блок: "Трансформация" ---
        MakeHeader("Трансформация", 1270f, 1200f, 275f, 60f, 42);
        // три строки по 40, ровно напротив строк размеров слева
        mirrorButton = CreateButton("Отразить", canvasRect, SchemePos(1270f, 1260f, 137.5f, 40f), SchemeSize(137.5f, 40f), 40, ToggleMirror, true);
        moveButton = CreateButton("Переместить", canvasRect, SchemePos(1407.5f, 1260f, 137.5f, 40f), SchemeSize(137.5f, 40f), 40, MoveSelected, true);
        moveButton.normal = actionColor;
        anchorButton = CreateButton("Привязка", canvasRect, SchemePos(1270f, 1300f, 275f, 40f), SchemeSize(275f, 40f), 40, CycleAnchor, true);
        applyAllButton = CreateButton("Применить ко всем", canvasRect, SchemePos(1270f, 1340f, 275f, 40f), SchemeSize(275f, 40f), 40, ApplyToAll, true);

        // --- вкладки: похожие модели / материалы / цвета ---
        float tabW = 580f / 3f;
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            categoryButtons[i] = CreateButton(CategoryNames[i], canvasRect,
                SchemePos(965f + i * tabW, 1384f, tabW, 50f), SchemeSize(tabW, 50f), 42, () => SetCategory(idx), true);
        }

        // --- список под вкладками ---
        gridRoot = MakeRect("Grid", canvasRect, Vector2.zero, new Vector2(W, H));
        RectTransform em = MakeRect("EmptyText", canvasRect, SchemePos(965f, 1434f, 580f, 100f), new Vector2(1600, 240));
        emptyText = MakeLabel(em, "", 32);

        BuildNumpad();

        // ручка внизу
        handleRect = MakeRect("Handle", canvasRect, new Vector2(0, -600), new Vector2(900, 110));
        handleImage = handleRect.gameObject.AddComponent<Image>();
        handleImage.color = handleColor;
        Mainmenu.ApplyRounded(handleImage, 55);
        handleImage.raycastTarget = false;

        // точка-курсор
        RectTransform dot = MakeRect("Cursor", canvasRect, Vector2.zero, new Vector2(40, 40));
        cursorDot = dot.gameObject.AddComponent<Image>();
        cursorDot.color = Color.white;
        Mainmenu.ApplyRounded(cursorDot, 20);
        cursorDot.raycastTarget = false;
        cursorDot.gameObject.SetActive(false);

        SetCategory(0);
    }

    /// <summary>Подпись-заголовок (не кнопка) в тёмной плашке; координаты из canvas-схемы.</summary>
    private void MakeHeader(string text, float x, float y, float w, float h, int fontSize)
    {
        RectTransform rt = MakeRect("Header " + text, canvasRect, SchemePos(x, y, w, h), SchemeSize(w, h));
        Image img = rt.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(img, Mathf.RoundToInt(Mathf.Min(rt.sizeDelta.x, rt.sizeDelta.y) * 0.22f));
        img.color = previewBackColor;
        img.raycastTarget = false;
        MakeLabel(rt, text, fontSize);
    }

    private void BuildNumpad()
    {
        modalRoot = MakeRect("Numpad", canvasRect, new Vector2(0, 75), new Vector2(900, 1000));
        Image bg = modalRoot.gameObject.AddComponent<Image>();
        bg.color = modalColor;
        Mainmenu.ApplyRounded(bg, 60);
        bg.raycastTarget = false;

        RectTransform t = MakeRect("NumpadTitle", modalRoot, new Vector2(0, 440), new Vector2(800, 80));
        numpadTitle = MakeLabel(t, "", 54);

        RectTransform dispBack = MakeRect("NumpadDisplay", modalRoot, new Vector2(0, 330), new Vector2(700, 110));
        Image dImg = dispBack.gameObject.AddComponent<Image>();
        dImg.color = previewBackColor;
        Mainmenu.ApplyRounded(dImg, 30);
        dImg.raycastTarget = false;
        numpadDisplay = MakeLabel(dispBack, "0", 64);

        string[,] keys =
        {
            { "7", "8", "9" },
            { "4", "5", "6" },
            { "1", "2", "3" },
            { ".", "0", "<" },
        };
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                string key = keys[r, c];
                CreateButton("Кнопка " + key, modalRoot, new Vector2(-220 + c * 220, 190 - r * 130),
                    new Vector2(200, 120), 60, () => NumpadKey(key), true).text.text = key;
            }
        }

        CreateButton("Отмена", modalRoot, new Vector2(-230, -360), new Vector2(420, 120), 50, CloseNumpad, true);
        MenuButton ok = CreateButton("OK", modalRoot, new Vector2(230, -360), new Vector2(420, 120), 56, NumpadConfirm, true);
        ok.normal = actionColor;

        modalRoot.gameObject.SetActive(false);
    }

    private void BuildEars()
    {
        const float size = 240f;
        const float panelTop = PanelTop;
        float margin = size * 10f / 128f;
        float baseY = panelTop - 12f - margin;

        Sprite sp = Mainmenu.GetEarSprite();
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

            float innerSize = 120f;
            float innerMargin = innerSize * 10f / 128f;
            float off = margin + 43f - innerMargin;
            RectTransform inner = MakeRect("Inner", ear, Vector2.zero, new Vector2(innerSize, innerSize));
            inner.anchorMin = inner.anchorMax = new Vector2(0.5f, 0f);
            inner.anchoredPosition = new Vector2(0f, off + innerSize * 0.5f);
            Image iImg = inner.gameObject.AddComponent<Image>();
            iImg.sprite = sp;
            iImg.color = earInnerColor;
            iImg.raycastTarget = false;
        }
    }

    private MenuButton CreateButton(string label, Transform parent, Vector2 pos, Vector2 size,
        int fontSize, Action onClick, bool showLabel)
    {
        RectTransform rt = MakeRect(label, parent, pos, size);
        Image img = rt.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(img, Mathf.RoundToInt(Mathf.Min(size.x, size.y) * 0.22f));
        img.color = buttonColor;
        img.raycastTarget = false;

        MenuButton b = new MenuButton
        {
            label = label,
            rect = rt,
            image = img,
            onClick = onClick,
            normal = buttonColor
        };
        if (showLabel) b.text = MakeLabel(rt, label, fontSize);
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
