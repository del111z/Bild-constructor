using UnityEngine;
using System.Collections.Generic;
using UnityEngine.InputSystem;

/*
 * размеры: 1 х 1 х 0.1
 * перекрытие появляется через model spawner (зеленое - поставить можно, красное - нельзя)
 * курок правого контроллера ставит перекрытие (VR) или ЛКМ для пк
 * кнопка B (VR) или esc для пк - отмена установки на этапе призрака (временно отключено)
 * стену перекрытие ищет само: стена — это только объект, созданный из префаба стены (поле wallPrefab). Скрипты Wall и WallEditor не нужны.
 *   У стены должен быть коллайдер
 * положение: верхняя грань плиты на уровне верха стены (плита не выше стены), ребро плиты прижато к боковой грани стены
 * длина плиты всегда равна длине стены: плита растягивается и двигается вслед за стеной
 * пока перекрытие ставится, Slab.IsPlacing == true (другие скрипты могут по нему не реагировать на тот же курок)
 * перекрытие помнит стену, на которой оно было установлено. Если эту стену удаляют — перекрытие удаляется вместе с ней
 */

public class Slab : MonoBehaviour
{
    private enum Phase
    {
        Placing, // призрак
        WaitingRelease,  // плита поставлена, ждём пока отпустят курок
        Placed // плита стоит на месте
    }

    // Геометрия стены, посчитанная по её мешам. Оси определяются по самой модели:
    // вертикальная — та, что ближе к «вверх», длина — большая из двух горизонтальных, толщина — меньшая
    private struct WallBox
    {
        public Transform root;
        public Vector3 localCenter;
        public Vector3 localSize;// размер меша в осях модели при масштабе 1
        public int vertical;// номера осей модели: 0 — X, 1 — Y, 2 — Z
        public int length;
        public int thickness;

        public Vector3 Center => root.TransformPoint(localCenter);
        public float Top => Center.y + Half(vertical);
        public float Length => 2f * Half(length);
        public float Thickness => 2f * Half(thickness);

        // единичное горизонтальное направление вдоль стены
        public Vector3 Along
        {
            get
            {
                Vector3 direction = length == 0 ? root.right : length == 1 ? root.up : root.forward;
                direction.y = 0f;
                return direction.normalized;
            }
        }

        // единичное горизонтальное направление поперёк стены
        public Vector3 Across => Vector3.Cross(Along, Vector3.up);

        private float Half(int axis)
        {
            return 0.5f * localSize[axis] * Mathf.Abs(root.lossyScale[axis]);
        }
    }

    [Header("Призрак (зеленый, красный)")]
    public Material validMaterial;
    public Material invalidMaterial;

    [Tooltip("На каком расстоянии от руки висит призрак, пока луч не смотрит на стену")]
    public float holdDistance = 1.2f;

    [Header("Поиск стены")]
    [Tooltip("Префаб стены. Стеной считается только объект, созданный из этого префаба (его имя начинается с имени префаба, например 'Имя(Clone)')")]
    public GameObject wallPrefab;

    private static readonly List<Slab> slabs = new List<Slab>();// все плиты на сцене, для проверки пересечений
    private static Slab active;// плита, которая сейчас ставится

    // true, пока плита ставится (призрак и момент, пока не отпустили курок)
    public static bool IsPlacing => active != null;

    private Vector3 baseScale = Vector3.one;// масштаб префаба: длина плиты потом подгоняется под стену, остальное не трогаем
    private Vector3 meshSize = Vector3.one;// размер меша при масштабе 1
    private Vector3 meshCenter = Vector3.zero;
    private Transform supportRoot;// стена, на которой стоит плита
    private float supportSide = 1f;// с какой стороны стены лежит плита: +1 или -1 (вдоль WallBox.Across)
    private bool hadSupport;// плита уже была поставлена на стену (чтобы отличить удалённую стену от «стены ещё нет»)

