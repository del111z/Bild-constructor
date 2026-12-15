using UnityEngine;
using UnityEngine.UI;

/// <summary>Окно справки, встроенное в меню конструктора.</summary>
public class HelpOverlay
{
    private readonly RectTransform _canvas;
    private readonly RectTransform _button;
    private readonly Image _buttonImage;
    private readonly RectTransform _tooltip;
    private readonly RectTransform _window;
    private readonly RectTransform _closeButton;
    private readonly Image _closeImage;
    private bool _isOpen;

    private static Sprite _circleSprite;

    private const string HelpText =
        "<b>ДЛЯ ТЕХ, У КОГО ЛАПКИ</b>\n" +
        "• Ходить: левый стик.\n" +
        "• Летать: левый курок — вверх, левый Grip — вниз.\n" +
        "• Тыкать и выбирать: правый курок.\n" +
        "• Позвать основное меню: X.\n" +
        "• Позвать дополнительное меню редактирования: выбрать блок и нажать X.\n\n" +
        "<b>КАК ПРИРУЧИТЬ ОБЪЕКТ НА СЦЕНЕ</b>\n" +
        "• Выбрать: правый курок. Если объект обвёлся рамкой, он готов слушать команды.\n" +
        "• Отменить выбор: повторно нажать правым курком на объект или в пустое пространство.\n" +
        "• Удалить объект: выбрать его и нажать A.\n" +
        "• Растянуть: выбрать объект, навести луч на нужный шарик, зажать правый Grip и тянуть.\n" +
        "• Повернуть: выбрать объект и наклонить правый стик в нужную сторону. Поворот происходит вокруг вертикальной оси с шагом 30 градусов.\n\n" +
        "<b>КАК ОХОТИТЬСЯ НА ПРИВИДЕНИЙ</b>\n" +
        "• Призрак появляется сразу после выбора объекта в меню и закрепляется на конце луча.\n" +
        "• Изгнать призрака: нажать Y.\n" +
        "• Если призрак подсвечен красным, место ему не подходит: возможно, платформа не подходит для этого объекта или он пересекается с другим объектом. Когда красная подсветка исчезнет, объект можно поставить правым курком.\n" +
        "• Повернуть призрака: правый стик поворачивает блок вокруг вертикальной оси с шагом 30 градусов.\n\n" +
        "<b>КАК ПРИРУЧИТЬ ОСНОВНОЕ МЕНЮ</b>\n" +
        "• Позвать: нажать X, пока не выбран какой-либо блок.\n" +
        "• Выбрать категорию и объект: навести луч и нажать правый курок.\n" +
        "• Перемещение меню: меню следует за вами по горизонтали и вертикали на расстоянии двух попугаев. Если мешает, его можно подвинуть за ручку под ним.\n" +
        "• Переместить за ручку: навести луч и зажать правый курок.\n" +
        "• Закрыть: нажать X на контроллере или кнопку «Закрыть» в меню.\n" +
        "• Описание блоков: при выборе объекта справа открываются его изображение и краткое описание. Там указано, где объект можно размещать, например только на стене. Если платформа не подходит, объект подсветится красным и не установится.\n" +
        "• Строительство: после выбора объекта появится кнопка «Строить». Нажмите её — меню закроется, а на конце луча появится призрак выбранного объекта. Его можно поставить только один раз.\n\n" +
        "<b>КАК ПРИРУЧИТЬ ДОПОЛНИТЕЛЬНОЕ МЕНЮ РЕДАКТИРОВАНИЯ</b>\n" +
        "• Позвать: выбрать нужный блок и нажать X.\n" +
        "• Перемещение меню: дополнительное меню следует за вами по горизонтали и вертикали на расстоянии двух попугаев. Если мешает, его можно подвинуть за ручку под ним.\n" +
        "• Переместить за ручку: навести луч и зажать правый курок.\n" +
        "• Закрыть: нажать X на контроллере или кнопку «Закрыть» в дополнительном меню.\n" +
        "• Заменить объект на похожий: если у объекта есть похожая модель в его категории, её можно выбрать на вкладке «Похожие модели».\n" +
        "• Заменить цвет или материал: выбрать нужный вариант на соответствующей вкладке.\n" +
        "• Отразить: нажать кнопку отражения, чтобы отразить объект по выбранной оси.\n" +
        "• Переместить: нажать кнопку «Переместить». Меню закроется, объект станет призраком, и его можно будет поставить в новом месте правым курком. Все изменения сохранятся.\n" +
        "• Применить изменения к похожим элементам: если несколько одинаковых объектов (например, квадратные окна) и одному из них изменили цвет, материал или размер, кнопка «Применить ко всем» перенесёт эти изменения на остальные.\n" +
        "• Привязка: позволяет изменить точку, к которой привязан луч. Функция пока работает не полностью — у нас тоже лапки.\n" +
        "• Изменить размеры: можно задать точный размер в дополнительном меню кнопками +/- с шагом 0,2 м или вводом числа с панели. Также можно растянуть объект обычным способом или растянуть его копиями.\n" +
        "• Растягивание копиями: три галочки отвечают за три оси. Если галочка включена, объект копируется вдоль этой оси; если выключена — объект просто растягивается.";

