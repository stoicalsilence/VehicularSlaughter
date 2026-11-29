using System;
using UnityEngine;

/// <summary>Unlocks ordinary weighted banner spawning for the remainder of the run.
/// No forced spawns, countdowns, redeployment or individual enemy ownership.</summary>
[CreateAssetMenu(menuName = "Tarot/Effects/Hierophant", fileName = "Effect_Hierophant")]
public sealed class TarotHierophantEffect : TarotEffect
{
    [Header("Support Enemy")]
    [Tooltip("Registered HordeEnemy prefab with an enabled HordeSupportBanner. Set its normal spawn weight and unlock time to zero for Tarot-exclusive spawning.")]
    [SerializeField] private HordeEnemy bannerPrefab;
    [Tooltip("Additive relative spawn weight for this prefab. 0.14 is comparable to the existing additional-archetype default. Not a percentage.")]
    [SerializeField, Min(.001f)] private float spawnWeightBonus = .14f;

    public override TarotLifetime Lifetime => TarotLifetime.Permanent;

    public override bool CanOffer(TarotEffectContext context)
    {
        if (context == null || context.Horde == null || !context.Horde.WaveSpawningEnabled ||
            context.Horde.BaseEnemiesPerSecond <= 0f || bannerPrefab == null || !bannerPrefab.enabled ||
            spawnWeightBonus <= 0f || float.IsNaN(spawnWeightBonus) || float.IsInfinity(spawnWeightBonus) ||
            !context.Horde.CanConfigureTarotEnemy(bannerPrefab)) return false;
        HordeSupportBanner banner = bannerPrefab.GetComponent<HordeSupportBanner>();
        return banner != null && banner.enabled && TarotGameplayUtility.LivingPlayer(context);
    }

    public override ITarotEffectRuntime Activate(TarotEffectContext context)
    {
        if (!CanOffer(context))
            throw new InvalidOperationException("Hierophant: assign a registered, enabled support banner prefab and positive spawn weight.");
        return new Runtime(context.Horde.TarotModifiers.AddSpawnWeight(bannerPrefab, spawnWeightBonus));
    }

    private sealed class Runtime : ITarotEffectRuntime, ITarotStatusProvider
    {
        private readonly IDisposable lease;
        public Runtime(IDisposable lease) { this.lease = lease; }
        public TarotStatus Status => new TarotStatus(TarotLifetime.Permanent, "Support banners enabled");
        public bool Tick(float deltaTime) => true;
        public void End() => lease.Dispose();
    }
}
