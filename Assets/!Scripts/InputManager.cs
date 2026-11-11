using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

public class InputManager : MonoBehaviour
{
    public static InputManager Instance { get; private set; }

    [Header("Настройки режимов (AppMode)")]
    public AppModeManager modeManager;

    public enum InputMode { Desktop, VR }
    private InputMode currentMode = InputMode.Desktop;

    [Header("Ссылки на компоненты (назначаются автоматически, если не указаны)")]
    [SerializeField] private MouseLook mouseLook;
    [SerializeField] private Behaviour cameraTrackedPoseDriver;
    [SerializeField] private VRHandRay rightHandRay;
    [SerializeField] private VRHandRay leftHandRay;

    private bool wasSecondaryButtonPressed;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ResolveReferences();
    }

    private void Start()
    {
        ResolveReferences();
        currentMode = HasXRDevice() ? InputMode.VR : InputMode.Desktop;
        ApplyMode(currentMode, force: true);
    }

    private void Update()
    {
        // Наличие подключённого XR-устройства важнее того, двигаются ли сейчас руки.
        // Иначе луч выключался бы, когда контроллеры находятся в покое.
        if (HasXRDevice())
            SetVRMode();
        else
            SetDesktopMode();

        CheckModeToggleButton();
    }

    private void ResolveReferences()
    {
        if (mouseLook == null)
            mouseLook = FindFirstObjectByType<MouseLook>();

        VRHandRay[] rays = FindObjectsByType<VRHandRay>(FindObjectsSortMode.None);
        foreach (VRHandRay ray in rays)
        {
            if (ray == null) continue;
            if (ray.handSide == VRHandRay.Handside.Right && rightHandRay == null)
                rightHandRay = ray;
            else if (ray.handSide == VRHandRay.Handside.Left && leftHandRay == null)
                leftHandRay = ray;
        }

        if (cameraTrackedPoseDriver == null && Camera.main != null)
        {
            foreach (Behaviour behaviour in Camera.main.GetComponents<Behaviour>())
            {
                if (behaviour == null || behaviour == this) continue;
                if (behaviour.GetType().Name.Contains("TrackedPoseDriver"))
                {
                    cameraTrackedPoseDriver = behaviour;
                    break;
                }
            }
        }
    }

    private static bool HasXRDevice()
    {
        return InputDevices.GetDeviceAtXRNode(XRNode.Head).isValid ||
               InputDevices.GetDeviceAtXRNode(XRNode.RightHand).isValid ||
               InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).isValid;
    }

    private void CheckModeToggleButton()
    {
        UnityEngine.XR.InputDevice rightDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool secondaryPressed = rightDevice.isValid &&
                                rightDevice.TryGetFeatureValue(CommonUsages.secondaryButton, out bool value) && value;

        if (secondaryPressed && !wasSecondaryButtonPressed && modeManager != null)
            modeManager.ToggleMode();

        wasSecondaryButtonPressed = secondaryPressed;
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
        ResolveReferences();
        bool isVR = mode == InputMode.VR;

        if (mouseLook != null) mouseLook.enabled = !isVR;
        if (cameraTrackedPoseDriver != null) cameraTrackedPoseDriver.enabled = isVR;

        if (rightHandRay != null) rightHandRay.SetRayActive(isVR);
        // Левый луч намеренно всегда выключен; кнопка X при этом продолжает читаться.
        if (leftHandRay != null) leftHandRay.SetRayActive(false);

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

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
