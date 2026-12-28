using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class HudWidgets : ScriptableObject
{
    public Canvas bossCanvas;
    public BossHealthHud boss;
    public HUDPanel hint;
    public EvilEyeAmmoBadge eye;
    public BeaconAmmoBadge beacon;
    public ChairAmmoBadge chair;
    public HUDProgressBar wrecked;
    public HUDProgressBar emp;
    public TextMeshProUGUI healing, compassLabel;
    public CompassMarkerView compassMarker;
    public FountainView fountain;
    public StructureBarView structure;
    public Image tarot, pickupFlash;
    public HUDTradeCardTint tradeTint;
    public HUDCorruptionAtmosphere corruption;
    public HUDRewardAtmosphere progression;

    [Header("Kitchen Timer")]
    public TextMeshProUGUI grenadeReduction;
    public AudioClip kitchenTimerSound;
    [Range(0f, 1f)] public float kitchenTimerVolume = .65f;

    private static HudWidgets current;
    public static HudWidgets Current
    {
        get
        {
            if (current == null) current = Resources.Load<HudWidgets>("Hud Widgets");
            return current;
        }
    }
}
