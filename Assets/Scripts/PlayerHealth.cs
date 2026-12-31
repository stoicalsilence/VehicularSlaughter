using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class PlayerHealth : MonoBehaviour
{
    public PlayerStats playerStats;

    private float maxHealth => playerStats.MaxHealth;

    private float damageCooldown => playerStats.damageCooldown;

    public float thornsDamage => playerStats.thornsDamage;

    [SerializeField]
    private PlayerVehicleInteractor vehicleInteractor;

    private float currentHealth;

    // Retained for compatibility with existing scene and script references.
    // HealthChanged is now the HUD notification path.
    [HideInInspector] public PlayerHealthMeter playerHealthMeter;

    // Enemy attacks use independent cooldowns. Damage without an identified
    // enemy (for example, environmental damage) uses the fallback cooldown.
    private float nextDamageTime;
    private const float RegenerationDelayAfterHit = 4f;
    private float regenerationResumeTime;
    private float tarotProtectionUntil;
    private bool applyingDeathTarot;
    public bool HasTarotProtection => Time.time < tarotProtectionUntil;

    // Scale current health with the maximum without the normal maximum-loss damage.
    public void ApplyDeathTarot(float graceSeconds)
    {
        if (playerStats == null || currentHealth <= 0f) return;
        tarotProtectionUntil = Mathf.Max(tarotProtectionUntil, Time.time + Mathf.Max(0f, graceSeconds));
        float oldMaximum = MaxHealth;
        float newMaximum = Mathf.Max(1f, oldMaximum * 0.5f);
        if (Mathf.Approximately(oldMaximum, newMaximum)) return;
        float newCurrent = Mathf.Clamp(currentHealth * (newMaximum / oldMaximum), 1f, newMaximum);
        applyingDeathTarot = true;
        try { playerStats.MaxHealth = newMaximum; }
        finally { applyingDeathTarot = false; }
        currentHealth = newCurrent;
        HealthChanged?.Invoke(currentHealth, MaxHealth);
        PlayDamageFeedback();
    }
    public void ClearTarotProtection() { tarotProtectionUntil = 0f; }
    private bool wasInVehicle;

    private sealed class EnemyDamageState
    {
        public float nextDamageTime;
        public float lastContactTime;
    }

    private readonly Dictionary<HordeEnemy, EnemyDamageState> enemyDamageStates =
        new Dictionary<HordeEnemy, EnemyDamageState>();

    // Reused list avoids allocating while removing expired enemy states.
    private readonly List<HordeEnemy> staleEnemyStates =
        new List<HordeEnemy>();

    public AudioClip damageSound;
    [SerializeField] private Image damageFlashImage;
    [SerializeField, Min(0.01f)] private float flashFadeDuration = 0.4f;

    private Coroutine flashCoroutine;
    private Image pickupFlashImage;
    private Coroutine pickupFlashCoroutine;

    [Header("Enemy Contact Detection")]
    [SerializeField]
    private LayerMask enemyDetectionMask = ~0;

    [SerializeField, Min(0f)]
    [Tooltip("Small extra detection radius to account for CharacterController skin width.")]
    private float enemyContactProbeDistance = 0.05f;

    [SerializeField, Min(0.05f)]
    [Tooltip("How long an enemy's cooldown is retained after contact temporarily disappears from both contact checks. Helps prevent duplicate hits while moving against enemies.")]
    private float enemyContactGracePeriod = 0.2f;

    private CharacterController characterController;
    internal PlayerInventory Inventory { get; private set; }
    internal bool AliveOnFoot => currentHealth > 0f && (vehicleInteractor == null || !vehicleInteractor.IsInVehicle);
    private readonly Collider[] enemyOverlapBuffer = new Collider[64];

    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;

    public float Heal(float amount) => Heal(amount, true);

    internal float Heal(float amount, bool showFeedback, bool share = true)
    {
        if (playerStats == null || currentHealth <= 0f || !(amount > 0f))
            return 0f;

        float maximum = MaxHealth;
        float next = Mathf.Min(maximum, currentHealth + amount);
        float restored = next - currentHealth;
        if (restored <= 0f)
            return 0f;

        currentHealth = next;
        if (share && Inventory != null) Inventory.ShareHealing(restored, showFeedback);
        HealthChanged?.Invoke(currentHealth, maximum);
        if (showFeedback)
            HealthRestored?.Invoke(restored);
        return restored;
    }

    public float HealthFraction =>
        maxHealth > 0f ? currentHealth / maxHealth : 0f;

    public event Action<float, float> HealthChanged;
    public event Action<float> HealthRestored;
    public event Action DamageTaken;
    public event Action Died;
    internal Vector3 FatalImpactDirection { get; private set; }
    private bool deathReported;

    private float nextChunkyLaunchTime;
    private const float ChunkyLaunchGraceSeconds = 0.75f;
    private float nextShellLaunchTime;
    private float nextAirstrikeLaunchTime;
    [Tooltip("Minimum time between rocket or mortar pushes in a salvo. Independent of damage and contact throws.")]
    [SerializeField, Min(0f)] private float shellLaunchGrace = 0.2f;
    private Q3Movement.Q3PlayerController chunkyMovement;

    private void Awake()
    {
        if (playerStats == null)
            playerStats = GetComponentInParent<PlayerStats>();

        if (playerStats == null)
        {
            Debug.LogError("PlayerGun: PlayerStats not found!", this);
            enabled = false;
            return;
        }

        playerStats.MaxHealth = Mathf.Max(1f, maxHealth);
        currentHealth = maxHealth;

        characterController = GetComponent<CharacterController>();
        chunkyMovement = GetComponent<Q3Movement.Q3PlayerController>();
        Inventory = GetComponent<PlayerInventory>();

        if (vehicleInteractor == null)
            vehicleInteractor = GetComponent<PlayerVehicleInteractor>();
    }

    private void LateUpdate()
    {
        DetectEnemiesTouchingPlayer();
        // Check after movement. Tent is independent of the normal post-damage regen delay.
        if (Inventory != null && Time.deltaTime > 0f)
        {
            bool still = AliveOnFoot && characterController != null && characterController.enabled &&
                (chunkyMovement != null ? chunkyMovement.IsGrounded : characterController.isGrounded);
            if (still)
            {
                Vector3 velocity = characterController.velocity;
                still = velocity.x * velocity.x + velocity.z * velocity.z < .0025f;
            }
            Inventory.TrackChair(AliveOnFoot, still, Time.deltaTime);
            if (!RunChallenge.NoRegen && still && Inventory.TentHealing > 0f && currentHealth < MaxHealth)
                Heal(Inventory.TentHealing * Time.deltaTime, showFeedback: false);
        }
    }



    private void Update()
    {
        // Always enforce maximum health, regardless of regeneration.
        if (currentHealth > MaxHealth)
        {
            currentHealth = MaxHealth;
            HealthChanged?.Invoke(currentHealth, MaxHealth);
        }

        // Regeneration checks.
        if (
            RunChallenge.NoRegen || playerStats.hpRegeneration <= 0f ||
            currentHealth <= 0f ||
            currentHealth >= MaxHealth ||
            Time.time < regenerationResumeTime ||
            Time.timeScale <= 0f)
        {
            return;
        }

        Heal(playerStats.hpRegeneration * Time.deltaTime, showFeedback: false);
    }



    private void DetectEnemiesTouchingPlayer()
    {
        if (Time.timeScale <= 0f || characterController == null || currentHealth <= 0f)
            return;

        // When inside a vehicle, the car handles enemy contact damage.
        // Clear player contact cooldowns only when entering/exiting the vehicle.
        bool isInVehicle = vehicleInteractor != null && vehicleInteractor.IsInVehicle;

        if (isInVehicle)
        {
            if (!wasInVehicle)
                enemyDamageStates.Clear();

            wasInVehicle = true;
            return;
        }

        if (wasInVehicle)
        {
            enemyDamageStates.Clear();
            wasInVehicle = false;
        }

        // Calculate the CharacterController's world-space capsule.
        Vector3 scale = transform.lossyScale;

        float radius = characterController.radius *
                       Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));

        float height = characterController.height * Mathf.Abs(scale.y);

        radius += Mathf.Max(0f, enemyContactProbeDistance);
        height = Mathf.Max(height, radius * 2f);

        Vector3 center = transform.TransformPoint(characterController.center);
        float halfSegment = height * 0.5f - radius;

        Vector3 point1 = center + transform.up * halfSegment;
        Vector3 point2 = center - transform.up * halfSegment;

        // Find enemies overlapping or very close to the player capsule.
        int count = Physics.OverlapCapsuleNonAlloc(
            point1,
            point2,
            radius,
            enemyOverlapBuffer,
            enemyDetectionMask,
            QueryTriggerInteraction.Ignore
        );

        for (int i = 0; i < count; i++)
        {
            Collider other = enemyOverlapBuffer[i];

            if (other == null)
                continue;

            // Ignore the player's own colliders.
            if (other.transform == transform ||
                other.transform.IsChildOf(transform))
            {
                continue;
            }

            HordeEnemy enemy = other.GetComponentInParent<HordeEnemy>();

            if (enemy == null || enemy.IsDead)
                continue;

            // The per-enemy state deduplicates multiple colliders and also
            // coordinates this overlap scan with OnControllerColliderHit.
            HandleEnemyContact(enemy);
        }

        CleanupExpiredEnemyStates();
    }

    /// <summary>
    /// Records contact from either the overlap scan or CharacterController callback,
    /// then attempts damage through the same per-enemy cooldown.
    /// </summary>
    private void HandleEnemyContact(HordeEnemy enemy)
    {
        if (enemy == null || enemy.IsDead)
            return;

        float now = Time.time;

        float gracePeriod = Mathf.Max(0.05f, enemyContactGracePeriod);

        bool newContact = !enemyDamageStates.TryGetValue(enemy, out EnemyDamageState state);
        if (newContact)
        {
            state = new EnemyDamageState();
            enemyDamageStates.Add(enemy, state);
        }
        else if (now - state.lastContactTime > gracePeriod)
        {
            // This is a genuinely new contact after the grace period. Allow
            // an immediate hit instead of inheriting the previous contact's cooldown.
            newContact = true;
            state.nextDamageTime = 0f;
        }

        // Always refresh contact time, even when this enemy is on cooldown.
        // This prevents the cleanup pass from deleting a live attacker's timer.
        state.lastContactTime = now;

        if (enemy.ChunkyImpact != null)
            enemy.ChunkyImpact.TryLaunchPlayer(this);

        if (newContact && currentHealth > 0f && (vehicleInteractor == null || !vehicleInteractor.IsInVehicle))
            enemy.PushFromPlayer(transform.position, playerStats.gunKnockbackForce);

        TakeDamage(enemy.contactDamage, enemy);
    }

    private void CleanupExpiredEnemyStates()
    {
        float now = Time.time;
        float gracePeriod = Mathf.Max(0.05f, enemyContactGracePeriod);

        staleEnemyStates.Clear();

        foreach (KeyValuePair<HordeEnemy, EnemyDamageState> entry in enemyDamageStates)
        {
            HordeEnemy enemy = entry.Key;
            EnemyDamageState state = entry.Value;

            if (enemy == null ||
                enemy.IsDead ||
                now - state.lastContactTime > gracePeriod)
            {
                staleEnemyStates.Add(enemy);
            }
        }

        for (int i = 0; i < staleEnemyStates.Count; i++)
            enemyDamageStates.Remove(staleEnemyStates[i]);
    }

    /// <summary>
    /// The central entry point for damage directed at the player.
    /// When seated in a vehicle, damage is redirected to that vehicle.
    /// Each identified enemy has an independent damage cooldown.
    /// </summary>
    public bool TakeDamage(float damage, HordeEnemy attacker = null)
    {
        if (damage <= 0f || HasTarotProtection)
            return false;

        if (IsDamageOnCooldown(attacker))
            return false;

        // While driving, redirect damage to the vehicle.
        if (vehicleInteractor != null && vehicleInteractor.IsInVehicle)
        {
            bool vehicleDamaged =
                vehicleInteractor.TryDamageCurrentVehicle(damage, attacker);

            if (vehicleDamaged)
                StartDamageCooldown(attacker);

            return vehicleDamaged;
        }

        // On foot: damage the player's own health.
        if (currentHealth <= 0f)
            return false;

        float previousHealth = currentHealth;
        currentHealth = Mathf.Max(0f, currentHealth - damage * playerStats.damageTakenMultiplier);
        if (currentHealth < previousHealth) DamageTaken?.Invoke();
        regenerationResumeTime = Time.time + RegenerationDelayAfterHit;
        if (currentHealth == 0f && attacker != null)
            FatalImpactDirection = transform.position - attacker.transform.position;

        PlayDamageFeedback();

        StartDamageCooldown(attacker);

        NotifyHealthAfterLoss();

        // Thorns: damage the enemy that attacked the player.
        if (attacker != null && !attacker.IsDead && thornsDamage > 0f)
        {
            PlayerInventory.DealHit(Inventory, attacker, thornsDamage);
        }

        return true;
    }

    private bool IsDamageOnCooldown(HordeEnemy attacker)
    {
        if (attacker == null)
            return Time.time < nextDamageTime;

        return enemyDamageStates.TryGetValue(attacker, out EnemyDamageState state) &&
               Time.time < state.nextDamageTime;
    }

    private void StartDamageCooldown(HordeEnemy attacker)
    {
        float nextTime = Time.time + Mathf.Max(0f, damageCooldown);

        if (attacker == null)
        {
            nextDamageTime = nextTime;
            return;
        }

        if (!enemyDamageStates.TryGetValue(attacker, out EnemyDamageState state))
        {
            state = new EnemyDamageState();
            enemyDamageStates.Add(attacker, state);
        }

        state.nextDamageTime = nextTime;
        // Keep the state alive from the accepted hit, even if the overlap scan
        // misses the collider for a frame immediately after the collision callback.
        state.lastContactTime = Time.time;
    }

    // CharacterController hits don't send OnCollisionEnter to static obstacles.
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.collider == null)
            return;

        if (hit.collider.TryGetComponent(out DesertCactus cactus))
        {
            cactus.Touch(this);
            return;
        }

        // Share the overlap scan's per-enemy cooldown.
        HordeEnemy enemy =
            hit.collider.GetComponentInParent<HordeEnemy>();

        if (enemy == null || enemy.IsDead)
            return;

        HandleEnemyContact(enemy);
    }

    internal bool IsInsideCar(CarController car) => vehicleInteractor != null &&
        vehicleInteractor.IsInVehicle && vehicleInteractor.currentCarController == car;

    public void PlayPickupFlash(Color tint, CarController whileInside = null)
    {
        if (damageFlashImage == null || !isActiveAndEnabled)
            return;

        if (pickupFlashImage == null)
        {
            pickupFlashImage = Instantiate(HudWidgets.Current.pickupFlash, damageFlashImage.rectTransform, false);
            pickupFlashImage.sprite = damageFlashImage.sprite;
            pickupFlashImage.type = damageFlashImage.type;
        }

        if (pickupFlashCoroutine != null)
            StopCoroutine(pickupFlashCoroutine);
        pickupFlashCoroutine = StartCoroutine(FadePickupFlash(tint, whileInside));
    }

    private IEnumerator FadePickupFlash(Color tint, CarController whileInside)
    {
        pickupFlashImage.enabled = true;
        float duration = Mathf.Max(0.01f, flashFadeDuration);
        float peakAlpha = tint.a;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            if (whileInside != null && !IsInsideCar(whileInside)) break;
            tint.a = peakAlpha * (1f - Mathf.SmoothStep(0f, 1f, elapsed / duration));
            pickupFlashImage.color = tint;
            yield return null;
        }
        pickupFlashImage.enabled = false;
        pickupFlashCoroutine = null;
    }

    private IEnumerator FadeDamageFlash()
    {
        Color color = damageFlashImage.color;

        color.a = 0.33f;
        damageFlashImage.color = color;

        float elapsed = 0f;

        while (elapsed < flashFadeDuration)
        {
            elapsed += Time.deltaTime;

            color.a = Mathf.Lerp(0.33f, 0f, elapsed / flashFadeDuration);
            damageFlashImage.color = color;

            yield return null;
        }

        color.a = 0f;
        damageFlashImage.color = color;

        flashCoroutine = null;
    }

    private void PlayDamageFeedback()
    {
        if (damageSound != null) AudioManager.Play2D(damageSound, 1);

        if (damageFlashImage != null)
        {
            if (flashCoroutine != null)
                StopCoroutine(flashCoroutine);

            flashCoroutine = StartCoroutine(FadeDamageFlash());
        }
    }

    private void OnEnable()
    {
        if (playerStats != null)
            playerStats.MaxHealthChanged += OnMaxHealthChanged;
    }

    private void OnDisable()
    {
        if (pickupFlashCoroutine != null)
            StopCoroutine(pickupFlashCoroutine);
        pickupFlashCoroutine = null;
        if (pickupFlashImage != null)
            pickupFlashImage.enabled = false;
        if (playerStats != null)
            playerStats.MaxHealthChanged -= OnMaxHealthChanged;
    }

    private void OnDestroy()
    {
        if (pickupFlashImage != null)
            Destroy(pickupFlashImage.gameObject);
    }

    private void OnMaxHealthChanged(float oldMax, float newMax)
    {
        if (applyingDeathTarot) return;
        float increase = newMax - oldMax;
        if (increase > 0f && Heal(increase, true, share: false) > 0f)
            return;

        if (currentHealth > 0f)
        {
            float minimum = vehicleInteractor != null && vehicleInteractor.IsInVehicle ? 1f : 0f;
            currentHealth = Mathf.Clamp(currentHealth + Mathf.Min(0f, increase), minimum, newMax);
        }
        NotifyHealthAfterLoss();
    }

    private void NotifyHealthAfterLoss()
    {
        bool lethal = !deathReported && currentHealth <= 0f;
        if (lethal) deathReported = true;
        HealthChanged?.Invoke(currentHealth, MaxHealth);
        if (lethal) Died?.Invoke();
    }

    private bool CanLaunch()
    {
        if (HasTarotProtection || !isActiveAndEnabled || !AliveOnFoot ||
            characterController == null || !characterController.enabled)
            return false;

        // This component is on the same player root as PlayerHealth.
        // Cache on first impact; no repeated scene searches or per-frame GetComponent.
        if (chunkyMovement == null)
            chunkyMovement = GetComponent<Q3Movement.Q3PlayerController>();

        return chunkyMovement != null && chunkyMovement.isActiveAndEnabled;
    }

    public void ApplyBlast(Vector3 impulse, bool airstrike = false)
    {
        if (impulse.sqrMagnitude <= 0f || !CanLaunch()) return;
        if (airstrike)
        {
            // Overlapping impacts of the radio strike should still launch the player once.
            if (Time.time < nextAirstrikeLaunchTime) return;
            nextAirstrikeLaunchTime = Time.time + 0.75f;
        }
        else
        {
            if (Time.time < nextShellLaunchTime) return;
            nextShellLaunchTime = Time.time + shellLaunchGrace;
        }
        chunkyMovement.ApplyBlast(impulse);
    }

    public bool TryApplyChunkyLaunch(Vector3 worldVelocity)
    {
        if (Time.time < nextChunkyLaunchTime || !CanLaunch())
            return false;

        nextChunkyLaunchTime = Time.time + ChunkyLaunchGraceSeconds;
        chunkyMovement.Launch(worldVelocity);
        return true;
    }
}
