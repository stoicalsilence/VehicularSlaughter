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

    internal MenuScreens Screens { get; }
    private readonly Action playButtonClick;
    private readonly List<Selectable> controls = new List<Selectable>();
    private MenuCanvas current;
    private bool sceneOwned;
    private Vector2 restingPosition;
    private Color backdrop;
    private float age, pageAge;

    internal SalvageMenuLayout(MenuScreens screens, Action playButtonClick)
    {
        Screens = screens;
        this.playButtonClick = playButtonClick;
    }

    // Scene canvases keep their Inspector overrides and listeners across visits.
    internal void Attach(MenuCanvas canvas)
    {
        sceneOwned = true;
        SetCanvas(canvas);
        current.gameObject.SetActive(true);
    }

    private void SetCanvas(MenuCanvas canvas)
    {
        current = canvas;
        restingPosition = ((RectTransform)canvas.page.transform).anchoredPosition;
        backdrop = canvas.backdrop.color;
    }

    internal void Open(bool animate = true)
    {
        age = 0f;
        if (!sceneOwned) return;
        current.gameObject.SetActive(true);
        pageAge = animate ? 0f : .2f;
        Animate(0);
    }

    // Shared menus replace the previous page, including its event listeners.
    internal T Begin<T>(T prefab, bool animate = true) where T : MenuCanvas
    {
        Dispose();
        controls.Clear();
        var view = UnityEngine.Object.Instantiate(prefab);
        SetCanvas(view);
        pageAge = animate ? 0f : .2f;
        Animate(0);
        return view;
    }

    internal void SetBackdropReveal(float fraction)
    {
        age = .18f * fraction;
        Color color = backdrop;
        color.a *= Mathf.SmoothStep(0f, 1f, fraction);
        current.backdrop.color = color;
    }

    internal void Animate(float dt)
    {
        if (current == null || (age >= .18f && pageAge >= .2f)) return;
        SetBackdropReveal(Mathf.Min(1f, (age + dt) / .18f));
        pageAge += dt;
        float t = Mathf.Clamp01(pageAge / .18f);
        current.page.alpha = 1f - (1f - t) * (1f - t);
        ((RectTransform)current.page.transform).anchoredPosition =
            restingPosition + Vector2.down * (9f * (1f - current.page.alpha));
    }

    internal void Hide()
    {
        if (current != null) current.gameObject.SetActive(false);
    }

    internal void Dispose()
    {
        if (current == null) return;
        Hide();
        if (!sceneOwned) UnityEngine.Object.Destroy(current.gameObject);
        current = null;
        sceneOwned = false;
    }

    internal SalvageMenuButton Bind(SalvageMenuButton button, Action invoke)
    {
        button.onClick.AddListener(() =>
        {
            playButtonClick?.Invoke();
            invoke();
        });
        Track(button);
        return button;
    }

    internal void Track(Selectable control)
    {
        if (control.gameObject.activeInHierarchy) controls.Add(control);
    }

    internal TextMeshProUGUI Toggle(SalvageMenuButton button, Func<bool> read, Action<bool> set,
        Func<bool, string> format = null)
    {
        var label = button.GetComponent<MenuToggle>().value;
        if (format == null) format = on => on ? "ON" : "OFF";
        label.text = format(read());
        Bind(button, () =>
        {
            set(!read());
            label.text = format(read());
        });
        return label;
    }

    internal Slider Range(Slider slider, float min, float max, float initial,
        Func<float, string> format, Action<float> changed)
    {
        var value = slider.GetComponent<MenuRange>().value;
        slider.minValue = min;
        slider.maxValue = max;
        slider.SetValueWithoutNotify(initial);
        value.text = format(initial);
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
