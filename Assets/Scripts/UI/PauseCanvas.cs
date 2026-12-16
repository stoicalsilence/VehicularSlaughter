using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class PauseCanvas : MenuCanvas
{
    public SalvageMenuButton resume, details, options, restart, mainMenu, previous, next;
    public TextMeshProUGUI resumeHint, timeLabel, clock, kills, level, banked, cardIndex, cardNumeral, cardName, cardDescription;
    public Image cardArt;
    public RectTransform seal;
}
