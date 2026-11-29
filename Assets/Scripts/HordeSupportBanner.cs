using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>Ground support archetype. Simulation and aura refresh are manager-owned.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(HordeEnemy))]
public sealed class HordeSupportBanner : MonoBehaviour
{
    [Header("Orbit Positioning")]
    [SerializeField, Min(1f)] private float minOrbitDistance = 9f;
    [SerializeField, Min(1f)] private float maxOrbitDistance = 15f;
    [SerializeField, Min(0f)] private float resumeChaseBuffer = 3f;
    [SerializeField, Range(0.1f, 1f)] private float orbitSpeedFraction = 0.8f;
    [SerializeField, Min(0.01f)] private float radialCorrection = 0.5f;

    [Header("Support Aura")]
    [SerializeField, Min(0.5f)] private float auraRadius = 11f;
    [Tooltip("Maximum height difference from the banner. Includes nearby flying enemies.")]
    [SerializeField, Min(0f)] private float auraVerticalRange = 9f;
    [SerializeField, Min(1f)] private float speedBuff = 1.25f;
    [SerializeField, Min(1f)] private float damageBuff = 1.30f;
    [SerializeField, Range(0f, 0.9f)] private float damageResistance = 0.25f;

    [Header("Aura VFX (automatically generated)")]
    [SerializeField] private bool showAura = true;
    [Tooltip("Optional material using the supplied Support Aura shader. Otherwise loaded from Resources.")]
    [SerializeField] private Material auraMaterial;
    [SerializeField, ColorUsage(false, true)] private Color auraColor = new Color(1f, 0.57f, 0.075f, 1f);
    [SerializeField, Min(0f)] private float glowIntensity = 2.2f;
    [SerializeField, Min(0.1f)] private float ringWidth = 1.25f;
    [SerializeField, Min(0.1f)] private float curtainHeight = 1.55f;
    [SerializeField, Min(0.01f)] private float groundClearance = 0.12f;
    [Tooltip("Terrain sampling interval, independent of gameplay buff updates.")]
    [SerializeField, Min(0.1f)] private float visualRefreshInterval = 0.3f;

    private HordeSupportAuraVisual visual;
    private Vector3 auraCenter;
    private float radiusSquared;
    private float preferredDistance;
    private float orbitSign;
    private bool orbiting;
    private bool initialized;
    private bool warnedMissingShader;
    private float nextVisualRefresh;

    public float AuraRadius => Mathf.Max(0.5f, auraRadius);
    internal float BuffSpeed => Mathf.Max(1f, speedBuff);
    internal float BuffDamage => Mathf.Max(1f, damageBuff);
    internal float BuffDamageTaken => 1f - Mathf.Clamp(damageResistance, 0f, 0.9f);

    internal void ResetForSpawn()
    {
        float low = Mathf.Max(1f, minOrbitDistance);
        float high = Mathf.Max(low + 0.5f, maxOrbitDistance);
        preferredDistance = Random.Range(low, high);
        orbitSign = Random.value < 0.5f ? -1f : 1f;
        orbiting = false;
        initialized = true;
    }

    internal void ResetForPool()
    {
        initialized = false;
        orbiting = false;
        nextVisualRefresh = 0f;
        if (visual != null) visual.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        ResetForPool();
    }

