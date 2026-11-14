using System;
using UnityEngine;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

/// <summary>
/// Этап 5: выбор уже поставленных блоков.
/// - правый Trigger по блоку выбирает его (появляется рамка);
/// - повторный Trigger по нему или по пустому месту снимает выделение; по другому блоку - выбирает его;
/// - стик вправо-влево поворачивает выбранный блок вокруг оси Y ступенями (по умолчанию 30°);
/// - A удаляет выбранный блок.
/// - вокруг выбранного блока показывается вертикальная сетка (VerticalGrid), при снятии выделения она пропадает.
/// - на ПК: ЛКМ выбирает, R / колесо мыши поворачивают, Delete удаляет.
/// Пока на луче призрак (GhostPlacing) или луч над меню, выбор не работает.
/// </summary>
public class Blockselector : MonoBehaviour
{
    [Header("Ссылки (если пусто - найдутся сами)")]
    public VRHandRay rightRay;
    public GhostPlacing placer;

    [Header("Выбор")]
    public LayerMask selectMask = ~0;
    public float maxDistance = 20f;

    [Header("Поворот")]
    [Tooltip("Шаг поворота в градусах: один наклон стика влево/вправо = один шаг.")]
    public float rotateStep = 30f;
    [Tooltip("Насколько нужно отклонить стик, чтобы сделать шаг.")]
    public float stickPress = 0.6f;
    [Tooltip("Стик должен вернуться ближе к центру, чтобы можно было сделать следующий шаг.")]
    public float stickRelease = 0.3f;

    [Header("Вертикальная сетка")]
    [Tooltip("Показывать вертикальную сетку вокруг выбранного блока. Сетка рядом с призраком от этого не зависит.")]
    public bool showGridOnSelection = true;

    [Header("Диагностика")]
    [Tooltip("Писать в Console, во что попал луч, если блок не выбрался")]
    public bool logHits = true;

    [Header("Рамка выделения")]
    public Material outlineMaterial;
    public Color outlineColor = new Color(1f, 0.85f, 0.1f, 1f);
    public float outlineWidth = 0.02f;
    public float outlinePadding = 0.01f;

    public PlacedBlock Selected { get; private set; }
    public event Action<PlacedBlock> SelectionChanged;

    private GameObject outline;
    private Bounds localBounds;
    private Material outlineMat;
    private bool prevTrigger, prevA;
    private bool stickArmed = true;

    private VerticalGrid selectionGrid;
    private AppModeManager appMode;

    private void LateUpdate()
    {
        ReadRightTrigger(out bool triggerDown);
        bool aDown = ReadADown();

        if (placer == null) placer = FindFirstObjectByType<GhostPlacing>();
        if (rightRay == null) FindRightRay();
        if (appMode == null) appMode = FindFirstObjectByType<AppModeManager>();

        // убираем рамку, если блок был удалён
        if (Selected == null && outline != null) Deselect();

        // в режиме наблюдателя блоки не выбираются
        if (appMode != null && appMode.currentMode != AppMode.Build)
        {
            if (Selected != null) Deselect();
            return;
        }

        // на луче призрак: выбор не работает, выделение снимается
        if (placer != null && placer.IsActive)
        {
            if (Selected != null) Deselect();
            return;
        }

        if (Selected != null)
        {
            bool dragging = ResizeHandles.Instance != null && ResizeHandles.Instance.IsDragging;
            RefreshSelectionGrid();
            if (!dragging) Rotate();
            if (aDown && !dragging)
            {
                DeleteSelected();
                return;
            }
        }

        if (!triggerDown) return;

        // Если в этом кадре был клик по кнопке меню — не кликаем по моделям на сцене
        UI ui = UI.Instance;
        if (ui != null && ui.LastMenuClickFrame == Time.frameCount) return;
        if (ui != null && ui.IsOpen && ui.IsPointerOverMenu) return;

        if (placer != null && placer.LastPlaceFrame == Time.frameCount) return;

        if (!RightPointer.TryGetRay(rightRay, out Ray ray))
        {
            if (logHits) Debug.LogWarning("[Blockselector] нет луча правой руки (на сцене нет VRHandRay с Hand Side = Right?)");
            return;
        }

        PlacedBlock hitBlock = PickBlock(ray, out string what);
        if (logHits && hitBlock == null && Selected == null)
            Debug.Log("[Blockselector] луч попал в: " + what + " - выбираемого блока (PlacedBlock) там нет");

        if (hitBlock == null || hitBlock == Selected) Deselect();
        else Select(hitBlock);
    }

