using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

public class InputManager : MonoBehaviour
{
    public static InputManager Instance { get; private set; }

    public enum InputMode { Desktop, VR }

    private InputMode currentMode = InputMode.Desktop;

    private MouseLook mouseLook;

    private Behaviour cameraTrackedPoseDriver;

    private VRHandRay rightHandRay;

    private VRHandRay leftHandRay;

    private float mouseThreshold = 0.5f;
    private float vrMovementThreshold = 0.05f; // 5 см для отсечения дрейфа
    private float stickDeadzone = 0.15f;

    private Vector3 prevLeftPos, prevRightPos;
    private bool leftPosInit, rightPosInit;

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
        // раньше эта ссылка нигде не назначалась, и MouseLook никогда не выключался в VR
        if (mouseLook == null) mouseLook = FindFirstObjectByType<MouseLook>();
        ApplyMode(currentMode, force: true);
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

    private bool HasDesktopInput()
    {
    
        if (Mouse.current != null)
        {
            if (Mouse.current.delta.ReadValue().sqrMagnitude > mouseThreshold * mouseThreshold)
                return true;

            if (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)
                return true;
        }
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.sKey.isPressed ||
                Keyboard.current.aKey.isPressed || Keyboard.current.dKey.isPressed ||
                Keyboard.current.spaceKey.isPressed || Keyboard.current.leftShiftKey.isPressed)
            {
                return true;
            }
        }

        return false;
    }

    private bool HasVRInput()
    {
        return CheckNodeVRInput(XRNode.RightHand, ref prevRightPos, ref rightPosInit) ||
               CheckNodeVRInput(XRNode.LeftHand, ref prevLeftPos, ref leftPosInit);
    }

    private bool CheckNodeVRInput(XRNode node, ref Vector3 prevPos, ref bool initialized)
    {
        UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid) return false;
        if (device.TryGetFeatureValue(CommonUsages.primaryButton, out bool b1) && b1) return true;
        if (device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool b2) && b2) return true;
        if (device.TryGetFeatureValue(CommonUsages.triggerButton, out bool trig) && trig) return true;
        if (device.TryGetFeatureValue(CommonUsages.gripButton, out bool grip) && grip) return true;

        if (device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick) && stick.sqrMagnitude > stickDeadzone * stickDeadzone)
            return true;
        if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 currentPos))
        {
            if (initialized)
            {
                if (Vector3.Distance(currentPos, prevPos) > vrMovementThreshold)
                {
                    prevPos = currentPos;
                    return true;
                }
            }
            prevPos = currentPos;
            initialized = true;
        }

        return false;
    }

    public void SetDesktopMode()
    {
        if (currentMode == InputMode.Desktop) return;
        currentMode = InputMode.Desktop;
        ApplyMode(currentMode);
        Debug.Log("[InputManager] Switched to Desktop Mode");
    }

    public void SetVRMode()
    {
        if (currentMode == InputMode.VR) return;
        currentMode = InputMode.VR;
        ApplyMode(currentMode);
        Debug.Log("[InputManager] Switched to VR Mode");
    }

    private void ApplyMode(InputMode mode, bool force = false)
    {
        bool isVR = (mode == InputMode.VR);
        if (mouseLook != null) mouseLook.enabled = !isVR;
        if (cameraTrackedPoseDriver != null) cameraTrackedPoseDriver.enabled = isVR;

        if (rightHandRay != null) rightHandRay.SetRayActive(isVR);
        if (leftHandRay != null) leftHandRay.SetRayActive(isVR);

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

    public bool IsVRMode() => currentMode == InputMode.VR;
}