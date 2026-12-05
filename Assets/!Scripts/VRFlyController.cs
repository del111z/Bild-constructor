
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.Serialization;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

public class VRFlyController : MonoBehaviour
{
    [Header("Movement speed")]
    [FormerlySerializedAs("speed")]
    public float horizontalSpeed = 6.0f;

    [FormerlySerializedAs("Vspeed")]
    public float verticalSpeed = 4.0f;

    [Header("Height restriction")]
    [FormerlySerializedAs("minH")]
    public float minHeight = 0.1f;

    [FormerlySerializedAs("maxH")]
    public float maxHeight = 50.0f;

    [Header("VR Input Actions")]
    public InputActionProperty moveAction;
    public InputActionProperty upTriggerAction;
    public InputActionProperty downGripAction;

    [Header("Camera & Deadzone")]
    [SerializeField]
    [FormerlySerializedAs("headCameraTransform")]
    private Transform _headCameraTransform;

    [SerializeField]
    [FormerlySerializedAs("stickDeadzone")]
    private float _stickDeadzone = 0.15f;

    private void Start()
    {
        InitCamera();
    }

    private void InitCamera()
    {
        if (_headCameraTransform != null)
        {
            return;
        }

        if (Camera.main != null)
        {
            _headCameraTransform = Camera.main.transform;
        }
        else
        {
            Camera cam = GetComponentInChildren<Camera>();

            if (cam != null)
            {
                _headCameraTransform = cam.transform;
            }
        }
    }

    private void OnEnable()
    {
        if (moveAction.action != null)
        {
            moveAction.action.Enable();
        }

        if (upTriggerAction.action != null)
        {
            upTriggerAction.action.Enable();
        }

        if (downGripAction.action != null)
        {
            downGripAction.action.Disable();
        }
    }

    private void OnDisable()
    {
        if (moveAction.action != null)
        {
            moveAction.action.Disable();
        }

        if (upTriggerAction.action != null)
        {
            upTriggerAction.action.Disable();
        }

        if (downGripAction.action != null)
        {
            downGripAction.action.Disable();
        }
    }

    private void Update()
    {
        if (_headCameraTransform == null)
        {
            InitCamera();
        }

        Vector2 horizontalInput = GetHorizontalInput();
        float verticalInput = GetVerticalInput();

        MoveHorizontal(horizontalInput);
        MoveVertical(verticalInput);
        ClampHeight();
    }

    private Vector2 GetHorizontalInput()
    {
        Vector2 vrInput = Vector2.zero;

        if (moveAction.action != null && moveAction.action.enabled)
        {
            vrInput = moveAction.action.ReadValue<Vector2>();
        }

        if (vrInput.sqrMagnitude < _stickDeadzone * _stickDeadzone)
        {
            InputDevice leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            Vector2 stick = Vector2.zero;

            if (leftDevice.isValid &&
                leftDevice.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick))
            {
                if (stick.sqrMagnitude > _stickDeadzone * _stickDeadzone)
                {
                    vrInput = stick;
                }
            }
        }

        if (vrInput.sqrMagnitude > _stickDeadzone * _stickDeadzone)
        {
            return vrInput;
        }

        float keyboardX = 0f;
        float keyboardY = 0f;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed)
            {
                keyboardY += 1f;
            }

            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed)
            {
                keyboardY -= 1f;
            }

            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed)
            {
                keyboardX -= 1f;
            }

            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed)
            {
                keyboardX += 1f;
            }
        }

        return new Vector2(keyboardX, keyboardY).normalized;
    }

    private float GetVerticalInput()
    {
        float up = 0f;
        float down = 0f;

        if (upTriggerAction.action != null && upTriggerAction.action.enabled)
        {
            up = upTriggerAction.action.ReadValue<float>();
        }

        if (downGripAction.action != null && downGripAction.action.enabled)
        {
            down = downGripAction.action.ReadValue<float>();
        }

        InputDevice leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);

        if (leftDevice.isValid)
        {
            if (leftDevice.TryGetFeatureValue(CommonUsages.trigger, out float trigVal))
            {
                up = Mathf.Max(up, trigVal);
            }
            else if (leftDevice.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigBtn) && trigBtn)
            {
                up = Mathf.Max(up, 1f);
            }

            if (leftDevice.TryGetFeatureValue(CommonUsages.grip, out float gripVal))
            {
                down = Mathf.Max(down, gripVal);
            }
            else if (leftDevice.TryGetFeatureValue(CommonUsages.gripButton, out bool gripBtn) && gripBtn)
            {
                down = Mathf.Max(down, 1f);
            }
        }

        float result = up - down;

        if (Mathf.Abs(result) < 0.05f && Keyboard.current != null)
        {
            if (Keyboard.current.spaceKey.isPressed)
            {
                result += 1f;
            }

            if (Keyboard.current.leftShiftKey.isPressed)
            {
                result -= 1f;
            }
        }

        return result;
    }

    private void MoveHorizontal(Vector2 input)
    {
        if (input.sqrMagnitude < 0.001f || _headCameraTransform == null)
        {
            return;
        }

        Vector3 forward = _headCameraTransform.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 rightDirection = _headCameraTransform.right;
        rightDirection.y = 0f;
        rightDirection.Normalize();

        Vector3 moveDirection = forward * input.y + rightDirection * input.x;

        if (moveDirection.sqrMagnitude > 1f)
        {
            moveDirection.Normalize();
        }

        transform.position += moveDirection * (horizontalSpeed * Time.deltaTime);
    }

    private void MoveVertical(float verticalInput)
    {
        if (Mathf.Abs(verticalInput) < 0.01f)
        {
            return;
        }

        Vector3 verticalMovement = Vector3.up * (verticalInput * verticalSpeed * Time.deltaTime);
        transform.position += verticalMovement;
    }

    private void ClampHeight()
    {
        Vector3 currentPos = transform.position;

        if (currentPos.y < minHeight)
        {
            currentPos.y = minHeight;
            transform.position = currentPos;
        }
        else if (currentPos.y > maxHeight)
        {
            currentPos.y = maxHeight;
            transform.position = currentPos;
        }
    }
}
