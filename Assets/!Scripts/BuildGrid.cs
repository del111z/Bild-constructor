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
        // RebuildGrid();
    }

}


