
using UnityEngine;

/// <summary>
/// Горизонтальная процедурная сетка на плоскости (buildPlane).
/// Отрисовывается вокруг позиции камеры (Camera.main) в пределах viewRadius.
/// Перестраивается только когда камера смещается больше чем на половину шага сетки
/// (в локальных координатах плоскости по осям X/Z).
/// BuildingManager (или любой другой скрипт) включает/выключает через SetGridActive().
/// </summary>
[ExecuteAlways]
public class BuildGrid : MonoBehaviour
{
    [Header("Плоскость")]
    [Tooltip("Transform объекта-пола (Plane). Сетка лежит в его локальной плоскости XZ.")]
    public Transform buildPlane;

    [Header("Настройки сетки")]
    public float gridStep = 0.04f;
    public Color gridColor = new Color(1f, 1f, 1f, 0.5f);

    [Tooltip("Сдвиг от поверхности вдоль локальной оси Y плоскости, чтобы не было Z-fighting.")]
    public float yOffset = 0.01f;

    [Tooltip("Радиус отрисовки сетки вокруг камеры (в локальных единицах плоскости).")]
    public float viewRadius = 1f;

    [Header("Состояние")]
    public bool isGridVisible = true;

    private Mesh _gridMesh;
    private Material _gridMaterial;
    private Vector2 _lastGridCenterXZ;
    private bool _isFirstBuild = true;
    private Color _lastAppliedColor;

    private void OnEnable()
    {
        Shader shader = Shader.Find("Unlit/Color");

        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        _gridMaterial = new Material(shader);
        _gridMaterial.hideFlags = HideFlags.HideAndDontSave;
        _gridMaterial.color = gridColor;
        _lastAppliedColor = gridColor;

        _gridMesh = new Mesh();
        _gridMesh.name = "Procedural Grid";
        _gridMesh.hideFlags = HideFlags.HideAndDontSave;

        _isFirstBuild = true;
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

        _isFirstBuild = true;
    }

    public void SetGridActive(bool active)
    {
        isGridVisible = active;

        if (!active && _gridMesh != null)
        {
            _gridMesh.Clear();
        }
    }

    private void Update()
    {
        if (!isGridVisible || buildPlane == null || _gridMesh == null || _gridMaterial == null)
        {
            return;
        }

        // Синхронизируем цвет с материалом при изменении через Inspector или скрипт.
        if (gridColor != _lastAppliedColor)
        {
            _gridMaterial.color = gridColor;
            _lastAppliedColor = gridColor;
        }

        // Позиция камеры → локальные координаты плоскости.
        Vector3 cameraWorldPosition = Camera.main != null
            ? Camera.main.transform.position
            : Vector3.zero;

        Vector3 localCameraPosition = buildPlane.InverseTransformPoint(cameraWorldPosition);

        // Привязываем центр сетки к шагу, отслеживаем только X/Z.
        float snappedX = Mathf.Round(localCameraPosition.x / gridStep) * gridStep;
        float snappedZ = Mathf.Round(localCameraPosition.z / gridStep) * gridStep;

        Vector2 centerXZ = new Vector2(snappedX, snappedZ);

        // Перестраиваем, если камера сдвинулась больше чем на полшага.
        float rebuildThreshold = gridStep * 0.5f;

        if (_isFirstBuild || Vector2.Distance(centerXZ, _lastGridCenterXZ) > rebuildThreshold)
        {
            RebuildGridAround(centerXZ);
            _lastGridCenterXZ = centerXZ;
            _isFirstBuild = false;
        }

        if (_gridMesh.vertexCount == 0)
        {
            return;
        }

        // Строим матрицу: TRS плоскости + локальный сдвиг по Y.
        // Сдвиг происходит вдоль нормали плоскости, а не вертикально в мире.
        Matrix4x4 gridMatrix = buildPlane.localToWorldMatrix
            * Matrix4x4.Translate(new Vector3(0f, yOffset, 0f));

        Graphics.DrawMesh(_gridMesh, gridMatrix, _gridMaterial, 0);
    }

