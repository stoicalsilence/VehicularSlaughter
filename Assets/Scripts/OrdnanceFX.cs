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

    // One mesh per burst, even when a launcher volley produces dozens of mini grenades.
    internal static void Fragments(Vector3 centre, Vector3[] rays, Material mat)
    {
        if (mat == null) return;
        var vertices = new Vector3[rays.Length * 6];
        var indices = new int[rays.Length * 12];
        for (int i = 0; i < rays.Length; i++)
        {
            Vector3 side = Vector3.Cross(rays[i], Vector3.up).normalized;
            // Cross two double-sided triangles so the fan reads from above and beside it.
            for (int j = 0; j < 2; j++)
            {
                int v = 6 * i + j * 3;
                vertices[v] = (j == 0 ? side : Vector3.up) * .026f;
                vertices[v + 1] = -vertices[v];
                vertices[v + 2] = rays[i];
                int t = v * 2;
                indices[t] = indices[t + 5] = v;
                indices[t + 1] = indices[t + 4] = v + 1;
                indices[t + 2] = indices[t + 3] = v + 2;
            }
        }
        var burst = new GameObject("Shrapnel burst");
        burst.transform.position = centre;
        var mesh = new Mesh { name = "Fragment rays", vertices = vertices, triangles = indices };
        mesh.RecalculateNormals();
        burst.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = burst.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Object.Destroy(burst, .085f);
        Object.Destroy(mesh, .085f);
    }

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
