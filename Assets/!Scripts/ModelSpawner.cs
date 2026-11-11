using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class ModelSpawner : MonoBehaviour
{
    [Header("Настройки спавна модели")]
    [Tooltip("Префаб 3D-объекта, который появится")]
    [SerializeField] private GameObject modelPrefab;

    [Tooltip("Ставить через призрак (BuildPlacer). Выключи для плит (Slab) — у них свой призрак")]
    [SerializeField] private bool useGhostPlacement = true;

    [Tooltip("На каком расстоянии перед игроком спавнить объект (старый режим, без призрака)")]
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

        // Новый режим: призрак на луче/курсоре, установка повторным нажатием
        // Если включено призрачное размещение, не подменяем его молча мгновенным спавном.
        if (useGhostPlacement)
        {
            GhostPlacing placer = GhostPlacing.Instance;
            if (placer == null || !placer.isActiveAndEnabled)
                placer = FindFirstObjectByType<GhostPlacing>();

            if (placer == null || !placer.isActiveAndEnabled)
            {
                Debug.LogError($"[ModelSpawner] Для кнопки '{gameObject.name}' включено призрачное размещение, но в сцене нет активного компонента GhostPlacing. Мгновенный спавн отменён.");
                return;
            }

            placer.BeginPlacement(modelPrefab);
            if (!placer.IsActive)
            {
                Debug.LogError($"[ModelSpawner] GhostPlacing не начал размещение для '{modelPrefab.name}'. Проверьте BuildGrid и назначенный Build Plane.");
                return;
            }

            if (closeMenuOnSpawn && UI.Instance != null)
                UI.Instance.CloseMenuAfterSelection();
            return;
        }

        // Мгновенный спавн остаётся только для кнопок, где useGhostPlacement намеренно выключен.
        if (modelPrefab.GetComponentInChildren<Collider>() == null)
            Debug.LogWarning($"У префаба {modelPrefab.name} нет Collider — объект может проваливаться.");

        Camera mainCam = Camera.main;
        Vector3 spawnPosition;
        Quaternion spawnRotation = Quaternion.identity;

        if (mainCam != null)
        {
            Vector3 forwardFlat = mainCam.transform.forward;
            forwardFlat.y = 0f;
            if (forwardFlat.sqrMagnitude < 0.0001f)
                forwardFlat = mainCam.transform.up;
            forwardFlat.Normalize();

            spawnPosition = mainCam.transform.position + forwardFlat * spawnDistance;
            spawnPosition.y = groundY;

            Vector3 lookDir = mainCam.transform.position - spawnPosition;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.0001f)
                spawnRotation = Quaternion.LookRotation(lookDir.normalized);
            else
                spawnRotation = Quaternion.LookRotation(forwardFlat);
        }
        else
        {
            spawnPosition = new Vector3(0f, groundY, 2f);
        }

        GameObject spawnedObject = Instantiate(modelPrefab, spawnPosition, spawnRotation);
        Debug.Log($"Создан объект: {spawnedObject.name} перед игроком.");

        if (closeMenuOnSpawn && UI.Instance != null)
            UI.Instance.CloseMenuAfterSelection();
    }
}