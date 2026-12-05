using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Effects/Chariot", fileName = "Effect_Chariot")]
public sealed class TarotChariotEffect : TarotEffect
{
    [SerializeField] private ChariotPatrol patrolPrefab;
    [Header("Spawn mode")]
    [Tooltip("Use ordinary weighted Horde spawn credits instead of one recurring patrol with a 50-80 second replacement delay.")]
    [SerializeField] private bool addToSpawnPool;
    [Tooltip("Relative weight when Add To Spawn Pool is enabled. Comparable to Hierophant's spawn weight bonus, not a percentage.")]
    [SerializeField, Min(.001f)] private float spawnPoolWeight = .07f;
    [SerializeField, Min(1)] private int maxActivePoolPatrols = 2;
    [SerializeField] private Vector2 replacementDelay = new Vector2(50f, 80f);
    public override TarotLifetime Lifetime => addToSpawnPool ? TarotLifetime.Permanent : TarotLifetime.Recurring;
    public override string Label(TarotEffectContext context) => addToSpawnPool ? "REST OF RUN" : "RECURRING / REST OF RUN";
    public override string Describe(TarotEffectContext context) =>
        addToSpawnPool
            ? "Armed patrol cars join the ordinary enemy spawn pool, firing bursts and trying to run you down."
            : "An armed patrol fires bursts at you and tries to run you down on foot. Another patrol can arrive after this one is gone.";

    public override bool CanOffer(TarotEffectContext context)
    {
        return context != null && patrolPrefab != null && context.Horde != null && context.Horde.TarotTerrain != null &&
            context.Horde.TarotTerrain.terrain != null && context.Horde.PatrolProjectiles != null &&
            context.Horde.PatrolProjectiles.IsReady &&
            (!addToSpawnPool || (context.Horde.WaveSpawningEnabled && context.Horde.BaseEnemiesPerSecond > 0f &&
                spawnPoolWeight > 0f && !float.IsNaN(spawnPoolWeight) && !float.IsInfinity(spawnPoolWeight) &&
                maxActivePoolPatrols > 0)) && TarotGameplayUtility.LivingPlayer(context);
    }

    public override ITarotEffectRuntime Activate(TarotEffectContext context) =>
        addToSpawnPool ? (ITarotEffectRuntime)new PoolRuntime(this, context) : new Runtime(this, context);

    private sealed class PoolRuntime : ITarotEffectRuntime, ITarotStatusProvider
    {
        private readonly TarotChariotEffect settings;
        private readonly TarotEffectContext context;
        private readonly PlayerHealth player;
        private readonly PlayerVehicleInteractor interactor;
        private readonly List<ChariotPatrol> patrols = new List<ChariotPatrol>();
        private readonly Dictionary<ChariotPatrol, float> outOfRange = new Dictionary<ChariotPatrol, float>();
        private readonly IDisposable lease;

        public PoolRuntime(TarotChariotEffect settings, TarotEffectContext context)
        {
            this.settings = settings;
            this.context = context;
            player = TarotGameplayUtility.FindHealth(context);
            interactor = player.GetComponent<PlayerVehicleInteractor>();
            lease = context.Horde.TarotModifiers.AddSpawnOption(settings.spawnPoolWeight, CanSpawn, Spawn);
        }

        public TarotStatus Status => new TarotStatus(TarotLifetime.Permanent,
            "Patrol cars in spawn pool", -1f, -1f, patrols.Count, settings.maxActivePoolPatrols);

        private bool CanSpawn()
        {
            if (player == null || player.CurrentHealth <= 0f || context.Horde.TarotTerrain == null) return false;
            int active = 0;
            foreach (ChariotPatrol patrol in patrols)
                if (patrol != null && patrol.IsAlive) active++;
            return active < settings.maxActivePoolPatrols;
        }

        private Vector3 Anchor => interactor != null && interactor.IsInVehicle && interactor.currentCarController != null
            ? interactor.currentCarController.transform.position : player.transform.position;

