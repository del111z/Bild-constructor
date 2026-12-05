
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Вертикальная сетка на боковых гранях модели (шаг gridStep, по умолчанию 0.2 м).
/// По умолчанию сетка скрыта. Её включает GhostPlacing: когда призрак подносят к модели,
/// на этой модели рисуется сетка только в пределах focusRadius (1 м) от габаритов призрака.
/// Размеры берутся из BoxCollider, из SetBounds или (если их нет) по мешам модели.
/// Сетка строится в метрах и не искажается масштабом объекта.
/// </summary>
[ExecuteAlways]
public class VerticalGrid : MonoBehaviour
{
    [Header("Настройки сетки")]
    public float gridStep = 0.2f;
    public Color gridColor = new Color(1f, 1f, 1f, 0.5f);

    [Tooltip("Сдвиг сетки от грани, чтобы не было мерцания (Z-fighting)")]
    public float offsetZ = 0.01f;

    [Header("Состояние")]
    [FormerlySerializedAs("isGridVisible")]
    [SerializeField] private bool _isGridVisible = false;

    private Mesh _gridMesh;
    private Material _gridMaterial;

    private bool _useCustomBounds;
    private Vector3 _customCenter;
    private Vector3 _customSize;

    private bool _isMeasured;
    private Vector3 _measuredCenter;
    private Vector3 _measuredSize;

    // Зона показа: часть сетки в пределах radius от коробки призрака.
    private bool _isFocusEnabled;
    private Vector3 _focusCenter;
    private Quaternion _focusRotation;
    private Vector3 _focusSize;
    private float _focusRadius;

    private bool _isBuilt;
    private Vector3 _builtCenter;
    private Vector3 _builtSize;
    private float _builtStep;

    public bool IsGridVisible => _isGridVisible;

    private void Awake()
    {
        // Сетка всегда стартует скрытой (даже если в префабе остался включённый флаг).
        // Её включает только GhostPlacing — когда призрак рядом с моделью.
        if (Application.isPlaying)
        {
            _isGridVisible = false;
        }
    }

    private void OnEnable()
    {
        Shader shader = Shader.Find("Unlit/Color");

        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        _gridMaterial = new Material(shader) { color = gridColor };
        _gridMaterial.hideFlags = HideFlags.HideAndDontSave;

        _gridMesh = new Mesh();
        _gridMesh.name = "Vertical Grid";
        _gridMesh.hideFlags = HideFlags.HideAndDontSave;

        _isBuilt = false;
        _isMeasured = false;
    }

    private void OnDisable()
    {
        if (_gridMesh != null)
        {
            DestroyImmediate(_gridMesh);
            _gridMesh = null;
        }

        if (_gridMaterial != null)
        {
            DestroyImmediate(_gridMaterial);
            _gridMaterial = null;
        }

        _isBuilt = false;
    }

    /// <summary>
    /// Показать / спрятать сетку.
    /// </summary>
    public void SetGridActive(bool active)
    {
        if (active && !_isGridVisible)
        {
            _isBuilt = false;
        }

        _isGridVisible = active;
    }

    /// <summary>
    /// Задать габариты вручную (центр и размер в локальных осях объекта).
    /// </summary>
    public void SetBounds(Vector3 localCenter, Vector3 size)
    {
        _useCustomBounds = true;
        _customCenter = localCenter;
        _customSize = size;
        _isBuilt = false;
        _isMeasured = false;
    }

    public void ClearBounds()
    {
        _useCustomBounds = false;
        _isMeasured = false;
        _isBuilt = false;
    }

    /// <summary>
    /// Рисовать только часть сетки, лежащую в пределах radius от коробки
    /// (мировой центр, поворот, размер).
    /// </summary>
    public void SetFocusBox(
        Vector3 worldCenter,
        Quaternion worldRotation,
        Vector3 size,
        float radius)
    {
        // Защита от нулевого кватерниона.
        // Если worldRotation не инициализирован, используем identity.
        _isFocusEnabled = true;
        _focusCenter = worldCenter;
        _focusRotation = (worldRotation == default) ? Quaternion.identity : worldRotation;
        _focusSize = size;
        _focusRadius = radius;

        // Не сбрасываем _isBuilt здесь:
        // Update сам перестроит сетку при активной зоне показа.
    }

    public void ClearFocus()
    {
        _isFocusEnabled = false;
        _isBuilt = false;
    }

    public void CopySettingsFrom(VerticalGrid other)
    {
        if (other == null)
        {
            return;
        }

        gridStep = other.gridStep;
        gridColor = other.gridColor;
        offsetZ = other.offsetZ;

        if (_gridMaterial != null)
        {
            _gridMaterial.color = gridColor;
        }

        _isBuilt = false;
    }

    /// <summary>
    /// Метод оставлен для совместимости со старым кодом.
    /// </summary>
    public void RebuildGrid()
    {
        _isBuilt = false;
    }

