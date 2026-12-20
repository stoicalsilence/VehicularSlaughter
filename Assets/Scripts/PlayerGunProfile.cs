using UnityEngine;

/// <summary>Starting weapon settings. Copied into the player once, so run upgrades never edit this asset.</summary>
[CreateAssetMenu(fileName = "New Weapon Profile", menuName = "Weapons/Player Gun Profile")]
public sealed class PlayerGunProfile : ScriptableObject
{
    [Header("Starting Stats")]
    [Min(0f)] public float damagePerPellet = 10f;
    [Min(1)] public int pelletsPerShot = 1;
    [Min(0f)] public float knockbackForce = 5f;
    [Min(0.01f), Tooltip("Shots per second.")] public float fireRate = 4f;
    [Min(0f), Tooltip("Multiplier for flat shots-per-second bonuses from items. Percentage bonuses scale with fire rate directly.")]
    public float flatFireRateItemMultiplier = 1f;
    [Range(0f, 30f)] public float accuracySpreadDegrees = .5f;
    [Min(0f), Tooltip("Percentage, 100 guarantees a critical hit.")] public float criticalChance;
    [Min(1f)] public float criticalDamageMultiplier = 2f;
    [Min(1)] public int magazineSize = 7;
    [Min(0.01f), Tooltip("Scales flat XP Fountain magazine rewards before rounding to whole rounds.")]
    public float magazineRewardMultiplier = 1f;
    [Min(0.01f)] public float reloadDuration = 2.2f;
    [Min(0.1f)] public float maxShotDistance = 999f;
    [Min(0f)] public float pierces;
    [Tooltip("Flat change to the player's starting ground movement speed.")]
    public float movementSpeedOffset;
    public bool automaticFire = true;
    public bool reloadAutomaticallyWhenEmpty = true;

    [System.Serializable]
    public struct FountainBonus
    {
        [Min(0)] public float common, rare, epic, legendary;

        public float Get(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return common;
                case ItemRarity.Rare: return rare;
                case ItemRarity.Epic: return epic;
                case ItemRarity.Legendary: return legendary;
                default: return 0f;
            }
        }
    }

    [Header("XP Fountain overrides (0 uses shared reward)")]
    [Tooltip("Flat damage gained per upgrade.")]
    public FountainBonus damageBonus;
    [Tooltip("Additional shots per second.")]
    public FountainBonus fireRateBonus;
    [Tooltip("Additional rounds, rounded to whole numbers.")]
    public FountainBonus magazineBonus;
    [Min(0), Tooltip("Maximum shots per second from fountain upgrades. Crates can exceed this.")]
    public float fountainFireRateCap;

    [Header("Crate modifiers")]
    [Min(0), Tooltip("Multiplier for added spread in degrees from items such as Assorted Popsicles.")]
    public float spreadPenaltyMultiplier = 1f;

    public float GetFountainBonus(PlayerStatToModify stat, ItemRarity rarity)
    {
        switch (stat)
        {
            case PlayerStatToModify.GunDamagePerPellet: return damageBonus.Get(rarity);
            case PlayerStatToModify.GunFireRate: return fireRateBonus.Get(rarity);
            case PlayerStatToModify.GunMagazineSize: return magazineBonus.Get(rarity);
            default: return 0f;
        }
    }

    [Header("Animation")]
    [Tooltip("Assigned to the scene's matching viewmodel Animator at run start.")]
    public RuntimeAnimatorController animatorController;
    [Tooltip("Controller state names must match the corresponding clip names.")]
    public AnimationClip idleAnim;
    public AnimationClip shootAnim;
    public AnimationClip reloadAnim;
    [Min(0)] public int animatorLayer;
    [Min(0f)] public float animationBlendTime = .04f;
    [Min(.01f), Tooltip("Unscaled duration of the reload animation, used to match the gameplay reload time.")]
    public float reloadAnimationReferenceDuration = 2f;
    public string reloadSpeedParameter = "ReloadSpeed";

    [Header("Bolt Action (optional)")]
    public BoltActionAnimationSettings boltAction = new BoltActionAnimationSettings();

    [Header("Audio")]
    public AudioClip fireSound;
    [Range(0f, 1f)] public float fireSoundVolume = 1f;
    [Tooltip("Reload sounds are triggered by WeaponAnimationEvents on the arms Animator.")]
    public AudioClip reloadSound;
    public AudioClip magazineOutSound;
    public AudioClip magazineInSound;
    public AudioClip boltActionSound;
    public AudioClip shellInsertSound;
    [Range(0f, 1f)] public float reloadSoundVolume = .8f;

    [Header("Muzzle Flash")]
    [Min(.01f)] public float muzzleFlashDuration = .06f;
    public Vector2 muzzleFlashRandomX = new Vector2(0f, 360f);

    [Header("Bullet Casings")]
    public GameObject casingPrefab;
    [Min(.1f)] public float casingLifetime = 4f;
    public Vector2 casingSideForce = new Vector2(-1.2f, -2.4f);
    public Vector2 casingUpForce = new Vector2(1.2f, 1.8f);
    [Min(0f)] public float casingRandomTorque = 8f;

    [Header("Viewmodel Sway")]
    [Range(0f, 6f)] public float maxSwayAngle = 3f;
    [Range(0f, .05f)] public float takeoffDip = .012f;
    [Range(0f, .08f)] public float maxLandingDip = .035f;

    public void ApplyStartingStats(PlayerStats stats)
    {
        stats.WeaponProfile = this;
        stats.gunDamagePerPellet = Mathf.Max(0f, damagePerPellet);
        stats.gunPelletsPerShot = Mathf.Max(1, pelletsPerShot);
        stats.gunKnockbackForce = Mathf.Max(0f, knockbackForce);
        stats.gunFireRate = Mathf.Max(.01f, fireRate);
        stats.FlatFireRateItemMultiplier = Mathf.Max(0f, flatFireRateItemMultiplier);
        stats.gunAccuracySpreadDegrees = Mathf.Clamp(accuracySpreadDegrees, 0f, 30f);
        stats.gunCriticalChance = Mathf.Max(0f, criticalChance);
        stats.gunCriticalDamageMultiplier = Mathf.Max(1f, criticalDamageMultiplier);
        stats.gunMagazineSize = Mathf.Max(1, magazineSize);
        stats.MagazineRewardMultiplier = Mathf.Max(.01f, magazineRewardMultiplier);
        stats.gunReloadDuration = Mathf.Max(.01f, reloadDuration);
        stats.gunMaxShotDistance = Mathf.Max(.1f, maxShotDistance);
        stats.pierces = Mathf.Max(0f, pierces);
        stats.groundMoveSpeed = Mathf.Max(0f, stats.groundMoveSpeed + movementSpeedOffset);
    }
}
