using UnityEngine;

/// <summary>One bounded emitter and audio voice per car, independent of pooled enemies.</summary>
[DisallowMultipleComponent]
public sealed class VehicleRunOverFeedback : MonoBehaviour
{
    private ParticleSystem sparks;
    private AudioSource crunch;
    private AudioClip crunchClip;
    private VehicleOrbitCamera orbit;
    private float nextBurst;
    private float nextSound;

    private void Awake()
    {
        VehicleSeat seat = GetComponent<VehicleSeat>();
        if (seat != null && seat.VehicleCamera != null)
            orbit = seat.VehicleCamera.GetComponent<VehicleOrbitCamera>();
        if (orbit == null) orbit = GetComponentInChildren<VehicleOrbitCamera>(true);

        GameObject emitter = new GameObject("Run-over sparks (bounded)");
        emitter.transform.SetParent(transform, false);
        sparks = emitter.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sparks.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 160;
        main.gravityModifier = 1.5f;
        var emission = sparks.emission;
        emission.enabled = false;
        var shape = sparks.shape;
        shape.enabled = false;
        var color = sparks.colorOverLifetime;
        color.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(new[] {
            new GradientColorKey(new Color(1f, 0.85f, 0.35f), 0f),
            new GradientColorKey(new Color(1f, 0.18f, 0.025f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;
        var renderer = sparks.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Resources.Load<Material>("VehicleRunOverSparks");
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 1.8f;
        renderer.velocityScale = 0.06f;

        crunch = emitter.AddComponent<AudioSource>();
        crunch.playOnAwake = false;
        crunch.spatialBlend = 1f;
        crunch.minDistance = 5f;
        crunch.maxDistance = 35f;
        crunch.rolloffMode = AudioRolloffMode.Linear;
        crunch.priority = 90;
        // A short layered metal crunch. Generated once, no audio objects per victim.
        const int rate = 22050;
        float[] samples = new float[(int)(rate * 0.24f)];
        uint noise = 15731;
        float previous = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            noise = noise * 1664525u + 1013904223u;
            float white = ((noise >> 8) / 8388607.5f) - 1f;
            previous = Mathf.Lerp(previous, white, 0.45f);
            float thud = Mathf.Sin(2f * Mathf.PI * (95f * t - 100f * t * t)) * Mathf.Exp(-25f * t);
            float crack = previous * Mathf.Exp(-32f * t);
            float metal = Mathf.Sin(2f * Mathf.PI * 730f * t) * Mathf.Sin(2f * Mathf.PI * 1193f * t) * Mathf.Exp(-28f * t);
            samples[i] = Mathf.Clamp(thud * 0.55f + crack * 0.65f + metal * 0.16f, -1f, 1f);
        }
        crunchClip = AudioClip.Create("Run-over metal crunch", samples.Length, 1, rate, false);
        crunchClip.SetData(samples, 0);
        crunch.clip = crunchClip;
    }

    public void Play(Vector3 point, Vector3 velocity, float strength, bool lethal)
    {
        strength = Mathf.Clamp01(strength);
        if (orbit != null) orbit.AddRunOverKick(point, strength, lethal);
        // Dense crowds still get body fragments for each victim, without an audio wall.
        if (Time.time >= nextBurst && sparks != null)
        {
            nextBurst = Time.time + 0.035f;
            Vector3 forward = velocity.sqrMagnitude > 0.01f ? velocity.normalized : transform.forward;
            int count = Mathf.RoundToInt(Mathf.Lerp(7f, 16f, strength) * (lethal ? 1f : 0.5f));
            for (int i = 0; i < count; i++)
            {
                var particle = new ParticleSystem.EmitParams();
                particle.position = point + Vector3.up * 0.15f;
                particle.velocity = forward * Mathf.Lerp(2f, 7f, strength) +
                    Random.insideUnitSphere * 3.5f + Vector3.up * Random.Range(2f, 5f);
                particle.startLifetime = Random.Range(0.2f, 0.48f);
                particle.startSize = Random.Range(0.045f, 0.09f);
                particle.startColor = lethal ? new Color(1f, 0.7f, 0.2f) : new Color(1f, 0.4f, 0.12f);
                sparks.Emit(particle, 1);
            }
        }
        if (Time.time >= nextSound && crunch != null)
        {
            nextSound = Time.time + 0.065f;
            crunch.transform.position = point;
            crunch.pitch = Random.Range(0.88f, 1.12f) * (lethal ? 0.92f : 1.12f);
            crunch.volume = Mathf.Lerp(0.3f, 0.65f, strength) * (lethal ? 1f : 0.65f);
            crunch.Play();
        }
    }

    private void OnDestroy()
    {
        if (crunchClip != null) Destroy(crunchClip);
    }
}
