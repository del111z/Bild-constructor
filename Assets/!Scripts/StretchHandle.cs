using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class StretchHandle : MonoBehaviour
{
    public GameObject targetBlock;
    public string stretchAxis = "X";
    public bool isPositiveSide = true;

    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grabInteractable;
    private Vector3 initialHandlePos;
    private Vector3 initialBlockScale;
    private Vector3 initialBlockPos;

    void Start()
    {
        grabInteractable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();

        if (grabInteractable != null)
        {

            grabInteractable.selectEntered.AddListener(OnGrabbed);
        }
    }

    void OnGrabbed(SelectEnterEventArgs args)
    {

        var interactor = args.interactorObject as UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor;
        if (interactor != null)
        {

            if (!interactor.transform.name.Contains("Right"))
            {
                return; 
            }
        }

        initialHandlePos = transform.position;
        initialBlockScale = targetBlock.transform.localScale;
        initialBlockPos = targetBlock.transform.position;
    }

    void Update()
    {
        if (grabInteractable != null && grabInteractable.isSelected)
        {
            UpdateWallSize();
        }
    }

    void UpdateWallSize()
    {
        float delta = 0f;
        if (stretchAxis == "X") delta = transform.position.x - initialHandlePos.x;
        if (stretchAxis == "Y") delta = transform.position.y - initialHandlePos.y;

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

        targetBlock.GetComponent<StretchingModels>().ApplyStretch(newScale, newPos);
    }
}