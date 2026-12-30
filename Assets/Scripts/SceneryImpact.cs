using UnityEngine;

[DisallowMultipleComponent]
public class SceneryImpact : MonoBehaviour
{
    [Tooltip("Ground enemies steer around this obstacle until it is uprooted.")]
    [SerializeField] private bool steerEnemiesAround;
    public bool SteerEnemiesAround => steerEnemiesAround && !activated;

    [Header("Impact Requirements")]

    [SerializeField, Min(0f)]
    private float minimumImpactSpeedKmh = 25f;

    [SerializeField, Min(0f)]
    private float minimumImpactImpulse = 500f;

    [SerializeField]
    private LayerMask impactLayers = ~0;

    [Header("Impact Response")]

    [SerializeField, Min(0f)]
    private float impactVelocityBoost = 5f;

    [SerializeField, Min(0f)]
    private float upwardVelocityBoost = 1.5f;

    [SerializeField, Min(0f)]
    private float angularVelocityBoost = 3f;

    [Tooltip("Fraction of the incoming horizontal speed into a breakaway prop to keep after it gives way. Zero leaves the collision response unchanged.")]
    [SerializeField, Range(0f, 1f)]
    private float retainedImpactSpeed;

    [Header("Rigidbody Settings")]

    [SerializeField, Min(0.1f)]
    private float mass = 150f;

    [SerializeField, Min(0f)]
    private float impulseMultiplier = 0.5f;

    [SerializeField, Min(0f)]
    private float maximumTransferredImpulse = 2000f;

    [Header("Pickup Drop")]
    [SerializeField] private bool spawnPickupOnUnearth;
    [SerializeField, Range(0f, 100f)]
    [Tooltip("Percent chance to drop one pickup when Spawn Pickup On Unearth is enabled.")]
    private float pickupDropChance = 100f;
    [SerializeField] private GameObject healingPickupPrefab;
    [SerializeField] private GameObject repairPickupPrefab;
    [SerializeField] private AudioClip pickupSpawnSound;

    private bool activated;

    public bool IsActivated => activated;

    public AudioClip optionalSound;

    private void OnCollisionEnter(Collision collision)
    {
        if (activated)
            return;

        if (collision.rigidbody == null)
            return;

        // A wide enemy can catch a corner even when its forward rays miss the trunk.
        if (steerEnemiesAround && collision.contactCount > 0 &&
            collision.rigidbody.TryGetComponent(out HordeEnemy enemy))
            enemy.NoticeTree(collision.GetContact(0).thisCollider);

        // Only accept impacts from allowed layers.
        if ((impactLayers.value &
            (1 << collision.gameObject.layer)) == 0)
            return;

        float impactSpeedKmh =
            collision.relativeVelocity.magnitude * 3.6f;

        float impactImpulse = collision.impulse.magnitude;

        if (impactSpeedKmh < minimumImpactSpeedKmh)
            return;

        if (impactImpulse < minimumImpactImpulse)
            return;

        if (collision.contactCount == 0)
            return;

        ContactPoint contact = collision.GetContact(0);

        Vector3 direction = contact.normal;

        Vector3 awayFromVehicle =
            contact.point - collision.rigidbody.worldCenterOfMass;

        if (Vector3.Dot(direction, awayFromVehicle) < 0f)
            direction = -direction;

        float transferredImpulse = Mathf.Min(
            impactImpulse * impulseMultiplier,
            maximumTransferredImpulse
        );

        ActivatePhysics(
            contact.point,
            direction * transferredImpulse
        );

        // The solver treats the rooted prop as static for this step. Only
        // recover speed lost into this contact, never boost a glancing pass.
        if (retainedImpactSpeed > 0f && !collision.rigidbody.isKinematic)
        {
            Rigidbody vehicle = collision.rigidbody;
            Vector3 axis = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            float incoming = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, axis));
            float lost = incoming * retainedImpactSpeed - Vector3.Dot(vehicle.velocity, axis);
            float recovery = Mathf.Clamp(lost, 0f, impactImpulse / vehicle.mass);
            vehicle.AddForce(axis * recovery, ForceMode.VelocityChange);
        }
    }

    public void ActivatePhysics(
    Vector3 impactPoint,
    Vector3 impulse)
    {
        if (activated)
            return;

        activated = true;

        if (spawnPickupOnUnearth && pickupDropChance > 0f &&
            (pickupDropChance >= 100f || Random.value < pickupDropChance / 100f))
        {
            GameObject pickup = RunChallenge.NoRegen ? repairPickupPrefab : RunChallenge.OnFoot ? healingPickupPrefab :
                Random.value < 0.5f ? healingPickupPrefab : repairPickupPrefab;
            if (pickup != null)
            {
                Vector3 spawnPosition = transform.position;
                Instantiate(pickup, spawnPosition, Quaternion.identity);
                if (pickupSpawnSound != null)
                    AudioManager.Play3D(pickupSpawnSound, spawnPosition);
            }
        }

        Rigidbody rb = GetComponent<Rigidbody>();

        if (rb == null)
            rb = gameObject.AddComponent<Rigidbody>();

        rb.mass = mass;
        rb.isKinematic = false;
        rb.useGravity = true;

        rb.interpolation =
            RigidbodyInterpolation.Interpolate;

        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousSpeculative;

        rb.maxAngularVelocity = 15f;

        if (optionalSound != null)
        {
            AudioManager.Play3D(
                optionalSound,
                transform.position,
                0.7f, 1, 1, 30
            );
        }

        rb.WakeUp();

        // Apply the original physical impact.
        rb.AddForceAtPosition(
            impulse,
            impactPoint,
            ForceMode.Impulse
        );

        // Calculate horizontal impact direction.
        Vector3 direction = Vector3.ProjectOnPlane(
            impulse,
            Vector3.up
        ).normalized;

        if (direction.sqrMagnitude < 0.001f)
            return;

        // Scale the additional response by impact strength.
        float strength = Mathf.Clamp01(
            impulse.magnitude /
            Mathf.Max(maximumTransferredImpulse, 1f)
        );

        // Give the object an immediate directional jolt.
        rb.AddForce(
            (direction * impactVelocityBoost +
             Vector3.up * upwardVelocityBoost) * strength,
            ForceMode.VelocityChange
        );

        // Rotate the tree in the direction of the impact.
        Vector3 rotationAxis = Vector3.Cross(
            Vector3.up,
            direction
        ).normalized;

        rb.angularVelocity +=
            rotationAxis * angularVelocityBoost * strength;
    }
}
