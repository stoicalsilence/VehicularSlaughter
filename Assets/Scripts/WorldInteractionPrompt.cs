using TMPro;
using UnityEngine;

public interface IWorldInteraction
{
    void PresentInteraction(WorldInteractionPrompt prompt, bool newlySelected, bool pressed);
}

[DisallowMultipleComponent]
public sealed class WorldInteractionPrompt : MonoBehaviour
{
    [SerializeField] private HUDPanel plate;
    [SerializeField] private CanvasGroup visibility;
    [SerializeField] private TextMeshProUGUI title, reward, action, keyLabel;
    [SerializeField] private TextMeshProUGUI firstName, firstValue, secondName, secondValue;
    [SerializeField] private HUDPanel keycap;
    private IWorldInteraction nearest, displayed;
    private float nearestDistance;
    private int bindingVersion;
    private int offeredFrame = -1;

    private void Awake()
    {
        plate.gameObject.SetActive(false);
        if (keyLabel != null)
        {
            keyLabel.fontSizeMax = keyLabel.fontSize;
            keyLabel.fontSizeMin = 10f;
            keyLabel.enableAutoSizing = true;
        }
    }

    public void Offer(IWorldInteraction source, float distanceSquared, KeyCode key)
    {
        if (offeredFrame == Time.frameCount && distanceSquared >= nearestDistance) return;
        offeredFrame = Time.frameCount;
        nearestDistance = distanceSquared;
        nearest = source;
    }

    private void LateUpdate()
    {
        var source = nearest as MonoBehaviour;
        if (offeredFrame != Time.frameCount || Time.timeScale <= 0f || RunDeathSequence.Active ||
            source == null || !source.isActiveAndEnabled)
        {
            if (plate.gameObject.activeSelf) plate.gameObject.SetActive(false);
            displayed = null;
            return;
        }

        bool changed = displayed != nearest || bindingVersion != GameInput.Version;
        bindingVersion = GameInput.Version;
        displayed = nearest;
        if (changed)
        {
            plate.gameObject.SetActive(true);
            visibility.alpha = 0.6f;
        }
        displayed.PresentInteraction(this, changed, GameInput.Down(GameAction.WorldInteract));
        visibility.alpha = Mathf.MoveTowards(visibility.alpha, 1f, Time.unscaledDeltaTime * 5f);
    }

    private void OnDisable()
    {
        displayed = nearest = null;
        offeredFrame = -1;
        if (plate != null) plate.gameObject.SetActive(false);
    }

    public void Configure(string heading, string bonus, Color accent, string verb, KeyCode key, bool available)
    {
        title.text = heading;
        reward.text = bonus;
        reward.color = accent;
        plate.accentColor = accent;
        plate.Refresh();
        action.text = verb;
        action.color = available ? SalvageMenuLayout.Paper : SalvageMenuLayout.Muted;
        keycap.gameObject.SetActive(available);
        if (available) keyLabel.text = GameInput.Display(GameAction.WorldInteract);
        var offset = action.rectTransform.offsetMin;
        offset.x = available ? 73f : 20f;
        action.rectTransform.offsetMin = offset;
    }

    public void Rows(string nameA, string valueA, string nameB, string valueB)
    {
        firstName.text = nameA;
        firstValue.text = valueA;
        secondName.text = nameB;
        secondValue.text = valueB;
        int count = !string.IsNullOrEmpty(nameB) ? 2 : !string.IsNullOrEmpty(nameA) ? 1 : 0;
        plate.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 88f + 27f * count);
    }

    public static string Change(float from, float to, string format, bool danger = false)
    {
        string tint = danger ? "#E78D80" : "#A4DEAC";
        return from.ToString(format) + "%  ->  <color=" + tint + ">" + to.ToString(format) + "%</color>";
    }
}
