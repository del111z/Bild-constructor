
using UnityEngine;
using UnityEngine.InputSystem;

public class MouseLook : MonoBehaviour
{
    [Header("Mouse sensitivity")]
    public float mouseSensitivity = 0.1f;

    private float _minVertAngle = -90f;
    private float _maxVertAngle = 90f;

    private Transform _headCameraTransform;
    private float _vertRotation = 0f;

    private void Start()
    {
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

    private void OnDisable()
    {
        _vertRotation = 0f;
    }

    private void Update()
    {
        Debug.Log("MouseLook is ok");

        if (Mouse.current == null || _headCameraTransform == null)
        {
            return;
        }

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        float mouseX = mouseDelta.x * mouseSensitivity;
        float mouseY = mouseDelta.y * mouseSensitivity;

        transform.Rotate(Vector3.up * mouseX);

        _vertRotation -= mouseY;
        _vertRotation = Mathf.Clamp(_vertRotation, _minVertAngle, _maxVertAngle);

        _headCameraTransform.localRotation =
            Quaternion.Euler(_vertRotation, 0f, 0f);
    }
}
