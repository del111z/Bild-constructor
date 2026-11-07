using UnityEngine;
using UnityEngine.InputSystem;

public class TestClick : MonoBehaviour
{
    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame)
        {
            PlacedBlock block = FindFirstObjectByType<PlacedBlock>();
            if (block != null && UI.Instance != null)
            {
                UI.Instance.SetSelectedModel(block.gameObject);
                UI.Instance.OpenModelActionPanel();
                Debug.Log("Меню открыто через K!");
            }
        }
    }
}
