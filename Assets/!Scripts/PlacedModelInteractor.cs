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
        interactable = GetComponent<XRSimpleInteractable>();
        if (interactable == null)
            interactable = gameObject.AddComponent<XRSimpleInteractable>();

        // При клике выделяем объект через наш Blockselector
        interactable.selectEntered.AddListener(OnModelClicked);
    }

    private void Start()
    {
        selector = FindFirstObjectByType<Blockselector>();
    }

    private void OnModelClicked(SelectEnterEventArgs args)
    {
        // 1. Выбираем объект в нашем селекторе (появится рамка)
        if (selector != null)
        {
            // Убедись, что на самом объекте есть или добавлен компонент PlacedBlock, 
            // либо передаем текущий GameObject.
            PlacedBlock pb = GetComponent<PlacedBlock>();
            if (pb != null)
            {
                selector.Select(pb);
            }
        }

        // 2. Старый функционал команды (если нужно открывать их доп. меню при клике)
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