using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class PayoutCanvas : MenuCanvas
{
    public TextMeshProUGUI remaining, tokens, note, rate;
    public RectTransform flying, receiver;
    public Image[] sparks;
}
