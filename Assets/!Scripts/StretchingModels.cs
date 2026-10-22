using UnityEngine;

public class StretchingModels : MonoBehaviour
{
    [Header("Настройки")]
    public float minScale = 0.3f; // Минимальный размер
    public float maxScale = 10f;  // Максимальный размер
    public float speed = 2f;      // Скорость растягивания

    [Header("Объект для растягивания")]
    public GameObject targetBlock; 

    void Update()
    {
        // Если объект не назначен, ничего не делаем
        if (targetBlock == null) return;

        // Запоминаем текущий размер объекта
        Vector3 currentScale = targetBlock.transform.localScale;

        // Растягиваем по ширине (Ось X)
        if (Input.GetKey(KeyCode.RightArrow)) currentScale.x += speed * Time.deltaTime;
        if (Input.GetKey(KeyCode.LeftArrow)) currentScale.x -= speed * Time.deltaTime;

        // Растягиваем по высоте (Ось Y)
        if (Input.GetKey(KeyCode.UpArrow)) currentScale.y += speed * Time.deltaTime;
        if (Input.GetKey(KeyCode.DownArrow)) currentScale.y -= speed * Time.deltaTime;

        // Растягиваем по глубине (Ось Z) - клавиши W и S
        if (Input.GetKey(KeyCode.W)) currentScale.z += speed * Time.deltaTime;
        if (Input.GetKey(KeyCode.S)) currentScale.z -= speed * Time.deltaTime;

        // Ограничиваем размеры, чтобы они не улетели в 0 или бесконечность
        currentScale.x = Mathf.Clamp(currentScale.x, minScale, maxScale);
        currentScale.y = Mathf.Clamp(currentScale.y, minScale, maxScale);
        currentScale.z = Mathf.Clamp(currentScale.z, minScale, maxScale);

        // Применяем новые размеры к объекту
        targetBlock.transform.localScale = currentScale;
    }
}