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
        new EditColorOption { name = "Белый",        color = new Color(0.95f, 0.95f, 0.95f) },
        new EditColorOption { name = "Светло-серый", color = new Color(0.75f, 0.75f, 0.77f) },
        new EditColorOption { name = "Серый",        color = new Color(0.45f, 0.45f, 0.48f) },
        new EditColorOption { name = "Чёрный",       color = new Color(0.10f, 0.10f, 0.12f) },
        new EditColorOption { name = "Бежевый",      color = new Color(0.86f, 0.78f, 0.62f) },
        new EditColorOption { name = "Коричневый",   color = new Color(0.45f, 0.29f, 0.18f) },
        new EditColorOption { name = "Кирпичный",    color = new Color(0.65f, 0.28f, 0.22f) },
        new EditColorOption { name = "Красный",      color = new Color(0.85f, 0.15f, 0.15f) },
        new EditColorOption { name = "Оранжевый",    color = new Color(0.95f, 0.55f, 0.12f) },
        new EditColorOption { name = "Жёлтый",       color = new Color(0.95f, 0.85f, 0.20f) },
        new EditColorOption { name = "Зелёный",      color = new Color(0.25f, 0.65f, 0.30f) },
        new EditColorOption { name = "Голубой",      color = new Color(0.45f, 0.75f, 0.90f) },
        new EditColorOption { name = "Синий",        color = new Color(0.18f, 0.32f, 0.75f) },
        new EditColorOption { name = "Фиолетовый",   color = new Color(0.50f, 0.28f, 0.70f) },
        new EditColorOption { name = "Розовый",      color = new Color(0.95f, 0.60f, 0.72f) },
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
    private const float CanvasWidth = 1870f;
    private const float CanvasHeight = 1380f;
    private const float LayoutScale = 3f;
    private const float GroupX = 945f;
    private const float GroupY = 1180f;
    private const float GroupWidth = 621f;
    private const float PanelTop = 690f;
    private const float PanelBottom = -540f;
    private const float ContentTop = 590f;
    private const float Gap = 3f;
    private const int GridColumns = 10;
    private const int GridMaxItems = 20;
    private const float CellSize = 130f;
    private const float CellStep = 150f;

    private static readonly EditAnchor[] AnchorOrder =
    {
        EditAnchor.TopCenter,
        EditAnchor.BottomCenter,
        EditAnchor.RightCenter,
        EditAnchor.LeftCenter,
        EditAnchor.Center,
    };

    private static readonly string[] AxisNames = { "Ширина", "Высота", "Длина" };
    private static readonly string[] CategoryNames = { "Похожие модели", "Материалы", "Цвета" };

    private class MenuButton
    {
        public string Label;
        public RectTransform Rect;
        public Image Image;
        public Text Text;
        public Action OnClick;
        public Color Normal;
        public bool Tint;
    }

    private readonly List<MenuButton> _buttons = new List<MenuButton>();
    private readonly List<MenuButton> _gridButtons = new List<MenuButton>();
    private readonly MenuButton[] _sizeButtons = new MenuButton[3];
    private readonly MenuButton[] _categoryButtons = new MenuButton[3];
    private readonly MenuButton[] _tileButtons = new MenuButton[3];
    private readonly RectTransform[] _tileMarks = new RectTransform[3];

    private MenuButton _mirrorButton;
    private MenuButton _applyAllButton;
    private MenuButton _anchorButton;
    private MenuButton _moveButton;
    private HelpOverlay _helpOverlay;

    private RectTransform _canvasRect;
    private RectTransform _handleRect;
    private RectTransform _gridRoot;
    private RectTransform _modalRoot;
    private Image _handleImage;
    private Image _cursorDot;
    private Text _titleText;
    private Text _statusText;
    private Text _emptyText;
    private Text _numpadTitle;
    private Text _numpadDisplay;
    private Font _font;

    private int _activeCategory;
    private int _numpadAxis;
    private string _numpadBuffer = string.Empty;
    private float _statusUntil;
    private Vector3 _lastShownSize = new Vector3(-1f, -1f, -1f);

    private float _yaw;
    private float _heightOffset;
    private float _grabOffsetY;
    private float _grabDistance;
    private bool _prevX;
    private bool _prevTrigger;
    private bool _subscribed;

    private PlacedBlock Current
    {
        get { return selector != null ? selector.Selected : null; }
    }

    // ---------- вспомогательные методы раскладки ----------

    private static Vector2 SchemePos(float x, float y, float w, float h)
    {
        return new Vector2(
            (x + w * 0.5f - GroupX - GroupWidth * 0.5f) * LayoutScale,
            ContentTop - (y + h * 0.5f - GroupY) * LayoutScale);
    }

    private static Vector2 SchemeSize(float w, float h)
    {
        return new Vector2((w - 2f * Gap) * LayoutScale, (h - 2f * Gap) * LayoutScale);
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

    private void Start()
    {
        ResolveRefs();
    }

    private void OnDestroy()
    {
        if (selector != null && _subscribed)
        {
            selector.SelectionChanged -= OnSelectionChanged;
        }

        if (Mainmenu.Instance != null)
        {
            Mainmenu.Instance.SuppressOpen = false;
        }

        if (Instance == this)
        {
            Instance = null;
        }

        if (_canvasRect != null)
        {
            Destroy(_canvasRect.gameObject);
        }
    }

    private void ResolveRefs()
    {
        if (selector == null)
        {
            selector = FindFirstObjectByType<Blockselector>();
        }

        if (placer == null)
        {
            placer = FindFirstObjectByType<BuildPlacer>();
        }

        if (selector != null && !_subscribed)
        {
            selector.SelectionChanged += OnSelectionChanged;
            _subscribed = true;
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

        if (selector == null || placer == null || !_subscribed)
        {
            ResolveRefs();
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
            else if (Current != null)
            {
                Open();
            }
        }

        if (!IsOpen)
        {
            return;
        }

        if (Current == null)
        {
            Close();
            return;
        }

        if (_statusUntil > 0f && Time.time > _statusUntil)
        {
            _statusUntil = 0f;
            _statusText.text = string.Empty;
        }

        UpdatePointer();
        RefreshSizeLabels(false);
    }

    private void LateUpdate()
    {
        if (!IsOpen || head == null)
        {
            return;
        }

        UpdatePlacement(false);
    }

    // ---------- выбор объекта ----------

    private void OnSelectionChanged(PlacedBlock block)
    {
        Mainmenu mainmenu = Mainmenu.Instance;
        if (mainmenu != null)
        {
            // пока объект выбран, X вызывает ДМ, а не основное меню
            mainmenu.SuppressOpen = block != null;

            // чтобы меню не конфликтовали
            if (block != null && mainmenu.IsOpen)
            {
                mainmenu.Close();
            }
        }

        if (block == null)
        {
            Close();
            return;
        }

        if (IsOpen)
        {
            RefreshAll();
        }
    }

    // ---------- открытие / закрытие ----------

    /// <summary>Открывает дополнительное меню редактирования для выбранного объекта.</summary>
    public void Open()
    {
        if (IsOpen || head == null || Current == null)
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
        RefreshAll();
        UpdatePlacement(true);
    }

    /// <summary>Закрывает дополнительное меню редактирования.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        IsDragging = false;
        IsPointerOverMenu = false;
        _modalRoot.gameObject.SetActive(false);

        if (rightRay != null)
        {
            rightRay.ClearLineLength();
        }

        if (_helpOverlay != null) _helpOverlay.Close();
        _canvasRect.gameObject.SetActive(false);
    }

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

    // ---------- луч ----------

    private void UpdatePointer()
    {
        IsPointerOverMenu = false;
        if (_helpOverlay != null) _helpOverlay.ResetHover();

        foreach (MenuButton button in _buttons)
        {
            button.Image.color = button.Normal;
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

        bool isModal = _modalRoot.gameObject.activeSelf;
        bool isOverHandle = _handleRect.rect.Contains(_handleRect.InverseTransformPoint(hit));
        MenuButton hovered = null;

        if (!isOverHandle)
        {
            foreach (MenuButton button in _buttons)
            {
                if (!button.Rect.gameObject.activeInHierarchy)
                {
                    continue;
                }

                // пока открыта цифровая панель, остальное не нажимается
                if (isModal && !button.Rect.IsChildOf(_modalRoot))
                {
                    continue;
                }

                if (button.Rect.rect.Contains(button.Rect.InverseTransformPoint(hit)))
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

        if (hovered != null)
        {
            if (hovered.Tint)
            {
                hovered.Image.color = Color.Lerp(
                    hovered.Normal,
                    Color.white,
                    isHeld ? 0.5f : 0.25f);
            }
            else
            {
                hovered.Image.color = isHeld ? pressedColor : hoverColor;
            }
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
            else if (hovered != null)
            {
                Debug.Log("[EditMenu] нажата кнопка: " + hovered.Label);
                hovered.OnClick?.Invoke();
            }
        }
    }

    // ---------- обновление содержимого ----------

    private void RefreshAll()
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        block.EnsureInit();
        CloseNumpad();

        string modelName = block.name;
        if (placer != null
            && placer.models != null
            && block.modelIndex >= 0
            && block.modelIndex < placer.models.Length)
        {
            modelName = placer.models[block.modelIndex].displayName;
        }

        _titleText.text = "Редактирование: " + modelName;

        RefreshSizeLabels(true);
        RefreshToggles();
        SetCategory(_activeCategory);
    }

    private void RefreshToggles()
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        _mirrorButton.Normal = block.mirrored ? selectedColor : buttonColor;
        _anchorButton.Text.text = "Привязка: " + AnchorName(block.anchor);

        for (int i = 0; i < 3; i++)
        {
            bool isOn = block.GetTile(i);
            _tileButtons[i].Normal = isOn ? selectedColor : buttonColor;
            _tileMarks[i].gameObject.SetActive(isOn);
        }
    }

    private void RefreshSizeLabels(bool force)
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        Vector3 size = block.GetSize();
        if (!force && (size - _lastShownSize).sqrMagnitude < 1e-8f)
        {
            return;
        }

        _lastShownSize = size;
        Vector3Int counts = block.GetCounts();

        for (int i = 0; i < 3; i++)
        {
            string label = AxisNames[i]
                           + ": "
                           + size[i].ToString("0.00", CultureInfo.InvariantCulture)
                           + " м";

            // сколько копий набрано по этой оси
            if (counts[i] > 1)
            {
                label += "  x" + counts[i];
            }

            _sizeButtons[i].Text.text = label;
        }
    }

    private static string AnchorName(EditAnchor anchor)
    {
        switch (anchor)
        {
            case EditAnchor.Center:
                return "центр";
            case EditAnchor.TopCenter:
                return "верх";
            case EditAnchor.RightCenter:
                return "справа";
            case EditAnchor.LeftCenter:
                return "слева";
            default:
                return "низ";
        }
    }

    private void ShowStatus(string message)
    {
        _statusText.text = message;
        _statusUntil = Time.time + 3f;
    }

    // ---------- действия ----------

    private void AdjustSize(int axis, float delta)
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        Vector3 current = block.GetSize();

        // если упёрлись в предел растягивания, размер может "прилипнуть" - тогда пробуем шаг побольше
        for (int step = 1; step <= 6; step++)
        {
            Vector3 size = current;
            size[axis] = Mathf.Clamp(
                Mathf.Round((current[axis] + delta * step) * 1000f) / 1000f,
                minSize,
                PlacedBlock.MaxSize);

            if (!ApplySize(size))
            {
                return;
            }

            if (Mathf.Abs(block.GetSize()[axis] - current[axis]) > 0.0005f)
            {
                return;
            }
        }
    }

    private void ReportResize(ResizeResult result)
    {
        if (result == ResizeResult.TooBig)
        {
            ShowStatus("Максимальный размер - "
                       + PlacedBlock.MaxSize.ToString("0")
                       + " м по каждой стороне");
        }
        else if (result == ResizeResult.Blocked)
        {
            ShowStatus("Мешает объект рядом - увеличить нельзя");
        }
    }

    /// <summary>Ручки растягивания сообщают сюда результат, чтобы меню показало причину отказа.</summary>
    public void ReportExternalResize(ResizeResult result)
    {
        if (IsOpen)
        {
            ReportResize(result);
        }
    }

    /// <summary>Применяет размер к выбранному блоку. false - размер не изменён (больше максимума или мешают соседи).</summary>
    private bool ApplySize(Vector3 size)
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return false;
        }

        ResizeResult result = block.SetSize(size);
        ReportResize(result);

        if (result == ResizeResult.Ok && selector != null)
        {
            selector.RebuildOutline();
        }

        RefreshSizeLabels(true);
        return result == ResizeResult.Ok;
    }

    private void ToggleMirror()
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        block.ToggleMirrored();

        if (selector != null)
        {
            selector.RebuildOutline();
        }

        RefreshToggles();
    }

    private void CycleAnchor()
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        int index = Array.IndexOf(AnchorOrder, block.anchor);
        block.anchor = AnchorOrder[(index + 1) % AnchorOrder.Length];
        RefreshToggles();
    }

    private void ToggleTile(int axis)
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        ResizeResult result = block.SetTile(axis, !block.GetTile(axis));
        ReportResize(result);

        if (result == ResizeResult.Ok && selector != null)
        {
            selector.RebuildOutline();
        }

        RefreshSizeLabels(true);
        RefreshToggles();
    }

    private void MoveSelected()
    {
        PlacedBlock block = Current;
        if (block == null || placer == null)
        {
            return;
        }

        // блок станет призраком на конце луча, настройки сохранятся
        placer.BeginMove(block);
        Close();
    }

    private void ApplyToAll()
    {
        PlacedBlock source = Current;
        if (source == null)
        {
            return;
        }

        int count = 0;
        foreach (PlacedBlock block in FindObjectsByType<PlacedBlock>(FindObjectsSortMode.None))
        {
            if (block == source || block.modelIndex != source.modelIndex)
            {
                continue;
            }

            block.CopyEditFrom(source);
            count++;
        }

        ShowStatus(count == 0
            ? "Других таких объектов на сцене нет"
            : "Применено к объектам: " + count);
    }

    private void ReplaceWith(int index)
    {
        PlacedBlock oldBlock = Current;
        if (oldBlock == null || placer == null || index == oldBlock.modelIndex)
        {
            return;
        }

        oldBlock.EnsureInit();
        Vector3 oldBottom = oldBlock.transform.TransformPoint(
            oldBlock.AnchorLocal(EditAnchor.BottomCenter));
        Quaternion rotation = Quaternion.Euler(0f, oldBlock.transform.eulerAngles.y, 0f);
        bool isMirrored = oldBlock.mirrored;

        PlacedBlock newBlock = placer.SpawnBlock(index, oldBlock.transform.position, rotation);
        if (newBlock == null)
        {
            ShowStatus("У этой модели не назначен prefab");
            return;
        }

        newBlock.EnsureInit();
        if (isMirrored)
        {
            newBlock.SetMirrored(true);
        }

        // низ нового объекта встаёт туда же, где был низ старого
        Vector3 newBottom = newBlock.transform.TransformPoint(
            newBlock.AnchorLocal(EditAnchor.BottomCenter));
        newBlock.transform.position += oldBottom - newBottom;

        Destroy(oldBlock.gameObject);

        // вызовет OnSelectionChanged -> меню обновится
        selector.Select(newBlock);
    }

    private void SelectMaterial(int index, Material material)
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        block.SetMaterial(material, index);
        RebuildGrid();
    }

    private void SelectColor(int index)
    {
        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        if (index < 0)
        {
            block.ClearColor();
        }
        else
        {
            block.SetColor(colors[index].color, index);
        }

        RebuildGrid();
    }

    // ---------- вкладки и список ----------

    private void SetCategory(int index)
    {
        _activeCategory = Mathf.Clamp(index, 0, 2);

        for (int i = 0; i < _categoryButtons.Length; i++)
        {
            _categoryButtons[i].Normal = i == _activeCategory ? tabActiveColor : buttonColor;
        }

        RebuildGrid();
    }

    private void RebuildGrid()
    {
        foreach (MenuButton gridButton in _gridButtons)
        {
            _buttons.Remove(gridButton);
        }

        _gridButtons.Clear();

        for (int i = _gridRoot.childCount - 1; i >= 0; i--)
        {
            Destroy(_gridRoot.GetChild(i).gameObject);
        }

        _emptyText.text = string.Empty;

        PlacedBlock block = Current;
        if (block == null)
        {
            return;
        }

        if (_activeCategory == 0)
        {
            BuildSimilarGrid(block);
        }
        else if (_activeCategory == 1)
        {
            BuildMaterialGrid(block);
        }
        else
        {
            BuildColorGrid(block);
        }
    }

    private MenuButton AddGridButton(int index, string label, Sprite icon, Action onClick)
    {
        if (index >= GridMaxItems)
        {
            Debug.LogWarning("[EditMenu] В списке больше "
                             + GridMaxItems
                             + " элементов, \""
                             + label
                             + "\" не поместился.");
            return null;
        }

        int column = index % GridColumns;
        int row = index / GridColumns;

        // область списка - узел "Доступные похожие модели\\материалы\\цвета" из canvas
        Vector2 gridCenter = SchemePos(965f, 1434f, 580f, 100f);
        float gridTop = gridCenter.y + 100f * LayoutScale * 0.5f;
        Vector2 position = new Vector2(
            gridCenter.x - CellStep * GridColumns * 0.5f + CellStep * 0.5f + column * CellStep,
            gridTop - 4f - CellSize * 0.5f - row * CellStep);

        MenuButton button = CreateButton(
            label,
            _gridRoot,
            position,
            new Vector2(CellSize, CellSize),
            26,
            onClick,
            icon == null);

        if (icon != null)
        {
            RectTransform iconRect = MakeRect(
                "Icon",
                button.Rect,
                Vector2.zero,
                new Vector2(CellSize - 20f, CellSize - 20f));

            Image iconImage = iconRect.gameObject.AddComponent<Image>();
            iconImage.sprite = icon;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
        }

        _gridButtons.Add(button);
        return button;
    }

    private void BuildSimilarGrid(PlacedBlock block)
    {
        if (placer == null
            || placer.models == null
            || block.modelIndex < 0
            || block.modelIndex >= placer.models.Length)
        {
            _emptyText.text = "Для этого объекта неизвестна модель";
            return;
        }

        string group = placer.GroupOf(block.modelIndex);
        int buttonIndex = 0;
        int found = 0;

        for (int i = 0; i < placer.models.Length; i++)
        {
            if (placer.GroupOf(i) != group)
            {
                continue;
            }

            found++;
            int modelIndex = i;
            BuildPlacer.ModelEntry model = placer.models[i];
            MenuButton button = AddGridButton(
                buttonIndex,
                model.displayName,
                model.icon,
                () => ReplaceWith(modelIndex));

            if (button == null)
            {
                continue;
            }

            buttonIndex++;

            if (modelIndex == block.modelIndex)
            {
                button.Normal = selectedColor;
            }
        }

        if (found <= 1)
        {
            _emptyText.text = "Похожих моделей нет. Задай одинаковую Similar Group "
                              + "(или Category) у моделей в BuildPlacer.";
        }
    }

    private void BuildMaterialGrid(PlacedBlock block)
    {
        int buttonIndex = 0;

        MenuButton noneButton = AddGridButton(
            buttonIndex++,
            "Исходный",
            null,
            () => SelectMaterial(-1, null));

        if (noneButton != null && block.materialIndex < 0)
        {
            noneButton.Normal = selectedColor;
        }

        for (int i = 0; i < materials.Count; i++)
        {
            int materialIndex = i;
            EditMaterialOption option = materials[i];
            if (option == null || option.material == null)
            {
                continue;
            }

            MenuButton button = AddGridButton(
                buttonIndex,
                option.name,
                null,
                () => SelectMaterial(materialIndex, option.material));

            if (button == null)
            {
                continue;
            }

            buttonIndex++;

            if (block.materialIndex == materialIndex)
            {
                button.Normal = selectedColor;
            }
        }

        if (materials.Count == 0)
        {
            _emptyText.text = "Список материалов пуст. Добавь материалы в поле Materials у EditMenu.";
        }
    }

    private void BuildColorGrid(PlacedBlock block)
    {
        int buttonIndex = 0;

        MenuButton noneButton = AddGridButton(
            buttonIndex++,
            "Исходный",
            null,
            () => SelectColor(-1));

        if (noneButton != null && block.colorIndex < 0)
        {
            noneButton.Normal = selectedColor;
        }

        for (int i = 0; i < colors.Count; i++)
        {
            int colorIndex = i;
            MenuButton button = AddGridButton(
                buttonIndex,
                colors[i].name,
                null,
                () => SelectColor(colorIndex));

            if (button == null)
            {
                continue;
            }

            buttonIndex++;
            button.Normal = colors[i].color;
            button.Tint = true;

            if (button.Text != null)
            {
                button.Text.text = string.Empty;
            }

            if (block.colorIndex == colorIndex)
            {
                RectTransform mark = MakeRect(
                    "Mark",
                    button.Rect,
                    Vector2.zero,
                    new Vector2(44f, 44f));

                Image markImage = mark.gameObject.AddComponent<Image>();
                Mainmenu.ApplyRounded(markImage, 22);
                markImage.color = Color.white;
                markImage.raycastTarget = false;
            }
        }
    }

    // ---------- цифровая панель ----------

    private void OpenNumpad(int axis)
    {
        _numpadAxis = axis;
        _numpadBuffer = string.Empty;
        _numpadTitle.text = AxisNames[axis] + ", м";
        UpdateNumpadDisplay();
        _modalRoot.gameObject.SetActive(true);
    }

    private void CloseNumpad()
    {
        if (_modalRoot != null)
        {
            _modalRoot.gameObject.SetActive(false);
        }
    }

    private void UpdateNumpadDisplay()
    {
        _numpadDisplay.text = _numpadBuffer.Length > 0 ? _numpadBuffer : "0";
    }

    private void NumpadKey(string key)
    {
        if (key == "<")
        {
            if (_numpadBuffer.Length > 0)
            {
                _numpadBuffer = _numpadBuffer.Substring(0, _numpadBuffer.Length - 1);
            }
        }
        else if (key == ".")
        {
            if (_numpadBuffer.IndexOf('.') >= 0)
            {
                return;
            }

            _numpadBuffer = _numpadBuffer.Length == 0 ? "0." : _numpadBuffer + ".";
        }
        else
        {
            if (_numpadBuffer.Length >= 7)
            {
                return;
            }

            _numpadBuffer += key;
        }

        UpdateNumpadDisplay();
    }

    private void NumpadConfirm()
    {
        PlacedBlock block = Current;
        string text = _numpadBuffer.Replace(',', '.');

        if (block == null
            || !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
        {
            CloseNumpad();
            return;
        }

        Vector3 size = block.GetSize();
        size[_numpadAxis] = Mathf.Clamp(value, minSize, PlacedBlock.MaxSize);
        ApplySize(size);
        CloseNumpad();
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
        foreach (VRHandRay ray in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
        {
            if (ray.handSide == VRHandRay.HandSide.Right)
            {
                rightRay = ray;
                return;
            }
        }
    }

    // ---------- построение интерфейса ----------

    private void BuildUI()
    {
        _font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Segoe UI" }, 48);

        GameObject canvasObject = new GameObject(
            "EditMenu_Canvas",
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
        BuildTitleBar();
        BuildSizeBlock();
        BuildCopyCheckboxColumn();
        BuildTransformBlock();
        BuildTabs();
        BuildGridArea();
        BuildNumpad();
        BuildHandleAndCursor();
        _helpOverlay = HelpOverlay.Create(_canvasRect, _font, new Vector2(835f, -490f), new Vector2(935f, 1240f), 40, panelColor);

        SetCategory(0);
    }

    private void BuildPanel()
    {
        RectTransform panel = MakeRect(
            "Panel",
            _canvasRect,
            new Vector2(0, (PanelTop + PanelBottom) * 0.5f),
            new Vector2(CanvasWidth, PanelTop - PanelBottom));

        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = panelColor;
        Mainmenu.ApplyRounded(panelImage, 90);
        panelImage.raycastTarget = false;
    }

    private void BuildTitleBar()
    {
        RectTransform title = MakeRect(
            "Title",
            _canvasRect,
            new Vector2(-480, 632),
            new Vector2(720, 90));
        _titleText = MakeLabel(title, string.Empty, 48, TextAnchor.MiddleLeft);

        RectTransform status = MakeRect(
            "Status",
            _canvasRect,
            new Vector2(240, 632),
            new Vector2(700, 90));
        _statusText = MakeLabel(status, string.Empty, 32);

        CreateButton(
            "Закрыть",
            _canvasRect,
            new Vector2(740, 632),
            new Vector2(260, 80),
            42,
            Close,
            true);
    }

    private void BuildSizeBlock()
    {
        MakeHeader("Изменение размеров", 965f, 1200f, 235f, 60f, 42);

        for (int i = 0; i < 3; i++)
        {
            int axis = i;
            float y = 1260f + i * 40f;

            CreateButton(
                "-",
                _canvasRect,
                SchemePos(965f, y, 40f, 40f),
                SchemeSize(40f, 40f),
                64,
                () => AdjustSize(axis, -sizeStep),
                true);

            _sizeButtons[i] = CreateButton(
                "Размер " + AxisNames[i],
                _canvasRect,
                SchemePos(1005f, y, 155f, 40f),
                SchemeSize(155f, 40f),
                38,
                () => OpenNumpad(axis),
                true);

            CreateButton(
                "+",
                _canvasRect,
                SchemePos(1160f, y, 40f, 40f),
                SchemeSize(40f, 40f),
                64,
                () => AdjustSize(axis, sizeStep),
                true);

            _tileButtons[i] = CreateButton(
                "Копирование " + AxisNames[i],
                _canvasRect,
                SchemePos(1215f, y, 40f, 40f),
                SchemeSize(40f, 40f),
                40,
                () => ToggleTile(axis),
                false);

            RectTransform mark = MakeRect(
                "Mark",
                _tileButtons[i].Rect,
                Vector2.zero,
                new Vector2(48f, 48f));

            Image markImage = mark.gameObject.AddComponent<Image>();
            Mainmenu.ApplyRounded(markImage, 24);
            markImage.color = Color.white;
            markImage.raycastTarget = false;
            _tileMarks[i] = mark;
        }
    }

    private void BuildCopyCheckboxColumn()
    {
        MakeHeader("Копирование", 1200f, 1200f, 70f, 60f, 27);
    }

    private void BuildTransformBlock()
    {
        MakeHeader("Трансформация", 1270f, 1200f, 275f, 60f, 42);

        _mirrorButton = CreateButton(
            "Отразить",
            _canvasRect,
            SchemePos(1270f, 1260f, 137.5f, 40f),
            SchemeSize(137.5f, 40f),
            40,
            ToggleMirror,
            true);

        _moveButton = CreateButton(
            "Переместить",
            _canvasRect,
            SchemePos(1407.5f, 1260f, 137.5f, 40f),
            SchemeSize(137.5f, 40f),
            40,
            MoveSelected,
            true);
        _moveButton.Normal = actionColor;

        _anchorButton = CreateButton(
            "Привязка",
            _canvasRect,
            SchemePos(1270f, 1300f, 275f, 40f),
            SchemeSize(275f, 40f),
            40,
            CycleAnchor,
            true);

        _applyAllButton = CreateButton(
            "Применить ко всем",
            _canvasRect,
            SchemePos(1270f, 1340f, 275f, 40f),
            SchemeSize(275f, 40f),
            40,
            ApplyToAll,
            true);
    }

    private void BuildTabs()
    {
        float tabWidth = 580f / 3f;

        for (int i = 0; i < 3; i++)
        {
            int index = i;
            _categoryButtons[i] = CreateButton(
                CategoryNames[i],
                _canvasRect,
                SchemePos(965f + i * tabWidth, 1384f, tabWidth, 50f),
                SchemeSize(tabWidth, 50f),
                42,
                () => SetCategory(index),
                true);
        }
    }

    private void BuildGridArea()
    {
        _gridRoot = MakeRect("Grid", _canvasRect, Vector2.zero, new Vector2(CanvasWidth, CanvasHeight));

        RectTransform emptyRect = MakeRect(
            "EmptyText",
            _canvasRect,
            SchemePos(965f, 1434f, 580f, 100f),
            new Vector2(1600, 240));
        _emptyText = MakeLabel(emptyRect, string.Empty, 32);
    }

    private void BuildHandleAndCursor()
    {
        _handleRect = MakeRect("Handle", _canvasRect, new Vector2(0, -600), new Vector2(900, 110));
        _handleImage = _handleRect.gameObject.AddComponent<Image>();
        _handleImage.color = handleColor;
        Mainmenu.ApplyRounded(_handleImage, 55);
        _handleImage.raycastTarget = false;

        RectTransform cursorRect = MakeRect("Cursor", _canvasRect, Vector2.zero, new Vector2(40, 40));
        _cursorDot = cursorRect.gameObject.AddComponent<Image>();
        _cursorDot.color = Color.white;
        Mainmenu.ApplyRounded(_cursorDot, 20);
        _cursorDot.raycastTarget = false;
        _cursorDot.gameObject.SetActive(false);
    }

    /// <summary>Подпись-заголовок (не кнопка) в тёмной плашке; координаты из canvas-схемы.</summary>
    private void MakeHeader(string text, float x, float y, float width, float height, int fontSize)
    {
        RectTransform rect = MakeRect(
            "Header " + text,
            _canvasRect,
            SchemePos(x, y, width, height),
            SchemeSize(width, height));

        Image image = rect.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(
            image,
            Mathf.RoundToInt(Mathf.Min(rect.sizeDelta.x, rect.sizeDelta.y) * 0.22f));
        image.color = previewBackColor;
        image.raycastTarget = false;
        MakeLabel(rect, text, fontSize);
    }

    private void BuildNumpad()
    {
        _modalRoot = MakeRect("Numpad", _canvasRect, new Vector2(0, 75), new Vector2(900, 1000));

        Image background = _modalRoot.gameObject.AddComponent<Image>();
        background.color = modalColor;
        Mainmenu.ApplyRounded(background, 60);
        background.raycastTarget = false;

        RectTransform titleRect = MakeRect(
            "NumpadTitle",
            _modalRoot,
            new Vector2(0, 440),
            new Vector2(800, 80));
        _numpadTitle = MakeLabel(titleRect, string.Empty, 54);

        RectTransform displayRect = MakeRect(
            "NumpadDisplay",
            _modalRoot,
            new Vector2(0, 330),
            new Vector2(700, 110));

        Image displayBackground = displayRect.gameObject.AddComponent<Image>();
        displayBackground.color = previewBackColor;
        Mainmenu.ApplyRounded(displayBackground, 30);
        displayBackground.raycastTarget = false;
        _numpadDisplay = MakeLabel(displayRect, "0", 64);

        string[,] keys =
        {
            { "7", "8", "9" },
            { "4", "5", "6" },
            { "1", "2", "3" },
            { ".", "0", "<" },
        };

        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                string key = keys[row, column];
                MenuButton keyButton = CreateButton(
                    "Кнопка " + key,
                    _modalRoot,
                    new Vector2(-220 + column * 220, 190 - row * 130),
                    new Vector2(200, 120),
                    60,
                    () => NumpadKey(key),
                    true);
                keyButton.Text.text = key;
            }
        }

        CreateButton(
            "Отмена",
            _modalRoot,
            new Vector2(-230, -360),
            new Vector2(420, 120),
            50,
            CloseNumpad,
            true);

        MenuButton okButton = CreateButton(
            "OK",
            _modalRoot,
            new Vector2(230, -360),
            new Vector2(420, 120),
            56,
            NumpadConfirm,
            true);
        okButton.Normal = actionColor;

        _modalRoot.gameObject.SetActive(false);
    }

    private void BuildEars()
    {
        const float EarSize = 240f;
        float margin = EarSize * 10f / 128f;
        float baseY = PanelTop - 12f - margin;

        Sprite earSprite = Mainmenu.GetEarSprite();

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

            const float InnerSize = 120f;
            float innerMargin = InnerSize * 10f / 128f;
            float offset = margin + 43f - innerMargin;

            RectTransform inner = MakeRect(
                "Inner",
                ear,
                Vector2.zero,
                new Vector2(InnerSize, InnerSize));

            inner.anchorMin = inner.anchorMax = new Vector2(0.5f, 0f);
            inner.anchoredPosition = new Vector2(0f, offset + InnerSize * 0.5f);

            Image innerImage = inner.gameObject.AddComponent<Image>();
            innerImage.sprite = earSprite;
            innerImage.color = earInnerColor;
            innerImage.raycastTarget = false;
        }
    }

    private MenuButton CreateButton(
        string label,
        Transform parent,
        Vector2 position,
        Vector2 size,
        int fontSize,
        Action onClick,
        bool showLabel)
    {
        RectTransform rect = MakeRect(label, parent, position, size);

        Image image = rect.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(
            image,
            Mathf.RoundToInt(Mathf.Min(size.x, size.y) * 0.22f));
        image.color = buttonColor;
        image.raycastTarget = false;

        MenuButton button = new MenuButton
        {
            Label = label,
            Rect = rect,
            Image = image,
            OnClick = onClick,
            Normal = buttonColor,
        };

        if (showLabel)
        {
            button.Text = MakeLabel(rect, label, fontSize);
        }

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

    private Text MakeLabel(
        RectTransform parent,
        string text,
        int fontSize,
        TextAnchor alignment = TextAnchor.MiddleCenter)
    {
        GameObject gameObject = new GameObject("Label", typeof(RectTransform));
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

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