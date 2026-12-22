using UnityEngine;
using UnityEngine.Rendering;

// Short-lived world effects, using the same emissive materials as the project.
internal static class OrdnanceFX
{
    private static void Stroke(Material mat, Vector3[] points, float width, float end, float seconds)
    {
        if (mat == null) return;
        var line = new GameObject("Ordnance streak").AddComponent<LineRenderer>();
        line.sharedMaterial = mat;
        line.positionCount = points.Length;
        line.SetPositions(points);
        line.startWidth = width;
        line.endWidth = end;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.textureMode = LineTextureMode.Stretch;
        Object.Destroy(line.gameObject, seconds);
    }

    internal static void Fragments(Vector3 centre, Vector3[] rays, Material mat) =>
        ItemImpactFX.Shrapnel(centre, rays, mat != null ? mat.color : Color.yellow);

    internal static void Lightning(Vector3 point, Material core, Material arc)
    {
        Vector3[] bolt = new Vector3[27];
        bolt[0] = point;
        for (int i = 1; i < bolt.Length; i++)
        {
            Vector2 offset = Random.insideUnitCircle * Mathf.Min(1.6f, .4f * i);
            bolt[i] = point + new Vector3(offset.x + i * .12f, i * 1.65f, offset.y);
            if (i % 5 != 3) continue;
            Vector3 outward = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward;
            var fork = new Vector3[6];
            fork[0] = bolt[i];
            for (int j = 1; j < fork.Length; j++)
                fork[j] = bolt[i] + (outward - Vector3.up * .9f) * j + Random.insideUnitSphere * .65f;
            Stroke(arc, fork, .115f, .005f, .17f);
        }
        Stroke(arc, bolt, .36f, .12f, .1f);
        Stroke(core, bolt, .21f, .075f, .22f);
        for (int i = 0; i < 10; i++)
        {
            Vector3 dir = Quaternion.Euler(0, 36f * i, 0) * Vector3.forward;
            Stroke(core, new[] {point, point + dir + Vector3.up * Random.Range(.3f, 1.6f),
                point + dir * Random.Range(1.6f, 3f) + Vector3.up * .1f}, .085f, 0, .13f);
        }
        Light flash = new GameObject("Weather Balloon flash").AddComponent<Light>();
        flash.transform.position = point + Vector3.up * 2f;
        flash.color = new Color(.46f, .81f, 1f);
        flash.range = 10f;
        flash.intensity = 5f;
        Object.Destroy(flash.gameObject, .115f);
    }
}
