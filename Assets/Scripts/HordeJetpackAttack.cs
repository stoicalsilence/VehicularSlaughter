using UnityEngine;

/// <summary>Ground locomotion and shooting stay with HordeEnemy and HordeRangedAttack.
/// Airborne movement runs on the shared horde tick.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(HordeRangedAttack), typeof(Rigidbody), typeof(CapsuleCollider))]
public sealed class HordeJetpackAttack : MonoBehaviour
{
    [Header("Hover variant")]
    [Tooltip("Rolled once per spawn. Hovering Rangers fire single shots at double sight range.")]
    [SerializeField, Range(0, 1)] private float hoverChance = .30f;
    [SerializeField, Min(2f)] private float hoverHeight = 8f;
    [Tooltip("Minimum and maximum height offsets in metres, rolled once per hovering Ranger.")]
    [SerializeField] private Vector2 hoverHeightOffsetRange = new Vector2(-1f, 2.5f);
    [SerializeField, Min(1f)] private float hoverHoldDistance = 22f;
    [SerializeField, Min(.1f)] private float hoverSpeedMultiplier = 1.35f;
    [SerializeField, Min(.1f)] private float hoverProjectileSpeedMultiplier = 1.33f;

    [Header("Flyover")]
    [SerializeField, Min(1f)] private float attackRange = 34f;
    [SerializeField, Min(2f)] private float overshoot = 16f;
    [SerializeField, Min(1f)] private float arcHeight = 12f;
    [SerializeField, Min(1f)] private float flightSeconds = 2.4f;
    [SerializeField, Min(0f)] private float landingCooldown = 7f;

    [Header("First jump only")]
    [SerializeField, Min(0f)] private float initialRunSeconds = 1.4f;
    [SerializeField, Min(1f)] private float approachRange = 72f;
    [SerializeField, Min(1f)] private float approachDistance = 44f;

    [Header("Salvo")]
    [SerializeField] private Transform airMuzzle;
    [Tooltip("Only limits shots during the opening distance-closing jump.")]
    [SerializeField, Min(1f)] private float shotRange = 48f;
    [SerializeField, Range(.1f, .4f)] private float shotSpacingFraction = .17f;

    [Header("Pooled exhaust")]
    [Tooltip("Inactive child with the looping engine source and play-on-awake particles.")]
    [SerializeField] private AudioSource exhaust;
    [SerializeField] private AudioClip launchSound;
    [SerializeField, Range(0, 1)] private float launchVolume = .8f;

    internal bool Airborne { get; private set; }
    internal float ProjectileSpeedMultiplier => Airborne && hover ? hoverProjectileSpeedMultiplier : 1f;
    internal bool WantsToClose => isActiveAndEnabled && (!usedPack || Time.time >= readyAt);

    private Rigidbody body;
    private HordeEnemy owner;
    private bool hover;
    private float originalExhaustVolume;
    private float hoverClearance, hoverFloor, nextProbe, sidestepUntil;
    private Vector3 lastProbePosition;
    private CapsuleCollider capsule;
    private HordeRangedAttack gun;
    private bool usedPack, approach, restoreGravity;
    private float readyAt, elapsed, retryAt;
    private Vector3 start, end;
    private int shotIndex;

    private void Awake()
    {
        owner = GetComponent<HordeEnemy>();
        body = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();
        gun = GetComponent<HordeRangedAttack>();
    }

    internal void ResetForSpawn()
    {
        hover = hoverChance >= 1f || Random.value < hoverChance;
        if (hover)
            hoverClearance = Mathf.Max(2f, hoverHeight + Random.Range(hoverHeightOffsetRange.x, hoverHeightOffsetRange.y));
        usedPack = false;
        retryAt = 0f;
        readyAt = Time.time + initialRunSeconds;
    }

    private void OnDisable() => Interrupt();

    internal void PauseExhaust(bool paused)
    {
        if (!Airborne || exhaust == null) return;
        if (paused) exhaust.Pause();
        else exhaust.UnPause();
    }

    internal void Interrupt()
    {
        if (!Airborne) return;
        Airborne = false;
        if (hover) gun.SuspendForFlight();
        if (exhaust != null)
        {
            exhaust.Stop();
            exhaust.volume = originalExhaustVolume;
            exhaust.gameObject.SetActive(false);
        }
        body.useGravity = restoreGravity;
        readyAt = Time.time + landingCooldown;
    }

    internal bool TryLaunch(Vector3 toTarget, LayerMask ground)
    {
        if (!isActiveAndEnabled || Time.time < readyAt || !gun.isActiveAndEnabled) return false;
        // A cooldown can expire while the ground gun is still telegraphing.
        gun.SuspendForFlight();
        if (Time.time < retryAt) return false;
        if (hover)
        {
            hoverFloor = capsule.bounds.min.y;
            nextProbe = sidestepUntil = 0f;
            BeginFlight(Vector3.up * 9f);
            return true;
        }
        float distance = toTarget.magnitude;
        approach = distance > attackRange;
        if (approach && (usedPack || distance < approachRange)) return false;

        // Commit to a world-space landing point. Dodging never steers the arc.
        start = body.position;
        Vector3 heading = distance > .01f ? toTarget / distance : transform.forward;
        float travel = approach ? Mathf.Min(approachDistance, distance - attackRange * .85f)
                                : distance + overshoot;
        retryAt = Time.time + .6f;
        if (!FindLanding(start + heading * travel, ground) &&
            (approach || !FindLanding(start + heading * (distance + overshoot * .35f), ground)))
            return false;

        BeginFlight((end - start + Vector3.up * (4f * arcHeight)) / flightSeconds);
        return true;
    }

