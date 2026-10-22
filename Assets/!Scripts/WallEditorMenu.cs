using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

// Меню стены по эскизу: «Объект», длина/ширина/высота с кнопками −/+, варианты материалов и цветов, крестик.
// Собирается из кода и появляется перед игроком, поэтому работает и в VR. Нажатия передаёт WallEditor.
public class WallEditorMenu : MonoBehaviour
{
    [Serializable]
    public class MaterialOption
    {
        public string name;
        public Material material;
    }

    [Header("Empty = materials from Resources/WallMaterials")]
    public List<MaterialOption> materials = new List<MaterialOption>();
    public List<Color> colors = new List<Color>();

    // Светлое непрозрачное меню с контрастными кнопками, чтобы не сливалось со сценой
    private static readonly Color PanelColor = new Color(0.96f, 0.96f, 0.97f);
    private static readonly Color BoxColor = new Color(0.86f, 0.88f, 0.92f);
    private static readonly Color ButtonColor = new Color(0.16f, 0.42f, 0.85f);
    private static readonly Color TextColor = new Color(0.1f, 0.12f, 0.16f);
    private static readonly string[] SizeLabels = { "Длина", "Ширина", "Высота" };
    private static readonly int[] SizeAxes = { 0, 2, 1 };// оси стены: X — длина, Z — ширина, Y — высота

    private GameObject canvasObject;
    private BoxCollider menuCollider;
    private readonly Dictionary<Image, Action> buttons = new Dictionary<Image, Action>();
    private Image hoveredButton;
    private Text nameText;
    private readonly Text[] sizeTexts = new Text[3];
    private Wall wall;

    private void Awake()
    {
        if (materials.Count == 0)
        {
            foreach (Material material in Resources.LoadAll<Material>("WallMaterials"))
            {
                materials.Add(new MaterialOption { name = material.name, material = material });
            }
        }

        BuildMenu();
        canvasObject.SetActive(false);
    }

    public bool Owns(Collider hitCollider)
    {
        return hitCollider == menuCollider;
    }

    public void Open(Wall newWall)
    {
        if (wall != null) wall.Changed -= Refresh;
        wall = newWall;
        wall.Changed += Refresh;

        // ставим меню перед камерой
        Transform cam = Camera.main.transform;
        Vector3 forward = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        canvasObject.transform.position = cam.position + forward * 1.2f + Vector3.down * 0.2f;
        canvasObject.transform.rotation = Quaternion.LookRotation(forward);
        canvasObject.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        if (wall != null) wall.Changed -= Refresh;
        wall = null;
        canvasObject.SetActive(false);
    }

    // worldPoint — куда луч попал в меню (null — мимо меню): подсветка кнопки и нажатие
    public void Point(Vector3? worldPoint, bool pressedThisFrame)
    {
        if (hoveredButton != null) hoveredButton.color = ButtonColor;
        hoveredButton = null;
        if (worldPoint == null || !canvasObject.activeSelf) return;

        foreach (KeyValuePair<Image, Action> button in buttons)
        {
            RectTransform rect = button.Key.rectTransform;
            if (!rect.rect.Contains(rect.InverseTransformPoint(worldPoint.Value))) continue;

            hoveredButton = button.Key;
            hoveredButton.color = Color.Lerp(ButtonColor, Color.white, 0.35f);
            if (pressedThisFrame) button.Value();
            return;
        }
    }

    private void Refresh()
    {
        if (wall == null) return;
        nameText.text = wall.name;
        for (int row = 0; row < sizeTexts.Length; row++)
        {
            sizeTexts[row].text = wall.Size[SizeAxes[row]].ToString("0.0#", CultureInfo.InvariantCulture) + " м";
        }
    }

    private void ChangeSize(int row, int direction)
    {
        Vector3 size = wall.Size;
        size[SizeAxes[row]] += direction * wall.GridStep;
        wall.SetSize(size);
    }

