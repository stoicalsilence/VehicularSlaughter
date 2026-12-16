using TMPro;
using UnityEngine;

public sealed class ReportCanvas : MenuCanvas
{
    public TextMeshProUGUI title, elapsed, target, kills, level, stacks, tarot, balance, payout;
    public SalvageMenuButton retry, details, mainMenu;
    public RectTransform progress, timeline;
}
