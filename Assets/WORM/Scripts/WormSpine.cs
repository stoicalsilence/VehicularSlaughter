using UnityEngine;

/// <summary>Fixed-distance samples keep the spacing independent of speed and frame rate.
/// The upright attack only rewrites the exposed end. The tail keeps its exact tunnel.</summary>
internal sealed class WormSpine
{
    private const float Step = .5f;
    private readonly Vector3[] points;
    private int newest;
    private float remainder;
    internal Vector3 Tip { get; private set; }

    internal WormSpine(Vector3 start, float length)
    {
        points = new Vector3[Mathf.CeilToInt(length / Step) + 4];
        Tip = start;
        for (int i = 0; i < points.Length; i++) points[i] = start + Vector3.down * (i * Step);
    }

    private int At(int back) => (newest + back) % points.Length;

    internal void Advance(Vector3 next)
    {
        Vector3 delta = next - Tip;
        float distance = delta.magnitude;
        if (distance < .0001f) return;
        Record(distance, delta / distance);
        Tip = next;
    }

    // At a locked breach site the cutter waits underground. Keep drawing links
    // along the existing path, storing the slack at the buried end of the spine.
    internal void DrawIn(float distance) => Record(distance, Vector3.zero);

    private void Record(float distance, Vector3 direction)
    {
        float travelled = Step - remainder;
        for (; travelled <= distance; travelled += Step)
        {
            newest = (newest + points.Length - 1) % points.Length;
            points[newest] = Tip + direction * travelled;
        }
        remainder = Mathf.Clamp(distance + Step - travelled, 0, Step);
    }

    internal Vector3 Sample(float back)
    {
        if (back <= 0) return Tip;
        if (back < remainder) return Vector3.Lerp(Tip, points[newest], back / remainder);
        float index = (back - remainder) / Step;
        int n = (int)index;
        return Vector3.Lerp(points[At(n)], points[At(n + 1)], index - n);
    }

    // Integrate a curved neck from the planted foot. Each step retains its arc
    // length as the cutter turns from vertical to point down at the target.
    internal void Pose(Vector3 origin, Vector3 heading, float length, float turn, float neck,
        float slam, float retract, Terrain terrain)
    {
        Vector3 p = origin;
        int samples = Mathf.FloorToInt((length - remainder) / Step);
        for (int i = samples; i >= -1; i--)
        {
            float height = i < 0 ? length : length - remainder - i * Step;
            float ds = i == samples ? height : i < 0 ? remainder : Step;
            if (i >= 0 && height <= retract)
            {
                points[At(i)] = origin + Vector3.up * (height - retract);
                continue;
            }
            ds = Mathf.Min(ds, height - retract);
            float bend = Mathf.Clamp01(1 - (length - height + ds * .5f) / neck);
            float angle = Mathf.Lerp(turn * bend, Mathf.PI * .5f, slam);
            p += ds * (Vector3.up * Mathf.Cos(angle) + heading * Mathf.Sin(angle));
            Vector3 point = p;
            if (slam > .6f)
            {
                float surface = terrain.SampleHeight(p) + terrain.transform.position.y + 1.65f;
                point.y = Mathf.Lerp(p.y, surface, Mathf.SmoothStep(0, 1, (slam - .6f) / .4f));
            }
            if (i < 0) Tip = point;
            else points[At(i)] = point;
        }
    }
}
