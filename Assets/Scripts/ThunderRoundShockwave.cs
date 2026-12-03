using UnityEngine;

/// <summary>Short-lived, code-authored impact burst for Thunder Round.</summary>
internal static class ThunderRoundShockwave
{
    internal static void Play(Vector3 point, Vector3 normal, float radius, Material material)
    {
        var root = new GameObject("Thunder Round shockwave");
        root.transform.position = point;
        normal = normal.sqrMagnitude > .001f ? normal.normalized : Vector3.up;
        Vector3 tangent = Vector3.Cross(normal, Vector3.up);
        if (tangent.sqrMagnitude < .01f) tangent = Vector3.Cross(normal, Vector3.right);
        tangent.Normalize();
        Vector3 bitangent = Vector3.Cross(normal, tangent);

        ParticleSystem ring = CreateSystem(root.transform, "Electric ring", material, .34f);
        for (int i = 0; i < 40; i++)
        {
            float angle = (i + Random.Range(-.15f, .15f)) * Mathf.PI * 2f / 40f;
            Vector3 direction = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle);
            var particle = new ParticleSystem.EmitParams
            {
                position = direction * .12f + normal * .035f,
                velocity = direction * (radius / .3f),
                startLifetime = .3f,
                startSize = Random.Range(.14f, .26f),
                startColor = i % 4 == 0 ? new Color(1f, 1f, 1f, .95f) : new Color(.25f, .8f, 1f, .9f)
            };
            ring.Emit(particle, 1);
        }

        ParticleSystem sparks = CreateSystem(root.transform, "Electric sparks", material, .46f);
        for (int i = 0; i < 22; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 direction = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle);
            var particle = new ParticleSystem.EmitParams
            {
                position = normal * .06f,
                velocity = direction * Random.Range(radius * 1.5f, radius * 3.5f) + normal * Random.Range(.5f, 3f),
                startLifetime = Random.Range(.16f, .42f),
                startSize = Random.Range(.06f, .13f),
                startColor = i % 3 == 0 ? Color.white : new Color(.35f, .85f, 1f, 1f)
            };
            sparks.Emit(particle, 1);
        }

        Object.Destroy(root, .65f);
    }

    private static ParticleSystem CreateSystem(Transform parent, string name, Material material, float lifetime)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        var particles = child.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = lifetime;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = .2f;
        main.maxParticles = 96;
        var emission = particles.emission;
        emission.enabled = false;
        var shape = particles.shape;
        shape.enabled = false;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.75f, .35f), new GradientAlphaKey(0f, 1f) });
        var color = particles.colorOverLifetime;
        color.enabled = true;
        color.color = fade;
        var size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(new Keyframe(0f, .5f), new Keyframe(.25f, 1f), new Keyframe(1f, 0f)));
        var renderer = child.GetComponent<ParticleSystemRenderer>();
        if (material != null) renderer.sharedMaterial = material;
        particles.Play();
        return particles;
    }
}
