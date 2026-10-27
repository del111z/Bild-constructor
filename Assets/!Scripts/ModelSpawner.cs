using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class ModelSpawner : MonoBehaviour
{
    [Header("Настройки спавна модели")]
    [Tooltip("Префаб 3D-объекта, который появится")]
    [SerializeField] private GameObject modelPrefab;

    [Tooltip("На каком расстоянии перед игроком спавнить объект")]
    [SerializeField] private float spawnDistance = 2.0f;

    [Tooltip("Y-координата пола в сцене")]
    [SerializeField] private float groundY = 0f;

    [Tooltip("Закрывать меню после спавна?")]
    [SerializeField] private bool closeMenuOnSpawn = true;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        button.onClick.AddListener(SpawnObject);
    }

    public void SpawnObject()
    {
        if (modelPrefab == null)
        {
            Debug.LogWarning($"На кнопке {gameObject.name} не назначен префаб модели!");
            return;
        }

        if (modelPrefab.GetComponentInChildren<Collider>() == null)
            Debug.LogWarning($"У префаба {modelPrefab.name} нет Collider — объект может проваливаться.");

        Camera mainCam = Camera.main;
        Vector3 spawnPosition;
        Quaternion spawnRotation = Quaternion.identity;

        if (mainCam != null)
        {
            // Направление "вперёд" без наклона (проекция на горизонталь)
            Vector3 forwardFlat = mainCam.transform.forward;
            forwardFlat.y = 0f;
            if (forwardFlat.sqrMagnitude < 0.0001f)
                forwardFlat = mainCam.transform.up; // fallback: камера смотрит строго вниз
            forwardFlat.Normalize();

            spawnPosition = mainCam.transform.position + forwardFlat * spawnDistance;
            spawnPosition.y = groundY;

            // --- ЗАКОММЕНТИРОВАНО ДЛЯ ТЕСТА
            // Разворачиваем объект лицом к игроку (по горизонтали)
            //Vector3 lookDir = mainCam.transform.position - spawnPosition;
            //lookDir.y = 0f;
            //if (lookDir.sqrMagnitude > 0.0001f)
            //spawnRotation = Quaternion.LookRotation(lookDir.normalized);
            //else
            //spawnRotation = Quaternion.LookRotation(forwardFlat);
            // -------------------------------------------------------------
        }
        else
        {
            spawnPosition = new Vector3(0f, groundY, 2f);
        }

        GameObject spawnedObject = Instantiate(modelPrefab, spawnPosition, spawnRotation);
        Debug.Log($"Создан объект: {spawnedObject.name} перед игроком.");

        if (closeMenuOnSpawn && UI.Instance != null)
            UI.Instance.CloseMenuAfterSelection();


        // --- ВРЕМЕННАЯ ПРОВЕРКА ПРИВЯЗКИ (УДАЛИТЬ, КОГДА ПОЯВИТСЯ ПРИЗРАК) ---
        BuildGrid grid = FindFirstObjectByType<BuildGrid>();
        BuildElement element = spawnedObject.GetComponent<BuildElement>();

        if (grid != null && element != null)
        {
            if (element.type == BuildElementType.Foundation)
            {
                spawnedObject.transform.position = BuildingSnapper.SnapFoundation(spawnedObject.transform.position, grid.gridStep);
                Debug.Log("Фундамент привязан к сетке!");
            }
        }
        // ----------------------------------------------------------------------

    }
}