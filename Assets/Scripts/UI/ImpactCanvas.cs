using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class ImpactCanvas : MenuCanvas
{
    public RectTransform band, leftRule, rightRule;
    public TextMeshProUGUI signal, title;
    public Image[] bars;
    public DeathVignette vignette;
}
