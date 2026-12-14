using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class SalvageMenuLayout
{
    internal static readonly Color Ink = new Color32(21, 33, 40, 252);
    internal static readonly Color Surface = new Color32(33, 50, 59, 255);
    internal static readonly Color Edge = new Color32(76, 104, 115, 255);
    internal static readonly Color Cyan = new Color32(148, 212, 219, 255);
    internal static readonly Color Gold = new Color32(239, 191, 111, 255);
    internal static readonly Color Paper = new Color32(236, 242, 240, 255);
    internal static readonly Color Muted = new Color32(170, 192, 198, 255);
    internal static readonly Color Rust = new Color32(231, 141, 128, 255);
    internal static readonly Color Brass = new Color32(75, 58, 36, 255);

    private readonly TMP_FontAsset heading, body;
    private readonly RectTransform root;
    private readonly Image shade;
    private readonly float backdropOpacity;
    private readonly Action playButtonClick;
    private readonly List<Selectable> controls = new List<Selectable>();
    private RectTransform sheet;
    private CanvasGroup group;
    private float age, pageAge;
    internal RectTransform Sheet => sheet;
    internal RectTransform Root => root;

    internal SalvageMenuLayout(TMP_FontAsset heading, TMP_FontAsset body, Action playButtonClick, string canvasName, float backdropOpacity = .76f)
    {
        this.playButtonClick = playButtonClick;
        this.backdropOpacity = backdropOpacity;
        this.heading = heading != null ? heading : TMP_Settings.defaultFontAsset;
        this.body = body != null ? body : this.heading;
        var go = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas));
        root = (RectTransform)go.transform;
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        // Menu coordinates were authored at 680 units tall in the 1080p layout.
        scaler.referenceResolution = GameUIResolution.Reference * (680f / GameUIResolution.Reference.y);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        go.AddComponent<GraphicRaycaster>();
        var backdrop = Box(root, "Dim gameplay", 0, 0, 0, 0);
        Stretch(backdrop);
        shade = backdrop.gameObject.AddComponent<Image>();
        shade.raycastTarget = true;
        go.SetActive(false);
    }

    internal void Open()
    {
        age = 0f;
        shade.color = Color.clear;
        root.gameObject.SetActive(true);
    }

    internal void Begin(float width = 1024, float height = 574, bool animate = true)
    {
        if (sheet != null)
        {
            sheet.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(sheet.gameObject);
        }
        controls.Clear();
        sheet = Box(root, "Menu page", 0, 0, width, height);
        sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(.5f, .5f);
        group = sheet.gameObject.AddComponent<CanvasGroup>();
        pageAge = animate ? 0f : .2f;
        Animate(0);
    }

    internal void SetBackdropReveal(float fraction)
    {
        age = .18f * fraction;
        shade.color = new Color(.025f, .045f, .059f, backdropOpacity * Mathf.SmoothStep(0f, 1f, fraction));
    }

    internal void Animate(float dt)
    {
        if (age >= .2f && pageAge >= .2f) return;
        age += dt;
        pageAge += dt;
        float dim = Mathf.SmoothStep(0f, 1f, age / .18f);
        shade.color = new Color(.025f, .045f, .059f, backdropOpacity * dim);
        float t = Mathf.Clamp01(pageAge / .18f);
        group.alpha = 1f - (1f - t) * (1f - t);
        sheet.anchoredPosition = new Vector2(0, -9f * (1f - group.alpha));
    }

    internal void Hide() { if (root != null) root.gameObject.SetActive(false); }

    internal void Dispose()
    {
        // Scene unload can destroy the overlay before its owner.
        if (root != null) UnityEngine.Object.Destroy(root.gameObject);
    }

    internal static RectTransform Box(RectTransform parent, string name, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    internal static Image Block(RectTransform parent, string name, float x, float y, float w, float h, Color color)
    {
        Image image = Box(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    internal static HUDPanel Plate(RectTransform parent, string name, float x, float y, float w, float h,
        Color fill, Color edge, Color accent, float cut = 12f)
    {
        var rect = Box(parent, name, x, y, w, h);
        var panel = rect.gameObject.AddComponent<HUDPanel>();
        panel.fillColor = fill;
        panel.borderColor = edge;
        panel.accentColor = accent;
        panel.accents = HUDPanel.CornerAccents.TopLeft | HUDPanel.CornerAccents.BottomRight;
        panel.accentLength = 21f;
        panel.topLeft = panel.bottomRight = cut;
        panel.topRight = panel.bottomLeft = 2f;
        panel.raycastTarget = false;
        panel.Refresh();
        return panel;
    }

    internal TextMeshProUGUI Label(RectTransform parent, string value, float x, float y, float w, float h,
        float size, Color color, bool bold = false, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var label = Box(parent, "Label", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = bold ? heading : body;
        label.text = value;
        label.richText = false;
        label.fontSize = size;
        label.alignment = align;
        label.color = color;
        label.enableWordWrapping = true;
        label.raycastTarget = false;
        return label;
    }

    internal SalvageMenuButton Key(RectTransform parent, string caption, float x, float y, float w, float h,
        Action invoke, Color fill, Color edge, bool centered = false)
    {
        var plate = Plate(parent, caption, x, y, w, h, fill, edge, edge, 7f);
        plate.raycastTarget = true;
        var label = Label(plate.rectTransform, caption, centered ? 1 : 18, 0, w - (centered ? 2 : 32), h,
            centered ? 20 : 21, Paper, true, centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
        var button = plate.gameObject.AddComponent<SalvageMenuButton>();
        button.Style(plate, label, fill, edge);
        button.onClick.AddListener(() =>
        {
            playButtonClick();
            invoke();
        });
        controls.Add(button);
        return button;
    }

    internal Slider Range(RectTransform parent, string name, float y, float min, float max, float initial,
        Func<float, string> format, Action<float> changed)
    {
        Label(parent, name, 32, y, 355, 34, 24, Paper, true);
        var value = Label(parent, format(initial), 398, y, 274, 34, 24, Gold, true, TextAlignmentOptions.MidlineRight);
        var r = Box(parent, name, 32, y + 34, 640, 38);
        // Keep the entire row draggable, including the empty side of the track.
        var hit = r.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        Block(r, "Rail", 0, 17, 640, 5, Edge);
        var fillArea = Box(r, "Fill area", 8, 17, 624, 5);
        var fill = Block(fillArea, "Fill", 0, 0, 0, 0, Cyan);
        Stretch(fill.rectTransform);
        var handleArea = Box(r, "Handle area", 8, 6, 624, 27);
        var handle = Block(handleArea, "Grip", 0, 0, 16, 0, Paper);
        handle.rectTransform.pivot = new Vector2(.5f, .5f);
        var slider = r.gameObject.AddComponent<Slider>();
        slider.targetGraphic = handle;
        var colors = slider.colors;
        colors.selectedColor = Gold;
        colors.highlightedColor = Gold;
        colors.pressedColor = Gold;
        slider.colors = colors;
        slider.direction = Slider.Direction.LeftToRight;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = true;
        slider.SetValueWithoutNotify(initial);
        slider.onValueChanged.AddListener(v => { changed(v); value.text = format(v); });
        controls.Add(slider);
        return slider;
    }

    // Keep focus inside this page even when the underlying HUD contains selectable buttons.
    internal void Wire(int railCount, Selectable first, Selectable activeRail = null)
    {
        for (int i = 0; i < controls.Count; ++i)
        {
            var control = controls[i];
            var nav = new Navigation { mode = Navigation.Mode.Explicit };
            nav.selectOnUp = controls[(i + controls.Count - 1) % controls.Count];
            nav.selectOnDown = controls[(i + 1) % controls.Count];
            if (i < railCount && railCount < controls.Count) nav.selectOnRight = controls[railCount];
            if (i >= railCount && !(control is Slider))
            {
                nav.selectOnLeft = i > railCount ? controls[i - 1] : activeRail;
                if (i + 1 < controls.Count) nav.selectOnRight = controls[i + 1];
            }
            control.navigation = nav;
        }
        if (first != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
    }

    internal int Count => controls.Count;

    internal void WireAvailable(Selectable first)
    {
        var available = controls.FindAll(c => c.isActiveAndEnabled && c.IsInteractable());
        for (int i = 0; i < available.Count; i++)
        {
            var previous = available[(i + available.Count - 1) % available.Count];
            var next = available[(i + 1) % available.Count];
            available[i].navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnLeft = previous, selectOnUp = previous, selectOnRight = next, selectOnDown = next };
        }
        if (first != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
    }

    internal void ForgetControlsAfter(int count)
    {
        controls.RemoveRange(count, controls.Count - count);
    }

    internal void StepFocus(int direction)
    {
        if (EventSystem.current == null || controls.Count == 0) return;
        GameObject selected = EventSystem.current.currentSelectedGameObject;
        int i = controls.FindIndex(control => control.gameObject == selected);
        for (int step = 0; step < controls.Count; step++)
        {
            i = (i + controls.Count + direction) % controls.Count;
            if (!controls[i].isActiveAndEnabled || !controls[i].IsInteractable()) continue;
            EventSystem.current.SetSelectedGameObject(controls[i].gameObject);
            break;
        }
    }
}