    public static HelpOverlay Create(RectTransform canvas, Font font, Vector2 buttonPosition,
        Vector2 windowSize, int bodyFontSize)
    {
        return new HelpOverlay(canvas, font, buttonPosition, windowSize, bodyFontSize);
    }

    private HelpOverlay(RectTransform canvas, Font font, Vector2 buttonPosition,
        Vector2 windowSize, int bodyFontSize)
    {
        _canvas = canvas;
        _button = MakeRect("HelpButton", canvas, buttonPosition, new Vector2(92, 92));
        _buttonImage = _button.gameObject.AddComponent<Image>();
        _buttonImage.sprite = GetCircleSprite();
        _buttonImage.color = new Color(0.78f, 0.84f, 0.93f, 0.78f);
        _buttonImage.raycastTarget = false;
        MakeText(_button, "?", font, 64, Color.white, TextAnchor.MiddleCenter);

        _tooltip = MakeRect("HelpTooltip", canvas, buttonPosition + new Vector2(0, 115), new Vector2(620, 86));
        Image tooltipImage = _tooltip.gameObject.AddComponent<Image>();
        tooltipImage.color = new Color(0.015f, 0.02f, 0.03f, 0.96f);
        Mainmenu.ApplyRounded(tooltipImage, 22);
        MakeText(_tooltip, "помощь тем, у кого лапки", font, 34, Color.white, TextAnchor.MiddleCenter);
        _tooltip.gameObject.SetActive(false);

        _window = MakeRect("HelpWindow", canvas, Vector2.zero, windowSize);
        Image windowImage = _window.gameObject.AddComponent<Image>();
        windowImage.color = new Color(0.025f, 0.035f, 0.055f, 0.98f);
        Mainmenu.ApplyRounded(windowImage, 48);

        RectTransform title = MakeRect("HelpTitle", _window, new Vector2(0, windowSize.y * 0.5f - 85), new Vector2(windowSize.x - 260, 100));
        MakeText(title, "ПОМОЩЬ ТЕМ, У КОГО ЛАПКИ", font, bodyFontSize + 12, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);

        _closeButton = MakeRect("HelpClose", _window, new Vector2(windowSize.x * 0.5f - 78, windowSize.y * 0.5f - 78), new Vector2(100, 82));
        _closeImage = _closeButton.gameObject.AddComponent<Image>();
        _closeImage.color = new Color(0.25f, 0.30f, 0.39f, 1f);
        Mainmenu.ApplyRounded(_closeImage, 20);
        MakeText(_closeButton, "X", font, 42, Color.white, TextAnchor.MiddleCenter);

        RectTransform body = MakeRect("HelpBody", _window, new Vector2(0, -25), new Vector2(windowSize.x - 110, windowSize.y - 245));
        Text bodyText = MakeText(body, HelpText, font, bodyFontSize, new Color(0.91f, 0.93f, 0.97f), TextAnchor.UpperLeft);
        bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        bodyText.verticalOverflow = VerticalWrapMode.Overflow;
        bodyText.lineSpacing = 1.05f;

        _window.gameObject.SetActive(false);
    }

    public void ResetHover()
    {
        if (!_isOpen)
        {
            _tooltip.gameObject.SetActive(false);
            _buttonImage.color = new Color(0.78f, 0.84f, 0.93f, 0.78f);
        }
    }

    /// <summary>Возвращает true, если луч находится над кнопкой справки или открытым окном.</summary>
    public bool HandlePointer(Vector2 localPoint, bool isDown)
    {
        if (_isOpen)
        {
            _tooltip.gameObject.SetActive(false);
            _closeImage.color = _closeButton.rect.Contains(_closeButton.InverseTransformPoint(_canvas.TransformPoint(localPoint)))
                ? new Color(0.38f, 0.46f, 0.60f, 1f)
                : new Color(0.25f, 0.30f, 0.39f, 1f);

            Vector3 worldPoint = _canvas.TransformPoint(localPoint);
            bool overClose = _closeButton.rect.Contains(_closeButton.InverseTransformPoint(worldPoint));
            if (isDown && overClose)
            {
                _isOpen = false;
                _window.gameObject.SetActive(false);
            }
            return true;
        }

        bool overButton = _button.rect.Contains(_button.InverseTransformPoint(_canvas.TransformPoint(localPoint)));
        _tooltip.gameObject.SetActive(overButton);
        _buttonImage.color = overButton
            ? new Color(0.94f, 0.96f, 1f, 1f)
            : new Color(0.78f, 0.84f, 0.93f, 0.78f);

        if (overButton && isDown)
        {
            _isOpen = true;
            _window.gameObject.SetActive(true);
        }
        return overButton;
    }

    private static RectTransform MakeRect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Text MakeText(RectTransform parent, string value, Font font, int size, Color color,
        TextAnchor anchor, FontStyle style = FontStyle.Normal)
    {
        GameObject go = new GameObject("Text", typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(24, 12);
        rect.offsetMax = new Vector2(-24, -12);
        Text text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.text = value;
        text.raycastTarget = false;
        return text;
    }

    private static Sprite GetCircleSprite()
    {
        if (_circleSprite != null) return _circleSprite;
        const int size = 64;
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f));
            byte a = (byte)(d >= 25f && d <= 29f ? 255 : 0);
            pixels[y * size + x] = new Color32(255, 255, 255, a);
        }
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        texture.Apply();
        _circleSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return _circleSprite;
    }
}
