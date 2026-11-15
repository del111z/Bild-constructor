using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

public class VRFlyController : MonoBehaviour
{
    [Header("Movement speed")]
    public float speed = 6.0f;
    public float Vspeed = 4.0f;

    [Header("Height restriction")]
    public float minH = 0.1f;
    public float maxH = 50.0f;

    [Header("VR Input Actions (Опционально)")]
    public InputActionProperty moveAction;
    public InputActionProperty upTriggerAction;
    public InputActionProperty downGripAction;

    [Header("Camera & Deadzone")]
    [SerializeField] private Transform headCameraTransform;
    [SerializeField] private float stickDeadzone = 0.15f;

    private void Start()
    {
        InitCamera();
    }

    private void InitCamera()
    {
        if (headCameraTransform != null) return;

        if (Camera.main != null)
        {
            headCameraTransform = Camera.main.transform;
        }
        else
        {
            Camera cam = GetComponentInChildren<Camera>();
            if (cam != null) headCameraTransform = cam.transform;
        }
    }

    private void OnEnable()
    {
        if (moveAction.action != null) moveAction.action.Enable();
        if (upTriggerAction.action != null) upTriggerAction.action.Enable();
        if (downGripAction.action != null) downGripAction.action.Disable();
    }

    private void OnDisable()
    {
        if (moveAction.action != null) moveAction.action.Disable();
        if (upTriggerAction.action != null) upTriggerAction.action.Disable();
        if (downGripAction.action != null) downGripAction.action.Disable();
    }

    private void Update()
    {
        if (headCameraTransform == null) InitCamera();

        Vector2 horizInput = GetHorizontalInput();
        float vertInput = GetVerticalInput();

        MoveHorizontal(horizInput);
        MoveVertical(vertInput);
        ClampHeight();
    }

    private Vector2 GetHorizontalInput()
    {
        Vector2 vrInput = Vector2.zero;

        // 1. Проверяем InputActionProperty
        if (moveAction.action != null && moveAction.action.enabled)
        {
            vrInput = moveAction.action.ReadValue<Vector2>();
        }

        // 2. Читаем напрямую с джойстика левого контроллера
        if (vrInput.sqrMagnitude < stickDeadzone * stickDeadzone)
        {
            InputDevice leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            Vector2 stick = Vector2.zero;

            if (leftDevice.isValid && leftDevice.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick))
            {
                if (stick.sqrMagnitude > stickDeadzone * stickDeadzone)
                {
                    vrInput = stick;
                }
            }
        }

        if (vrInput.sqrMagnitude > stickDeadzone * stickDeadzone)
        {
            return vrInput;
        }

        // 3. Fallback на клавиатуру (WASD / стрелочки)
        float keyboardX = 0f;
        float keyboardY = 0f;
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) keyboardY += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) keyboardY -= 1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) keyboardX -= 1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) keyboardX += 1f;
        }

        return new Vector2(keyboardX, keyboardY).normalized;
    }

    private float GetVerticalInput()
    {
        float up = 0f;
        float down = 0f;

        // 1. Проверяем InputActionProperty
        if (upTriggerAction.action != null && upTriggerAction.action.enabled)
            up = upTriggerAction.action.ReadValue<float>();
        if (downGripAction.action != null && downGripAction.action.enabled)
            down = downGripAction.action.ReadValue<float>();

        // 2. Читаем напрямую с левого контроллера (Trigger = вверх, Grip = вниз)
        InputDevice leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (leftDevice.isValid)
        {
            // Подъём на курок (Trigger)
            if (leftDevice.TryGetFeatureValue(CommonUsages.trigger, out float trigVal))
                up = Mathf.Max(up, trigVal);
            else if (leftDevice.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigBtn) && trigBtn)
                up = Mathf.Max(up, 1f);

            // Спуск на боковую кнопку (Grip)
            if (leftDevice.TryGetFeatureValue(CommonUsages.grip, out float gripVal))
                down = Mathf.Max(down, gripVal);
            else if (leftDevice.TryGetFeatureValue(CommonUsages.gripButton, out bool gripBtn) && gripBtn)
                down = Mathf.Max(down, 1f);
        }

        float result = up - down;

        // 3. Fallback на клавиатуру (Space = вверх, LeftShift = вниз)
        if (Mathf.Abs(result) < 0.05f && Keyboard.current != null)
        {
            if (Keyboard.current.spaceKey.isPressed) result += 1f;
            if (Keyboard.current.leftShiftKey.isPressed) result -= 1f;
        }

        return result;
    }

    private void MoveHorizontal(Vector2 input)
    {
        if (input.sqrMagnitude < 0.001f || headCameraTransform == null) return;

        Vector3 fwd = headCameraTransform.forward;
        fwd.y = 0f;
        fwd.Normalize();

        Vector3 right = headCameraTransform.right;
        right.y = 0f;
        right.Normalize();

        Vector3 moveDirection = (fwd * input.y + right * input.x);
        if (moveDirection.sqrMagnitude > 1f) moveDirection.Normalize();

        transform.position += moveDirection * (speed * Time.deltaTime);
    }

    private void MoveVertical(float vert)
    {
        if (Mathf.Abs(vert) < 0.01f) return;
        Vector3 moveVert = Vector3.up * (vert * Vspeed * Time.deltaTime);
        transform.position += moveVert;
    }

    private void ClampHeight()
    {
        Vector3 currentPos = transform.position;
        if (currentPos.y < minH)
        {
            currentPos.y = minH;
            transform.position = currentPos;
        }
        else if (currentPos.y > maxH)
        {
            currentPos.y = maxH;
            transform.position = currentPos;
        }
    }
}