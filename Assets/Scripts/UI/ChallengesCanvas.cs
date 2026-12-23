using TMPro;
using UnityEngine;

public sealed class ChallengesCanvas : MenuCanvas
{
    [System.Serializable]
    public sealed class Entry
    {
        public ChallengeId id;
        public string title;
        [TextArea] public string rules;
        [Min(0)] public int reward;
        public SalvageMenuButton row;
        public TextMeshProUGUI payout;
    }

    public Entry[] entries;
    public TextMeshProUGUI progress, title, rules, reward, milestone;
    public SalvageMenuButton confirm, back;

    [Header("Cleared challenges")]
    public Color clearedFill = new Color32(19, 58, 55, 255);
    public Color clearedBorder = new Color32(48, 166, 140, 255);
    public Color clearedAccent = new Color32(127, 249, 202, 255);
    [Min(1)] public float clearedThickness = 2.5f;
}
