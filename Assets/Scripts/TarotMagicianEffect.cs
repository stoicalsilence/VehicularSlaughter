using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Effects/Magician", fileName = "Effect_Magician")]
public sealed class TarotMagicianEffect : TarotEffect
{
    [Tooltip("The Ranger takes over this enemy's spawn weight, unlock time and active limit.")]
    [SerializeField] private HordeEnemy rangedPrefab;
    [Tooltip("Register the upgraded prefab on HordeManager with zero base weight.")]
    [SerializeField] private HordeEnemy rangerPrefab;

    public override TarotLifetime Lifetime => TarotLifetime.Permanent;

    public override bool CanOffer(TarotEffectContext context)
    {
        if (context == null || context.Horde == null || !context.Horde.WaveSpawningEnabled ||
            context.Horde.BaseEnemiesPerSecond <= 0f || rangerPrefab == null || !rangerPrefab.enabled ||
            rangedPrefab == null || !rangedPrefab.enabled ||
            !context.Horde.CanReplaceRanged(rangedPrefab, rangerPrefab)) return false;

        return rangerPrefab.TryGetComponent(out HordeJetpackAttack pack) && pack.enabled &&
               rangerPrefab.TryGetComponent(out HordeRangedAttack gun) && gun.enabled &&
               TarotGameplayUtility.LivingPlayer(context);
    }

    public override ITarotEffectRuntime Activate(TarotEffectContext context)
    {
        if (!CanOffer(context))
            throw new InvalidOperationException("The Magician requires a registered Jetpack Ranger.");
        return new Runtime(context.Horde.ReplaceRanged(rangedPrefab, rangerPrefab));
    }

    private sealed class Runtime : ITarotEffectRuntime, ITarotStatusProvider
    {
        private readonly IDisposable lease;
        public Runtime(IDisposable lease) { this.lease = lease; }
        public TarotStatus Status => new TarotStatus(TarotLifetime.Permanent, "Jetpack Rangers replace ranged enemies");
        public bool Tick(float deltaTime) => true;
        public void End() => lease.Dispose();
    }
}
