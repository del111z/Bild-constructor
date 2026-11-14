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

    private const float StickPress = 0.65f;
    private const float StickRelease = 0.3f;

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
    private bool wasGrip;
    private bool stickReady = true;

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

        prefab = blockPrefab;
        slabRules = blockPrefab.GetComponent<Slab>();
        corniceRules = blockPrefab.GetComponent<Cornice>();
        ghost = Instantiate(blockPrefab);
        MakeGhost(ghost);
        Measure();

        yaw = 0f;
        valid = false;
        appliedState = -1;
        stickReady = true;
        active = true;

        ReadInput(IsVR(), out _, out _, out _, out bool pressed, out bool grip, out _);
        wasPressed = pressed;
        wasGrip = grip;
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
                  out bool pressed, out bool grip, out int rotateStep);

        bool cancelPressed = vr ? (grip && !wasGrip) : CancelPressedDesktop();
        wasGrip = grip;
        if (cancelPressed)
        {
            Cancel();
            return;
        }

        if (rotateStep != 0)
            yaw = Mathf.Repeat(yaw + 90f * rotateStep, 360f);

        bool pressedThisFrame = pressed && !wasPressed;
        wasPressed = pressed;

        // --- ИДЕАЛЬНЫЙ МОМЕНТ ИЗ ЭТАЛОНА: обработка призрака на луче при открытом меню ---
        UI ui = UI.Instance;
        bool overMenu = ui != null && ui.IsOpen && ui.IsPointerOverMenu;

        // Если луч над меню — временно прячем призрак, чтобы не загораживать кнопки
        if (ghost != null && ghost.activeSelf == overMenu)
            ghost.SetActive(!overMenu);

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
                           out bool pressed, out bool grip, out int rotateStep)
    {
        ray = default;
        hasRay = false;
        pressed = false;
        grip = false;
        rotateStep = 0;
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

            bool gripButton = device.TryGetFeatureValue(CommonUsages.gripButton, out bool gripDigital) && gripDigital;
            bool gripAxis = device.TryGetFeatureValue(CommonUsages.grip, out float gripValue) && gripValue >= 0.75f;
            grip = gripButton || gripAxis;

            if (device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick))
            {
                if (Mathf.Abs(stick.x) < StickRelease)
                    stickReady = true;
                else if (stickReady && Mathf.Abs(stick.x) > StickPress)
                {
                    rotateStep = stick.x > 0f ? 1 : -1;
                    stickReady = false;
                }
            }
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

        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            rotateStep = 1;

        float scroll = Mouse.current.scroll.ReadValue().y;
        if (scroll > 0.1f) rotateStep = 1;
        else if (scroll < -0.1f) rotateStep = -1;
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
        bool swapXZ = Mathf.RoundToInt(yaw / 90f) % 2 != 0;
        Vector3 size = swapXZ ? new Vector3(size0.z, size0.y, size0.x) : size0;

        float step = Mathf.Max(grid.gridStep, 0.001f);
        Vector3 origin = grid.buildPlane.position;

        // 1) куда смотрит луч: физика, а если коллайдера нет — математическая плоскость сетки
        bool hit = false;
        Vector3 point = default;
        Vector3 normal = Vector3.up;

        if (Physics.Raycast(ray, out RaycastHit h, maxDistance, rayMask, QueryTriggerInteraction.Ignore))
        {
            hit = true;
            point = h.point;
            normal = h.normal;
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

        // Карниз: призрак сам встаёт сбоку у конца стены (правила и поза — в Cornice)
        if (hit && corniceRules != null)
        {
            UpdateCorniceGhost(point);
            return;
        }

        Vector3 center;
        if (hit)
        {
            // 2) центр блока: от точки касания выходим наружу на полразмера вдоль нормали
            //    (на полу блок встаёт на пол, у боковой грани — рядом с соседом)
            Vector3 absN = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            float offset = Vector3.Dot(size * 0.5f, absN);
            center = point + normal * offset;

            // 3) привязка: угол блока ложится на линии сетки (работает для любых размеров блока)
            Vector3 local = center - origin;
            float minX = Mathf.Round((local.x - size.x * 0.5f) / step) * step;
            float minZ = Mathf.Round((local.z - size.z * 0.5f) / step) * step;
            center.x = origin.x + minX + size.x * 0.5f;
            center.z = origin.z + minZ + size.z * 0.5f;

            // Если целимся в боковую грань — низ блока тоже по сетке.
            // Если в верхнюю — блок лежит ровно на поверхности (блоки высотой 0.1 стопкой не ломаются).
            if (Mathf.Abs(normal.y) < 0.7f)
            {
                float minY = Mathf.Round((local.y - size.y * 0.5f) / step) * step;
                center.y = origin.y + minY + size.y * 0.5f;
            }

            //bool notUnderFloor = center.y - size.y * 0.5f >= origin.y - 0.01f;
            //valid = normal.y > -0.5f && notUnderFloor && IsFree(center, size);

            bool notUnderFloor = center.y - size.y * 0.5f >= origin.y - 0.01f;
            bool baseValid = normal.y > -0.5f && notUnderFloor && IsFree(center, size) && AllowedByBlock(center, size);

            // Проверяем тип элемента из компонента BuildElement
            BuildElement currentElement = prefab != null ? prefab.GetComponent<BuildElement>() : null;

            if (currentElement != null && currentElement.type == BuildElementType.Foundation)
            {
                // 1. Проверяем, что фундамент строго внутри границ Plane
                bool isOnPlane = BuildingSnapper.IsInsideBuildPlane(center, size, grid.buildPlane);

                // 2. Проверяем, куда именно попал луч (через Physics.Raycast)
                bool hitValidSurface = false;
                if (Physics.Raycast(ray, out RaycastHit hitInfo, maxDistance, rayMask, QueryTriggerInteraction.Ignore))
                {
                    // Разрешаем ставить фундамент ТОЛЬКО на объект со слоем "Ground" (наш Plane)
                    if (hitInfo.collider.gameObject.layer == LayerMask.NameToLayer("Ground"))
                    {
                        hitValidSurface = true;
                    }
                }
                // Фундамент зелёный только если он на Plane, внутри границ и на правильной поверхности
                valid = baseValid && isOnPlane && hitValidSurface;
            }
            else if (currentElement != null && currentElement.type == BuildElementType.Wall)
            {
                // Логика для Стены: может крепиться ТОЛЬКО к Foundation или другой Wall через CanAttach
                bool hitValidParent = false;
                if (Physics.Raycast(ray, out RaycastHit hitInfo, maxDistance, rayMask, QueryTriggerInteraction.Ignore))
                {
                    BuildElement hitElement = hitInfo.collider.GetComponentInParent<BuildElement>();
                    if (hitElement != null)
                    {
                        if (BuildingSnapper.CanAttach(hitElement.type, currentElement.type))
                        {
                            hitValidParent = true;
                        }
                    }
                }

                valid = baseValid && hitValidParent;
            }
            else if (currentElement != null && currentElement.type == BuildElementType.Window)
            {
                // Логика для Окна: может крепиться ТОЛЬКО к Wall через CanAttach
                bool hitValidParent = false;
                if (Physics.Raycast(ray, out RaycastHit hitInfo, maxDistance, rayMask, QueryTriggerInteraction.Ignore))
                {
                    BuildElement hitElement = hitInfo.collider.GetComponentInParent<BuildElement>();
                    if (hitElement != null)
                    {
                        if (BuildingSnapper.CanAttach(hitElement.type, currentElement.type))
                        {
                            hitValidParent = true;
                        }
                    }
                }

                valid = baseValid && hitValidParent;
            }
            /* else if (currentElement != null && currentElement.type == BuildElementType.Overlap)
            {
                // Логика для Перекрытия (Overlab): может крепиться ТОЛЬКО к Wall через CanAttach
                bool hitValidParent = false;
                if (Physics.Raycast(ray, out RaycastHit hitInfo, maxDistance, rayMask, QueryTriggerInteraction.Ignore))
                {
                    BuildElement hitElement = hitInfo.collider.GetComponentInParent<BuildElement>();
                    if (hitElement != null)
                    {
                        if (BuildingSnapper.CanAttach(hitElement.type, currentElement.type))
                        {
                            hitValidParent = true;
                        }
                    }
                }

                valid = baseValid && hitValidParent;
            } */
            else
            {
                // Для остальных моделей (стен и т.д.) пока оставляем базовую проверку
                valid = baseValid;
            } 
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
    }

    private bool IsFree(Vector3 center, Vector3 size)
    {
        // чуть уменьшаем коробку, чтобы касание гранями не считалось пересечением
        Vector3 half = Vector3.Max(size * 0.5f - Vector3.one * 0.01f, Vector3.one * 0.001f);
        int count = Physics.OverlapBoxNonAlloc(center, half, overlapBuffer, Quaternion.identity,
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
