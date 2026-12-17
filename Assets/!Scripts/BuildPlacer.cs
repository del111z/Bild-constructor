
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Этап 3: выбор модели в основном меню -> призрак на конце правого луча -> правый Trigger ставит блок.
/// Если место неподходящее (пересечение с другим блоком или нет опоры под лучом), призрак краснеет,
/// блок не ставится, призрак остаётся.
/// Привязки к сетке и отмена (Y) - этап 4.
/// </summary>
public class BuildPlacer : MonoBehaviour
{
    [Serializable]
    public class ModelEntry
    {
        public string displayName = "Блок";
        public GameObject prefab;

        [Tooltip("Название вкладки (как в списке Tabs у Mainmenu). Пусто - первая вкладка.")]
        public string category = "";

        public Sprite icon;

        [Tooltip("Большая картинка для панели справа. Пусто - берётся иконка.")]
        public Sprite preview;

        [TextArea(2, 6)]
        public string description = "";

        [Tooltip("Группа для замены на похожие в меню редактирования (например, \"Окна\"). Пусто - берётся категория.")]
        public string similarGroup = "";

        [Tooltip("Какая точка блока остаётся на месте при изменении размера в меню редактирования.")]
        public EditAnchor defaultAnchor = EditAnchor.BottomCenter;

        [Header("Модульное растягивание")]
        [Range(0f, 0.95f)]
        [Tooltip("Насколько одну копию можно растянуть или сжать (0.5 = на 50%). Дальше добавляются/убираются соседние копии.")]
        public float stretchLimit = 0.5f;

        [Tooltip("По каким осям модели размер набирается копиями (X - ширина, Y - высота, Z - длина). Остальные оси просто растягиваются.")]
        public bool tileX = true;
        public bool tileY = false;
        public bool tileZ = true;

        [Header("Материалы")]
        [Tooltip("Материалы этой модели, которые меню НЕ меняет (например, стекло или рамка). Перетащи сюда материал из префаба.")]
        public Material[] lockedMaterials;

        [Tooltip("То же по названию: если имя материала содержит этот текст (без учёта регистра), он не меняется.")]
        public string[] lockedMaterialNames;

        [Header("Проём в стене")]
        [Tooltip("Запас проёма вокруг окна, м (чтобы рама перекрывала срез стены).")]
        public float openingMargin = 0.01f;
    }

    [Header("Неизменяемые материалы для ВСЕХ моделей (по части названия)")]
    public string[] globalLockedNames = { "glass", "стекло" };

    [Header("Модели (кнопки в меню создаются автоматически)")]
    public ModelEntry[] models;

    [Header("Ссылки")]
    [Tooltip("Если пусто - найдётся VRHandRay с HandSide = Right.")]
    public VRHandRay rightRay;

    [Tooltip("Материал призрака (URP Unlit/Lit, Surface Type = Transparent). Если пусто - создастся простой.")]
    public Material ghostMaterial;

    [Header("Размещение")]
    public LayerMask placementMask = ~0;
    public float maxDistance = 20f;

    [Tooltip("Разрешить ставить блок, если луч ни во что не упёрся (призрак висит в конце луча).")]
    public bool allowPlaceInAir = false;

    [Tooltip("Считать неподходящим местом любое пересечение с коллайдерами (в т.ч. с полом), а не только с поставленными блоками.")]
    public bool blockOnAnyCollider = true;

    [Range(0.5f, 1f)]
    [Tooltip("Насколько уменьшить проверочный объём, чтобы блоки могли касаться гранями.")]
    public float overlapShrink = 0.98f;

    [Header("Сетка")]
    public bool snapToGrid = true;

    [Tooltip("Шаг сетки в метрах (по ТЗ 0.4). Если компонент уже стоит в сцене, значение надо поменять вручную здесь.")]
    public float gridSize = 0.4f;

    [Header("Вертикальная сетка")]
    [Tooltip("Радиус (м) вокруг призрака, в котором на ближайших блоках показывается вертикальная сетка. 0 - сетка не показывается.")]
    public float gridFocusRadius = 1f;

    [Header("Цвета призрака")]
    public Color validColor = new Color(0.3f, 1f, 0.4f, 0.5f);
    public Color invalidColor = new Color(1f, 0.2f, 0.2f, 0.5f);

    private GameObject _ghost;
    private Renderer[] _ghostRenderers;
    private Material _ghostMat;
    private int _selectedIndex = -1;
    private Quaternion _ghostRot = Quaternion.identity;

