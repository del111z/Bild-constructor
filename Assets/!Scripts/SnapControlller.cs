using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class SnapController : MonoBehaviour
{
    public enum SnapType
    {
        Foundation, // Фундамент — ставится только на сетку
        Wall,       // Стена — привязка к фундаменту
        Window,     // Окно — привязка к стене
        Stairs      // Лестница — привязка к сетке (позже)
    }

    [Header("Тип объекта")]
    [Tooltip("Что это за объект? От этого зависит логика привязки")]
    public SnapType snapType = SnapType.Foundation; // По умолчанию фундамент

    [Header("Настройки привязки")]
    [Tooltip("Радиус поиска объекта для привязки")]
    public float snapRadius = 2f;

    [Tooltip("Размер сетки (шаг)")]
    public float gridSize = 1f;

    [Header("Слои для поиска")]
    public LayerMask foundationLayer;
    public LayerMask wallLayer;

    [Header("Подсветка (материалы)")]
    public Material greenMaterial;
    public Material redMaterial;

    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grabInteractable;
    private Renderer objectRenderer;
    private Material originalMaterial;

    void Start()
    {
        grabInteractable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        objectRenderer = GetComponent<Renderer>();

        if (objectRenderer != null)
            originalMaterial = objectRenderer.material;

        if (grabInteractable != null)
        {
            grabInteractable.selectExited.AddListener(OnReleased);
            Debug.Log($"{gameObject.name}: SnapController готов");
        }
        else
        {
            Debug.LogError($"{gameObject.name}: нет XRGrabInteractable!");
        }
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        Debug.Log($"{gameObject.name}: отпущен, пробую привязать...");
        TrySnap();
    }

    private void TrySnap()
    {
        switch (snapType)
        {
            case SnapType.Foundation:
                SnapFoundationToGrid();
                break;
            case SnapType.Wall:
                SnapWallToFoundation();
                break;
            case SnapType.Window:
                SnapWindowToWall();
                break;
            case SnapType.Stairs:
                SnapToGrid();
                break;
        }
    }

    // 🔥 НОВОЕ: Фундамент привязывается только к сетке
    private void SnapFoundationToGrid()
    {
        Vector3 pos = transform.position;
        // Округляем координаты до шага сетки
        pos.x = Mathf.Round(pos.x / gridSize) * gridSize;
        pos.z = Mathf.Round(pos.z / gridSize) * gridSize;
        transform.position = pos;
        
        HighlightGreen();
        Debug.Log($"{gameObject.name}: фундамент привязан к сетке!");
    }

    // Стена → к фундаменту
    private void SnapWallToFoundation()
    {
        Collider[] hits = Physics.OverlapSphere(transform.position, snapRadius, foundationLayer);

        if (hits.Length == 0)
        {
            Debug.Log($"{gameObject.name}: фундамент не найден рядом");
            HighlightRed();
            return;
        }

        Transform anchor = hits[0].transform.Find("AnchorTop");
        if (anchor == null)
        {
            Debug.Log($"{gameObject.name}: у фундамента нет AnchorTop");
            HighlightRed();
            return;
        }

        transform.position = anchor.position;
        transform.rotation = anchor.rotation;
        HighlightGreen();
        Debug.Log($"{gameObject.name}: привязана к фундаменту!");
    }

    // Окно → к стене
    private void SnapWindowToWall()
    {
        Collider[] hits = Physics.OverlapSphere(transform.position, snapRadius, wallLayer);

        if (hits.Length == 0)
        {
            Debug.Log($"{gameObject.name}: стена не найдена рядом");
            HighlightRed();
            return;
        }

        Transform anchor = hits[0].transform.Find("AnchorWindow");
        if (anchor == null)
        {
            Debug.Log($"{gameObject.name}: у стены нет AnchorWindow");
            HighlightRed();
            return;
        }

        transform.position = anchor.position;
        transform.rotation = anchor.rotation;
        HighlightGreen();
        Debug.Log($"{gameObject.name}: привязано к стене!");
    }

    // Лестница → к сетке
    private void SnapToGrid()
    {
        Vector3 pos = transform.position;
        pos.x = Mathf.Round(pos.x / gridSize) * gridSize;
        pos.z = Mathf.Round(pos.z / gridSize) * gridSize;
        transform.position = pos;
        HighlightGreen();
        Debug.Log($"{gameObject.name}: привязана к сетке!");
    }

    private void HighlightGreen()
    {
        if (objectRenderer != null && greenMaterial != null)
            objectRenderer.material = greenMaterial;
    }

    private void HighlightRed()
    {
        if (objectRenderer != null && redMaterial != null)
            objectRenderer.material = redMaterial;
    }
}