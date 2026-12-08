using UnityEngine;

public enum BuildElementType
{
    Foundation,             // Фундамент
    Wall,                   // Стена
    Window,                 // Окно
    Balcony,                // Балкон
    Overlap,                // Перекрытие
    InterfloorCornice,      // Межэтажный карниз
    Roof,                   // Крыша
    Stairs,                 // Ступенчатая лестница
    Handrail,               // Перила
}

/// <summary>
/// Компонент строительного элемента: хранит тип элемента и точки крепления (anchor),
/// к которым можно прицепить другие элементы (стены, окна, балконы, перекрытия и т.д.).
/// </summary>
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