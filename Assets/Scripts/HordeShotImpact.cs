using UnityEngine;

/// <summary>One set of capped world-space emitters shared by the whole projectile pool.</summary>
public sealed class HordeShotImpact : MonoBehaviour
{
    [SerializeField] private ParticleSystem flash, sparks, dirt, dust;
    [SerializeField, Range(0, 16)] private int sparkCount = 8;
    [SerializeField, Range(0, 10)] private int dirtCount = 5;

    public void Burst(Vector3 point, Vector3 normal, Vector3 incoming, bool soil)
    {
        Vector3 origin = point + normal * .07f;
        Vector3 ricochet = Vector3.Reflect(incoming, normal);
        // Lay the glow on the hit surface so the ground doesn't slice through it.
        if (flash != null)
        {
            var glow = new ParticleSystem.EmitParams
            {
                position = origin,
                rotation3D = Quaternion.FromToRotation(Vector3.forward, normal).eulerAngles
            };
            flash.Emit(glow, 1);
        }
        for (int i = 0; i < sparkCount; i++)
        {
            Vector3 scatter = Random.insideUnitSphere;
            Vector3 spray = Vector3.ProjectOnPlane(scatter, normal) + normal * Random.Range(.14f, .85f);
            Emit(sparks, origin, (spray + ricochet * .45f) * Random.Range(4f, 9f));
        }

        if (!soil) return;
        for (int i = 0; i < dirtCount; i++)
            Emit(dirt, origin, normal * Random.Range(1.7f, 4.1f) + Random.insideUnitSphere * 2.2f);
        for (int i = 0; i < 3; i++)
            Emit(dust, origin, normal * .85f + Vector3.ProjectOnPlane(Random.insideUnitSphere, normal) * 2.7f);
    }

    private static void Emit(ParticleSystem system, Vector3 point, Vector3 velocity)
    {
        if (system == null) return;
        var particle = new ParticleSystem.EmitParams { position = point, velocity = velocity };
        system.Emit(particle, 1);
    }

    public void Clear()
    {
        if (flash) flash.Clear();
        if (sparks) sparks.Clear();
        if (dust) dust.Clear();
        if (dirt) dirt.Clear();
    }
}