    private void BeginFlight(Vector3 velocity)
    {
        elapsed = 0f;
        shotIndex = 0;
        usedPack = Airborne = true;
        restoreGravity = body.useGravity;
        body.useGravity = false;
        body.velocity = velocity;
        if (exhaust != null)
        {
            originalExhaustVolume = exhaust.volume;
            float loopScale = hover ? .5f : 1f;
            exhaust.volume = originalExhaustVolume * loopScale;
            exhaust.gameObject.SetActive(true);
            exhaust.Play();
            // The launch shares the loop source, so compensate for its volume change.
            if (launchSound != null) exhaust.PlayOneShot(launchSound, launchVolume / loopScale);
        }
    }

    private bool FindLanding(Vector3 point, LayerMask ground)
    {
        var terrain = HordeManager.Instance.TarotTerrain;
        if (terrain != null && !terrain.IsInsidePlayableArea(point)) return false;
        if (!Physics.Raycast(point + Vector3.up * (arcHeight + 4f), Vector3.down,
            out var hit, arcHeight + 100f, ground, QueryTriggerInteraction.Ignore) ||
            hit.normal.y < .55f) return false;
        end = hit.point + Vector3.up * (body.position.y - capsule.bounds.min.y + .04f);
        return true;
    }

    private Vector3 Arc(float t)
    {
        return Vector3.Lerp(start, end, t) + Vector3.up * (4f * arcHeight * t * (1f - t));
    }

    internal void TickFlight(float dt, Vector3 target, LayerMask obstacles)
    {
        elapsed += dt;
        if (hover)
        {
            TickHover(dt, target, obstacles);
            return;
        }
        float t = Mathf.Clamp01(elapsed / flightSeconds);
        // Use the dynamic capsule throughout. If a wall stops it, let gravity take
        // over instead of forcing the body through scenery to catch up.
        if (t >= 1f || (body.position - Arc(t)).sqrMagnitude > 4f)
        {
            body.velocity = Vector3.zero;
            Interrupt();
            return;
        }

        float next = Mathf.Min(1f, (elapsed + dt) / flightSeconds);
        body.velocity = (Arc(next) - body.position) / dt;
        if (shotIndex >= 3 || t < .5f + (shotIndex - 1) * shotSpacingFraction) return;

        // An approach may enter firing range late. Never queue out-of-range shots.
        shotIndex++;
        Vector3 origin = airMuzzle != null ? airMuzzle.position : body.position + Vector3.up;
        if (!approach || (target - origin).sqrMagnitude <= shotRange * shotRange)
            gun.FireAirShot(origin, target, obstacles);
    }

    private void TickHover(float dt, Vector3 target, LayerMask obstacles)
    {
        Vector3 flat = target - body.position;
        flat.y = 0f;
        float distance = flat.magnitude;
        Vector3 heading = distance > .01f ? flat / distance : Vector3.zero;
        bool visible = elapsed >= .45f && gun.TickHoverShot(target, flat.sqrMagnitude, airMuzzle, obstacles);
        float speed = owner.MoveSpeed * hoverSpeedMultiplier;
        float gap = distance - (visible ? hoverHoldDistance : 2f);
        Vector3 desired = heading * Mathf.Clamp(gap * 1.5f, 0f, speed);

        // When the capsule catches on a trunk or wall, slide sideways long enough
        // to clear it. Reuse the height probe cadence without another cast.
        if (elapsed >= nextProbe)
        {
            if (elapsed > sidestepUntil + .35f && gap > 2f &&
                Vector3.Dot(body.position - lastProbePosition, heading) < speed * .04f)
                sidestepUntil = elapsed + .8f;
            lastProbePosition = body.position;
            // Look ahead over dunes and cover, independent of the player's jumps.
            nextProbe = elapsed + .18f;
            Vector3 probe = body.position + desired * .45f + Vector3.up * hoverClearance;
            if (Physics.Raycast(probe, Vector3.down, out var hit, 150f, obstacles, QueryTriggerInteraction.Ignore))
                hoverFloor = hit.point.y;
        }
        if (elapsed < sidestepUntil)
            desired = desired * .35f + Vector3.Cross(Vector3.up, desired) * .9f;
        float altitude = hoverFloor + hoverClearance + .35f * Mathf.Sin(elapsed * 2.4f);
        desired.y = Mathf.Clamp((altitude - body.position.y) * 2.6f, -8f, 11f);
        body.velocity = Vector3.MoveTowards(body.velocity, desired, 28f * dt);
    }
}
