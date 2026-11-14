using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;


public class GhostPlacing : MonoBehaviour
{
    public static GhostPlacing Instance { get; private set; }

    [Header("Ссылки (если пусто — найдутся сами)")]
    [SerializeField] private BuildGrid grid;
    [SerializeField] private AppModeManager appMode;

    [Header("Призрак")]
    [Tooltip("Материал призрака, когда блок можно поставить (если пусто — зелёный по умолчанию)")]
    public Material validMaterial;
    [Tooltip("Материал призрака, когда ставить нельзя (если пусто — красный по умолчанию)")]
    public Material invalidMaterial;
    [Tooltip("На каком расстоянии от луча/камеры висит призрак, пока луч никуда не попал")]
    public float holdDistance = 2f;
    [Tooltip("После установки остаться в режиме призрака и ставить следующий блок")]
    public bool keepPlacing = false;

    [Header("Луч")]
    [Tooltip("Используется, если на сцене нет VRHandRay правой руки")]
    public float fallbackMaxDistance = 20f;
    public LayerMask rayMask = ~0;

    // Поворот призрака - те же настройки, что у выбранного блока (берутся из Blockselector при начале размещения)
    private float rotateStep = 30f;
    private float stickPress = 0.6f;
    private float stickRelease = 0.3f;

    private GameObject prefab;

    private Slab slabRules;// правила плиты, если ставим плиту (иначе null)
    private Cornice corniceRules;// правила карниза, если ставим карниз (иначе null)
    private GameObject ghost;
    private Renderer[] ghostRenderers;

    // Габариты и смещение пивота относительно центра при повороте 0° (в мировых осях)
    private Vector3 size0;
    private Vector3 pivotToCenter0;

    private float yaw;
    private bool active;
    private bool valid;
    private int appliedState = -1;

    private Vector3 targetCenter;
    private Vector3 targetPos;
    private Quaternion targetRot = Quaternion.identity;

    private bool wasPressed;
    private bool wasCancel;
    private bool stickArmed = true;

    // Вертикальная сетка вокруг призрака
    private VerticalGrid ghostGrid;
    private bool gridPositioned;

    private VRHandRay rightHand;
    private Material fallbackValid;
    private Material fallbackInvalid;
    private readonly Collider[] overlapBuffer = new Collider[16];

    public bool IsActive => active;
    public int LastPlaceFrame { get; private set; } = -1;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDisable()
    {
        Cancel();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (fallbackValid != null) Destroy(fallbackValid);
        if (fallbackInvalid != null) Destroy(fallbackInvalid);
    }

