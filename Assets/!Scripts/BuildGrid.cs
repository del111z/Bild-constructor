using UnityEngine;

public class BuildGrid : MonoBehaviour
{
    public Transform buildPlane; 
    public float gridStep = 0.2f; 
    public Color gridColor = new Color(1f, 1f, 1f, 0.5f); 
    public float yOffset = 0.01f; 
    public bool isGridVisible = true;

    private Mesh gridMesh;
    private Material gridMaterial;

    void OnEnable()
    {
        // Создаем материал для линий
        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        gridMaterial = new Material(shader);
        gridMaterial.hideFlags = HideFlags.HideAndDontSave;
        gridMaterial.color = gridColor;

        // Создаем пустой меш, который будем заполнять линиями
        gridMesh = new Mesh();
        gridMesh.name = "Procedural Grid";
        gridMesh.hideFlags = HideFlags.HideAndDontSave;

        // Сразу строим сетку
        RebuildGrid();
    }

    // Метод, с помощью которого BuildingManager будет включать и выключать сетку
    public void SetGridActive(bool active)
    {
        isGridVisible = active;
    }


    void Update()
    {
        // Рисуем сетку каждый кадр, если она включена и плоскость назначена
        if (isGridVisible && buildPlane != null && gridMesh != null)
        {
            // Берем матрицу плоскости (позиция, поворот, масштаб)
            Matrix4x4 matrix = buildPlane.localToWorldMatrix;

            // Немного приподнимаем сетку над плоскостью, чтобы не было мерцания (Z-fighting)
            matrix = Matrix4x4.Translate(new Vector3(0, yOffset, 0)) * matrix;

            // Рисуем меш. Этот метод корректно работает в VR!
            Graphics.DrawMesh(gridMesh, matrix, gridMaterial, 0);
        }
    }

    // Метод для перестроения сетки (если вы поменяете размер плоскости или шаг)
    public void RebuildGrid()
    {
        if (buildPlane == null) return;

        // Стандартный Plane в Unity имеет размер 10x10 метров.
        // Умножаем на масштаб (Scale), чтобы получить реальный размер.
        float width = 10f * buildPlane.lossyScale.x;
        float depth = 10f * buildPlane.lossyScale.z;

        float halfWidth = width / 2f;
        float halfDepth = depth / 2f;

        // Считаем, сколько линий поместится
        int linesX = Mathf.FloorToInt(width / gridStep) + 1;
        int linesZ = Mathf.FloorToInt(depth / gridStep) + 1;

        // Каждая линия — это 2 вершины (начало и конец)
        Vector3[] vertices = new Vector3[linesX * 2 + linesZ * 2];
        int[] indices = new int[vertices.Length];
        int v = 0;

        // Линии вдоль оси X
        for (int i = 0; i < linesX; i++)
        {
            float x = -halfWidth + i * gridStep;
            vertices[v] = new Vector3(x, 0, -halfDepth);
            vertices[v + 1] = new Vector3(x, 0, halfDepth);
            indices[v] = v;
            indices[v + 1] = v + 1;
            v += 2;
        }

        // Линии вдоль оси Z
        for (int i = 0; i < linesZ; i++)
        {
            float z = -halfDepth + i * gridStep;
            vertices[v] = new Vector3(-halfWidth, 0, z);
            vertices[v + 1] = new Vector3(halfWidth, 0, z);
            indices[v] = v;
            indices[v + 1] = v + 1;
            v += 2;
        }

        // Записываем данные в меш
        gridMesh.Clear();
        gridMesh.vertices = vertices;
        gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        gridMesh.RecalculateBounds();
    }

    void OnDisable()
    {
        // Убираем за собой память, чтобы не было утечек
        if (gridMesh != null) DestroyImmediate(gridMesh);
        if (gridMaterial != null) DestroyImmediate(gridMaterial);
    }

}


