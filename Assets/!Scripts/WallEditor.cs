using UnityEngine;
using UnityEngine.InputSystem;

// Постановка и выбор стен: в VR — луч правого контроллера и курок, без шлема — центр экрана и ЛКМ.
// Нажал на пол — ставится стена, нажал на стену — она выбрана. Размер и материал меняются в меню.
[RequireComponent(typeof(WallEditorMenu))]
public class WallEditor : MonoBehaviour
{
    public GameObject wallPrefab;// модель стены; если пусто — ставится обычный куб
    public Transform rightController;// если пусто — найдётся по VRHandRay

    private WallEditorMenu menu;
    private AppModeManager appMode;
    private bool wasPressed;

    private void Start()
    {
        menu = GetComponent<WallEditorMenu>();
        appMode = FindFirstObjectByType<AppModeManager>();

        if (rightController == null)
        {
            foreach (VRHandRay hand in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
            {
                if (hand.handSide == VRHandRay.Handside.Right) rightController = hand.transform;
            }
        }
    }

    private void Update()
    {
        // в режиме наблюдения (Tab в AppModeManager) стены не ставим и не редактируем
        if (appMode != null && appMode.currentMode != AppMode.Build)
        {
            menu.Close();
            return;
        }

        if (!GetPointer(out Ray ray, out bool isPressed)) return;
        bool pressedThisFrame = isPressed && !wasPressed;
        wasPressed = isPressed;

        bool hasHit = Physics.Raycast(ray, out RaycastHit hit, 30f);
        bool isMenuHit = hasHit && menu.Owns(hit.collider);
        menu.Point(isMenuHit ? hit.point : (Vector3?)null, pressedThisFrame);
        if (!hasHit || isMenuHit || !pressedThisFrame) return;

        Wall wall = hit.collider.GetComponentInParent<Wall>();
        if (wall == null && hit.normal.y > 0.9f) wall = PlaceWall(hit.point);// нажали на пол — ставим новую стену
        if (wall != null) menu.Open(wall);
    }

    private bool GetPointer(out Ray ray, out bool isPressed)
    {
        UnityEngine.XR.InputDevice device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (device.isValid && rightController != null)
        {
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out isPressed);
            ray = new Ray(rightController.position, rightController.forward);
            return true;
        }

        ray = default;
        isPressed = false;
        if (Camera.main == null || Mouse.current == null) return false;

        ray = Camera.main.ScreenPointToRay(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));// MouseLook держит курсор в центре
        isPressed = Mouse.current.leftButton.isPressed;
        return true;
    }

    // Ставит стену началом в точку сетки, вдоль той оси, что ближе к направлению «вправо» от игрока.
    // Если стена пересекла бы другую, её не ставим и возвращаем null
    private Wall PlaceWall(Vector3 point)
    {
        Vector3 right = Camera.main.transform.right;
        Vector3 axis = Mathf.Abs(right.x) > Mathf.Abs(right.z) ? new Vector3(Mathf.Sign(right.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(right.z));

        GameObject wallObject = wallPrefab != null ? Instantiate(wallPrefab) : GameObject.CreatePrimitive(PrimitiveType.Cube);
        wallObject.name = "Wall";
        wallObject.transform.rotation = Quaternion.LookRotation(Vector3.Cross(axis, Vector3.up));
        foreach (Camera extra in wallObject.GetComponentsInChildren<Camera>()) Destroy(extra.gameObject);// Blender часто экспортирует камеру и свет
        foreach (Light extra in wallObject.GetComponentsInChildren<Light>()) Destroy(extra.gameObject);
        if (!wallObject.TryGetComponent(out Wall wall)) wall = wallObject.AddComponent<Wall>();

        float step = wall.GridStep;
        Vector3 snapped = new Vector3(Mathf.Round(point.x / step) * step, point.y, Mathf.Round(point.z / step) * step);
        wall.transform.position += snapped - wall.GetPoint(-1f, -1f);
        wall.SetSize(wallPrefab != null ? wall.Size : new Vector3(1f, 2.4f, 0.2f));// размер модели, подогнанный под сетку

        if (wall.IntersectsOtherWall())
        {
            Destroy(wallObject);
            Debug.Log("Стена пересекается с другой стеной, поставить нельзя");
            return null;
        }
        return wall;
    }
}
