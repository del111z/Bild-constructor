using System.Collections.Generic;
using UnityEngine;

/// <summary>Точка, которая остаётся на месте при изменении размера блока в меню редактирования.</summary>
public enum EditAnchor
{
    BottomCenter,   // низ: центр нижней грани (по умолчанию)
    Center,         // центр: центр габаритов
    TopCenter,      // верх: центр верхней грани
    RightCenter,    // справа: центр правой грани (+X модели)
    LeftCenter      // слева: центр левой грани (-X модели)
}

/// <summary>Итог попытки изменить размер.</summary>
public enum ResizeResult { Ok, TooBig, Blocked }

/// <summary>
/// Поставленный блок (этап 8). Это контейнер, внутри которого лежат одна или несколько копий префаба:
/// - размер меняется модульно: копия растягивается до своего предела (stretchLimit), дальше добавляются
///   соседние копии, и вся группа остаётся ОДНИМ объектом (выбирается, вращается, удаляется целиком);
/// - отражение, материал и цвет относятся ко всей группе.
/// </summary>
public class PlacedBlock : MonoBehaviour
{
    /// <summary>Максимальный размер блока по каждой оси, м. Количество копий не ограничено - только габарит.</summary>
    public const float MaxSize = 10f;

    [Tooltip("Номер модели в BuildPlacer.models (по нему ищутся похожие модели и \"применить ко всем\").")]
    public int modelIndex = -1;
    public EditAnchor anchor = EditAnchor.BottomCenter;
    public bool mirrored;

    [Header("Модульное растягивание (берётся из модели в BuildPlacer)")]
    public bool tileX = true;
    public bool tileY = false;
    public bool tileZ = true;
    [Range(0f, 0.95f)] public float stretchLimit = 0.5f;

    public int materialIndex = -1;      // -1 = исходные материалы
    public int colorIndex = -1;         // -1 = исходный цвет
    public Material customMaterial;
    public Color customColor = Color.white;

    private class Copy
    {
        public Transform t;
        public Renderer[] rends;
        public Material[][] orig;
    }

    private readonly List<Copy> copies = new List<Copy>();
    private GameObject prefab;
    private Bounds unitBounds;          // габариты одной копии (масштаб 1) в локальных координатах контейнера
    private Vector3 baseScale = Vector3.one;
    private Vector3 totalSize;          // размер всей группы, м
    private Vector3Int counts = Vector3Int.one;
    private MaterialPropertyBlock mpb;
    private Material[] lockedMats = new Material[0];
    private string[] lockedNames = new string[0];

    // ---------- создание ----------

    /// <summary>Вызывает BuildPlacer.SpawnBlock сразу после создания контейнера.</summary>
    public void Init(GameObject prefabAsset, bool tx, bool ty, bool tz, float limit,
        Material[] lockedMaterials, string[] lockedMaterialNames)
    {
        prefab = prefabAsset;
        if (lockedMaterials != null) lockedMats = lockedMaterials;
        if (lockedMaterialNames != null) lockedNames = lockedMaterialNames;
        tileX = tx; tileY = ty; tileZ = tz;
        stretchLimit = Mathf.Clamp(limit, 0f, 0.95f);
        mpb = new MaterialPropertyBlock();

        // модель теперь рисуют копии внутри контейнера; собственные рендереры корня префаба прячем, чтобы не было двойника
        foreach (Renderer rootRenderer in GetComponents<Renderer>())
            rootRenderer.enabled = false;

        foreach (Transform child in transform)
        {
            if (child.name != "SelectionOutline")
                Destroy(child.gameObject);
        }

        Copy first = CreateCopy();
        baseScale = first.t.localScale;
        unitBounds = ComputeBounds(first);
        totalSize = unitBounds.size;
        counts = Vector3Int.one;

        // ВАЖНО: Проверяем, есть ли на корневом объекте коллайдер для выбора лучом. 
        // Если нет — вешаем BoxCollider по габаритам блока.
        if (GetComponent<Collider>() == null)
        {
            BoxCollider bc = gameObject.AddComponent<BoxCollider>();
            bc.center = unitBounds.center;
            bc.size = unitBounds.size;
        }
    }

    /// <summary>Оставлено для совместимости: всё готово после Init.</summary>
    public void EnsureInit() { }