    public void BeginPlacement(GameObject blockPrefab)
    {
        Cancel();
        if (blockPrefab == null) return;

        if (grid == null) grid = FindFirstObjectByType<BuildGrid>();
        if (grid == null || grid.buildPlane == null)
        {
            Debug.LogError("BuildPlacer: на сцене нет BuildGrid с назначенным Build Plane.");
            return;
        }
        if (appMode == null) appMode = FindFirstObjectByType<AppModeManager>();

        rightHand = null;
        foreach (VRHandRay hand in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
        {
            if (hand.handSide == VRHandRay.Handside.Right) rightHand = hand;
        }

        Blockselector selector = FindFirstObjectByType<Blockselector>();
        if (selector != null)
        {
            rotateStep = Mathf.Max(selector.rotateStep, 1f);
            stickPress = selector.stickPress;
            stickRelease = selector.stickRelease;
        }

        prefab = blockPrefab;
        slabRules = blockPrefab.GetComponent<Slab>();
        corniceRules = blockPrefab.GetComponent<Cornice>();
        ghost = Instantiate(blockPrefab);
        MakeGhost(ghost);
        Measure();
        CreateGhostGrid();

        yaw = 0f;
        valid = false;
        appliedState = -1;
        stickArmed = true;
        active = true;

        ReadInput(IsVR(), out _, out _, out _, out bool pressed, out bool cancel, out _);
        wasPressed = pressed;
        wasCancel = cancel;
    }

    public void Cancel()
    {
        active = false;
        valid = false;
        prefab = null;
        slabRules = null;
        corniceRules = null;
        if (ghost != null) Destroy(ghost);
        ghost = null;
        ghostRenderers = null;
        if (ghostGrid != null) Destroy(ghostGrid.gameObject);
        ghostGrid = null;
        gridPositioned = false;
    }


    private void Update()
    {
        if (!active) return;

        if (ghost == null || prefab == null)
        {
            Cancel();
            return;
        }

        // В режиме наблюдателя (Tab / кнопка B) строить нельзя
        if (appMode != null && appMode.currentMode != AppMode.Build)
        {
            Cancel();
            return;
        }

        bool vr = IsVR();
        ReadInput(vr, out Ray ray, out float maxDistance, out bool hasRay,
                  out bool pressed, out bool cancelHeld, out int rotateDir);

        // Отмена: Y левого контроллера (VR) или ПКМ / Esc (ПК)
        bool cancelPressed = vr ? (cancelHeld && !wasCancel) : CancelPressedDesktop();
        wasCancel = cancelHeld;
        if (cancelPressed)
        {
            Cancel();
            return;
        }

        // Поворот вокруг вертикальной оси - так же, как у выбранного блока: шаг rotateStep, по стику вправо-влево
        if (rotateDir != 0)
        {
            float step = Mathf.Max(rotateStep, 1f);
            yaw = Mathf.Repeat(Mathf.Round((yaw + rotateDir * step) / step) * step, 360f);
        }

        bool pressedThisFrame = pressed && !wasPressed;
        wasPressed = pressed;

        // --- ИДЕАЛЬНЫЙ МОМЕНТ ИЗ ЭТАЛОНА: обработка призрака на луче при открытом меню ---
        UI ui = UI.Instance;
        bool overMenu = ui != null && ui.IsOpen && ui.IsPointerOverMenu;

        // Если луч над меню — временно прячем призрак, чтобы не загораживать кнопки
        if (ghost != null && ghost.activeSelf == overMenu)
            ghost.SetActive(!overMenu);
        if (ghostGrid != null && gridPositioned && ghostGrid.gameObject.activeSelf == overMenu)
            ghostGrid.gameObject.SetActive(!overMenu);

        // Если луч смотрит в меню — выходим, не двигаем призрак и не ставим блок
        if (overMenu) return;

        if (!hasRay) return;

        UpdateGhost(ray, maxDistance);

        // Защита: если курок нажал на кнопку в меню в этом кадре, блок НЕ ставится
        bool menuUsedTrigger = ui != null && ui.LastMenuClickFrame == Time.frameCount;

        if (pressedThisFrame && !menuUsedTrigger && valid)
        {
            Place();
        }
    }


    private bool IsVR()
    {
        if (rightHand == null) return false;
        if (InputManager.Instance != null) return InputManager.Instance.IsVRMode();
        return InputDevices.GetDeviceAtXRNode(XRNode.RightHand).isValid;
    }

    private void ReadInput(bool vr, out Ray ray, out float maxDistance, out bool hasRay,
                           out bool pressed, out bool cancelHeld, out int rotateDir)
    {
        ray = default;
        hasRay = false;
        pressed = false;
        cancelHeld = false;
        rotateDir = 0;
        maxDistance = rightHand != null ? rightHand.maxDistance : fallbackMaxDistance;

        if (vr)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (!device.isValid) return;

            ray = rightHand.GetPointerRay();
            hasRay = true;

            bool triggerButton = device.TryGetFeatureValue(CommonUsages.triggerButton, out bool triggerDigital) && triggerDigital;
            bool triggerAxis = device.TryGetFeatureValue(CommonUsages.trigger, out float triggerValue) && triggerValue >= 0.75f;
            pressed = triggerButton || triggerAxis;

            // Отмена размещения: Y левого контроллера (secondaryButton левой руки)
            InputDevice leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            cancelHeld = leftDevice.isValid &&
                         leftDevice.TryGetFeatureValue(CommonUsages.secondaryButton, out bool yButton) && yButton;

            rotateDir = RightPointer.ReadRotateStep(ref stickArmed, stickPress, stickRelease);
            return;
        }

        //Клавa+мышь
        Camera cam = Camera.main;
        if (cam == null || Mouse.current == null) return;

        // InputManager лочит курсор в центре экрана — тогда "курсор" это центр.
        // Если курсор разлочен, берём реальную позицию мыши.
        Vector2 screenPoint = Cursor.lockState == CursorLockMode.Locked
            ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
            : Mouse.current.position.ReadValue();

        ray = cam.ScreenPointToRay(screenPoint);
        hasRay = true;
        pressed = Mouse.current.leftButton.isPressed;

        rotateDir = RightPointer.ReadRotateStep(ref stickArmed, stickPress, stickRelease);
    }

