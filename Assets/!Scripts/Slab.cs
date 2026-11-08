// using UnityEngine;

/*
 * размеры: 1 х 1 х 0.1
 * перекрытие появляется через model spawner и устанавливается через ghost placing (зеленое - поставить можно, красное - нельзя)
 * курок правого контроллера ставит перекрытие (VR) или ЛКМ для пк
 * кнопка B (VR) или esc для пк - отмена установки на этапе призрака (временно отключено)
 * стену перекрытие ищет само: стена — это только объект, созданный из префаба стены (поле wallPrefab). Скрипты Wall и WallEditor не нужны.
 *   У стены должен быть коллайдер
 * положение: верхняя грань плиты на уровне верха стены (плита не выше стены), ребро плиты прижато к боковой грани стены
 * длина плиты всегда равна длине стены: плита растягивается и двигается вслед за стеной
 * у торца ширина плиты (ось X) равна толщине стены, а длина (ось Z, от стены) не меняется; плита идёт за концом стены
 * пока перекрытие ставится, Slab.IsPlacing == true (другие скрипты могут по нему не реагировать на тот же курок)
 * перекрытие помнит стену, на которой оно было установлено. Если эту стену удаляют — перекрытие удаляется вместе с ней
 */

/* public class Slab : MonoBehaviour
{

    // Геометрия стены, посчитанная по её мешам. Оси определяются по самой модели:
    // вертикальная — та, что ближе к «вверх», длина — большая из двух горизонтальных, толщина — меньшая
    private struct WallBox
    {
        public Transform root;
        public Vector3 localCenter;
        public Vector3 localSize;// размер меша в осях модели при масштабе 1
        public int vertical;// номера осей модели: 0 — X, 1 — Y, 2 — Z
        public int length;
        public int thickness;

        public Vector3 Center => root.TransformPoint(localCenter);
        public float Top => Center.y + Half(vertical);
        public float Length => 2f * Half(length);
        public float Thickness => 2f * Half(thickness);

        // единичное горизонтальное направление вдоль стены
        public Vector3 Along
        {
            get
            {
                Vector3 direction = length == 0 ? root.right : length == 1 ? root.up : root.forward;
                direction.y = 0f;
                return direction.normalized;
            }
        }

        // единичное горизонтальное направление поперёк стены
        public Vector3 Across => Vector3.Cross(Along, Vector3.up);

        private float Half(int axis)
        {
            return 0.5f * localSize[axis] * Mathf.Abs(root.lossyScale[axis]);
        }
    }

    


    [Header("Поиск стены")]
    [Tooltip("Префаб стены. Стеной считается только объект, созданный из этого префаба (его имя начинается с имени префаба, например 'Имя(Clone)')")]
    public GameObject wallPrefab;

    [Tooltip("Насколько далеко от плиты (в метрах) искать стену сразу после установки")]
    public float searchDistance = 0.5f;

    [Tooltip("Плиту можно ставить, только если верх плиты отличается по высоте от верха стены не больше, чем на это число (в метрах)")]
    public float topZone = 0.3f;


    private Vector3 baseScale = Vector3.one;// масштаб префаба: длина плиты потом подгоняется под стену, остальное не трогаем
    private Vector3 meshSize = Vector3.one;// размер меша при масштабе 1
    private Vector3 meshCenter = Vector3.zero;
    private Transform supportRoot;// стена, на которой стоит плита
    private int supportFace;// у какой стороны стены лежит плита: 0 — длинная грань +Across, 1 — длинная грань −Across, 2 — торец +Along, 3 — торец −Along
    private bool hadSupport;// плита уже привязана к стене (чтобы отличить удалённую стену от „стены ещё нет“)



    // последняя измеренная стена: размер меша не меняется при растягивании (меняется только масштаб), поэтому меряем один раз
    private Transform measuredRoot;
    private Vector3 measuredSize;
    private Vector3 measuredCenter;
    private bool measuredOk;

    public Vector3 Size => Vector3.Scale(meshSize, transform.localScale);
    public Transform Support => supportRoot;

    // Для GhostPlacing: можно ли поставить плиту с такими габаритами в этом месте.
    // Можно, если рядом есть стена из wallPrefab и верх плиты на уровне верха этой стены (в пределах topZone)
    public bool CanPlaceAt(Bounds slabBounds)
    {
        if (wallPrefab == null) return false;

        float slabTop = slabBounds.max.y;
        slabBounds.Expand(searchDistance * 2f);

        foreach (Collider hit in Physics.OverlapBox(slabBounds.center, slabBounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform root = FindWallRoot(hit);
            if (root == null || !TryGetWallBox(root, out WallBox wall)) continue;
            if (Mathf.Abs(slabTop - wall.Top) <= topZone) return true;
        }
        return false;
    }

    // Габариты всех мешей внутри объекта в его собственных осях. Возвращает false, если мешей нет
    public static bool Measure(Transform root, out Vector3 size, out Vector3 center)
    {
        Bounds bounds = new Bounds();
        bool hasMesh = false;
        foreach (MeshFilter meshFilter in root.GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter.sharedMesh == null) continue;
            Matrix4x4 toLocal = root.worldToLocalMatrix * meshFilter.transform.localToWorldMatrix;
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
        size = hasMesh ? bounds.size : Vector3.one;
        center = hasMesh ? bounds.center : Vector3.zero;
        return hasMesh;
    }


    // Точка на плите: x и z от -1 до 1 по осям плиты, y от -1 (низ) до 1 (верх)
    public Vector3 GetPoint(float x, float y, float z)
    {
        return transform.TransformPoint(meshCenter + Vector3.Scale(meshSize * 0.5f, new Vector3(x, y, z)));
    }

    // Габариты в мировых осях. Плиты стоят вдоль осей сетки, поэтому достаточно повернуть размер и взять модули
    public Bounds WorldBounds()
    {
        Vector3 size = transform.rotation * Size;
        return new Bounds(GetPoint(0f, 0f, 0f), new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
    }


    private void Awake()
    {
        // Blender часто экспортирует камеру и свет — они плите не нужны
        foreach (Camera extra in GetComponentsInChildren<Camera>()) if (extra.gameObject != gameObject) Destroy(extra.gameObject);
        foreach (Light extra in GetComponentsInChildren<Light>()) if (extra.gameObject != gameObject) Destroy(extra.gameObject);

        baseScale = transform.localScale;
        Measure(transform, out meshSize, out meshCenter);

        if (GetComponentInChildren<Collider>() == null)// без коллайдера плиту не выбрать лучом
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.center = meshCenter;
            box.size = meshSize;
        }
    }
    private void Start()
    {
        TryAttachToWall();
    }
    private void Update()
    {
        if (!hadSupport) return;

        // стену, на которой стояла плита, удалили — плита удаляется вместе с ней
        if (supportRoot == null)
        {
            Destroy(gameObject);
            return;
        }
        FollowSupport();
    }

    #region стена
    // Стена ли этот объект: только созданный из префаба стены (имя совпадает с именем префаба, у копии добавляется '(Clone)')
    private bool IsWallObject(GameObject candidate)
    {
        return wallPrefab != null && candidate.name.StartsWith(wallPrefab.name, System.StringComparison.Ordinal);
    }

    // Сразу после установки: ищем ближайшую стену рядом с плитой и прилипаем к ней
    private void TryAttachToWall()
    {
        if (wallPrefab == null)
        {
            Debug.LogWarning($"Перекрытие '{name}': не назначен Wall Prefab — стена не будет найдена, плита останется где стоит");
            return;
        }

        Bounds area = WorldBounds();
        Vector3 slabCenter = area.center;
        area.Expand(searchDistance * 2f);

        Transform best = null;
        float bestDistance = float.MaxValue;
        foreach (Collider hit in Physics.OverlapBox(area.center, area.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform root = FindWallRoot(hit);
            if (root == null) continue;

            float distance = (hit.bounds.ClosestPoint(slabCenter) - slabCenter).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = root;
            }
        }

        if (best == null || !TryGetWallBox(best, out WallBox wall))
        {
            Debug.Log($"Перекрытие '{name}': рядом нет стены из префаба '{wallPrefab.name}' (в радиусе {searchDistance} м), плита остаётся где стоит");
            return;
        }

        // у какой стороны стены лежит плита: на сколько центр плиты «вылез» за каждую пару граней, ту сторону и берём.
        // Торец выбирается, только если центр плиты правда за концом стены; иначе (в том числе плита на верху стены) — длинная грань
        Vector3 offset = slabCenter - wall.Center;
        float along = Vector3.Dot(offset, wall.Along);
        float across = Vector3.Dot(offset, wall.Across);
        float overAlong = Mathf.Abs(along) - wall.Length * 0.5f;
        float overAcross = Mathf.Abs(across) - wall.Thickness * 0.5f;

        int face;
        if (overAlong > 0f && overAlong > overAcross) face = along >= 0f ? 2 : 3;
        else face = across >= 0f ? 0 : 1;

        supportRoot = best;
        supportFace = face;
        hadSupport = true;
        FollowSupport();
        string[] faceNames = { "длинной грани (+)", "длинной грани (−)", "торцу (+)", "торцу (−)" };
        Debug.Log($"Перекрытие '{name}' привязано к стене '{best.name}', к {faceNames[face]}");
    }

    // Корень стены, которой принадлежит коллайдер: самый верхний родитель, подходящий под IsWallObject.
    // Если коллайдер не стены (пол, плита, меню) — null
    private Transform FindWallRoot(Collider hitCollider)
    {
        if (hitCollider == null || hitCollider.GetComponentInParent<Slab>() != null) return null;

        Transform root = null;
        for (Transform current = hitCollider.transform; current != null; current = current.parent)
        {
            if (IsWallObject(current.gameObject)) root = current;
        }
        return root;
    }

    // Размеры, оси и верх стены по её мешам
    private bool TryGetWallBox(Transform root, out WallBox box)
    {
        box = default;
        if (root == null) return false;

        if (measuredRoot != root)
        {
            measuredOk = Measure(root, out measuredSize, out measuredCenter);
            measuredRoot = root;
        }
        if (!measuredOk) return false;

        box.root = root;
        box.localCenter = measuredCenter;
        box.localSize = measuredSize;

        // вертикальная ось — та, что ближе всего к «вверх» (стена может быть из Blender с повёрнутой моделью)
        float right = Mathf.Abs(root.right.y), up = Mathf.Abs(root.up.y), forward = Mathf.Abs(root.forward.y);
        box.vertical = right >= up && right >= forward ? 0 : (up >= forward ? 1 : 2);

        // из двух горизонтальных осей длина — та, где стена больше
        int a = (box.vertical + 1) % 3, b = (box.vertical + 2) % 3;
        float sizeA = measuredSize[a] * Mathf.Abs(root.lossyScale[a]);
        float sizeB = measuredSize[b] * Mathf.Abs(root.lossyScale[b]);
        box.length = sizeA >= sizeB ? a : b;
        box.thickness = sizeA >= sizeB ? b : a;
        return true;
    }

    // Положение плиты у выбранной стороны стены (face: 0/1 — длинные грани, 2/3 — торцы).
    // Верхняя грань плиты — на уровне верха стены. Ребро плиты прижато к грани стены (плита не заходит в стену).
    // Ось Z плиты направлена от стены. У длинной грани длина плиты (ось X) равна длине стены.
    // У торца ширина плиты (ось X) равна толщине стены, а длина (ось Z) не меняется: плита лежит по центру торца и уходит продолжением стены
    private void GetWallPose(WallBox wall, int face, out Vector3 center, out Quaternion rotation, out Vector3 scale)
    {
        Vector3 size = Vector3.Scale(meshSize, baseScale);// толщина (Y) и ширина (Z) плиты не меняются
        bool endFace = face >= 2;
        float sign = face % 2 == 0 ? 1f : -1f;
        Vector3 outward = (endFace ? wall.Along : wall.Across) * sign;// от стены наружу
        Vector3 wallCenter = wall.Center;

        float wallHalf = endFace ? wall.Length * 0.5f : wall.Thickness * 0.5f;
        float offset = wallHalf + size.z * 0.5f;// от оси стены до центра плиты: половина стены + половина плиты
        center = new Vector3(wallCenter.x, wall.Top - size.y * 0.5f, wallCenter.z) + outward * offset;
        rotation = Quaternion.LookRotation(outward, Vector3.up);

        scale = baseScale;
        if (meshSize.x > 0.0001f) scale.x = (endFace ? wall.Thickness : wall.Length) / meshSize.x;// ось X плиты подгоняем под грань, к которой она прижата
    }

    // Стену растянули или подвинули — плита идёт за ней: длина равна длине стены, верх плиты на уровне верха стены
    private void FollowSupport()
    {
        if (supportRoot == null || !TryGetWallBox(supportRoot, out WallBox wall)) return;

        GetWallPose(wall, supportFace, out Vector3 center, out Quaternion rotation, out Vector3 scale);
        Vector3 position = center - rotation * Vector3.Scale(meshCenter, scale);
        bool same = (position - transform.position).sqrMagnitude < 1e-8f
            && Mathf.Abs(scale.x - transform.localScale.x) < 1e-5f
            && Quaternion.Angle(rotation, transform.rotation) < 0.01f;
        if (same) return;

        transform.localScale = scale;
        transform.rotation = rotation;
        transform.position = position;
    }
    #endregion
} */