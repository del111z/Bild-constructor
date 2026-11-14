using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ActionPanelUI : MonoBehaviour
{
    [Header("Ссылки на UI элементы")]
    public TextMeshProUGUI widthText;
    public TextMeshProUGUI heightText;
    public TextMeshProUGUI lengthText;

    public Toggle toggleWidth;
    public Toggle toggleHeight;
    public Toggle toggleLength;

    private GameObject currentlySelectedModel;
    private PlacedBlock currentBlock;

    // Вызывается из главного UI при клике на модель
    public void Setup(GameObject model)
    {
        currentlySelectedModel = model;
        currentBlock = model.GetComponent<PlacedBlock>();

        if (currentBlock != null)
        {
            // Синхронизируем чекбоксы
            if (toggleWidth != null) toggleWidth.SetIsOnWithoutNotify(currentBlock.GetTile(0));
            if (toggleHeight != null) toggleHeight.SetIsOnWithoutNotify(currentBlock.GetTile(1));
            if (toggleLength != null) toggleLength.SetIsOnWithoutNotify(currentBlock.GetTile(2));

            UpdateTexts();
        }

        gameObject.SetActive(true); // Включаем панель
    }

    // --- Управление размерами ---
    public void IncreaseWidth() { ChangeSize(0, 0.1f); }
    public void DecreaseWidth() { ChangeSize(0, -0.1f); }
    public void IncreaseHeight() { ChangeSize(1, 0.1f); }
    public void DecreaseHeight() { ChangeSize(1, -0.1f); }
    public void IncreaseLength() { ChangeSize(2, 0.1f); }
    public void DecreaseLength() { ChangeSize(2, -0.1f); }

    private void ChangeSize(int axis, float amount)
    {
        if (currentBlock == null) return;
        Vector3 size = currentBlock.GetSize();
        size[axis] += amount;

        ResizeResult result = currentBlock.SetSize(size);
        if (result == ResizeResult.TooBig) Debug.Log("Слишком большой!");
        else if (result == ResizeResult.Blocked) Debug.Log("Мешают блоки!");

        UpdateTexts();
    }

    // --- Чекбоксы ---
    public void OnWidthToggleChanged(bool isOn) { if (currentBlock != null) { currentBlock.SetTile(0, isOn); UpdateTexts(); } }
    public void OnHeightToggleChanged(bool isOn) { if (currentBlock != null) { currentBlock.SetTile(1, isOn); UpdateTexts(); } }
    public void OnLengthToggleChanged(bool isOn) { if (currentBlock != null) { currentBlock.SetTile(2, isOn); UpdateTexts(); } }

    // --- Кнопки ---
    public void ToggleMirror()
    {
        if (currentBlock != null) currentBlock.ToggleMirrored();
    }

    public void DeleteModel()
    {
        if (currentlySelectedModel != null)
        {
            Destroy(currentlySelectedModel);
            ClosePanel();
        }
    }

    public void ClosePanel()
    {
        gameObject.SetActive(false);
    }

    public void ApplyMaterial(Material mat, int index)
    {
        if (currentBlock != null)
            currentBlock.SetMaterial(mat, index);
    }

    private void UpdateTexts()
    {
        if (currentBlock == null) return;
        Vector3 size = currentBlock.GetSize();
        if (widthText != null) widthText.text = size.x.ToString("F2");
        if (heightText != null) heightText.text = size.y.ToString("F2");
        if (lengthText != null) lengthText.text = size.z.ToString("F2");
    }
}
