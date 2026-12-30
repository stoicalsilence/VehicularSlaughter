using System.Collections.Generic;
using UnityEngine;

// A single world-space emitter draws intermittent gusts along nearby ridgelines.
public sealed class DuneWind : MonoBehaviour
{
    [SerializeField] private ParticleSystem sand;
    [SerializeField, Min(1f)] private float windSpeed = 5.5f;
    [SerializeField, Min(10f)] private float range = 105f;
    [SerializeField, Range(0, 12)] private int activeGusts = 9;
    [SerializeField, Range(0f, .5f)] private float crestOpacity = .35f;
    [SerializeField, Range(0f, .25f)] private float ambientOpacity = .085f;

    private struct Gust
    {
        public Vector3 origin;
        public float start, duration;
    }

    private readonly List<Vector3> ridges = new List<Vector3>();
    private Terrain terrain;
    private Camera viewer;
    private Vector3 wind, across;
    private System.Random rng;
    private Gust[] gusts;
    private float nextEmission, nextAmbient;

    public void Initialize(Terrain ground, float[,] dunes, Vector3 direction, int seed)
    {
        terrain = ground;
        wind = direction;
        across = Vector3.Cross(Vector3.up, wind);
        rng = new System.Random(seed ^ 0x75314);
        gusts = new Gust[activeGusts];
        var scale = ground.terrainData.heightmapScale;
        int stride = Mathf.Max(1, Mathf.RoundToInt(4f / scale.x));
        for (int z = stride; z < dunes.GetLength(0) - stride; z += stride)
        for (int x = stride; x < dunes.GetLength(1) - stride; x += stride)
        {
            if (dunes[z, x] < .95f) continue;
            ridges.Add(ground.transform.position + new Vector3(x * scale.x, ground.terrainData.GetHeight(x, z), z * scale.z));
        }
    }

    private float Range(float low, float high) => Mathf.Lerp(low, high, (float)rng.NextDouble());

    private void Update()
    {
        if (terrain == null || sand == null || ridges.Count == 0 || Time.time < nextEmission) return;
        nextEmission = Time.time + .075f;
        if (viewer == null || !viewer.isActiveAndEnabled) viewer = Camera.main;
        if (viewer == null) return;
        Vector3 eye = viewer.transform.position;
        for (int i = 0; i < gusts.Length; i++)
        {
            ref Gust g = ref gusts[i];
            float age = Time.time - g.start;
            if (age >= g.duration || (g.origin - eye).sqrMagnitude > range * range)
            {
                // Spend the limited particle budget on ridges in front of the camera.
                g.duration = 0f;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    g.origin = ridges[rng.Next(ridges.Count)];
                    Vector3 delta = g.origin - eye;
                    if (delta.sqrMagnitude > range * range || Vector3.Dot(viewer.transform.forward, delta) < 3f) continue;
                    g.duration = Range(2.4f, 4.8f);
                    break;
                }
                if (g.duration == 0f) continue;
                g.start = Time.time;
                age = 0f;
            }
            float strength = Mathf.Sin(Mathf.PI * age / g.duration);
            Vector3 point = g.origin + across * (Range(-3f, 3f) + age * 1.4f);
            Blow(point, Range(4.4f, 7.3f), strength * crestOpacity, windSpeed);
        }

        // A little drifting sand near the ground connects the gusts between dunes.
        if (ambientOpacity > 0f && Time.time >= nextAmbient)
        {
            nextAmbient = Time.time + Range(.32f, .65f);
            Vector3 point = eye + Vector3.ProjectOnPlane(viewer.transform.forward, Vector3.up) * 17f
                + across * Range(-17f, 17f) + wind * Range(-12f, 12f);
            Blow(point, Range(3.5f, 6f), ambientOpacity, windSpeed * .75f);
        }
    }

    private void Blow(Vector3 point, float width, float opacity, float speed)
    {
        if (opacity <= .005f) return;
        Vector3 local = point - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        if (local.x < 0f || local.z < 0f || local.x > size.x || local.z > size.z) return;
        point.y = terrain.SampleHeight(point) + terrain.transform.position.y + .14f;
        Color tint = Color.Lerp(RenderSettings.fogColor, new Color(1f, .84f, .59f), .55f);
        tint.a = opacity;
        sand.Emit(new ParticleSystem.EmitParams
        {
            position = point,
            velocity = wind * speed * Range(.78f, 1.14f) + Vector3.up * Range(.12f, .52f),
            startColor = tint,
            startLifetime = Range(1.05f, 1.85f),
            startSize3D = new Vector3(width, width * Range(.16f, .32f), 1f),
            rotation = Range(-5f, 5f)
        }, 1);
    }
}
