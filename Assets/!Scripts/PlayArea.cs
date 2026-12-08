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

    private Bounds _floorBounds;
    private Vector3 _previousSafePosition;
    private bool _hasPreviousPosition;
    private readonly Collider[] _overlapBuffer = new Collider[48];
    private bool _isWarningLogged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindFirstObjectByType<PlayArea>() != null)
        {
            return;
        }

        if (FindFirstObjectByType<VRFlyController>() == null)
        {
            return;
        }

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
        if (Instance == this)
        {
            Instance = null;
        }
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
            foreach (string name in names)
            {
                GameObject foundObject = GameObject.Find(name);
                if (foundObject != null)
                {
                    floor = foundObject.transform;
                    break;
                }
            }
        }

        if (floor == null)
        {
            if (!_isWarningLogged)
            {
                Debug.LogWarning("[PlayArea] Пол не найден: назначь объект Plane в поле Floor. "
                    + "Границы и запрет \"под пол\" не работают.");
            }

            _isWarningLogged = true;
            return;
        }

        Collider collider = floor.GetComponentInChildren<Collider>();
        Renderer renderer = floor.GetComponentInChildren<Renderer>();

        if (collider != null)
        {
            _floorBounds = collider.bounds;
        }
        else if (renderer != null)
        {
            _floorBounds = renderer.bounds;
        }
        else
        {
            if (!_isWarningLogged)
            {
                Debug.LogWarning("[PlayArea] У пола нет ни коллайдера, ни рендерера - границы не определить.");
            }

            _isWarningLogged = true;
            return;
        }

        FloorTopY = _floorBounds.max.y;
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
            VRFlyController flyController = FindFirstObjectByType<VRFlyController>();
            if (flyController != null)
            {
                rig = flyController.transform;
            }
        }

        if (head == null && Camera.main != null)
        {
            head = Camera.main.transform;
        }
    }

    private void LateUpdate()
    {
        if (rig == null || head == null)
        {
            ResolveRefs();
        }

        if (rig == null || head == null)
        {
            return;
        }

        Vector3 currentPosition = head.position;
        if (!_hasPreviousPosition)
        {
            _previousSafePosition = currentPosition;
            _hasPreviousPosition = true;
            return;
        }

        Vector3 safePosition = currentPosition;

        // 1) края пола
        if (limitToFloor && HasFloor)
        {
            float minX = _floorBounds.min.x + edgeMargin;
            float maxX = _floorBounds.max.x - edgeMargin;
            float minZ = _floorBounds.min.z + edgeMargin;
            float maxZ = _floorBounds.max.z - edgeMargin;

            if (minX > maxX)
            {
                minX = maxX = _floorBounds.center.x;
            }

            if (minZ > maxZ)
            {
                minZ = maxZ = _floorBounds.center.z;
            }

            safePosition.x = Mathf.Clamp(safePosition.x, minX, maxX);
            safePosition.z = Mathf.Clamp(safePosition.z, minZ, maxZ);
        }

        // 2) модели: идём от последней безопасной точки к новой по осям по очереди - так игрок скользит вдоль стены
        if (keepOutOfModels
            && TouchesModel(safePosition)
            && !TouchesModel(_previousSafePosition))
        {
            Vector3 candidatePosition = _previousSafePosition;
            Vector3 movementDelta = safePosition - _previousSafePosition;

            Vector3 testPosition = candidatePosition;
            testPosition.x += movementDelta.x;
            if (!TouchesModel(testPosition))
            {
                candidatePosition = testPosition;
            }

            testPosition = candidatePosition;
            testPosition.y += movementDelta.y;
            if (!TouchesModel(testPosition))
            {
                candidatePosition = testPosition;
            }

            testPosition = candidatePosition;
            testPosition.z += movementDelta.z;
            if (!TouchesModel(testPosition))
            {
                candidatePosition = testPosition;
            }

            safePosition = candidatePosition;
        }
        // (если игрок уже оказался внутри - например, модель поставили или растянули на нём - он может свободно выйти)

        Vector3 correction = safePosition - currentPosition;
        if (correction.sqrMagnitude > 1e-10f)
        {
            rig.position += correction;
        }

        _previousSafePosition = safePosition;
    }

    private bool TouchesModel(Vector3 position)
    {
        int overlapCount = Physics.OverlapSphereNonAlloc(
            position,
            bodyRadius,
            _overlapBuffer,
            ~0,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < overlapCount; i++)
        {
            Collider collider = _overlapBuffer[i];
            if (collider == null)
            {
                continue;
            }

            if (collider.GetComponentInParent<PlacedBlock>() != null)
            {
                return true;
            }
        }

        return false;
    }
}