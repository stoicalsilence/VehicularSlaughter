using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Effects/Chariot", fileName = "Effect_Chariot")]
public sealed class TarotChariotEffect : TarotEffect
{
    [SerializeField] private ChariotPatrol patrolPrefab;
    [SerializeField] private Vector2 replacementDelay = new Vector2(50f, 80f);
    public override TarotLifetime Lifetime => TarotLifetime.Recurring;
    public override string Label(TarotEffectContext context) => "RECURRING / REST OF RUN";
    public override string Describe(TarotEffectContext context) =>
        "An armed patrol fires bursts at you and tries to run you down on foot. Another patrol can arrive after this one is gone.";

    public override bool CanOffer(TarotEffectContext context)
    {
        return patrolPrefab != null && context.Horde != null && context.Horde.TarotTerrain != null &&
            context.Horde.TarotTerrain.terrain != null && context.Horde.PatrolProjectiles != null &&
            context.Horde.PatrolProjectiles.IsReady && TarotGameplayUtility.LivingPlayer(context);
    }

    public override ITarotEffectRuntime Activate(TarotEffectContext context) => new Runtime(this, context);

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
            nextSpawn = context.ElapsedSeconds + Random.Range(5f, 10f);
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
                nextSpawn = context.ElapsedSeconds + Random.Range(min, Mathf.Max(min, settings.replacementDelay.y));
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
