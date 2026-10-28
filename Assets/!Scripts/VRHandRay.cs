using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using CommonUsages = UnityEngine.XR.CommonUsages;

public class VRHandRay : MonoBehaviour
{
    public enum Handside { Left, Right }

    [Header("Hand Side")]
    public Handside handSide = Handside.Right;

    [Header("Ray Settings")]
    public float rayStartWidth = 0.01f;
    public float rayEndWidth = 0.005f;
    public Color rayColor = new Color(0.2f, 0.8f, 1.0f, 0.8f);
    [Tooltip("Наклон луча вокруг локальной оси X контроллера. Если луч проходит ниже меню, уменьшите наклон по модулю.")]
    public float rayPitchDegrees = -60f;
    [Tooltip("Поворот луча вокруг локальной оси Y контроллера.")]
    public float rayYawDegrees = 0f;
    [Tooltip("Длина луча")]
    public float maxDistance = 20.0f;

    private XRRayInteractor rayInteractor;
    private XRInteractorLineVisual lineVisual;
    private LineRenderer lineRenderer;
    private Transform rayOrigin;
    private bool wasTriggerPressed;
    private readonly List<RaycastResult> uiResults = new List<RaycastResult>(16);

    private void Start()
    {
        // Левый луч не используется: оставляем кнопку X доступной для меню,
        // но не создаём для левой руки ни интерактор, ни визуальную линию.
        if (handSide == Handside.Left)
        {
            SetRayActive(false);
            return;
        }

        SetupRayInteractor();
        SetupVisualLine();
    }

    private void Update()
    {
        if (handSide == Handside.Left)
        {
            SetRayActive(false);
            wasTriggerPressed = false;
            return;
        }

        if (InputManager.Instance != null && !InputManager.Instance.IsVRMode())
        {
            SetRayActive(false);
            wasTriggerPressed = false;
            return;
        }

        XRNode node = handSide == Handside.Right ? XRNode.RightHand : XRNode.LeftHand;
        UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);

        if (!device.isValid)
        {
            SetRayActive(false);
            wasTriggerPressed = false;
            return;
        }

        if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position))
            transform.localPosition = position;
        if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
            transform.localRotation = rotation;

        ApplyRayTilt();
        SetRayActive(true);

        bool triggerPressed = IsTriggerPressed(device);
        if (triggerPressed && !wasTriggerPressed)
            TryClickWorldSpaceUI(GetPointerRay());
        wasTriggerPressed = triggerPressed;
    }

    public void SetRayActive(bool visible)
    {
        // Защита от случайного повторного включения левого луча через InputManager.
        visible = visible && handSide == Handside.Right;
        if (rayInteractor != null) rayInteractor.enabled = visible;
        if (lineVisual != null) lineVisual.enabled = visible;
        if (lineRenderer != null) lineRenderer.enabled = visible;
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

    private static bool IsTriggerPressed(UnityEngine.XR.InputDevice device)
    {
        bool digitalPressed = device.TryGetFeatureValue(CommonUsages.triggerButton, out bool digital) && digital;
        bool analogPressed = device.TryGetFeatureValue(CommonUsages.trigger, out float analog) && analog >= 0.75f;
        return digitalPressed || analogPressed;
    }

    private void SetupRayInteractor()
    {
        rayInteractor = GetComponent<XRRayInteractor>();
        if (rayInteractor == null) rayInteractor = gameObject.AddComponent<XRRayInteractor>();
        rayInteractor.maxRaycastDistance = maxDistance;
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
        // XRInteractorLineVisual должен видеть LineRenderer уже при создании.
        lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer == null) lineRenderer = gameObject.AddComponent<LineRenderer>();

        lineVisual = GetComponent<XRInteractorLineVisual>();
        if (lineVisual == null) lineVisual = gameObject.AddComponent<XRInteractorLineVisual>();

        lineRenderer.startWidth = rayStartWidth;
        lineRenderer.endWidth = rayEndWidth;

        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
        if (unlitShader != null)
        {
            Material rayMaterial = new Material(unlitShader);
            rayMaterial.color = rayColor;
            lineRenderer.material = rayMaterial;
        }

        lineRenderer.startColor = rayColor;
        lineRenderer.endColor = new Color(rayColor.r, rayColor.g, rayColor.b, 0.1f);
    }

    private void TryClickWorldSpaceUI(Ray pointerRay)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null) return;

        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
        Button nearestButton = null;
        float nearestDistance = maxDistance;

        foreach (Canvas canvas in canvases)
        {
            if (canvas == null || !canvas.isActiveAndEnabled || !canvas.gameObject.activeInHierarchy)
                continue;
            if (canvas.renderMode != RenderMode.WorldSpace)
                continue;

            Plane canvasPlane = new Plane(canvas.transform.forward, canvas.transform.position);
            if (!canvasPlane.Raycast(pointerRay, out float distance) || distance < 0f || distance >= nearestDistance)
                continue;

            Camera uiCamera = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
            if (uiCamera == null) continue;

            GraphicRaycaster graphicRaycaster = canvas.GetComponent<GraphicRaycaster>();
            if (graphicRaycaster == null)
                graphicRaycaster = canvas.gameObject.AddComponent<GraphicRaycaster>();

            Vector3 worldHitPoint = pointerRay.GetPoint(distance);
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(uiCamera, worldHitPoint);
            PointerEventData pointerData = new PointerEventData(eventSystem) { position = screenPoint };

            uiResults.Clear();
            graphicRaycaster.Raycast(pointerData, uiResults);

            foreach (RaycastResult result in uiResults)
            {
                Button button = result.gameObject.GetComponentInParent<Button>();
                if (button == null || !button.isActiveAndEnabled || !button.interactable)
                    continue;

                nearestButton = button;
                nearestDistance = distance;
                break;
            }
        }

        if (nearestButton != null)
        {
            Debug.Log($"[VRHandRay] Trigger clicked UI button: {nearestButton.name}");
            nearestButton.onClick.Invoke();
        }
    }
}
