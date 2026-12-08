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

    private GameObject _outline;
    private Bounds _localBounds;
    private Material _outlineMat;
    private bool _prevTrigger;
    private bool _prevA;
    private bool _stickArmed = true;

    private void LateUpdate()
    {
        ReadRightTrigger(out bool isTriggerDown);
        bool isADown = ReadADown();

        if (placer == null)
        {
            placer = FindFirstObjectByType<BuildPlacer>();
        }

        if (rightRay == null)
        {
            FindRightRay();
        }

        // убираем рамку, если блок был удалён
        if (Selected == null && _outline != null)
        {
            Deselect();
        }

        // на луче призрак: выбор не работает, выделение снимается
        if (placer != null && placer.HasGhost)
        {
            if (Selected != null)
            {
                Deselect();
            }

            return;
        }

        if (Selected != null)
        {
            bool isDragging = ResizeHandles.Instance != null && ResizeHandles.Instance.IsDragging;

            // пока тянется ручка, блок не вращается и не удаляется
            if (!isDragging)
            {
                Rotate();
            }

            if (isADown && !isDragging)
            {
                DeleteSelected();
                return;
            }
        }

        if (!isTriggerDown || rightRay == null)
        {
            return;
        }

        Mainmenu mainmenu = Mainmenu.Instance;
        if (mainmenu != null && mainmenu.LastMenuClickFrame == Time.frameCount)
        {
            return;
        }

        if (mainmenu != null && mainmenu.IsOpen && mainmenu.IsPointerOverMenu)
        {
            return;
        }

        EditMenu editMenu = EditMenu.Instance;
        if (editMenu != null && editMenu.LastMenuClickFrame == Time.frameCount)
        {
            return;
        }

        if (editMenu != null && editMenu.IsOpen && editMenu.IsPointerOverMenu)
        {
            return;
        }

        if (placer != null && placer.LastPlaceFrame == Time.frameCount)
        {
            return;
        }

        Ray ray = rightRay.GetPointerRay();
        PlacedBlock hitBlock = null;

        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, selectMask, QueryTriggerInteraction.Ignore))
        {
            hitBlock = hit.collider.GetComponentInParent<PlacedBlock>();
        }

        // пусто или тот же блок - снять выделение
        if (hitBlock == null || hitBlock == Selected)
        {
            Deselect();
        }
        else
        {
            Select(hitBlock);
        }
    }

    // ---------- выбор ----------

    /// <summary>Выбирает указанный блок и строит вокруг него рамку.</summary>
    public void Select(PlacedBlock block)
    {
        if (block == null)
        {
            return;
        }

        Deselect(false);
        Selected = block;
        BuildOutline();
        SelectionChanged?.Invoke(Selected);
    }

    /// <summary>Снимает выделение с текущего блока.</summary>
    public void Deselect()
    {
        Deselect(true);
    }

    /// <summary>Пересчитать рамку (после изменения размера или отражения выбранного блока).</summary>
    public void RebuildOutline()
    {
        if (Selected == null)
        {
            return;
        }

        if (_outline != null)
        {
            Destroy(_outline);
        }

        _outline = null;
        BuildOutline();
    }

    private void Deselect(bool shouldNotify)
    {
        bool hadSelection = Selected != null;

        if (_outline != null)
        {
            Destroy(_outline);
        }

        _outline = null;
        Selected = null;

        if (hadSelection && shouldNotify)
        {
            SelectionChanged?.Invoke(null);
        }
    }

    private void DeleteSelected()
    {
        GameObject gameObject = Selected.gameObject;
        Deselect();
        Destroy(gameObject);
    }

    // ---------- поворот ----------

    private void Rotate()
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!device.isValid || !device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick))
        {
            return;
        }

        if (Mathf.Abs(stick.x) < stickRelease)
        {
            _stickArmed = true;
            return;
        }

        if (!_stickArmed || Mathf.Abs(stick.x) < stickPress)
        {
            return;
        }

        _stickArmed = false;

        float direction = Mathf.Sign(stick.x);
        Transform blockTransform = Selected.transform;

        // текущий угол округляется до кратного шагу, поэтому поворот всегда ложится на сетку углов
        float yaw = blockTransform.eulerAngles.y;
        float targetYaw = Mathf.Round((yaw + direction * rotateStep) / rotateStep) * rotateStep;
        float deltaAngle = Mathf.DeltaAngle(yaw, targetYaw);

        // вращаем вокруг центра габаритов, а не вокруг пивота (у моделей он может быть в углу)
        Vector3 center = blockTransform.TransformPoint(_localBounds.center);
        blockTransform.RotateAround(center, Vector3.up, deltaAngle);
    }

    // ---------- рамка ----------

    private void BuildOutline()
    {
        Transform blockTransform = Selected.transform;

        // габариты считаем по осям самой модели (по меш-границам), а не по мировому r.bounds:
        // у повёрнутого блока мировой AABB даёт куб больше модели, а рамка должна повторять её форму.
        bool isInitialized = false;
        Bounds localBounds = new Bounds();

        foreach (Renderer renderer in blockTransform.GetComponentsInChildren<Renderer>())
        {
            if (renderer is LineRenderer)
            {
                continue;
            }

            Mesh mesh = null;
            if (renderer is SkinnedMeshRenderer skinnedMeshRenderer)
            {
                mesh = skinnedMeshRenderer.sharedMesh;
            }
            else
            {
                MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
                if (meshFilter != null)
                {
                    mesh = meshFilter.sharedMesh;
                }
            }

            Vector3 meshCenter;
            Vector3 meshExtents;
            Transform sourceTransform;

            if (mesh != null)
            {
                meshCenter = mesh.bounds.center;
                meshExtents = mesh.bounds.extents;
                sourceTransform = renderer.transform;
            }
            else
            {
                // у рендерера нет меша - берём мировые габариты
                meshCenter = renderer.bounds.center;
                meshExtents = renderer.bounds.extents;
                sourceTransform = null;
            }

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = meshCenter + Vector3.Scale(
                    meshExtents,
                    new Vector3(
                        (i & 1) == 0 ? -1 : 1,
                        (i & 2) == 0 ? -1 : 1,
                        (i & 4) == 0 ? -1 : 1));

                Vector3 worldPoint = sourceTransform != null
                    ? sourceTransform.TransformPoint(corner)
                    : corner;

                Vector3 localPoint = blockTransform.InverseTransformPoint(worldPoint);

                if (!isInitialized)
                {
                    localBounds = new Bounds(localPoint, Vector3.zero);
                    isInitialized = true;
                }
                else
                {
                    localBounds.Encapsulate(localPoint);
                }
            }
        }

        if (!isInitialized)
        {
            localBounds = new Bounds(Vector3.zero, Vector3.one);
        }

        localBounds.Expand(outlinePadding * 2f);
        _localBounds = localBounds;

        if (_outlineMat == null)
        {
            Material sourceMaterial = outlineMaterial;
            if (sourceMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                {
                    shader = Shader.Find("Sprites/Default");
                }

                sourceMaterial = new Material(shader);
            }

            _outlineMat = new Material(sourceMaterial);
        }

        _outlineMat.color = outlineColor;

        _outline = new GameObject("SelectionOutline");
        _outline.transform.SetParent(blockTransform, false);

        LineRenderer lineRenderer = _outline.AddComponent<LineRenderer>();
        lineRenderer.useWorldSpace = false;
        lineRenderer.material = _outlineMat;
        lineRenderer.startColor = lineRenderer.endColor = outlineColor;
        lineRenderer.widthMultiplier = outlineWidth;
        lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lineRenderer.receiveShadows = false;

        Vector3 center = localBounds.center;
        Vector3 extents = localBounds.extents;

        Vector3 b0 = center + new Vector3(-extents.x, -extents.y, -extents.z);
        Vector3 b1 = center + new Vector3(extents.x, -extents.y, -extents.z);
        Vector3 b2 = center + new Vector3(extents.x, -extents.y, extents.z);
        Vector3 b3 = center + new Vector3(-extents.x, -extents.y, extents.z);
        Vector3 t0 = center + new Vector3(-extents.x, extents.y, -extents.z);
        Vector3 t1 = center + new Vector3(extents.x, extents.y, -extents.z);
        Vector3 t2 = center + new Vector3(extents.x, extents.y, extents.z);
        Vector3 t3 = center + new Vector3(-extents.x, extents.y, extents.z);

        // один непрерывный путь, обходящий все 12 рёбер
        Vector3[] path = { b0, b1, b2, b3, b0, t0, t1, b1, t1, t2, b2, t2, t3, b3, t3, t0 };
        lineRenderer.positionCount = path.Length;
        lineRenderer.SetPositions(path);
    }

    // ---------- ввод ----------

    private void ReadRightTrigger(out bool isDown)
    {
        bool isHeld = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

        if (device.isValid && device.TryGetFeatureValue(CommonUsages.triggerButton, out bool isPressed))
        {
            isHeld = isPressed;
        }

        isDown = isHeld && !_prevTrigger;
        _prevTrigger = isHeld;
    }

    private bool ReadADown()
    {
        bool isHeld = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

        if (device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out bool isPressed))
        {
            isHeld = isPressed;
        }

        bool isDown = isHeld && !_prevA;
        _prevA = isHeld;
        return isDown;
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
}