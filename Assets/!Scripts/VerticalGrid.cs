using System;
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

    private Vector3 lastScale;

    void Start()
    {
        lastScale = transform.localScale;
        RebuildGrid();
    }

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
        float width = 0.4f; 
        float depth = 0.4f;
        float height = 3.0f;
        Vector3 centerOffset = Vector3.zero;

        if (col != null)
        {
            width = col.size.x * transform.localScale.x;
            depth = col.size.z * transform.localScale.z;
            height = col.size.y * transform.localScale.y;
            centerOffset = col.center;
        }

        float halfW = width / 2f;
        float halfD = depth / 2f;
        // Вычисляем границы по Y относительно центра коллайдера, чтобы сетка точно покрывала его высоту
        float minY = centerOffset.y - (height / 2f);
        float maxY = centerOffset.y + (height / 2f);
        float centerX = centerOffset.x;
        float centerZ = centerOffset.z;

        // Считаем количество линий
        int linesX = Mathf.FloorToInt(width / gridStep) + 1;
        int linesD = Mathf.FloorToInt(depth / gridStep) + 1;
        int linesY = Mathf.FloorToInt(height / gridStep) + 1;

        // Считаем вершины для 4 сторон (две длинные стороны по width, две по depth)
        // Каждая сторона имеет вертикальные и горизонтальные линии
        int totalVertices = (linesX * 2 + linesY * 2) * 2 + (linesD * 2 + linesY * 2) * 2;

        Vector3[] vertices = new Vector3[totalVertices];
        int[] indices = new int[totalVertices];
        int v = 0;

        // Вспомогательный метод для добавления плоскости (стороны)
        System.Action<float, float, float, float, bool, float> addRectGrid = (minCoord, maxCoord, fixedCoord, sizeCoord, isZSide, offsetVal) =>
        {
            int lX = Mathf.FloorToInt(sizeCoord / gridStep) + 1;
            int lY = Mathf.FloorToInt(height / gridStep) + 1;

            // Вертикальные линии на стороне
            for (int i = 0; i < lX; i++)
            {
                float c = minCoord + (i * gridStep);
                if (c > maxCoord) c = maxCoord;

                Vector3 p1 = isZSide ? new Vector3(fixedCoord, minY, c) : new Vector3(c, minY, fixedCoord);
                Vector3 p2 = isZSide ? new Vector3(fixedCoord, maxY, c) : new Vector3(c, maxY, fixedCoord);

                // Добавляем небольшой отступ наружу (offsetZ), чтобы сетка не тонула в стене
                p1 += (isZSide ? new Vector3(offsetVal, 0, 0) : new Vector3(0, 0, offsetVal));
                p2 += (isZSide ? new Vector3(offsetVal, 0, 0) : new Vector3(0, 0, offsetVal));

                vertices[v] = p1;
                vertices[v + 1] = p2;
                indices[v] = v; indices[v + 1] = v + 1;
                v += 2;
            }

            // Горизонтальные линии на стороне
            for (int i = 0; i < lY; i++)
            {
                float y = minY + (i * gridStep);
                if (y > maxY) y = maxY;

                Vector3 p1 = isZSide ? new Vector3(fixedCoord, y, minCoord) : new Vector3(minCoord, y, fixedCoord);
                Vector3 p2 = isZSide ? new Vector3(fixedCoord, y, maxCoord) : new Vector3(maxCoord, y, fixedCoord);

                p1 += (isZSide ? new Vector3(offsetVal, 0, 0) : new Vector3(0, 0, offsetVal));
                p2 += (isZSide ? new Vector3(offsetVal, 0, 0) : new Vector3(0, 0, offsetVal));

                vertices[v] = p1;
                vertices[v + 1] = p2;
                indices[v] = v; indices[v + 1] = v + 1;
                v += 2;
            }
        };

        // Рисуем сетки на 4 гранях вокруг центра коллайдера:
        // 1. Передняя грань (+Z)
        addRectGrid(centerX - halfW, centerX + halfW, centerZ + halfD, width, false, offsetZ);
        // 2. Задняя грань (-Z)
        addRectGrid(centerX - halfW, centerX + halfW, centerZ - halfD, width, false, -offsetZ);
        // 3. Правый торец (+X)
        addRectGrid(centerZ - halfD, centerZ + halfD, centerX + halfW, depth, true, offsetZ);
        // 4. Левый торец (-X)
        addRectGrid(centerZ - halfD, centerZ + halfD, centerX - halfW, depth, true, -offsetZ);

        // Обрезаем массив вершин, если реальное количество оказалось меньше зарезервированного из-за округлений
        if (v < vertices.Length)
        {
            System.Array.Resize(ref vertices, v);
            System.Array.Resize(ref indices, v);
        }

        gridMesh.Clear();
        gridMesh.vertices = vertices;
        gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        gridMesh.RecalculateBounds();
    }

    void Update()
    {
        // Если масштаб стены изменился (её растянули), автоматически перестраиваем сетку!
        if (transform.localScale != lastScale)
        {
            lastScale = transform.localScale;
            RebuildGrid();
        }

        if (gridMesh != null && gridMaterial != null)
        {
            // Отрисовка без лишнего сдвига в матрице, так как вершины уже на поверхности
            Graphics.DrawMesh(gridMesh, transform.localToWorldMatrix, gridMaterial, 0);
        }
    }

    void OnDisable()
    {
        if (gridMesh != null) DestroyImmediate(gridMesh);
        if (gridMaterial != null) DestroyImmediate(gridMaterial);
    }
}
