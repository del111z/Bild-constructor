using UnityEngine;

public class StretchHandle : MonoBehaviour
{
    private GameObject targetBlock;
    private string axis;
    private bool isPositive;

    private Vector3 startHandlePos;
    private Vector3 startScale;
    private Vector3 startPos;

    public void Setup(GameObject block, string stretchAxis, bool positive)
    {
        targetBlock = block;
        axis = stretchAxis;
        isPositive = positive;
    }

    void OnMouseDown()
    {

        startHandlePos = transform.position;
        startScale = targetBlock.transform.localScale;
        startPos = targetBlock.transform.position;
    }

    void OnMouseDrag()
    {
        if (targetBlock == null) return;

        float delta = 0f;
        if (axis == "X") delta = transform.position.x - startHandlePos.x;
        if (axis == "Y") delta = transform.position.y - startHandlePos.y;

        float actualDelta = isPositive ? delta : -delta;
        Vector3 newScale = startScale;
        Vector3 newPos = startPos;

        if (axis == "X")
        {
            newScale.x = startScale.x + actualDelta;
            float shift = (newScale.x - startScale.x) / 2f;
            newPos.x = isPositive ? startPos.x + shift : startPos.x - shift;
        }
        else if (axis == "Y")
        {
            newScale.y = startScale.y + actualDelta;
            float shift = (newScale.y - startScale.y) / 2f;
            newPos.y = isPositive ? startPos.y + shift : startPos.y - shift;
        }

        targetBlock.GetComponent<StretchingModels>().ApplyStretch(newScale, newPos);
    }
}