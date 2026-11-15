using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

/// <summary>
/// Этап 9: меню быстрого строительства (МБС).
/// - в закрытом виде это кружочек, который висит у левой руки; если навести на него правый луч, он раскрывается;
/// - пока открыто основное меню, МБС раскрыто всегда (это "пустое окно", куда можно положить модель);
/// - иконку модели в основном меню зажимают правым Trigger и переносят в МБС, отпускают над ним:
///   основное меню закрывается, модель встаёт в МБС, а на конце луча появляется призрак;
/// - пока модель лежит в МБС, призрак остаётся после каждой постановки (ставим сколько нужно одинаковых блоков);
/// - убрать модель из МБС: Y левого контроллера или крестик в раскрытом окне МБС;
/// - пока луч над МБС, призрак скрыт, а Trigger принадлежит МБС.
/// Компонент создаётся сам, если в сцене есть Mainmenu (можно и вручную положить на любой объект).
/// Состояние режима (какая модель в МБС) хранит BuildPlacer.QuickIndex.
/// </summary>
public class QuickBuildMenu : MonoBehaviour
{
    public static QuickBuildMenu Instance { get; private set; }

    /// <summary>МБС показано (у игрока есть левый контроллер, режим VR).</summary>
    public bool IsVisible { get; private set; }
    /// <summary>true - раскрыто окно, false - кружочек.</summary>
    public bool IsOpen { get; private set; }
    /// <summary>Правый луч сейчас над кружочком или окном МБС.</summary>
    public bool IsPointerOver { get; private set; }
    /// <summary>В МБС лежит модель.</summary>
    public bool HasModel => shownIndex >= 0;
    /// <summary>Номер кадра, в котором Trigger был нажат на МБС.</summary>
    public int LastClickFrame { get; private set; } = -1;

    [Header("Ссылки (если пусто - найдутся сами)")]
    public VRHandRay rightRay;
    [Tooltip("Transform левой руки / контроллера. Если пусто - найдётся автоматически.")]
    public Transform leftHand;
    public Transform head;
    public BuildPlacer placer;

    [Header("Положение относительно левой руки")]
    [Tooltip("Насколько выше руки висит кружочек (м).")]
    public float liftUp = 0.12f;
    [Tooltip("Дополнительный подъём раскрытого окна (м), чтобы оно не закрывало руку.")]
    public float openExtraLift = 0.12f;
    [Tooltip("Смещение в сторону головы (м).")]
    public float towardHead = -0.08f;

    [Header("Размер и поведение")]
    [Tooltip("Холст 600x600 px. 0.0005 -> окно 0.3 x 0.3 м, кружочек 7.5 см.")]
    public float pixelsToMeters = 0.0005f;
    public float maxRayDistance = 10f;
    [Tooltip("Через сколько секунд после ухода луча окно сворачивается в кружочек.")]
    public float closeDelay = 0.35f;
    [Tooltip("Пока открыто основное меню, МБС раскрыто (так видно, куда переносить иконку).")]
    public bool openWithMainMenu = true;

    [Header("Цвета")]
    public Color panelColor = new Color(0.07f, 0.09f, 0.13f, 0.95f);
    public Color circleColor = new Color(0.25f, 0.38f, 0.56f, 0.95f);
    public Color slotColor = new Color(0.04f, 0.05f, 0.08f, 1f);
    public Color dropColor = new Color(0.16f, 0.50f, 0.42f, 0.97f);
    public Color crossColor = new Color(0.55f, 0.20f, 0.22f, 1f);
    public Color crossHoverColor = new Color(0.80f, 0.28f, 0.30f, 1f);

    // ----- раскладка (холст 600 x 600, центр в (0,0)) -----
    private const float CanvasSize = 600f;
    private const float CircleSize = 150f;
    private const float HoverRadius = 110f;     // зона наведения на кружочек (чуть больше самого кружка)
    private const float PanelSize = 560f;
    private const float PanelHalf = 300f;       // зона наведения раскрытого окна (весь холст)

