
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class VRHandRay : MonoBehaviour
{
    public enum HandSide
    {
        Left, Right
    }

    [Header("Hand Side")]
    public HandSide handSide = HandSide.Right;

    [Header("Ray Settings")]
    public float rayStartWidth = 0.01f;
    public float rayEndWidth = 0.005f;
    public Color rayColor = new Color(0.2f, 0.8f, 1.0f, 0.8f);

    [Tooltip("Наклон луча вокруг локальной оси X контроллера. Отрицательный — вперёд/вниз от рукоятки.")]
    public float rayPitchDegrees = -60f;

    [Tooltip("Поворот луча вокруг локальной оси Y контроллера.")]
    public float rayYawDegrees = 0f;

    private XRRayInteractor _rayInteractor;
    private XRInteractorLineVisual _lineVisual;
    private LineRenderer _lineRenderer;
    private Transform _rayOrigin;

    private void Start()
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

        XRNode node = (handSide == HandSide.Right) ? XRNode.RightHand : XRNode.LeftHand;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);

        if (device.isValid)
        {
            if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position))
            {
                transform.localPosition = position;
            }

            if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
            {
                transform.localRotation = rotation;
            }

            ApplyRayTilt();
            SetRayActive(true);
        }
        else
        {
            SetRayActive(false);
        }
    }

    public void SetRayActive(bool visible)
    {
        if (_rayInteractor != null)
        {
            _rayInteractor.enabled = visible;
        }

        if (_lineVisual != null)
        {
            _lineVisual.enabled = visible;
        }

        if (_lineRenderer != null)
        {
            _lineRenderer.enabled = visible;
        }
    }

    public void SetLineLength(float length)
    {
        if (_lineVisual == null)
        {
            return;
        }

        _lineVisual.overrideInteractorLineLength = true;
        _lineVisual.lineLength = length;
    }

    public void ClearLineLength()
    {
        if (_lineVisual != null)
        {
            _lineVisual.overrideInteractorLineLength = false;
        }
    }

    public void SetRayTilt(float pitchDegrees, float yawDegrees = 0f)
    {
        rayPitchDegrees = pitchDegrees;
        rayYawDegrees = yawDegrees;
        ApplyRayTilt();
    }

    public Ray GetPointerRay()
    {
        Transform origin = _rayOrigin != null ? _rayOrigin : transform;
        return new Ray(origin.position, origin.forward);
    }

    private void SetupRayInteractor()
    {
        _rayInteractor = GetComponent<XRRayInteractor>();

        if (_rayInteractor == null)
        {
            _rayInteractor = gameObject.AddComponent<XRRayInteractor>();
        }

        _rayInteractor.maxRaycastDistance = 20.0f;
        SetupRayOrigin();
    }

    private void SetupRayOrigin()
    {
        _rayOrigin = transform.Find("RayOrigin");

        if (_rayOrigin == null)
        {
            GameObject originObject = new GameObject("RayOrigin");
            _rayOrigin = originObject.transform;
            _rayOrigin.SetParent(transform, false);
        }

        _rayInteractor.rayOriginTransform = _rayOrigin;
        ApplyRayTilt();
    }

    private void ApplyRayTilt()
    {
        if (_rayOrigin == null)
        {
            return;
        }

        _rayOrigin.localRotation = Quaternion.Euler(rayPitchDegrees, rayYawDegrees, 0f);
        _rayOrigin.localPosition = Vector3.zero;
    }

    private void SetupVisualLine()
    {
        _lineVisual = GetComponent<XRInteractorLineVisual>();

        if (_lineVisual == null)
        {
            _lineVisual = gameObject.AddComponent<XRInteractorLineVisual>();
        }

        _lineRenderer = GetComponent<LineRenderer>();

        if (_lineRenderer != null)
        {
            _lineRenderer.startWidth = rayStartWidth;
            _lineRenderer.endWidth = rayEndWidth;

            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");

            if (unlitShader == null)
            {
                unlitShader = Shader.Find("Sprites/Default");
            }

            Material rayMaterial = new Material(unlitShader);
            rayMaterial.color = rayColor;

            _lineRenderer.material = rayMaterial;
            _lineRenderer.startColor = rayColor;
            _lineRenderer.endColor = new Color(rayColor.r, rayColor.g, rayColor.b, 0.1f);
        }
    }
}