    /// <summary>
    /// Замеряет габариты по мешам модели в осях этого объекта.
    /// Кеш сбрасывается через ClearBounds() или SetBounds().
    /// </summary>
    private bool MeasureMeshes()
    {
        if (_isMeasured)
        {
            return true;
        }

        bool hasBounds = false;
        Bounds bounds = new Bounds();

        foreach (MeshFilter meshFilter in GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter.sharedMesh == null)
            {
                continue;
            }

            Matrix4x4 localMatrix =
                transform.worldToLocalMatrix * meshFilter.transform.localToWorldMatrix;

            Bounds meshBounds = meshFilter.sharedMesh.bounds;

            for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
            {
                Vector3 corner = meshBounds.center + Vector3.Scale(
                    meshBounds.extents,
                    new Vector3(
                        cornerIndex & 1,
                        (cornerIndex >> 1) & 1,
                        (cornerIndex >> 2) & 1) * 2f - Vector3.one);

                Vector3 localPoint = localMatrix.MultiplyPoint3x4(corner);

                if (hasBounds)
                {
                    bounds.Encapsulate(localPoint);
                }
                else
                {
                    bounds = new Bounds(localPoint, Vector3.zero);
                    hasBounds = true;
                }
            }
        }

        if (!hasBounds)
        {
            return false;
        }

        _measuredCenter = bounds.center;
        _measuredSize = bounds.size;
        _isMeasured = true;

