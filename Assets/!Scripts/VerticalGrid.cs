using System.Collections.Generic;
using UnityEngine;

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
    public float gridStep  = 0.2f;
    public Color gridColor = new Color(1f, 1f, 1f, 0.5f);

    [Tooltip("Сдвиг сетки от грани, чтобы не было мерцания (Z-fighting)")]
    public float offsetZ = 0.01f;

    [Header("Состояние")]
    [SerializeField] private bool isGridVisible = false;

    private Mesh     gridMesh;
    private Material gridMaterial;

    private bool    useCustomBounds;
    private Vector3 customCenter;
    private Vector3 customSize;

    private bool    measured;
    private Vector3 measuredCenter;
    private Vector3 measuredSize;

    // зона показа: часть сетки в пределах radius от коробки призрака
    private bool       focusOn;
    private Vector3    focusCenter;
    private Quaternion focusRot;
    private Vector3    focusSize;
    private float      focusRadius;

    private bool    built;
    private Vector3 builtCenter;
    private Vector3 builtSize;
    private float   builtStep;

    public bool IsGridVisible => isGridVisible;

    // ---- Unity ----

    private void Awake()
    {
        // Сетка всегда стартует скрытой (даже если в префабе остался включённый флаг).
        // Её включает только GhostPlacing - когда призрак рядом с моделью.
        if (Application.isPlaying) isGridVisible = false;
    }

    private void OnEnable()
    {
        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        gridMaterial           = new Material(shader) { color = gridColor };
        gridMaterial.hideFlags = HideFlags.HideAndDontSave;

        gridMesh           = new Mesh();
        gridMesh.name      = "Vertical Grid";
        gridMesh.hideFlags = HideFlags.HideAndDontSave;

        built    = false;
        measured = false;
    }

    private void OnDisable()
    {
        if (gridMesh     != null) { DestroyImmediate(gridMesh);     gridMesh     = null; }
        if (gridMaterial != null) { DestroyImmediate(gridMaterial); gridMaterial = null; }
        built = false;
    }

    // ---- публичный API ----

    /// <summary>Показать / спрятать сетку.</summary>
    public void SetGridActive(bool active)
    {
        if (active && !isGridVisible) built = false;    // принудительно перестроить при включении
        isGridVisible = active;
    }

    /// <summary>Задать габариты вручную (центр и размер в локальных осях объекта).</summary>
    public void SetBounds(Vector3 localCenter, Vector3 size)
    {
        useCustomBounds = true;
        customCenter    = localCenter;
        customSize      = size;
        built           = false;
        measured        = false;    // сбрасываем кеш замеров — данные изменились
    }

    public void ClearBounds()
    {
        useCustomBounds = false;
        measured        = false;
        built           = false;
    }

    /// <summary>Рисовать только часть сетки, лежащую в пределах radius от коробки (мировой центр, поворот, размер).</summary>
    public void SetFocusBox(Vector3 worldCenter, Quaternion worldRotation, Vector3 size, float radius)
    {
        // Защита от нулевого кватерниона — если worldRotation не инициализирован, используем identity
        focusOn     = true;
        focusCenter = worldCenter;
        focusRot    = (worldRotation == default) ? Quaternion.identity : worldRotation;
        focusSize   = size;
        focusRadius = radius;
        // Не сбрасываем built здесь: Update сам перестроит сетку при focusOn == true каждый кадр
    }

    public void ClearFocus()
    {
        focusOn = false;
        built   = false;
    }

    public void CopySettingsFrom(VerticalGrid other)
    {
        if (other == null) return;
        gridStep  = other.gridStep;
        gridColor = other.gridColor;
        offsetZ   = other.offsetZ;
        if (gridMaterial != null) gridMaterial.color = gridColor;
        built = false;
    }

    /// <summary>Метод оставлен для совместимости со старым кодом.</summary>
    public void RebuildGrid() => built = false;

    // ---- внутренние методы ----

    /// <summary>
    /// Замеряет габариты по мешам модели в осях этого объекта.
    /// Кеш (measured) сбрасывается через ClearBounds() или SetBounds() — при изменении структуры блока.
    /// </summary>
    private bool MeasureMeshes()
    {
        if (measured) return true;

        bool   has    = false;
        Bounds bounds = new Bounds();
        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 toLocal = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1) * 2f - Vector3.one);
                Vector3 p = toLocal.MultiplyPoint3x4(corner);
                if (has) bounds.Encapsulate(p);
                else { bounds = new Bounds(p, Vector3.zero); has = true; }
            }
        }
        if (!has) return false;

        measuredCenter = bounds.center;
        measuredSize   = bounds.size;
        measured       = true;
        return true;
    }

    private void GetBox(out Vector3 center, out Vector3 size)
    {
        Vector3 scale    = transform.lossyScale;
        Vector3 absScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));

        Vector3 localCenter = Vector3.zero;
        Vector3 localSize   = new Vector3(0.4f, 3f, 0.4f);   // fallback

        if (useCustomBounds)
        {
            localCenter = customCenter;
            localSize   = customSize;
        }
        else
        {
            BoxCollider col = GetComponent<BoxCollider>();
            if (col != null)
            {
                localCenter = col.center;
                localSize   = col.size;
            }
            else if (MeasureMeshes())
            {
                localCenter = measuredCenter;
                localSize   = measuredSize;
            }
        }

        // Центр переводим с учётом знака масштаба (нужно для mirrored блоков),
        // размер — только по модулю (абсолютный габарит)
        center = Vector3.Scale(localCenter, scale);
        size   = Vector3.Scale(localSize,   absScale);
    }

    private void Update()
    {
        if (!isGridVisible || gridMesh == null || gridMaterial == null) return;

        GetBox(out Vector3 center, out Vector3 size);
        float step = Mathf.Max(gridStep, 0.01f);

        // При активной зоне показа сетка перестраивается каждый кадр (призрак движется).
        // Иначе — только при изменении параметров.
        bool needRebuild = focusOn
                           || !built
                           || center != builtCenter
                           || size   != builtSize
                           || !Mathf.Approximately(step, builtStep);

        if (needRebuild)
        {
            BuildMesh(center, size, step);
            built       = true;
            builtCenter = center;
            builtSize   = size;
            builtStep   = step;
        }

        if (gridMesh.vertexCount == 0) return;

        Matrix4x4 matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Graphics.DrawMesh(gridMesh, matrix, gridMaterial, 0);
    }

    private void BuildMesh(Vector3 c, Vector3 size, float step)
    {
        Vector3 h = size * 0.5f;
        List<Vector3> verts = new List<Vector3>();

        // Параметры обрезки по зоне призрака — вычисляем только когда focusOn == true,
        // чтобы не тратить время на Quaternion.Inverse при выключенной зоне.
        Quaternion a         = Quaternion.identity;
        Vector3    b         = Vector3.zero;
        Vector3    focusHalf = Vector3.zero;

        if (focusOn)
        {
            Quaternion invFocus = Quaternion.Inverse(focusRot);
            a         = invFocus * transform.rotation;
            b         = invFocus * (transform.position - focusCenter);
            focusHalf = focusSize * 0.5f + Vector3.one * focusRadius;
        }

        // +Z и -Z грани (линии идут вдоль X)
        AddFace(verts, c + new Vector3(-h.x, -h.y,  h.z + offsetZ), Vector3.right,   size.x, size.y, step, a, b, focusHalf);
        AddFace(verts, c + new Vector3(-h.x, -h.y, -h.z - offsetZ), Vector3.right,   size.x, size.y, step, a, b, focusHalf);
        // +X и -X грани (линии идут вдоль Z)
        AddFace(verts, c + new Vector3( h.x + offsetZ, -h.y, -h.z), Vector3.forward, size.z, size.y, step, a, b, focusHalf);
        AddFace(verts, c + new Vector3(-h.x - offsetZ, -h.y, -h.z), Vector3.forward, size.z, size.y, step, a, b, focusHalf);

        int[] indices = new int[verts.Count];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;

        gridMesh.Clear();
        gridMesh.SetVertices(verts);
        gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        gridMesh.RecalculateBounds();
    }

    private void AddFace(List<Vector3> verts, Vector3 origin, Vector3 u, float uSize, float vSize, float step,
                         Quaternion a, Vector3 b, Vector3 focusHalf)
    {
        // Вертикальные линии
        int nu = Mathf.FloorToInt(uSize / step + 1e-4f);
        for (int i = 0; i <= nu; i++)
        {
            Vector3 p = origin + u * (i * step);
            AddSegment(verts, p, p + Vector3.up * vSize, a, b, focusHalf);
        }
        // Если размер не кратен шагу — добавляем линию точно на краю грани
        if (uSize - nu * step > 1e-3f)
        {
            Vector3 p = origin + u * uSize;
            AddSegment(verts, p, p + Vector3.up * vSize, a, b, focusHalf);
        }

        // Горизонтальные линии
        int nv = Mathf.FloorToInt(vSize / step + 1e-4f);
        for (int i = 0; i <= nv; i++)
        {
            Vector3 p = origin + Vector3.up * (i * step);
            AddSegment(verts, p, p + u * uSize, a, b, focusHalf);
        }
        // Аналогично для высоты
        if (vSize - nv * step > 1e-3f)
        {
            Vector3 p = origin + Vector3.up * vSize;
            AddSegment(verts, p, p + u * uSize, a, b, focusHalf);
        }
    }

    /// <summary>
    /// Добавляет отрезок; при зоне показа обрезает его по коробке призрака, раздутой на radius.
    /// Алгоритм: параметрическое пересечение отрезка с AABB (slab clipping).
    /// </summary>
    private void AddSegment(List<Vector3> verts, Vector3 p0, Vector3 p1,
                            Quaternion a, Vector3 b, Vector3 focusHalf)
    {
        if (!focusOn)
        {
            verts.Add(p0);
            verts.Add(p1);
            return;
        }

        // Переводим концы отрезка в пространство призрака
        Vector3 q0 = a * p0 + b;
        Vector3 q1 = a * p1 + b;
        Vector3 d  = q1 - q0;

        float t0 = 0f, t1 = 1f;
        for (int axis = 0; axis < 3; axis++)
        {
            float h  = focusHalf[axis];
            float s  = q0[axis];
            float dd = d[axis];

            if (Mathf.Abs(dd) < 1e-6f)
            {
                if (Mathf.Abs(s) > h) return;   // параллелен и снаружи — весь отрезок вне зоны
                continue;
            }

            float ta = (-h - s) / dd;
            float tb = ( h - s) / dd;
            if (ta > tb) { float tmp = ta; ta = tb; tb = tmp; }
            t0 = Mathf.Max(t0, ta);
            t1 = Mathf.Min(t1, tb);
            if (t0 >= t1) return;
        }

        verts.Add(Vector3.Lerp(p0, p1, t0));
        verts.Add(Vector3.Lerp(p0, p1, t1));
    }
}

