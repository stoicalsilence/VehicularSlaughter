using UnityEngine;

[DisallowMultipleComponent]
public sealed class DecoyCar : MonoBehaviour
{
    internal const string ItemName = "Decoy Car";
    private const float LureRadius = 18f;
    private const float BlastRadius = 8f;
    private const float BlastDamage = 50f;
    private const float BlastVisualScale = 2f;

    private HordeManager horde;
    private float detonateAt = float.PositiveInfinity;
    private GameObject explosionPrefab;
    private float explosionLifetime;
    private float blastRadius = BlastRadius;
    private float blastDamage = BlastDamage;

    internal void Arm(HordeManager manager, float fuseSeconds, GameObject effectPrefab, float effectLifetime,
        CarStats sourceStats)
    {
        horde = manager;
        detonateAt = Time.time + Mathf.Max(0.1f, fuseSeconds);
        explosionPrefab = effectPrefab;
        explosionLifetime = effectLifetime;
        blastRadius = sourceStats != null ? sourceStats.carExplosionDamageRange : BlastRadius;
        blastDamage = sourceStats != null ? sourceStats.carExplosionDamage : BlastDamage;
        foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        if (horde != null)
            horde.RegisterDecoyCar(this);
    }

    internal bool TryGetTarget(Vector3 enemyPosition, ref float nearestDistanceSquared, out Vector3 position)
    {
        position = transform.position;
        float distanceSquared = (position - enemyPosition).sqrMagnitude;
        if (Time.time >= detonateAt || distanceSquared > LureRadius * LureRadius ||
            distanceSquared >= nearestDistanceSquared)
            return false;

        nearestDistanceSquared = distanceSquared;
        return true;
    }

    private void Update()
    {
        if (horde != null && !horde.IsRunning)
        {
            Destroy(gameObject);
            return;
        }
        if (Time.time < detonateAt)
            return;

        Vector3 position = transform.position;
        gameObject.SetActive(false);
        Destroy(gameObject);
        ExplosionUtility.Explode(explosionPrefab, position, position + Vector3.up * 2f,
            blastRadius, blastDamage, 0f, BlastVisualScale * blastRadius / BlastRadius, explosionLifetime);
    }

    private void OnDisable()
    {
        if (horde != null)
            horde.UnregisterDecoyCar(this);
    }
}
