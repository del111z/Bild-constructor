using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>Кнопка помощи и отдельное прокручиваемое окно справки для world-space меню.</summary>
public class HelpOverlay
{
    private readonly RectTransform _menuCanvas;
    private readonly RectTransform _popupCanvasRect;
    private readonly RectTransform _button;
    private readonly Image _buttonImage;
    private readonly RectTransform _tooltip;
    private readonly RectTransform _window;
    private readonly RectTransform _closeButton;
    private readonly Image _closeImage;
    private readonly RectTransform _viewport;
    private readonly RectTransform _content;
    private readonly float _scrollSpeed;
    private bool _isOpen;
    private float _scrollOffset;
    private float _maxScroll;

    private static Sprite _circleSprite;

    private sealed class HelpSection
    {
        public readonly string title;
        public readonly string[] bullets;

        public HelpSection(string title, params string[] bullets)
        {
            this.title = title;
            this.bullets = bullets;
        }
    }

    private static readonly HelpSection[] Sections =
    {
        new HelpSection("КАК ПОЛЬЗОВАТЬСЯ МЕНЮ",
            "Листай правым стиком. Главное, не вылезай за пределы."),

        new HelpSection("ДЛЯ ТЕХ, У КОГО ЛАПКИ",
            "Ходить: левый стик.",
            "Летать: левый курок — вверх, левый Grip — вниз.",
            "Тыкать и выбирать: правый курок.",
            "Позвать основное меню: X.",
            "Позвать дополнительное меню редактирования: выбрать блок и нажать X."),

        new HelpSection("КАК ПРИРУЧИТЬ ОБЪЕКТ НА СЦЕНЕ",
            "Выбрать: правый курок. Если объект обвёлся рамкой, он готов слушать команды.",
            "Отменить выбор: повторно нажать правым курком на объект или в пустое пространство.",
            "Удалить объект: выбрать его и нажать A.",
            "Растянуть: выбрать объект, навести луч на нужный шарик, зажать правый Grip и тянуть.",
            "Повернуть: выбрать объект и наклонить правый стик в нужную сторону. Поворот происходит вокруг вертикальной оси с шагом 30 градусов."),

        new HelpSection("КАК ОХОТИТЬСЯ НА ПРИВИДЕНИЙ",
            "Призрак появляется сразу после выбора объекта в меню и закрепляется на конце луча.",
            "Изгнать призрака: нажать Y.",
            "Если призрак подсвечен красным, место ему не подходит: возможно, платформа не подходит для этого объекта или он пересекается с другим объектом. Когда красная подсветка исчезнет, объект можно поставить правым курком.",
            "Повернуть призрака: правый стик поворачивает блок вокруг вертикальной оси с шагом 30 градусов."),

        new HelpSection("КАК ПРИРУЧИТЬ ОСНОВНОЕ МЕНЮ",
            "Позвать: нажать X, пока не выбран какой-либо блок.",
            "Выбрать категорию и объект: навести луч и нажать правый курок.",
            "Перемещение меню: меню следует за вами по горизонтали и вертикали на расстоянии двух попугаев. Если мешает, его можно подвинуть за ручку под ним.",
            "Переместить за ручку: навести луч и зажать правый курок.",
            "Закрыть: нажать X на контроллере или кнопку «Закрыть» в меню.",
            "Описание блоков: при выборе объекта справа открываются его изображение и краткое описание. Там указано, где объект можно размещать, например только на стене. Если платформа не подходит, объект подсветится красным и не установится.",
            "Строительство: после выбора объекта появится кнопка «Строить». Нажмите её — меню закроется, а на конце луча появится призрак выбранного объекта. Его можно поставить только один раз. В дальнейшем можно добавить быстрое строительство — за 4 попугая."),

        new HelpSection("КАК ПРИРУЧИТЬ ДОПОЛНИТЕЛЬНОЕ МЕНЮ РЕДАКТИРОВАНИЯ",
            "Позвать: выбрать нужный блок и нажать X.",
            "Перемещение меню: дополнительное меню следует за вами по горизонтали и вертикали на расстоянии двух попугаев. Если мешает, его можно подвинуть за ручку под ним.",
            "Переместить за ручку: навести луч и зажать правый курок.",
            "Закрыть: нажать X на контроллере или кнопку «Закрыть» в дополнительном меню.",
            "Заменить объект на похожий: если у объекта есть похожая модель в его категории, её можно выбрать на вкладке «Похожие модели».",
            "Заменить цвет или материал: выбрать нужный вариант на соответствующей вкладке.",
            "Отразить: нажать кнопку отражения, чтобы отразить объект по выбранной оси.",
            "Переместить: нажать кнопку «Переместить». Меню закроется, объект станет призраком, и его можно будет поставить в новом месте правым курком. Все изменения сохранятся.",
            "Применить изменения к похожим элементам: если несколько одинаковых объектов (например, квадратные окна) и одному из них изменили цвет, материал или размер, кнопка «Применить ко всем» перенесёт эти изменения на остальные.",
            "Привязка: позволяет изменить точку, к которой привязан луч. Функция пока работает не полностью — у нас тоже лапки.",
            "Изменить размеры: можно задать точный размер в дополнительном меню кнопками +/- с шагом 0,2 м или вводом числа с панели. Также можно растянуть объект обычным способом или растянуть его копиями.",
            "Растягивание копиями: три галочки отвечают за три оси. Если галочка включена, объект копируется вдоль этой оси; если выключена — объект просто растягивается.")
    };

