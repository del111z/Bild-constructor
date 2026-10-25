using UnityEngine;

public class MenuLauncher : MonoBehaviour
{
    [Header("Перетащите сюда префаб Canvas из папки Prefabs")]
    [SerializeField] private GameObject canvasPrefab;

    [Header("Настройки появления")]
    [Tooltip("На каком расстоянии перед игроком появится меню (в метрах)")]
    [SerializeField] private float spawnDistance = 2.0f;

    [Tooltip("На какой высоте будет центр меню (1.5 - уровень глаз)")]
    [SerializeField] private float spawnHeight = 1.5f;

    [Tooltip("Оставить меню между сценами?")]
    [SerializeField] private bool dontDestroyOnLoad = false;

    private static bool _spawned = false;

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

        // 2. Позиционируем меню перед игроком
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            // Берем направление взгляда и выравниваем по горизонтали (чтобы меню не улетало в пол/потолок)
            Vector3 forwardFlat = mainCam.transform.forward;
            forwardFlat.y = 0f;
            if (forwardFlat.sqrMagnitude < 0.0001f) forwardFlat = mainCam.transform.up;
            forwardFlat.Normalize();

            // Вычисляем точку перед игроком
            Vector3 spawnPos = mainCam.transform.position + forwardFlat * spawnDistance;
            spawnPos.y = spawnHeight;

            // Направление от меню К игроку
            Vector3 lookDir = mainCam.transform.position - spawnPos;
            lookDir.y = 0f;

            Quaternion spawnRot = Quaternion.identity;
            if (lookDir.sqrMagnitude > 0.0001f)
                spawnRot = Quaternion.LookRotation(lookDir.normalized);

            // Применяем координаты к Canvas
            spawnedCanvas.transform.position = spawnPos;
            spawnedCanvas.transform.rotation = spawnRot;

            // ФИНАЛЬНЫЙ РАЗВОРОТ: Поворачиваем на 180 градусов, чтобы Canvas смотрел лицом к игроку,
            // так как Unity UI иногда спавнится "спиной" в зависимости от ориентации префаба.
            spawnedCanvas.transform.Rotate(0f, 180f, 0f);
        }
        else
        {
            Debug.LogWarning("Камера не найдена! Меню появится в центре сцены.");
            spawnedCanvas.transform.position = new Vector3(0, spawnHeight, 2);
            spawnedCanvas.transform.Rotate(0f, 180f, 0f);
        }

        // 3. Назначаем камеру для кликов (чтобы лучи/мышь работали)
        Canvas canvasComp = spawnedCanvas.GetComponent<Canvas>();
        if (canvasComp != null && mainCam != null)
        {
            canvasComp.worldCamera = mainCam;
        }

        Debug.Log("Меню успешно создано перед игроком!");
    }
}