    private Vector3 _obbExt;
    private Vector3 _obbCenterOffset;
    private Vector3 _ghostAnchorOffset;
    private Vector3 _aabbExt;

    private PlacedBlock _movingBlock;
    private PlacedBlock _attachTarget;
    private Vector3 _attachNormal = Vector3.up;

    private bool _prevTrigger;
    private bool _prevCancel;

    // Поворот призрака стиком - те же настройки, что у выбранного блока (берутся из Blockselector).
    private float _rotateStep = 30f;
    private float _stickPress = 0.6f;
    private float _stickRelease = 0.3f;
    private bool _stickArmed;

    private Vector3 _localCenterOffset;
    private Vector3 _localAnchorOffset;

    // Вертикальные сетки на блоках рядом с призраком.
    private readonly HashSet<VerticalGrid> _litGrids = new HashSet<VerticalGrid>();
    private readonly HashSet<VerticalGrid> _nowGrids = new HashSet<VerticalGrid>();
    private readonly Collider[] _nearBuffer = new Collider[64];

    public bool HasGhost => _ghost != null;

    private GameObject SelectedPrefab =>
        models != null && _selectedIndex >= 0 && _selectedIndex < models.Length
            ? models[_selectedIndex].prefab
            : null;

    private bool SelectedIsWindow()
    {
        GameObject prefab = SelectedPrefab;
        BuildElement buildElement = prefab != null
            ? prefab.GetComponent<BuildElement>()
            : null;

        return buildElement != null && buildElement.type == BuildElementType.Window;
    }

    /// <summary>Кадр, в котором был поставлен блок (чтобы тот же Trigger не выбрал его сразу).</summary>
    public int LastPlaceFrame { get; private set; } = -1;

    [Header("Правила привязки")]
    [Tooltip("Игровая плоскость (Plane) для проверки границ фундамента.")]
    public Transform buildPlane;

    private void Start()
    {
        if (Mainmenu.Instance == null)
        {
            Debug.LogError("[BuildPlacer] В сцене нет Mainmenu.");
            return;
        }

        if (models == null)
        {
            return;
        }

        for (int i = 0; i < models.Length; i++)
        {
            int index = i;
            ModelEntry model = models[i];

            Mainmenu.Instance.AddItem(new MenuItemData
            {
                title = model.displayName,
                category = model.category,
                icon = model.icon,
                preview = model.preview,
                description = model.description,
                onBuild = () =>
                {
                    SelectModel(index);
                    Mainmenu.Instance.Close();
                }
            });
        }
    }

    private void OnDisable()
    {
        ClearModelGrids();
    }

    private void LateUpdate()
    {
        bool down = ReadTriggerDown();
        bool cancel = ReadCancelDown();

        // Отмена размещения: Y левого контроллера.
        if (cancel && _ghost != null)
        {
            ClearGhost();
            return;
        }

        if (_ghost == null)
        {
            return;
        }

        if (rightRay == null)
        {
            FindRightRay();
        }

        if (rightRay == null)
        {
            return;
        }

        // Луч над меню: призрак скрыт, Trigger принадлежит меню.
        Mainmenu menu = Mainmenu.Instance;
        EditMenu edit = EditMenu.Instance;

        bool overMenu =
            (menu != null && menu.IsOpen && menu.IsPointerOverMenu) ||
            (edit != null && edit.IsOpen && edit.IsPointerOverMenu);

        if (_ghost.activeSelf == overMenu)
        {
            _ghost.SetActive(!overMenu);
        }

        if (overMenu)
        {
            ClearModelGrids();
            return;
        }

        RotateGhostByStick();

        bool valid = UpdateGhostPose();

        UpdateModelGrids();
        SetGhostColor(valid ? validColor : invalidColor);

        bool menuUsedTrigger =
            (menu != null && menu.LastMenuClickFrame == Time.frameCount) ||
            (edit != null && edit.LastMenuClickFrame == Time.frameCount);

        if (down && !menuUsedTrigger && valid)
        {
            PlaceBlock();
        }
    }

    // ---------- выбор модели ----------

