using System;
using UnityEngine;

/// <summary>Player-only, non-solid hitscan target. No XP or enemy kill registration.</summary>
[DisallowMultipleComponent]
public sealed class BossRocketTarget : MonoBehaviour, ITurretDamageable
{
    private static int activeCount;
    public static bool HasActive => activeCount > 0;
    private float health;
    private Action intercepted;
    private bool armed, counted;
    private Collider hitbox;
    public void Bind(float hp, Action callback)
    {
        health = Mathf.Max(.1f, hp); intercepted = callback; hitbox = GetComponent<Collider>();
        armed = true;
        if (isActiveAndEnabled && !counted) { activeCount++; counted = true; }
    }
    public static bool IsWeaponHit(Collider col)
    {
        return col != null && col.enabled && col.gameObject.activeInHierarchy &&
            (!col.isTrigger || col.GetComponentInParent<BossRocketTarget>() != null);
    }
    public void TakeDamage(float damage, int criticalHits) => Apply(damage);
    public void TakeDamage(float damage, Vector3 impactPosition, float knockbackForce, int criticalHits) => Apply(damage);
    private void Apply(float damage)
    {
        if (!armed || !isActiveAndEnabled || !(damage > 0f) || float.IsInfinity(damage)) return;
        health -= damage;
        if (health > 0f) return;
        Action callback = intercepted;
        Retire(); callback?.Invoke();
    }
    public void Retire()
    {
        armed = false; intercepted = null;
        if (hitbox != null) hitbox.enabled = false;
        enabled = false;
    }
    private void OnEnable() { if (armed && !counted) { activeCount++; counted = true; } }
    private void OnDisable() { if (counted) { activeCount = Mathf.Max(0, activeCount-1); counted = false; } }
}
