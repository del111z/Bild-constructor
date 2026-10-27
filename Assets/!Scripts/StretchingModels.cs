using UnityEngine;

public class StretchingModels : MonoBehaviour
{
    public GameObject handlePrefab; 
    public float minScale = 0.3f;
    public float maxScale = 10f;

    void Start()
    {
        if (handlePrefab == null) return;

        CreateHandle("X", true, new Vector3(0.5f, 0, 0));
        CreateHandle("X", false, new Vector3(-0.5f, 0, 0));
        CreateHandle("Y", true, new Vector3(0, 0.5f, 0));
        CreateHandle("Y", false, new Vector3(0, -0.5f, 0));
    }

    void CreateHandle(string axis, bool positive, Vector3 offset)
    {
        GameObject handle = Instantiate(handlePrefab, transform);
        handle.transform.localPosition = offset; 
        handle.transform.localScale = new Vector3(0.1f, 0.1f, 0.1f);  

        StretchHandle h = handle.GetComponent<StretchHandle>();
        if (h == null) h = handle.AddComponent<StretchHandle>();
        h.Setup(this.gameObject, axis, positive);
    }

    public void ApplyStretch(Vector3 newScale, Vector3 newPosition)
    {
        newScale.x = Mathf.Clamp(newScale.x, minScale, maxScale);
        newScale.y = Mathf.Clamp(newScale.y, minScale, maxScale);
        transform.localScale = newScale;
        transform.position = newPosition;
    }
}