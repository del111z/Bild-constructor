using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;

public class PreviewData : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("Данные для превью")]
    public Sprite previewImage;
    [TextArea] public string description;

    [Header("Ссылка на окно превью")]
    public ModelPreviewUI previewUI;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (previewUI != null)
            previewUI.ShowPreview(previewImage, description);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (previewUI != null)
            previewUI.HidePreview();
    }
}
