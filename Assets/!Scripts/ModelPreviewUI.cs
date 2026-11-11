using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ModelPreviewUI : MonoBehaviour
{
    public Image previewImage;
    public TextMeshProUGUI previewText;
    public string defaultText = "Выберите модель";

    private void Start()
    {
        HidePreview();
    }

    public void ShowPreview(Sprite modelSprite, string description)
    {
        if (previewImage != null)
        {
            previewImage.enabled = true;
            previewImage.sprite = modelSprite;
            previewImage.preserveAspect = true;
        }

        if (previewText != null)
        {
            previewText.text = description;
        }
    }

    public void HidePreview()
    {
        if (previewImage != null)
        {
            previewImage.enabled = false;
            previewImage.sprite = null;
        }

        if (previewText != null)
        {
            previewText.text = defaultText;
        }
    }
}