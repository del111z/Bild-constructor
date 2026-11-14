using UnityEngine;

public class ActionCanvasProxy : MonoBehaviour
{
    public void IncreaseWidth() { if (UI.Instance != null) UI.Instance.IncreaseWidth(); }
    public void DecreaseWidth() { if (UI.Instance != null) UI.Instance.DecreaseWidth(); }
    public void IncreaseHeight() { if (UI.Instance != null) UI.Instance.IncreaseHeight(); }
    public void DecreaseHeight() { if (UI.Instance != null) UI.Instance.DecreaseHeight(); }
    public void IncreaseLength() { if (UI.Instance != null) UI.Instance.IncreaseLength(); }
    public void DecreaseLength() { if (UI.Instance != null) UI.Instance.DecreaseLength(); }

    public void ToggleMirror() { if (UI.Instance != null) UI.Instance.MirrorSelectedModel(); }
    public void DeleteModel() { if (UI.Instance != null) UI.Instance.DeleteSelectedModel(); }
    public void ClosePanel()
    {
        if (UI.Instance != null) UI.Instance.CloseModelActionPanel();
        gameObject.SetActive(false); // Скрываем сам Canvas
    }

    public void OnWidthToggleChanged(bool isOn) { if (UI.Instance != null) UI.Instance.OnWidthToggleChanged(isOn); }
    public void OnHeightToggleChanged(bool isOn) { if (UI.Instance != null) UI.Instance.OnHeightToggleChanged(isOn); }
    public void OnLengthToggleChanged(bool isOn) { if (UI.Instance != null) UI.Instance.OnLengthToggleChanged(isOn); }
}
