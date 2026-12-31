using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Built-in pipeline: procedural additive beam, converging charge motes and ground sparks.</summary>
[DisallowMultipleComponent]
public sealed class SolarLaserVisual : MonoBehaviour
{
    private Transform origin;
    private Renderer core;
    private MaterialPropertyBlock originalCore, coreBlock;
    private Material beamMaterial, particleMaterial, smokeMaterial;
    private LineRenderer halo, beam, hotCore, chargeRing;
    private ParticleSystem motes, impactSparks, impactSmoke, impactFlare;
    private Light contactLight;
    private readonly ParticleSystem.Particle[] flareParticles = new ParticleSystem.Particle[2];
    private float impactIntensity = 1f, sparkCredit, smokeCredit;
    private bool impactActive, reducedContact;
    private Vector3 previousImpact;
    private bool havePreviousImpact;
    private float credit, age;
    private readonly Vector3[] ring = new Vector3[49];
    private static readonly Color Amber = new Color(1f, .52f, .075f);
    private static readonly Color WhiteHot = new Color(1f, .94f, .68f);
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

    public void Initialize(Transform muzzle, Renderer emissive, float intensity = 1f, bool smoke = true, bool light = true)
    {
        origin = muzzle; core = emissive;
        Shader shader = Resources.Load<Shader>("TarotSolarAdditive");
        if (shader == null) shader = Shader.Find("Custom/Tarot/SolarAdditive");
        if (shader == null || !shader.isSupported) throw new System.InvalidOperationException("TarotSolarAdditive shader missing or unsupported.");
        beamMaterial = new Material(shader); particleMaterial = new Material(shader);
        particleMaterial.SetFloat("_Radial", 1f);
        halo = MakeLine("Solar halo", 2); beam = MakeLine("Solar beam", 2); hotCore = MakeLine("Solar white core", 2);
        chargeRing = MakeLine("Solar charge ring", ring.Length);
        motes = MakeParticles(transform, particleMaterial, 512, "Solar motes");
        impactIntensity = Mathf.Clamp(intensity, 0f, 3f);
        if (impactIntensity > 0f) CreateImpactSystems(smoke, light);
        if (core != null)
        {
            originalCore = new MaterialPropertyBlock(); coreBlock = new MaterialPropertyBlock();
            core.GetPropertyBlock(originalCore); core.GetPropertyBlock(coreBlock);
        }
        Idle();
    }
    private LineRenderer MakeLine(string label, int count)
    {
        var go = new GameObject(label); go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = beamMaterial; line.positionCount = count; line.useWorldSpace = true;
        line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
        line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
        line.numCapVertices = count == 2 ? 0 : 4; line.enabled = false;
        return line;
    }
    private static ParticleSystem MakeParticles(Transform parent, Material material, int maximum, string name)
    {
        GameObject go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.loop = true; main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = maximum;
        main.startLifetime = .5f; main.startSize = .16f; main.startSpeed = 0f;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var colors = ps.colorOverLifetime; colors.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        colors.color = new ParticleSystem.MinMaxGradient(gradient);
        var renderer = go.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        ps.Play(); return ps;
    }
    private static void Emit(ParticleSystem ps, Vector3 point, Vector3 velocity, float lifetime, float size, Color tint)
    {
        if (ps == null) return;
        var data = new ParticleSystem.EmitParams { position = point, velocity = velocity, startLifetime = lifetime, startSize = size, startColor = tint };
        ps.Emit(data, 1);
    }
    private void CreateImpactSystems(bool smoke, bool light)
    {
        impactSparks = MakeParticles(transform, particleMaterial, 512, "Solar impact sparks");
        var main = impactSparks.main;
        main.gravityModifier = .9f;
        var sparkRenderer = impactSparks.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        sparkRenderer.lengthScale = 2f;
        sparkRenderer.velocityScale = .22f;
        var shrink = impactSparks.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, .1f));

        impactFlare = MakeParticles(transform, particleMaterial, 2, "Solar contact flare");
        if (smoke)
        {
            Shader smokeShader = Resources.Load<Shader>("TarotSolarSmoke");
            if (smokeShader != null && smokeShader.isSupported)
            {
                smokeMaterial = new Material(smokeShader);
                impactSmoke = MakeParticles(transform, smokeMaterial, 160, "Solar impact smoke");
                var grow = impactSmoke.sizeOverLifetime;
                grow.enabled = true;
                grow.size = new ParticleSystem.MinMaxCurve(1f,
                    new AnimationCurve(new Keyframe(0f, .45f), new Keyframe(.45f, 1.15f), new Keyframe(1f, 1.8f)));
                var color = impactSmoke.colorOverLifetime;
                Gradient fade = new Gradient();
                fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f), new GradientAlphaKey(.6f, .5f), new GradientAlphaKey(0f, 1f) });
                color.color = new ParticleSystem.MinMaxGradient(fade);
            }
        }
        if (light)
        {
            GameObject go = new GameObject("Solar impact light");
            go.transform.SetParent(transform, false);
            contactLight = go.AddComponent<Light>();
            contactLight.type = LightType.Point;
            contactLight.color = new Color(1f, .48f, .12f);
            contactLight.shadows = LightShadows.None;
            contactLight.range = 5.5f;
            contactLight.enabled = false;
        }
    }
    private void HideImpact()
    {
        if (impactActive && impactFlare != null) impactFlare.Clear();
        if (contactLight != null) contactLight.enabled = false;
        sparkCredit = smokeCredit = 0f;
        impactActive = havePreviousImpact = false;
    }
    private void UpdateImpact(Vector3 point, Vector3 normal, float dt, float contactScale)
    {
        if (impactSparks == null) return;
        if (contactScale <= 0f) { HideImpact(); return; }
        if (normal.sqrMagnitude < .01f) normal = Vector3.up;
        else normal.Normalize();
        Vector3 contact = point + normal * .16f;
        float intensity = impactIntensity * contactScale;
        float scale = Mathf.Sqrt(intensity);
        float motionScale = Mathf.Lerp(.25f, 1f, contactScale);
        float lifetimeScale = Mathf.Lerp(.35f, 1f, contactScale);
        float pulse = .9f + .1f * Mathf.Sin(age * 49f);
        bool entering = !impactActive || (havePreviousImpact && (point - previousImpact).sqrMagnitude > 16f);
        // Two persistent particles follow the exact contact; no lingering flare trail.
        for (int i = 0; i < flareParticles.Length; i++)
        {
            flareParticles[i] = new ParticleSystem.Particle
            {
                position = contact + normal * (i == 0 ? .08f : .03f),
                startSize = (i == 0 ? 3.8f : 1.45f) * scale * pulse,
                startColor = (Color32)Fade(i == 0 ? new Color(1f, .35f, .035f, .72f) : WhiteHot, contactScale),
                startLifetime = 1f,
                remainingLifetime = 1f,
                randomSeed = (uint)(i + 1)
            };
        }
        impactFlare.SetParticles(flareParticles, flareParticles.Length);
        if (contactLight != null)
        {
            contactLight.transform.position = contact + normal * .25f;
            contactLight.intensity = 2.8f * scale * pulse * contactScale;
            contactLight.enabled = true;
        }
        // Bounded emission credit, world-space particles leave a visible wake.
        sparkCredit += dt * 155f * intensity + (entering ? 12f * contactScale : 0f);
        int sparks = Mathf.Min(32, Mathf.FloorToInt(sparkCredit));
        sparkCredit -= Mathf.Floor(sparkCredit);
        for (int i = 0; i < sparks; i++)
        {
            // Interpolate only continuous movement, never bridge a sudden hit on distant scenery.
            Vector3 source = entering || !havePreviousImpact ? contact : Vector3.Lerp(previousImpact + normal * .16f, contact, Random.value);
            Vector3 tangent = Vector3.ProjectOnPlane(Random.onUnitSphere, normal).normalized;
            Vector3 velocity = normal * Random.Range(3f, 10f) + tangent * Random.Range(3f, 13f) + Vector3.up * Random.Range(0f, 3f);
            Emit(impactSparks, source + tangent * Random.Range(0f, .23f), velocity * motionScale,
                Random.Range(.32f, .85f) * lifetimeScale, Random.Range(.12f, .27f) * scale,
                Fade(i % 3 == 0 ? WhiteHot : Amber, contactScale));
        }
        if (impactSmoke != null)
        {
            smokeCredit += dt * 22f * intensity + (entering ? 3f * contactScale : 0f);
            int smoke = Mathf.Min(10, Mathf.FloorToInt(smokeCredit));
            smokeCredit -= Mathf.Floor(smokeCredit);
            for (int i = 0; i < smoke; i++)
                Emit(impactSmoke, contact + Random.insideUnitSphere * .24f,
                    Vector3.up * Random.Range(1.5f, 3.6f) + normal * Random.Range(.3f, 1.5f) + Random.insideUnitSphere * .75f,
                    Random.Range(.85f, 1.65f), Random.Range(.7f, 1.35f) * scale,
                    new Color(.26f, .23f, .20f, .55f * contactScale));
        }
        previousImpact = point;
        impactActive = havePreviousImpact = true;
    }
    private static Color Fade(Color color, float alphaMultiplier)
    {
        color.a *= alphaMultiplier;
        return color;
    }
    private static void Draw(LineRenderer line, Vector3 a, Vector3 b, float width, Color tint)
    {
        line.enabled = true; line.startWidth = line.endWidth = width; line.startColor = line.endColor = tint;
        line.SetPosition(0, a); line.SetPosition(1, b);
    }
    private void SetCore(float intensity)
    {
        if (core == null || coreBlock == null) return;
        if (intensity <= 0f) { core.SetPropertyBlock(originalCore); return; }
        coreBlock.SetColor(Emission, Amber * intensity); core.SetPropertyBlock(coreBlock);
    }
    public void Idle()
    {
        if (halo != null) halo.enabled = false;
        if (beam != null) beam.enabled = false;
        if (hotCore != null) hotCore.enabled = false;
        if (chargeRing != null) chargeRing.enabled = false;
        credit = 0f; reducedContact = false; HideImpact(); SetCore(0f);
    }
    public void Cooldown(float amount) { SetCore(Mathf.Clamp01(amount) * 2f); }
    public void Charge(Vector3 start, Vector3 end, float amount, float dt, float contactScale = 1f)
    {
        age += dt;
        HideImpact();
        float pulse = .85f + .15f * Mathf.Sin(age * (12f + amount * 20f));
        float visibility = Mathf.Lerp(.25f, 1f, Mathf.Clamp01(contactScale));
        Draw(halo, start, end, .3f + .22f * amount, Fade(new Color(1f, .42f, .05f, .10f + .12f * amount), visibility));
        Draw(hotCore, start, end, .045f + .07f * amount, Fade(new Color(1f, .7f, .2f, .5f * pulse), visibility));
        beam.enabled = false;
        SetCore(1f + 6f * amount * pulse);
        float radius = Mathf.Lerp(1.65f, .5f, amount) * pulse;
        chargeRing.enabled = true; chargeRing.startWidth = chargeRing.endWidth = .075f + amount * .08f;
        chargeRing.startColor = chargeRing.endColor = new Color(1f, .64f, .12f, .6f + .4f * amount);
        for (int i = 0; i < ring.Length; i++)
        {
            float a = i * Mathf.PI * 2f / (ring.Length - 1);
            ring[i] = start + (origin.right * Mathf.Cos(a) + origin.up * Mathf.Sin(a)) * radius;
        }
        chargeRing.SetPositions(ring);
        credit += dt * Mathf.Lerp(15f, 75f, amount);
        int n = Mathf.Min(12, Mathf.FloorToInt(credit)); credit -= Mathf.Floor(credit);
        for (int i = 0; i < n; i++)
        {
            Vector3 offset = Random.onUnitSphere * Random.Range(1.2f, 3f);
            float life = Random.Range(.25f, .55f);
            Emit(motes, start + offset, -offset / life, life, Random.Range(.10f, .28f), Amber);
        }
    }
    public void Fire(Vector3 start, Vector3 end, float radius, bool impact, Vector3 normal, float dt,
        float contactScale = 1f, bool preserveWidth = false)
    {
        age += dt;
        chargeRing.enabled = false;
        float pulse = .92f + .08f * Mathf.Sin(age * 31f);
        contactScale = Mathf.Clamp01(contactScale);
        // Keep the beam readable even at zero contact FX. Physical radius stays unchanged.
        float visibility = Mathf.Lerp(.25f, 1f, contactScale);
        float widthScale = preserveWidth ? 1f : Mathf.Lerp(.45f, 1f, contactScale);
        Draw(halo, start, end, radius * 2f * pulse * widthScale, Fade(new Color(1f, .32f, .03f, .34f), visibility));
        Draw(beam, start, end, radius * 1.05f * widthScale, Fade(new Color(1f, .68f, .12f, .9f), visibility));
        Draw(hotCore, start, end, radius * .32f * widthScale, Fade(WhiteHot, visibility));
        SetCore(7f * pulse);
        // Old full-strength particles can otherwise remain in the camera for
        // almost a second. Clear only when entering the protected contact mode.
        bool reduce = contactScale < .999f;
        if (reduce && !reducedContact)
        {
            if (impactSparks != null) impactSparks.Clear();
            if (impactSmoke != null) impactSmoke.Clear();
            HideImpact();
        }
        reducedContact = reduce;
        if (impact) UpdateImpact(end, normal, dt, contactScale);
        else HideImpact();
        credit += dt * 26f;
        int n = Mathf.Min(12, Mathf.FloorToInt(credit)); credit -= Mathf.Floor(credit);
        for (int i = 0; i < n; i++)
            Emit(motes, start, Random.insideUnitSphere * 2f, Random.Range(.18f, .55f),
                Random.Range(.1f, .42f), i % 3 == 0 ? WhiteHot : Amber);
    }
    public static void SpawnDestruction(Vector3 position)
    {
        Shader shader = Resources.Load<Shader>("TarotSolarAdditive");
        if (shader == null || !shader.isSupported) return;
        Material material = new Material(shader); material.SetFloat("_Radial", 1f);
        var ps = MakeParticles(null, material, 180, "Solar rupture (temporary)");
        ps.transform.position = position;
        var main = ps.main; main.gravityModifier = .4f;
        for (int i = 0; i < 140; i++)
            Emit(ps, position + Random.insideUnitSphere * .8f, Random.onUnitSphere * Random.Range(3f, 16f) + Vector3.up * 3f,
                Random.Range(.35f, 1.7f), Random.Range(.2f, 1.2f), i % 3 == 0 ? WhiteHot : Amber);
        for (int i = 0; i < 5; i++) Emit(ps, position, Random.insideUnitSphere, .25f + i * .12f, 5f + i, Amber);
        Destroy(ps.gameObject, 2.1f); Destroy(material, 2.2f);
    }
    private void OnDisable()
    {
        Idle();
        if (motes != null) motes.Clear(true);
        if (impactSparks != null) impactSparks.Clear(true);
        if (impactSmoke != null) impactSmoke.Clear(true);
        if (impactFlare != null) impactFlare.Clear(true);
    }
    private void OnDestroy()
    {
        if (beamMaterial != null) Destroy(beamMaterial);
        if (particleMaterial != null) Destroy(particleMaterial);
        if (smokeMaterial != null) Destroy(smokeMaterial);
    }
}
