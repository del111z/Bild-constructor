using UnityEngine;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

/// <summary>
/// Этап 8: ручки для растягивания выбранного объекта через правый Grip.
/// - когда объект выбран (правый Trigger), у центра каждой его грани появляется кружок-ручка (6 штук: по две на ось);
/// - навести на ручку правым лучом (или поднести к ней правую руку) и зажать правый Grip;
/// - пока Grip зажат, ведём ручку: блок растягивается/сужается по этой оси, противоположная грань стоит на месте;
/// - шаг размера тот же, что у кнопок +/- в меню редактирования (EditMenu.sizeStep);
/// - правила те же, что у размеров в меню: копирование по галочкам (tileX/Y/Z), предел растягивания (stretchLimit),
///   проверка соседей и максимальный размер (PlacedBlock.MaxSize) - всё это делает PlacedBlock.SetAxisFromFace;
/// - левый контроллер и движение игрока не трогаются: пока Grip зажат, можно спокойно ходить, ручка идёт за лучом.
/// Скрипт создаётся сам. Можно добавить вручную на любой объект сцены.
/// </summary>
public class ResizeHandles : MonoBehaviour
{
    public static ResizeHandles Instance { get; private set; }

    [Header("Ссылки (если пусто - найдутся сами)")]
    public VRHandRay rightRay;
    public Blockselector selector;
    public Transform head;

    [Header("Вид ручек")]
    [Tooltip("Минимальный радиус кружка, м.")]
    public float handleRadius = 0.07f;
    [Tooltip("Кружки растут с расстоянием до них (чтобы их было видно издалека). Радиус = расстояние * это число.")]
    public float distanceScale = 0.03f;
    public float maxHandleRadius = 0.35f;
    [Tooltip("Насколько ручка отодвинута от грани, м.")]
    public float handleOffset = 0.12f;
    public Color colorX = new Color(0.05f, 0.15f, 0.40f, 1f);
    public Color colorY = new Color(0.05f, 0.15f, 0.40f, 1f);
    public Color colorZ = new Color(0.05f, 0.15f, 0.40f, 1f);
    public Color hoverColor = Color.white;
    public Color activeColor = new Color(1.00f, 0.90f, 0.20f, 1f);
    public Color blockedColor = new Color(1.00f, 0.15f, 0.15f, 1f);
    public float stemWidth = 0.012f;

    [Header("Захват")]
    [Tooltip("Во сколько раз зона наведения лучом больше кружка.")]
    public float rayPickMultiplier = 2f;
    [Tooltip("Во сколько раз зона захвата рукой (контроллер рядом с ручкой) больше кружка.")]
    public float handGrabMultiplier = 2.5f;
    public float maxRayDistance = 20f;
    [Tooltip("Правый Grip: порог для случая, когда у контроллера нет кнопки gripButton, а только ось grip.")]
    public float gripThreshold = 0.6f;

    [Header("Размеры")]
    [Tooltip("Шаг размера, м. Если в сцене есть EditMenu - берётся её sizeStep.")]
    public float stepFallback = 0.2f;
    public float minSize = 0.1f;

    /// <summary>Ручка сейчас тянется (в это время блок не вращается и не удаляется).</summary>
    public bool IsDragging
    {
        get { return _activeHandleIndex >= 0; }
    }

    private class Handle
    {
        public int axis;            // 0 - X, 1 - Y, 2 - Z (оси самого блока)
        public int sign;            // +1 / -1 - с какой стороны
        public GameObject go;
        public Renderer rend;
        public Material mat;
        public LineRenderer stem;
        public Vector3 center;      // мировое положение ручки в этом кадре
        public float radius;
        public bool visible;
    }

    private readonly Handle[] _handles = new Handle[6];
    private PlacedBlock _block;
    private Material _baseMaterial;
    private bool _subscribed;

    private int _hoveredHandleIndex = -1;
    private int _activeHandleIndex = -1;
    private bool _isHoverByHand;

    private bool _prevGrip;

