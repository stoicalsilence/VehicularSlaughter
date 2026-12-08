using UnityEngine;

/// <summary>
/// Car-launched grenade impact fuse. Added at runtime, never to the shared player prefab.
/// GrenadeProjectile remains the sole owner of damage, VFX and destruction.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(GrenadeProjectile))]
public sealed class CarGrenadeImpact : MonoBehaviour
{
    private GrenadeProjectile projectile;

    public void Initialize(GrenadeProjectile armedProjectile)
    {
        projectile = armedProjectile;
        enabled = true;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!isActiveAndEnabled || projectile == null || collision == null || collision.collider == null)
            return;

        // Grenades in the same volley should not set each other off.
        if (collision.collider.GetComponentInParent<GrenadeProjectile>() != null)
            return;

        // Enemy and structure impacts may already have detonated in the original
        // projectile callback. Its live flag makes a second Detonate call harmless.
        // Terrain and other solid scenery now detonate here as well.
        projectile.Detonate();
    }
}
