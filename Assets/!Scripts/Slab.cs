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


    



    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
