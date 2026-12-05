using System.Collections.Generic;
using UnityEngine;

/// <summary>Shared airstrike/car/grenade explosion VFX and combat-target damage.</summary>
public static class ExplosionUtility
{
    public static void Explode(GameObject effectPrefab, Vector3 damageCentre,
        Vector3 visualPosition, float radius, float damage, float knockback,
        float visualScale, float lifetime)
    {
        if (effectPrefab != null && visualScale > 0f)
        {
            GameObject explosion = Object.Instantiate(effectPrefab, visualPosition, Quaternion.identity);
            explosion.transform.localScale *= visualScale;
            foreach (ParticleSystem ps in explosion.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
            Object.Destroy(explosion, Mathf.Max(0.1f, lifetime));
        }
        DamageEnemies(damageCentre, radius, damage, knockback);
    }

    // Also available for projectiles that own their own VFX. Do not call both methods for one blast.
    public static void DamageEnemies(Vector3 centre, float radius, float damage, float knockback,
        Component excludedTarget = null)
    {
        if (damage <= 0f || radius <= 0f || float.IsNaN(damage) || float.IsInfinity(damage)) return;
        Collider[] hits = Physics.OverlapSphere(centre, radius, ~0, QueryTriggerInteraction.Ignore);
        var enemies = new Dictionary<HordeEnemy, uint>();
        var structures = new HashSet<DestructibleEnemyStructure>();
        // Snapshot before callbacks: a kill can cause another explosion and pool reuse.
        foreach (Collider hit in hits)
        {
            if (hit == null) continue;
            HordeEnemy enemy = hit.GetComponentInParent<HordeEnemy>();
            if (enemy != null)
            {
                if (enemy != excludedTarget && !enemy.IsDead && enemy.isActiveAndEnabled && !enemies.ContainsKey(enemy))
                    enemies.Add(enemy, enemy.SpawnGeneration);
                continue;
            }
            var structure = hit.GetComponentInParent<DestructibleEnemyStructure>();
            if (structure != null && structure != excludedTarget && structure.IsTargetable) structures.Add(structure);
        }
        foreach (var target in enemies)
            if (target.Key != null && target.Key.isActiveAndEnabled && !target.Key.IsDead && target.Key.SpawnGeneration == target.Value)
                target.Key.TakeDamage(damage, centre, Mathf.Max(0f, knockback), 0);
        foreach (var structure in structures)
            if (structure != null && structure.IsTargetable)
                structure.TakeDamage(damage, centre, Mathf.Max(0f, knockback), 0);
    }
}
