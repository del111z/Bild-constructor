using UnityEngine;

/*
* Межэтажный карниз (префаб karniz1_container). Скрипт вешается на корень префаба (контейнер).
* карниз появляется через model spawner и устанавливается через ghost placing
* стену карниз ищет сам: стена — это только объект, созданный из префаба стены (поле wallPrefab).
*   У стены должен быть коллайдер
* положение: карниз прижат задней стороной к боковой (длинной) грани стены без зазора и не заходит в стену;
*   верх карниза на уровне верха стены (карниз не выше стены);
*   край карниза совпадает с концом стены (без отступа), остальная длина идёт вдоль стены к её середине
* карниз ставится только у левого или правого конца стены, с любой из двух длинных граней. Посередине стены карниз не ставится:
*   цельтесь в верх стены или в самый верх её боковой грани не дальше endZone метров от конца стены
*   (какую грань и какой конец взять, определяется по точке прицеливания)
* размер карниза не меняется. Стена короче карниза (длина стены меньше длины карниза) — карниз поставить нельзя
* карниз помнит стену, грань и конец: стену растянули или подвинули — карниз идёт за своим концом.
*   Если стену удаляют — карниз удаляется вместе с ней
* ось «вверх» карниза — вертикаль контейнера (контейнер не должен быть наклонён: поворачивается только вокруг Y)
*/

