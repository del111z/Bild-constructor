using UnityEngine;
public enum BuildElementType
{
    Foundation, // Фундамент
    Wall,       // Стена
    Window,     // Окно
    Balcony,     // Балкон
    Overlap,    // Перекрытие
    // --- ниже добавлено для этапа 7 (добавлено В КОНЕЦ, чтобы не сбить уже выставленные значения в префабах) ---
    Free,        // Самостоятельный: лестницы, колонна - ставится сам по себе, родитель не нужен
    WallMounted, // Крепится только на стену: дверь, пожарная лестница, крыши, почтовый ящик, руст, эркер, фонарь, скворечник, терраса
    WindowDecor  // Крепится только на окно: архивольт, сандрик, наличник
}


public class BuildElement : MonoBehaviour
{
    [Header("Тип элемента")]
    public BuildElementType type = BuildElementType.Foundation;

    [Header("Точки крепления (Anchor)")]
    [Tooltip("Для фундамента: куда ставить стены (дочерние объекты)")]
    public Transform[] wallAnchors;

    [Tooltip("Для стены: куда ставить окна и балконы (дочерние объекты)")]
    public Transform[] windowAnchors;

    [Tooltip("Для стены: верхние якоря для привязки перекрытий (Overlap)")]
    public Transform[] topOverlapAnchors;
}
