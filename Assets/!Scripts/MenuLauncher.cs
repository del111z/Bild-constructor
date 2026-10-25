using UnityEngine;

public class MenuLauncher : MonoBehaviour
{
    [Header("Перетащите сюда префаб Canvas из папки Prefabs")]
    [SerializeField] private GameObject canvasPrefab;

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

        // 2. Проверка, что в префабе есть компонент UI
        if (spawnedCanvas.GetComponentInChildren<UI>() == null)
            Debug.LogWarning("В префабе нет компонента UI — меню не будет реагировать на ввод.");

        // 3. АВТОМАТИЧЕСКОЕ НАЗНАЧЕНИЕ КАМЕРЫ
        Canvas canvasComp = spawnedCanvas.GetComponent<Canvas>();
        if (canvasComp != null)
        {
            if (Camera.main != null)
            {
                canvasComp.worldCamera = Camera.main;
            }
            else
            {
                Debug.LogWarning("Camera.main не найдена! Убедитесь, что у Main Camera стоит тег MainCamera.");
            }
        }

        Debug.Log("Меню успешно создано, и камера назначена!");
    }
}