        return true;
    }

    private void GetBox(out Vector3 center, out Vector3 size)
    {
        Vector3 objectScale = transform.lossyScale;

        Vector3 absoluteScale = new Vector3(
            Mathf.Abs(objectScale.x),
            Mathf.Abs(objectScale.y),
            Mathf.Abs(objectScale.z));

        Vector3 localCenter = Vector3.zero;
        Vector3 localSize = new Vector3(0.4f, 3f, 0.4f);

        if (_useCustomBounds)
        {
            localCenter = _customCenter;
            localSize = _customSize;
        }
        else
        {
            BoxCollider boxCollider = GetComponent<BoxCollider>();

            if (boxCollider != null)
            {
                localCenter = boxCollider.center;
                localSize = boxCollider.size;
            }
            else if (MeasureMeshes())
            {
                localCenter = _measuredCenter;
                localSize = _measuredSize;
            }
        }

        // Центр переводим с учётом знака масштаба (нужно для mirrored блоков).
        // Размер — только по модулю (абсолютный габарит).
        center = Vector3.Scale(localCenter, objectScale);
        size = Vector3.Scale(localSize, absoluteScale);
    }

    private void Update()
    {
        if (!_isGridVisible || _gridMesh == null || _gridMaterial == null)
        {
            return;
        }

        GetBox(out Vector3 center, out Vector3 size);

        float effectiveStep = Mathf.Max(gridStep, 0.01f);

        // При активной зоне показа сетка перестраивается каждый кадр.
        // Иначе — только при изменении параметров.
        bool needRebuild = _isFocusEnabled
                           || !_isBuilt
                           || center != _builtCenter
                           || size != _builtSize
                           || !Mathf.Approximately(effectiveStep, _builtStep);

        if (needRebuild)
        {
            BuildMesh(center, size, effectiveStep);

            _isBuilt = true;
            _builtCenter = center;
            _builtSize = size;
            _builtStep = effectiveStep;
        }

        if (_gridMesh.vertexCount == 0)
        {
            return;
        }

        Matrix4x4 gridMatrix = Matrix4x4.TRS(
            transform.position,
            transform.rotation,
            Vector3.one);

        Graphics.DrawMesh(_gridMesh, gridMatrix, _gridMaterial, 0);
    }

    private void BuildMesh(Vector3 center, Vector3 size, float step)
    {
        Vector3 halfSize = size * 0.5f;
        List<Vector3> vertices = new List<Vector3>();

        // Параметры обрезки по зоне призрака.
        // Вычисляем только когда зона активна.
        Quaternion inverseFocusRotation = Quaternion.identity;
        Vector3 focusOffset = Vector3.zero;
        Vector3 expandedFocusHalfSize = Vector3.zero;

        if (_isFocusEnabled)
        {
            Quaternion inverseFocus = Quaternion.Inverse(_focusRotation);

            inverseFocusRotation = inverseFocus * transform.rotation;
            focusOffset = inverseFocus * (transform.position - _focusCenter);
            expandedFocusHalfSize = _focusSize * 0.5f + Vector3.one * _focusRadius;
        }

        // +Z и -Z грани (линии идут вдоль X).
        AddFace(
            vertices,
            center + new Vector3(-halfSize.x, -halfSize.y, halfSize.z + offsetZ),
            Vector3.right,
            size.x,
            size.y,
            step,
            inverseFocusRotation,
            focusOffset,
            expandedFocusHalfSize);

        AddFace(
            vertices,
            center + new Vector3(-halfSize.x, -halfSize.y, -halfSize.z - offsetZ),
            Vector3.right,
            size.x,
            size.y,
            step,
            inverseFocusRotation,
            focusOffset,
            expandedFocusHalfSize);

        // +X и -X грани (линии идут вдоль Z).
        AddFace(
            vertices,
            center + new Vector3(halfSize.x + offsetZ, -halfSize.y, -halfSize.z),
            Vector3.forward,
            size.z,
            size.y,
            step,
            inverseFocusRotation,
            focusOffset,
            expandedFocusHalfSize);

        AddFace(
            vertices,
            center + new Vector3(-halfSize.x - offsetZ, -halfSize.y, -halfSize.z),
            Vector3.forward,
            size.z,
            size.y,
            step,
            inverseFocusRotation,
            focusOffset,
            expandedFocusHalfSize);

        int[] indices = new int[vertices.Count];

        for (int vertexIndex = 0; vertexIndex < indices.Length; vertexIndex++)
        {
            indices[vertexIndex] = vertexIndex;
        }

        _gridMesh.Clear();
        _gridMesh.SetVertices(vertices);
        _gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        _gridMesh.RecalculateBounds();
    }

    private void AddFace(
        List<Vector3> vertices,
        Vector3 origin,
        Vector3 axisDirection,
        float axisSize,
        float verticalSize,
        float step,
        Quaternion inverseFocusRotation,
        Vector3 focusOffset,
        Vector3 expandedFocusHalfSize)
    {
        // Вертикальные линии.
        int horizontalLineCount = Mathf.FloorToInt(axisSize / step + 1e-4f);

        for (int lineIndex = 0; lineIndex <= horizontalLineCount; lineIndex++)
        {
            Vector3 point = origin + axisDirection * (lineIndex * step);

            AddSegment(
                vertices,
                point,
                point + Vector3.up * verticalSize,
                inverseFocusRotation,
                focusOffset,
                expandedFocusHalfSize);
        }

        // Если размер не кратен шагу — добавляем линию точно на краю грани.
        if (axisSize - horizontalLineCount * step > 1e-3f)
        {
            Vector3 point = origin + axisDirection * axisSize;

            AddSegment(
                vertices,
                point,
                point + Vector3.up * verticalSize,
                inverseFocusRotation,
                focusOffset,
                expandedFocusHalfSize);
        }

        // Горизонтальные линии.
        int verticalLineCount = Mathf.FloorToInt(verticalSize / step + 1e-4f);

        for (int lineIndex = 0; lineIndex <= verticalLineCount; lineIndex++)
        {
            Vector3 point = origin + Vector3.up * (lineIndex * step);

            AddSegment(
                vertices,
                point,
                point + axisDirection * axisSize,
                inverseFocusRotation,
                focusOffset,
                expandedFocusHalfSize);
        }

        // Аналогично для высоты.
        if (verticalSize - verticalLineCount * step > 1e-3f)
        {
            Vector3 point = origin + Vector3.up * verticalSize;

            AddSegment(
                vertices,
                point,
                point + axisDirection * axisSize,
                inverseFocusRotation,
                focusOffset,
                expandedFocusHalfSize);
        }
    }

    /// <summary>
    /// Добавляет отрезок; при зоне показа обрезает его по коробке призрака,
    /// раздутой на radius.
    /// Алгоритм: параметрическое пересечение отрезка с AABB (slab clipping).
    /// </summary>
    private void AddSegment(
        List<Vector3> vertices,
        Vector3 startPoint,
        Vector3 endPoint,
        Quaternion inverseFocusRotation,
        Vector3 focusOffset,
        Vector3 expandedFocusHalfSize)
    {
        if (!_isFocusEnabled)
        {
            vertices.Add(startPoint);
            vertices.Add(endPoint);
            return;
        }

        // Переводим концы отрезка в пространство призрака.
        Vector3 localStart = inverseFocusRotation * startPoint + focusOffset;
        Vector3 localEnd = inverseFocusRotation * endPoint + focusOffset;
        Vector3 segmentDirection = localEnd - localStart;

        float startParameter = 0f;
        float endParameter = 1f;

        for (int axis = 0; axis < 3; axis++)
        {
            float halfExtent = expandedFocusHalfSize[axis];
            float startCoordinate = localStart[axis];
            float directionComponent = segmentDirection[axis];

            if (Mathf.Abs(directionComponent) < 1e-6f)
            {
                if (Mathf.Abs(startCoordinate) > halfExtent)
                {
                    return;
                }

                continue;
            }

            float entryParameter = (-halfExtent - startCoordinate) / directionComponent;
            float exitParameter = (halfExtent - startCoordinate) / directionComponent;

            if (entryParameter > exitParameter)
            {
                float temporaryParameter = entryParameter;
                entryParameter = exitParameter;
                exitParameter = temporaryParameter;
            }

            startParameter = Mathf.Max(startParameter, entryParameter);
            endParameter = Mathf.Min(endParameter, exitParameter);

            if (startParameter >= endParameter)
            {
                return;
            }
        }

        vertices.Add(Vector3.Lerp(startPoint, endPoint, startParameter));
        vertices.Add(Vector3.Lerp(startPoint, endPoint, endParameter));
    }
}
