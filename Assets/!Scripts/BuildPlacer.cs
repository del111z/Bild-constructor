using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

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
        [TextArea(2, 6)] public string description = "";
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
    }

    [Header("Неизменяемые материалы для ВСЕХ моделей (по части названия)")]
    public string[] globalLockedNames = { "glass", "стекло" };

    [Header("Модели (кнопки в меню создаются автоматически)")]
    public ModelEntry[] models;

    [Header("Ссылки")]
    [Tooltip("Если пусто - найдётся VRHandRay с Handside = Right.")]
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

    private GameObject ghost;
    private Renderer[] ghostRenderers;
    private Material ghostMat;
    private int selectedIndex = -1;
    private Quaternion ghostRot = Quaternion.identity;
    private Vector3 obbExt;               // половинные размеры габаритов вдоль осей самого призрака
    private Vector3 obbCenterOffset;      // от пивота призрака до центра габаритов (в мире)
    private Vector3 ghostAnchorOffset;    // от центра габаритов до точки привязки (в мире)
    private Vector3 aabbExt;              // половинные размеры мирового AABB (для привязки к сетке)
    private PlacedBlock movingBlock;      // блок, который сейчас переносится (скрыт, пока виден призрак)
    private bool prevTrigger;
    private bool prevCancel;

    // Поворот призрака стиком - те же настройки, что у выбранного блока (берутся из Blockselector)
    private float rotateStep = 30f;
    private float stickPress = 0.6f;
    private float stickRelease = 0.3f;
    private bool stickArmed;
    private Vector3 localCenterOffset;    // центр габаритов от пивота в осях модели (до поворота)
    private Vector3 localAnchorOffset;    // точка привязки от центра габаритов в осях модели (до поворота)

    // Вертикальные сетки на блоках рядом с призраком
    private readonly HashSet<VerticalGrid> litGrids = new HashSet<VerticalGrid>();
    private readonly HashSet<VerticalGrid> nowGrids = new HashSet<VerticalGrid>();
    private readonly Collider[] nearBuffer = new Collider[64];

    public bool HasGhost => ghost != null;

    /// <summary>
    /// Номер модели, которая сейчас лежит в МБС (меню быстрого строительства), или -1.
    /// Пока он не -1, призрак сам появляется на конце луча и остаётся после каждой постановки.
    /// </summary>
    public int QuickIndex { get; private set; } = -1;

    /// <summary>Кадр, в котором был поставлен блок (чтобы тот же Trigger не выбрал его сразу).</summary>
    public int LastPlaceFrame { get; private set; } = -1;

    private void Start()
    {
        if (Mainmenu.Instance == null)
        {
            Debug.LogError("[BuildPlacer] В сцене нет Mainmenu.");
            return;
        }
        if (models == null) return;

        for (int i = 0; i < models.Length; i++)
        {
            int index = i;
            ModelEntry m = models[i];
            Mainmenu.Instance.AddItem(new MenuItemData
            {
                title = m.displayName,
                modelIndex = index,
                category = m.category,
                icon = m.icon,
                preview = m.preview,
                description = m.description,
                onBuild = () =>
                {
                    SelectModel(index);
                    Mainmenu.Instance.Close();   // меню закрывается, чтобы был виден призрак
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

        // отмена размещения: Y левого контроллера. Если блок лежит в МБС, Y убирает его и оттуда
        if (cancel && (ghost != null || QuickIndex >= 0))
        {
            bool moving = movingBlock != null;      // отмена переноса блока МБС не трогает
            ClearGhost();
            if (!moving) QuickIndex = -1;
            return;
        }

        if (ghost == null)
        {
            // МБС: следующий призрак появляется сам (поворот сохраняется, лицом к игроку он встаёт только при выборе в меню)
            if (QuickIndex >= 0 && movingBlock == null && !SpawnGhostFor(QuickIndex, false))
                QuickIndex = -1;
            if (ghost == null) return;
        }
        if (rightRay == null) FindRightRay();
        if (rightRay == null) return;

        // луч над меню: призрак скрыт, Trigger принадлежит меню
        Mainmenu menu = Mainmenu.Instance;
        EditMenu edit = EditMenu.Instance;
        QuickBuildMenu quick = QuickBuildMenu.Instance;
        bool overMenu = (menu != null && menu.IsOpen && menu.IsPointerOverMenu)
                     || (edit != null && edit.IsOpen && edit.IsPointerOverMenu)
                     || (quick != null && quick.IsPointerOver);
        if (ghost.activeSelf == overMenu) ghost.SetActive(!overMenu);
        if (overMenu)
        {
            ClearModelGrids();
            return;
        }

        RotateGhostByStick();
        bool valid = UpdateGhostPose();
        UpdateModelGrids();
        SetGhostColor(valid ? validColor : invalidColor);

        bool menuUsedTrigger = (menu != null && menu.LastMenuClickFrame == Time.frameCount)
                            || (edit != null && edit.LastMenuClickFrame == Time.frameCount)
                            || (quick != null && quick.LastClickFrame == Time.frameCount);
        if (down && !menuUsedTrigger && valid) PlaceBlock();
    }

    // ---------- выбор модели ----------

    /// <summary>Обычный выбор модели в меню: один призрак, после постановки исчезает. Режим МБС выключается.</summary>
    public void SelectModel(int index)
    {
        QuickIndex = -1;
        SpawnGhostFor(index, true);
    }

    /// <summary>Модель положена в МБС: призрак на конце луча, после постановки остаётся и появляется снова.</summary>
    public void StartQuickBuild(int index)
    {
        if (!SpawnGhostFor(index, true)) return;
        QuickIndex = index;
    }

    /// <summary>Убрать модель из МБС (Y, крестик в окне МБС). Призрак исчезает.</summary>
    public void EndQuickBuild()
    {
        if (QuickIndex < 0) return;
        QuickIndex = -1;
        if (movingBlock == null) ClearGhost();
    }

    /// <summary>Создаёт призрак модели. faceToPlayer - встать лицом к игроку (шаг 90°); иначе сохраняется прежний поворот.</summary>
    private bool SpawnGhostFor(int index, bool faceToPlayer)
    {
        if (models == null || index < 0 || index >= models.Length) return false;
        if (models[index].prefab == null)
        {
            Debug.LogWarning("[BuildPlacer] У модели \"" + models[index].displayName + "\" не назначен prefab.");
            return false;
        }

        ClearGhost();
        selectedIndex = index;

        ghost = Instantiate(models[index].prefab, Vector3.zero, Quaternion.identity);
        ghost.name = models[index].displayName + " (ghost)";
        ghostRenderers = ghost.GetComponentsInChildren<Renderer>();

        // габариты считаем при нулевом положении и повороте
        Bounds b = CalcBounds(ghostRenderers);

        // Начальный поворот призрака: лицом к игроку, привязан к ортогональной сетке (шаг 90°)
        if (faceToPlayer)
        {
            Vector3 forward = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
            forward.y = 0f;
            float playerYaw = forward.sqrMagnitude > 0.001f
                ? Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg
                : 0f;
            float snappedYaw = Mathf.Repeat(Mathf.Round((playerYaw + 180f) / 90f) * 90f, 360f);
            ghostRot = Quaternion.Euler(0f, snappedYaw, 0f);
        }
        obbExt = b.extents;
        localCenterOffset = b.center;
        localAnchorOffset = CornerOffset(models[index].defaultAnchor, b.extents);
        ApplyGhostRotation();
        ReadRotateSettings();

        FinishGhostSetup();
        return true;
    }

    /// <summary>Отключает коллайдеры призрака, красит его призрачным материалом.</summary>
    private void FinishGhostSetup()
    {
        foreach (var c in ghost.GetComponentsInChildren<Collider>()) c.enabled = false;

        if (ghostMat == null)
        {
            Material src = ghostMaterial;
            if (src == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                src = new Material(sh);
            }
            ghostMat = new Material(src);
        }
        foreach (var r in ghostRenderers)
        {
            if (r is LineRenderer) continue;
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                mats[i] = ghostMat;
                r.SetPropertyBlock(null, i);     // убираем покраску блока, иначе она перебьёт цвет призрака
            }
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
        if (block == null) return;
        ClearGhost();                                   // если уже был призрак или перенос - сбросить

        Bounds lb = block.LocalBounds;
        Transform bt = block.transform;
        Vector3 sc = bt.localScale;
        ghostRot = bt.rotation;
        obbExt = Vector3.Scale(lb.extents, new Vector3(Mathf.Abs(sc.x), Mathf.Abs(sc.y), Mathf.Abs(sc.z)));
        localCenterOffset = Vector3.Scale(lb.center, sc);
        localAnchorOffset = Vector3.Scale(CornerOffset(block.anchor, lb.extents), sc);
        ApplyGhostRotation();
        ReadRotateSettings();

        ghost = Instantiate(block.gameObject, bt.position, bt.rotation);   // копия всей группы как есть
        ghost.name = block.name + " (ghost)";
        PlacedBlock ghostData = ghost.GetComponent<PlacedBlock>();
        if (ghostData != null) Destroy(ghostData);
        foreach (Transform child in ghost.transform)
            if (child.name == "SelectionOutline") Destroy(child.gameObject);

        ghostRenderers = ghost.GetComponentsInChildren<Renderer>();
        FinishGhostSetup();

        movingBlock = block;
        selectedIndex = block.modelIndex;
        block.gameObject.SetActive(false);              // оригинал скрыт, пока виден призрак
    }

    /// <summary>Смещение точки привязки от центра габаритов (в осях самой модели).</summary>
    private static Vector3 CornerOffset(EditAnchor a, Vector3 e)
    {
        switch (a)
        {
            case EditAnchor.Center: return Vector3.zero;
            case EditAnchor.TopCenter: return new Vector3(0f, e.y, 0f);
            case EditAnchor.RightCenter: return new Vector3(e.x, 0f, 0f);
            case EditAnchor.LeftCenter: return new Vector3(-e.x, 0f, 0f);
            default: return new Vector3(0f, -e.y, 0f);
        }
    }

    /// <summary>Свободен ли объём (для проверки роста блока в меню редактирования). ignore - сам блок.</summary>
    public bool IsBoxFree(Vector3 center, Vector3 extents, Quaternion rotation, PlacedBlock ignore)
    {
        if (PlayArea.Instance != null && PlayArea.Instance.IsBelowFloor(center.y - RotatedExtents(rotation, extents).y)) return false;
        Collider[] overlaps = Physics.OverlapBox(center, extents * overlapShrink, rotation, ~0, QueryTriggerInteraction.Ignore);
        foreach (var c in overlaps)
        {
            PlacedBlock owner = c.GetComponentInParent<PlacedBlock>();
            if (owner != null && owner == ignore) continue;
            if (blockOnAnyCollider || owner != null) return false;
        }
        return true;
    }

    private static Vector3 RotatedExtents(Quaternion rot, Vector3 e)
    {
        Vector3 ax = rot * Vector3.right, ay = rot * Vector3.up, az = rot * Vector3.forward;
        return new Vector3(
            Mathf.Abs(ax.x) * e.x + Mathf.Abs(ay.x) * e.y + Mathf.Abs(az.x) * e.z,
            Mathf.Abs(ax.y) * e.x + Mathf.Abs(ay.y) * e.y + Mathf.Abs(az.y) * e.z,
            Mathf.Abs(ax.z) * e.x + Mathf.Abs(ay.z) * e.y + Mathf.Abs(az.z) * e.z);
    }

    public void ClearGhost()
    {
        if (movingBlock != null)                        // перенос отменён - блок остаётся на старом месте
        {
            movingBlock.gameObject.SetActive(true);
            movingBlock = null;
        }
        if (ghost != null) Destroy(ghost);
        ghost = null;
        ghostRenderers = null;
        selectedIndex = -1;
        ClearModelGrids();
    }

    // ---------- поворот призрака стиком ----------

    /// <summary>Пересчитывает смещения центра и точки привязки под текущий поворот призрака.</summary>
    private void ApplyGhostRotation()
    {
        obbCenterOffset = ghostRot * localCenterOffset;
        aabbExt = RotatedExtents(ghostRot, obbExt);
        ghostAnchorOffset = ghostRot * localAnchorOffset;
    }

    private void ReadRotateSettings()
    {
        Blockselector selector = FindFirstObjectByType<Blockselector>();
        if (selector != null)
        {
            rotateStep = Mathf.Max(selector.rotateStep, 1f);
            stickPress = selector.stickPress;
            stickRelease = selector.stickRelease;
        }
        stickArmed = false;     // пока стик не вернётся к центру, поворота нет (чтобы не крутнуть сразу после выбора в меню)
    }

    /// <summary>Правый стик влево-вправо крутит призрак вокруг Y так же, как выбранный блок.</summary>
    private void RotateGhostByStick()
    {
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!dev.isValid || !dev.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)) return;

        if (Mathf.Abs(stick.x) < stickRelease) { stickArmed = true; return; }
        if (!stickArmed || Mathf.Abs(stick.x) < stickPress) return;
        stickArmed = false;

        float yaw = ghostRot.eulerAngles.y;
        float target = Mathf.Round((yaw + Mathf.Sign(stick.x) * rotateStep) / rotateStep) * rotateStep;
        ghostRot = Quaternion.AngleAxis(Mathf.DeltaAngle(yaw, target), Vector3.up) * ghostRot;
        ApplyGhostRotation();
    }

    // ---------- вертикальная сетка вокруг призрака ----------

    /// <summary>На каждом блоке в радиусе gridFocusRadius рисуется только та часть сетки, что лежит вокруг призрака.</summary>
    private void UpdateModelGrids()
    {
        nowGrids.Clear();

        if (gridFocusRadius > 0f && ghost != null && ghost.activeSelf)
        {
            Vector3 center = ghost.transform.position + obbCenterOffset;
            Vector3 half = aabbExt + Vector3.one * gridFocusRadius;
            int count = Physics.OverlapBoxNonAlloc(center, half, nearBuffer, Quaternion.identity,
                                                   placementMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = nearBuffer[i];
                if (c == null) continue;

                PlacedBlock pb = c.GetComponentInParent<PlacedBlock>();
                if (pb == null || pb == movingBlock) continue;

                VerticalGrid g = pb.GetComponent<VerticalGrid>();
                if (g == null) g = pb.gameObject.AddComponent<VerticalGrid>();
                nowGrids.Add(g);
            }
        }

        // блоки, от которых призрак ушёл дальше радиуса - сетку прячем
        foreach (VerticalGrid g in litGrids)
        {
            if (g == null || nowGrids.Contains(g)) continue;
            g.ClearFocus();
            g.SetGridActive(false);
        }

        litGrids.Clear();
        if (nowGrids.Count == 0) return;

        Vector3 focusCenter = ghost.transform.position + obbCenterOffset;
        foreach (VerticalGrid g in nowGrids)
        {
            PlacedBlock pb = g.GetComponent<PlacedBlock>();
            if (pb != null)
            {
                Bounds lb = pb.LocalBounds;
                if (lb.size.sqrMagnitude > 1e-6f) g.SetBounds(lb.center, lb.size);
                else g.ClearBounds();
            }

            g.SetFocusBox(focusCenter, ghostRot, obbExt * 2f, gridFocusRadius);
            g.SetGridActive(true);
            litGrids.Add(g);
        }
    }

    private void ClearModelGrids()
    {
        foreach (VerticalGrid g in litGrids)
        {
            if (g == null) continue;
            g.ClearFocus();
            g.SetGridActive(false);
        }
        litGrids.Clear();
    }

    // ---------- призрак и проверка места ----------

    /// <summary>Ставит призрак на конец луча. Возвращает true, если место подходит.</summary>
    private bool UpdateGhostPose()
    {
        Ray ray = rightRay.GetPointerRay();
        bool grounded;
        Vector3 pivot;

        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, placementMask, QueryTriggerInteraction.Ignore))
        {
            Vector3 n = hit.normal;
            Vector3 ax = ghostRot * Vector3.right, ay = ghostRot * Vector3.up, az = ghostRot * Vector3.forward;
            float support = Mathf.Abs(Vector3.Dot(n, ax)) * obbExt.x
                          + Mathf.Abs(Vector3.Dot(n, ay)) * obbExt.y
                          + Mathf.Abs(Vector3.Dot(n, az)) * obbExt.z;
            // точка привязки модели ставится в точку луча, затем блок отодвигается от поверхности вплотную
            Vector3 center = hit.point - ghostAnchorOffset;
            Vector3 push = n * (support - Vector3.Dot(center - hit.point, n));

            // Жёсткая привязка (верх / низ / справа / слева): грань привязки встаёт точно в точку луча по своей оси
            // и не выталкивается из поверхности. Если она "смотрит" не в ту сторону, блок уйдёт внутрь объекта и покраснеет.
            // Привязка "центр" работает как раньше: блок всегда ставится вплотную к поверхности.
            if (ghostAnchorOffset.sqrMagnitude > 1e-8f)
            {
                Vector3 axisA = ghostAnchorOffset.normalized;
                if (Mathf.Abs(Vector3.Dot(axisA, n)) > 0.9f) push = Vector3.zero;   // поверхность вдоль оси привязки
                else push -= axisA * Vector3.Dot(push, axisA);                      // поверхность сбоку: прижимаем, ось привязки не трогаем
            }
            center += push;
            if (snapToGrid && gridSize > 0.0001f) center = SnapCenter(center, n);
            pivot = center - obbCenterOffset;
            grounded = true;
        }
        else
        {
            Vector3 end = ray.GetPoint(maxDistance);
            pivot = end - ghostAnchorOffset - obbCenterOffset;
            grounded = allowPlaceInAir;
        }

        ghost.transform.SetPositionAndRotation(pivot, ghostRot);
        if (!grounded) return false;

        Vector3 worldCenter = pivot + obbCenterOffset;
        if (PlayArea.Instance != null && PlayArea.Instance.IsBelowFloor(worldCenter.y - aabbExt.y)) return false;   // под полом (у Plane нет толщины)
        Collider[] overlaps = Physics.OverlapBox(worldCenter, obbExt * overlapShrink,
            ghostRot, ~0, QueryTriggerInteraction.Ignore);
        foreach (var c in overlaps)
        {
            if (blockOnAnyCollider || c.GetComponentInParent<PlacedBlock>() != null) return false;
        }
        return true;
    }

    /// <summary>
    /// Привязка к сетке: по осям вдоль поверхности к сетке привязывается угол габаритов блока
    /// (его грани ложатся на линии сетки), по оси контакта положение не меняется.
    /// </summary>
    private Vector3 SnapCenter(Vector3 center, Vector3 n)
    {
        Vector3 min = center - aabbExt;
        if (Mathf.Abs(n.x) < 0.5f) min.x = Mathf.Round(min.x / gridSize) * gridSize;
        if (Mathf.Abs(n.y) < 0.5f) min.y = Mathf.Round(min.y / gridSize) * gridSize;
        if (Mathf.Abs(n.z) < 0.5f) min.z = Mathf.Round(min.z / gridSize) * gridSize;
        return min + aabbExt;
    }

    private void PlaceBlock()
    {
        if (movingBlock != null)                        // перенос: тот же блок встаёт на новое место
        {
            PlacedBlock mb = movingBlock;
            movingBlock = null;
            mb.transform.SetPositionAndRotation(ghost.transform.position, ghost.transform.rotation);
            mb.gameObject.SetActive(true);
            LastPlaceFrame = Time.frameCount;
            ClearGhost();
            return;
        }

        PlacedBlock block = SpawnBlock(selectedIndex, ghost.transform.position, ghost.transform.rotation);
        if (block == null) return;
        LastPlaceFrame = Time.frameCount;

        // МБС: призрак остаётся на луче, можно ставить такие же блоки дальше
        if (QuickIndex >= 0) return;

        // по ТЗ при нажатии (не удержании) новый призрак не появляется
        ClearGhost();
    }

    /// <summary>Создаёт настоящий блок из модели с номером index (используют постановка и замена в меню редактирования).</summary>
    public PlacedBlock SpawnBlock(int index, Vector3 position, Quaternion rotation)
    {
        if (models == null || index < 0 || index >= models.Length || models[index].prefab == null) return null;

        ModelEntry m = models[index];
        GameObject container = new GameObject(m.displayName);
        container.transform.SetPositionAndRotation(position, rotation);

        PlacedBlock pb = container.AddComponent<PlacedBlock>();
        pb.modelIndex = index;
        pb.anchor = m.defaultAnchor;
        var lockedNames = new System.Collections.Generic.List<string>();
        if (globalLockedNames != null) lockedNames.AddRange(globalLockedNames);
        if (m.lockedMaterialNames != null) lockedNames.AddRange(m.lockedMaterialNames);
        pb.Init(m.prefab, m.tileX, m.tileY, m.tileZ, m.stretchLimit,
            m.lockedMaterials, lockedNames.ToArray());                  // внутри создаётся первая копия префаба
        return pb;
    }

    /// <summary>Группа модели для замены на похожие: Similar Group, а если пусто - Category.</summary>
    public string GroupOf(int index)
    {
        if (models == null || index < 0 || index >= models.Length) return "";
        string g = models[index].similarGroup;
        if (string.IsNullOrWhiteSpace(g)) g = models[index].category;
        return string.IsNullOrWhiteSpace(g) ? "" : g.Trim().ToLowerInvariant();
    }

    private void SetGhostColor(Color c)
    {
        if (ghostMat != null) ghostMat.color = c;
    }

    private static Bounds CalcBounds(Renderer[] rs)
    {
        if (rs == null || rs.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    // ---------- ввод ----------

    private bool ReadTriggerDown()
    {
        bool held = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool b)) held = b;
        bool down = held && !prevTrigger;
        prevTrigger = held;
        return down;
    }

    private bool ReadCancelDown()
    {
        bool held = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.secondaryButton, out bool b)) held = b;   // Y
        bool down = held && !prevCancel;
        prevCancel = held;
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
}