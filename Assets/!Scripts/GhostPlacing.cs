using System.Collections.Generic;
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

    [Header("Вертикальная сетка")]
    [Tooltip("Радиус (м) вокруг призрака, в котором на ближайших моделях показывается вертикальная сетка. 0 - сетка не показывается")]
    public float gridFocusRadius = 1f;

    [Header("Диагностика")]
    [Tooltip("Писать в Console тип правил блока и причину, по которой его нельзя поставить")]
    public bool logRules = true;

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

    // Тип правил текущего блока (стена / окно / дверь / ...), определяется при начале размещения
    private BuildElementType prefabType = BuildElementType.Free;
    private bool attachFlip;        // "несамостоятельный" блок развёрнут на 180° относительно стены (стик)
    private bool surfaceAligned;    // призрак сейчас сам повернулся по поверхности стены
    private string lastReason;

    // Вертикальные сетки на моделях рядом с призраком
    private readonly HashSet<VerticalGrid> litGrids = new HashSet<VerticalGrid>();
    private readonly HashSet<VerticalGrid> nowGrids = new HashSet<VerticalGrid>();
    private readonly Collider[] nearBuffer = new Collider[64];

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

        prefabType = BuildingSnapper.ResolveType(blockPrefab);
        attachFlip = false;
        surfaceAligned = false;
        lastReason = null;
        if (logRules)
        {
            BuildElement be = blockPrefab.GetComponent<BuildElement>();
            Debug.Log("[GhostPlacing] '" + blockPrefab.name + "': тип правил = " + prefabType +
                      (be == null ? " (на префабе нет BuildElement, тип по имени)" : " (BuildElement.type = " + be.type + ")"));
        }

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
        ClearModelGrids();
        surfaceAligned = false;
        attachFlip = false;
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
            if (surfaceAligned)
            {
                // у стены "несамостоятельный" блок сам смотрит наружу; стик разворачивает его на 180°
                attachFlip = !attachFlip;
            }
            else
            {
                float step = Mathf.Max(rotateStep, 1f);
                yaw = Mathf.Repeat(Mathf.Round((yaw + rotateDir * step) / step) * step, 360f);
            }
        }

        bool pressedThisFrame = pressed && !wasPressed;
        wasPressed = pressed;

        // --- ИДЕАЛЬНЫЙ МОМЕНТ ИЗ ЭТАЛОНА: обработка призрака на луче при открытом меню ---
        UI ui = UI.Instance;
        bool overMenu = ui != null && ui.IsOpen && ui.IsPointerOverMenu;

        // Если луч над меню — временно прячем призрак, чтобы не загораживать кнопки
        if (ghost != null && ghost.activeSelf == overMenu)
            ghost.SetActive(!overMenu);
        if (overMenu) ClearModelGrids();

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

        // 2) что под лучом: для "несамостоятельных" блоков это родитель (стена, окно)
        bool hasParent = false;
        BuildElementType parentType = BuildElementType.Foundation;
        if (hit && hitCollider != null)
            hasParent = BuildingSnapper.TryGetElementType(hitCollider, out parentType);

        bool sideFace = hit && Mathf.Abs(normal.y) < 0.7f;
        bool parentFits = hasParent && BuildingSnapper.CanAttach(parentType, prefabType);

        // Окна, двери и прочие декорации на боковой грани стены сами поворачиваются тонкой стороной к стене
        bool aligned = sideFace && parentFits && IsAttachType(prefabType);
        surfaceAligned = aligned;
        float useYaw = aligned ? AlignYawToNormal(normal) : yaw;

        Quaternion rot = Quaternion.Euler(0f, useYaw, 0f);
        // габариты в мировых осях (рамка вокруг повёрнутого призрака) - по ним идёт привязка к сетке
        Vector3 size = RotatedSize(size0, useYaw);

        Vector3 center;
        if (hit)
        {
            // 3) центр блока: от точки касания выходим наружу на полразмера вдоль нормали
            Vector3 absN = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            float offset = Vector3.Dot(size * 0.5f, absN);
            center = point + normal * offset;

            // 4) привязка к сетке. Ось ВДОЛЬ нормали не трогаем: блок лежит ровно на поверхности,
            //    иначе привязка вдавливала его в стену (красный призрак) или отрывала от неё.
            Vector3 local = center - origin;
            bool snapX = true, snapZ = true;
            if (sideFace)
            {
                if (absN.x > 0.7f) snapX = false;
                else if (absN.z > 0.7f) snapZ = false;
                else { snapX = false; snapZ = false; }   // стена стоит под углом - по горизонтали не привязываем
            }

            if (snapX)
            {
                float minX = Mathf.Round((local.x - size.x * 0.5f) / step) * step;
                center.x = origin.x + minX + size.x * 0.5f;
            }
            if (snapZ)
            {
                float minZ = Mathf.Round((local.z - size.z * 0.5f) / step) * step;
                center.z = origin.z + minZ + size.z * 0.5f;
            }

            // Боковая грань - низ блока тоже по сетке. Верхняя - блок лежит ровно на поверхности.
            if (sideFace)
            {
                float minY = Mathf.Round((local.y - size.y * 0.5f) / step) * step;
                center.y = origin.y + minY + size.y * 0.5f;
            }

            // Родитель не считается помехой для своих декораций (окно чуть заходит в стену)
            Transform parentRoot = (parentFits && IsAttachType(prefabType)) ? ModelRoot(hitCollider) : null;

            string reason = null;
            bool notUnderFloor = center.y - size.y * 0.5f >= origin.y - 0.01f;
            if (normal.y <= -0.5f) reason = "нельзя ставить на нижнюю грань";
            else if (!notUnderFloor) reason = "блок оказался бы ниже уровня пола";
            else if (!AttachRulesAllow(hitCollider, normal, center, size, hasParent, parentType, out string attachReason)) reason = attachReason;
            else if (!IsFree(center, size0, rot, parentRoot)) reason = "место занято другим объектом";
            else if (!AllowedByBlock(center, size)) reason = "правила блока: рядом нет подходящей стены";

            valid = reason == null;
            Report(reason);
        }
        else
        {
            // Луч никуда не попал: призрак висит в воздухе и красный
            center = ray.GetPoint(Mathf.Min(holdDistance, maxDistance));
            valid = false;
            Report(null);
        }

        targetCenter = center;
        targetRot = rot;
        targetPos = center - rot * pivotToCenter0;

        ghost.transform.SetPositionAndRotation(targetPos, targetRot);
        ApplyGhostMaterial(valid);
        UpdateModelGrids();
    }

    // "Несамостоятельные" блоки, которые прилипают к стене / окну
    private static bool IsAttachType(BuildElementType type)
    {
        return type == BuildElementType.WallMounted
            || type == BuildElementType.Window
            || type == BuildElementType.Balcony
            || type == BuildElementType.WindowDecor;
    }

    // Угол, при котором тонкая сторона модели (окно, дверь) лежит на стене, а лицо смотрит наружу
    private float AlignYawToNormal(Vector3 normal)
    {
        Vector3 flat = new Vector3(normal.x, 0f, normal.z);
        if (flat.sqrMagnitude < 1e-4f) return yaw;
        flat.Normalize();

        bool thinIsX = size0.x < size0.z;
        float radians = thinIsX ? Mathf.Atan2(-flat.z, flat.x) : Mathf.Atan2(flat.x, flat.z);
        float degrees = radians * Mathf.Rad2Deg + (attachFlip ? 180f : 0f);
        return Mathf.Repeat(Mathf.Round(degrees * 100f) / 100f, 360f);
    }

    private void Report(string reason)
    {
        if (!logRules || reason == lastReason) return;
        lastReason = reason;
        if (reason != null)
            Debug.Log("[GhostPlacing] нельзя поставить '" + (prefab != null ? prefab.name : "?") + "': " + reason);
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

    private bool IsGroundCollider(Collider c)
    {
        if (c == null) return false;
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0 && c.gameObject.layer == groundLayer) return true;
        // сам Build Plane тоже считается землёй (на случай, если слой Ground не создан)
        return c.transform == grid.buildPlane || c.transform.IsChildOf(grid.buildPlane);
    }

    private bool AttachRulesAllow(Collider hitCollider, Vector3 normal, Vector3 center, Vector3 size,
                                  bool hasParent, BuildElementType parentType, out string reason)
    {
        reason = null;
        // нет коллайдера - луч попал в математическую плоскость сетки, то есть в землю
        bool ground = hitCollider == null || IsGroundCollider(hitCollider);

        switch (prefabType)
        {
            case BuildElementType.Foundation:
                // Фундамент - только на землю и целиком внутри Plane
                if (!ground) { reason = "фундамент ставится только на землю"; return false; }
                if (!BuildingSnapper.IsInsideBuildPlane(center, size, grid.buildPlane)) { reason = "фундамент выходит за границы Plane"; return false; }
                return true;

            case BuildElementType.Free:
                // Самостоятельные (лестницы, колонна): родитель не нужен
                return true;

            case BuildElementType.Wall:
                // Стена - только на верхнюю грань фундамента или перекрытия, на пол нельзя
                if (ground) { reason = "стена не ставится на пол: только на фундамент или перекрытие"; return false; }
                if (normal.y <= 0.7f) { reason = "стена ставится только на верхнюю грань фундамента или перекрытия"; return false; }
                if (!hasParent) { reason = Unrecognized(hitCollider); return false; }
                if (!BuildingSnapper.CanAttach(parentType, BuildElementType.Wall)) { reason = "стена не крепится к элементу типа " + parentType; return false; }
                return true;

            case BuildElementType.Overlap:
                // Перекрытие со скриптом Slab проверяет стену само (AllowedByBlock)
                if (slabRules != null) return true;
                goto default;

            default:
                // Окна, балконы, двери, крыши и т.д. - только на стену; наличники и т.п. - только на окно
                if (ground) { reason = prefabType + " не ставится на пол: нужна стена (или окно для наличников)"; return false; }
                if (!hasParent) { reason = Unrecognized(hitCollider); return false; }
                if (!BuildingSnapper.CanAttach(parentType, prefabType)) { reason = prefabType + " не крепится к элементу типа " + parentType; return false; }
                return true;
        }
    }

    private static string Unrecognized(Collider c)
    {
        if (c == null) return "под лучом нет объекта";
        return "объект под лучом '" + c.name + "' не распознан (нет BuildElement, а имя не похоже на стену, фундамент или окно)";
    }

    // Корень модели, которой принадлежит коллайдер: блок, перекрытие или элемент со скриптом BuildElement
    private static Transform ModelRoot(Collider c)
    {
        if (c == null) return null;
        PlacedBlock pb = c.GetComponentInParent<PlacedBlock>();
        if (pb != null) return pb.transform;
        Slab slab = c.GetComponentInParent<Slab>();
        if (slab != null) return slab.transform;
        BuildElement be = c.GetComponentInParent<BuildElement>();
        if (be != null) return be.transform;
        return null;
    }

    // Вертикальная сетка на моделях рядом с призраком: на каждой модели в радиусе gridFocusRadius
    // рисуется только та часть сетки, что лежит вокруг призрака. Когда призрак уходит - сетка гаснет.
    private void UpdateModelGrids()
    {
        nowGrids.Clear();

        if (gridFocusRadius > 0f && ghost != null && ghost.activeSelf)
        {
            Vector3 aabb = RotatedSize(size0, targetRot.eulerAngles.y);
            Vector3 half = aabb * 0.5f + Vector3.one * gridFocusRadius;
            int count = Physics.OverlapBoxNonAlloc(targetCenter, half, nearBuffer, Quaternion.identity,
                                                   rayMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = nearBuffer[i];
                if (c == null || IsGroundCollider(c)) continue;

                Transform root = ModelRoot(c);
                if (root == null) continue;

                VerticalGrid g = root.GetComponent<VerticalGrid>();
                if (g == null) g = root.gameObject.AddComponent<VerticalGrid>();
                nowGrids.Add(g);
            }
        }

        // модели, от которых призрак ушёл дальше радиуса - сетку прячем
        foreach (VerticalGrid g in litGrids)
        {
            if (g == null || nowGrids.Contains(g)) continue;
            g.ClearFocus();
            g.SetGridActive(false);
        }

        litGrids.Clear();
        foreach (VerticalGrid g in nowGrids)
        {
            PlacedBlock pb = g.GetComponent<PlacedBlock>();
            if (pb != null)
            {
                Bounds lb = pb.LocalBounds;
                if (lb.size.sqrMagnitude > 1e-6f) g.SetBounds(lb.center, lb.size);
                else g.ClearBounds();
            }

            g.SetFocusBox(targetCenter, targetRot, size0, gridFocusRadius);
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

    private bool IsFree(Vector3 center, Vector3 size)
    {
        return IsFree(center, size, Quaternion.identity);
    }

    // size - размер коробки в её собственных осях, rotation - поворот коробки (для призрака под любым углом)
    private bool IsFree(Vector3 center, Vector3 size, Quaternion rotation)
    {
        return IsFree(center, size, rotation, null);
    }

    // ignoreRoot - объект, который не считается помехой (родитель для окна, двери и т.д.)
    private bool IsFree(Vector3 center, Vector3 size, Quaternion rotation, Transform ignoreRoot)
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
            if (ignoreRoot != null && c.transform.IsChildOf(ignoreRoot)) continue;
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
        UpdateModelGrids();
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
