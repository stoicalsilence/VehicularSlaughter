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
}
