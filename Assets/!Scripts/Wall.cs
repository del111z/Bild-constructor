using System;
using System.Collections.Generic;
using UnityEngine;

// Стена: размер задаётся масштабом объекта. X — длина, Y — высота, Z — ширина.
// Меню меняет размер только через SetSize, поэтому значения в меню и стена всегда совпадают.
public class Wall : MonoBehaviour
{
    public event Action Changed;

    private static readonly List<Wall> walls = new List<Wall>();// все стены на сцене, для проверки пересечений
    private Vector3 meshSize = Vector3.one;// размер меша при масштабе 1
    private Vector3 meshCenter = Vector3.zero;
    private Vector2 textureTiling;// повторов текстуры на метр стены (тайлинг выбранного материала)
    private BuildGrid grid;

    public Vector3 Size => Vector3.Scale(meshSize, transform.localScale);
    public float GridStep => grid != null && grid.gridStep > 0f ? grid.gridStep : 0.2f;

    private void Awake()
    {
        grid = FindFirstObjectByType<BuildGrid>();

        // Габариты всех мешей внутри объекта в его собственных осях: так работают и простой куб,
        // и модели из Blender, где меш лежит в дочернем объекте, повёрнутом на -90° по X
        Bounds bounds = new Bounds();
        bool hasMesh = false;
        foreach (MeshFilter meshFilter in GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter.sharedMesh == null) continue;
            Matrix4x4 toLocal = transform.worldToLocalMatrix * meshFilter.transform.localToWorldMatrix;
            Bounds mesh = meshFilter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)// 8 углов меша
            {
                Vector3 corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3(i & 1, i >> 1 & 1, i >> 2 & 1) * 2f - Vector3.one);
                Vector3 point = toLocal.MultiplyPoint3x4(corner);
                if (hasMesh) bounds.Encapsulate(point);
                else bounds = new Bounds(point, Vector3.zero);
                hasMesh = true;
            }
        }
        if (hasMesh)
        {
            meshSize = bounds.size;
            meshCenter = bounds.center;
        }

        if (GetComponentInChildren<Collider>() == null)// без коллайдера стену не выбрать лучом
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.center = meshCenter;
            box.size = meshSize;
        }
    }

    private void OnEnable()
    {
        walls.Add(this);
    }

    private void OnDisable()
    {
        walls.Remove(this);
    }

    // Размер округляется до шага сетки. На месте остаются начало и низ стены.
    // Если с новым размером стена пересечёт другую, размер не меняется
    public void SetSize(Vector3 newSize)
    {
        float step = GridStep;
        for (int i = 0; i < 3; i++) newSize[i] = Mathf.Clamp(Mathf.Round(newSize[i] / step) * step, step, 50f);
        if ((newSize - Size).sqrMagnitude < 0.000001f) return;

        Vector3 oldScale = transform.localScale;
        Vector3 oldPosition = transform.position;
        Vector3 fixedPoint = GetPoint(-1f, -1f);
        transform.localScale = new Vector3(newSize.x / meshSize.x, newSize.y / meshSize.y, newSize.z / meshSize.z);
        transform.position += fixedPoint - GetPoint(-1f, -1f);
        if (IntersectsOtherWall())
        {
            transform.localScale = oldScale;
            transform.position = oldPosition;
            return;
        }

        UpdateTiling();
        Changed?.Invoke();
    }

    public bool IntersectsOtherWall()
    {
        foreach (Wall other in walls)
        {
            if (other != this && Intersects(other)) return true;
        }
        return false;
    }

    // Стены стоят на линиях сетки: стыковать углом или буквой Т можно,
    // накладываться друг на друга и проходить насквозь нельзя
    private bool Intersects(Wall other)
    {
        const float e = 0.01f;
        Vector3 a0 = GetPoint(-1f, -1f), a1 = GetPoint(1f, -1f);
        Vector3 b0 = other.GetPoint(-1f, -1f), b1 = other.GetPoint(1f, -1f);
        if (a0.y + Size.y <= b0.y + e || b0.y + other.Size.y <= a0.y + e) return false;// разная высота, например разные этажи

        int la = Mathf.Abs(transform.right.x) > 0.5f ? 0 : 2;// ось вдоль стены: 0 — X, 2 — Z
        int lb = Mathf.Abs(other.transform.right.x) > 0.5f ? 0 : 2;
        float aMin = Mathf.Min(a0[la], a1[la]), aMax = Mathf.Max(a0[la], a1[la]);
        float bMin = Mathf.Min(b0[lb], b1[lb]), bMax = Mathf.Max(b0[lb], b1[lb]);
        float ha = Size.z * 0.5f, hb = other.Size.z * 0.5f;// половины толщины

        if (la == lb)// параллельные: перекрываются по длине и задевают друг друга толщиной
        {
            int across = 2 - la;
            return Mathf.Abs(a0[across] - b0[across]) < ha + hb - e && Mathf.Min(aMax, bMax) - Mathf.Max(aMin, bMin) > e;
        }

        // перпендикулярные: ca — линия стены A, cb — линия стены B
        float ca = a0[lb], cb = b0[la];
        bool touch = cb > aMin - hb + e && cb < aMax + hb - e && ca > bMin - ha + e && ca < bMax + ha - e;
        bool joint = Mathf.Abs(cb - aMin) < e || Mathf.Abs(cb - aMax) < e || Mathf.Abs(ca - bMin) < e || Mathf.Abs(ca - bMax) < e;
        return touch && !joint;
    }

    // Точка на стене: x от -1 (начало) до 1 (конец), y от -1 (низ) до 1 (верх), по ширине — середина
    public Vector3 GetPoint(float x, float y)
    {
        return transform.TransformPoint(meshCenter + Vector3.Scale(meshSize * 0.5f, new Vector3(x, y, 0f)));
    }

    public void SetMaterial(Material material)
    {
        if (material == null) return;
        textureTiling = material.mainTextureScale;
        foreach (Renderer part in GetComponentsInChildren<Renderer>()) part.sharedMaterial = material;
        UpdateTiling();
    }

    public void SetColor(Color color)
    {
        // .material создаёт копию, поэтому другие объекты не перекрасятся
        foreach (Renderer part in GetComponentsInChildren<Renderer>()) part.material.color = color;
    }

    // Текстура повторяется по размеру стены, а не растягивается вместе с ней
    private void UpdateTiling()
    {
        if (textureTiling == Vector2.zero) return;// материал из меню ещё не выбирали
        foreach (Renderer part in GetComponentsInChildren<Renderer>())
        {
            part.material.mainTextureScale = Vector2.Scale(textureTiling, new Vector2(Size.x, Size.y));
        }
    }
}
