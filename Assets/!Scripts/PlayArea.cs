using UnityEngine;

/// <summary>
/// Границы игровой зоны и столкновения игрока с моделями. Невидимые стены не нужны - всё делается кодом:
/// - игрок (голова) не может выйти за края основного пола (Plane): если вышел, его возвращает обратно;
/// - игрок не может влететь внутрь поставленных моделей (PlacedBlock): он скользит вдоль поверхности;
/// - нельзя ставить и растягивать блоки так, чтобы они оказались под полом (у Plane нет толщины,
///   поэтому обычная проверка пересечений этого не видит).
/// Скрипт создаётся сам, если в сцене есть VRFlyController. Пол ищется по имени "Plane" (или "Floor", "Ground");
/// если у тебя пол называется иначе - перетащи его в поле Floor.
/// Для столкновений у моделей (префабов) должны быть коллайдеры - они же нужны для проверки места при постановке.
/// </summary>
[DefaultExecutionOrder(100)]
public class PlayArea : MonoBehaviour
{
    public static PlayArea Instance { get; private set; }

    [Header("Пол")]
    [Tooltip("Основной пол (Plane). Пусто - найдётся объект с именем Plane / Floor / Ground.")]
    public Transform floor;
    [Tooltip("Насколько далеко от края пола должна оставаться голова игрока, м.")]
    public float edgeMargin = 0.5f;
    public bool limitToFloor = true;

    [Header("Модели")]
    public bool keepOutOfModels = true;
    [Tooltip("Радиус \"тела\" вокруг головы, м. Внутрь модели ближе этого расстояния не подойти.")]
    public float bodyRadius = 0.3f;

    [Header("Ссылки (если пусто - найдутся сами)")]
    public Transform rig;       // объект с VRFlyController
    public Transform head;      // камера

    /// <summary>Высота верхней плоскости пола. Модель не может опускаться ниже неё.</summary>
    public float FloorTopY { get; private set; }
    public bool HasFloor { get; private set; }

    private Bounds floorBounds;
    private Vector3 prevSafe;
    private bool havePrev;
    private readonly Collider[] buffer = new Collider[48];
    private bool warned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindFirstObjectByType<PlayArea>() != null) return;
        if (FindFirstObjectByType<VRFlyController>() == null) return;
        new GameObject("PlayArea").AddComponent<PlayArea>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        FindFloor();
    }

    /// <summary>Можно вызвать, если пол поменяли или передвинули.</summary>
    public void FindFloor()
    {
        HasFloor = false;
        if (floor == null)
        {
            string[] names = { "Plane", "Floor", "Ground" };
            foreach (string n in names)
            {
                GameObject g = GameObject.Find(n);
                if (g != null) { floor = g.transform; break; }
            }
        }
        if (floor == null)
        {
            if (!warned) Debug.LogWarning("[PlayArea] Пол не найден: назначь объект Plane в поле Floor. Границы и запрет \"под пол\" не работают.");
            warned = true;
            return;
        }

        Collider col = floor.GetComponentInChildren<Collider>();
        Renderer rend = floor.GetComponentInChildren<Renderer>();
        if (col != null) floorBounds = col.bounds;
        else if (rend != null) floorBounds = rend.bounds;
        else
        {
            if (!warned) Debug.LogWarning("[PlayArea] У пола нет ни коллайдера, ни рендерера - границы не определить.");
            warned = true;
            return;
        }

        FloorTopY = floorBounds.max.y;
        HasFloor = true;
    }

    /// <summary>true - нижняя точка модели оказалась бы под полом.</summary>
    public bool IsBelowFloor(float minY)
    {
        return HasFloor && minY < FloorTopY - 0.01f;
    }

    private void ResolveRefs()
    {
        if (rig == null)
        {
            VRFlyController fly = FindFirstObjectByType<VRFlyController>();
            if (fly != null) rig = fly.transform;
        }
        if (head == null && Camera.main != null) head = Camera.main.transform;
    }

    private void LateUpdate()
    {
        if (rig == null || head == null) ResolveRefs();
        if (rig == null || head == null) return;

        Vector3 cur = head.position;
        if (!havePrev)
        {
            prevSafe = cur;
            havePrev = true;
            return;
        }

        Vector3 safe = cur;

        // 1) края пола
        if (limitToFloor && HasFloor)
        {
            float minX = floorBounds.min.x + edgeMargin, maxX = floorBounds.max.x - edgeMargin;
            float minZ = floorBounds.min.z + edgeMargin, maxZ = floorBounds.max.z - edgeMargin;
            if (minX > maxX) minX = maxX = floorBounds.center.x;
            if (minZ > maxZ) minZ = maxZ = floorBounds.center.z;
            safe.x = Mathf.Clamp(safe.x, minX, maxX);
            safe.z = Mathf.Clamp(safe.z, minZ, maxZ);
        }

        // 2) модели: идём от последней безопасной точки к новой по осям по очереди - так игрок скользит вдоль стены
        if (keepOutOfModels && TouchesModel(safe) && !TouchesModel(prevSafe))
        {
            Vector3 p = prevSafe;
            Vector3 d = safe - prevSafe;

            Vector3 t = p; t.x += d.x;
            if (!TouchesModel(t)) p = t;
            t = p; t.y += d.y;
            if (!TouchesModel(t)) p = t;
            t = p; t.z += d.z;
            if (!TouchesModel(t)) p = t;

            safe = p;
        }
        // (если игрок уже оказался внутри - например, модель поставили или растянули на нём - он может свободно выйти)

        Vector3 fix = safe - cur;
        if (fix.sqrMagnitude > 1e-10f) rig.position += fix;
        prevSafe = safe;
    }

    private bool TouchesModel(Vector3 pos)
    {
        int n = Physics.OverlapSphereNonAlloc(pos, bodyRadius, buffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = buffer[i];
            if (c == null) continue;
            if (c.GetComponentInParent<PlacedBlock>() != null) return true;
        }
        return false;
    }
}
