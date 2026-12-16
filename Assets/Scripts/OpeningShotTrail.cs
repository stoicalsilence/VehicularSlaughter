using System.Collections.Generic;
using UnityEngine;

// A taut vapor thread that loosens into drifting smoke after the hitscan impact.
public sealed class OpeningShotTrail : MonoBehaviour
{
    private const float Lifetime = .62f;
    private Color threadTint;

    internal static Color CritColor(int tier) =>
        Color.Lerp(new Color(1f, .52f, .13f), new Color(1f, .19f, .09f), (tier - 1) * .25f);
    private static readonly Stack<OpeningShotTrail> pool = new Stack<OpeningShotTrail>();
    private readonly Vector3[] points = new Vector3[27];
    private LineRenderer thread;
    private ParticleSystem wisps;
    private Vector3 origin, travel, lateral;
    private float age, phase;

    internal static void Play(Vector3 from, Vector3 to, Material smoke, int tier = 0)
    {
        if (smoke == null || (to - from).sqrMagnitude < .01f) return;
        OpeningShotTrail trail = null;
        while (pool.Count > 0 && trail == null) trail = pool.Pop();
        if (trail == null)
            trail = new GameObject("Opening shot smoke").AddComponent<OpeningShotTrail>();
        trail.gameObject.SetActive(true);
        trail.Begin(from, to, smoke, tier);
    }

    private void Awake()
    {
        thread = gameObject.AddComponent<LineRenderer>();
        thread.positionCount = points.Length;
        thread.useWorldSpace = true;
        thread.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        thread.receiveShadows = false;
        var smokeCloud = new GameObject("Drifting wisps");
        smokeCloud.transform.SetParent(transform, false);
        wisps = smokeCloud.AddComponent<ParticleSystem>();
        wisps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = wisps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;
        var emission = wisps.emission;
        emission.enabled = false;
        var shape = wisps.shape;
        shape.enabled = false;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(.85f, 0), new GradientAlphaKey(.65f, .35f), new GradientAlphaKey(0, 1) });
        var color = wisps.colorOverLifetime;
        color.enabled = true;
        color.color = fade;
        var size = wisps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, .35f, 1, 1f));
    }

    private void Begin(Vector3 from, Vector3 to, Material smoke, int tier)
    {
        transform.position = origin = from;
        travel = to - from;
        lateral = Vector3.Cross(travel.normalized, Vector3.up).normalized;
        phase = Time.time * 17f;
        age = 0f;
        thread.sharedMaterial = smoke;
        wisps.GetComponent<ParticleSystemRenderer>().sharedMaterial = smoke;
        // Keep the opening shot's texture, density and drift. Only warm the smoke on crits.
        threadTint = new Color(1f, .94f, .79f, .95f);
        Color vapor = new Color32(209, 205, 194, 139);
        if (tier > 0)
        {
            Color warmth = CritColor(tier);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) warmth = warmth.linear;
            threadTint = Color.Lerp(threadTint, warmth, .62f);
            vapor = Color.Lerp(vapor, warmth, .56f);
            vapor.a = .55f;
        }
        RenderThread();
        wisps.Play();
        int count = Mathf.Clamp(Mathf.CeilToInt(travel.magnitude * 2f), 3, 80);
        for (int i = 0; i < count; i++)
        {
            float t = (i + .5f) / count;
            float wave = Mathf.Sin(phase + i * 1.7f);
            wisps.Emit(new ParticleSystem.EmitParams {
                position = from + travel * t, velocity = Vector3.up * (.24f + .1f * wave) + lateral * (.15f * wave),
                startLifetime = .47f + .12f * wave,
                startSize = .26f + .12f * wave,
                rotation = i * 137f, startColor = vapor
            }, 1);
        }
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= Lifetime)
        {
            gameObject.SetActive(false);
            pool.Push(this);
            return;
        }
        RenderThread();
    }

    private void RenderThread()
    {
        float t = age / Lifetime;
        for (int i = 0; i < points.Length; i++)
        {
            float along = (float)i / (points.Length - 1);
            float bend = t * Mathf.Sin(Mathf.PI * along);
            points[i] = origin + travel * along + bend * (Vector3.up * .32f +
                lateral * (.17f * Mathf.Sin(phase + along * 22f)));
        }
        thread.SetPositions(points);
        thread.startWidth = .075f + .14f * t;
        thread.endWidth = thread.startWidth * .65f;
        thread.startColor = thread.endColor = Color.Lerp(threadTint, new Color(.69f, .72f, .73f, 0), t);
    }
}
