using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

/// <summary>Shares the HUD's chamfered geometry and animates uGUI pointer and keyboard states.</summary>
public sealed class SalvageMenuButton : Button
{
    private HUDPanel plate;
    private TextMeshProUGUI label;
    private Color rest, rim;
    private float focusAmount, pressAmount;
    private bool focused, pressed;
    internal System.Action<int> HorizontalStep { get; set; }

    public override void OnMove(AxisEventData eventData)
    {
        if (HorizontalStep != null && (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right))
        {
            HorizontalStep(eventData.moveDir == MoveDirection.Left ? -1 : 1);
            eventData.Use();
            return;
        }
        base.OnMove(eventData);
    }

    public void Style(HUDPanel panel, TextMeshProUGUI text, Color fill, Color edge)
    {
        plate = panel;
        label = text;
        targetGraphic = plate;
        transition = Transition.None;
        SetPalette(fill, edge);
    }

    internal void SetPalette(Color fill, Color edge)
    {
        rest = fill;
        rim = edge;
        plate.accentColor = edge;
        Paint();
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        focused = state == SelectionState.Highlighted || state == SelectionState.Selected;
        pressed = state == SelectionState.Pressed;
        if (!instant || plate == null) return;
        focusAmount = focused ? 1f : 0f;
        pressAmount = pressed ? 1f : 0f;
        Paint();
    }

    private void Update()
    {
        float focus = Mathf.MoveTowards(focusAmount, focused || pressed ? 1f : 0f, Time.unscaledDeltaTime * 10f);
        float press = Mathf.MoveTowards(pressAmount, pressed ? 1f : 0f, Time.unscaledDeltaTime * 16f);
        if (focus == focusAmount && press == pressAmount) return;
        focusAmount = focus;
        pressAmount = press;
        Paint();
    }

    private void Paint()
    {
        plate.fillColor = Color.Lerp(rest, Color.Lerp(rest, rim, .42f), focusAmount);
        plate.borderColor = Color.Lerp(rim, Color.white, .65f * focusAmount);
        plate.Refresh();
        label.rectTransform.localScale = Vector3.one * (1f - .035f * pressAmount);
    }
}