    private Phase phase = Phase.Placed;
    private Transform targetWall;
    private float ghostSide = 1f;
    private bool isValid;
    private bool wasPressed;
    private bool warnedNoPointer;// предупреждение «нет луча» пишем в консоль один раз
    private int appliedState = -1;// какой цвет сейчас на призраке: 1 — зелёный, 0 — красный
    private Renderer[] renderers;
    private Material[][] originalMaterials;
    private Collider[] colliders;
    private AppModeManager appMode;
    private VRHandRay rightHand;
    private Material fallbackValid;
    private Material fallbackInvalid;

    // последняя измеренная стена: размер меша не меняется при растягивании (меняется только масштаб), поэтому меряем один раз
    private Transform measuredRoot;
    private Vector3 measuredSize;
    private Vector3 measuredCenter;
    private bool measuredOk;

    public Vector3 Size => Vector3.Scale(meshSize, transform.localScale);
    public Transform Support => supportRoot;


    // Габариты всех мешей внутри объекта в его собственных осях. Возвращает false, если мешей нет
    public static bool Measure(Transform root, out Vector3 size, out Vector3 center)
    {
        Bounds bounds = new Bounds();
        bool hasMesh = false;
        foreach (MeshFilter meshFilter in root.GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter.sharedMesh == null) continue;
            Matrix4x4 toLocal = root.worldToLocalMatrix * meshFilter.transform.localToWorldMatrix;
            Bounds mesh = meshFilter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)// 8 углов меша
            {
                Vector3 corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3(i & 1, i >> 1 & 1, i >> 2 & 1) * 2f - Vector3.one);
                Vector3 point = toLocal.MultiplyPoint3x4(corner);
                if (hasMesh) bounds.Encapsulate(point);
                else bounds = new Bounds(point, Vector3.zero);
                hasMesh = true;
            }
        }
        size = hasMesh ? bounds.size : Vector3.one;
        center = hasMesh ? bounds.center : Vector3.zero;
        return hasMesh;
    }

    // Пересекается ли область с какой-нибудь плитой. Касание гранями не считается пересечением
    private static bool OverlapsOtherSlab(Bounds area, Slab ignore)
    {
        area.Expand(-0.02f);
        foreach (Slab other in slabs)
        {
            if (other != ignore && other.WorldBounds().Intersects(area)) return true;
        }
        return false;
    }

    // Точка на плите: x и z от -1 до 1 по осям плиты, y от -1 (низ) до 1 (верх)
    public Vector3 GetPoint(float x, float y, float z)
    {
        return transform.TransformPoint(meshCenter + Vector3.Scale(meshSize * 0.5f, new Vector3(x, y, z)));
    }

    // Габариты в мировых осях. Плиты стоят вдоль осей сетки, поэтому достаточно повернуть размер и взять модули
    public Bounds WorldBounds()
    {
        Vector3 size = transform.rotation * Size;
        return new Bounds(GetPoint(0f, 0f, 0f), new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
    }


    private void Awake()
    {
        // Blender часто экспортирует камеру и свет — они плите не нужны
        foreach (Camera extra in GetComponentsInChildren<Camera>()) if (extra.gameObject != gameObject) Destroy(extra.gameObject);
        foreach (Light extra in GetComponentsInChildren<Light>()) if (extra.gameObject != gameObject) Destroy(extra.gameObject);

        baseScale = transform.localScale;
        Measure(transform, out meshSize, out meshCenter);

        if (GetComponentInChildren<Collider>() == null)// без коллайдера плиту не выбрать лучом
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.center = meshCenter;
            box.size = meshSize;
        }

        BeginPlacing();
    }

    private void OnEnable()
    {
        slabs.Add(this);
    }

    private void OnDisable()
    {
        slabs.Remove(this);
    }

    private void OnDestroy()
    {
        if (active == this) active = null;
        if (fallbackValid != null) Destroy(fallbackValid);
        if (fallbackInvalid != null) Destroy(fallbackInvalid);
    }

    #region поиск стены
    // Стена ли этот объект: только созданный из префаба стены (имя совпадает с именем префаба, у копии добавляется '(Clone)')
    private bool IsWallObject(GameObject candidate)
    {
        return wallPrefab != null && candidate.name.StartsWith(wallPrefab.name, System.StringComparison.Ordinal);
    }

    // Корень стены, которой принадлежит коллайдер: самый верхний родитель, подходящий под IsWallObject.
    // Если коллайдер не стены (пол, плита, меню) — null
    private Transform FindWallRoot(Collider hitCollider)
    {
        if (hitCollider == null || hitCollider.GetComponentInParent<Slab>() != null) return null;

        Transform root = null;
        for (Transform current = hitCollider.transform; current != null; current = current.parent)
        {
            if (IsWallObject(current.gameObject)) root = current;
        }
        return root;
    }

    // Размеры, оси и верх стены по её мешам
    private bool TryGetWallBox(Transform root, out WallBox box)
    {
        box = default;
        if (root == null) return false;

        if (measuredRoot != root)
        {
            measuredOk = Measure(root, out measuredSize, out measuredCenter);
            measuredRoot = root;
        }
        if (!measuredOk) return false;

        box.root = root;
        box.localCenter = measuredCenter;
        box.localSize = measuredSize;

        // вертикальная ось — та, что ближе всего к «вверх» (стена может быть из Blender с повёрнутой моделью)
        float right = Mathf.Abs(root.right.y), up = Mathf.Abs(root.up.y), forward = Mathf.Abs(root.forward.y);
        box.vertical = right >= up && right >= forward ? 0 : (up >= forward ? 1 : 2);

        // из двух горизонтальных осей длина — та, где стена больше
        int a = (box.vertical + 1) % 3, b = (box.vertical + 2) % 3;
        float sizeA = measuredSize[a] * Mathf.Abs(root.lossyScale[a]);
        float sizeB = measuredSize[b] * Mathf.Abs(root.lossyScale[b]);
        box.length = sizeA >= sizeB ? a : b;
        box.thickness = sizeA >= sizeB ? b : a;
        return true;
    }

    // Положение плиты на стене.
    // Верхняя грань плиты — на уровне верха стены. Ребро плиты прижато к боковой грани стены (плита не заходит в стену).
    // Длина плиты (ось X) равна длине стены, ширина (ось Z) — поперёк стены в сторону side (+1 или -1)
    private void GetWallPose(WallBox wall, float side, out Vector3 center, out Quaternion rotation, out Vector3 scale)
    {
        Vector3 size = Vector3.Scale(meshSize, baseScale);// толщина (Y) и ширина (Z) плиты не меняются
        Vector3 across = wall.Across;
        Vector3 wallCenter = wall.Center;

        float offset = wall.Thickness * 0.5f + size.z * 0.5f;// от оси стены до центра плиты: половина стены + половина плиты
        center = new Vector3(wallCenter.x, wall.Top - size.y * 0.5f, wallCenter.z) + across * (side * offset);
        rotation = Quaternion.LookRotation(across, Vector3.up);// ось X плиты идёт вдоль стены

        scale = baseScale;
        if (meshSize.x > 0.0001f) scale.x = wall.Length / meshSize.x;
    }

    private void ApplyPose(Vector3 center, Quaternion rotation, Vector3 scale)
    {
        transform.localScale = scale;
        transform.rotation = rotation;
        transform.position = center - rotation * Vector3.Scale(meshCenter, scale);
    }

    // Плита поставлена на стену: запоминаем её и сторону, с которой плита лежит
    private void Attach(Transform wallRoot, float side)
    {
        supportRoot = wallRoot;
        supportSide = side;
        hadSupport = supportRoot != null;
    }

    // Стену растянули или подвинули — плита идёт за ней: длина равна длине стены, верх плиты на уровне верха стены
    private void FollowSupport()
    {
        if (supportRoot == null || !TryGetWallBox(supportRoot, out WallBox wall)) return;

        GetWallPose(wall, supportSide, out Vector3 center, out Quaternion rotation, out Vector3 scale);
        Vector3 position = center - rotation * Vector3.Scale(meshCenter, scale);
        bool same = (position - transform.position).sqrMagnitude < 1e-8f
            && Mathf.Abs(scale.x - transform.localScale.x) < 1e-5f
            && Quaternion.Angle(rotation, transform.rotation) < 0.01f;
        if (!same) ApplyPose(center, rotation, scale);
    }
    #endregion

    #region установка (режим призрака)
    // Установка

    private void BeginPlacing()
    {
        // если прошлая плита так и не поставлена (нажали кнопку меню ещё раз), убираем её
        if (active != null && active != this && active.phase == Phase.Placing) Destroy(active.gameObject);
        active = this;

        phase = Phase.Placing;
        wasPressed = true;// ждём, пока отпустят кнопку, которой выбрали плиту в меню
        appliedState = -1;
        isValid = false;
        targetWall = null;

        appMode = FindFirstObjectByType<AppModeManager>();
        rightHand = null;
        foreach (VRHandRay hand in FindObjectsByType<VRHandRay>(FindObjectsSortMode.None))
        {
            if (hand.handSide == VRHandRay.Handside.Right) rightHand = hand;
        }

        // призрак: запоминаем материалы и выключаем коллайдеры, чтобы собственный луч не упирался в плиту
        renderers = GetComponentsInChildren<Renderer>();
        originalMaterials = new Material[renderers.Length][];
        for (int i = 0; i < renderers.Length; i++) originalMaterials[i] = renderers[i].sharedMaterials;
        colliders = GetComponentsInChildren<Collider>();
        foreach (Collider part in colliders) part.enabled = false;

        if (meshSize.y > meshSize.x || meshSize.y > meshSize.z)
        {
            Debug.LogWarning("Перекрытие: тонкая сторона модели должна быть по оси Y (1 x 0.1 x 1), иначе плита ляжет на бок");
        }

        if (wallPrefab == null) Debug.LogWarning($"Перекрытие '{name}': не назначен Wall Prefab — стены не будут находиться");
        else Debug.Log($"Перекрытие '{name}': режим призрака включён, стена — объект из префаба '{wallPrefab.name}'");
    }

    private void FinishPlacing() // плита поставлена и курок отпущен: другие скрипты снова могут реагировать на курок
    {
        if (active == this) active = null;
        phase = Phase.Placed;
    }


    #endregion

    // Update is called once per frame
    void Update()
    {
        // стену, на которой стояла плита, удалили — плита удаляется вместе с ней
        if (hadSupport && supportRoot == null)
        {
            Destroy(gameObject);
            return;
        }
        if (hadSupport) FollowSupport();

        if (phase == Phase.Placed) return;
        bool hasPointer = GetPointer(out Ray ray, out bool isPressed);

        if (phase == Phase.WaitingRelease)
        {
            if (active != this) phase = Phase.Placed;// уже ставится другая плита
            else if (!hasPointer || !isPressed) FinishPlacing();
            return;
        }

        // в режиме наблюдения плиты не ставим
        if ((appMode != null && appMode.currentMode != AppMode.Build) || CancelPressed())
        {
            Debug.Log("Перекрытие: установка отменена (режим наблюдения или отмена)");
            Destroy(gameObject);
            return;
        }
        if (!hasPointer)
        {
            if (!warnedNoPointer) Debug.LogWarning("Перекрытие: нет луча (нет камеры с тегом MainCamera, мыши и правого контроллера)");
            warnedNoPointer = true;
            return;
        }

        bool pressedThisFrame = isPressed && !wasPressed;
        wasPressed = isPressed;

        UpdateGhost(ray);
        if (pressedThisFrame && isValid) Place();
    }

    private void Place()
    {
        for (int i = 0; i < renderers.Length; i++) renderers[i].sharedMaterials = originalMaterials[i];
        foreach (Collider part in colliders) part.enabled = true;
        Attach(targetWall, ghostSide);
        Debug.Log($"Перекрытие поставлено на стену '{targetWall.name}'");
        phase = Phase.WaitingRelease;// пока не отпустили курок, IsPlacing остаётся true, иначе этот же курок сработает у других скриптов
    }

    // Луч и курок: в VR — видимый луч правого контроллера и курок, без шлема — центр экрана и ЛКМ
    private bool GetPointer(out Ray ray, out bool isPressed)
    {
        UnityEngine.XR.InputDevice device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (device.isValid && rightHand != null)
        {
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out isPressed);
            ray = rightHand.GetPointerRay();
            return true;
        }

        ray = default;
        isPressed = false;
        if (Camera.main == null || Mouse.current == null) return false;

        ray = Camera.main.ScreenPointToRay(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));// MouseLook держит курсор в центре
        isPressed = Mouse.current.leftButton.isPressed;
        return true;
    }

    //ФУНУЦИЯ ОТКЛЮЧЕНА
    private static bool CancelPressed()
    {
#if false
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) return true;
        UnityEngine.XR.InputDevice device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        return device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool pressed) && pressed;