    public void SelectModel(int index)
    {
        if (models == null || index < 0 || index >= models.Length)
        {
            return;
        }

        if (models[index].prefab == null)
        {
            Debug.LogWarning(
                "[BuildPlacer] У модели \"" + models[index].displayName + "\" не назначен prefab.");
            return;
        }

        ClearGhost();
        _selectedIndex = index;

        _ghost = Instantiate(models[index].prefab, Vector3.zero, Quaternion.identity);
        _ghost.name = models[index].displayName + " (ghost)";
        _ghostRenderers = _ghost.GetComponentsInChildren<Renderer>();

        // Габариты считаем при нулевом положении и повороте.
        Bounds bounds = CalcBounds(_ghostRenderers);

        // Начальный поворот призрака: лицом к игроку, привязан к ортогональной сетке (шаг 90°).
        {
            Vector3 forward = Camera.main != null
                ? Camera.main.transform.forward
                : Vector3.forward;

            forward.y = 0f;

            float playerYaw = forward.sqrMagnitude > 0.001f
                ? Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg
                : 0f;

            float snappedYaw = Mathf.Repeat(
                Mathf.Round((playerYaw + 180f) / 90f) * 90f,
                360f);

            _ghostRot = Quaternion.Euler(0f, snappedYaw, 0f);
        }

        _obbExt = bounds.extents;
        _localCenterOffset = bounds.center;
        _localAnchorOffset = CornerOffset(models[index].defaultAnchor, bounds.extents);

        ApplyGhostRotation();
        ReadRotateSettings();
        FinishGhostSetup();
    }

    /// <summary>Отключает коллайдеры призрака, красит его призрачным материалом.</summary>
    private void FinishGhostSetup()
    {
        foreach (Collider collider in _ghost.GetComponentsInChildren<Collider>())
        {
            collider.enabled = false;
        }

        if (_ghostMat == null)
        {
            Material source = ghostMaterial;

            if (source == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");

                if (shader == null)
                {
                    shader = Shader.Find("Sprites/Default");
                }

                source = new Material(shader);
            }

            _ghostMat = new Material(source);
        }

        foreach (Renderer renderer in _ghostRenderers)
        {
            if (renderer is LineRenderer)
            {
                continue;
            }

            Material[] materials = new Material[renderer.sharedMaterials.Length];

            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = _ghostMat;
                renderer.SetPropertyBlock(null, i);
            }

            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        SetGhostColor(validColor);
    }

    // ---------- перенос уже поставленного блока ----------

    /// <summary>
    /// Блок снова становится призраком со всеми своими настройками (размер, отражение, поворот, материал, цвет).
    /// Trigger ставит его на новое место, Y возвращает на старое.
    /// </summary>
    public void BeginMove(PlacedBlock block)
    {
        if (block == null)
        {
            return;
        }

        block.DetachFromWall();
        ClearGhost();

        Bounds localBounds = block.LocalBounds;
        Transform blockTransform = block.transform;
        Vector3 scale = blockTransform.localScale;

        _ghostRot = blockTransform.rotation;

        _obbExt = Vector3.Scale(
            localBounds.extents,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));

        _localCenterOffset = Vector3.Scale(localBounds.center, scale);
        _localAnchorOffset = Vector3.Scale(
            CornerOffset(block.anchor, localBounds.extents),
            scale);

        ApplyGhostRotation();
        ReadRotateSettings();

        _ghost = Instantiate(
            block.gameObject,
            blockTransform.position,
            blockTransform.rotation);

        _ghost.name = block.name + " (ghost)";

        PlacedBlock ghostData = _ghost.GetComponent<PlacedBlock>();

        if (ghostData != null)
        {
            Destroy(ghostData);
        }

        foreach (Transform child in _ghost.transform)
        {
            if (child.name == "SelectionOutline")
            {
                Destroy(child.gameObject);
            }
        }

        _ghostRenderers = _ghost.GetComponentsInChildren<Renderer>();

        FinishGhostSetup();

        _movingBlock = block;
        _selectedIndex = block.modelIndex;

