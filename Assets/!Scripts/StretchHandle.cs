using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class StretchHandle : MonoBehaviour
{
    private GameObject parentBlock;
    private string stretchAxis;
    private bool isPositiveSide;

    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grabInteractable;

    private Vector3 initialHandlePos;
    private Vector3 initialBlockScale;
    private Vector3 initialBlockPos;

    private void Awake()
    {
        EnsureCollider();
        grabInteractable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
    }

    public void Setup(GameObject block, string axis, bool positive)
    {
        parentBlock = block;
        stretchAxis = axis;
        isPositiveSide = positive;

        if (grabInteractable != null)
        {
            grabInteractable.selectEntered.AddListener(OnGrabbed);
        }
    }

    private void EnsureCollider()
    {
        SphereCollider sphere = GetComponent<SphereCollider>();
        if (sphere == null) sphere = gameObject.AddComponent<SphereCollider>();
        sphere.radius = 0.1f;
        sphere.isTrigger = true;
        sphere.center = Vector3.zero;
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        initialHandlePos = transform.position;
        initialBlockScale = parentBlock.transform.localScale;
        initialBlockPos = parentBlock.transform.position;
    }

    private void Update()
    {
        if (grabInteractable != null && grabInteractable.isSelected && parentBlock != null)
        {
            UpdateBlockSize();
        }
    }

    private void UpdateBlockSize()
    {
        float delta = 0f;
        if (stretchAxis == "X") delta = transform.position.x - initialHandlePos.x;
        if (stretchAxis == "Y") delta = transform.position.y - initialHandlePos.y;
        if (stretchAxis == "Z") delta = transform.position.z - initialHandlePos.z;

        float actualDelta = isPositiveSide ? delta : -delta;

        Vector3 newScale = initialBlockScale;
        Vector3 newPos = initialBlockPos;

        if (stretchAxis == "X")
        {
            newScale.x = initialBlockScale.x + actualDelta;
            float shift = (newScale.x - initialBlockScale.x) / 2f;
            newPos.x = isPositiveSide ? initialBlockPos.x + shift : initialBlockPos.x - shift;
        }
        else if (stretchAxis == "Y")
        {
            newScale.y = initialBlockScale.y + actualDelta;
            float shift = (newScale.y - initialBlockScale.y) / 2f;
            newPos.y = isPositiveSide ? initialBlockPos.y + shift : initialBlockPos.y - shift;
        }
        else if (stretchAxis == "Z")
        {
            newScale.z = initialBlockScale.z + actualDelta;
            float shift = (newScale.z - initialBlockScale.z) / 2f;
            newPos.z = isPositiveSide ? initialBlockPos.z + shift : initialBlockPos.z - shift;
        }

        // Ограничения по ТЗ
        newScale.x = Mathf.Clamp(newScale.x, 0.3f, 10f);
        newScale.y = Mathf.Clamp(newScale.y, 0.3f, 10f);
        newScale.z = Mathf.Clamp(newScale.z, 0.3f, 10f);

        StretchingModels stretchScript = parentBlock.GetComponent<StretchingModels>();
        if (stretchScript != null)
        {
            stretchScript.ApplyStretch(newScale, newPos);
        }
    }
}