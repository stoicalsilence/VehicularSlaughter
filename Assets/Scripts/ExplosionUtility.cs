using System.Collections.Generic;
using UnityEngine;

/// <summary>Shared airstrike/car/grenade explosion VFX and combat-target damage.</summary>
public static class ExplosionUtility
{
    public static void Explode(GameObject effectPrefab, Vector3 damageCentre,
        Vector3 visualPosition, float radius, float damage, float knockback,
        float visualScale, float lifetime, float edgeDamage = 1f, float structureDamageMultiplier = 1f,
        PlayerInventory source = null)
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
        DamageEnemies(damageCentre, radius, damage, knockback, null, edgeDamage, structureDamageMultiplier, source);
    }

    // Also available for projectiles that own their own VFX. Do not call both methods for one blast.
    public static void DamageEnemies(Vector3 centre, float radius, float damage, float knockback,
        Component excludedTarget = null, float edgeDamage = 1f, float structureDamageMultiplier = 1f,
        PlayerInventory source = null)
    {
        if (damage <= 0f || radius <= 0f || float.IsNaN(damage) || float.IsInfinity(damage)) return;
        Collider[] hits = Physics.OverlapSphere(centre, radius, ~0, QueryTriggerInteraction.Ignore);
        var enemies = new Dictionary<HordeEnemy, (uint generation, float damage)>();
        var structures = new Dictionary<DestructibleEnemyStructure, float>();
        float DamageAt(Collider hit)
        {
            if (edgeDamage >= 1f) return damage;
            // Unity only supports ClosestPoint on primitives and convex meshes.
            Vector3 closest = hit is MeshCollider mesh && !mesh.convex
                ? hit.bounds.ClosestPoint(centre) : hit.ClosestPoint(centre);
            float distance = Vector3.Distance(centre, closest);
            return damage * Mathf.Lerp(1f, Mathf.Clamp01(edgeDamage), distance / radius);
        }
        // Snapshot before callbacks: a kill can cause another explosion and pool reuse.
        foreach (Collider hit in hits)
        {
            if (hit == null) continue;
            HordeEnemy enemy = hit.GetComponentInParent<HordeEnemy>();
            if (enemy != null)
            {
                if (enemy != excludedTarget && !enemy.IsDead && enemy.isActiveAndEnabled)
                {
                    enemies.TryGetValue(enemy, out var previous);
                    enemies[enemy] = (enemy.SpawnGeneration, Mathf.Max(previous.damage, DamageAt(hit)));
                }
                continue;
            }
            var structure = hit.GetComponentInParent<DestructibleEnemyStructure>();
            if (structure != null && structure != excludedTarget && structure.IsTargetable)
            {
                structures.TryGetValue(structure, out float previousDamage);
                structures[structure] = Mathf.Max(previousDamage, DamageAt(hit));
            }
        }
        foreach (var target in enemies)
            if (target.Key != null && target.Key.isActiveAndEnabled && !target.Key.IsDead && target.Key.SpawnGeneration == target.Value.generation)
                PlayerInventory.DealHit(source, target.Key, target.Value.damage, centre, Mathf.Max(0f, knockback));
        foreach (var structure in structures)
        {
            if (structure.Key == null || !structure.Key.IsTargetable) continue;
            float amount = structure.Value;
            if (structureDamageMultiplier != 1f && structure.Key.IsEmplacement)
                amount *= structureDamageMultiplier;
            PlayerInventory.DealHit(source, structure.Key, amount, centre, Mathf.Max(0f, knockback));
        }
    }
}
