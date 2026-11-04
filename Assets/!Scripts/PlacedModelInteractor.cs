using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Collider))]
public class PlacedModelInteractor : MonoBehaviour
{
    private XRSimpleInteractable interactable;

    private void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();
        if (interactable == null)
            interactable = gameObject.AddComponent<XRSimpleInteractable>();

        interactable.selectEntered.AddListener(OnModelClicked);
    }

    private void OnModelClicked(SelectEnterEventArgs args)
    {
        if (UI.Instance != null)
        {
            // Запоминаем, какую модель мы сейчас выбрали (этот объект)
            UI.Instance.SetSelectedModel(this.gameObject);
            // И открываем доп. меню
            UI.Instance.OpenModelActionPanel();
        }
    }

    private void OnDestroy()
    {
        if (interactable != null)
            interactable.selectEntered.RemoveListener(OnModelClicked);
    }
}