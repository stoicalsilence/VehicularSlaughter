using System.Collections.Generic;
using UnityEngine;

/// <summary>Brief amber arc and impact sparks for each Arrow jump.</summary>
public sealed class RicochetArrowVisual : MonoBehaviour
{
    private static Material lineMaterial;
    private static readonly Stack<RicochetArrowVisual> pool = new Stack<RicochetArrowVisual>(64);
    private LineRenderer glow;
    private LineRenderer core;
    private ParticleSystem sparks;
    private float expiresAt;
    private float recycleAt;
    private float startsAt;
    private Vector3 startPoint;
    private Vector3 endPoint;
    private int jumpIndex;
    private bool built;
    private const float Duration = .22f;

    internal static void Play(Vector3 from, Vector3 to, int jumpIndex)
    {
        RicochetArrowVisual visual = null;
        while (pool.Count > 0 && visual == null) visual = pool.Pop();
        if (visual == null)
            visual = new GameObject("Arrow ricochet").AddComponent<RicochetArrowVisual>();
        else visual.gameObject.SetActive(true);
        visual.startPoint = from;
        visual.endPoint = to;
        visual.jumpIndex = jumpIndex;
        visual.startsAt = Time.time + jumpIndex * .045f;
        visual.recycleAt = visual.startsAt + .4f;
        visual.built = false;
        if (visual.glow != null) visual.glow.enabled = false;
        if (visual.core != null) visual.core.enabled = false;
        if (visual.sparks != null) visual.sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (jumpIndex == 0) visual.Build();
    }

    private void Build()
    {
        built = true;
        Vector3 from = startPoint;
        Vector3 to = endPoint;
        expiresAt = Time.time + Duration;
        Vector3 travel = to - from;
        Vector3 side = Vector3.Cross(travel.normalized, Vector3.up);
        if (side.sqrMagnitude < .01f) side = Vector3.Cross(travel.normalized, Vector3.right);
        side.Normalize();
        Vector3 up = Vector3.Cross(travel.normalized, side);
        var points = new Vector3[8];
        points[0] = from;
        points[points.Length - 1] = to;
        for (int i = 1; i < points.Length - 1; i++)
        {
            float t = (float)i / (points.Length - 1);
            float jitter = Mathf.Min(.23f, travel.magnitude * .055f) * Mathf.Sin(t * Mathf.PI);
            points[i] = Vector3.Lerp(from, to, t) +
                side * Random.Range(-jitter, jitter) + up * Random.Range(-jitter, jitter);
        }

        Material material = GetLineMaterial();
        float size = Mathf.Lerp(1f, .65f, Mathf.Clamp01(jumpIndex / 9f));
        glow = MakeLine(glow, "Amber glow", points, .2f * size, new Color(1f, .43f, .06f, .5f), material);
        core = MakeLine(core, "White core", points, .055f * size, new Color(1f, .94f, .65f, 1f), material);
        PlayImpactSparks(to, travel.normalized, Mathf.Max(5, 20 - jumpIndex * 2));
    }

    private static Material GetLineMaterial()
    {
        if (lineMaterial != null) return lineMaterial;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader != null)
        {
            lineMaterial = new Material(shader);
            lineMaterial.hideFlags = HideFlags.HideAndDontSave;
        }
        return lineMaterial;
    }

    private LineRenderer MakeLine(LineRenderer line, string name, Vector3[] points,
        float width, Color color, Material material)
    {
        if (line == null)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            line = child.AddComponent<LineRenderer>();
        }
        if (material != null) line.sharedMaterial = material;
        line.enabled = true;
        line.useWorldSpace = true;
        line.alignment = LineAlignment.View;
        line.positionCount = points.Length;
        line.SetPositions(points);
        line.startWidth = width;
        line.endWidth = width * .45f;
        line.numCapVertices = 4;
        line.numCornerVertices = 2;
        line.startColor = color;
        line.endColor = color;
        return line;
    }

    private void PlayImpactSparks(Vector3 point, Vector3 incoming, int sparkCount)
    {
        if (sparks == null)
        {
            var child = new GameObject("Ricochet sparks");
            child.transform.SetParent(transform, false);
            sparks = child.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = .35f;
            main.startLifetime = .3f;
            main.startSpeed = 0f;
            main.maxParticles = 32;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            var color = sparks.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
        }
        sparks.transform.position = point;
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        sparks.Play();
        for (int i = 0; i < sparkCount; i++)
        {
            Vector3 direction = (Random.onUnitSphere + incoming * .4f).normalized;
            var spark = new ParticleSystem.EmitParams
            {
                position = Vector3.zero,
                velocity = direction * Random.Range(2f, 6f),
                startLifetime = Random.Range(.14f, .32f),
                startSize = Random.Range(.045f, .12f),
                startColor = i % 4 == 0 ? Color.white : new Color(1f, .63f, .16f, 1f)
            };
            sparks.Emit(spark, 1);
        }
    }

    private void Update()
    {
        if (Time.time >= recycleAt)
        {
            gameObject.SetActive(false);
            if (pool.Count < 64) pool.Push(this);
            else Destroy(gameObject);
            return;
        }
        if (!built)
        {
            if (Time.time >= startsAt) Build();
            else return;
        }
        float alpha = Mathf.Clamp01((expiresAt - Time.time) / Duration);
        if (glow != null)
        {
            Color color = glow.startColor;
            color.a = .5f * alpha;
            glow.startColor = glow.endColor = color;
        }
        if (core != null)
        {
            Color color = core.startColor;
            color.a = alpha;
            core.startColor = core.endColor = color;
        }
    }
}
