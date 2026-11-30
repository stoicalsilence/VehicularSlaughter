using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Effects/Sun", fileName = "Effect_Sun")]
public sealed class TarotSunEffect : TarotEffect
{
    [SerializeField] private SolarTowerAttack towerPrefab;
    [SerializeField, Min(10f)] private float minimumSpawnDistance = 70f;
    [SerializeField, Min(10f)] private float maximumSpawnDistance = 110f;
    [SerializeField, Min(1f)] private float replacementDelay = 150f;
    [SerializeField, Min(1f)] private float failedPlacementRetry = 3f;
    [Header("Optional distant relocation (no rewards)")]
    [SerializeField] private bool relocateWhenOutrun = true;
    [SerializeField, Min(30f)] private float relocationDistance = 320f;
    [SerializeField, Min(1f)] private float timeOutsideRange = 35f;
    public override TarotLifetime Lifetime => TarotLifetime.Recurring;
    public override bool CanOffer(TarotEffectContext c)
    {
        if (c.Horde == null || c.Horde.TarotTerrain == null || c.Horde.TarotTerrain.terrain == null ||
            !TarotGameplayUtility.LivingPlayer(c) || towerPrefab == null || !towerPrefab.enabled || !towerPrefab.gameObject.activeSelf || !towerPrefab.IsConfigured) return false;
        var structure = towerPrefab.GetComponent<DestructibleEnemyStructure>();
        return structure != null && structure.enabled && structure.HasSolidCollider && towerPrefab.GetComponent<HordeEnemy>() == null;
    }
    public override ITarotEffectRuntime Activate(TarotEffectContext c)
    {
        if (!CanOffer(c)) throw new InvalidOperationException("Sun: missing terrain, tower prefab setup or living player.");
        return new Runtime(c, this);
    }
    private sealed class Runtime : ITarotEffectRuntime
    {
        private readonly TarotEffectContext context;
        private readonly TarotSunEffect settings;
        private readonly PlayerHealth player;
        private DestructibleEnemyStructure tower;
        private float nextSpawn, outsideTime, nextRelocationAttempt;
        private bool ended;
        public Runtime(TarotEffectContext context, TarotSunEffect settings)
        { this.context = context; this.settings = settings; player = TarotGameplayUtility.FindHealth(context); nextSpawn = context.ElapsedSeconds; }
        private DestructibleEnemyStructure Spawn()
        {
            float min = Mathf.Max(10f, settings.minimumSpawnDistance), max = Mathf.Max(min, settings.maximumSpawnDistance);
            GameObject go = context.Horde.TarotTerrain.SpawnRuntimePOI(settings.towerPrefab.gameObject, player.transform.position, min, max);
            if (go == null) return null;
            try
            {
                var structure = go.GetComponent<DestructibleEnemyStructure>();
                var attack = go.GetComponent<SolarTowerAttack>();
                if (structure == null || attack == null) throw new InvalidOperationException("Sun prefab lost its root components.");
                structure.Initialize(context.Horde); attack.Initialize(context.Horde, player);
                structure.DestroyedByDamage += OnDestroyed;
                return structure;
            }
            catch { go.SetActive(false); UnityEngine.Object.Destroy(go); throw; }
        }
        private void OnDestroyed(DestructibleEnemyStructure destroyed)
        {
            destroyed.DestroyedByDamage -= OnDestroyed;
            if (destroyed != tower) return;
            tower = null; outsideTime = 0f;
            nextSpawn = context.ElapsedSeconds + Mathf.Max(1f, settings.replacementDelay);
        }
        public bool Tick(float dt)
        {
            if (ended || context.Horde == null || !context.Horde.IsRunning || player == null || player.CurrentHealth <= 0f) return false;
            float now = context.ElapsedSeconds;
            if (tower == null || !tower.IsTargetable)
            {
                if (tower != null) Retire(tower);
                tower = null;
                if (now >= nextSpawn)
                {
                    nextSpawn = now + Mathf.Max(1f, settings.failedPlacementRetry);
                    tower = Spawn(); outsideTime = 0f;
                }
                return true;
            }
            if (!settings.relocateWhenOutrun) return true;
            float distance = Mathf.Max(settings.relocationDistance, settings.towerPrefab.Range + 20f);
            Vector3 delta = tower.transform.position - player.transform.position; delta.y = 0f;
            outsideTime = delta.sqrMagnitude > distance * distance ? outsideTime + dt : 0f;
            if (outsideTime >= Mathf.Max(1f, settings.timeOutsideRange) && now >= nextRelocationAttempt)
            {
                nextRelocationAttempt = now + Mathf.Max(1f, settings.failedPlacementRetry);
                // Preserve the existing tower until valid new terrain placement succeeds.
                var replacement = Spawn();
                if (replacement != null)
                {
                    Retire(tower); tower = replacement; outsideTime = 0f;
                }
            }
            return true;
        }
        private void Retire(DestructibleEnemyStructure target)
        {
            if (target == null) return;
            target.DestroyedByDamage -= OnDestroyed; target.Retire();
        }
        public void End() { ended = true; Retire(tower); tower = null; }
    }
}
