using UnityEngine;

public class MenuLauncher : MonoBehaviour
{
    [Header("Перетащите сюда префаб Canvas из папки Prefabs")]
    [SerializeField] private GameObject canvasPrefab;

    [Header("Настройки появления")]
    [Tooltip("На каком расстоянии перед игроком появляется меню (в метрах)")]
    [SerializeField] private float spawnDistance = 2.0f;

    [Tooltip("Смещение по высоте относительно глаз (минус — чуть ниже уровня глаз)")]
    [SerializeField] private float spawnHeightOffset = -0.2f;

    [Tooltip("Оставить меню между сценами?")]
    [SerializeField] private bool dontDestroyOnLoad = false;

    private static bool _spawned = false;

    // Без этого при выключенном Domain Reload флаг остаётся true после первого запуска, и меню больше не создаётся
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _spawned = false;
    }

    private void Awake()
    {
        // Защита от двойного спавна при перезагрузке сцены
        if (_spawned)
        {
            Destroy(gameObject);
            return;
        }
        _spawned = true;

        if (canvasPrefab == null)
        {
            Debug.LogError("Скрипт MenuLauncher пустой! Перетащите префаб Canvas в инспекторе.");
            return;
        }

        // 1. Создаем меню
        GameObject spawnedCanvas = Instantiate(canvasPrefab);

        if (dontDestroyOnLoad)
            DontDestroyOnLoad(spawnedCanvas);

        // 2. Позиционируем меню прямо перед глазами игрока (куда бы он ни смотрел)
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            // Берем направление взгляда камеры по горизонтали
            Vector3 forwardFlat = mainCam.transform.forward;
            forwardFlat.y = 0f;
            if (forwardFlat.sqrMagnitude < 0.0001f)
                forwardFlat = mainCam.transform.up;
            forwardFlat.Normalize();

            // Точка перед игроком на заданном расстоянии
            Vector3 spawnPos = mainCam.transform.position + forwardFlat * spawnDistance;
            spawnPos.y = mainCam.transform.position.y + spawnHeightOffset;

            spawnedCanvas.transform.position = spawnPos;

            // Разворачиваем меню строго лицом к камере игрока
            Vector3 lookDir = mainCam.transform.position - spawnPos;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.0001f)
                spawnedCanvas.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
        }
        else
        {
            Debug.LogWarning("Камера не найдена! Меню появится в центре сцены.");
            spawnedCanvas.transform.position = new Vector3(0f, 1.5f, spawnDistance);
        }

        // 3. Назначаем камеру для UI, чтобы клики и луч работали
        Canvas canvasComp = spawnedCanvas.GetComponent<Canvas>();
        if (canvasComp != null && mainCam != null)
        {
            canvasComp.worldCamera = mainCam;
            canvasComp.renderMode = RenderMode.WorldSpace;
        }

        Debug.Log("Меню успешно создано перед лицом игрока!");
    }
}