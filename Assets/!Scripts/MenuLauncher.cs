using UnityEngine;

public class MenuLauncher : MonoBehaviour
{
    [Header("Перетащите сюда префаб Canvas из папки Prefabs")]
    [SerializeField] private GameObject canvasPrefab;

    private void Awake()
    {
        if (canvasPrefab != null)
        {
            // Спавним Canvas напрямую из вашей папки Prefabs
            GameObject spawnedCanvas = Instantiate(canvasPrefab);

            // Скрипт UI.cs внутри префаба автоматически включится сам
            Debug.Log("Меню успешно создано напрямую из папки Prefabs!");
        }
        else
        {
            Debug.LogError("Скрипт MenuLauncher пустой! Перетащите префаб Canvas в инспекторе.");
        }
    }
}