        private void Spawn()
        {
            GameObject instance = context.Horde.TarotTerrain.SpawnRuntimePOI(
                settings.patrolPrefab.gameObject, Anchor, 60f, 100f);
            if (instance == null) return;
            ChariotPatrol patrol = instance.GetComponent<ChariotPatrol>();
            patrol.Initialize(context.Horde, player);
            patrols.Add(patrol);
            outOfRange[patrol] = 0f;
            TarotGameplayUtility.Notice(context, "A Chariot patrol is closing in.");
        }

        public bool Tick(float dt)
        {
            if (player == null || player.CurrentHealth <= 0f) return false;
            Vector3 anchor = Anchor;
            for (int i = patrols.Count - 1; i >= 0; i--)
            {
                ChariotPatrol patrol = patrols[i];
                if (patrol == null || !patrol.IsAlive)
                {
                    if (!ReferenceEquals(patrol, null)) outOfRange.Remove(patrol);
                    patrols.RemoveAt(i);
                    continue;
                }
                float seconds = (patrol.transform.position - anchor).sqrMagnitude > 150f * 150f
                    ? outOfRange[patrol] + dt : 0f;
                if (seconds >= 12f)
                {
                    outOfRange.Remove(patrol);
                    patrols.RemoveAt(i);
                    patrol.GetComponent<DestructibleEnemyStructure>().Retire();
                }
                else outOfRange[patrol] = seconds;
            }
            return true;
        }

        public void End()
        {
            lease.Dispose();
            foreach (ChariotPatrol patrol in patrols)
                if (patrol != null) patrol.GetComponent<DestructibleEnemyStructure>().Retire();
            patrols.Clear();
            outOfRange.Clear();
        }
    }

    private sealed class Runtime : ITarotEffectRuntime, ITarotStatusProvider
    {
        private readonly TarotChariotEffect settings;
        private readonly TarotEffectContext context;
        private readonly PlayerHealth player;
        private readonly PlayerVehicleInteractor interactor;
        private ChariotPatrol patrol;
        private bool deployed;
        private float nextSpawn, timeOutOfRange;

        public Runtime(TarotChariotEffect settings, TarotEffectContext context)
        {
            this.settings = settings;
            this.context = context;
            player = TarotGameplayUtility.FindHealth(context);
            interactor = player.GetComponent<PlayerVehicleInteractor>();
            nextSpawn = context.ElapsedSeconds + UnityEngine.Random.Range(5f, 10f);
        }

        public TarotStatus Status => new TarotStatus(TarotLifetime.Recurring,
            patrol != null ? "Patrol in pursuit" : "Next patrol",
            patrol != null ? -1f : Mathf.Max(0f, nextSpawn - context.ElapsedSeconds));

        public bool Tick(float dt)
        {
            if (player == null || player.CurrentHealth <= 0f) return false;
            Vector3 anchor = interactor != null && interactor.IsInVehicle && interactor.currentCarController != null
                ? interactor.currentCarController.transform.position : player.transform.position;
            if (patrol != null)
            {
                timeOutOfRange = (patrol.transform.position - anchor).sqrMagnitude > 150f * 150f ? timeOutOfRange + dt : 0f;
                if (timeOutOfRange < 12f) return true;
                Retire();
            }
            if (deployed)
            {
                float min = Mathf.Max(1f, settings.replacementDelay.x);
                nextSpawn = context.ElapsedSeconds + UnityEngine.Random.Range(min, Mathf.Max(min, settings.replacementDelay.y));
                deployed = false;
            }
            if (context.ElapsedSeconds < nextSpawn) return true;
            GameObject instance = context.Horde.TarotTerrain.SpawnRuntimePOI(settings.patrolPrefab.gameObject, anchor, 60f, 100f);
            if (instance == null) { nextSpawn = context.ElapsedSeconds + 3f; return true; }
            patrol = instance.GetComponent<ChariotPatrol>();
            patrol.Initialize(context.Horde, player);
            deployed = true;
            timeOutOfRange = 0f;
            TarotGameplayUtility.Notice(context, "A Chariot patrol is closing in.");
            return true;
        }

        private void Retire()
        {
            if (patrol != null) patrol.GetComponent<DestructibleEnemyStructure>().Retire();
            patrol = null;
        }

        public void End() => Retire();
    }
}
