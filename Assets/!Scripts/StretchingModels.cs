using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class StretchingModels : MonoBehaviour
{
    [Header("Префаб кружка-ручки")]
    public GameObject buildPointPrefab;

    private readonly List<GameObject> activePoints = new List<GameObject>();
    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grabInteractable;

    private void Awake()
    {
        grabInteractable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (grabInteractable != null)
        {
            // Используем ActivateEventArgs (для Unity 6)
            grabInteractable.activated.AddListener(OnActivated);
        }
    }

    private void OnActivated(ActivateEventArgs args)
    {
        ShowBuildPoints();
    }

    public void ShowBuildPoints()
    {
        ClearPoints();
        if (buildPointPrefab == null) return;

        Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        string[] axes = { "X", "X", "Y", "Y", "Z", "Z" };
        bool[] positives = { true, false, true, false, true, false };

        for (int i = 0; i < dirs.Length; i++)
        {
            Vector3 spawnPos = transform.position + transform.rotation * Vector3.Scale(transform.localScale * 0.5f, dirs[i]);
            GameObject point = Instantiate(buildPointPrefab, spawnPos, Quaternion.identity, transform);
            activePoints.Add(point);

            // Находим скрипт StretchHandle на кружке
            StretchHandle bp = point.GetComponent<StretchHandle>();
            if (bp == null) bp = point.AddComponent<StretchHandle>();

            bp.Setup(this.gameObject, axes[i], positives[i]);
        }
    }

    public void ClearPoints()
    {
        foreach (GameObject p in activePoints)
        {
            if (p != null) Destroy(p);
        }
        activePoints.Clear();
    }

    private void OnDestroy() => ClearPoints();

    // Метод, который вызывает кружок для изменения размера
    public void ApplyStretch(Vector3 newScale, Vector3 newPosition)
    {
        transform.localScale = newScale;
        transform.position = newPosition;
    }
}