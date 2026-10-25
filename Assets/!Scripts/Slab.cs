using UnityEngine;
using System.Collections.Generic;
using UnityEngine.InputSystem;

/*
 * размеры: 1 х 1 х 0.1
 * перекрытие появляется через model spawner (зеленое - поставить можно, красное - нельзя)
 * курок правого контроллера ставит перекрытие (VR) или ЛКМ для пк
 * кнопка B (VR) или esc для пк - отмена установки на этапе призрака (временно отключено)
 * во время установки перекрытия, wall editor отключен (предотвращение случайного нажатия на стену/меню стены)
 * перекрытие помнит стену, на которой оно было установлено. (если эту стену удаляют - перкрытие удаляется вместе с ней)
 */

public class Slab : MonoBehaviour
{
    private enum Phase
    {
        Placing, // призрак
        WaitingRelease,  // плита поставлена, ждём пока отпустят курок
        Placed // плита стоит на месте
    }

    [Header("Призрак (зеленый, красный)")]
    public Material validMaterial;
    public Material invalidMaterial;

    [Tooltip("На каком расстоянии от руки висит призрак, пока луч не смотрит на стену")]
    public float holdDistance = 1.2f;

    private static readonly List<Slab> slabs = new List<Slab>();// все плиты на сцене, для проверки пересечений
    private static Slab active;// плита, которая сейчас ставится и держит WallEditor выключенным

    private Vector3 meshSize = Vector3.one;// размер меша при масштабе 1
    private Vector3 meshCenter = Vector3.zero;
    private Wall support;
    private bool hadSupport;// плита уже была поставлена на стену (чтобы отличить удалённую стену от «стены ещё нет»)

    private Phase phase = Phase.Placed;
    private Wall targetWall;
    private bool isValid;
    private bool wasPressed;
    private int appliedState = -1;// какой цвет сейчас на призраке: 1 — зелёный, 0 — красный
    private Renderer[] renderers;
    private Material[][] originalMaterials;
    private Collider[] colliders;
    private WallEditor wallEditor;
    private AppModeManager appMode;
    private VRHandRay rightHand;
    private Material fallbackValid;
    private Material fallbackInvalid;

    public Vector3 Size => Vector3.Scale(meshSize, transform.localScale);
    public Wall Support => support;


    // Габариты всех мешей внутри объекта в его собственных осях (как в Wall.Awake):
    public static void Measure(Transform root, out Vector3 size, out Vector3 center)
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
        if (support != null) support.Changed -= FollowSupport;
        if (active == this) ReleaseWallEditor();
        if (fallbackValid != null) Destroy(fallbackValid);
        if (fallbackInvalid != null) Destroy(fallbackInvalid);
    }

    // Плита поставлена на стену: запоминаем её и следим, чтобы плита не отрывалась от верха
    public void Attach(Wall wall)
    {
        if (support != null) support.Changed -= FollowSupport;
        support = wall;
        hadSupport = support != null;
        if (support != null) support.Changed += FollowSupport;
    }

    // Стену растянули (например, вверх) — опускаем или поднимаем плиту, чтобы низ плиты остался на верху стены
    private void FollowSupport()
    {
        if (support == null) return;
        float bottom = GetPoint(0f, -1f, 0f).y;
        float top = support.GetPoint(0f, 1f).y;
        transform.position += Vector3.up * (top - bottom);
    }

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

        // курок принадлежит плите: стены не ставим и не выбираем, меню стены закрываем
        wallEditor = FindFirstObjectByType<WallEditor>();
        if (wallEditor != null) wallEditor.enabled = false;
        WallEditorMenu wallMenu = FindFirstObjectByType<WallEditorMenu>();
        if (wallMenu != null) wallMenu.Close();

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
    }
    private void ReleaseWallEditor() // предотвращает открытие меню стены во время редактирования плиты
    {
        if (wallEditor != null) wallEditor.enabled = true;
        if (active == this) active = null;
        phase = Phase.Placed;
    }


    #endregion



    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
