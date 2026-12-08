using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

/// <summary>
/// Менеджер ввода: автоматически переключает режим между Desktop и VR
/// в зависимости от активности устройств ввода.
/// </summary>
public class InputManager : MonoBehaviour
{
    public static InputManager Instance { get; private set; }

    public enum InputMode
    {
        Desktop,
        VR,
    }

    [Header("Пороги ввода")]
    [Tooltip("Порог движения мыши для переключения в Desktop.")]
    public float mouseThreshold = 0.5f;

    [Tooltip("Порог движения VR-контроллера (м) для отсечения дрейфа.")]
    public float vrMovementThreshold = 0.05f;

    [Tooltip("Мёртвая зона стика.")]
    public float stickDeadzone = 0.15f;

    private InputMode _currentMode = InputMode.Desktop;

    private MouseLook _mouseLook;
    private Behaviour _cameraTrackedPoseDriver;
    private VRHandRay _rightHandRay;
    private VRHandRay _leftHandRay;

    private Vector3 _prevLeftPosition;
    private Vector3 _prevRightPosition;
    private bool _isLeftPositionInitialized;
    private bool _isRightPositionInitialized;

    // ---------- жизненный цикл ----------

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        ApplyMode(_currentMode, true);
    }

    private void Update()
    {
        if (HasVRInput())
        {
            SetVRMode();
            return;
        }

        if (HasDesktopInput())
        {
            SetDesktopMode();
        }
    }

    // ---------- определение ввода ----------

    private bool HasDesktopInput()
    {
        if (Mouse.current != null)
        {
            if (Mouse.current.delta.ReadValue().sqrMagnitude > mouseThreshold * mouseThreshold)
            {
                return true;
            }

            if (Mouse.current.leftButton.wasPressedThisFrame
                || Mouse.current.rightButton.wasPressedThisFrame)
            {
                return true;
            }
        }

        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed
                || Keyboard.current.sKey.isPressed
                || Keyboard.current.aKey.isPressed
                || Keyboard.current.dKey.isPressed
                || Keyboard.current.spaceKey.isPressed
                || Keyboard.current.leftShiftKey.isPressed)
            {
                return true;
            }
        }

        return false;
    }

    private bool HasVRInput()
    {
        return CheckNodeVRInput(XRNode.RightHand, ref _prevRightPosition, ref _isRightPositionInitialized)
            || CheckNodeVRInput(XRNode.LeftHand, ref _prevLeftPosition, ref _isLeftPositionInitialized);
    }

    private bool CheckNodeVRInput(XRNode node, ref Vector3 previousPosition, ref bool isInitialized)
    {
        UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid)
        {
            return false;
        }

        if (device.TryGetFeatureValue(CommonUsages.primaryButton, out bool isPrimaryPressed) && isPrimaryPressed)
        {
            return true;
        }

        if (device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool isSecondaryPressed) && isSecondaryPressed)
        {
            return true;
        }

        if (device.TryGetFeatureValue(CommonUsages.triggerButton, out bool isTriggerPressed) && isTriggerPressed)
        {
            return true;
        }

        if (device.TryGetFeatureValue(CommonUsages.gripButton, out bool isGripPressed) && isGripPressed)
        {
            return true;
        }

        if (device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)
            && stick.sqrMagnitude > stickDeadzone * stickDeadzone)
        {
            return true;
        }

        if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 currentPosition))
        {
            if (isInitialized)
            {
                if (Vector3.Distance(currentPosition, previousPosition) > vrMovementThreshold)
                {
                    previousPosition = currentPosition;
                    return true;
                }
            }

            previousPosition = currentPosition;
            isInitialized = true;
        }

        return false;
    }

    // ---------- переключение режимов ----------

    /// <summary>Переключает на Desktop-режим, если сейчас активен VR.</summary>
    public void SetDesktopMode()
    {
        if (_currentMode == InputMode.Desktop)
        {
            return;
        }

        _currentMode = InputMode.Desktop;
        ApplyMode(_currentMode);
        Debug.Log("[InputManager] Switched to Desktop Mode");
    }

    /// <summary>Переключает на VR-режим, если сейчас активен Desktop.</summary>
    public void SetVRMode()
    {
        if (_currentMode == InputMode.VR)
        {
            return;
        }

        _currentMode = InputMode.VR;
        ApplyMode(_currentMode);
        Debug.Log("[InputManager] Switched to VR Mode");
    }

    private void ApplyMode(InputMode mode, bool force = false)
    {
        bool isVR = mode == InputMode.VR;

        if (_mouseLook != null)
        {
            _mouseLook.enabled = !isVR;
        }

        if (_cameraTrackedPoseDriver != null)
        {
            _cameraTrackedPoseDriver.enabled = isVR;
        }

        if (_rightHandRay != null)
        {
            _rightHandRay.SetRayActive(isVR);
        }

        if (_leftHandRay != null)
        {
            _leftHandRay.SetRayActive(isVR);
        }

        if (!isVR)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    /// <summary>true - сейчас активен VR-режим.</summary>
    public bool IsVRMode()
    {
        return _currentMode == InputMode.VR;
    }
}