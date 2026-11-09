using UnityEngine;
[ExecuteAlways]

public class VerticalGrid : MonoBehaviour
{
    [Header("Настройки сетки")]
    public float gridStep = 0.2f;
    public Color gridColor = new Color(1f, 1f, 1f, 0.5f);

    [Tooltip("Сдвиг сетки от стены, чтобы не было мерцания (Z-fighting)")]
    public float offsetZ = 0.01f;

    [Header("Состояние")]
    [SerializeField] private bool isGridVisible = false;

    private Mesh gridMesh;
    private Material gridMaterial;

    void OnEnable()
    {
        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        gridMaterial = new Material(shader) { color = gridColor };
        gridMaterial.hideFlags = HideFlags.HideAndDontSave;

        gridMesh = new Mesh();
        gridMesh.name = "Vertical Grid";
        gridMesh.hideFlags = HideFlags.HideAndDontSave;

        RebuildGrid();
    }

    // Метод, с помощью которого BuildingManager будет включать и выключать сетку
    public void SetGridActive(bool active)
    {
        isGridVisible = active;

        // Если сетку включили, можно принудительно обновить её под текущие размеры стены
        if (active)
        {
            RebuildGrid();
        }
    }

    // Метод для перестроения сетки под размеры стены
    public void RebuildGrid()
    {
        if (gridMesh == null) return;

        // Пытаемся узнать размеры стены из коллайдера
        BoxCollider col = GetComponent<BoxCollider>();
        float width = 2f; // Значения по умолчанию, если нет коллайдера
        float height = 2.4f;
        Vector3 centerOffset = Vector3.zero;

        if (col != null)
        {
            // Берем размеры коллайдера (X — ширина, Y — высота)
            // Умножаем на масштаб, чтобы сетка тянулась вместе со стеной
            width = col.size.x * transform.localScale.x;
            height = col.size.y * transform.localScale.y;
            // Учитываем смещение коллайдера, если оно задано в инспекторе
            centerOffset = col.center;
        }

        float halfW = width / 2f;
        float halfH = height / 2f;

        // Считаем количество линий
        int linesX = Mathf.FloorToInt(width / gridStep) + 1;
        int linesY = Mathf.FloorToInt(height / gridStep) + 1;

        Vector3[] vertices = new Vector3[linesX * 2 + linesY * 2];
        int[] indices = new int[vertices.Length];
        int v = 0;

        // Линии вдоль высоты (вертикальные линии на стене)
        for (int i = 0; i < linesX; i++)
        {
            float x = -halfW + i * gridStep;
            vertices[v] = new Vector3(x, -halfH, 0);
            vertices[v + 1] = new Vector3(x, halfH, 0);
            indices[v] = v;
            indices[v + 1] = v + 1;
            v += 2;
        }

        // Линии вдоль ширины (горизонтальные линии на стене)
        for (int i = 0; i < linesY; i++)
        {
            float y = -halfH + i * gridStep;
            vertices[v] = new Vector3(-halfW, y, 0);
            vertices[v + 1] = new Vector3(halfW, y, 0);
            indices[v] = v;
            indices[v + 1] = v + 1;
            v += 2;
        }

        gridMesh.Clear();
        gridMesh.vertices = vertices;
        gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        gridMesh.RecalculateBounds();
    }

    void Update()
    {
        if (gridMesh != null && gridMaterial != null)
        {
            // Рисуем сетку в локальных координатах стены (чтобы она повторяла её поворот)
            Matrix4x4 matrix = transform.localToWorldMatrix * Matrix4x4.Translate(new Vector3(0, 0, offsetZ)); // попробуй с плюсом или минусом
            Graphics.DrawMesh(gridMesh, matrix, gridMaterial, 0);
        }
    }

    void OnDisable()
    {
        if (gridMesh != null) DestroyImmediate(gridMesh);
        if (gridMaterial != null) DestroyImmediate(gridMaterial);
    }
}
