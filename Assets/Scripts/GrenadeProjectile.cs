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
    private GameObject splitPrefab;
    private int children, fragments;
    private float childScale, fragmentDamage;
    private Material tracer;

    public void Arm(GameObject explosion, float explosionDamage, float explosionRadius,
        float explosionKnockback, float explosionVisualScale, float visualLifetime,
        float fuseSeconds, AudioClip bounceAudio, float edgeDamageFraction = 1f, PlayerInventory attacker = null,
        GameObject grenadePrefab = null, bool fromCar = false)
    {
        explosionPrefab = explosion;
        // Launcher shots inherit grenade items without triggering on-foot knife effects.
        source = fromCar ? null : attacker;
        splitPrefab = grenadePrefab;
        children = attacker != null && grenadePrefab != null ? attacker.ChildCount : 0;
        fragments = attacker != null ? attacker.FragmentCount : 0;
        if (attacker != null)
        {
            childScale = attacker.ChildDamage;
            fragmentDamage = attacker.FragmentDamage;
            tracer = attacker.FragmentTracer;
        }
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
        if (fragments > 0) FireFragments(blastPoint + Vector3.up * .35f);
        if (children > 0) Split(blastPoint + Vector3.up * .3f);
        Destroy(gameObject);
    }

    private void Split(Vector3 centre)
    {
        float start = Random.Range(0f, 360f);
        Collider parent = GetComponent<Collider>();
        for (int i = 0; i < children; i++)
        {
            Vector3 outward = Quaternion.Euler(0, start + 360f * i / children, 0) * Vector3.forward;
            var mini = Instantiate(splitPrefab, centre + outward * .35f, Random.rotation);
            mini.transform.localScale *= .6f;
            mini.SetActive(true);
            var body = mini.GetComponent<Rigidbody>();
            if (body == null) body = mini.AddComponent<Rigidbody>();
            body.isKinematic = false;
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.velocity = outward * 4f + Vector3.up * 3f;
            body.angularVelocity = Random.onUnitSphere * 10f;
            var collider = mini.GetComponent<Collider>();
            if (collider != null && parent != null) Physics.IgnoreCollision(collider, parent);
            var child = mini.GetComponent<GrenadeProjectile>();
            if (child == null) child = mini.AddComponent<GrenadeProjectile>();
            child.enabled = true;
            // No inventory or prefab on the second generation. Copy only scaled fragments.
            child.Arm(explosionPrefab, damage * childScale, radius * .6f, knockback * childScale,
                visualScale * .6f, explosionLifetime, .85f, bounceSound, edgeDamage);
            child.source = source;
            child.fragments = fragments;
            child.fragmentDamage = fragmentDamage * childScale;
            child.tracer = tracer;
        }
    }

    private void FireFragments(Vector3 centre)
    {
        // Short hitscan projectiles, like the turret. Scenery blocks each ray independently.
        float start = Random.Range(0f, 360f);
        var rays = new Vector3[fragments];
        for (int i = 0; i < fragments; i++)
        {
            Vector3 direction = Quaternion.Euler(Random.Range(-5f, 2f), start + i * 360f / fragments, 0) * Vector3.forward;
            float distance = Mathf.Max(10f, radius * 2f);
            if (Physics.Raycast(centre, direction, out RaycastHit hit, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                distance = hit.distance;
                var target = hit.collider.GetComponentInParent<ITurretDamageable>();
                if (target != null) target.TakeDamage(fragmentDamage, hit.point, 0f, 0);
            }
            rays[i] = direction * distance;
        }
        OrdnanceFX.Fragments(centre, rays, tracer);
    }
}
