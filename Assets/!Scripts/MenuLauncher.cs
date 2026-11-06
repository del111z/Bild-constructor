using UnityEngine;

public class MenuLauncher : MonoBehaviour
{
    [Header("Префаб Canvas меню")]
    [SerializeField] private GameObject canvasPrefab;

    [Header("Настройки появления и следования")]
    [Tooltip("На каком расстоянии перед игроком следует меню (в метрах)")]
    [SerializeField] private float spawnDistance = 2.0f;

    [Tooltip("Скорость следования за игроком (больше — резче)")]
    [SerializeField] private float followSpeed = 12f;

    [Tooltip("Оставить меню между сценами?")]
    [SerializeField] private bool dontDestroyOnLoad = false;

    private GameObject spawnedCanvas;
    private Transform head;
    private float yaw;
    private float heightOffset;
    private bool isDragging = false;
    private float grabOffsetY;
    private float grabDistance;
    private static bool _spawned = false;

    private void Awake()
    {
        if (_spawned)
        {
            Destroy(gameObject);
            return;
        }
        _spawned = true;

        if (canvasPrefab == null)
        {
            Debug.LogError("MenuLauncher пустой! Перетащите префаб Canvas в инспекторе.");
            return;
        }

        // 1. Создаем меню в мире
        spawnedCanvas = Instantiate(canvasPrefab);

        if (dontDestroyOnLoad)
            DontDestroyOnLoad(spawnedCanvas);

        // Назначаем камеру для UI, если она есть
        Camera mainCam = Camera.main;
        Canvas canvasComp = spawnedCanvas.GetComponent<Canvas>();
        if (canvasComp != null && mainCam != null)
        {
            canvasComp.worldCamera = mainCam;
        }

        // Начальная позиция перед лицом
        if (mainCam != null)
        {
            head = mainCam.transform;
            Vector3 forwardFlat = head.forward;
            forwardFlat.y = 0f;
            if (forwardFlat.sqrMagnitude < 0.0001f) forwardFlat = head.up;
            forwardFlat.Normalize();

            yaw = Mathf.Atan2(forwardFlat.x, forwardFlat.z) * Mathf.Rad2Deg;
            heightOffset = -0.2f; // Чуть ниже уровня глаз
        }
    }

    private void LateUpdate()
    {
        if (spawnedCanvas == null) return;
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (head == null) return;

        // Плавное следование за игроком (как в нашем Mainmenu)
        Vector3 hp = head.position;
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 target = new Vector3(hp.x, hp.y + heightOffset, hp.z) + dir * spawnDistance;

        if (isDragging)
        {
            spawnedCanvas.transform.position = target;
        }
        else
        {
            spawnedCanvas.transform.position = Vector3.Lerp(
                spawnedCanvas.transform.position,
                target,
                1f - Mathf.Exp(-followSpeed * Time.deltaTime)
            );
        }

        // Поворот лицом к игроку
        Vector3 away = spawnedCanvas.transform.position - new Vector3(hp.x, spawnedCanvas.transform.position.y, hp.z);
        if (away.sqrMagnitude > 0.0001f)
        {
            spawnedCanvas.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }
    }

    // Методы для захвата ручки (перетаскивания меню мышкой или VR-лучом)
    public void StartDragging(float distance, float hitY)
    {
        isDragging = true;
        grabDistance = distance;
        if (head != null)
            grabOffsetY = spawnedCanvas.transform.position.y - hitY;
    }

    public void StopDragging()
    {
        isDragging = false;
    }
}