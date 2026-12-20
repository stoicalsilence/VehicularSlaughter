using UnityEngine;

/// <summary>A thrown grenade's independent, timed life, sharing the airstrike explosion service.</summary>
[DisallowMultipleComponent]
public sealed class GrenadeProjectile : MonoBehaviour
{
    private GameObject explosionPrefab;
    private AudioClip bounceSound;
    private float damage;
    private float radius, edgeDamage;
    private float knockback;
    private float visualScale;
    private float explosionLifetime;
    private float fuseRemaining;
    private float nextBounceSoundTime;
    private bool live;
    private PlayerInventory source;

    public void Arm(GameObject explosion, float explosionDamage, float explosionRadius,
        float explosionKnockback, float explosionVisualScale, float visualLifetime,
        float fuseSeconds, AudioClip bounceAudio, float edgeDamageFraction = 1f, PlayerInventory attacker = null)
    {
        explosionPrefab = explosion;
        source = attacker;
        damage = Mathf.Max(0f, explosionDamage);
        radius = Mathf.Max(0f, explosionRadius);
        knockback = Mathf.Max(0f, explosionKnockback);
        visualScale = Mathf.Max(0.01f, explosionVisualScale);
        explosionLifetime = Mathf.Max(0.1f, visualLifetime);
        fuseRemaining = Mathf.Max(0.1f, fuseSeconds);
        bounceSound = bounceAudio;
        edgeDamage = edgeDamageFraction;
        nextBounceSoundTime = 0f;
        live = true;
    }

    private void Update()
    {
        if (!live) return;
        fuseRemaining -= Time.deltaTime;
        if (fuseRemaining <= 0f) Detonate();
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!live) return;
        HordeEnemy enemy = collision.collider.GetComponentInParent<HordeEnemy>();
        if (enemy != null && !enemy.IsDead)
        {
            Detonate();
            return;
        }
        DestructibleEnemyStructure structure =
            collision.collider.GetComponentInParent<DestructibleEnemyStructure>();
        if (structure != null && structure.IsTargetable)
        {
            Detonate();
            return;
        }
        if (bounceSound == null || Time.time < nextBounceSoundTime ||
            collision.relativeVelocity.sqrMagnitude < 4f) return;
        nextBounceSoundTime = Time.time + 0.15f;
        AudioManager.Play3D(bounceSound, transform.position, 0.6f, 1, 12, 30);
    }

    public void Detonate()
    {
        if (!live) return;
        live = false;
        Vector3 blastPoint = transform.position;
        ExplosionUtility.Explode(explosionPrefab, blastPoint,
            blastPoint + Vector3.up * 0.3f, radius, damage, knockback,
            visualScale, explosionLifetime, edgeDamage, source: source);
        Destroy(gameObject);
    }
}
