using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Optional prefab behavior. Put this on Ranged prefabs, NOT on Regular/Chunky.
/// No Update/FixedUpdate/coroutines: HordeEnemy's existing managed tick drives it.
/// Elite/EMP are still decided separately on HordeEnemy at spawn time.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(HordeEnemy))]
public sealed class HordeRangedAttack : MonoBehaviour
{
    [Header("Positioning")]
    [SerializeField, Min(1f)] private float minHoldDistance = 10f;
    [SerializeField, Min(1f)] private float maxHoldDistance = 16f;
    [SerializeField, Min(0f)] private float resumeChaseBuffer = 2.5f;

    [Header("Telegraphed Shot")]
    [Tooltip("Aim locks when the warning begins, allowing the player to dodge.")]
    [SerializeField, Min(0.05f)] private float windupSeconds = 0.5f;
    [SerializeField, Min(0.1f)] private float minShotCooldown = 1.8f;
    [SerializeField, Min(0.1f)] private float maxShotCooldown = 2.9f;
    [SerializeField, Min(0f)] private float shotSpreadDegrees = 1.25f;
    [SerializeField, Min(0f)] private float baseProjectileDamage = 8f;
    [SerializeField, Min(0f)] private float targetHeight = 1f;
    [Tooltip("Child located at the muzzle (optional). Otherwise an offset is used.")]
    [SerializeField] private Transform muzzle;
    [Tooltip("Optional glowing child enabled only during windup; normally inactive.")]
    [SerializeField] private GameObject chargeIndicator;
    [SerializeField] private AudioClip shotSound;
    [SerializeField, Range(0f, 1f)] private float shotVolume = 0.6f;

    private HordeEnemy owner;
    private float holdDistance;
    private bool holding;
    private bool charging;
    private float nextActionTime;
    private Vector3 lockedAimPoint;
    private Vector3 chargeRestPosition;

    private void Awake()
    {
        if (chargeIndicator != null) chargeRestPosition = chargeIndicator.transform.localPosition;
    }

    internal bool IsChargeVisual(Transform rendererTransform)
    {
        return chargeIndicator != null &&
               rendererTransform.IsChildOf(chargeIndicator.transform);
    }

    internal void ResetForPool()
    {
        holding = false;
        CancelCharge();
        nextActionTime = 0f;
        lockedAimPoint = Vector3.zero;
    }

    internal void ResetForSpawn(HordeEnemy enemy)
    {
        owner = enemy;
        ResetForPool();
        float low = Mathf.Max(1f, minHoldDistance);
        float high = Mathf.Max(low, maxHoldDistance);
        holdDistance = Random.Range(low, high);
        nextActionTime = Time.time + Random.Range(0.2f, 1f);
    }

    internal void CancelForKnockback()
    {
        CancelCharge();
        nextActionTime = Time.time + Random.Range(0.5f, 1f);
    }

    /// <returns>True when holding and movement was handled. False means chase normally.</returns>
    internal bool ManagedTick(float dt, Vector3 targetPosition, Vector3 horizontalToPlayer, LayerMask obstacles)
    {
        if (owner == null || !isActiveAndEnabled) return false;

        Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.15f;
        if (!HasShot(targetPosition, horizontalToPlayer.sqrMagnitude, origin, obstacles, 1f, out var aimPoint))
            return false;
        TickShot(aimPoint, owner.BrakeAndFaceRanged(dt, horizontalToPlayer), muzzle);
        return true;
    }

    // Hovering uses the same range roll, line of sight, locked warning and cooldown.
    // The pack handles movement, so the gun can charge without coming to a stop.
    internal bool TickHoverShot(Vector3 target, float distanceSqr, Transform barrel, LayerMask obstacles)
    {
        if (owner == null || !isActiveAndEnabled || barrel == null) return false;
        if (!HasShot(target, distanceSqr, barrel.position, obstacles, 2f, out var aimPoint)) return false;
        TickShot(aimPoint, true, barrel);
        return true;
    }