        block.gameObject.SetActive(false);
    }

    /// <summary>Смещение точки привязки от центра габаритов (в осях самой модели).</summary>
    private static Vector3 CornerOffset(EditAnchor anchor, Vector3 extents)
    {
        switch (anchor)
        {
            case EditAnchor.Center:
                return Vector3.zero;

            case EditAnchor.TopCenter:
                return new Vector3(0f, extents.y, 0f);

            case EditAnchor.RightCenter:
                return new Vector3(extents.x, 0f, 0f);

            case EditAnchor.LeftCenter:
                return new Vector3(-extents.x, 0f, 0f);

            default:
                return new Vector3(0f, -extents.y, 0f);
        }
    }

    /// <summary>Свободен ли объём (для проверки роста блока в меню редактирования). ignore - сам блок.</summary>
    public bool IsBoxFree(
        Vector3 center,
        Vector3 extents,
        Quaternion rotation,
        PlacedBlock ignore,
        PlacedBlock ignore2 = null)
    {
        if (PlayArea.Instance != null &&
            PlayArea.Instance.IsBelowFloor(center.y - RotatedExtents(rotation, extents).y))
        {
            return false;
        }

        Collider[] overlaps = Physics.OverlapBox(
            center,
            extents * overlapShrink,
            rotation,
            ~0,
            QueryTriggerInteraction.Ignore);

        foreach (Collider collider in overlaps)
        {
            PlacedBlock owner = collider.GetComponentInParent<PlacedBlock>();

            if (owner != null && (owner == ignore || owner == ignore2))
            {
                continue;
            }

            // Блоки, привязанные к этой же стене (окна в проёмах) — не мешают её росту.
            if (ignore != null && owner != null && owner.hostWall == ignore)
            {
                continue;
            }

            if (blockOnAnyCollider || owner != null)
            {
                return false;
            }
        }

        return true;
    }

    private static Vector3 RotatedExtents(Quaternion rotation, Vector3 extents)
    {
        Vector3 axisX = rotation * Vector3.right;
        Vector3 axisY = rotation * Vector3.up;
        Vector3 axisZ = rotation * Vector3.forward;

        return new Vector3(
            Mathf.Abs(axisX.x) * extents.x + Mathf.Abs(axisY.x) * extents.y + Mathf.Abs(axisZ.x) * extents.z,
            Mathf.Abs(axisX.y) * extents.x + Mathf.Abs(axisY.y) * extents.y + Mathf.Abs(axisZ.y) * extents.z,
            Mathf.Abs(axisX.z) * extents.x + Mathf.Abs(axisY.z) * extents.y + Mathf.Abs(axisZ.z) * extents.z);
    }

    public void ClearGhost()
    {
        if (_movingBlock != null)
        {
            _movingBlock.gameObject.SetActive(true);
            _movingBlock = null;
        }

        if (_ghost != null)
        {
            Destroy(_ghost);
        }

        _ghost = null;
        _ghostRenderers = null;
        _selectedIndex = -1;

        ClearModelGrids();
    }

    // ---------- поворот призрака стиком ----------

    /// <summary>Пересчитывает смещения центра и точки привязки под текущий поворот призрака.</summary>
    private void ApplyGhostRotation()
    {
        _obbCenterOffset = _ghostRot * _localCenterOffset;
        _aabbExt = RotatedExtents(_ghostRot, _obbExt);
        _ghostAnchorOffset = _ghostRot * _localAnchorOffset;
    }

    private void ReadRotateSettings()
    {
        Blockselector selector = FindFirstObjectByType<Blockselector>();

        if (selector != null)
        {
            _rotateStep = Mathf.Max(selector.rotateStep, 1f);
            _stickPress = selector.stickPress;
            _stickRelease = selector.stickRelease;
        }

        _stickArmed = false;
    }

    /// <summary>Правый стик влево-вправо крутит призрак вокруг Y так же, как выбранный блок.</summary>
    private void RotateGhostByStick()
    {
        InputDevice inputDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

        if (!inputDevice.isValid ||
            !inputDevice.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick))
        {
            return;
        }

        if (Mathf.Abs(stick.x) < _stickRelease)
        {
            _stickArmed = true;
            return;
        }

        if (!_stickArmed || Mathf.Abs(stick.x) < _stickPress)
        {
            return;
        }

        _stickArmed = false;

        float yaw = _ghostRot.eulerAngles.y;
        float target = Mathf.Round(
            (yaw + Mathf.Sign(stick.x) * _rotateStep) / _rotateStep) * _rotateStep;

        _ghostRot = Quaternion.AngleAxis(
            Mathf.DeltaAngle(yaw, target),
            Vector3.up) * _ghostRot;

        ApplyGhostRotation();
    }

    // ---------- вертикальная сетка вокруг призрака ----------

    /// <summary>На каждом блоке в радиусе gridFocusRadius рисуется только та часть сетки, что лежит вокруг призрака.</summary>
    private void UpdateModelGrids()
    {
        _nowGrids.Clear();

        if (gridFocusRadius > 0f && _ghost != null && _ghost.activeSelf)
        {
            Vector3 center = _ghost.transform.position + _obbCenterOffset;
            Vector3 half = _aabbExt + Vector3.one * gridFocusRadius;

            int count = Physics.OverlapBoxNonAlloc(
                center,
                half,
                _nearBuffer,
                Quaternion.identity,
                placementMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider collider = _nearBuffer[i];

                if (collider == null)
                {
                    continue;
                }

                PlacedBlock placedBlock = collider.GetComponentInParent<PlacedBlock>();

                if (placedBlock == null || placedBlock == _movingBlock)
                {
                    continue;
                }

                VerticalGrid grid = placedBlock.GetComponent<VerticalGrid>();

                if (grid == null)
                {
                    grid = placedBlock.gameObject.AddComponent<VerticalGrid>();
                }

                _nowGrids.Add(grid);
            }
        }

        // Блоки, от которых призрак ушёл дальше радиуса - сетку прячем.
        foreach (VerticalGrid grid in _litGrids)
        {
            if (grid == null || _nowGrids.Contains(grid))
            {
                continue;
            }

            grid.ClearFocus();
            grid.SetGridActive(false);
        }

        _litGrids.Clear();

        if (_nowGrids.Count == 0)
        {
            return;
        }

        Vector3 focusCenter = _ghost.transform.position + _obbCenterOffset;

        foreach (VerticalGrid grid in _nowGrids)
        {
            PlacedBlock placedBlock = grid.GetComponent<PlacedBlock>();

            if (placedBlock != null)
            {
                Bounds localBounds = placedBlock.LocalBounds;

                if (localBounds.size.sqrMagnitude > 1e-6f)
                {
                    grid.SetBounds(localBounds.center, localBounds.size);
                }
                else
                {
                    grid.ClearBounds();
                }
            }

            grid.SetFocusBox(focusCenter, _ghostRot, _obbExt * 2f, gridFocusRadius);
            grid.SetGridActive(true);

            _litGrids.Add(grid);
        }
    }

    private void ClearModelGrids()
    {
        foreach (VerticalGrid grid in _litGrids)
        {
            if (grid == null)
            {
                continue;
            }

            grid.ClearFocus();
            grid.SetGridActive(false);
        }

        _litGrids.Clear();
    }

    // ---------- призрак и проверка места ----------

    /// <summary>Ставит призрак на конец луча. Возвращает true, если место подходит.</summary>
    private bool UpdateGhostPose()
    {
        Ray ray = rightRay.GetPointerRay();

        bool grounded;
        Vector3 pivot;
        bool hasHit = false;

        if (Physics.Raycast(
            ray,
            out RaycastHit hit,
            maxDistance,
            placementMask,
            QueryTriggerInteraction.Ignore))
        {
            hasHit = true;

            Vector3 normal = hit.normal;

            Vector3 axisX = _ghostRot * Vector3.right;
            Vector3 axisY = _ghostRot * Vector3.up;
            Vector3 axisZ = _ghostRot * Vector3.forward;

            float support =
                Mathf.Abs(Vector3.Dot(normal, axisX)) * _obbExt.x +
                Mathf.Abs(Vector3.Dot(normal, axisY)) * _obbExt.y +
                Mathf.Abs(Vector3.Dot(normal, axisZ)) * _obbExt.z;

            // Точка привязки модели ставится в точку луча, затем блок отодвигается от поверхности вплотную.
            Vector3 center = hit.point - _ghostAnchorOffset;
            Vector3 push = normal * (support - Vector3.Dot(center - hit.point, normal));

            // Жёсткая привязка (верх / низ / справа / слева): грань привязки встаёт точно в точку луча по своей оси.
            // Привязка "центр" работает как раньше: блок всегда ставится вплотную к поверхности.
            if (_ghostAnchorOffset.sqrMagnitude > 1e-8f)
            {
                Vector3 axisA = _ghostAnchorOffset.normalized;

                if (Mathf.Abs(Vector3.Dot(axisA, normal)) > 0.9f)
                {
                    push = Vector3.zero;
                }
                else
                {
                    push -= axisA * Vector3.Dot(push, axisA);
                }
            }

            center += push;

            // Врезка: утопить элемент внутрь стены (для окон и т.п.).
            // Окно: ставим в середину толщины стены. Для остальных - прежняя врезка embedDepth.
            if (SelectedIsWindow())
            {
                PlacedBlock wallHit = hit.collider.GetComponentInParent<PlacedBlock>();

                if (wallHit != null && wallHit != _movingBlock && wallHit.IsThicknessFace(normal))
                {
                    center += normal * Vector3.Dot(wallHit.WorldCenter - center, normal);
                }
            }

            if (snapToGrid && gridSize > 0.0001f)
            {
                center = SnapCenter(center, normal);
            }

            // Карниз: доводим позицию под боковую грань перекрытия.
            BuildElement ghostElement = SelectedPrefab != null
                ? SelectedPrefab.GetComponent<BuildElement>()
                : null;

            if (ghostElement != null && ghostElement.type == BuildElementType.InterfloorCornice)
            {
                BuildElement parentElement = hit.collider.GetComponentInParent<BuildElement>();

                if (parentElement != null && parentElement.type == BuildElementType.Overlap)
                {
                    BuildingSnapper.SnapCorniceToOverlapSide(
                        normal,
                        hit.collider,
                        _obbExt,
                        ref center);
                }
            }

            pivot = center - _obbCenterOffset;
            grounded = true;
        }
        else
        {
            Vector3 end = ray.GetPoint(maxDistance);

            pivot = end - _ghostAnchorOffset - _obbCenterOffset;
            grounded = allowPlaceInAir;
        }

        _ghost.transform.SetPositionAndRotation(pivot, _ghostRot);

        if (!grounded)
        {
            return false;
        }

        if (!ValidateAttachment(SelectedPrefab, hasHit, hit))
        {
            return false;
        }

        Vector3 worldCenter = pivot + _obbCenterOffset;

        if (PlayArea.Instance != null &&
            PlayArea.Instance.IsBelowFloor(worldCenter.y - _aabbExt.y))
        {
            return false;
        }

        // Стена, к которой крепимся, пересекаться с окном может (оно в неё врезается).
        PlacedBlock attachParent = hasHit
            ? hit.collider.GetComponentInParent<PlacedBlock>()
            : null;

        _attachTarget = attachParent;
        _attachNormal = hasHit ? hit.normal : Vector3.up;

        Collider[] overlaps = Physics.OverlapBox(
            worldCenter,
            _obbExt * overlapShrink,
            _ghostRot,
            ~0,
            QueryTriggerInteraction.Ignore);

        foreach (Collider collider in overlaps)
        {
            if (_attachTarget != null &&
                collider.GetComponentInParent<PlacedBlock>() == _attachTarget)
            {
                continue;
            }

            if (blockOnAnyCollider || collider.GetComponentInParent<PlacedBlock>() != null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Привязка к сетке: по осям вдоль поверхности к сетке привязывается угол габаритов блока
    /// (его грани ложатся на линии сетки), по оси контакта положение не меняется.
    /// </summary>
    private Vector3 SnapCenter(Vector3 center, Vector3 normal)
    {
        Vector3 min = center - _aabbExt;

        if (Mathf.Abs(normal.x) < 0.5f)
        {
            min.x = Mathf.Round(min.x / gridSize) * gridSize;
        }

        if (Mathf.Abs(normal.y) < 0.5f)
        {
            min.y = Mathf.Round(min.y / gridSize) * gridSize;
        }

        if (Mathf.Abs(normal.z) < 0.5f)
        {
            min.z = Mathf.Round(min.z / gridSize) * gridSize;
        }

        return min + _aabbExt;
    }

    private void PlaceBlock()
    {
        if (_movingBlock != null)
        {
            PlacedBlock movingBlock = _movingBlock;
            _movingBlock = null;

            movingBlock.transform.SetPositionAndRotation(
                _ghost.transform.position,
                _ghost.transform.rotation);

            movingBlock.gameObject.SetActive(true);

            AttachWindowToWall(movingBlock);

            LastPlaceFrame = Time.frameCount;
            ClearGhost();

            return;
        }

        PlacedBlock block = SpawnBlock(
            _selectedIndex,
            _ghost.transform.position,
            _ghost.transform.rotation);

        if (block == null)
        {
            return;
        }

        AttachWindowToWall(block);

        LastPlaceFrame = Time.frameCount;

        // По ТЗ при нажатии (не удержании) новый призрак не появляется.
        ClearGhost();
    }

    /// <summary>Создаёт настоящий блок из модели с номером index (используют постановка и замена в меню редактирования).</summary>
    public PlacedBlock SpawnBlock(int index, Vector3 position, Quaternion rotation)
    {
        if (models == null ||
            index < 0 ||
            index >= models.Length ||
            models[index].prefab == null)
        {
            return null;
        }

        ModelEntry model = models[index];

        GameObject container = new GameObject(model.displayName);
        container.transform.SetPositionAndRotation(position, rotation);

        PlacedBlock placedBlock = container.AddComponent<PlacedBlock>();
        placedBlock.modelIndex = index;
        placedBlock.anchor = model.defaultAnchor;

        List<string> lockedNames = new List<string>();

        if (globalLockedNames != null)
        {
            lockedNames.AddRange(globalLockedNames);
        }

        if (model.lockedMaterialNames != null)
        {
            lockedNames.AddRange(model.lockedMaterialNames);
        }

        placedBlock.Init(
            model.prefab,
            model.tileX,
            model.tileY,
            model.tileZ,
            model.stretchLimit,
            model.lockedMaterials,
            lockedNames.ToArray());

        return placedBlock;
    }

    /// <summary>Группа модели для замены на похожие: Similar Group, а если пусто - Category.</summary>
    public string GroupOf(int index)
    {
        if (models == null || index < 0 || index >= models.Length)
        {
            return "";
        }

        string group = models[index].similarGroup;

        if (string.IsNullOrWhiteSpace(group))
        {
            group = models[index].category;
        }

        return string.IsNullOrWhiteSpace(group)
            ? ""
            : group.Trim().ToLowerInvariant();
    }

    private void SetGhostColor(Color color)
    {
        if (_ghostMat != null)
        {
            _ghostMat.color = color;
        }
    }

    private static Bounds CalcBounds(Renderer[] renderers)
    {
        if (renderers == null || renderers.Length == 0)
        {
            return new Bounds(Vector3.zero, Vector3.one);
        }

        Bounds bounds = renderers[0].bounds;

        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds;
    }

    // ---------- ввод ----------

    private bool ReadTriggerDown()
    {
        bool held = false;

        InputDevice inputDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

        if (inputDevice.isValid &&
            inputDevice.TryGetFeatureValue(CommonUsages.triggerButton, out bool buttonPressed))
        {
            held = buttonPressed;
        }

        bool down = held && !_prevTrigger;
        _prevTrigger = held;

        return down;
    }

    private bool ReadCancelDown()
    {
        bool held = false;

        InputDevice inputDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);

        if (inputDevice.isValid &&
            inputDevice.TryGetFeatureValue(CommonUsages.secondaryButton, out bool buttonPressed))
        {
            held = buttonPressed;
        }

        bool down = held && !_prevCancel;
        _prevCancel = held;

        return down;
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

    /// <summary>Правила типовой привязки: куда какой элемент может ставиться.</summary>
    private bool ValidateAttachment(GameObject prefab, bool hasHit, RaycastHit hit)
    {
        BuildElement current = prefab != null
            ? prefab.GetComponent<BuildElement>()
            : null;

        if (current == null)
        {
            return true;
        }

        switch (current.type)
        {
            case BuildElementType.Foundation:
                // Только на поверхность со слоем "Ground" и строго внутри границ плоскости.
                if (!hasHit || hit.collider.gameObject.layer != LayerMask.NameToLayer("Ground"))
                {
                    return false;
                }

                if (buildPlane == null)
                {
                    return true;
                }

                Vector3 worldCenter = _ghost.transform.position + _obbCenterOffset;

                return BuildingSnapper.IsInsideBuildPlane(
                    worldCenter,
                    _aabbExt * 2f,
                    buildPlane);

            case BuildElementType.Wall:
            case BuildElementType.Window:
            case BuildElementType.Balcony:
                // Всё, что крепится к другим элементам, — через общий CanAttach.
                if (!hasHit)
                {
                    return false;
                }

                BuildElement parent = hit.collider.GetComponentInParent<BuildElement>();
                if (parent == null || !BuildingSnapper.CanAttach(parent.type, current.type))
                    return false;

                // Стена — только на верхнюю грань фундамента.
                if (current.type == BuildElementType.Wall && parent.type == BuildElementType.Foundation && Vector3.Dot(hit.normal, Vector3.up) < 0.9f)
                {
                    return false;
                }

                if (current.type == BuildElementType.Balcony && Mathf.Abs(hit.normal.y) > 0.1f)
                {
                    return false;
                }

                return true;

            case BuildElementType.Overlap:
                // Перекрытие — только к верхней грани стены или перекрытия.
                if (!hasHit)
                {
                    return false;
                }

                BuildElement overlapParent = hit.collider.GetComponentInParent<BuildElement>();

                if (overlapParent == null)
                {
                    return false;
                }

                if (!BuildingSnapper.CanAttach(overlapParent.type, current.type))
                {
                    return false;
                }

                // Только верхняя грань (нормаль вверх).
                if (Vector3.Dot(hit.normal, Vector3.up) < 0.9f)
                {
                    return false;
                }

                return true;

            case BuildElementType.InterfloorCornice:
                // Только к боковым граням перекрытия.
                if (!hasHit)
                {
                    return false;
                }

                BuildElement corniceParent = hit.collider.GetComponentInParent<BuildElement>();

                if (corniceParent == null)
                {
                    return false;
                }

                if (!BuildingSnapper.CanAttach(corniceParent.type, current.type))
                {
                    return false;
                }

                // Боковая грань: нормаль горизонтальна.
                if (Mathf.Abs(hit.normal.y) > 0.1f)
                {
                    return false;
                }

                return true;

            case BuildElementType.Roof:
                // Только к верхней грани перекрытия.
                if (!hasHit)
                {
                    return false;
                }

                BuildElement roofParent = hit.collider.GetComponentInParent<BuildElement>();

                if (roofParent == null)
                {
                    return false;
                }

                if (!BuildingSnapper.CanAttach(roofParent.type, current.type))
                {
                    return false;
                }

                if (Vector3.Dot(hit.normal, Vector3.up) < 0.9f)
                {
                    return false;
                }

                return true;

            case BuildElementType.Stairs:
                // Лестница: на Plane (внутри границ), фундамент или перекрытие
                if (!hasHit)
                {
                    return false;
                }
                // Вариант 1: ставим прямо на игровую плоскость (как фундамент)
                if (hit.collider.gameObject.layer == LayerMask.NameToLayer("Ground"))
                {
                    if (buildPlane == null)
                    {
                        return true;
                    }
                    Vector3 stairsCenter = _ghost.transform.position + _obbCenterOffset;
                    return BuildingSnapper.IsInsideBuildPlane(stairsCenter, _aabbExt * 2f, buildPlane);
                }

                // Вариант 2: ставим на другой элемент (фундамент или перекрытие — по CanAttach)
                BuildElement stairsParent = hit.collider.GetComponentInParent<BuildElement>();
                if (stairsParent == null || !BuildingSnapper.CanAttach(stairsParent.type, current.type))
                {
                    return false;
                }

                // Только для перекрытия: боковые грани запрещены
                if (stairsParent.type == BuildElementType.Overlap && Vector3.Dot(hit.normal, Vector3.up) < 0.9f)
                {
                    return false;
                }

                return true;

            default:
                return true;
        }
    }

    /// <summary>Если блок — окно и призрак привязан к стене — вырезать в стене проём.</summary>
    private void AttachWindowToWall(PlacedBlock block)
    {
        if (block == null)
        {
            Debug.Log("[Window] block == null");
            return;
        }

        if (_attachTarget == null)
        {
            Debug.Log("[Window] attachTarget пуст: луч попал не в PlacedBlock");
            return;
        }

        BuildElement buildElement = block.GetComponentInChildren<BuildElement>();

        if (buildElement == null)
        {
            Debug.Log("[Window] у окна нет компонента BuildElement");
            return;
        }

        if (buildElement.type != BuildElementType.Window)
        {
            Debug.Log("[Window] тип окна = " + buildElement.type + ", а нужен Window");
            return;
        }

        float margin = 0.01f;

        if (models != null &&
            block.modelIndex >= 0 &&
            block.modelIndex < models.Length)
        {
            margin = models[block.modelIndex].openingMargin;
        }

        // Проём вырезаем только если окно утоплено в торец стены.
        // Окно на верхней/торцевой грани просто ложится на стену без проёма.
        if (_attachTarget.IsThicknessFace(_attachNormal))
        {
            block.AttachToWall(_attachTarget, margin, _attachNormal);
            Debug.Log("[Window] OK, вырезаем проём в: " + _attachTarget.name);
        }
    }
}
