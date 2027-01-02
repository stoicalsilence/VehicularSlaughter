using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class TitleCanvas : MenuCanvas
{
    public RectTransform rail, token;
    public TextMeshProUGUI wallet;
    public SalvageMenuButton start, unlocks, settings, otherGames, quit;
    public GameObject unlocksIndicator;
    public Image flash;
}