    // состояние растягивания
    private bool _dragByHand;
    private Vector3 _axisOrigin;
    private Vector3 _axisDirection;    // ось, вдоль которой тянем (мир, фиксируется в начале)
    private float _initialAxisParameter; // положение захвата на оси в начале
    private float _startSize;
    private float _lastRequestedSize = float.NaN;
    private float _blockedUntil;
    private int _blockedHandleIndex = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindFirstObjectByType<ResizeHandles>() != null)
        {
            return;
        }

        if (FindFirstObjectByType<Blockselector>() == null)
        {
            return;
        }

        new GameObject("ResizeHandles").AddComponent<ResizeHandles>();
    }

    // ---------- жизненный цикл ----------

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (selector != null && _subscribed)
        {
            selector.SelectionChanged -= OnSelectionChanged;
        }

        for (int i = 0; i < _handles.Length; i++)
        {
            if (_handles[i] != null && _handles[i].go != null)
            {
                Destroy(_handles[i].go);
            }
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void ResolveRefs()
    {
        if (selector == null)
        {
            selector = FindFirstObjectByType<Blockselector>();
        }

        if (rightRay == null)
        {
            foreach (VRHandRay ray in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
            {
                if (ray.handSide == VRHandRay.HandSide.Right)
                {
                    rightRay = ray;
                    break;
                }
            }
        }

        if (head == null && Camera.main != null)
        {
            head = Camera.main.transform;
        }

        if (selector != null && !_subscribed)
        {
            selector.SelectionChanged += OnSelectionChanged;
            _subscribed = true;
            _block = selector.Selected;
        }
    }

    private void OnSelectionChanged(PlacedBlock newBlock)
    {
        EndDrag();
        _block = newBlock;
    }

    // ---------- главный цикл ----------

    private void LateUpdate()
    {
        if (selector == null || rightRay == null || head == null || !_subscribed)
        {
            ResolveRefs();
        }

        bool isGripHeld = ReadGrip();
        bool isGripDown = isGripHeld && !_prevGrip;
        _prevGrip = isGripHeld;

        // блок удалён, скрыт (идёт перенос) или не выбран - ручек нет
        bool isUsable = _block != null
            && _block.gameObject.activeInHierarchy
            && selector != null
            && selector.Selected == _block;

        if (!isUsable)
        {
            if (_activeHandleIndex >= 0)
            {
                EndDrag();
            }

            _hoveredHandleIndex = -1;
            HideAll();
            return;
        }

        EnsureHandles();
        UpdateHandlePositions();

        if (_activeHandleIndex >= 0)
        {
            if (!isGripHeld)
            {
                EndDrag();
            }
            else
            {
                Drag();
            }
        }
        else
        {
            UpdateHover();
            if (isGripDown && _hoveredHandleIndex >= 0)
            {
                BeginDrag(_hoveredHandleIndex);
            }
        }

        UpdateVisuals();
    }

    // ---------- ручки: создание и положение ----------

    private void EnsureHandles()
    {
        if (_handles[0] != null && _handles[0].go != null)
        {
            return;
        }

        if (_baseMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            _baseMaterial = new Material(shader);
        }

        for (int i = 0; i < 6; i++)
        {
            Handle handle = new Handle { axis = i / 2, sign = (i % 2 == 0) ? 1 : -1 };

            GameObject gameObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            gameObject.name = "ResizeHandle_" + "XYZ"[handle.axis] + (handle.sign > 0 ? "+" : "-");

            Collider collider = gameObject.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);     // без коллайдера: не мешает лучу выбора и проверкам места
            }

            handle.go = gameObject;
            handle.rend = gameObject.GetComponent<Renderer>();
            handle.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            handle.rend.receiveShadows = false;

            handle.mat = new Material(_baseMaterial);
            handle.rend.sharedMaterial = handle.mat;

            GameObject stemObject = new GameObject("Stem");
            stemObject.transform.SetParent(gameObject.transform, false);

            LineRenderer lineRenderer = stemObject.AddComponent<LineRenderer>();
            lineRenderer.useWorldSpace = true;
            lineRenderer.positionCount = 2;
            lineRenderer.material = handle.mat;
            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;

            handle.stem = lineRenderer;
            _handles[i] = handle;
        }
    }

    private void HideAll()
    {
        for (int i = 0; i < _handles.Length; i++)
        {
            Handle handle = _handles[i];
            if (handle == null || handle.go == null)
            {
                continue;
            }

            if (handle.go.activeSelf)
            {
                handle.go.SetActive(false);
            }

            handle.visible = false;
        }
    }

    private static Vector3 AxisVector(int axis)
    {
        return axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
    }

    /// <summary>Мировое направление наружу от грани (с учётом поворота и отражения блока).</summary>
    private Vector3 OutwardWorld(int axis, int sign)
    {
        return _block.transform.TransformVector(AxisVector(axis) * sign).normalized;
    }

    private void UpdateHandlePositions()
    {
        Bounds localBounds = _block.LocalBounds;
        Transform blockTransform = _block.transform;

        for (int i = 0; i < 6; i++)
        {
            Handle handle = _handles[i];
            Vector3 faceLocal = localBounds.center + AxisVector(handle.axis) * (handle.sign * localBounds.extents[handle.axis]);
            Vector3 faceWorld = blockTransform.TransformPoint(faceLocal);
            Vector3 direction = OutwardWorld(handle.axis, handle.sign);

            handle.center = faceWorld + direction * handleOffset;

            float distance = head != null ? Vector3.Distance(head.position, handle.center) : 3f;
            handle.radius = Mathf.Clamp(distance * distanceScale, handleRadius, maxHandleRadius);

            handle.go.transform.position = handle.center;
            handle.go.transform.rotation = Quaternion.identity;
            handle.go.transform.localScale = Vector3.one * (handle.radius * 2f);

            handle.stem.widthMultiplier = stemWidth;
            handle.stem.SetPosition(0, faceWorld);
            handle.stem.SetPosition(1, handle.center);

            if (!handle.go.activeSelf)
            {
                handle.go.SetActive(true);
            }

            handle.visible = true;
        }
    }

    // ---------- наведение ----------

    private bool IsPointerOverMenu()
    {
        Mainmenu mainmenu = Mainmenu.Instance;
        if (mainmenu != null && mainmenu.IsOpen && mainmenu.IsPointerOverMenu)
        {
            return true;
        }

        EditMenu editMenu = EditMenu.Instance;
        if (editMenu != null && editMenu.IsOpen && editMenu.IsPointerOverMenu)
        {
            return true;
        }

        return false;
    }

    private void UpdateHover()
    {
        _hoveredHandleIndex = -1;
        _isHoverByHand = false;
        if (rightRay == null)
        {
            return;
        }

        // 1) рука рядом с ручкой - важнее луча
        Vector3 handPosition = rightRay.transform.position;
        float bestHandDistance = float.MaxValue;

        for (int i = 0; i < 6; i++)
        {
            float distance = Vector3.Distance(handPosition, _handles[i].center);
            if (distance <= _handles[i].radius * handGrabMultiplier && distance < bestHandDistance)
            {
                bestHandDistance = distance;
                _hoveredHandleIndex = i;
                _isHoverByHand = true;
            }
        }

        if (_hoveredHandleIndex >= 0)
        {
            return;
        }

        // 2) луч проходит рядом с ручкой (на меню луч не работает с ручками)
        if (IsPointerOverMenu())
        {
            return;
        }

        Ray ray = rightRay.GetPointerRay();
        float bestScore = float.MaxValue;

        for (int i = 0; i < 6; i++)
        {
            Vector3 toCenter = _handles[i].center - ray.origin;
            float projection = Vector3.Dot(toCenter, ray.direction);

            if (projection <= 0f || projection > maxRayDistance)
            {
                continue;
            }

            float offset = (toCenter - ray.direction * projection).magnitude;
            float tolerance = _handles[i].radius * rayPickMultiplier;

            if (offset > tolerance)
            {
                continue;
            }

            // ручка за моделью (дальняя грань) лучом не берётся
            if (Physics.Raycast(ray, out RaycastHit hit, projection - _handles[i].radius, ~0, QueryTriggerInteraction.Ignore))
            {
                continue;
            }

            float score = offset / tolerance;
            if (score < bestScore)
            {
                bestScore = score;
                _hoveredHandleIndex = i;
            }
        }
    }

    // ---------- растягивание ----------

    private float GetStep()
    {
        EditMenu editMenu = EditMenu.Instance;
        float step = editMenu != null ? editMenu.sizeStep : stepFallback;
        return step > 0.0001f ? step : 0.2f;
    }

    private void BeginDrag(int index)
    {
        Handle handle = _handles[index];
        _axisOrigin = handle.center;
        _axisDirection = OutwardWorld(handle.axis, handle.sign);
        _dragByHand = _isHoverByHand;

        // луч почти вдоль оси - захват не определить, ждём следующего нажатия
        if (!TryReadParameter(out float parameter))
        {
            return;
        }

        _initialAxisParameter = parameter;
        _startSize = _block.GetSize()[handle.axis];
        _lastRequestedSize = float.NaN;
        _activeHandleIndex = index;
        Haptic(0.35f, 0.04f);
    }

    private void EndDrag()
    {
        if (_activeHandleIndex >= 0)
        {
            Haptic(0.15f, 0.03f);
        }

        _activeHandleIndex = -1;
        _lastRequestedSize = float.NaN;
    }

    private void Drag()
    {
        Handle handle = _handles[_activeHandleIndex];

        // луч сейчас почти вдоль оси - держим как есть
        if (!TryReadParameter(out float parameter))
        {
            return;
        }

        float step = GetStep();
        float delta = parameter - _initialAxisParameter;
        float requestedSize = _startSize + Mathf.Round(delta / step) * step;
        requestedSize = Mathf.Clamp(
            Mathf.Round(requestedSize * 1000f) / 1000f,
            minSize,
            PlacedBlock.MaxSize);

        if (!float.IsNaN(_lastRequestedSize) && Mathf.Abs(requestedSize - _lastRequestedSize) < 0.0005f)
        {
            return;
        }

        _lastRequestedSize = requestedSize;

        float sizeBefore = _block.GetSize()[handle.axis];
        ResizeResult result = _block.SetAxisFromFace(handle.axis, handle.sign, requestedSize);

        if (result == ResizeResult.Ok)
        {
            if (selector != null)
            {
                selector.RebuildOutline();
            }

            // "щелчок" на каждом шаге
            if (Mathf.Abs(_block.GetSize()[handle.axis] - sizeBefore) > 0.0005f)
            {
                Haptic(0.25f, 0.02f);
            }
        }
        else
        {
            _blockedHandleIndex = _activeHandleIndex;
            _blockedUntil = Time.time + 0.3f;
            Haptic(0.6f, 0.06f);
        }

        EditMenu editMenu = EditMenu.Instance;
        if (editMenu != null)
        {
            editMenu.ReportExternalResize(result);
        }
    }

    /// <summary>
    /// Где сейчас "захват" на оси ручки (в метрах вдоль оси наружу).
    /// Рука - проекция положения контроллера, луч - ближайшая к лучу точка оси.
    /// </summary>
    private bool TryReadParameter(out float parameter)
    {
        parameter = 0f;
        if (rightRay == null)
        {
            return false;
        }

        if (_dragByHand)
        {
            return ReadHandParameter(out parameter);
        }

        Ray ray = rightRay.GetPointerRay();
        Vector3 u = _axisDirection;
        Vector3 v = ray.direction;
        Vector3 w0 = _axisOrigin - ray.origin;

        float b = Vector3.Dot(u, v);
        float d = Vector3.Dot(u, w0);
        float e = Vector3.Dot(v, w0);
        float denominator = 1f - b * b;

        // луч почти вдоль оси - положение не определено
        if (denominator < 0.02f)
        {
            return false;
        }

        parameter = (b * e - d) / denominator;
        float distanceAlongRay = (e - b * d) / denominator;

        return distanceAlongRay > 0f;
    }

    private bool ReadHandParameter(out float parameter)
    {
        parameter = Vector3.Dot(rightRay.transform.position - _axisOrigin, _axisDirection);
        return true;
    }

    // ---------- вид ----------

    private void UpdateVisuals()
    {
        for (int i = 0; i < 6; i++)
        {
            Handle handle = _handles[i];
            Color baseColor = handle.axis == 0 ? colorX : handle.axis == 1 ? colorY : colorZ;
            Color color = baseColor;

            if (i == _blockedHandleIndex && Time.time < _blockedUntil)
            {
                color = blockedColor;
            }
            else if (i == _activeHandleIndex)
            {
                color = activeColor;
            }
            else if (_activeHandleIndex < 0 && i == _hoveredHandleIndex)
            {
                color = Color.Lerp(baseColor, hoverColor, 0.7f);
            }

            handle.mat.color = color;
            handle.stem.startColor = handle.stem.endColor = color;

            // пока тянем одну ручку, остальные приглушены
            if (_activeHandleIndex >= 0 && i != _activeHandleIndex)
            {
                Color dimmed = Color.Lerp(color, Color.gray, 0.65f);
                handle.mat.color = dimmed;
                handle.stem.startColor = handle.stem.endColor = dimmed;
            }
        }
    }

    // ---------- ввод ----------

    private bool ReadGrip()
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!device.isValid)
        {
            return false;
        }

        if (device.TryGetFeatureValue(CommonUsages.gripButton, out bool isPressed))
        {
            return isPressed;
        }

        if (device.TryGetFeatureValue(CommonUsages.grip, out float gripValue))
        {
            return gripValue > gripThreshold;
        }

        return false;
    }

    private void Haptic(float amplitude, float duration)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!device.isValid)
        {
            return;
        }

        if (device.TryGetHapticCapabilities(out HapticCapabilities capabilities) && capabilities.supportsImpulse)
        {
            device.SendHapticImpulse(0, amplitude, duration);
        }
    }
}
