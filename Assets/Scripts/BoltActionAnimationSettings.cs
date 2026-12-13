using UnityEngine;

/// <summary>Clips use matching Animator state names, with no automatic transitions.</summary>
[System.Serializable]
public sealed class BoltActionAnimationSettings
{
    public bool enabled;
    public AnimationClip cycle;
    public AnimationClip open;
    public AnimationClip insertClip;
    public AnimationClip insertRound;
    public AnimationClip close;
    [Min(1)] public int roundsPerClip = 5;
    [Tooltip("A full reload at this capacity takes PlayerStats.gunReloadDuration. Capacity upgrades add insertion time.")]
    [Min(1)] public int referenceCapacity = 5;
    [Tooltip("Fallback times while clips are being authored. Assigned clips use their own lengths.")]
    [Min(.01f)] public float shotRecoveryDuration = .15f;
    [Min(.01f)] public float cycleDuration = 1f;
    [Min(.01f)] public float openDuration = 1f;
    [Min(.01f)] public float insertClipDuration = 1.5f;
    [Min(.01f)] public float insertRoundDuration = .6f;
    [Min(.01f)] public float closeDuration = .8f;
    [Tooltip("Safety timing if an InsertAmmo event is absent. An event commits ammo earlier at the authored frame.")]
    [Range(0f, 1f)] public float insertCommitFraction = .8f;
    [Tooltip("Safety timing if an EjectCasing event is absent. An event can eject earlier at the authored frame.")]
    [Range(0f, 1f)] public float ejectFraction = .4f;

    public BoltActionAnimationSettings Copy()
    {
        return (BoltActionAnimationSettings)MemberwiseClone();
    }
}
