using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class UnlocksCanvas : MenuCanvas
{
    public SalvageMenuButton open, backKey, previous, next;
    public TextMeshProUGUI title, stock, price, wallet, description;
    public EquipmentPreview display;
    public CanvasGroup controls;
    public Image flash;
    public Image[] sparks;
    public Vector2 sparkOffset = new Vector2(1.5f, -1.5f);
    public RectTransform rewardTitle, rewardStock, continueButton;
}
