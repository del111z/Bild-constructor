using UnityEngine;


/*
 * Правила (одинаковые для перекрытия и карниза, порядок действий игрока не важен):
 *  - ставится только у верха стены: по высоте элемент должен задевать зону верха стены (topZone выше и ниже верха стены)
 *  - верх элемента на уровне верха стены (не выше), задняя сторона прижата к грани стены без зазора, в стену элемент не заходит
 *  - длина элемента ВСЕГДА равна длине стены: сразу после установки и потом, пока стену растягивают или двигают
 *    (подгонка идёт через PlacedBlock.SetSize, то есть так же, как растягивание в меню редактирования: копиями по осям Tile + предел растягивания)
 *  - перекрытие можно прижать к любой из 4 граней верха стены (две длинные и два торца; у торца ширина = толщине стены),
 *    карниз — только к длинным граням (слева или справа от стены)
 *  - стена короче самого элемента (или minWallLength) — ставить нельзя
 *  - стену удалили — элемент удаляется вместе с ней; элемент перенесли в другое место — он привязывается заново
*/
public class CorniceSlabAttacher : MonoBehaviour
{

    public enum LengthAxis { Auto, X, Z }

    // Геометрия стены, посчитанная по её габаритам. Оси определяются по самой модели:
    // вертикальная — та, что ближе к «вверх», длина — большая из двух горизонтальных, толщина — меньшая
    private struct WallBox
    {
        public Transform root;
        public Vector3 localCenter;
        public Vector3 localSize;// размер в осях модели при масштабе 1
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

    [Header("Привязка к стене")]
    [Tooltip("Привязка только у верха стены: по высоте элемент должен задевать зону от «верх стены − это число» до «верх стены + это число» (в метрах)")]
    public float topZone = 0.3f;

    [Tooltip("Насколько далеко (в метрах) от элемента искать стену")]
    public float searchDistance = 0.5f;

    [Tooltip("Минимальная длина стены (в метрах). 0 — длина самого элемента: стена короче элемента не подходит")]
    public float minWallLength = 0f;

    [Header("Модель")]
    [Tooltip("Ось модели, вдоль которой элемент подгоняется под длину стены. Auto — большая из двух горизонтальных осей (при равенстве — X)")]
    public LengthAxis lengthAxisMode = LengthAxis.Auto;

    [Tooltip("Выключено: лицевая сторона модели — в сторону плюса глубинной оси (от стены), задняя прижимается к стене. Включить, если элемент ставится лицом к стене")]
    public bool flipFacing = false;


    // габариты самой модели (в осях корня при масштабе 1)
    private bool measured;
    private Vector3 meshSize = Vector3.one;
    private int lengthAxis;// ось, вдоль которой элемент подгоняется под стену: 0 — X, 2 — Z
    private int depthAxis;// ось, по которой элемент «выступает» от стены: другая горизонтальная ось

    // компонент на контейнере PlacedBlock
    private PlacedBlock block;
    private BuildElement element;
    private bool isDriver;
    private Transform supportRoot;// корень стены (контейнер PlacedBlock стены или сам объект стены)
    private int supportFace;// 0 — длинная грань +Across, 1 — длинная грань −Across, 2 — торец +Along, 3 — торец −Along
    private bool bound;// элемент привязан к стене
    private bool firstUpdate = true;// в первом кадре всегда ищем стену (элемент мог встать ровно в нулевую позу)
    private Vector3 lastPosition;
    private Quaternion lastRotation = Quaternion.identity;
    private float failedLength = -1f;// длина, которую не удалось выставить (чтобы не пробовать каждый кадр)

    private void Awake()
    {
        block = GetComponentInParent<PlacedBlock>();
        if (block == null) return;// призрак или префаб: сам ничего не делает

        if (block.gameObject == gameObject)
        {
            isDriver = true;
            return;
        }

        // копия префаба внутри контейнера: ставим водителя на контейнер (один на все копии) и убираем себя
        CorniceSlabAttacher driver = block.GetComponent<CorniceSlabAttacher>();
        if (driver == null)
        {
            driver = block.gameObject.AddComponent<CorniceSlabAttacher>();
            driver.topZone = topZone;
            driver.searchDistance = searchDistance;
            driver.minWallLength = minWallLength;
            driver.lengthAxisMode = lengthAxisMode;
            driver.flipFacing = flipFacing;
        }
        Destroy(this);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (!isDriver) return;
        if (block == null)// копия контейнера для призрака переноса: PlacedBlock с неё уже удалён
        {
            enabled = false;
            return;
        }

        element = GetComponentInChildren<BuildElement>();
        if (element == null || (element.type != BuildElementType.Overlap && element.type != BuildElementType.InterfloorCornice))
        {
            Debug.LogWarning($"WallAttachment '{name}': нужен BuildElement с типом Overlap или InterfloorCornice, привязка отключена");
            enabled = false;
            return;
        }
        EnsureMeasured();
    }

