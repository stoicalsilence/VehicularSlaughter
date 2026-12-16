using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BuildDetailsCanvas : MenuCanvas
{
    public SalvageMenuButton items, tarot, stats, back, pickup, rarity;
    public TextMeshProUGUI sortLabel, empty;
    public ScrollRect scroll;
    [Min(0)] public float rowGap = 7f;
    [Min(0)] public float sectionGap = 10f;
}