    // Координаты элементов — в пикселях от левого верхнего угла, 1 пиксель = 1 мм
    private void BuildMenu()
    {
        canvasObject = new GameObject("WallEditorMenu", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);
        canvasObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        canvasObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;// чётче текст
        RectTransform root = (RectTransform)canvasObject.transform;
        root.sizeDelta = new Vector2(700f, 500f);
        root.localScale = Vector3.one * 0.001f;
        menuCollider = canvasObject.AddComponent<BoxCollider>();// чтобы луч упирался в меню
        menuCollider.size = new Vector3(700f, 500f, 10f);

        Image panel = CreateImage(root, 0, 0, 700, 500, PanelColor);
        CreateText(panel, 24, 12, 560, 48, "Редактирование стены", 30);
        CreateButton(panel, 628, 12, 48, 48, "×", Close);

        Image objectBox = CreateImage(panel, 24, 76, 250, 200, BoxColor);
        CreateText(objectBox, 16, 10, 218, 30, "Объект", 22);
        nameText = CreateText(objectBox, 16, 50, 218, 130, "", 28);

        for (int row = 0; row < SizeLabels.Length; row++)
        {
            int currentRow = row;// отдельная переменная для лямбд
            float y = 82 + row * 66;
            Image field = CreateImage(panel, 294, y, 150, 54, Color.white);
            sizeTexts[row] = CreateText(field, 0, 0, 150, 54, "", 28, TextAnchor.MiddleCenter);
            CreateButton(panel, 452, y, 54, 54, "−", () => ChangeSize(currentRow, -1));
            CreateButton(panel, 514, y, 54, 54, "+", () => ChangeSize(currentRow, 1));
            CreateText(panel, 580, y, 100, 54, SizeLabels[row], 24);
        }

        Image optionsBox = CreateImage(panel, 24, 296, 652, 184, BoxColor);
        CreateText(optionsBox, 16, 8, 620, 28, "Варианты материалов и цветов", 22);
        for (int i = 0; i < materials.Count; i++)
        {
            MaterialOption option = materials[i];
            Image button = CreateButton(optionsBox, 16 + i * 125, 44, 115, 64, "", () => wall.SetMaterial(option.material));
            if (option.material != null && option.material.mainTexture != null)// превью текстуры
            {
                RawImage preview = CreateRect(button, 4, 4, 107, 56).AddComponent<RawImage>();
                preview.texture = option.material.mainTexture;
            }
            CreateImage(button, 4, 36, 107, 24, new Color(0f, 0f, 0f, 0.55f));
            CreateText(button, 4, 36, 107, 24, option.name, 18, TextAnchor.MiddleCenter, Color.white);
        }
        for (int i = 0; i < colors.Count; i++)
        {
            Color color = colors[i];
            Image button = CreateButton(optionsBox, 16 + i * 62, 122, 52, 52, "", () => wall.SetColor(color));
            CreateImage(button, 4, 4, 44, 44, color);
        }
    }

    private Image CreateButton(Component parent, float x, float y, float width, float height, string label, Action onClick)
    {
        Image button = CreateImage(parent, x, y, width, height, ButtonColor);
        CreateText(button, 0, 0, width, height, label, 30, TextAnchor.MiddleCenter, Color.white);
        buttons.Add(button, onClick);
        return button;
    }

    private static Image CreateImage(Component parent, float x, float y, float width, float height, Color color)
    {
        Image image = CreateRect(parent, x, y, width, height).AddComponent<Image>();
        image.color = color;
        return image;
    }

    private static Text CreateText(Component parent, float x, float y, float width, float height, string value, int fontSize,
        TextAnchor alignment = TextAnchor.MiddleLeft, Color? color = null)
    {
        Text text = CreateRect(parent, x, y, width, height).AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color ?? TextColor;
        return text;
    }

    private static GameObject CreateRect(Component parent, float x, float y, float width, float height)
    {
        RectTransform rect = new GameObject("UI", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect.gameObject;
    }
}