    private bool HasShot(Vector3 targetPosition, float distanceSqr, Vector3 origin,
        LayerMask obstacles, float rangeMultiplier, out Vector3 aimPoint)
    {
        float resume = holdDistance + Mathf.Max(0f, resumeChaseBuffer);
        float range = (holding ? resume : holdDistance) * rangeMultiplier;
        HordeManager manager = HordeManager.Instance;
        aimPoint = manager != null
            ? manager.GetRangedAimPoint(targetPosition, targetHeight)
            : targetPosition + Vector3.up * targetHeight;
        bool canHold = distanceSqr <= range * range &&
                       !Physics.Linecast(origin, aimPoint, obstacles, QueryTriggerInteraction.Ignore);
        if (holding && !canHold)
        {
            holding = false;
            CancelCharge();
        }
        else if (!holding && canHold)
        {
            holding = true;
            nextActionTime = Mathf.Max(nextActionTime, Time.time + 0.2f);
        }
        return holding;
    }

    private void TickShot(Vector3 aimPoint, bool canCharge, Transform barrel)
    {
        if (charging)
        {
            if (Time.time >= nextActionTime)
            {
                Fire(barrel);
                CancelCharge();
                nextActionTime = Time.time + Random.Range(
                    Mathf.Max(0.1f, minShotCooldown),
                    Mathf.Max(Mathf.Max(0.1f, minShotCooldown), maxShotCooldown));
            }
            return;
        }

        if (!canCharge || Time.time < nextActionTime) return;
        charging = true;
        lockedAimPoint = aimPoint;
        nextActionTime = Time.time + Mathf.Max(0.05f, windupSeconds);
        if (chargeIndicator != null)
        {
            if (barrel != null && barrel != muzzle) chargeIndicator.transform.position = barrel.position;
            chargeIndicator.SetActive(true);
        }
    }

    internal void SuspendForFlight()
    {
        holding = false;
        CancelCharge();
    }

    internal void FireAirShot(Vector3 origin, Vector3 targetPosition, LayerMask obstacles)
    {
        HordeManager manager = HordeManager.Instance;
        if (manager == null) return;
        Vector3 aim = manager.GetRangedAimPoint(targetPosition, targetHeight);
        if (!Physics.Linecast(origin, aim, obstacles, QueryTriggerInteraction.Ignore))
            FireFrom(origin, aim);
    }

    private void Fire(Transform barrel)
    {
        Vector3 origin;
        if (barrel != null)
        {
            origin = barrel.position;
        }
        else
        {
            Vector3 forward = lockedAimPoint - owner.transform.position;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : owner.transform.forward;
            origin = owner.transform.position + Vector3.up * 1.15f + forward * 0.7f;
        }

        FireFrom(origin, lockedAimPoint);
    }

    private void FireFrom(Vector3 origin, Vector3 aim)
    {
        HordeManager manager = HordeManager.Instance;
        if (manager == null || owner == null || owner.IsDead) return;
        Vector3 direction = aim - origin;
        if (direction.sqrMagnitude < 0.0001f) return;
        direction.Normalize();
        if (shotSpreadDegrees > 0f)
            direction = Quaternion.AngleAxis(
                Random.Range(-shotSpreadDegrees, shotSpreadDegrees), Vector3.up) * direction;

        float damage = Mathf.Max(0f, baseProjectileDamage) * owner.DamageMultiplier;
        if (manager.FireRangedProjectile(origin, direction, damage, owner) && shotSound != null)
            AudioManager.Play3D(shotSound, origin, shotVolume, 1, 1, 80);
    }

    private void CancelCharge()
    {
        charging = false;
        if (chargeIndicator != null && chargeIndicator.activeSelf)
        {
            chargeIndicator.SetActive(false);
            chargeIndicator.transform.localPosition = chargeRestPosition;
        }
    }
}
