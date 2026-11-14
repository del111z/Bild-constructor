using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

/// <summary>
/// Единая точка доступа к «правому указателю»:
/// VR - луч правой руки и правый Trigger, ПК - центр экрана (или курсор, если он разблокирован) и ЛКМ.
/// Нужна, чтобы UI, выбор блоков и призрак читали ввод одинаково.
/// </summary>
public static class RightPointer
{
    public static bool IsVR
    {
        get
        {
            if (InputManager.Instance != null) return InputManager.Instance.IsVRMode();
            return InputDevices.GetDeviceAtXRNode(XRNode.RightHand).isValid;
        }
    }

    /// <summary>Правый Trigger (VR) или ЛКМ (ПК) сейчас зажат.</summary>
    public static bool TriggerHeld()
    {
        UnityEngine.XR.InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (dev.isValid)
        {
            if (dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool b) && b) return true;
            if (dev.TryGetFeatureValue(CommonUsages.trigger, out float t) && t > 0.5f) return true;
        }
        if (!IsVR && Mouse.current != null) return Mouse.current.leftButton.isPressed;
        return false;
    }

    /// <summary>Луч указателя. В VR - луч правой руки, на ПК - луч из камеры.</summary>
    public static bool TryGetRay(VRHandRay rightHand, out Ray ray)
    {
        ray = default;
        if (IsVR)
        {
            if (rightHand == null) return false;
            ray = rightHand.GetPointerRay();
            return true;
        }

        Camera cam = Camera.main;
        if (cam == null) return false;

        Vector2 screenPoint = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null)
            screenPoint = Mouse.current.position.ReadValue();

        ray = cam.ScreenPointToRay(screenPoint);
        return true;
    }

    /// <summary>
    /// Один шаг поворота: -1 / 0 / +1.
    /// VR - правый стик влево-вправо (с гистерезисом, один наклон = один шаг), ПК - клавиша R и колесо мыши.
    /// Один и тот же метод читают и призрак, и выбранный блок - поэтому крутятся они одинаково.
    /// </summary>
    public static int ReadRotateStep(ref bool armed, float press, float release)
    {
        if (IsVR)
        {
            UnityEngine.XR.InputDevice dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (!dev.isValid || !dev.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)) return 0;

            if (Mathf.Abs(stick.x) < release) { armed = true; return 0; }
            if (!armed || Mathf.Abs(stick.x) < press) return 0;

            armed = false;
            return stick.x > 0f ? 1 : -1;
        }

        int step = 0;
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) step = 1;
        if (Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (scroll > 0.1f) step = 1;
            else if (scroll < -0.1f) step = -1;
        }
        return step;
    }
}