    internal Vector3 GetSteering(Vector3 toTarget)
    {
        if (!initialized) ResetForSpawn();
        toTarget.y = 0f;
        float distance = toTarget.magnitude;
        float low = Mathf.Max(1f, minOrbitDistance);
        float high = Mathf.Max(low + 0.5f, maxOrbitDistance);
        float preferred = Mathf.Clamp(preferredDistance, low, high);
        Vector3 inward = distance > 0.001f ? toTarget / distance : -transform.forward;
        inward.y = 0f;
        if (inward.sqrMagnitude < 0.01f) inward = Vector3.forward;
        inward.Normalize();

        if (orbiting && distance > high + resumeChaseBuffer) orbiting = false;
        if (!orbiting && distance <= high) orbiting = true;
        if (!orbiting) return inward;

        // Hard radial priority outside the band, smooth tangential motion within it.
        if (distance < low) return -inward;
        if (distance > high)
        {
            // While in the resume buffer, preserve some lateral movement as we
            // converge. Beyond the buffer the normal straight chase takes over.
            float lateral = 0.22f * (1f - Mathf.Clamp01((distance - high) /
                Mathf.Max(0.01f, resumeChaseBuffer)));
            Vector3 side = Vector3.Cross(Vector3.up, -inward) * orbitSign;
            return Vector3.ClampMagnitude(inward + side * lateral, 1f);
        }

        Vector3 tangent = Vector3.Cross(Vector3.up, -inward) * orbitSign;
        float radial = Mathf.Clamp((distance - preferred) * radialCorrection, -1f, 1f);
        float edgeWidth = Mathf.Min(1.5f, Mathf.Max(0.1f, (high - low) * 0.5f));
        float edgeBlend = Mathf.Clamp01(Mathf.Min(distance - low, high - distance) / edgeWidth);
        // Steer back into the allowed band before inertia pushes us outside.
        if (distance - low < edgeWidth)
            radial = Mathf.Lerp(-1f, radial, Mathf.Clamp01((distance - low) / edgeWidth));
        if (high - distance < edgeWidth)
            radial = Mathf.Lerp(1f, radial, Mathf.Clamp01((high - distance) / edgeWidth));
        return Vector3.ClampMagnitude(inward * radial + tangent * (orbitSpeedFraction * edgeBlend), 1f);
    }

    internal void CacheAuraCenter()
    {
        auraCenter = transform.position;
        float radius = AuraRadius;
        radiusSquared = radius * radius;
    }

    internal bool Contains(Vector3 point)
    {
        Vector3 delta = point - auraCenter;
        return Mathf.Abs(delta.y) <= auraVerticalRange &&
            delta.x * delta.x + delta.z * delta.z <= radiusSquared;
    }

    internal void RefreshAuraVisual(LayerMask groundLayers)
    {
        if (!showAura)
        {
            if (visual != null) visual.gameObject.SetActive(false);
            return;
        }
        if (visual != null && visual.gameObject.activeSelf && Time.time < nextVisualRefresh) return;
        nextVisualRefresh = Time.time + Mathf.Max(0.1f, visualRefreshInterval);
        if (visual == null)
        {
            Shader shader = auraMaterial != null ? auraMaterial.shader :
                Resources.Load<Shader>("HordeSupportAura");
            if (shader == null) shader = Shader.Find("Custom/HordeSupportAura");
            if (shader == null || !shader.isSupported)
            {
                if (!warnedMissingShader)
                {
                    Debug.LogWarning("Support Banner: aura shader missing/unsupported. Keep HordeSupportAura.shader in Resources.", this);
                    warnedMissingShader = true;
                }
                return;
            }
            GameObject go = new GameObject("Support Aura (runtime)");
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            visual = go.AddComponent<HordeSupportAuraVisual>();
            visual.Initialize(transform, auraMaterial, shader);
        }
        if (!visual.gameObject.activeSelf) visual.gameObject.SetActive(true);
        visual.Rebuild(AuraRadius, ringWidth, curtainHeight, groundClearance,
            auraColor, glowIntensity, groundLayers);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.65f, 0.1f, 0.7f);
        DrawCircle(AuraRadius);
        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
        DrawCircle(Mathf.Max(1f, minOrbitDistance));
        DrawCircle(Mathf.Max(Mathf.Max(1f, minOrbitDistance) + 0.5f, maxOrbitDistance));
    }

    private void DrawCircle(float radius)
    {
        // Orbit gizmos indicate distances only, not the current orbit center.
        Vector3 last = transform.position + Vector3.right * radius;
        for (int i = 1; i <= 48; i++)
        {
            float angle = i * Mathf.PI * 2f / 48f;
            Vector3 next = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            Gizmos.DrawLine(last, next);
            last = next;
        }
    }
}
