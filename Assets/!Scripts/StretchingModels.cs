using UnityEngine;

public class StretchingModels : MonoBehaviour
{
    public float minScale = 0.3f;
    public float maxScale = 10f;

    public void ApplyStretch(Vector3 newScale, Vector3 newPosition)
    {
        newScale.x = Mathf.Clamp(newScale.x, minScale, maxScale);
        newScale.y = Mathf.Clamp(newScale.y, minScale, maxScale);

        transform.localScale = newScale;
        transform.position = newPosition;
    }
}