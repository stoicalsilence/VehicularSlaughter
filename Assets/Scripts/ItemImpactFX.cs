using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One animated world mesh per impact. Damage remains instantaneous at the real hit positions.
internal sealed class ItemImpactFX : MonoBehaviour
{
    private enum Kind { Stomp, Bonk, Shrapnel, Discharge }
    private const int Sides = 48;
    private static readonly Vector3 Up = Vector3.up;
    private static Material material;
    private Mesh mesh;
    private Kind kind;
    private float radius, duration, age;
    private Vector3[] directions, hits;
    private Vector3 dustVelocity;
    private Color trail;

    // SetVertices and friends copy immediately. Reuse scratch space across the whole volley.
    private static readonly List<Vector3> vertices = new List<Vector3>(2400);
    private static readonly List<Color> colors = new List<Color>(2400);
    private static readonly List<int> indices = new List<int>(2400);

    private static ItemImpactFX Create(Vector3 origin, Kind type, float seconds)
    {
        if (material == null) material = Resources.Load<Material>("ItemImpact");
        var root = new GameObject("Item impact " + type);
        root.transform.position = origin;
        var fx = root.AddComponent<ItemImpactFX>();
        fx.duration = seconds;
        fx.kind = type;
        fx.mesh = new Mesh { name = root.name };
        fx.mesh.MarkDynamic();
        root.AddComponent<MeshFilter>().sharedMesh = fx.mesh;
        var renderer = root.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        return fx;
    }

    internal static void Shrapnel(Vector3 origin, Vector3[] rays, Color tint)
    {
        var fx = Create(origin, Kind.Shrapnel, .32f);
        fx.directions = rays;
        fx.trail = tint;
        fx.Draw(0);
    }

    private const int ArcSteps = 12;

    internal static void Discharge(Vector3 origin, Vector3[] offsets, int count,
        Transform parent = null, Color? tint = null)
    {
        var fx = Create(origin, Kind.Discharge, .26f);
        if (parent) fx.transform.SetParent(parent, true);
        fx.trail = tint ?? new Color(.03f, .74f, 1.65f);
        fx.hits = new Vector3[count];
        System.Array.Copy(offsets, fx.hits, count);
        // Keep the bends stable as the current fades, independent of frame rate.
        fx.directions = new Vector3[count * ArcSteps];
        for (int i = 0; i < count; i++)
        {
            Vector3 end = offsets[i];
            float spread = Mathf.Min(.38f, end.magnitude * .055f);
            for (int k = 1; k < ArcSteps; k++)
            {
                float u = k / (float)ArcSteps;
                fx.directions[i * ArcSteps + k] = end * u +
                    Random.insideUnitSphere * (spread * Mathf.Sin(u * Mathf.PI));
            }
        }
        fx.Draw(0);
    }

    internal static void Stomp(Vector3 origin, float radius, Vector3 velocity)
    {
        var fx = Create(origin, Kind.Stomp, .46f);
        velocity.y = 0f;
        fx.dustVelocity = Vector3.ClampMagnitude(velocity, 24f) * .68f;
        fx.TraceGround(radius);
        fx.Draw(0);
    }

    internal static Vector3 SpikeBase(HordeEnemy enemy)
    {
        var bounds = enemy.GetComponent<CapsuleCollider>().bounds;
        // Ignore enemy and player hitboxes. Cast from inside the target down to
        // the actual support, including slopes and floors above the terrain.
        const int mask = Physics.DefaultRaycastLayers & ~(1 << 7) & ~(1 << 8);
        if (Physics.Raycast(bounds.center, Vector3.down, out var floor, 150f, mask, QueryTriggerInteraction.Ignore))
            return floor.point;
        return bounds.center - Up * bounds.extents.y;
    }

    internal static void Bonk(Vector3 origin, float radius, List<Vector3> offsets)
    {
        var fx = Create(origin, Kind.Bonk, .48f);
        fx.TraceGround(radius);
        fx.hits = offsets.ToArray();
        fx.Draw(0);
    }

    private void TraceGround(float reach)
    {
        radius = reach;
        directions = new Vector3[Sides];
        var terrain = Terrain.activeTerrain;
        var centre = transform.position;
        // Don't drag the wave off a roof or vehicle and onto the terrain below it.
        bool follow = terrain != null && Mathf.Abs(terrain.SampleHeight(centre) +
            terrain.transform.position.y - centre.y) < .6f;
        for (int i = 0; i < Sides; i++)
        {
            float a = i * 2f * Mathf.PI / Sides;
            Vector3 p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
            if (follow)
                p.y = terrain.SampleHeight(centre + p) + terrain.transform.position.y - centre.y;
            directions[i] = p;
        }
    }

