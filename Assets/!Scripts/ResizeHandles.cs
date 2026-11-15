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
    public bool IsDragging { get { return active >= 0; } }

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

    private readonly Handle[] handles = new Handle[6];
    private PlacedBlock block;
    private Material baseMat;
    private bool subscribed;

    private int hovered = -1;
    private int active = -1;
    private bool hoverByHand;

    private bool prevGrip;

    // состояние растягивания
    private bool dragByHand;
    private Vector3 axisOrigin, axisDir;    // ось, вдоль которой тянем (мир, фиксируется в начале)
    private float t0;                       // положение захвата на оси в начале
    private float startSize;
    private float lastWant = float.NaN;
    private float blockedUntil;
    private int blockedHandle = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindFirstObjectByType<ResizeHandles>() != null) return;
        if (FindFirstObjectByType<Blockselector>() == null) return;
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
        if (selector != null && subscribed) selector.SelectionChanged -= OnSelectionChanged;
        for (int i = 0; i < handles.Length; i++)
            if (handles[i] != null && handles[i].go != null) Destroy(handles[i].go);
        if (Instance == this) Instance = null;
    }

    private void ResolveRefs()
    {
        if (selector == null) selector = FindFirstObjectByType<Blockselector>();
        if (rightRay == null)
        {
            foreach (var r in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
            {
                if (r.handSide == VRHandRay.Handside.Right) { rightRay = r; break; }
            }
        }
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (selector != null && !subscribed)
        {
            selector.SelectionChanged += OnSelectionChanged;
            subscribed = true;
            block = selector.Selected;
        }
    }

    private void OnSelectionChanged(PlacedBlock b)
    {
        EndDrag();
        block = b;
    }

    // ---------- главный цикл ----------

    private void LateUpdate()
    {
        if (selector == null || rightRay == null || head == null || !subscribed) ResolveRefs();

        bool gripHeld = ReadGrip();
        bool gripDown = gripHeld && !prevGrip;
        prevGrip = gripHeld;

        // блок удалён, скрыт (идёт перенос) или не выбран - ручек нет
        bool usable = block != null && block.gameObject.activeInHierarchy && selector != null && selector.Selected == block;
        if (!usable)
        {
            if (active >= 0) EndDrag();
            hovered = -1;
            HideAll();
            return;
        }

        EnsureHandles();
        UpdateHandlePositions();

        if (active >= 0)
        {
            if (!gripHeld) EndDrag();
            else Drag();
        }
        else
        {
            UpdateHover();
            if (gripDown && hovered >= 0) BeginDrag(hovered);
        }

        UpdateVisuals();
    }

    // ---------- ручки: создание и положение ----------

    private void EnsureHandles()
    {
        if (handles[0] != null && handles[0].go != null) return;

        if (baseMat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            baseMat = new Material(sh);
        }

        for (int i = 0; i < 6; i++)
        {
            Handle h = new Handle { axis = i / 2, sign = (i % 2 == 0) ? 1 : -1 };

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ResizeHandle_" + "XYZ"[h.axis] + (h.sign > 0 ? "+" : "-");
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }     // без коллайдера: не мешает лучу выбора и проверкам места
            h.go = go;
            h.rend = go.GetComponent<Renderer>();
            h.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            h.rend.receiveShadows = false;
            h.mat = new Material(baseMat);
            h.rend.sharedMaterial = h.mat;

            GameObject stemGo = new GameObject("Stem");
            stemGo.transform.SetParent(go.transform, false);
            LineRenderer lr = stemGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.material = h.mat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            h.stem = lr;

            handles[i] = h;
        }
    }

    private void HideAll()
    {
        for (int i = 0; i < handles.Length; i++)
        {
            Handle h = handles[i];
            if (h == null || h.go == null) continue;
            if (h.go.activeSelf) h.go.SetActive(false);
            h.visible = false;
        }
    }

    private static Vector3 AxisVector(int axis)
    {
        return axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
    }

    /// <summary>Мировое направление наружу от грани (с учётом поворота и отражения блока).</summary>
    private Vector3 OutwardWorld(int axis, int sign)
    {
        return block.transform.TransformVector(AxisVector(axis) * sign).normalized;
    }

    private void UpdateHandlePositions()
    {
        Bounds lb = block.LocalBounds;
        Transform bt = block.transform;

        for (int i = 0; i < 6; i++)
        {
            Handle h = handles[i];
            Vector3 faceLocal = lb.center + AxisVector(h.axis) * (h.sign * lb.extents[h.axis]);
            Vector3 face = bt.TransformPoint(faceLocal);
            Vector3 dir = OutwardWorld(h.axis, h.sign);
            h.center = face + dir * handleOffset;

            float dist = head != null ? Vector3.Distance(head.position, h.center) : 3f;
            h.radius = Mathf.Clamp(dist * distanceScale, handleRadius, maxHandleRadius);

            h.go.transform.position = h.center;
            h.go.transform.rotation = Quaternion.identity;
            h.go.transform.localScale = Vector3.one * (h.radius * 2f);
            h.stem.widthMultiplier = stemWidth;
            h.stem.SetPosition(0, face);
            h.stem.SetPosition(1, h.center);

            if (!h.go.activeSelf) h.go.SetActive(true);
            h.visible = true;
        }
    }

    // ---------- наведение ----------

    private bool PointerOverMenu()
    {
        Mainmenu mm = Mainmenu.Instance;
        if (mm != null && mm.IsOpen && mm.IsPointerOverMenu) return true;
        EditMenu em = EditMenu.Instance;
        if (em != null && em.IsOpen && em.IsPointerOverMenu) return true;
        QuickBuildMenu quick = QuickBuildMenu.Instance;
        if (quick != null && quick.IsPointerOver) return true;
        return false;
    }

    private void UpdateHover()
    {
        hovered = -1;
        hoverByHand = false;
        if (rightRay == null) return;

        // 1) рука рядом с ручкой - важнее луча
        Vector3 hand = rightRay.transform.position;
        float bestHand = float.MaxValue;
        for (int i = 0; i < 6; i++)
        {
            float d = Vector3.Distance(hand, handles[i].center);
            if (d <= handles[i].radius * handGrabMultiplier && d < bestHand)
            {
                bestHand = d;
                hovered = i;
                hoverByHand = true;
            }
        }
        if (hovered >= 0) return;

        // 2) луч проходит рядом с ручкой (на меню луч не работает с ручками)
        if (PointerOverMenu()) return;
        Ray ray = rightRay.GetPointerRay();
        float bestScore = float.MaxValue;
        for (int i = 0; i < 6; i++)
        {
            Vector3 toC = handles[i].center - ray.origin;
            float proj = Vector3.Dot(toC, ray.direction);
            if (proj <= 0f || proj > maxRayDistance) continue;
            float off = (toC - ray.direction * proj).magnitude;
            float tol = handles[i].radius * rayPickMultiplier;
            if (off > tol) continue;

            // ручка за моделью (дальняя грань) лучом не берётся
            if (Physics.Raycast(ray, out RaycastHit hit, proj - handles[i].radius, ~0, QueryTriggerInteraction.Ignore))
                continue;

            float score = off / tol;
            if (score < bestScore)
            {
                bestScore = score;
                hovered = i;
            }
        }
    }

    // ---------- растягивание ----------

    private float Step()
    {
        EditMenu em = EditMenu.Instance;
        float s = em != null ? em.sizeStep : stepFallback;
        return s > 0.0001f ? s : 0.2f;
    }

    private void BeginDrag(int index)
    {
        Handle h = handles[index];
        axisOrigin = h.center;
        axisDir = OutwardWorld(h.axis, h.sign);
        dragByHand = hoverByHand;

        if (!TryReadParam(out float t)) return;      // луч почти вдоль оси - захват не определить, ждём следующего нажатия

        t0 = t;
        startSize = block.GetSize()[h.axis];
        lastWant = float.NaN;
        active = index;
        Haptic(0.35f, 0.04f);
    }

    private void EndDrag()
    {
        if (active >= 0) Haptic(0.15f, 0.03f);
        active = -1;
        lastWant = float.NaN;
    }

    private void Drag()
    {
        Handle h = handles[active];
        if (!TryReadParam(out float t)) return;      // луч сейчас почти вдоль оси - держим как есть

        float step = Step();
        float delta = t - t0;
        float want = startSize + Mathf.Round(delta / step) * step;
        want = Mathf.Clamp(Mathf.Round(want * 1000f) / 1000f, minSize, PlacedBlock.MaxSize);

        if (!float.IsNaN(lastWant) && Mathf.Abs(want - lastWant) < 0.0005f) return;
        lastWant = want;

        float before = block.GetSize()[h.axis];
        ResizeResult r = block.SetAxisFromFace(h.axis, h.sign, want);

        if (r == ResizeResult.Ok)
        {
            if (selector != null) selector.RebuildOutline();
            if (Mathf.Abs(block.GetSize()[h.axis] - before) > 0.0005f) Haptic(0.25f, 0.02f);   // "щелчок" на каждом шаге
        }
        else
        {
            blockedHandle = active;
            blockedUntil = Time.time + 0.3f;
            Haptic(0.6f, 0.06f);
        }

        EditMenu em = EditMenu.Instance;
        if (em != null) em.ReportExternalResize(r);
    }

    /// <summary>
    /// Где сейчас "захват" на оси ручки (в метрах вдоль оси наружу).
    /// Рука - проекция положения контроллера, луч - ближайшая к лучу точка оси.
    /// </summary>
    private bool TryReadParam(out float t)
    {
        t = 0f;
        if (rightRay == null) return false;

        if (dragByHand)
            return ReadHandParam(out t);

        Ray ray = rightRay.GetPointerRay();
        Vector3 u = axisDir, v = ray.direction;
        Vector3 w0 = axisOrigin - ray.origin;
        float b = Vector3.Dot(u, v);
        float d = Vector3.Dot(u, w0);
        float e = Vector3.Dot(v, w0);
        float denom = 1f - b * b;
        if (denom < 0.02f) return false;             // луч почти вдоль оси - положение не определено

        t = (b * e - d) / denom;
        float s = (e - b * d) / denom;               // расстояние по лучу
        return s > 0f;
    }

    private bool ReadHandParam(out float t)
    {
        t = Vector3.Dot(rightRay.transform.position - axisOrigin, axisDir);
        return true;
    }

    // ---------- вид ----------

    private void UpdateVisuals()
    {
        for (int i = 0; i < 6; i++)
        {
            Handle h = handles[i];
            Color baseCol = h.axis == 0 ? colorX : h.axis == 1 ? colorY : colorZ;
            Color c = baseCol;
            if (i == blockedHandle && Time.time < blockedUntil) c = blockedColor;
            else if (i == active) c = activeColor;
            else if (active < 0 && i == hovered) c = Color.Lerp(baseCol, hoverColor, 0.7f);

            h.mat.color = c;
            h.stem.startColor = h.stem.endColor = c;

            // пока тянем одну ручку, остальные приглушены
            if (active >= 0 && i != active)
            {
                Color dim = Color.Lerp(c, Color.gray, 0.65f);
                h.mat.color = dim;
                h.stem.startColor = h.stem.endColor = dim;
            }
        }
    }

    // ---------- ввод ----------

    private bool ReadGrip()
    {
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!dev.isValid) return false;
        if (dev.TryGetFeatureValue(CommonUsages.gripButton, out bool b)) return b;
        if (dev.TryGetFeatureValue(CommonUsages.grip, out float g)) return g > gripThreshold;
        return false;
    }

    private void Haptic(float amplitude, float duration)
    {
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!dev.isValid) return;
        if (dev.TryGetHapticCapabilities(out HapticCapabilities cap) && cap.supportsImpulse)
            dev.SendHapticImpulse(0, amplitude, duration);
    }
}