public class Cornice : MonoBehaviour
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

    [Tooltip("Насколько далеко от точки прицеливания (в метрах) искать стену")]
    public float searchDistance = 0.5f;

    [Tooltip("Целиться нужно в верх стены: точка прицеливания по высоте не дальше этого числа (в метрах) от верха стены")]
    public float topZone = 0.3f;

    [Tooltip("Карниз ставится только у конца стены: точка прицеливания не дальше этого числа (в метрах) от конца стены. Посередине стены карниз не ставится")]
    public float endZone = 0.5f;

    [Header("Модель")]
    [Tooltip("Какой стороной карниз прижимается к стене. Выключено: задняя сторона — в сторону минуса глубинной оси модели (лицевая — плюса). " +
             "Если карниз ставится лицом к стене (спиной наружу) — включите")]
    public bool backIsPositive = false;


    private bool measured;
    private Vector3 baseScale = Vector3.one;// масштаб префаба
    private Vector3 meshSize = Vector3.one;// размер меша при масштабе 1 (в осях контейнера)
    private Vector3 meshCenter = Vector3.zero;
    private int lengthAxis;// ось контейнера, вдоль которой карниз длинный: 0 — X, 2 — Z
    private int depthAxis;// ось контейнера, по которой карниз «выступает» от стены: другая горизонтальная ось

    private Transform candidateWall;// стена, грань и конец, найденные в Awake (привязка — в Start)
    private int candidateFace;
    private int candidateEnd;
    private Transform supportRoot;// стена, на которой стоит карниз
    private int supportFace;// у какой длинной грани: 0 — +Across, 1 — −Across
    private int supportEnd;// у какого конца стены: +1 — конец по направлению Along, −1 — противоположный
    private bool hadSupport;// карниз уже привязан к стене (чтобы отличить удалённую стену от „стены ещё нет“)

    // последняя измеренная стена: размер меша не меняется при растягивании (меняется только масштаб), поэтому меряем один раз
    private Transform measuredRoot;
    private Vector3 measuredSize;
    private Vector3 measuredCenter;
    private bool measuredOk;

    // Размер карниза в метрах по осям контейнера
    public Vector3 Size
    {
        get
        {
            EnsureMeasured();
            return Vector3.Scale(meshSize, baseScale);
        }
    }

    // Длина карниза (вдоль стены)
    public float CorniceLength => Size[lengthAxis];

    // Размер описывающей коробки в мировых осях, если карниз повёрнут на yaw градусов вокруг Y
    public Vector3 SizeAtYaw(float yaw)
    {
        Vector3 size = Size;
        float cos = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad));
        float sin = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
        return new Vector3(cos * size.x + sin * size.z, size.y, sin * size.x + cos * size.z);
    }

    // Для GhostPlacing (вызывается и на префабе-ассете): можно ли поставить карниз, если целиться в aimPoint, и в какой позе он встанет.
    // wallRoot / face / end — стена, её длинная грань (0 — +Across, 1 — −Across) и конец (±1); center — центр коробки карниза в мире; yaw — поворот вокруг Y.
    // Грань и конец выбираются по тому, с какой стороны от середины стены точка прицеливания.
    // requireEndZone: true — при прицеливании (середину стены не берём), false — для уже стоящего карниза (берём ближайший конец)
    public bool TryGetPlacement(Vector3 aimPoint, bool requireEndZone,
                                out Transform wallRoot, out int face, out int end, out Vector3 center, out float yaw)
    {
        EnsureMeasured();
        wallRoot = null;
        face = 0;
        end = 0;
        center = aimPoint;
        yaw = 0f;
        if (wallPrefab == null || !measured) return false;

        float corniceLength = CorniceLength;
        float radius = requireEndZone ? searchDistance : searchDistance + Mathf.Max(Size.x, Size.z);// у уже стоящего карниза точка выше и в стороне от стены
        float bestDistance = float.MaxValue;
        WallBox bestWall = default;

        foreach (Collider hit in Physics.OverlapSphere(aimPoint, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform root = FindWallRoot(hit);
            if (root == null || !TryGetWallBox(root, out WallBox wall)) continue;
            if (Mathf.Abs(aimPoint.y - wall.Top) > topZone) continue;// целимся не в верх стены
            if (wall.Length < corniceLength - 0.001f) continue;// стена короче карниза

            Vector3 offset = aimPoint - wall.Center;
            float along = Vector3.Dot(offset, wall.Along);
            if (requireEndZone && wall.Length * 0.5f - Mathf.Abs(along) > endZone) continue;// середина стены

            float distance = (hit.bounds.ClosestPoint(aimPoint) - aimPoint).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestWall = wall;
                wallRoot = root;
                end = along >= 0f ? 1 : -1;
                face = Vector3.Dot(offset, wall.Across) >= 0f ? 0 : 1;
            }
        }
        if (wallRoot == null) return false;

        GetPose(bestWall, face, end, out center, out yaw);
        return true;
    }

    // Габариты всех мешей внутри объекта в его собственных осях. Возвращает false, если мешей нет
    private static bool Measure(Transform root, out Vector3 size, out Vector3 center)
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

    // Размеры карниза считаем один раз (работает и на префабе-ассете, где Awake не вызывается)
    private void EnsureMeasured()
    {
        if (measured) return;

        baseScale = transform.localScale;
        measured = Measure(transform, out meshSize, out meshCenter);
        lengthAxis = meshSize.x >= meshSize.z ? 0 : 2;// длина карниза — большая из двух горизонтальных осей
        depthAxis = lengthAxis == 0 ? 2 : 0;
    }

    // Середина верхней грани карниза в мире: по ней ищем стену, у верха которой стоит карниз
    private Vector3 TopCenter()
    {
        return transform.TransformPoint(meshCenter + Vector3.up * (meshSize.y * 0.5f));
    }


    private void Awake()
    {
        // дополнительная чистка лишних камер и света
        foreach (Camera extra in GetComponentsInChildren<Camera>()) if (extra.gameObject != gameObject) Destroy(extra.gameObject);
        foreach (Light extra in GetComponentsInChildren<Light>()) if (extra.gameObject != gameObject) Destroy(extra.gameObject);

        EnsureMeasured();

        if (GetComponentInChildren<Collider>() == null)// без коллайдера карниз не выбрать лучом и он не мешал бы другим блокам
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.center = meshCenter;
            box.size = meshSize;
        }

        // Призрак GhostPlacing создаёт, когда режим установки ещё выключен (IsActive == false), а настоящий карниз — когда он включён.
        // Значит, IsActive в Awake: это настоящий карниз, который только что поставили. Ставить его можно только у конца стены
        if (GhostPlacing.Instance != null && GhostPlacing.Instance.IsActive
            && !TryGetPlacement(TopCenter(), false, out candidateWall, out candidateFace, out candidateEnd, out _, out _))
        {
            if (wallPrefab == null) Debug.LogWarning($"Карниз '{name}': не назначен Wall Prefab — карниз поставить нельзя");
            else Debug.Log($"Карниз нельзя поставить сюда: рядом нет верха стены из префаба '{wallPrefab.name}' или стена короче карниза ({CorniceLength:0.##} м)");
            Destroy(gameObject);// удаление откладывается до конца кадра, карниз ни разу не успеет отрисоваться
        }
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        TryAttachToWall();
    }

    // Update is called once per frame
    void Update()
    {
        if (!hadSupport) return;

        // стену, на которой стоял карниз, удалили — карниз удаляется вместе с ней
        if (supportRoot == null)
        {
            Destroy(gameObject);
            return;
        }
        FollowSupport();
    }

    #region Стена

    // Стена ли этот объект: только созданный из префаба стены (имя совпадает с именем префаба, у копии добавляется '(Clone)')
    private bool IsWallObject(GameObject candidate)
    {
        return wallPrefab != null && candidate.name.StartsWith(wallPrefab.name, System.StringComparison.Ordinal);
    }

    // Сразу после установки: запоминаем стену, её длинную грань и конец, у которых стоит карниз
    private void TryAttachToWall()
    {
        if (wallPrefab == null)
        {
            Debug.LogWarning($"Карниз '{name}': не назначен Wall Prefab — стена не будет найдена, карниз останется где стоит");
            return;
        }

        Transform wall = candidateWall;
        int face = candidateFace;
        int end = candidateEnd;
        // стена, найденная в Awake; если карниз создали мимо GhostPlacing — ищем сейчас
        if (wall == null && !TryGetPlacement(TopCenter(), false, out wall, out face, out end, out _, out _))
        {
            Debug.Log($"Карниз '{name}': у верха стены из префаба '{wallPrefab.name}' карниз не стоит (или стена короче карниза), карниз остаётся где стоит");
            return;
        }

        supportRoot = wall;
        supportFace = face;
        supportEnd = end;
        hadSupport = true;
        FollowSupport();
        Debug.Log($"Карниз '{name}' привязан к стене '{wall.name}': грань ({(face == 0 ? "+" : "−")}), конец ({(end > 0 ? "+" : "−")})");
    }

    // Корень стены, которой принадлежит коллайдер: самый верхний родитель, подходящий под IsWallObject.
    // Если коллайдер не стены (пол, плита, карниз, меню) — null
    private Transform FindWallRoot(Collider hitCollider)
    {
        if (hitCollider == null) return null;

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

    // Поза карниза у длинной грани стены (face: 0 — +Across, 1 — −Across) и конца (end: +1 — конец по Along, −1 — противоположный).
    // Задняя сторона карниза прижата к грани без зазора, верх карниза — на уровне верха стены.
    // Край карниза совпадает с концом стены, остальная длина идёт вдоль стены к её середине.
    // center — центр коробки карниза в мире
    private void GetPose(WallBox wall, int face, int end, out Vector3 center, out float yaw)
    {
        Vector3 size = Vector3.Scale(meshSize, baseScale);
        Vector3 outward = wall.Across * (face == 0 ? 1f : -1f);// от стены наружу
        Vector3 wallCenter = wall.Center;

        float inward = wall.Length * 0.5f - size[lengthAxis] * 0.5f;// от середины стены до центра карниза вдоль стены
        float away = wall.Thickness * 0.5f + size[depthAxis] * 0.5f;// от оси стены до центра карниза поперёк стены
        center = new Vector3(wallCenter.x, wall.Top - size.y * 0.5f, wallCenter.z)
            + wall.Along * (end * inward)
            + outward * away;

        // поворот вокруг Y: лицевая сторона карниза (локальное направление ±depthAxis) смотрит от стены.
        // Euler(0, a, 0) переводит X в (cos a, 0, −sin a), а Z в (sin a, 0, cos a)
        float front = backIsPositive ? -1f : 1f;
        Vector3 frontWorld = outward * front;// куда должен смотреть +depthAxis модели
        float a = depthAxis == 2 ? Mathf.Atan2(frontWorld.x, frontWorld.z) : Mathf.Atan2(-frontWorld.z, frontWorld.x);
        yaw = Mathf.Repeat(a * Mathf.Rad2Deg, 360f);
    }

    // Стену растянули или подвинули — карниз идёт за своим концом
    private void FollowSupport()
    {
        if (supportRoot == null || !TryGetWallBox(supportRoot, out WallBox wall)) return;

        GetPose(wall, supportFace, supportEnd, out Vector3 center, out float yaw);
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        Vector3 position = center - rotation * Vector3.Scale(meshCenter, baseScale);
        bool same = (position - transform.position).sqrMagnitude < 1e-8f && Quaternion.Angle(rotation, transform.rotation) < 0.01f;
        if (same) return;

        transform.rotation = rotation;
        transform.position = position;
    }
    #endregion
}
