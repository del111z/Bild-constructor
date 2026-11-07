using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Collider))]
public class PlacedModelInteractor : MonoBehaviour
{
    private XRSimpleInteractable interactable;
    private Blockselector selector;

    private void Awake()
    {
        // 1. Настраиваем XR для кликов
        interactable = GetComponent<XRSimpleInteractable>();
        if (interactable == null)
            interactable = gameObject.AddComponent<XRSimpleInteractable>();

        interactable.selectEntered.AddListener(OnModelClicked);
    }

    private void Start()
    {
        // Ищем менеджер выделения на сцене
        selector = FindFirstObjectByType<Blockselector>();
    }

    private void OnModelClicked(SelectEnterEventArgs args)
    {
        Debug.Log("Клик по модели сработал!");

        // 1. ВЫДЕЛЕНИЕ: Вызываем метод сокомандника
        if (selector != null)
        {
            PlacedBlock pb = GetComponent<PlacedBlock>();
            if (pb != null)
            {
                selector.Select(pb); // Появится рамка (как в его системе)
            }
        }

        // 2. МЕНЮ: Открываем твое доп. меню
        if (UI.Instance != null)
        {
            UI.Instance.SetSelectedModel(this.gameObject);
            UI.Instance.OpenModelActionPanel();
        }
    }

    private void OnDestroy()
    {
        if (interactable != null)
            interactable.selectEntered.RemoveListener(OnModelClicked);
    }
}