    // Блок под лучом. Смотрим все попадания по порядку: собственные коллайдеры игрока и пустые триггеры
    // пропускаем (раньше первый же такой коллайдер перекрывал блок, и по блоку нельзя было попасть).
    private PlacedBlock PickBlock(Ray ray, out string description)
    {
        description = "ничего";
        RaycastHit[] hits = Physics.RaycastAll(ray, maxDistance, selectMask, QueryTriggerInteraction.Collide);
        if (hits.Length == 0) return null;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        Transform playerRoot = rightRay != null ? rightRay.transform.root : null;

        foreach (RaycastHit h in hits)
        {
            Collider c = h.collider;
            if (c == null) continue;

            PlacedBlock block = c.GetComponentInParent<PlacedBlock>();
            if (block != null)
            {
                description = block.name;
                return block;
            }

            if (playerRoot != null && c.transform.root == playerRoot) continue;   // коллайдеры самого игрока
            if (c.isTrigger) continue;                                            // триггер-зоны не загораживают блоки

            description = c.name;
            return null;   // первая сплошная поверхность без блока (пол, стена сцены) - клик "в пустоту"
        }
        return null;
    }

    // ---------- выбор ----------

    public void Select(PlacedBlock block)
    {
        if (block == null) return;
        Deselect(false);
        Selected = block;
        BuildOutline();
        ShowSelectionGrid();
        SelectionChanged?.Invoke(Selected);
    }

    public void Deselect() { Deselect(true); }

    /// <summary>Пересчитать рамку (после изменения размера или отражения выбранного блока).</summary>
    public void RebuildOutline()
    {
        if (Selected == null) return;
        if (outline != null) Destroy(outline);
        outline = null;
        BuildOutline();
        RefreshSelectionGrid();
    }

    private void Deselect(bool notify)
    {
        bool had = Selected != null;
        HideSelectionGrid();
        if (outline != null) Destroy(outline);
        outline = null;
        Selected = null;
        if (had && notify) SelectionChanged?.Invoke(null);
    }

    private void DeleteSelected()
    {
        GameObject go = Selected.gameObject;
        Deselect();
        Destroy(go);
    }

    // ---------- вертикальная сетка вокруг выбранного блока ----------

    private void ShowSelectionGrid()
    {
        if (Selected == null || !showGridOnSelection) return;

        selectionGrid = Selected.GetComponent<VerticalGrid>();
        if (selectionGrid == null) selectionGrid = Selected.gameObject.AddComponent<VerticalGrid>();

        Bounds lb = Selected.LocalBounds;
        selectionGrid.SetBounds(lb.center, lb.size);
        selectionGrid.SetGridActive(true);
    }

    // Размер блока могли поменять (меню / ручки) - подгоняем сетку под текущие габариты
    private void RefreshSelectionGrid()
    {
        if (selectionGrid == null || Selected == null) return;
        Bounds lb = Selected.LocalBounds;
        selectionGrid.SetBounds(lb.center, lb.size);
    }

    private void HideSelectionGrid()
    {
        if (selectionGrid != null) selectionGrid.SetGridActive(false);
        selectionGrid = null;
    }

    // ---------- поворот ----------

