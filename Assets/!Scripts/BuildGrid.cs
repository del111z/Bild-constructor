using UnityEngine;

[ExecuteAlways] // Позволяет видеть сетку прямо в окне сцены редактора Unity

public class BuildGrid : MonoBehaviour
{
    public Transform buildPlane;

    public float gridStep = 0.2f; 
    public float areaSizeInMeters = 50f;
    public Color gridColor = new Color(1f, 1f, 1f, 0.5f);
    public float yOffset = 0.01f;
    public bool isGridVisible = true; // сетка видна всегда
    private Material lineMaterial;

    // Метод, с помощью которого BuildingManager будет включать и выключать сетку
    public void SetGridActive(bool active)
    {
        isGridVisible = active; 
    }

    private void CreateLineMaterial()
    {
       if (!lineMaterial)
       {
            Shader shader = Shader.Find("Hidden/Internal-Colored"); 

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            lineMaterial = new Material(shader) 
            {
                hideFlags = HideFlags.HideAndDontSave 
            };
            lineMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            lineMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            lineMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            lineMaterial.SetInt("_ZWrite", 0);

        }
    }

    // Системный метод Unity, срабатывающий каждый кадр сразу после рендера камеры
    private void OnRenderObject()
    {
        if (!isGridVisible) return;

        if (buildPlane == null)
        {
            GameObject planeObj = GameObject.Find("Plane");
            if (planeObj != null)
            {
                buildPlane = planeObj.transform;
            }
        }

        CreateLineMaterial();
        lineMaterial.SetPass(0);

        GL.PushMatrix();

        if (buildPlane != null)
        {
            GL.MultMatrix(buildPlane.localToWorldMatrix); 
        }
        else
        {
            GL.MultMatrix(transform.localToWorldMatrix);
        }

        float minX = -5f;
        float maxX = 5f;
        float minZ = -5f;
        float maxZ = 5f;

        float scaleX;
        float scaleZ;

        if (buildPlane != null)
        {
            scaleX = buildPlane.lossyScale.x;
            scaleZ = buildPlane.lossyScale.z;
        }
        else
        {
            scaleX = 1f;
            scaleZ = 1f;
        }

        float stepX;
        float stepZ;

        if (scaleX > 0f)
        {
            stepX = gridStep / scaleX;
        }
        else
        {
            stepX = gridStep; 
        }

        if (scaleZ > 0f)
        {
            stepZ = gridStep / scaleZ;
        }
        else
        {
            stepZ = gridStep; 
        }

        GL.Begin(GL.LINES);
        GL.Color(gridColor);


        for (float x = minX; x <= maxX + 0.0001f; x += stepX)
        {
            GL.Vertex3(x, yOffset, minZ);
            GL.Vertex3(x, yOffset, maxZ);
        }

        for (float z = minZ; z <= maxZ + 0.0001f; z += stepZ)
        {
            GL.Vertex3(minX, yOffset, z);
            GL.Vertex3(maxX, yOffset, z);
        }

        GL.End();
        GL.PopMatrix();
    }

    private void OnDestroy()
    {
        if (lineMaterial)
        {
            DestroyImmediate(lineMaterial);
        }
    }
}