    private Copy CreateCopy()
    {
        GameObject go = Instantiate(prefab, transform, false);
        go.name = prefab.name;
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        // у импортированных моделей часто нет коллайдеров - без них блок не найти лучом и пересечением
        if (go.GetComponentInChildren<Collider>() == null)
        {
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                mf.gameObject.AddComponent<MeshCollider>();
        }

        var list = new List<Renderer>();
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is LineRenderer || r is TrailRenderer || r is ParticleSystemRenderer) continue;
            list.Add(r);
        }
        Copy c = new Copy { t = go.transform, rends = list.ToArray() };
        c.orig = new Material[c.rends.Length][];
        for (int i = 0; i < c.rends.Length; i++) c.orig[i] = c.rends[i].sharedMaterials;
        copies.Add(c);
        return c;
    }

    private Bounds ComputeBounds(Copy c)
    {
        bool init = false;
        Bounds lb = new Bounds();
        foreach (Renderer r in c.rends)
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            else
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh;
            }

            Vector3 mc, me;
            Transform src;
            if (mesh != null) { mc = mesh.bounds.center; me = mesh.bounds.extents; src = r.transform; }
            else { mc = r.bounds.center; me = r.bounds.extents; src = null; }

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mc + Vector3.Scale(me, new Vector3(
                    (i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 world = src != null ? src.TransformPoint(corner) : corner;
                Vector3 p = transform.InverseTransformPoint(world);
                if (!init) { lb = new Bounds(p, Vector3.zero); init = true; }
                else lb.Encapsulate(p);
            }
        }
        if (!init) lb = new Bounds(Vector3.zero, Vector3.one);
        return lb;
    }

    // ---------- размер ----------

    /// <summary>Габариты всей группы в локальных координатах контейнера.</summary>
    public Bounds LocalBounds
    {
        get { return new Bounds(unitBounds.min + totalSize * 0.5f, totalSize); }
    }

    /// <summary>Размер всей группы в метрах по осям модели: X - ширина, Y - высота, Z - длина.</summary>
    public Vector3 GetSize() { return totalSize; }

    public bool GetTile(int axis) { return axis == 0 ? tileX : axis == 1 ? tileY : tileZ; }

    /// <summary>Включить/выключить набор копиями по оси (0 - X, 1 - Y, 2 - Z). Размер группы сохраняется.</summary>
    public ResizeResult SetTile(int axis, bool value)
    {
        bool old = GetTile(axis);
        if (old == value) return ResizeResult.Ok;
        WriteTile(axis, value);
        ResizeResult r = SetSize(totalSize);
        if (r != ResizeResult.Ok) WriteTile(axis, old);     // не получилось - возвращаем как было
        return r;
    }

    private void WriteTile(int axis, bool v)
    {
        if (axis == 0) tileX = v; else if (axis == 1) tileY = v; else tileZ = v;
    }

    /// <summary>Сколько копий по каждой оси.</summary>
    public Vector3Int GetCounts() { return counts; }

    public Vector3 AnchorLocal(EditAnchor a) { return AnchorOf(LocalBounds, a); }

    private static Vector3 AnchorOf(Bounds b, EditAnchor a)
    {
        Vector3 c = b.center, e = b.extents;
        switch (a)
        {
            case EditAnchor.Center: return c;
            case EditAnchor.TopCenter: return new Vector3(c.x, c.y + e.y, c.z);
            case EditAnchor.RightCenter: return new Vector3(c.x + e.x, c.y, c.z);
            case EditAnchor.LeftCenter: return new Vector3(c.x - e.x, c.y, c.z);
            default: return new Vector3(c.x, c.y - e.y, c.z);
        }
    }

    /// <summary>
    /// Задать размер группы. Размер может немного отличаться от запрошенного (предел растягивания).
    /// TooBig - габарит по какой-то оси получился бы больше MaxSize; Blocked - при увеличении группа упёрлась бы в соседние объекты.
    /// В обоих случаях ничего не меняется. Уменьшать можно всегда.
    /// </summary>
    public ResizeResult SetSize(Vector3 want)
    {
        return SetSizeCore(want, -1, 0);
    }

    /// <summary>
    /// Растягивание "ручкой": меняет размер по одной оси (0 - X, 1 - Y, 2 - Z), потянув за грань со стороны sign (+1 или -1).
    /// Противоположная грань остаётся на месте. Правила те же, что у SetSize: модульное копирование по галочкам
    /// (tileX/Y/Z), предел растягивания, проверка соседей и лимит копий.
    /// </summary>
    public ResizeResult SetAxisFromFace(int axis, int sign, float wantAxis)
    {
        Vector3 want = totalSize;
        want[axis] = wantAxis;
        return SetSizeCore(want, axis, sign >= 0 ? 1 : -1);
    }

    /// <summary>Точка, которая остаётся на месте: точка привязки блока или (для ручки) центр грани, противоположной вытягиваемой.</summary>
    private Vector3 PinPoint(Bounds b, int faceAxis, int faceSign)
    {
        if (faceAxis < 0) return AnchorOf(b, anchor);
        Vector3 pt = b.center;
        pt[faceAxis] -= faceSign * b.extents[faceAxis];
        return pt;
    }

    private ResizeResult SetSizeCore(Vector3 want, int faceAxis, int faceSign)
    {
        if (!Plan(want, out int[] n, out float[] f)) return ResizeResult.TooBig;

        Vector3 fv = new Vector3(f[0], f[1], f[2]);
        Vector3 s = Vector3.Scale(unitBounds.size, fv);
        Vector3 newTotal = new Vector3(n[0] * s.x, n[1] * s.y, n[2] * s.z);
        Vector3 before = transform.TransformPoint(PinPoint(LocalBounds, faceAxis, faceSign));

        bool grows = newTotal.x > totalSize.x + 1e-4f || newTotal.y > totalSize.y + 1e-4f || newTotal.z > totalSize.z + 1e-4f;
        if (grows)
        {
     
            Bounds nb = new Bounds(unitBounds.min + newTotal * 0.5f, newTotal);
            Vector3 sc = transform.localScale;
            Quaternion rot = transform.rotation;
            Vector3 anchorAfter = transform.position + rot * Vector3.Scale(sc, PinPoint(nb, faceAxis, faceSign));
            Vector3 newPos = transform.position + (before - anchorAfter);
            Vector3 centerW = newPos + rot * Vector3.Scale(sc, nb.center);
            Vector3 ext = Vector3.Scale(nb.extents, new Vector3(Mathf.Abs(sc.x), Mathf.Abs(sc.y), Mathf.Abs(sc.z)));

            Collider[] overlaps = Physics.OverlapBox(centerW, ext * 0.98f, rot, ~0, QueryTriggerInteraction.Ignore);
            foreach (var c in overlaps)
            {
                PlacedBlock owner = c.GetComponentInParent<PlacedBlock>();
                if (owner != null && owner == this) continue;
                if (owner != null) return ResizeResult.Blocked; // мешает соседний блок
            }
        }

        Apply(n, f);
        Vector3 after = transform.TransformPoint(PinPoint(LocalBounds, faceAxis, faceSign));
        transform.position += before - after;       // точка привязки (или противоположная грань) остаётся на месте
        return ResizeResult.Ok;
    }

    /// <summary>Считает, сколько копий и с каким растяжением нужно по каждой оси.</summary>
    private bool Plan(Vector3 want, out int[] n, out float[] f)
    {
        Vector3 u = unitBounds.size;
        bool[] tile = { tileX, tileY, tileZ };
        n = new int[3];
        f = new float[3];

        for (int a = 0; a < 3; a++)
        {
            float un = Mathf.Max(u[a], 1e-4f);
            float x = Mathf.Max(want[a], 0.01f) / un;       // во сколько раз просим больше одной копии

            if (!tile[a])
            {
                n[a] = 1;
                f[a] = x;                                    // эта ось просто растягивается
                continue;
            }

            // кандидаты: меньше копий (сильнее растянуты) или больше (сильнее сжаты)
            int lo = Mathf.Max(1, Mathf.FloorToInt(x + 1e-4f));
            int hi = Mathf.Max(1, Mathf.CeilToInt(x - 1e-4f));
            float flo = x / lo, fhi = x / hi;
            float min = 1f - stretchLimit, max = 1f + stretchLimit;
            bool okLo = flo >= min - 1e-4f && flo <= max + 1e-4f;
            bool okHi = fhi >= min - 1e-4f && fhi <= max + 1e-4f;

            bool useLo;
            if (okLo && !okHi) useLo = true;
            else if (!okLo && okHi) useLo = false;
            else useLo = Mathf.Abs(flo - 1f) <= Mathf.Abs(fhi - 1f);   // ближе к исходному размеру; при равенстве - меньше копий

            n[a] = useLo ? lo : hi;
            f[a] = Mathf.Clamp(useLo ? flo : fhi, min, max);

            // из-за предела растягивания габарит мог чуть вылезти за максимум - тогда берём на копию меньше
            while (n[a] > 1 && n[a] * un * f[a] > MaxSize + 1e-3f)
            {
                n[a]--;
                f[a] = Mathf.Clamp(x / n[a], min, max);
            }
        }

        for (int a = 0; a < 3; a++)
            if (n[a] * Mathf.Max(u[a], 1e-4f) * f[a] > MaxSize + 1e-3f) return false;
        return true;
    }

    private void Apply(int[] n, float[] f)
    {
        Vector3 fv = new Vector3(f[0], f[1], f[2]);
        Vector3 s = Vector3.Scale(unitBounds.size, fv);
        Vector3 umin = unitBounds.min;

        int total = n[0] * n[1] * n[2];

        while (copies.Count < total) CreateCopy();
        while (copies.Count > total)
        {
            Copy last = copies[copies.Count - 1];
            copies.RemoveAt(copies.Count - 1);
            if (last.t != null) Destroy(last.t.gameObject);
        }

        int index = 0;
        for (int k = 0; k < n[2]; k++)
        {
            for (int j = 0; j < n[1]; j++)
            {
                for (int i = 0; i < n[0]; i++)
                {
                    Copy c = copies[index++];
                    if (c.t != null)
                    {
                        c.t.gameObject.SetActive(true);
                        c.t.localRotation = Quaternion.identity;
                        c.t.localScale = Vector3.Scale(baseScale, fv);
                        c.t.localPosition = umin + new Vector3(i * s.x, j * s.y, k * s.z) - Vector3.Scale(fv, umin);
                    }
                }
            }
        }

        counts = new Vector3Int(n[0], n[1], n[2]);
        totalSize = new Vector3(n[0] * s.x, n[1] * s.y, n[2] * s.z);
        ReapplyLook();
    }

    // ---------- отражение ----------

    public void SetMirrored(bool value)
    {
        if (value == mirrored) return;
        Vector3 before = transform.TransformPoint(LocalBounds.center);
        mirrored = value;
        transform.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);   // отражается вся группа сразу
        Vector3 after = transform.TransformPoint(LocalBounds.center);
        transform.position += before - after;                               // блок не "прыгает"
    }

    public void ToggleMirrored() { SetMirrored(!mirrored); }

    // ---------- материал и цвет ----------

    /// <summary>Материал, который меню менять не должно (стекло и всё, что перечислено в настройках модели).</summary>
    private bool IsLocked(Material m)
    {
        if (m == null) return false;
        if (m.renderQueue >= 3000) return true;            // прозрачные материалы (стекло) не трогаем
        foreach (Material lm in lockedMats)
            if (lm != null && (lm == m || lm.name == m.name)) return true;
        foreach (string nm in lockedNames)
            if (!string.IsNullOrWhiteSpace(nm) && m.name.IndexOf(nm.Trim(), System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    /// <summary>m == null - вернуть исходные материалы.</summary>
    public void SetMaterial(Material m, int index)
    {
        customMaterial = m;
        materialIndex = m == null ? -1 : index;
        ApplyMaterialAll();
    }

    public void SetColor(Color c, int index)
    {
        customColor = c;
        colorIndex = index;
        ApplyColorAll();
    }

    public void ClearColor()
    {
        colorIndex = -1;
        ApplyColorAll();
    }

    private void ApplyMaterialAll()
    {
        foreach (Copy c in copies)
        {
            for (int i = 0; i < c.rends.Length; i++)
            {
                if (c.rends[i] == null) continue;
                Material[] orig = c.orig[i];
                Material[] arr = new Material[orig.Length];
                for (int j = 0; j < arr.Length; j++)
                    arr[j] = (customMaterial == null || IsLocked(orig[j])) ? orig[j] : customMaterial;
                c.rends[i].sharedMaterials = arr;
            }
        }
    }

    private void ApplyColorAll()
    {
        foreach (Copy c in copies)
        {
            for (int i = 0; i < c.rends.Length; i++)
            {
                if (c.rends[i] == null) continue;
                for (int j = 0; j < c.orig[i].Length; j++)
                {
                    if (colorIndex < 0) { c.rends[i].SetPropertyBlock(null, j); continue; }
                    if (IsLocked(c.orig[i][j])) continue;
                    c.rends[i].GetPropertyBlock(mpb, j);
                    mpb.SetColor("_BaseColor", customColor);   // URP
                    mpb.SetColor("_Color", customColor);       // Built-in
                    c.rends[i].SetPropertyBlock(mpb, j);
                }
            }
        }
    }

    /// <summary>Новые копии должны выглядеть так же, как остальные.</summary>
    private void ReapplyLook()
    {
        if (customMaterial != null) ApplyMaterialAll();
        if (colorIndex >= 0) ApplyColorAll();
    }

    // ---------- "применить ко всем" ----------

    public void CopyEditFrom(PlacedBlock s)
    {
        if (s == null || s == this) return;

        anchor = s.anchor;
        if (mirrored != s.mirrored) SetMirrored(s.mirrored);
        tileX = s.tileX; tileY = s.tileY; tileZ = s.tileZ;
        SetSize(s.totalSize);

        if (s.materialIndex >= 0 && s.customMaterial != null) SetMaterial(s.customMaterial, s.materialIndex);
        else SetMaterial(null, -1);

        if (s.colorIndex >= 0) SetColor(s.customColor, s.colorIndex);
        else ClearColor();
    }
}
