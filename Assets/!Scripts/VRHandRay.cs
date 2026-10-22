using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class VRHandRay : MonoBehaviour
{
 public enum Handside
    {
        Left,Right
    }
    [Header("Hand Side")]
    public Handside handSide = Handside.Right;

    [Header("Ray Settings")]
    public float rayStartWidth = 0.01f;
    public float rayEndWidth = 0.005f;
    public Color rayColor = new Color(0.2f, 0.8f, 1.0f, 0.8f);//��������

    private XRRayInteractor rayInteractor;
    private XRInteractorLineVisual lineVisual;
    private LineRenderer lineRenderer;
    
    private void Start()//�����������
    {
        SetupRayInteractor();
        SetupVisualLine();
    }

    private void Update()
    {
        if (InputManager.Instance != null && !InputManager.Instance.IsVRMode())
        {
            SetRayActive(false);
            return;
        }

        XRNode node = (handSide == Handside.Right) ? XRNode.RightHand : XRNode.LeftHand;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);

        if (device.isValid)
        {
            if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position)) transform.localPosition = position;
            if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation)) transform.localRotation = rotation;
            SetRayActive(true);
        }
        else
        {
            SetRayActive(false);
        }
    }
    public void SetRayActive(bool visible)
    {
        if (rayInteractor != null) rayInteractor.enabled = visible;
        if (lineVisual != null) lineVisual.enabled = visible;
        if (lineRenderer != null) lineRenderer.enabled = visible;
    }

    private void SetupRayInteractor()
    {
        rayInteractor = GetComponent<XRRayInteractor>();
        if (rayInteractor == null) rayInteractor = gameObject.AddComponent<XRRayInteractor>();
        rayInteractor.maxRaycastDistance = 20.0f;
    }

    private void SetupVisualLine()
    {
        lineVisual = GetComponent<XRInteractorLineVisual>();//UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.
        if (lineVisual == null) lineVisual = gameObject.AddComponent<XRInteractorLineVisual>();
        lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer != null)
        {
            lineRenderer.startWidth = rayStartWidth;
            lineRenderer.endWidth = rayEndWidth;
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            Material rayMaterial = new Material(unlitShader);
            rayMaterial.color = rayColor;
            lineRenderer.material = rayMaterial;
            lineRenderer.startColor = rayColor;
            lineRenderer.endColor = new Color (rayColor.r, rayColor.g, rayColor.b, 0.1f);//�������� �� �����
        }
    }
    private void SetRayVisible(bool visible)
    {
        if (rayInteractor!=null) rayInteractor.enabled = visible;

        if (lineVisual!=null) lineVisual.enabled = visible;

        if (lineRenderer!=null) lineRenderer.enabled = visible;
    }
}
