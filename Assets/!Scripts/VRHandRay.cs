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
    [Tooltip("Показывать ли луч и интерактить им. Для правой руки — true, для левой — false.")]
    public bool enableRay = true;

    [Header("Ray Settings")]
    public float rayStartWidth = 0.01f;
    public float rayEndWidth = 0.005f;
    public Color rayColor = new Color(0.2f, 0.8f, 1.0f, 0.8f);//��������
    [Tooltip("Наклон луча вокруг локальной оси X контроллера. Отрицательный — вперёд/вниз от рукоятки.")]
    public float rayPitchDegrees = -60f;
    [Tooltip("Поворот луча вокруг локальной оси Y контроллера.")]
    public float rayYawDegrees = 0f;

    private XRRayInteractor rayInteractor;
    private XRInteractorLineVisual lineVisual;
    private LineRenderer lineRenderer;
    private Transform rayOrigin;
    
    private void Start()
    {
        if (handSide == Handside.Left) enableRay = false;
        SetupRayInteractor();
        SetupVisualLine();
        SetRayActive(enableRay);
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

        bool tracked = false;
        if (device.isValid)
        {
            if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position))
            {
                transform.localPosition = position;
                tracked = true;
            }
            if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
            {
                transform.localRotation = rotation;
            }
        }

        // Fallback через XRNodeState, если CommonUsages.devicePosition не сработал
        if (!tracked)
        {
            var states = new System.Collections.Generic.List<XRNodeState>();
            InputTracking.GetNodeStates(states);
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].nodeType == node)
                {
                    if (states[i].TryGetPosition(out Vector3 p))
                    {
                        transform.localPosition = p;
                        states[i].TryGetRotation(out Quaternion q);
                        transform.localRotation = q;
                        tracked = true;
                        break;
                    }
                }
            }
        }

        if (tracked || device.isValid)
        {
            ApplyRayTilt();
            SetRayActive(enableRay);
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

    public void SetLineLength(float length)
    {
        if (lineVisual == null) return;
        lineVisual.overrideInteractorLineLength = true;
        lineVisual.lineLength = length;
    }

    public void ClearLineLength()
    {
        if (lineVisual != null) lineVisual.overrideInteractorLineLength = false;
    }



    public void SetRayTilt(float pitchDegrees, float yawDegrees = 0f)
    {
        rayPitchDegrees = pitchDegrees;
        rayYawDegrees = yawDegrees;
        ApplyRayTilt();
    }

    public Ray GetPointerRay()
    {
        Transform origin = rayOrigin != null ? rayOrigin : transform;
        return new Ray(origin.position, origin.forward);
    }

    private void SetupRayInteractor()
    {
        rayInteractor = GetComponent<XRRayInteractor>();
        if (rayInteractor == null) rayInteractor = gameObject.AddComponent<XRRayInteractor>();
        rayInteractor.maxRaycastDistance = 20.0f;
        SetupRayOrigin();
    }

    private void SetupRayOrigin()
    {
        rayOrigin = transform.Find("RayOrigin");
        if (rayOrigin == null)
        {
            GameObject originObject = new GameObject("RayOrigin");
            rayOrigin = originObject.transform;
            rayOrigin.SetParent(transform, false);
        }
        rayInteractor.rayOriginTransform = rayOrigin;
        ApplyRayTilt();
    }

    private void ApplyRayTilt()
    {
        if (rayOrigin == null) return;
        rayOrigin.localRotation = Quaternion.Euler(rayPitchDegrees, rayYawDegrees, 0f);
        rayOrigin.localPosition = Vector3.zero;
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