    // Update is called once per frame
    void Update()
    {
        if (!isDriver || !measured) return;
        if (block == null)// PlacedBlock удалён (призрак переноса): привязывать нечего
        {
            enabled = false;
            return;
        }

        // поставили или перенесли в другое место (или первый кадр) — ищем стену заново
        bool moved = firstUpdate
            || (transform.position - lastPosition).sqrMagnitude > 1e-6f
            || Quaternion.Angle(transform.rotation, lastRotation) > 0.1f;
        if (moved)
        {
            firstUpdate = false;
            TryBind();
            return;
        }

        if (!bound) return;

        // стену удалили — элемент удаляется вместе с ней
        if (supportRoot == null)
        {
            Destroy(gameObject);
            return;
        }
        if (!supportRoot.gameObject.activeInHierarchy) return;// стену сейчас переносят

        Apply();
    }


    #region для placer скриптов (вызов на префабе)

    // Можно ли поставить элемент, если его габариты в мире — ghostBounds: рядом должна быть стена, к которой разрешено крепиться
    // (BuildingSnapper.CanAttach), у верха которой стоит элемент, и стена не короче элемента
    public bool CanPlaceAt(Bounds ghostBounds)
    {
        BuildElement prefabElement = GetComponent<BuildElement>();
        if (prefabElement == null) return false;

        EnsureMeasured();
        return FindWall(ghostBounds, prefabElement.type, MinLength(), out _, out _);
    }

    #endregion

    #region геометрия

    // Размеры самой модели считаем один раз (работает и на префабе-ассете, где Awake не вызывается)
    private void EnsureMeasured()
    {
        if (measured) return;

        measured = Measure(transform, out meshSize, out _);
        if (lengthAxisMode == LengthAxis.X) lengthAxis = 0;
        else if (lengthAxisMode == LengthAxis.Z) lengthAxis = 2;
        else lengthAxis = meshSize.x >= meshSize.z ? 0 : 2;
        depthAxis = lengthAxis == 0 ? 2 : 0;
    }

