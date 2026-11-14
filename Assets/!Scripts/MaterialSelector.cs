using UnityEngine;
using UnityEngine.UI;

public class MaterialSelector : MonoBehaviour
{
    [Header("Какой материал применить")]
    public Material targetMaterial;

    [Header("Номер материала (для сохранения)")]
    public int materialIndex = 0;

    private Button btn;

    private void Awake()
    {
        btn = GetComponent<Button>();
        btn.onClick.AddListener(OnClick);
    }

    private void OnClick()
    {
        // Ищем скрипт ActionPanelUI на родительском объекте (Canvas)
        ActionPanelUI actionUI = GetComponentInParent<ActionPanelUI>();

        if (actionUI != null)
        {
            actionUI.ApplyMaterial(targetMaterial, materialIndex);
        }
        else
        {
            Debug.LogError("Не найден ActionPanelUI! Кнопка текстуры не может передать материал.");
        }
    }
}