#else
        return false; //временное отключение
#endif

    }

    // Двигает призрак: к стене, в которую целится игрок, иначе — в руку
    private void UpdateGhost(Ray ray)
    {
        targetWall = null;
        isValid = false;
        Vector3 center = Vector3.zero;
        Quaternion rotation = Quaternion.identity;
        Vector3 scale = baseScale;

        // Целиться можно в любое место стены, не только в верхнюю грань: плита всё равно встаёт по верху стены.
        // Стена выше уровня глаз, и без этого верх пришлось бы искать, взлетев над стеной
        if (Physics.Raycast(ray, out RaycastHit hit, 30f))
        {
            Transform wallRoot = FindWallRoot(hit.collider);
            if (wallRoot != null && TryGetWallBox(wallRoot, out WallBox wall))
            {
                targetWall = wallRoot;
                // плита ложится с той стороны стены, откуда целится игрок
                ghostSide = Vector3.Dot(ray.origin - wall.Center, wall.Across) >= 0f ? 1f : -1f;
                GetWallPose(wall, ghostSide, out center, out rotation, out scale);
                isValid = IsFree(wallRoot, center, rotation, Vector3.Scale(meshSize, scale));
            }
        }

        if (targetWall == null)// не на стене — призрак висит в руке, повёрнутый по взгляду
        {
            Vector3 flat = Vector3.ProjectOnPlane(ray.direction, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
            rotation = Quaternion.LookRotation(flat.normalized);
            center = ray.origin + ray.direction * holdDistance;
        }

        ApplyPose(center, rotation, scale);
        ApplyGhostMaterial(isValid);
    }

    // Место свободно: нет другой плиты и нет другой стены, которая мешает плите (опорная стена не считается)
    private bool IsFree(Transform supportWall, Vector3 center, Quaternion rotation, Vector3 slabSize)
    {
        Vector3 size = rotation * slabSize;
        size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        if (OverlapsOtherSlab(new Bounds(center, size), this)) return false;

        Vector3 half = Vector3.Max(slabSize * 0.5f - Vector3.one * 0.01f, Vector3.zero);
        foreach (Collider other in Physics.OverlapBox(center, half, rotation))
        {
            Transform otherWall = FindWallRoot(other);
            if (otherWall != null && otherWall != supportWall) return false;
        }
        return true;
    }

    private void ApplyGhostMaterial(bool valid) //перекрашивает гост в нужный цвет
    {
        int state = valid ? 1 : 0;
        if (state == appliedState) return;
        appliedState = state;

        Material material = GetGhostMaterial(valid);
        foreach (Renderer part in renderers)
        {
            Material[] materials = new Material[Mathf.Max(part.sharedMaterials.Length, 1)];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            part.sharedMaterials = materials;
        }
    }

    private Material GetGhostMaterial(bool valid)
    {
        Material given = valid ? validMaterial : invalidMaterial;
        if (given != null) return given; //если материалы явно назначены - используем их

        if (valid)
        {
            if (fallbackValid == null) fallbackValid = CreateGhostMaterial(new Color(0.2f, 0.9f, 0.3f, 0.5f)); //зеленый
            return fallbackValid;
        }
        if (fallbackInvalid == null) fallbackInvalid = CreateGhostMaterial(new Color(0.95f, 0.2f, 0.2f, 0.5f)); //красный
        return fallbackInvalid;
    }

    private static Material CreateGhostMaterial(Color color) // если не назначены материалы, создаёт сам
    {
        Shader shader = Shader.Find("Sprites/Default");// полупрозрачный без настройки URP
        if (shader == null) shader = Shader.Find("Unlit/Color");
        Material material = new Material(shader);
        material.color = color;
        return material;
    }

}