    // Минимальная длина стены для этого элемента
    private float MinLength()
    {
        if (minWallLength > 0f) return minWallLength;
        return meshSize[lengthAxis] * Mathf.Abs(transform.lossyScale[lengthAxis]);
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

    // Габариты стены. У стены из PlacedBlock берутся габариты группы (они меняются при растягивании копиями),
    // иначе размеры считаются по мешам каждый раз: ничего не запоминаем, поэтому растянутая стена всегда измеряется заново
    private static bool GetWallBox(BuildElement wallElement, out WallBox box)
    {
        box = default;
        if (wallElement == null) return false;

        PlacedBlock wallBlock = wallElement.GetComponentInParent<PlacedBlock>();
        Transform root;
        Vector3 size;
        Vector3 center;
        if (wallBlock != null)
        {
            root = wallBlock.transform;
            Bounds local = wallBlock.LocalBounds;
            size = local.size;
            center = local.center;
        }
        else
        {
            root = wallElement.transform;
            if (!Measure(root, out size, out center)) return false;
        }

        box.root = root;
        box.localCenter = center;
        box.localSize = size;

        // вертикальная ось — та, что ближе всего к «вверх» (стена может быть из Blender с повёрнутой моделью)
        float right = Mathf.Abs(root.right.y), up = Mathf.Abs(root.up.y), forward = Mathf.Abs(root.forward.y);
        box.vertical = right >= up && right >= forward ? 0 : (up >= forward ? 1 : 2);

        // из двух горизонтальных осей длина — та, где стена больше
        int a = (box.vertical + 1) % 3, b = (box.vertical + 2) % 3;
        float sizeA = size[a] * Mathf.Abs(root.lossyScale[a]);
        float sizeB = size[b] * Mathf.Abs(root.lossyScale[b]);
        box.length = sizeA >= sizeB ? a : b;
        box.thickness = sizeA >= sizeB ? b : a;
        return true;
    }

    // Ближайшая стена рядом с bounds, у верха которой стоит элемент. Стена — объект с BuildElement типа Wall,
    // к которой по BuildingSnapper.CanAttach можно крепить элемент типа childType, и не короче minLength
    private bool FindWall(Bounds bounds, BuildElementType childType, float minLength, out BuildElement wallElement, out WallBox wallBox)
    {
        wallElement = null;
        wallBox = default;
        float bestDistance = float.MaxValue;

        Vector3 extents = bounds.extents + Vector3.one * searchDistance;
        foreach (Collider hit in Physics.OverlapBox(bounds.center, extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            BuildElement candidate = hit.GetComponentInParent<BuildElement>();
            if (candidate == null || candidate.type != BuildElementType.Wall) continue;
            if (!BuildingSnapper.CanAttach(candidate.type, childType)) continue;
            if (!GetWallBox(candidate, out WallBox box)) continue;

            // по высоте элемент должен задевать зону верха стены
            if (bounds.max.y < box.Top - topZone || bounds.min.y > box.Top + topZone) continue;
            if (box.Length < minLength - 0.001f) continue;// стена короче элемента

            float distance = (hit.bounds.ClosestPoint(bounds.center) - bounds.center).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                wallElement = candidate;
                wallBox = box;
            }
        }
        return wallElement != null;
    }

    // Габариты элемента в мире (по осям мира; элемент стоит вдоль осей стены)
    private Bounds WorldBounds()
    {
        Bounds local = block.LocalBounds;
        Vector3 size = transform.rotation * Vector3.Scale(local.size, new Vector3(
            Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z)));
        return new Bounds(transform.TransformPoint(local.center), new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
    }

    #endregion

    #region привязка и следование

    // Ищем стену рядом с элементом, выбираем грань и привязываемся
    private void TryBind()
    {
        bound = false;
        supportRoot = null;
        failedLength = -1f;

        Bounds area = WorldBounds();
        if (FindWall(area, element.type, MinLength(), out BuildElement wallElement, out WallBox wall))
        {
            Vector3 offset = area.center - wall.Center;
            float along = Vector3.Dot(offset, wall.Along);
            float across = Vector3.Dot(offset, wall.Across);

            // у какой стороны стены стоит элемент. Торцы — только у перекрытия, и только если центр элемента правда за концом стены
            int face = across >= 0f ? 0 : 1;
            if (element.type == BuildElementType.Overlap)
            {
                float overAlong = Mathf.Abs(along) - wall.Length * 0.5f;
                float overAcross = Mathf.Abs(across) - wall.Thickness * 0.5f;
                if (overAlong > 0f && overAlong > overAcross) face = along >= 0f ? 2 : 3;
            }

            supportRoot = wall.root;
            supportFace = face;
            bound = true;
            Apply();
            string[] faceNames = { "длинной грани (+)", "длинной грани (−)", "торцу (+)", "торцу (−)" };
            Debug.Log($"WallAttachment '{name}' привязан к стене '{wall.root.name}', к {faceNames[face]}");
        }
        else
        {
            Debug.Log($"WallAttachment '{name}': у верха стены элемент не стоит (или стена короче элемента), остаётся где стоит");
        }

        lastPosition = transform.position;
        lastRotation = transform.rotation;
    }

    // Элемент встаёт в позу у стены, длина подгоняется под стену. Вызывается каждый кадр: если ничего не изменилось, ничего не делает
    private void Apply()
    {
        if (!GetWallBox(wallOf(supportRoot), out WallBox wall)) return;

        MoveToPose(wall);

        // длина элемента вдоль стены = длина стены (у торца — толщина стены)
        float target = (supportFace >= 2 ? wall.Thickness : wall.Length) / Mathf.Max(Mathf.Abs(transform.lossyScale[lengthAxis]), 0.0001f);
        Vector3 size = block.GetSize();
        if (Mathf.Abs(size[lengthAxis] - target) > 0.002f && Mathf.Abs(target - failedLength) > 0.002f)
        {
            Vector3 want = size;
            want[lengthAxis] = target;
            ResizeResult result = block.SetSize(want);
            if (result == ResizeResult.Ok)
            {
                failedLength = -1f;
                MoveToPose(wall);// SetSize держит свою точку привязки на месте, возвращаем элемент к стене
            }
            else
            {
                failedLength = target;
                Debug.Log($"WallAttachment '{name}': длину {target:0.##} м выставить не удалось ({result})");
            }
        }

        lastPosition = transform.position;
        lastRotation = transform.rotation;
    }

    // Стена по корню: у стены из PlacedBlock BuildElement лежит на копии внутри контейнера
    private static BuildElement wallOf(Transform root)
    {
        return root == null ? null : root.GetComponentInChildren<BuildElement>();
    }

    // Поза элемента у выбранной грани стены: верх на уровне верха стены, задняя сторона прижата к грани без зазора
    private void MoveToPose(WallBox wall)
    {
        Bounds local = block.LocalBounds;
        Vector3 scaleAbs = new Vector3(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z));
        float height = local.size.y * scaleAbs.y;
        float depth = local.size[depthAxis] * scaleAbs[depthAxis];

        bool endFace = supportFace >= 2;
        float sign = supportFace % 2 == 0 ? 1f : -1f;
        Vector3 outward = (endFace ? wall.Along : wall.Across) * sign;// от стены наружу
        Vector3 wallCenter = wall.Center;
        float wallHalf = endFace ? wall.Length * 0.5f : wall.Thickness * 0.5f;

        Vector3 center = new Vector3(wallCenter.x, wall.Top - height * 0.5f, wallCenter.z) + outward * (wallHalf + depth * 0.5f);

        // поворот вокруг Y: лицевая сторона (локальное направление +глубинной оси) смотрит от стены.
        // Euler(0, a, 0) переводит X в (cos a, 0, −sin a), а Z в (sin a, 0, cos a)
        Vector3 front = flipFacing ? -outward : outward;
        float yaw = (depthAxis == 2 ? Mathf.Atan2(front.x, front.z) : Mathf.Atan2(-front.z, front.x)) * Mathf.Rad2Deg;
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);

        Vector3 position = center - rotation * Vector3.Scale(local.center, transform.localScale);
        bool same = (position - transform.position).sqrMagnitude < 1e-8f && Quaternion.Angle(rotation, transform.rotation) < 0.01f;
        if (same) return;

        transform.rotation = rotation;
        transform.position = position;
    }

    #endregion
}

