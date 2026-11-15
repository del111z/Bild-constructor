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
/// Пока на луче призрак (BuildPlacer) или луч над меню, выбор не работает.
/// </summary>
public class Blockselector : MonoBehaviour
{
    [Header("Ссылки (если пусто - найдутся сами)")]
    public VRHandRay rightRay;
    public BuildPlacer placer;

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

    private void LateUpdate()
    {
        ReadRightTrigger(out bool triggerDown);
        bool aDown = ReadADown();

        if (placer == null) placer = FindFirstObjectByType<BuildPlacer>();
        if (rightRay == null) FindRightRay();

        // убираем рамку, если блок был удалён
        if (Selected == null && outline != null) Deselect();

        // на луче призрак: выбор не работает, выделение снимается
        if (placer != null && placer.HasGhost)
        {
            if (Selected != null) Deselect();
            return;
        }

        if (Selected != null)
        {
            bool dragging = ResizeHandles.Instance != null && ResizeHandles.Instance.IsDragging;
            if (!dragging) Rotate();          // пока тянется ручка, блок не вращается и не удаляется
            if (aDown && !dragging)
            {
                DeleteSelected();
                return;
            }
        }

        if (!triggerDown || rightRay == null) return;

        Mainmenu menu = Mainmenu.Instance;
        if (menu != null && menu.LastMenuClickFrame == Time.frameCount) return;
        if (menu != null && menu.IsOpen && menu.IsPointerOverMenu) return;
        EditMenu edit = EditMenu.Instance;
        if (edit != null && edit.LastMenuClickFrame == Time.frameCount) return;
        if (edit != null && edit.IsOpen && edit.IsPointerOverMenu) return;
        QuickBuildMenu quick = QuickBuildMenu.Instance;
        if (quick != null && (quick.LastClickFrame == Time.frameCount || quick.IsPointerOver)) return;
        if (placer != null && placer.LastPlaceFrame == Time.frameCount) return;

        Ray ray = rightRay.GetPointerRay();
        PlacedBlock hitBlock = null;
        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, selectMask, QueryTriggerInteraction.Ignore))
            hitBlock = hit.collider.GetComponentInParent<PlacedBlock>();

        if (hitBlock == null || hitBlock == Selected) Deselect();   // пусто или тот же блок - снять выделение
        else Select(hitBlock);
    }

    // ---------- выбор ----------

    public void Select(PlacedBlock block)
    {
        if (block == null) return;
        Deselect(false);
        Selected = block;
        BuildOutline();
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
    }

    private void Deselect(bool notify)
    {
        bool had = Selected != null;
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

    // ---------- поворот ----------

    private void Rotate()
    {
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!dev.isValid || !dev.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)) return;

        if (Mathf.Abs(stick.x) < stickRelease) { stickArmed = true; return; }
        if (!stickArmed || Mathf.Abs(stick.x) < stickPress) return;
        stickArmed = false;

        float dir = Mathf.Sign(stick.x);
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
        bool held = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool b)) held = b;
        down = held && !prevTrigger;
        prevTrigger = held;
    }

    private bool ReadADown()
    {
        bool held = false;
        InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool b)) held = b;   // A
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