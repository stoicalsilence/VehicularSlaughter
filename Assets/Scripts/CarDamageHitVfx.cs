using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Reusable, world-space hit burst for vehicle hull damage.</summary>
[DisallowMultipleComponent]
public sealed class CarDamageHitVfx : MonoBehaviour
{
    [Header("Hull hit burst")]
    [SerializeField, Range(.5f, 2f)] private float flashScale = 1f;
    [SerializeField, Range(8, 40)] private int sparkBurstCount = 24;
    [SerializeField, Range(2f, 9f)] private float sparkSpeed = 5f;
    [SerializeField, Range(0f, 8f)] private float hitLightIntensity = 4.5f;
    [SerializeField, Range(2f, 8f)] private float hitLightRange = 5f;

    private ParticleSystem flash;
    private ParticleSystem sparks;
    private ParticleSystem embers;
    private Material additiveMaterial;
    private Light hitLight;
    private float lightEndTime;
    private float lightPeak;

    private void Awake()
    {
        Shader shader = Resources.Load<Shader>("TarotSolarAdditive");
        if (shader == null) shader = Shader.Find("Custom/Tarot/SolarAdditive");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogWarning("Car hit particles need the TarotSolarAdditive shader.", this);
            enabled = false;
            return;
        }

        additiveMaterial = new Material(shader) { name = "Car hit additive (runtime)" };
        additiveMaterial.SetFloat("_Radial", 1f);

        flash = CreateSystem("Hull hit flash", 8, ParticleSystemRenderMode.Billboard);
        sparks = CreateSystem("Hull hit sparks", 120, ParticleSystemRenderMode.Stretch);
        embers = CreateSystem("Hull hit embers", 80, ParticleSystemRenderMode.Billboard);

        var sparkMain = sparks.main;
        sparkMain.gravityModifier = 1.4f;
        var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.lengthScale = 2.3f;
        sparkRenderer.velocityScale = .3f;

        var emberMain = embers.main;
        emberMain.gravityModifier = .65f;

        var lightObject = new GameObject("Hull hit light");
        lightObject.transform.SetParent(transform, false);
        hitLight = lightObject.AddComponent<Light>();
        hitLight.type = LightType.Point;
        hitLight.color = new Color(1f, .43f, .12f);
        hitLight.range = hitLightRange;
        hitLight.shadows = LightShadows.None;
        hitLight.enabled = false;
    }

    private ParticleSystem CreateSystem(string label, int capacity, ParticleSystemRenderMode mode)
    {
        var child = new GameObject(label);
        child.transform.SetParent(transform, false);
        var system = child.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = system.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = capacity;
        main.startSpeed = 0f;

        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;
        var fade = system.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.85f, .25f), new GradientAlphaKey(0f, 1f) });
        fade.color = new ParticleSystem.MinMaxGradient(gradient);

        var renderer = child.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = additiveMaterial;
        renderer.renderMode = mode;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    public void Burst(Vector3 point, Vector3 outward, float strength)
    {
        if (flash == null) return;
        strength = Mathf.Clamp01(strength);
        outward = outward.sqrMagnitude > .001f ? outward.normalized : transform.right;
        point += outward * .12f;

        Emit(flash, point, Vector3.zero, .22f, flashScale * Mathf.Lerp(1.25f, 2.1f, strength),
            new Color(1f, .69f, .33f, .9f));
        Emit(flash, point + Vector3.up * .18f, Vector3.zero, .11f,
            flashScale * Mathf.Lerp(.55f, .9f, strength), new Color(1f, .96f, .78f, 1f));

        int sparkCount = Mathf.RoundToInt(Mathf.Lerp(sparkBurstCount * .6f, sparkBurstCount, strength));
        for (int i = 0; i < sparkCount; i++)
        {
            Vector3 direction = (outward * Random.Range(.55f, 1.15f) +
                                 Vector3.up * Random.Range(.15f, .85f) +
                                 Random.insideUnitSphere * .65f).normalized;
            Emit(sparks, point + Random.insideUnitSphere * .15f,
                direction * Random.Range(sparkSpeed * .6f, sparkSpeed * 1.2f), Random.Range(.32f, .58f),
                Random.Range(.11f, .19f), i % 4 == 0
                    ? new Color(1f, .96f, .72f, 1f)
                    : new Color(1f, .48f, .12f, .9f));
        }

        int emberCount = Mathf.RoundToInt(Mathf.Lerp(5f, 9f, strength));
        for (int i = 0; i < emberCount; i++)
        {
            Emit(embers, point + Random.insideUnitSphere * .2f,
                outward * Random.Range(.5f, 1.8f) + Vector3.up * Random.Range(.5f, 2f) +
                Random.insideUnitSphere, Random.Range(.55f, .95f),
                Random.Range(.09f, .17f), new Color(1f, .26f, .06f, .85f));
        }

        hitLight.transform.position = point;
        hitLight.range = Mathf.Lerp(hitLightRange * .76f, hitLightRange, strength);
        lightPeak = Mathf.Lerp(hitLightIntensity * .6f, hitLightIntensity, strength);
        lightEndTime = Time.time + .2f;
        hitLight.intensity = lightPeak;
        hitLight.enabled = true;
    }

    private static void Emit(ParticleSystem system, Vector3 point, Vector3 velocity,
        float lifetime, float size, Color color)
    {
        var particle = new ParticleSystem.EmitParams
        {
            position = point,
            velocity = velocity,
            startLifetime = lifetime,
            startSize = size,
            startColor = color
        };
        system.Emit(particle, 1);
    }

    private void Update()
    {
        if (hitLight == null || !hitLight.enabled) return;
        float remaining = (lightEndTime - Time.time) / .2f;
        hitLight.intensity = lightPeak * Mathf.Clamp01(remaining);
        if (remaining <= 0f) hitLight.enabled = false;
    }

    private void OnDestroy()
    {
        if (additiveMaterial != null) Destroy(additiveMaterial);
    }
}
