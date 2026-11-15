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
    public float gridStep   = 0.04f;
    public Color gridColor  = new Color(1f, 1f, 1f, 0.5f);

    [Tooltip("Сдвиг от поверхности вдоль локальной оси Y плоскости, чтобы не было Z-fighting.")]
    public float yOffset = 0.01f;

    [Tooltip("Радиус отрисовки сетки вокруг камеры (в локальных единицах плоскости).")]
    public float viewRadius = 1f;

    [Header("Состояние")]
    public bool isGridVisible = true;

    // ---- приватное ----
    private Mesh     gridMesh;
    private Material gridMaterial;
    private Vector2  lastGridCenterXZ;   // только X/Z в локальных координатах плоскости
    private bool     firstBuild = true;
    private Color    lastAppliedColor;   // для синхронизации цвета при рантайм-изменении

    // ---- Unity ----

    private void OnEnable()
    {
        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        gridMaterial           = new Material(shader);
        gridMaterial.hideFlags = HideFlags.HideAndDontSave;
        gridMaterial.color     = gridColor;
        lastAppliedColor       = gridColor;

        gridMesh           = new Mesh();
        gridMesh.name      = "Procedural Grid";
        gridMesh.hideFlags = HideFlags.HideAndDontSave;

        firstBuild = true;
    }

    private void OnDisable()
    {
        if (gridMesh     != null) { DestroyImmediate(gridMesh);     gridMesh     = null; }
        if (gridMaterial != null) { DestroyImmediate(gridMaterial); gridMaterial = null; }
        firstBuild = true;
    }

    public void SetGridActive(bool active)
    {
        isGridVisible = active;
        if (!active && gridMesh != null) gridMesh.Clear();
    }

    private void Update()
    {
        if (!isGridVisible || buildPlane == null || gridMesh == null || gridMaterial == null)
            return;

        // Синхронизируем цвет с материалом при рантайм-изменении через Inspector или скрипт
        if (gridColor != lastAppliedColor)
        {
            gridMaterial.color = gridColor;
            lastAppliedColor   = gridColor;
        }

        // Позиция камеры → локальные координаты плоскости
        Vector3 camWorld = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        Vector3 local    = buildPlane.InverseTransformPoint(camWorld);

        // Привязываем центр сетки к шагу, отслеживаем только X/Z
        float snappedX = Mathf.Round(local.x / gridStep) * gridStep;
        float snappedZ = Mathf.Round(local.z / gridStep) * gridStep;
        Vector2 centerXZ = new Vector2(snappedX, snappedZ);

        // Перестраиваем, если камера сдвинулась больше чем на полшага
        float rebuildThreshold = gridStep * 0.5f;
        if (firstBuild || Vector2.Distance(centerXZ, lastGridCenterXZ) > rebuildThreshold)
        {
            RebuildGridAround(centerXZ);
            lastGridCenterXZ = centerXZ;
            firstBuild       = false;
        }

        if (gridMesh.vertexCount == 0) return;

        // Строим матрицу: TRS плоскости + локальный сдвиг по Y (вдоль нормали плоскости)
        // Используем localToWorldMatrix плоскости и добавляем yOffset в локальном пространстве,
        // чтобы сдвиг шёл вдоль нормали плоскости, а не вертикально в мире.
        Matrix4x4 m = buildPlane.localToWorldMatrix
                      * Matrix4x4.Translate(new Vector3(0f, yOffset, 0f));
        Graphics.DrawMesh(gridMesh, m, gridMaterial, 0);
    }

    // ---- построение меша ----

    public void RebuildGridAround(Vector2 centerXZ)
    {
        if (buildPlane == null || gridMesh == null) return;

        float step = Mathf.Max(gridStep, 1e-4f);

        // Определяем границы плоскости в её локальных координатах
        float planeMinX, planeMaxX, planeMinZ, planeMaxZ;
        GetPlaneBounds(out planeMinX, out planeMaxX, out planeMinZ, out planeMaxZ);

        // Область вокруг камеры
        float minX = centerXZ.x - viewRadius;
        float maxX = centerXZ.x + viewRadius;
        float minZ = centerXZ.y - viewRadius;
        float maxZ = centerXZ.y + viewRadius;

        // Ограничиваем реальным размером плоскости
        minX = Mathf.Max(minX, planeMinX);
        maxX = Mathf.Min(maxX, planeMaxX);
        minZ = Mathf.Max(minZ, planeMinZ);
        maxZ = Mathf.Min(maxZ, planeMaxZ);

        // Выравниваем по шагу сетки
        minX = Mathf.Floor(minX / step) * step;
        maxX = Mathf.Ceil (maxX / step) * step;
        minZ = Mathf.Floor(minZ / step) * step;
        maxZ = Mathf.Ceil (maxZ / step) * step;

        if (minX >= maxX || minZ >= maxZ)
        {
            gridMesh.Clear();
            return;
        }

        int linesX = Mathf.RoundToInt((maxX - minX) / step) + 1;
        int linesZ = Mathf.RoundToInt((maxZ - minZ) / step) + 1;

        // Каждая линия — 2 вершины
        int vertCount = (linesX + linesZ) * 2;
        Vector3[] vertices = new Vector3[vertCount];
        int[]     indices  = new int[vertCount];

        int v = 0;

        // Линии вдоль Z (параллельны оси Z, разделяют по X)
        for (int i = 0; i < linesX; i++)
        {
            float x = minX + i * step;
            vertices[v]     = new Vector3(x, 0f, minZ);
            vertices[v + 1] = new Vector3(x, 0f, maxZ);
            indices[v]      = v;
            indices[v + 1]  = v + 1;
            v += 2;
        }

        // Линии вдоль X (параллельны оси X, разделяют по Z)
        for (int i = 0; i < linesZ; i++)
        {
            float z = minZ + i * step;
            vertices[v]     = new Vector3(minX, 0f, z);
            vertices[v + 1] = new Vector3(maxX, 0f, z);
            indices[v]      = v;
            indices[v + 1]  = v + 1;
            v += 2;
        }

        gridMesh.Clear();
        gridMesh.vertices = vertices;
        gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        gridMesh.RecalculateBounds();
    }

    // ---- вспомогательное ----

    /// <summary>
    /// Возвращает границы плоскости в её локальных координатах.
    /// Если у объекта есть коллайдер или рендерер — берёт их размер.
    /// Иначе использует fallback ±5.
    /// </summary>
    private void GetPlaneBounds(out float minX, out float maxX, out float minZ, out float maxZ)
    {
        // Сначала пробуем коллайдер
        Collider col = buildPlane.GetComponentInChildren<Collider>();
        if (col != null)
        {
            // bounds коллайдера в мировых координатах → переводим углы в локальные
            WorldBoundsToLocal(col.bounds, out minX, out maxX, out minZ, out maxZ);
            return;
        }

        // Затем — рендерер
        Renderer rend = buildPlane.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            WorldBoundsToLocal(rend.bounds, out minX, out maxX, out minZ, out maxZ);
            return;
        }

        // Fallback: Unity Plane по умолчанию 10×10 единиц, масштаб 1 → ±5
        Vector3 s = buildPlane.lossyScale;
        float hx = Mathf.Abs(s.x) * 5f;
        float hz = Mathf.Abs(s.z) * 5f;
        minX = -hx; maxX = hx;
        minZ = -hz; maxZ = hz;
    }

    private void WorldBoundsToLocal(Bounds wb, out float minX, out float maxX, out float minZ, out float maxZ)
    {
        // Перебираем 8 углов мирового AABB и переводим в локальное пространство плоскости
        Vector3 c = wb.center, e = wb.extents;
        minX = float.MaxValue; maxX = float.MinValue;
        minZ = float.MaxValue; maxZ = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + new Vector3(
                (i & 1) == 0 ? -e.x : e.x,
                (i & 2) == 0 ? -e.y : e.y,
                (i & 4) == 0 ? -e.z : e.z);
            Vector3 lp = buildPlane.InverseTransformPoint(corner);
            if (lp.x < minX) minX = lp.x;
            if (lp.x > maxX) maxX = lp.x;
            if (lp.z < minZ) minZ = lp.z;
            if (lp.z > maxZ) maxZ = lp.z;
        }
    }
}
