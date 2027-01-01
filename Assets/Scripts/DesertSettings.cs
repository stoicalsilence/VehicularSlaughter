using UnityEngine;

[CreateAssetMenu(menuName = "Terrain/Desert Settings")]
public sealed class DesertSettings : ScriptableObject
{
    [Header("Dunes in world units")]
    [Min(40f)] public float crestSpacing = 82f;
    [Min(1f)] public float duneHeight = 10.5f;
    [Tooltip("Sharper crests launch cars more easily. Lower values round the takeoff."), Range(0f, 1f)]
    public float crestSharpness = .62f;
    [Tooltip("Damp pitch and roll during long jumps. Zero leaves the car entirely to wheel physics."), Range(0f, 1f)]
    public float jumpAssist = .8f;
    [Min(30f)] public float bendLength = 100f;
    [Min(0f)] public float sidewaysDrift = 24f;
    [Min(0f)] public float rollingHills = 13f;
    [Range(.05f, .8f)] public float baseHeight = .26f;

    [Header("Sand and stone")]
    [Tooltip("In order: packed ground, pale crests, rippled sand and dark dry pockets.")]
    public TerrainLayer[] sandLayers;
    [Min(1f)] public float textureScale = 55f;
    [Range(0f, 1f)] public float dryPocketStrength = .62f;
    public DuneWind windPrefab;
    public Material canyonWall;
    public GameObject distantMesa;
    [Min(0)] public int mesaCount = 24;
    public RunLighting.Preset lighting;
    public RunLighting.Preset sunset;
    [Header("Place interactables first, then large formations and small props")]
    public TerrainGenerator.PointOfInterest[] placements;
    [Range(0f, 35f)] public float maxSlope = 25f;
    [Min(1f)] public float spacing = 5f;
    [Min(1)] public int attemptsPerObject = 800;

    // Bend successive windward faces along a common wind direction. Squaring the
    // wave broadens the troughs for driving and tightens the crests for takeoff.
    internal float Elevation(float x, float z, float sin, float cos, bool hillClimb, out float profile)
    {
        float along = x * cos + z * sin;
        float across = z * cos - x * sin;
        float bend = (Mathf.PerlinNoise(along / 125f, across / bendLength) - .5f) * 2f * sidewaysDrift;
        float phase = (along + bend) * (2f * Mathf.PI / crestSpacing);
        float wave = .5f + .5f * Mathf.Cos(phase + .16f * Mathf.Cos(phase));
        float strength = Mathf.Clamp01(Mathf.PerlinNoise(x / 88f, z / 88f) * 1.65f);
        // Ease the last few metres of the climb into a short, rounded lip.
        profile = wave * wave * Mathf.Lerp(1f, wave, crestSharpness);
        float ridge = (profile - .34f) * duneHeight * (.55f + .63f * strength);
        float hills = (Mathf.PerlinNoise(x / 144f, z / 144f) - .5f) * rollingHills;
        return hillClimb ? ridge * 1.4f + hills * 2.4f : ridge + hills;
    }

    // Use the local dune profile, so even a low dune on a valley floor gets a pale lip.
    internal void Paint(float[,,] weights, int x, int z, float profile, float noise)
    {
        float variation = noise - .5f;
        float crest = Mathf.SmoothStep(0f, .94f, (profile - .43f + variation * .85f) * 2f);
        float packed = Mathf.SmoothStep(0f, .86f, (.24f - profile - variation * .9f) * 3.4f);
        float dry = dryPocketStrength * Mathf.SmoothStep(0f, 1f, (.445f - noise) * 9f);
        weights[z, x, 0] = packed * (1f - dry);
        weights[z, x, 1] = (1f - packed) * crest;
        weights[z, x, 2] = (1f - packed) * (1f - crest);
        weights[z, x, 3] = packed * dry;
    }

    internal void SpawnHorizon(Transform parent, Terrain terrain, int seed)
    {
        if (distantMesa == null) return;
        var rng = new System.Random(seed ^ 0x1215);
        var size = terrain.terrainData.size;
        var centre = terrain.transform.position + new Vector3(size.x, 0, size.z) * .5f;
        for (int i = 0; i < mesaCount; i++)
        {
            float angle = 2f * Mathf.PI * (i + (float)rng.NextDouble() * .65f) / mesaCount;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            float edge = .5f / Mathf.Max(Mathf.Abs(direction.x) / size.x, Mathf.Abs(direction.z) / size.z);
            Vector3 position = centre + direction * (edge + 90f + (float)rng.NextDouble() * 110f);
            var mesa = Instantiate(distantMesa, position, Quaternion.Euler(0, rng.Next(360), 0), parent);
            float width = .55f + (float)rng.NextDouble() * 1.15f;
            float height = .46f + (float)rng.NextDouble() * 1.16f;
            mesa.transform.localScale = new Vector3(width, height, .82f);

            // The backdrop has no collision. Keep its full rotated footprint
            // beyond the side of the terrain crossed by this radial placement.
            int axis = Mathf.Abs(direction.x) / size.x > Mathf.Abs(direction.z) / size.z ? 0 : 2;
            float sign = Mathf.Sign(direction[axis]);
            float push = 0f;
            foreach (var renderer in mesa.GetComponentsInChildren<Renderer>())
            {
                Bounds bounds = renderer.bounds;
                float near = sign * (bounds.center[axis] - centre[axis]) - bounds.extents[axis];
                push = Mathf.Max(push, size[axis] * .5f - near);
            }
            position[axis] += sign * push;
            mesa.transform.position = position;
        }
    }
}