    private static bool CancelPressedDesktop()
    {
        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) return true;
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
    }

    // Призрак: позиция, привязка к сетке, проверка места

    private void UpdateGhost(Ray ray, float maxDistance)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        // габариты в мировых осях (рамка вокруг повёрнутого призрака) - по ним идёт привязка к сетке
        Vector3 size = RotatedSize(size0, yaw);

        float step = Mathf.Max(grid.gridStep, 0.001f);
        Vector3 origin = grid.buildPlane.position;

        // 1) куда смотрит луч: физика, а если коллайдера нет - математическая плоскость сетки
        bool hit = false;
        Vector3 point = default;
        Vector3 normal = Vector3.up;
        Collider hitCollider = null;

        if (Physics.Raycast(ray, out RaycastHit h, maxDistance, rayMask, QueryTriggerInteraction.Ignore))
        {
            hit = true;
            point = h.point;
            normal = h.normal;
            hitCollider = h.collider;
        }
        else
        {
            Plane plane = new Plane(Vector3.up, origin);
            if (plane.Raycast(ray, out float enter) && enter <= maxDistance)
            {
                hit = true;
                point = ray.GetPoint(enter);
                normal = Vector3.up;
            }
        }

        // Карниз: призрак сам встаёт сбоку у конца стены (правила и поза - в Cornice)
        if (hit && corniceRules != null)
        {
            UpdateCorniceGhost(point);
            return;
        }

        Vector3 center;
        if (hit)
        {
            // 2) центр блока: от точки касания выходим наружу на полразмера вдоль нормали
            Vector3 absN = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            float offset = Vector3.Dot(size * 0.5f, absN);
            center = point + normal * offset;

            // 3) привязка: угол габаритов блока ложится на линии сетки (работает для любых размеров и углов)
            Vector3 local = center - origin;
            float minX = Mathf.Round((local.x - size.x * 0.5f) / step) * step;
            float minZ = Mathf.Round((local.z - size.z * 0.5f) / step) * step;
            center.x = origin.x + minX + size.x * 0.5f;
            center.z = origin.z + minZ + size.z * 0.5f;

            // Боковая грань - низ блока тоже по сетке. Верхняя - блок лежит ровно на поверхности.
            if (Mathf.Abs(normal.y) < 0.7f)
            {
                float minY = Mathf.Round((local.y - size.y * 0.5f) / step) * step;
                center.y = origin.y + minY + size.y * 0.5f;
            }

            bool notUnderFloor = center.y - size.y * 0.5f >= origin.y - 0.01f;
            bool baseValid = normal.y > -0.5f && notUnderFloor && IsFree(center, size0, rot) && AllowedByBlock(center, size);

            // Этап 7: правила постановки (самостоятельные / крепятся на стену / на окно ...)
            valid = baseValid && AttachRulesAllow(hitCollider, normal, center, size);
        }
        else
        {
            // Луч никуда не попал: призрак висит в воздухе и красный
            center = ray.GetPoint(Mathf.Min(holdDistance, maxDistance));
            valid = false;
        }

        targetCenter = center;
        targetRot = rot;
        targetPos = center - rot * pivotToCenter0;

        ghost.transform.SetPositionAndRotation(targetPos, targetRot);
        ApplyGhostMaterial(valid);
        SyncGhostGrid();
    }

    // Габариты AABB прямоугольника size (в осях призрака) после поворота вокруг Y на yawDeg
    private static Vector3 RotatedSize(Vector3 s, float yawDeg)
    {
        float r = yawDeg * Mathf.Deg2Rad;
        float c = Mathf.Abs(Mathf.Cos(r));
        float sn = Mathf.Abs(Mathf.Sin(r));
        return new Vector3(c * s.x + sn * s.z, s.y, sn * s.x + c * s.z);
    }

    // ---------- правила постановки (этап 7) ----------

    // Тип элемента, на который навели луч: BuildElement, а у перекрытия (Slab) - Overlap
    private static bool TryGetElementType(Collider c, out BuildElementType type)
    {
        type = BuildElementType.Foundation;
        if (c == null) return false;

        BuildElement element = c.GetComponentInParent<BuildElement>();
        if (element != null)
        {
            type = element.type;
            return true;
        }
        if (c.GetComponentInParent<Slab>() != null)
        {
            type = BuildElementType.Overlap;
            return true;
        }
        return false;
    }

    private bool IsGroundCollider(Collider c)
    {
        if (c == null) return false;
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0 && c.gameObject.layer == groundLayer) return true;
        // сам Build Plane тоже считается землёй (на случай, если слой Ground не создан)
        return c.transform == grid.buildPlane || c.transform.IsChildOf(grid.buildPlane);
    }

    private bool AttachRulesAllow(Collider hitCollider, Vector3 normal, Vector3 center, Vector3 size)
    {
        BuildElement current = prefab != null ? prefab.GetComponent<BuildElement>() : null;
        if (current == null) return true;   // у префаба нет правил - достаточно базовой проверки

        switch (current.type)
        {
            case BuildElementType.Foundation:
                // Фундамент - только на землю и целиком внутри Plane
                return IsGroundCollider(hitCollider)
                    && BuildingSnapper.IsInsideBuildPlane(center, size, grid.buildPlane);

            case BuildElementType.Free:
                // Самостоятельные (лестницы, колонна): родитель не нужен
                return true;

            case BuildElementType.Wall:
                // Стена - только на верхнюю грань фундамента или перекрытия
                return normal.y > 0.7f
                    && TryGetElementType(hitCollider, out BuildElementType wallParent)
                    && BuildingSnapper.CanAttach(wallParent, BuildElementType.Wall);

            case BuildElementType.Overlap:
                // Перекрытие со скриптом Slab проверяет стену само (AllowedByBlock)
                if (slabRules != null) return true;
                goto default;

            default:
                // Окна, балконы, двери, крыши и т.д. - только на стену; наличники и т.п. - только на окно
                return TryGetElementType(hitCollider, out BuildElementType parent)
                    && BuildingSnapper.CanAttach(parent, current.type);
        }
    }

    private void CreateGhostGrid()
    {
        if (ghostGrid != null) Destroy(ghostGrid.gameObject);

        GameObject go = new GameObject("GhostVerticalGrid");
        ghostGrid = go.AddComponent<VerticalGrid>();

        // шаг и цвет берём у сетки префаба, если она там есть - размеры сетки не меняются
        VerticalGrid source = prefab != null ? prefab.GetComponentInChildren<VerticalGrid>() : null;
        if (source != null) ghostGrid.CopySettingsFrom(source);

        // центр - центр габаритов призрака, оси - оси призрака
        ghostGrid.SetBounds(Vector3.zero, size0);
        ghostGrid.SetGridActive(true);
        go.SetActive(false);   // включится после первого позиционирования, чтобы не мелькать в начале координат
        gridPositioned = false;
    }

    private void SyncGhostGrid()
    {
        if (ghostGrid == null) return;
        ghostGrid.transform.SetPositionAndRotation(targetCenter, targetRot);
        if (!gridPositioned)
        {
            gridPositioned = true;
            ghostGrid.gameObject.SetActive(ghost != null && ghost.activeSelf);
        }
    }

    private bool IsFree(Vector3 center, Vector3 size)
    {
        return IsFree(center, size, Quaternion.identity);
    }

    // size - размер коробки в её собственных осях, rotation - поворот коробки (для призрака под любым углом)
    private bool IsFree(Vector3 center, Vector3 size, Quaternion rotation)
    {
        // чуть уменьшаем коробку, чтобы касание гранями не считалось пересечением
        Vector3 half = Vector3.Max(size * 0.5f - Vector3.one * 0.01f, Vector3.one * 0.001f);
        int count = Physics.OverlapBoxNonAlloc(center, half, overlapBuffer, rotation,
                                               rayMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = overlapBuffer[i];
            if (c == null) continue;
            if (c.transform.IsChildOf(grid.buildPlane)) continue; // сам пол не мешает
            return false;
        }
        return true;
    }

    // Призрак карниза: ставится сбоку у конца стены в той позе, в которой карниз потом и останется (какая грань и какой конец — по точке прицеливания).
    // Нельзя — красный у луча
    private void UpdateCorniceGhost(Vector3 aimPoint)
    {
        if (corniceRules.TryGetPlacement(aimPoint, true, out _, out _, out _, out Vector3 center, out float placedYaw))
        {
            targetRot = Quaternion.Euler(0f, placedYaw, 0f);
            targetCenter = center;
            valid = IsFree(center, corniceRules.SizeAtYaw(placedYaw));
        }
        else
        {
            targetRot = Quaternion.Euler(0f, yaw, 0f);
            targetCenter = aimPoint + Vector3.up * (size0.y * 0.5f);
            valid = false;
        }

        targetPos = targetCenter - targetRot * pivotToCenter0;
        ghost.transform.SetPositionAndRotation(targetPos, targetRot);
        ApplyGhostMaterial(valid);
        SyncGhostGrid();
    }

    // Блоки со своими правилами могут запретить установку
    private bool AllowedByBlock(Vector3 center, Vector3 size)
    {
        if (slabRules == null) return true;
        return slabRules.CanPlaceAt(new Bounds(center, size));
    }

    private void Place()
    {
        LastPlaceFrame = Time.frameCount;
        GameObject block = Instantiate(prefab, targetPos, targetRot);

        // Добавляем наш компонент PlacedBlock, если его нет в префабе
        PlacedBlock pb = block.GetComponent<PlacedBlock>();
        if (pb == null && slabRules == null && corniceRules == null)
        {
            pb = block.AddComponent<PlacedBlock>();
            // Инициализируем базовыми параметрами (моделька, дефолтный якорь и т.д.)
            pb.Init(prefab, true, false, true, 0.5f, null, null);
        }

        // Без коллайдера блок нельзя выбрать лучом
        if (block.GetComponentInChildren<Collider>() == null)
        {
            BoxCollider box = block.AddComponent<BoxCollider>();
            Vector3 s = block.transform.lossyScale;
            box.center = block.transform.InverseTransformPoint(targetCenter);
            box.size = new Vector3(
                size0.x / Mathf.Max(Mathf.Abs(s.x), 0.0001f),
                size0.y / Mathf.Max(Mathf.Abs(s.y), 0.0001f),
                size0.z / Mathf.Max(Mathf.Abs(s.z), 0.0001f));
        }

        if (!keepPlacing)
            Cancel();
    }

    private void MakeGhost(GameObject g)
    {
        // Призрак — только картинка: никаких скриптов, физики и коллайдеров
        foreach (MonoBehaviour mb in g.GetComponentsInChildren<MonoBehaviour>())
        {
            mb.enabled = false;
            Destroy(mb);
        }
        foreach (Collider c in g.GetComponentsInChildren<Collider>())
            c.enabled = false;
        foreach (Rigidbody rb in g.GetComponentsInChildren<Rigidbody>())
            rb.isKinematic = true;

        ghostRenderers = g.GetComponentsInChildren<Renderer>();
    }

    // Габариты считаем один раз при повороте 0°, потом просто крутим на 90°
    private void Measure()
    {
        ghost.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        bool has = false;
        Bounds bounds = default;
        foreach (Renderer r in ghostRenderers)
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;

            if (!has)
            {
                bounds = r.bounds;
                has = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        if (!has)
            bounds = new Bounds(Vector3.up * 0.1f, Vector3.one * 0.2f);

        size0 = bounds.size;
        pivotToCenter0 = bounds.center - ghost.transform.position;
    }

    private void ApplyGhostMaterial(bool isValid)
    {
        int state = isValid ? 1 : 0;
        if (state == appliedState) return;
        appliedState = state;

        Material material = GetGhostMaterial(isValid);
        foreach (Renderer r in ghostRenderers)
        {
            if (r == null) continue;
            Material[] materials = new Material[Mathf.Max(r.sharedMaterials.Length, 1)];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            r.sharedMaterials = materials;
        }
    }

    private Material GetGhostMaterial(bool isValid)
    {
        Material given = isValid ? validMaterial : invalidMaterial;
        if (given != null) return given;

        if (isValid)
        {
            if (fallbackValid == null) fallbackValid = CreateGhostMaterial(new Color(0.2f, 0.9f, 0.3f, 0.5f));
            return fallbackValid;
        }

        if (fallbackInvalid == null) fallbackInvalid = CreateGhostMaterial(new Color(0.95f, 0.2f, 0.2f, 0.5f));
        return fallbackInvalid;
    }

    private static Material CreateGhostMaterial(Color color)
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        Material material = new Material(shader);
        material.color = color;
        return material;
    }

}