    public void RebuildGridAround(Vector2 centerXZ)
    {
        if (buildPlane == null || _gridMesh == null)
        {
            return;
        }

        float effectiveStep = Mathf.Max(gridStep, 1e-4f);

        // Определяем границы плоскости в её локальных координатах.
        float planeMinX;
        float planeMaxX;
        float planeMinZ;
        float planeMaxZ;

        GetPlaneBounds(out planeMinX, out planeMaxX, out planeMinZ, out planeMaxZ);

        // Область вокруг камеры.
        float minX = centerXZ.x - viewRadius;
        float maxX = centerXZ.x + viewRadius;
        float minZ = centerXZ.y - viewRadius;
        float maxZ = centerXZ.y + viewRadius;

        // Ограничиваем реальным размером плоскости.
        minX = Mathf.Max(minX, planeMinX);
        maxX = Mathf.Min(maxX, planeMaxX);
        minZ = Mathf.Max(minZ, planeMinZ);
        maxZ = Mathf.Min(maxZ, planeMaxZ);

        // Выравниваем по шагу сетки.
        minX = Mathf.Floor(minX / effectiveStep) * effectiveStep;
        maxX = Mathf.Ceil(maxX / effectiveStep) * effectiveStep;
        minZ = Mathf.Floor(minZ / effectiveStep) * effectiveStep;
        maxZ = Mathf.Ceil(maxZ / effectiveStep) * effectiveStep;

        if (minX >= maxX || minZ >= maxZ)
        {
            _gridMesh.Clear();
            return;
        }

        int linesX = Mathf.RoundToInt((maxX - minX) / effectiveStep) + 1;
        int linesZ = Mathf.RoundToInt((maxZ - minZ) / effectiveStep) + 1;

        // Каждая линия состоит из двух вершин.
        int vertexCount = (linesX + linesZ) * 2;

        Vector3[] vertices = new Vector3[vertexCount];
        int[] indices = new int[vertexCount];

        int vertexIndex = 0;

        // Линии вдоль Z (параллельны оси Z, разделяют по X).
        for (int lineIndex = 0; lineIndex < linesX; lineIndex++)
        {
            float gridX = minX + lineIndex * effectiveStep;

            vertices[vertexIndex] = new Vector3(gridX, 0f, minZ);
            vertices[vertexIndex + 1] = new Vector3(gridX, 0f, maxZ);

            indices[vertexIndex] = vertexIndex;
            indices[vertexIndex + 1] = vertexIndex + 1;

            vertexIndex += 2;
        }

        // Линии вдоль X (параллельны оси X, разделяют по Z).
        for (int lineIndex = 0; lineIndex < linesZ; lineIndex++)
        {
            float gridZ = minZ + lineIndex * effectiveStep;

            vertices[vertexIndex] = new Vector3(minX, 0f, gridZ);
            vertices[vertexIndex + 1] = new Vector3(maxX, 0f, gridZ);

            indices[vertexIndex] = vertexIndex;
            indices[vertexIndex + 1] = vertexIndex + 1;

            vertexIndex += 2;
        }

        _gridMesh.Clear();
        _gridMesh.vertices = vertices;
        _gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        _gridMesh.RecalculateBounds();
    }

    /// <summary>
    /// Возвращает границы плоскости в её локальных координатах.
    /// Если у объекта есть коллайдер или рендерер — берёт их размер.
    /// Иначе использует fallback ±5.
    /// </summary>
    private void GetPlaneBounds(out float minX, out float maxX, out float minZ, out float maxZ)
    {
        // Сначала пробуем коллайдер.
        Collider planeCollider = buildPlane.GetComponentInChildren<Collider>();

        if (planeCollider != null)
        {
            // Bounds коллайдера в мировых координатах переводим в локальные.
            WorldBoundsToLocal(planeCollider.bounds, out minX, out maxX, out minZ, out maxZ);
            return;
        }

        // Затем — рендерер.
        Renderer planeRenderer = buildPlane.GetComponentInChildren<Renderer>();

        if (planeRenderer != null)
        {
            WorldBoundsToLocal(planeRenderer.bounds, out minX, out maxX, out minZ, out maxZ);
            return;
        }

        // Fallback: Unity Plane по умолчанию 10×10 единиц, масштаб 1 → ±5.
        Vector3 planeScale = buildPlane.lossyScale;

        float halfExtentX = Mathf.Abs(planeScale.x) * 5f;
        float halfExtentZ = Mathf.Abs(planeScale.z) * 5f;

        minX = -halfExtentX;
        maxX = halfExtentX;
        minZ = -halfExtentZ;
        maxZ = halfExtentZ;
    }

    private void WorldBoundsToLocal(
        Bounds worldBounds,
        out float minX,
        out float maxX,
        out float minZ,
        out float maxZ)
    {
        // Перебираем 8 углов мирового AABB и переводим их в локальное пространство плоскости.
        Vector3 boundsCenter = worldBounds.center;
        Vector3 boundsExtents = worldBounds.extents;

        minX = float.MaxValue;
        maxX = float.MinValue;
        minZ = float.MaxValue;
        maxZ = float.MinValue;

        for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
        {
            Vector3 worldCorner = boundsCenter + new Vector3(
                (cornerIndex & 1) == 0 ? -boundsExtents.x : boundsExtents.x,
                (cornerIndex & 2) == 0 ? -boundsExtents.y : boundsExtents.y,
                (cornerIndex & 4) == 0 ? -boundsExtents.z : boundsExtents.z);

            Vector3 localCorner = buildPlane.InverseTransformPoint(worldCorner);

            if (localCorner.x < minX)
            {
                minX = localCorner.x;
            }

            if (localCorner.x > maxX)
            {
                maxX = localCorner.x;
            }

            if (localCorner.z < minZ)
            {
                minZ = localCorner.z;
            }

            if (localCorner.z > maxZ)
            {
                maxZ = localCorner.z;
            }
        }
    }
}