    private void Update()
    {
        if (Time.deltaTime <= 0f) return;
        age += Time.deltaTime;
        if (age >= duration) { Destroy(gameObject); return; }
        Draw(age / duration);
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    private void Draw(float t)
    {
        vertices.Clear();
        colors.Clear();
        switch (kind)
        {
            case Kind.Stomp: PressureWave(t); break;
            case Kind.Bonk: SpikeRing(t); break;
            case Kind.Shrapnel: FragmentFan(t); break;
            case Kind.Discharge: ElectricArcs(t); break;
        }
        // Every animation has constant topology.
        bool first = mesh.vertexCount == 0;
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        if (first)
        {
            indices.Clear();
            for (int i = 0; i < vertices.Count; i++) indices.Add(i);
            mesh.SetTriangles(indices, 0);
        }
        else mesh.RecalculateBounds();
    }

    private static void Tri(Vector3 a, Vector3 b, Vector3 c, Color baseColor, Color tip)
    {
        vertices.Add(a); vertices.Add(b); vertices.Add(c);
        colors.Add(baseColor); colors.Add(baseColor); colors.Add(tip);
    }

    private static void Band(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color inner, Color outer)
    {
        Tri(a, b, c, inner, outer);
        Tri(c, d, a, outer, inner);
    }

    private static Color Fade(Color c, float alpha) { c.a = Mathf.Clamp01(alpha); return c; }
    private static float Noise(int i) => Mathf.Repeat(i * .618034f, 1f);
    private static float Decay(float t, float start) =>
        1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, 1f, t));

    private static void BoltSegment(Vector3 a, Vector3 b, float width, Color glow, Color core)
    {
        // Crossed ribbons stay readable from the ground and from above.
        Vector3 axis = (b - a).normalized;
        Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > .95f ? Vector3.right : Up).normalized;
        for (int i = 0; i < 2; i++)
        {
            Vector3 w = side * width;
            Band(a, b, b + w, a + w, glow, Fade(glow, 0));
            Band(a, b, b - w, a - w, glow, Fade(glow, 0));
            w *= .22f;
            Band(a - w, b - w, b + w, a + w, core, core);
            side = Vector3.Cross(axis, side);
        }
    }

    private void ElectricArcs(float t)
    {
        Color glow = trail;
        Color white = glow.r > glow.b ? new Color(2f,1.9f,.85f) : new Color(1.35f, 1.8f, 2f);
        float fade = Decay(t, .12f);
        for (int i = 0; i < hits.Length; ++i)
        {
            Vector3 end = hits[i];
            Vector3 a = Vector3.zero;
            float scale = Mathf.Clamp(end.magnitude * .16f, .35f, 1f);
            for (int k = 1; k <= ArcSteps; ++k)
            {
                Vector3 b = k == ArcSteps ? end : directions[i * ArcSteps + k];
                float u = k / (float)ArcSteps;
                // Taper at the player. Let the tail die away before the impact.
                float pulse = fade * Mathf.Clamp01(1.8f + u - t * 3f);
                float width = scale * (.024f + .094f * u) * (1f - .6f * t);
                BoltSegment(a, b, width, Fade(glow, pulse * .85f), Fade(white, pulse));
                if (k == 6 || k == 9)
                {
                    Vector3 branch = (b - a) * .85f;
                    Vector3 turn = Vector3.Cross(branch, Up).normalized * (i % 2 == 0 ? .31f : -.31f);
                    Vector3 bend = b + branch * .55f + turn * scale;
                    Color fork = Fade(glow, pulse * .7f);
                    BoltSegment(b, bend, width * .52f, fork, fork);
                    BoltSegment(bend, bend + branch * .6f + Up * (.23f * scale), width * .25f, fork, fork);
                }
                a = b;
            }
            // A small spray at each contact replaces a point light or camera flash.
            for (int s = 0; s < 7; s++)
            {
                int seed = i * 7 + s;
                float angle = seed * 2.4f;
                Vector3 ray = new Vector3(Mathf.Cos(angle), .9f - 1.45f * Noise(seed), Mathf.Sin(angle));
                Vector3 tip = end + ray * ((.18f + t * (1.05f - .35f * t)) * scale) - Up * (.36f * t * t);
                Vector3 w = Vector3.Cross(ray, Up) * (.038f * fade);
                Tri(tip - w, tip + w, tip - ray * (.32f * fade), Fade(white, fade), Fade(glow, 0));
            }
        }
    }

    private void PressureWave(float t)
    {
        // Fast leading edge to outrun a buffered hop, then roll upwards into view.
        float travel = 1f - Mathf.Pow(1f - Mathf.Min(1f, t * 2f), 4f) * .76f;
        float fade = Decay(t, .32f);
        float scale = Mathf.Min(1.5f, radius / 4f);
        float height = (.25f + 1.15f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(t))) * scale;
        // Only the raised dust inherits momentum. Keep the impact circle at the hit location.
        Vector3 drift = dustVelocity * (duration * t * (1f - .4f * t));
        height += Mathf.Min(.55f, drift.magnitude * .35f);
        float roll = Mathf.Sin(t * Mathf.PI) * .065f;
        Color dust = new Color(.57f,.36f,.18f);
        Color rim = Fade(new Color(1.6f,1.08f,.48f), fade);
        Color earth = Fade(new Color(.115f,.065f,.032f), fade);
        for (int i = 0; i < Sides; i++)
        {
            int j = (i + 1) % Sides;
            Vector3 a = directions[i], b = directions[j];
            Vector3 x = a * travel + Up * .11f, y = b * travel + Up * .11f;
            Vector3 crestA = x + drift + a * roll + Up * height * (.86f + .08f * Noise(i));
            Vector3 crestB = y + drift + b * roll + Up * height * (.86f + .08f * Noise(j));
            Band(x, y, crestB, crestA, Fade(dust, fade * .56f), Fade(dust, 0));
            Band(x, y, y + Up * .13f, x + Up * .13f, earth, rim);
            Band(x - a * .22f, y - b * .22f, y, x, Fade(dust,0), Fade(dust,fade * .76f));
            // The crest curls back over a broader, darker front as the wave loses momentum.
            Vector3 lipA = crestA - a * roll * 1.6f - Up * .14f;
            Vector3 lipB = crestB - b * roll * 1.6f - Up * .14f;
            Band(lipA, lipB, crestB, crestA, Fade(dust,.08f*fade), Fade(rim,.85f*fade));
            Vector3 mid = (x+y)*.5f;
            Vector3 tangent = (b-a)*(.55f + .4f*Noise(i+3));
            Vector3 plume = mid * (.84f + .1f*Noise(i)) + drift * .55f + Up * height * (.4f + .45f*Noise(i+2));
            Tri(mid-tangent, mid+tangent, plume, Fade(earth,.42f*fade), Fade(dust,.04f*fade));
            if (i % 3 == 1) continue;
            float f = travel * (.54f + .36f * Noise(i));
            Vector3 p = a * f + Up * (.15f + 4f*t*(1f-t) * (.42f + Noise(i+8)) * scale);
            Vector3 side = (b-a).normalized * (.055f + .105f*Noise(i+12));
            Vector3 tip = p + Up * side.magnitude * 1.5f + a.normalized * .07f;
            Tri(p-side, p+side, tip, earth, Fade(dust, fade));
            Vector3 low = p - Up * side.magnitude;
            Tri(p+side, p-side, low, earth, earth);
            Tri(p+side, low, tip - a.normalized*.09f, Fade(earth,.94f*fade), Fade(dust,.9f*fade));
        }
    }

    private void SpikeRing(float t)
    {
        float reach = 1f - .8f * Mathf.Pow(1f - Mathf.Min(t*3f,1f), 3f);
        float fade = Decay(t,.48f);
        Color red = Fade(new Color(1.5f,.054f,.012f), fade);
        Color hot = Fade(new Color(2f,.65f,.14f), fade);
        for (int i = 0; i < Sides; i++)
        {
            Vector3 a = directions[i], b = directions[(i+1)%Sides];
            Vector3 x = a*reach + Up*.12f, y = b*reach + Up*.12f;
            Band(x-a*.13f, y-b*.13f, y, x, Fade(red,0), red);
            Band(x, y, y+Up*.07f, x+Up*.07f, hot, red);
        }
        float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(t * 5f), 3f);
        foreach (var hit in hits)
            Spike(hit - Up * .1f, 2.45f * rise * fade, .52f, fade);
    }

    private static void Spike(Vector3 p, float h, float width, float fade)
    {
        Vector3 tip = p + Up*h;
        Color iron = Fade(new Color(.042f,.057f,.084f), fade);
        Color edge = Fade(new Color(.73f,.84f,1f),fade);
        Color heat = Fade(new Color(1.7f,.06f,.012f),fade);
        Vector3 a = Vector3.right * width;
        for (int i = 0; i < 6; i++)
        {
            Vector3 b = new Vector3(.5f*a.x - .8660254f*a.z, 0, .8660254f*a.x + .5f*a.z);
            Tri(p+a, p+b, tip, iron, i%2 == 0 ? edge : Fade(new Color(.23f,.31f,.42f),fade));
            Tri(p+a, p+Vector3.Lerp(a,b,.22f), tip, heat, Fade(heat,0));
            a = b;
        }
    }

    private void FragmentFan(float t)
    {
        float front = 1f - Mathf.Pow(1f-Mathf.Min(1f,t*1.52f),2f)*.84f;
        float tail = Mathf.Pow(t,1.55f);
        float fade = Decay(t,.62f);
        Color hot = Fade(new Color(2.4f,1.9f,.93f),fade);
        Color glow = Fade(trail,fade*.9f);
        Color copper = Fade(new Color(1.3f,.21f,.016f),fade);
        foreach (var ray in directions)
        {
            Vector3 side = Vector3.Cross(ray,Up).normalized;
            Vector3 p = ray * front, a = ray * tail;
            Vector3 neck = p - ray * Mathf.Min(.095f,(front-tail)*.5f);
            for (int i=0;i<2;i++)
            {
                Vector3 axis = i==0 ? side : Vector3.Cross(side,ray.normalized);
                Vector3 w = axis*.092f;
                Band(a-w*.2f, a+w*.2f, neck+w, neck-w, Fade(glow,0), glow);
                Tri(neck-w*1.6f, neck+w*1.6f, p, copper, hot);
                Tri(neck-w*.45f, neck+w*.45f, a, hot, Fade(glow,0));
                Tri(neck-w*.55f, neck+w*.55f, p, hot, hot);
            }
        }
    }
}
