using UnityEngine;
using UnityEngine.InputSystem;

public class MouseLook : MonoBehaviour
{
    [Header("Mouse sensitivity")]
    public float sensa = 0.1f;

    private float minVertAngle = -90f;
    private float maxVertAngle = 90f;

    private Transform headCameraTransform;
    private float vertRotation = 0f;

    private void Start()
    {
        if (Camera.main != null) headCameraTransform = Camera.main.transform;
        else
        {
            Camera cam = GetComponentInChildren<Camera>();
            if (cam != null) headCameraTransform = cam.transform;
        }
    }

    private void OnDisable()
    {
        vertRotation = 0f;
    }

    private void Update()
    {
        Debug.Log("MouseLook is ok");
        if (Mouse.current == null || headCameraTransform == null) return;

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();
        float mouseX = mouseDelta.x * sensa;
        float mouseY = mouseDelta.y * sensa;

        transform.Rotate(Vector3.up * mouseX);

        vertRotation -= mouseY;
        vertRotation = Mathf.Clamp(vertRotation, minVertAngle, maxVertAngle);
        headCameraTransform.localRotation = Quaternion.Euler(vertRotation, 0f, 0f);
    }
}