    public static HelpOverlay Create(RectTransform menuCanvas, Font font, Vector2 buttonPosition,
        Vector2 windowSize, int bodyFontSize, Color panelColor, float scrollSpeed = 900f)
    {
        return new HelpOverlay(menuCanvas, font, buttonPosition, windowSize, bodyFontSize, panelColor, scrollSpeed);
    }

    private HelpOverlay(RectTransform menuCanvas, Font font, Vector2 buttonPosition,
        Vector2 requestedWindowSize, int bodyFontSize, Color panelColor, float scrollSpeed)
    {
        _menuCanvas = menuCanvas;
        _scrollSpeed = scrollSpeed;

        // Кнопка и подпись остаются на исходном canvas — их внешний вид не меняется.
        _button = MakeRect("HelpButton", menuCanvas, buttonPosition, new Vector2(92, 92));
        _buttonImage = _button.gameObject.AddComponent<Image>();
        _buttonImage.sprite = GetCircleSprite();
        _buttonImage.color = new Color(0.78f, 0.84f, 0.93f, 0.78f);
        _buttonImage.raycastTarget = false;
        MakeText(_button, "?", font, 64, Color.white, TextAnchor.MiddleCenter);

        _tooltip = MakeRect("HelpTooltip", menuCanvas, buttonPosition + new Vector2(0, 115), new Vector2(620, 86));
        Image tooltipImage = _tooltip.gameObject.AddComponent<Image>();
        tooltipImage.color = new Color(0.015f, 0.02f, 0.03f, 0.96f);
        Mainmenu.ApplyRounded(tooltipImage, 22);
        MakeText(_tooltip, "помощь тем, у кого лапки", font, 34, Color.white, TextAnchor.MiddleCenter);
        _tooltip.gameObject.SetActive(false);

        // Справка живёт на собственном World Space Canvas, дочернем меню.
        GameObject popupCanvasObject = new GameObject(
            "HelpOverlay_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        _popupCanvasRect = popupCanvasObject.GetComponent<RectTransform>();
        _popupCanvasRect.SetParent(menuCanvas, false);
        _popupCanvasRect.anchorMin = _popupCanvasRect.anchorMax = _popupCanvasRect.pivot = new Vector2(0.5f, 0.5f);
        _popupCanvasRect.localRotation = Quaternion.identity;
        _popupCanvasRect.localScale = Vector3.one;

        Canvas popupCanvas = popupCanvasObject.GetComponent<Canvas>();
        popupCanvas.renderMode = RenderMode.WorldSpace;
        popupCanvas.overrideSorting = true;
        popupCanvas.sortingOrder = 50;
        popupCanvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;

        float popupWidth = menuCanvas.rect.width * 0.5f;
        float popupHeight = Mathf.Min(requestedWindowSize.y, menuCanvas.rect.height * 0.92f);
        Vector2 windowSize = new Vector2(popupWidth, popupHeight);

        // Справка — соседняя створка основного меню: один родитель и одна система движения.
        // Canvas имеет размер самого окна и расположен справа за пределами основного Canvas.
        const float sideGap = 55f;
        _popupCanvasRect.sizeDelta = windowSize;
        _popupCanvasRect.anchoredPosition3D = new Vector3(
            menuCanvas.rect.width * 0.5f + popupWidth * 0.5f + sideGap, 0f, 0f);

        _window = MakeRect("HelpWindow", _popupCanvasRect, Vector2.zero, windowSize);
        Image windowImage = _window.gameObject.AddComponent<Image>();
        windowImage.color = panelColor;
        Mainmenu.ApplyRounded(windowImage, 48);
        windowImage.raycastTarget = false;

        RectTransform title = MakeRect("HelpTitle", _window,
            new Vector2(0, windowSize.y * 0.5f - 76), new Vector2(windowSize.x - 230, 92));
        MakeText(title, "ПОМОЩЬ ТЕМ, У КОГО ЛАПКИ", font, bodyFontSize + 4,
            Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);

        _closeButton = MakeRect("HelpClose", _window,
            new Vector2(windowSize.x * 0.5f - 68, windowSize.y * 0.5f - 68), new Vector2(82, 72));
        _closeImage = _closeButton.gameObject.AddComponent<Image>();
        _closeImage.color = new Color(0.25f, 0.30f, 0.39f, 1f);
        Mainmenu.ApplyRounded(_closeImage, 20);
        MakeText(_closeButton, "X", font, Mathf.Max(30, bodyFontSize - 4), Color.white, TextAnchor.MiddleCenter);

        float viewportHeight = windowSize.y - 245f;
        _viewport = MakeRect("HelpViewport", _window, new Vector2(0, -112),
            new Vector2(windowSize.x - 70, viewportHeight));
        _viewport.gameObject.AddComponent<RectMask2D>();

        _content = MakeRect("HelpContent", _viewport, Vector2.zero,
            new Vector2(windowSize.x - 110, 100));
        _content.anchorMin = _content.anchorMax = new Vector2(0.5f, 1f);
        _content.pivot = new Vector2(0.5f, 1f);

        BuildSections(font, bodyFontSize, windowSize.x - 110, panelColor);
        _window.gameObject.SetActive(false);
    }

    private void BuildSections(Font font, int bodyFontSize, float contentWidth, Color panelColor)
    {
        float cursorY = 0f;
        float cardWidth = contentWidth;
        float textWidth = cardWidth - 72f;

        for (int i = 0; i < Sections.Length; i++)
        {
            HelpSection section = Sections[i];
            string bulletText = string.Empty;
            for (int j = 0; j < section.bullets.Length; j++)
            {
                if (j > 0) bulletText += "\n\n";
                bulletText += "•  " + section.bullets[j];
            }

            float headingHeight = Mathf.Max(70f,
                MeasureTextHeight(section.title, font, bodyFontSize + 4,
                    textWidth - 48f, FontStyle.Bold) + 32f);

            float bodyHeight = MeasureTextHeight(bulletText, font, bodyFontSize, textWidth - 48f);
            float sectionHeight = headingHeight + bodyHeight + 52f;
            RectTransform card = MakeRect("HelpSection_" + i, _content,
                new Vector2(0, -cursorY), new Vector2(cardWidth, sectionHeight));
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
            card.pivot = new Vector2(0.5f, 1f);

            Image cardImage = card.gameObject.AddComponent<Image>();
            cardImage.color = new Color(
                Mathf.Clamp01(panelColor.r + 0.055f),
                Mathf.Clamp01(panelColor.g + 0.065f),
                Mathf.Clamp01(panelColor.b + 0.085f), 0.92f);
            Mainmenu.ApplyRounded(cardImage, 28);
            cardImage.raycastTarget = false;

            RectTransform heading = MakeTopRect("SectionTitle", card,
                new Vector2(0, -14), new Vector2(textWidth, headingHeight));
            MakeText(heading, section.title, font, bodyFontSize + 4,
                Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);

            RectTransform divider = MakeTopRect("SectionDivider", card,
                new Vector2(0, -(headingHeight + 10f)), new Vector2(textWidth, 3));
            Image dividerImage = divider.gameObject.AddComponent<Image>();
            dividerImage.color = new Color(0.65f, 0.73f, 0.85f, 0.45f);
            dividerImage.raycastTarget = false;

            RectTransform body = MakeTopRect("SectionText", card,
                new Vector2(0, -(headingHeight + 30f)), new Vector2(textWidth, bodyHeight + 12f));
            Text bodyText = MakeText(body, bulletText, font, bodyFontSize,
                Color.white, TextAnchor.UpperLeft);
            bodyText.lineSpacing = 1.12f;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.rectTransform.offsetMin = new Vector2(8f, 8f);
            bodyText.rectTransform.offsetMax = new Vector2(-8f, -8f);

            cursorY += sectionHeight + 22f;
        }

        _maxScroll = Mathf.Max(0f, cursorY - 22f - _viewport.rect.height);
        _content.sizeDelta = new Vector2(contentWidth, cursorY);
        _content.anchoredPosition = Vector2.zero;
    }

    private static float MeasureTextHeight(
      string value,
      Font font,
      int fontSize,
      float width,
      FontStyle style = FontStyle.Normal)
    {
        TextGenerationSettings settings = new TextGenerationSettings
        {
            font = font,
            fontSize = fontSize,
            fontStyle = style,
            textAnchor = TextAnchor.UpperLeft,
            generationExtents = new Vector2(width, 100000f),
            pivot = new Vector2(0f, 1f),
            richText = false,
            lineSpacing = 1.12f,
            resizeTextForBestFit = false,
            resizeTextMinSize = fontSize,
            resizeTextMaxSize = fontSize,
            horizontalOverflow = HorizontalWrapMode.Wrap,
            verticalOverflow = VerticalWrapMode.Overflow,
            updateBounds = true,
            scaleFactor = 1f,
            alignByGeometry = false
        };

        TextGenerator generator = new TextGenerator();
        return generator.GetPreferredHeight(value, settings) + 8f;
    }

    public void ResetHover()
    {
        if (!_isOpen)
        {
            _tooltip.gameObject.SetActive(false);
            _buttonImage.color = new Color(0.78f, 0.84f, 0.93f, 0.78f);
        }
    }

    public void Close()
    {
        _isOpen = false;
        _window.gameObject.SetActive(false);
        _tooltip.gameObject.SetActive(false);
        _buttonImage.color = new Color(0.78f, 0.84f, 0.93f, 0.78f);
        _scrollOffset = 0f;
        _content.anchoredPosition = Vector2.zero;
    }

    /// <summary>
    /// Обрабатывает луч, пока справка открыта. Проверяется отдельная плоскость справки,
    /// а не границы основного меню. Возвращает true, если луч находится над справкой
    /// либо если справка закрылась по нажатию вне неё (чтобы это нажатие не прошло дальше).
    /// </summary>
    public bool HandleOpenRay(Ray ray, bool isDown, out float hitDistance)
    {
        hitDistance = -1f;
        if (!_isOpen)
        {
            return false;
        }

        Plane helpPlane = new Plane(_popupCanvasRect.forward, _popupCanvasRect.position);
        bool hitPlane = helpPlane.Raycast(ray, out float distanceToHit) && distanceToHit >= 0f;
        bool overCanvas = false;
        Vector3 worldPoint = Vector3.zero;

        if (hitPlane)
        {
            worldPoint = ray.GetPoint(distanceToHit);
            Vector3 localPoint = _popupCanvasRect.InverseTransformPoint(worldPoint);
            overCanvas = _popupCanvasRect.rect.Contains(localPoint);
        }

        if (!overCanvas)
        {
            if (isDown)
            {
                Close();
                return true;
            }
            return false;
        }

        hitDistance = distanceToHit;
        bool overClose = _closeButton.rect.Contains(_closeButton.InverseTransformPoint(worldPoint));
        bool overViewport = _viewport.rect.Contains(_viewport.InverseTransformPoint(worldPoint));

        _closeImage.color = overClose
            ? new Color(0.38f, 0.46f, 0.60f, 1f)
            : new Color(0.25f, 0.30f, 0.39f, 1f);

        if (overViewport)
        {
            ReadRightStick(out Vector2 stick);
            if (Mathf.Abs(stick.y) > 0.15f)
            {
                _scrollOffset = Mathf.Clamp(
                    _scrollOffset + stick.y * _scrollSpeed * Time.unscaledDeltaTime,
                    0f, _maxScroll);
                _content.anchoredPosition = new Vector2(0f, _scrollOffset);
            }
        }

        if (isDown && overClose)
        {
            Close();
        }

        return true;
    }

    /// <summary>Возвращает true, если кнопка помощи на основном меню нажата или наведена.</summary>
    public bool HandlePointer(Vector2 localPoint, bool isDown)
    {
        Vector3 worldPoint = _menuCanvas.TransformPoint(localPoint);

        if (_isOpen)
        {
            // Открытая справка обрабатывается методом HandleOpenRay по собственной плоскости.
            return true;
        }

        bool overButton = _button.rect.Contains(_button.InverseTransformPoint(worldPoint));
        _tooltip.gameObject.SetActive(overButton);
        _buttonImage.color = overButton
            ? new Color(0.94f, 0.96f, 1f, 1f)
            : new Color(0.78f, 0.84f, 0.93f, 0.78f);

        if (overButton && isDown)
        {
            _isOpen = true;
            _scrollOffset = 0f;
            _content.anchoredPosition = Vector2.zero;
            _window.gameObject.SetActive(true);
        }
        return overButton;
    }

    private static void ReadRightStick(out Vector2 value)
    {
        value = Vector2.zero;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (device.isValid)
        {
            device.TryGetFeatureValue(CommonUsages.primary2DAxis, out value);
        }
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

    private static RectTransform MakeTopRect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        RectTransform rect = MakeRect(name, parent, position, size);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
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
