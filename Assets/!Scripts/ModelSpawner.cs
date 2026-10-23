using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class ModelSpawner : MonoBehaviour
{
    [Header("Настройки спавна модели")]
    [Tooltip("Перетащите сюда 3D-модель (префаб) объекта из папки проекта, который должен появиться")]
    [SerializeField] private GameObject modelPrefab;

    [Tooltip("На каком расстоянии перед игроком спавнить объект")]
    [SerializeField] private float spawnDistance = 2.0f;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (button != null)
        {
            // Автоматически подписываемся на клик этой кнопки
            button.onClick.AddListener(SpawnObject);
        }
    }

    public void SpawnObject()
    {
        if (modelPrefab == null)
        {
            Debug.LogWarning($"На кнопке {gameObject.name} не назначен префаб модели для создания!");
            return;
        }

        // Находим главную VR-камеру на сцене (глаза игрока)
        Camera mainCam = Camera.main;
        Vector3 spawnPosition = Vector3.zero;
        Quaternion spawnRotation = Quaternion.identity;

        if (mainCam != null)
        {
            // Рассчитываем точку прямо перед взглядом игрока
            spawnPosition = mainCam.transform.position + (mainCam.transform.forward * spawnDistance);

            // Опускаем объект на уровень пола (подстройте высоту под вашу сцену, если нужно)
            spawnPosition.y = 0f;

            // Разворачиваем объект к игроку лицом (или оставляем стандартный поворот префаба)
            spawnRotation = Quaternion.LookRotation(mainCam.transform.forward);
            // Обнуляем наклоны по X и Z, чтобы объект стоял ровно на земле
            spawnRotation.x = 0;
            spawnRotation.z = 0;
        }
        else
        {
            // Если камеры нет (тест), спавним просто в центре сцены
            spawnPosition = new Vector3(0, 0, 2);
        }

        // Создаем объект на сцене!
        GameObject spawnedObject = Instantiate(modelPrefab, spawnPosition, spawnRotation);

        Debug.Log($"Успешно создан объект: {spawnedObject.name} перед игроком!");

        // (Опционально) Закрываем меню после выбора объекта
        UI uiController = FindFirstObjectByType<UI>();
        if (uiController != null)
        {
            uiController.CloseMenuAfterSelection();
        }
    }
}