    private RectTransform canvasRect;
    private RectTransform circleRect;
    private RectTransform panelRect;
    private RectTransform crossRect;
    private Image circleImage;
    private Image circleIcon;
    private Text circleLabel;
    private Image panelImage;
    private Image iconImage;
    private Text emptyText;
    private Text nameText;
    private Text hintText;
    private Image crossImage;
    private Image cursorDot;
    private Font font;

    private int shownIndex = -2;
    private float closeTimer;
    private float lastHitDistance;
    private bool prevTrigger;
    private bool lengthSet;
    private float nextFind;
    private Transform leftTracker;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindFirstObjectByType<QuickBuildMenu>() != null) return;
        if (FindFirstObjectByType<Mainmenu>() == null) return;
        new GameObject("QuickBuildMenu").AddComponent<QuickBuildMenu>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        BuildUI();
        SetOpen(false);
        canvasRect.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (canvasRect != null) Destroy(canvasRect.gameObject);
        if (leftTracker != null) Destroy(leftTracker.gameObject);
    }

    // ---------- публичный API ----------

    /// <summary>Положить модель в МБС: включается режим быстрого строительства, на луче появляется призрак.</summary>
    public bool TryAssign(int modelIndex)
    {
        ResolveRefs();
        if (placer == null || placer.models == null) return false;
        if (modelIndex < 0 || modelIndex >= placer.models.Length) return false;

        placer.StartQuickBuild(modelIndex);
        SyncModel();
        return placer.QuickIndex == modelIndex;
    }

    /// <summary>Убрать модель из МБС (то же делает Y и крестик).</summary>
    public void ClearModel()
    {
        if (placer != null) placer.EndQuickBuild();
        SyncModel();
    }

    /// <summary>Попадает ли луч в кружочек / окно МБС. distance - расстояние вдоль луча.</summary>
    public bool RaycastPanel(Ray ray, out float distance)
    {
        distance = 0f;
        if (!IsVisible || canvasRect == null) return false;

        Plane plane = new Plane(canvasRect.forward, canvasRect.position);
        float d;
        if (!plane.Raycast(ray, out d))
        {
            plane = new Plane(-canvasRect.forward, canvasRect.position);
            if (!plane.Raycast(ray, out d)) return false;
        }
        if (d > maxRayDistance) return false;

        Vector3 local = canvasRect.InverseTransformPoint(ray.GetPoint(d));
        if (!InZone(local)) return false;

        distance = d;
        return true;
    }

    // ---------- цикл ----------

    private void Update()
    {
        ResolveRefs();

        if (!IsVrActive() || head == null)
        {
            SetVisible(false);
            return;
        }
        SetVisible(true);
        SyncModel();
        UpdatePointer();
    }

    private void LateUpdate()
    {
        if (!IsVisible || head == null) return;

        UpdatePlacement();

        // луч упирается в МБС; сбрасываем длину только если её ставили мы и другие меню её не держат
        if (IsPointerOver && rightRay != null)
        {
            rightRay.SetLineLength(lastHitDistance);
            lengthSet = true;
        }
        else if (lengthSet)
        {
            lengthSet = false;
            Mainmenu mm = Mainmenu.Instance;
            EditMenu em = EditMenu.Instance;
            bool otherMenu = (mm != null && mm.IsOpen && mm.IsPointerOverMenu)
                          || (em != null && em.IsOpen && em.IsPointerOverMenu);
            if (rightRay != null && !otherMenu) rightRay.ClearLineLength();
        }
    }

    private bool IsVrActive()
    {
        if (InputManager.Instance != null && !InputManager.Instance.IsVRMode()) return false;
        if (InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).isValid) return true;
        if (InputDevices.GetDeviceAtXRNode(XRNode.RightHand).isValid) return true;
        var xrLeft = UnityEngine.InputSystem.XR.XRController.leftHand;
        if (xrLeft != null && xrLeft.added) return true;
        return false;
    }

    private void SetVisible(bool v)
    {
        if (v == IsVisible) return;
        IsVisible = v;
        canvasRect.gameObject.SetActive(v);
        if (!v)
        {
            IsPointerOver = false;
            SetOpen(false);
            if (lengthSet && rightRay != null) rightRay.ClearLineLength();
            lengthSet = false;
        }
    }

    private void ResolveRefs()
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (rightRay != null && leftHand != null && placer != null) return;
        if (Time.unscaledTime < nextFind) return;
        nextFind = Time.unscaledTime + 1f;

        if (placer == null) placer = FindFirstObjectByType<BuildPlacer>();

        // 1. Поиск правого луча
        if (rightRay == null)
        {
            foreach (var r in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
            {
                if (r.handSide == VRHandRay.Handside.Right) { rightRay = r; break; }
            }
        }

        // 2. Поиск левой руки: сначала среди VRHandRay (включая неактивные/отключенные)
        if (leftHand == null)
        {
            foreach (var r in FindObjectsByType<VRHandRay>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.handSide == VRHandRay.Handside.Left) { leftHand = r.transform; break; }
            }
        }

        // 3. Поиск объекта контроллера в иерархии Camera Offset / XR Origin
        if (leftHand == null && head != null && head.parent != null)
        {
            Transform t = head.parent.Find("Left Controller");
            if (t == null) t = head.parent.Find("LeftHand Controller");
            if (t == null) t = head.parent.Find("Left");
            if (t != null) leftHand = t;
        }

        // 4. Глобальный поиск по имени
        if (leftHand == null)
        {
            GameObject lc = GameObject.Find("Left Controller");
            if (lc != null) leftHand = lc.transform;
        }
    }

    // ---------- положение ----------

    private Transform GetHand()
    {
        bool hasPose = TryGetLeftHandPose(out Vector3 localPos, out Quaternion localRot);

        if (leftHand != null)
        {
            // Если объект найден, но не обновляется внешним скриптом (например, выключен трекер)
            if (hasPose)
            {
                leftHand.localPosition = localPos;
                leftHand.localRotation = localRot;
            }
            return leftHand;
        }

        // В сцене нет объекта левой руки - ведём внутреннюю точку
        if (leftTracker == null)
        {
            leftTracker = new GameObject("MBS_LeftHandTracker").transform;
            Transform parent = (head != null && head.parent != null) ? head.parent : null;
            leftTracker.SetParent(parent, false);
        }

        if (hasPose)
        {
            leftTracker.localPosition = localPos;
            leftTracker.localRotation = localRot;
        }
        else if (head != null)
        {
            // Аварийный fallback (если трекинг контроллера временно потерян/недоступен):
            // Держим меню перед игроком слева, а НЕ прямо под камерой
            Vector3 fwd = head.forward; fwd.y = 0f;
            Vector3 rgt = head.right; rgt.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            else fwd.Normalize();
            if (rgt.sqrMagnitude < 0.001f) rgt = Vector3.right;
            else rgt.Normalize();

            Vector3 fallback = head.position + fwd * 0.45f - rgt * 0.25f - Vector3.up * 0.25f;
            leftTracker.position = fallback;
            leftTracker.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        }

        return leftTracker;
    }

    private bool TryGetLeftHandPose(out Vector3 localPos, out Quaternion localRot)
    {
        localPos = Vector3.zero;
        localRot = Quaternion.identity;

        // 1. Через InputDevices (CommonUsages)
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 devP))
        {
            if (devP.sqrMagnitude > 1e-4f)
            {
                localPos = devP;
                dev.TryGetFeatureValue(CommonUsages.deviceRotation, out localRot);
                return true;
            }
        }

        // 2. Через InputTracking.GetNodeStates
        var nodeStates = new List<XRNodeState>();
        InputTracking.GetNodeStates(nodeStates);
        for (int i = 0; i < nodeStates.Count; i++)
        {
            if (nodeStates[i].nodeType == XRNode.LeftHand)
            {
                if (nodeStates[i].TryGetPosition(out Vector3 p) && p.sqrMagnitude > 1e-4f)
                {
                    localPos = p;
                    nodeStates[i].TryGetRotation(out localRot);
                    return true;
                }
            }
        }

        // 3. Через New Input System (XRController)
        var xrLeft = UnityEngine.InputSystem.XR.XRController.leftHand;
        if (xrLeft != null && xrLeft.devicePosition != null)
        {
            Vector3 p = xrLeft.devicePosition.ReadValue();
            if (p.sqrMagnitude > 1e-4f)
            {
                localPos = p;
                if (xrLeft.deviceRotation != null) localRot = xrLeft.deviceRotation.ReadValue();
                return true;
            }
        }

        return false;
    }

    private void UpdatePlacement()
    {
        Transform hand = GetHand();
        if (hand == null) return;

        Vector3 hp = head.position;
        Vector3 toHead = hp - hand.position;
        toHead.y = 0f;

        // Защита: если рука оказалась прямо под камерой по горизонтали
        if (toHead.sqrMagnitude < 0.01f)
        {
            toHead = -head.forward;
            toHead.y = 0f;
        }
        toHead = toHead.sqrMagnitude > 1e-4f ? toHead.normalized : Vector3.forward;

        Vector3 pos = hand.position
                    + Vector3.up * (liftUp + (IsOpen ? openExtraLift : 0f))
                    + toHead * towardHead;
        canvasRect.position = pos;

        Vector3 away = pos - hp;
        if (away.sqrMagnitude > 1e-4f)
            canvasRect.rotation = Quaternion.LookRotation(away, Vector3.up);
    }

    // ---------- работа луча ----------

    private bool InZone(Vector3 local)
    {
        if (IsOpen) return Mathf.Abs(local.x) <= PanelHalf && Mathf.Abs(local.y) <= PanelHalf;
        return local.x * local.x + local.y * local.y <= HoverRadius * HoverRadius;
    }

    private void UpdatePointer()
    {
        IsPointerOver = false;
        cursorDot.gameObject.SetActive(false);

        bool held = ReadTrigger(out bool down);
        Mainmenu mm = Mainmenu.Instance;
        bool menuOpen = openWithMainMenu && mm != null && mm.IsOpen;
        bool dragging = mm != null && mm.IsDraggingItem;

        bool haveRay = rightRay != null;
        Ray ray = haveRay ? rightRay.GetPointerRay() : default;
        float d = 0f;
        bool over = haveRay && RaycastPanel(ray, out d);

        // раскрытие / сворачивание
        if (!IsOpen)
        {
            if (menuOpen || over)
            {
                SetOpen(true);
                UpdatePlacement();                                  // окно поднимается - обновляем положение до проверки луча
                over = haveRay && RaycastPanel(ray, out d);
            }
        }
        else if (menuOpen || over)
        {
            closeTimer = closeDelay;
        }
        else
        {
            closeTimer -= Time.deltaTime;
            if (closeTimer <= 0f) SetOpen(false);
        }

        IsPointerOver = over;
        lastHitDistance = d;

        bool drop = dragging && over;
        panelImage.color = drop ? dropColor : panelColor;
        circleImage.color = drop ? dropColor : circleColor;

        bool crossHover = false;
        if (over && IsOpen)
        {
            Vector3 hit = ray.GetPoint(d);
            cursorDot.gameObject.SetActive(true);
            cursorDot.rectTransform.anchoredPosition = canvasRect.InverseTransformPoint(hit);

            if (HasModel)
                crossHover = crossRect.rect.Contains(crossRect.InverseTransformPoint(hit));
        }
        crossImage.color = crossHover ? crossHoverColor : crossColor;

        if (down && over)
        {
            LastClickFrame = Time.frameCount;
            if (crossHover) ClearModel();
        }
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        closeTimer = closeDelay;
        if (circleRect != null) circleRect.gameObject.SetActive(!open);
        if (panelRect != null) panelRect.gameObject.SetActive(open);
    }

    /// <summary>Подтягивает картинку и название модели из BuildPlacer (там хранится, что лежит в МБС).</summary>
    private void SyncModel()
    {
        int qi = placer != null ? placer.QuickIndex : -1;
        if (qi == shownIndex) return;
        shownIndex = qi;

        bool has = qi >= 0 && placer.models != null && qi < placer.models.Length;
        Sprite sp = null;
        string title = "";
        if (has)
        {
            BuildPlacer.ModelEntry m = placer.models[qi];
            sp = m.icon != null ? m.icon : m.preview;
            title = m.displayName;
        }
        else
        {
            shownIndex = -1;
        }

        iconImage.sprite = sp;
        iconImage.enabled = sp != null;
        circleIcon.sprite = sp;
        circleIcon.enabled = sp != null;
        circleLabel.text = has ? "•" : "+";
        circleLabel.enabled = sp == null;

        emptyText.enabled = !has;
        nameText.text = title;
        hintText.text = has ? "Y или × - убрать блок" : "";
        crossRect.gameObject.SetActive(has);
    }

    private bool ReadTrigger(out bool down)
    {
        bool held = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool b)) held = b;
        down = held && !prevTrigger;
        prevTrigger = held;
        return held;
    }

    // ---------- интерфейс ----------

    private void BuildUI()
    {
        font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Segoe UI" }, 48);

        GameObject go = new GameObject("QuickBuildMenu_Canvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasRect = go.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(CanvasSize, CanvasSize);
        canvasRect.pivot = new Vector2(0.5f, 0.5f);
        canvasRect.localScale = Vector3.one * pixelsToMeters;
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;

        // --- кружочек ---
        circleRect = MakeRect("Circle", canvasRect, Vector2.zero, new Vector2(CircleSize, CircleSize));
        circleImage = circleRect.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(circleImage, Mathf.RoundToInt(CircleSize * 0.5f));
        circleImage.color = circleColor;
        circleImage.raycastTarget = false;
        circleLabel = MakeLabel(circleRect, "+", 90);

        RectTransform ci = MakeRect("Icon", circleRect, Vector2.zero, new Vector2(110f, 110f));
        circleIcon = ci.gameObject.AddComponent<Image>();
        circleIcon.preserveAspect = true;
        circleIcon.raycastTarget = false;
        circleIcon.enabled = false;

        // --- раскрытое окно ---
        panelRect = MakeRect("Panel", canvasRect, Vector2.zero, new Vector2(PanelSize, PanelSize));
        panelImage = panelRect.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(panelImage, 60);
        panelImage.color = panelColor;
        panelImage.raycastTarget = false;

        MakeLabel(MakeRect("Title", panelRect, new Vector2(-25f, 232f), new Vector2(380f, 70f)),
            "Быстрое строительство", 32);

        RectTransform slot = MakeRect("Slot", panelRect, new Vector2(0f, 25f), new Vector2(340f, 340f));
        Image slotImg = slot.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(slotImg, 40);
        slotImg.color = slotColor;
        slotImg.raycastTarget = false;

        RectTransform ic = MakeRect("Icon", slot, Vector2.zero, new Vector2(310f, 310f));
        iconImage = ic.gameObject.AddComponent<Image>();
        iconImage.preserveAspect = true;
        iconImage.raycastTarget = false;
        iconImage.enabled = false;

        emptyText = MakeLabel(slot, "Перетащите \nмодель из меню", 36);

        nameText = MakeLabel(MakeRect("Name", panelRect, new Vector2(0f, -190f), new Vector2(520f, 70f)), "", 40);
        nameText.fontStyle = FontStyle.Bold;

        hintText = MakeLabel(MakeRect("Hint", panelRect, new Vector2(0f, -250f), new Vector2(520f, 50f)), "", 28);
        hintText.color = new Color(0.75f, 0.78f, 0.85f, 1f);

        crossRect = MakeRect("Cross", panelRect, new Vector2(235f, 232f), new Vector2(90f, 90f));
        crossImage = crossRect.gameObject.AddComponent<Image>();
        Mainmenu.ApplyRounded(crossImage, 20);
        crossImage.color = crossColor;
        crossImage.raycastTarget = false;
        MakeLabel(crossRect, "×", 70);
        crossRect.gameObject.SetActive(false);

        // --- точка, показывающая, куда попал луч ---
        RectTransform dot = MakeRect("Cursor", canvasRect, Vector2.zero, new Vector2(28f, 28f));
        cursorDot = dot.gameObject.AddComponent<Image>();
        cursorDot.color = Color.white;
        Mainmenu.ApplyRounded(cursorDot, 14);
        cursorDot.raycastTarget = false;
        cursorDot.gameObject.SetActive(false);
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

    private Text MakeLabel(RectTransform parent, string text, int fontSize)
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
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.color = Color.white;
        t.text = text;
        t.raycastTarget = false;
        return t;
    }
}
