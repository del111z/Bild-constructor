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
public enum ResizeResult
{
    Ok,
    TooBig,
    Blocked
}

/// <summary>
/// Гарантирует, что VerticalGrid есть на ВСЕХ PlacedBlock в сцене сразу после загрузки.
/// Нужно для блоков, которые были добавлены в сцену до того, как Init() начал добавлять его автоматически.
/// </summary>
internal static class VerticalGridAutoAdd
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureAllBlocks()
    {
        foreach (PlacedBlock pb in UnityEngine.Object.FindObjectsByType<PlacedBlock>(FindObjectsSortMode.None))
        {
            if (pb.GetComponent<VerticalGrid>() == null)
                pb.gameObject.AddComponent<VerticalGrid>();
        }
    }
}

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
        public Bounds local;
    }

    private readonly List<Copy> _copies = new List<Copy>();
    private readonly List<Copy> _pieces = new List<Copy>();   // куски стены вокруг проёмов

    private System.Collections.Generic.IEnumerable<Copy> GetAllCopies()
    {
        foreach (Copy c in _copies)
        {
            yield return c;
        }
        foreach (Copy c in _pieces)
        {
            yield return c;
        }
    }

    /// <summary>Ось толщины стены (самая короткая сторона одной копии) в мировых координатах.</summary>
    public Vector3 ThicknessAxisWorld()
    {
        Vector3 local = Vector3.zero;
        local[GetDepthAxis()] = 1f;
        return (transform.rotation * local).normalized;
    }

    /// <summary>Центр габаритов группы в мировых координатах.</summary>
    public Vector3 WorldCenter { get { return transform.TransformPoint(LocalBounds.center); } }

    private GameObject _prefab;
    private Bounds _unitBounds;          // габариты одной копии (масштаб 1) в локальных координатах контейнера
    private Vector3 _baseScale = Vector3.one;
    private Vector3 _totalSize;          // размер всей группы, м
    private Vector3Int _counts = Vector3Int.one;
    private MaterialPropertyBlock _mpb;
    private Material[] _lockedMats = new Material[0];
    private string[] _lockedNames = new string[0];


    // ---------- создание ----------

    /// <summary>Вызывает BuildPlacer.SpawnBlock сразу после создания контейнера.</summary>
    public void Init(GameObject prefabAsset, bool tx, bool ty, bool tz, float limit,
        Material[] lockedMaterials, string[] lockedMaterialNames)
    {
        _prefab = prefabAsset;
        if (lockedMaterials != null)
        {
            _lockedMats = lockedMaterials;
        }
        if (lockedMaterialNames != null)
        {
            _lockedNames = lockedMaterialNames;
        }
        tileX = tx; tileY = ty; tileZ = tz;
        stretchLimit = Mathf.Clamp(limit, 0f, 0.95f);
        _mpb = new MaterialPropertyBlock();

        Copy first = CreateCopy();
        _baseScale = first.t.localScale;
        _unitBounds = ComputeBounds(first);
        _totalSize = _unitBounds.size;
        _counts = Vector3Int.one;

        // Автоматически добавляем VerticalGrid, если его ещё нет
        if (GetComponent<VerticalGrid>() == null)
            gameObject.AddComponent<VerticalGrid>();
    }

    /// <summary>Оставлено для совместимости: всё готово после Init.</summary>
    public void EnsureInit() { }

    private Copy CreateCopy(bool piece = false)
    {
        GameObject go = Instantiate(_prefab, transform, false);
        go.name = _prefab.name;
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
            if (r is LineRenderer || r is TrailRenderer || r is ParticleSystemRenderer)
            {
                continue;
            }
            list.Add(r);
        }
        Copy c = new Copy { t = go.transform, rends = list.ToArray() };
        c.orig = new Material[c.rends.Length][];
        for (int i = 0; i < c.rends.Length; i++)
        {
            c.orig[i] = c.rends[i].sharedMaterials;
        }
        (piece ? _pieces : _copies).Add(c);
        return c;
    }

    private Bounds ComputeBounds(Copy c)
    {
        bool init = false;
        Bounds lb = new Bounds();
        foreach (Renderer r in c.rends)
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr)
            {
                mesh = smr.sharedMesh;
            }
            else
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    mesh = mf.sharedMesh;
                }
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
        if (!init)
        {
            lb = new Bounds(Vector3.zero, Vector3.one);
        }
        return lb;
    }

    // ---------- размер ----------

    /// <summary>Габариты всей группы в локальных координатах контейнера.</summary>
    public Bounds LocalBounds
    {
        get { return new Bounds(_unitBounds.min + _totalSize * 0.5f, _totalSize); }
    }

    /// <summary>Размер всей группы в метрах по осям модели: X - ширина, Y - высота, Z - длина.</summary>
    public Vector3 GetSize() { return _totalSize; }

    public bool GetTile(int axis) { return axis == 0 ? tileX : axis == 1 ? tileY : tileZ; }

    /// <summary>Включить/выключить набор копиями по оси (0 - X, 1 - Y, 2 - Z). Размер группы сохраняется.</summary>
    public ResizeResult SetTile(int axis, bool value)
    {
        bool old = GetTile(axis);
        if (old == value)
        {
            return ResizeResult.Ok;
        }
        WriteTile(axis, value);
        ResizeResult r = SetSize(_totalSize);
        if (r != ResizeResult.Ok)
        {
            WriteTile(axis, old); // Не получилось — возвращаем прежнее значение.
        }
        return r;
    }

    private void WriteTile(int axis, bool value)
    {
        if (axis == 0)
        {
            tileX = value;
        }
        else if (axis == 1)
        {
            tileY = value;
        }
        else
        {
            tileZ = value;
        }
    }

    /// <summary>Сколько копий по каждой оси.</summary>
    public Vector3Int GetCounts() { return _counts; }

    public Vector3 AnchorLocal(EditAnchor a) { return GetAnchorPoint(LocalBounds, a); }

    private static Vector3 GetAnchorPoint(Bounds b, EditAnchor a)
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
        Vector3 want = _totalSize;
        want[axis] = wantAxis;
        return SetSizeCore(want, axis, sign >= 0 ? 1 : -1);
    }

    /// <summary>Точка, которая остаётся на месте: точка привязки блока или (для ручки) центр грани, противоположной вытягиваемой.</summary>
    private Vector3 GetPinPoint(Bounds b, int faceAxis, int faceSign)
    {
        if (faceAxis < 0)
        {
            return GetAnchorPoint(b, anchor);
        }
        Vector3 pt = b.center;
        pt[faceAxis] -= faceSign * b.extents[faceAxis];
        return pt;
    }

    private ResizeResult SetSizeCore(Vector3 want, int faceAxis, int faceSign)
    {
        if (!Plan(want, out int[] n, out float[] f))
        {
            return ResizeResult.TooBig;
        }

        Vector3 fv = new Vector3(f[0], f[1], f[2]);
        Vector3 s = Vector3.Scale(_unitBounds.size, fv);
        Vector3 newTotal = new Vector3(n[0] * s.x, n[1] * s.y, n[2] * s.z);
        Vector3 before = transform.TransformPoint(GetPinPoint(LocalBounds, faceAxis, faceSign));

        bool grows = newTotal.x > _totalSize.x + 1e-4f || newTotal.y > _totalSize.y + 1e-4f || newTotal.z > _totalSize.z + 1e-4f;
        if (grows)
        {
            BuildPlacer bp = FindFirstObjectByType<BuildPlacer>();
            if (bp != null)
            {
                // где окажется вся группа после изменения (с учётом точки привязки)
                Bounds nb = new Bounds(_unitBounds.min + newTotal * 0.5f, newTotal);
                Vector3 sc = transform.localScale;
                Quaternion rot = transform.rotation;
                Vector3 anchorAfter = transform.position + rot * Vector3.Scale(sc, GetPinPoint(nb, faceAxis, faceSign));
                Vector3 newPos = transform.position + (before - anchorAfter);
                Vector3 centerW = newPos + rot * Vector3.Scale(sc, nb.center);
                Vector3 ext = Vector3.Scale(nb.extents, new Vector3(Mathf.Abs(sc.x), Mathf.Abs(sc.y), Mathf.Abs(sc.z)));
                if (!bp.IsBoxFree(centerW, ext, rot, this, hostWall))
                {
                    return ResizeResult.Blocked;
                }
            }
        }

        Apply(n, f);
        Vector3 after = transform.TransformPoint(GetPinPoint(LocalBounds, faceAxis, faceSign));
        transform.position += before - after;       // точка привязки (или противоположная грань) остаётся на месте
        if (hostWall != null)
        {
            hostWall.UpdateOpening(this, ComputeWorldBounds(), openingMargin); // Проём растёт вместе с окном.
        }
        return ResizeResult.Ok;
    }

    /// <summary>Считает, сколько копий и с каким растяжением нужно по каждой оси.</summary>
    private bool Plan(Vector3 want, out int[] n, out float[] f)
    {
        Vector3 u = _unitBounds.size;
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
            if (okLo && !okHi)
            {
                useLo = true;
            }
            else if (!okLo && okHi)
            {
                useLo = false;
            }
            else
            {
                useLo = Mathf.Abs(flo - 1f) <= Mathf.Abs(fhi - 1f); // Ближе к исходному размеру; при равенстве — меньше копий.
            }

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
            if (n[a] * Mathf.Max(u[a], 1e-4f) * f[a] > MaxSize + 1e-3f)
            {
                return false;
            }
        return true;
    }

    private void Apply(int[] n, float[] f)
    {
        Vector3 fv = new Vector3(f[0], f[1], f[2]);
        Vector3 s = Vector3.Scale(_unitBounds.size, fv);      // размер одной копии
        Vector3 umin = _unitBounds.min;

        int total = n[0] * n[1] * n[2];
        while (_copies.Count < total)
        {
            CreateCopy();
        }
        while (_copies.Count > total)
        {
            Copy last = _copies[_copies.Count - 1];
            _copies.RemoveAt(_copies.Count - 1);
            if (last.t != null)
            {
                Destroy(last.t.gameObject);
            }
        }

        for (int k = 0; k < n[2]; k++)
        for (int j = 0; j < n[1]; j++)
        for (int i = 0; i < n[0]; i++)
        {
            Copy c = _copies[i + n[0] * (j + n[1] * k)];
            c.t.localRotation = Quaternion.identity;
            c.t.localScale = Vector3.Scale(_baseScale, fv);
                    
                    c.t.localPosition = umin + new Vector3(i * s.x, j * s.y, k * s.z) - Vector3.Scale(fv, umin);
                    c.local = new Bounds(
                        c.t.localPosition + Vector3.Scale(fv, _unitBounds.center),
                        Vector3.Scale(fv, _unitBounds.extents) * 2f);
                }

        _counts = new Vector3Int(n[0], n[1], n[2]);
        _totalSize = new Vector3(n[0] * s.x, n[1] * s.y, n[2] * s.z);
        ReapplyLook();
        RefreshOpenings();
    }

    // ---------- отражение ----------

    public void SetMirrored(bool value)
    {
        if (value == mirrored)
        {
            return;
        }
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
        if (m == null)
        {
            return false;
        }
        if (m.renderQueue >= 3000)
        {
            return true; // Прозрачные материалы (стекло) не трогаем.
        }
        foreach (Material lm in _lockedMats)
            if (lm != null && (lm == m || lm.name == m.name))
            {
                return true;
            }
        foreach (string nm in _lockedNames)
            if (!string.IsNullOrWhiteSpace(nm) && m.name.IndexOf(nm.Trim(), System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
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
        foreach (Copy c in GetAllCopies())
        {
            for (int i = 0; i < c.rends.Length; i++)
            {
                if (c.rends[i] == null)
                {
                    continue;
                }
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
        foreach (Copy c in GetAllCopies())
        {
            for (int i = 0; i < c.rends.Length; i++)
            {
                if (c.rends[i] == null)
                {
                    continue;
                }
                for (int j = 0; j < c.orig[i].Length; j++)
                {
                    if (colorIndex < 0)
                    {
                        c.rends[i].SetPropertyBlock(null, j);
                        continue;
                    }
                    if (IsLocked(c.orig[i][j]))
                    {
                        continue;
                    }
                    c.rends[i].GetPropertyBlock(_mpb, j);
                    _mpb.SetColor("_BaseColor", customColor);   // URP
                    _mpb.SetColor("_Color", customColor);       // Built-in
                    c.rends[i].SetPropertyBlock(_mpb, j);
                }
            }
        }
    }

    /// <summary>Новые копии должны выглядеть так же, как остальные.</summary>
    private void ReapplyLook()
    {
        if (customMaterial != null)
        {
            ApplyMaterialAll();
        }
        if (colorIndex >= 0)
        {
            ApplyColorAll();
        }
    }

    // ---------- "применить ко всем" ----------

    public void CopyEditFrom(PlacedBlock s)
    {
        if (s == null || s == this)
        {
            return;
        }

        anchor = s.anchor;
        if (mirrored != s.mirrored)
        {
            SetMirrored(s.mirrored);
        }
        tileX = s.tileX; tileY = s.tileY; tileZ = s.tileZ;
        SetSize(s._totalSize);

        if (s.materialIndex >= 0 && s.customMaterial != null)
        {
            SetMaterial(s.customMaterial, s.materialIndex);
        }
        else SetMaterial(null, -1);

        if (s.colorIndex >= 0)
        {
            SetColor(s.customColor, s.colorIndex);
        }
        else ClearColor();
    }

    // ---------- проёмы под окна ----------

    private class Opening
    {
        public PlacedBlock owner;   // окно, которое вырезало проём
        public Bounds local;        // проём в локальных координатах контейнера
        public int depth;           // ось толщины стены для этого проёма
    }

    private readonly List<Opening> _openings = new List<Opening>();

    /// <summary>Окно встало в стену — вырезать проём под него на всю толщину стены.</summary>
    public void AddOpening(PlacedBlock owner, Bounds worldBounds, float margin, int depthAxis)
    {
        if (owner == null)
        {
            return;
        }
        RemoveOpening(owner);
        _openings.Add(new Opening
        {
            owner = owner,
            depth = depthAxis,
            local = CreateLocalOpeningBounds(worldBounds, margin, depthAxis)
        });
        RefreshOpenings();
    }

    /// <summary>Окно растянули/переместили — пересчитать проём.</summary>
    public void UpdateOpening(PlacedBlock owner, Bounds worldBounds, float margin)
    {
        for (int i = 0; i < _openings.Count; i++)
        {
            if (_openings[i].owner != owner)
            {
                continue;
            }
            _openings[i].local = CreateLocalOpeningBounds(worldBounds, margin, _openings[i].depth);
            RefreshOpenings();
            return;
        }
    }

    /// <summary>Проём в локальных координатах: габариты окна + запас, растянутые на всю толщину стены.</summary>
    private int GetDepthAxis()
    {
        Vector3 u = _unitBounds.size;
        return u.x <= u.y && u.x <= u.z ? 0 : (u.y <= u.z ? 1 : 2);
    }

    private Bounds CreateLocalOpeningBounds(Bounds worldBounds, float margin, int depthAxis)
    {
        Bounds lb = ConvertWorldBoundsToLocal(worldBounds);
        lb.Expand(margin);
        Vector3 e = lb.extents;
        e[depthAxis] = 1000f;
        return new Bounds(lb.center, e * 2f);
    }

    /// <summary>Локальная ось, вдоль которой смотрит нормаль поверхности (мировая).</summary>
    public int AxisFromWorldNormal(Vector3 nWorld)
    {
        Vector3 l = Quaternion.Inverse(transform.rotation) * nWorld;
        float ax = Mathf.Abs(l.x), ay = Mathf.Abs(l.y), az = Mathf.Abs(l.z);
        return ax >= ay && ax >= az ? 0 : (ay >= az ? 1 : 2);
    }

    /// <summary>Попали ли в большую грань стены (не в торец, не в верх/низ).</summary>
    public bool IsThicknessFace(Vector3 nWorld)
    {
        int a = AxisFromWorldNormal(nWorld);
        if (a == 1)
        {
            return false;
        }
        Vector3 s = _totalSize;
        return s[a] <= Mathf.Min(s[(a + 1) % 3], s[(a + 2) % 3]) + 1e-3f;
    }

    /// <summary>Окно убрали/перенесли — закрыть проём.</summary>
    public void RemoveOpening(PlacedBlock owner)
    {
        if (_openings.RemoveAll(o => o.owner == owner) > 0)
        {
            RefreshOpenings();
        }
    }

    private Bounds ConvertWorldBoundsToLocal(Bounds b)
    {
        Vector3 c = transform.InverseTransformPoint(b.center);
        Vector3 e = GetAbsoluteRotatedExtents(Quaternion.Inverse(transform.rotation), b.extents);
        e = Vector3.Scale(e, new Vector3(Mathf.Abs(transform.localScale.x),
                                         Mathf.Abs(transform.localScale.y),
                                         Mathf.Abs(transform.localScale.z)));
        return new Bounds(c, e * 2f);
    }

    private static Vector3 GetAbsoluteRotatedExtents(Quaternion rot, Vector3 v)
    {
        Vector3 ax = rot * Vector3.right, ay = rot * Vector3.up, az = rot * Vector3.forward;
        return new Vector3(
            Mathf.Abs(ax.x) * v.x + Mathf.Abs(ay.x) * v.y + Mathf.Abs(az.x) * v.z,
            Mathf.Abs(ax.y) * v.x + Mathf.Abs(ay.y) * v.y + Mathf.Abs(az.y) * v.z,
            Mathf.Abs(ax.z) * v.x + Mathf.Abs(ay.z) * v.y + Mathf.Abs(az.z) * v.z);
    }

    /// <summary>Локальные габариты копии считаем из трансформа — корректно даже до первого Apply().</summary>
    private Bounds GetCopyLocalBounds(Copy c)
    {
        Vector3 bs = _baseScale;
        Vector3 fv = new Vector3(
            c.t.localScale.x / (Mathf.Abs(bs.x) > 1e-6f ? bs.x : 1f),
            c.t.localScale.y / (Mathf.Abs(bs.y) > 1e-6f ? bs.y : 1f),
            c.t.localScale.z / (Mathf.Abs(bs.z) > 1e-6f ? bs.z : 1f));
        return new Bounds(
            c.t.localPosition + Vector3.Scale(fv, _unitBounds.center),
            Vector3.Scale(fv, _unitBounds.extents) * 2f);
    }

    /// <summary>Спрятать копии, попавшие в проёмы, остальные показать.</summary>
    private void ClearPieces()
    {
        foreach (Copy p in _pieces)
            if (p.t != null)
            {
                p.t.gameObject.SetActive(false);    // коллайдеры пропадают сразу, не ждут конца кадра
                Destroy(p.t.gameObject);
            }
        _pieces.Clear();
    }

    private void RefreshOpenings()
    {
        ClearPieces();

        if (_openings.Count == 0)
        {
            foreach (Copy c in _copies)
                if (c.t != null && !c.t.gameObject.activeSelf)
                {
                    c.t.gameObject.SetActive(true);
                }
            return;
        }

        bool created = false;

        foreach (Copy c in _copies)
        {
            if (c.t == null)
            {
                continue;
            }
            Bounds cell = GetCopyLocalBounds(c);

            List<Bounds> rects = new List<Bounds> { cell };
            bool cut = false;
            foreach (Opening o in _openings)
            {
                if (!o.local.Intersects(cell))
                {
                    continue;
                }
                cut = true;
                List<Bounds> next = new List<Bounds>();
                foreach (Bounds r in rects)
                {
                    SubtractOpening(r, o.local, o.depth, next);
                }
                rects = next;
            }

            c.t.gameObject.SetActive(!cut);
            if (!cut)
            {
                continue;
            }

            foreach (Bounds r in rects) { CreatePiece(r); created = true; }
        }

        if (created)
        {
            ReapplyLook();
        }
    }

    /// <summary>Вычитает проём из прямоугольника r (по двум осям вдоль стены), толщина не режется.</summary>
    private static void SubtractOpening(Bounds r, Bounds o, int depth, List<Bounds> result)
    {
        const float eps = 0.001f;
        int a = (depth + 1) % 3, b = (depth + 2) % 3;
        Vector3 rmin = r.min, rmax = r.max, omin = o.min, omax = o.max;

        if (omax[a] <= rmin[a] + eps || omin[a] >= rmax[a] - eps ||
            omax[b] <= rmin[b] + eps || omin[b] >= rmax[b] - eps)
        {
            result.Add(r);                      // проём этого куска не касается
            return;
        }

        float a0 = Mathf.Max(omin[a], rmin[a]), a1 = Mathf.Min(omax[a], rmax[a]);
        float b0 = Mathf.Max(omin[b], rmin[b]), b1 = Mathf.Min(omax[b], rmax[b]);

        Vector3 mn, mx;

        if (a0 - rmin[a] > eps)                 // полоса "до проёма" по оси a
        {
            mn = rmin; mx = rmax; mx[a] = a0;
            result.Add(CreateBounds(mn, mx));
        }
        if (rmax[a] - a1 > eps)                 // полоса "после проёма" по оси a
        {
            mn = rmin; mx = rmax; mn[a] = a1;
            result.Add(CreateBounds(mn, mx));
        }
        if (b0 - rmin[b] > eps)                 // под проёмом
        {
            mn = rmin; mx = rmax; mn[a] = a0; mx[a] = a1; mx[b] = b0;
            result.Add(CreateBounds(mn, mx));
        }
        if (rmax[b] - b1 > eps)                 // над проёмом
        {
            mn = rmin; mx = rmax; mn[a] = a0; mx[a] = a1; mn[b] = b1;
            result.Add(CreateBounds(mn, mx));
        }
    }

    private static Bounds CreateBounds(Vector3 min, Vector3 max)
    {
        Bounds b = new Bounds();
        b.SetMinMax(min, max);
        return b;
    }

    /// <summary>Копия префаба, растянутая ровно под заданный объём (та же формула, что в Apply).</summary>
    private void CreatePiece(Bounds pb)
    {
        Copy p = CreateCopy(true);
        Vector3 u = _unitBounds.size;
        Vector3 fv = new Vector3(
            pb.size.x / Mathf.Max(u.x, 1e-4f),
            pb.size.y / Mathf.Max(u.y, 1e-4f),
            pb.size.z / Mathf.Max(u.z, 1e-4f));
        p.t.localRotation = Quaternion.identity;
        p.t.localScale = Vector3.Scale(_baseScale, fv);
        p.t.localPosition = pb.min - Vector3.Scale(fv, _unitBounds.min);
    }

    // ---------- сторона окна: привязка к стене ----------

    [Header("Проём в стене (только для окон)")]
    [Tooltip("Стена, в которой вырезан проём под этот блок. Заполняется автоматически.")]
    public PlacedBlock hostWall;
    [Tooltip("Запас проёма вокруг окна, м — чтобы рама перекрывала срез стены.")]
    public float openingMargin = 0.01f;

    /// <summary>Габариты всей группы в мировых координатах.</summary>
    public Bounds ComputeWorldBounds()
    {
        Bounds lb = LocalBounds;
        Vector3 sc = transform.localScale;
        Vector3 c = transform.TransformPoint(lb.center);
        Vector3 e = GetAbsoluteRotatedExtents(transform.rotation, Vector3.Scale(lb.extents,
            new Vector3(Mathf.Abs(sc.x), Mathf.Abs(sc.y), Mathf.Abs(sc.z))));
        return new Bounds(c, e * 2f);
    }

    /// <summary>Окно встало в стену — вырезать проём.</summary>
    public void AttachToWall(PlacedBlock wall, float margin, Vector3 worldNormal)
    {
        DetachFromWall();
        hostWall = wall;
        openingMargin = margin;
        if (wall != null)
            wall.AddOpening(this, ComputeWorldBounds(), openingMargin, wall.AxisFromWorldNormal(worldNormal));
    }

    /// <summary>Окно ушло со стены (перенос) — закрыть проём.</summary>
    public void DetachFromWall()
    {
        if (hostWall != null)
        {
            hostWall.RemoveOpening(this);
        }
        hostWall = null;
    }

    private void OnDestroy()
    {
        // окно уничтожено (удаление в меню) — проём закрывается
        if (hostWall != null)
        {
            hostWall.RemoveOpening(this);
        }
    }
}
