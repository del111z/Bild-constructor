using UnityEngine;
[ExecuteAlways]

public class BuildGrid : MonoBehaviour
{
    public Transform buildPlane; 
    public float gridStep = 0.04f; 
    public Color gridColor = new Color(1f, 1f, 1f, 0.5f); 
    public float yOffset = 0.01f; 
    public bool isGridVisible = true;

    [Header("Оптимизация отрисовки")]
    [Tooltip("Радиус отрисовки сетки вокруг игрока (в метрах)")]
    public float viewRadius = 1f;



    private Mesh gridMesh;
    private Material gridMaterial;
    private Vector3 lastGridCenter;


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

        // Принудительно перестраиваем при запуске
        lastGridCenter = new Vector3(9999, 9999, 9999);
    }

    // Метод, с помощью которого BuildingManager будет включать и выключать сетку
    public void SetGridActive(bool active)
    {
        isGridVisible = active;
    }


    void Update()
    {
        if (!isGridVisible || buildPlane == null || gridMesh == null) return;

        // 1. Находим позицию игрока (или камеры)
        Vector3 playerPos = Vector3.zero;
        if (Camera.main != null) playerPos = Camera.main.transform.position;

        // 2. Привязываем центр сетки к шагу (чтобы линии не "дрожали")
        float snappedX = Mathf.Round(playerPos.x / gridStep) * gridStep;
        float snappedZ = Mathf.Round(playerPos.z / gridStep) * gridStep;
        Vector3 currentGridCenter = new Vector3(snappedX, playerPos.y, snappedZ);

        // 3. Перестраиваем сетку, если игрок отошел или если это первый запуск
        if (Vector3.Distance(currentGridCenter, lastGridCenter) > 1f)
        {
            RebuildGridAround(currentGridCenter);
            lastGridCenter = currentGridCenter;
        }

        // Рисуем сетку каждый кадр, если она включена и плоскость назначена
        // Берем матрицу плоскости (позиция, поворот, масштаб)
        Matrix4x4 matrix = buildPlane.localToWorldMatrix;
        // Немного приподнимаем сетку над плоскостью, чтобы не было мерцания (Z-fighting)
        matrix = Matrix4x4.Translate(new Vector3(0, yOffset, 0)) * matrix;
        // Рисуем меш. Этот метод корректно работает в VR!
        Graphics.DrawMesh(gridMesh, matrix, gridMaterial, 0);  
    }

    // Метод для перестроения сетки (если вы поменяете размер плоскости или шаг)
    public void RebuildGridAround(Vector3 center)
    {
        if (buildPlane == null) return;

        // Переводим мировые координаты центра в локальные координаты плоскости
        Vector3 localCenter = buildPlane.InverseTransformPoint(center);
        // Границы плоскости (жестко от -5 до 5)
        float planeMinX = -5f;
        float planeMaxX = 5f;
        float planeMinZ = -5f;
        float planeMaxZ = 5f;

        // Радиус вокруг игрока
        float minX = localCenter.x - viewRadius;
        float maxX = localCenter.x + viewRadius;
        float minZ = localCenter.z - viewRadius;
        float maxZ = localCenter.z + viewRadius;

        // ОБРЕЗАЕМ по границам плоскости (чтобы не вылезало за Plane)
        minX = Mathf.Max(minX, planeMinX);
        maxX = Mathf.Min(maxX, planeMaxX);
        minZ = Mathf.Max(minZ, planeMinZ);
        maxZ = Mathf.Min(maxZ, planeMaxZ);

        // Выравниваем по шагу сетки
        minX = Mathf.Floor(minX / gridStep) * gridStep;
        maxX = Mathf.Ceil(maxX / gridStep) * gridStep;
        minZ = Mathf.Floor(minZ / gridStep) * gridStep;
        maxZ = Mathf.Ceil(maxZ / gridStep) * gridStep;

        // Если игрок за пределами плоскости — ничего не рисуем
        if (minX >= maxX || minZ >= maxZ)
        {
            gridMesh.Clear();
            return;
        }

        // Считаем, сколько линий поместится
        int linesX = Mathf.FloorToInt((maxX - minX) / gridStep) + 1;
        int linesZ = Mathf.FloorToInt((maxZ - minZ) / gridStep) + 1;

        // Каждая линия — это 2 вершины (начало и конец)
        Vector3[] vertices = new Vector3[linesX * 2 + linesZ * 2];
        int[] indices = new int[vertices.Length];
        int v = 0;

        // Линии вдоль оси X
        for (int i = 0; i < linesX; i++)
        {
            float x = minX + i * gridStep;
            vertices[v] = new Vector3(x, 0, minZ);
            vertices[v + 1] = new Vector3(x, 0, maxZ);
            indices[v] = v;
            indices[v + 1] = v + 1;
            v += 2;
        }

        // Линии вдоль оси Z
        for (int i = 0; i < linesZ; i++)
        {
            float z = minZ + i * gridStep;
            vertices[v] = new Vector3(minX, 0, z);
            vertices[v + 1] = new Vector3(maxX, 0, z);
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