    private void Rotate()
    {
        // стик вправо-влево (VR) или R / колесо мыши (ПК) - те же настройки читает и призрак
        int dirStep = RightPointer.ReadRotateStep(ref stickArmed, stickPress, stickRelease);
        if (dirStep == 0) return;

        float dir = dirStep;
        Transform t = Selected.transform;

        // текущий угол округляется до кратного шагу, поэтому поворот всегда ложится на сетку углов
        float yaw = t.eulerAngles.y;
        float target = Mathf.Round((yaw + dir * rotateStep) / rotateStep) * rotateStep;
        float delta = Mathf.DeltaAngle(yaw, target);

        // вращаем вокруг центра габаритов, а не вокруг пивота (у моделей он может быть в углу)
        Vector3 center = t.TransformPoint(localBounds.center);
        t.RotateAround(center, Vector3.up, delta);
    }

    // ---------- рамка ----------

    private void BuildOutline()
    {
        Transform t = Selected.transform;

        // габариты считаем по осям самой модели (по меш-границам), а не по мировому r.bounds:
        // у повёрнутого блока мировой AABB даёт куб больше модели, а рамка должна повторять её форму.
        bool init = false;
        Bounds lb = new Bounds();
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
        {
            if (r is LineRenderer) continue;

            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            else
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh;
            }

            Vector3 meshCenter, meshExtents;
            Transform src;
            if (mesh != null)
            {
                meshCenter = mesh.bounds.center;
                meshExtents = mesh.bounds.extents;
                src = r.transform;
            }
            else
            {
                // у рендерера нет меша - берём мировые габариты
                meshCenter = r.bounds.center;
                meshExtents = r.bounds.extents;
                src = null;
            }

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = meshCenter + Vector3.Scale(meshExtents, new Vector3(
                    (i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 world = src != null ? src.TransformPoint(corner) : corner;
                Vector3 p = t.InverseTransformPoint(world);
                if (!init) { lb = new Bounds(p, Vector3.zero); init = true; }
                else lb.Encapsulate(p);
            }
        }
        if (!init) lb = new Bounds(Vector3.zero, Vector3.one);
        lb.Expand(outlinePadding * 2f);
        localBounds = lb;

        if (outlineMat == null)
        {
            Material src = outlineMaterial;
            if (src == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                src = new Material(sh);
            }
            outlineMat = new Material(src);
        }
        outlineMat.color = outlineColor;

        outline = new GameObject("SelectionOutline");
        outline.transform.SetParent(t, false);
        LineRenderer lr = outline.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.material = outlineMat;
        lr.startColor = lr.endColor = outlineColor;
        lr.widthMultiplier = outlineWidth;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        Vector3 c = lb.center, e = lb.extents;
        Vector3 b0 = c + new Vector3(-e.x, -e.y, -e.z), b1 = c + new Vector3(e.x, -e.y, -e.z);
        Vector3 b2 = c + new Vector3(e.x, -e.y, e.z), b3 = c + new Vector3(-e.x, -e.y, e.z);
        Vector3 t0 = c + new Vector3(-e.x, e.y, -e.z), t1 = c + new Vector3(e.x, e.y, -e.z);
        Vector3 t2 = c + new Vector3(e.x, e.y, e.z), t3 = c + new Vector3(-e.x, e.y, e.z);

        // один непрерывный путь, обходящий все 12 рёбер
        Vector3[] path = { b0, b1, b2, b3, b0, t0, t1, b1, t1, t2, b2, t2, t3, b3, t3, t0 };
        lr.positionCount = path.Length;
        lr.SetPositions(path);
    }

    // ---------- ввод ----------

    private void ReadRightTrigger(out bool down)
    {
        bool held = RightPointer.TriggerHeld();   // правый Trigger (VR) или ЛКМ (ПК)
        down = held && !prevTrigger;
        prevTrigger = held;
    }

    private bool ReadADown()
    {
        bool held = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool b)) held = b;   // A

        if (!RightPointer.IsVR && UnityEngine.InputSystem.Keyboard.current != null &&
            UnityEngine.InputSystem.Keyboard.current.deleteKey.isPressed)
            held = true;                                                                                // Delete на ПК

        bool down = held && !prevA;
        prevA = held;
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