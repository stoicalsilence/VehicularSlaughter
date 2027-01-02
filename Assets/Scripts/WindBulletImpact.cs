using UnityEngine;

/// <summary>One collision burst after a Wind Bullets knockback.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(HordeEnemy))]
public sealed class WindBulletImpact : MonoBehaviour
{
    private readonly Collider[] nearby = new Collider[24];
    private HordeEnemy owner;
    private Rigidbody body;
    private uint generation;
    private float expiresAt;
    private float burstDamage;
    private Vector3 armedPosition;
    private Material particleMaterial;
    private PlayerInventory source;
    private bool armed;
    private HordeEnemy previousBowler;
    private uint previousGeneration;

    private void Awake()
    {
        owner = GetComponent<HordeEnemy>();
        body = GetComponent<Rigidbody>();
    }

    internal void Arm(int stacks, float hitDamage, Material material, PlayerInventory attacker = null)
    {
        if (stacks <= 0) return;
        ArmBurst(Mathf.Max(0f, hitDamage) * (.2f * Mathf.Min(5, stacks)), material, attacker, null);
    }

    private void ArmBurst(float damage, Material material, PlayerInventory attacker, HordeEnemy previous)
    {
        if (owner == null || owner.IsDead) return;
        generation = owner.SpawnGeneration;
        source = attacker;
        armedPosition = body.position;
        expiresAt = Time.time + .7f;
        burstDamage = damage;
        particleMaterial = material;
        previousBowler = previous;
        previousGeneration = previous != null ? previous.SpawnGeneration : 0;
        owner.BowlingWind = this;
        armed = true;
    }

    internal void PassTo(HordeEnemy target)
    {
        // The burst may already have fired in FixedUpdate or the other collision callback.
        // The same launch still carries its original damage for the remaining bowling transfers.
        if (generation != owner.SpawnGeneration || Time.time > expiresAt) return;
        if (!target.TryGetComponent(out WindBulletImpact next))
            next = target.gameObject.AddComponent<WindBulletImpact>();
        next.ArmBurst(burstDamage, particleMaterial, source, owner);
    }

    // Ignore the incoming contact in either callback order, including the proximity check.
    private bool IsPrevious(HordeEnemy other) =>
        other != null && other == previousBowler && other.SpawnGeneration == previousGeneration;

    private void FixedUpdate()
    {
        if (!IsArmed() || body.velocity.sqrMagnitude < 6.25f ||
            (body.position - armedPosition).sqrMagnitude < .16f) return;

        int count = Physics.OverlapSphereNonAlloc(body.position, .9f, nearby, ~0,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider collider = nearby[i];
            if (collider == null) continue;
            HordeEnemy other = collider.GetComponentInParent<HordeEnemy>();
            if (other == null || other == owner || other.IsDead || IsPrevious(other) || !other.isActiveAndEnabled) continue;
            Burst((body.position + other.transform.position) * .5f);
            return;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!IsArmed() || collision.relativeVelocity.sqrMagnitude < 6.25f) return;
        Collider otherCollider = collision.collider;
        if (otherCollider == null || otherCollider.GetComponentInParent<CarController>() != null ||
            otherCollider.GetComponentInParent<PlayerHealth>() != null) return;

        HordeEnemy otherEnemy = otherCollider.GetComponentInParent<HordeEnemy>();
        if (otherEnemy == owner || IsPrevious(otherEnemy) || (otherEnemy != null && otherEnemy.IsDead)) return;
        if (otherEnemy == null && collision.contactCount > 0 &&
            Mathf.Abs(collision.GetContact(0).normal.y) > .6f) return;

        Burst(collision.contactCount > 0 ? collision.GetContact(0).point : body.position);
    }

    private bool IsArmed()
    {
        if (!armed) return false;
        if (Time.time <= expiresAt && owner != null && owner.isActiveAndEnabled &&
            !owner.IsDead && owner.SpawnGeneration == generation) return true;
        armed = false;
        return false;
    }

    private void Burst(Vector3 point)
    {
        armed = false;
        WindBulletBurst.Play(point, particleMaterial);
        ExplosionUtility.DamageEnemies(point, 2.5f, burstDamage, 0f, owner, source: source);
    }

    private void OnDisable() => armed = false;
}

internal static class WindBulletBurst
{
    internal static void Play(Vector3 point, Material material)
    {
        var root = new GameObject("Wind Bullets impact");
        root.transform.position = point;
        var particles = root.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = .35f;
        main.startLifetime = .3f;
        main.startSpeed = 0f;
        main.maxParticles = 48;
        var emission = particles.emission;
        emission.enabled = false;
        var shape = particles.shape;
        shape.enabled = false;
        var renderer = root.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 1.8f;
        renderer.velocityScale = .2f;
        if (material != null) renderer.sharedMaterial = material;
        particles.Play();
        for (int i = 0; i < 36; i++)
        {
            float angle = (i + Random.Range(-.25f, .25f)) * Mathf.PI * 2f / 36f;
            Vector3 direction = new Vector3(Mathf.Cos(angle), Random.Range(-.25f, .45f), Mathf.Sin(angle)).normalized;
            var spark = new ParticleSystem.EmitParams
            {
                position = Vector3.zero,
                velocity = direction * Random.Range(4f, 9f),
                startLifetime = Random.Range(.14f, .3f),
                startSize = Random.Range(.07f, .18f),
                startColor = i % 4 == 0 ? Color.white : new Color(.55f, .9f, 1f, 1f)
            };
            particles.Emit(spark, 1);
        }
        Object.Destroy(root, .5f);
    }
}
