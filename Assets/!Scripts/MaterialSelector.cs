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
        if (UI.Instance != null)
        {
            UI.Instance.ApplyMaterialToSelectedModel(targetMaterial, materialIndex);
        }
    }
}
