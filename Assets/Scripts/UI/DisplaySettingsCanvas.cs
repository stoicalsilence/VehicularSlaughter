using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class DisplaySettingsCanvas : MonoBehaviour
{
    public Slider graphicsQuality, bloomStrength;
    public SalvageMenuButton verticalSync, ambientOcclusion, window, frameRateLimit;
    public TextMeshProUGUI editorHint;
}
