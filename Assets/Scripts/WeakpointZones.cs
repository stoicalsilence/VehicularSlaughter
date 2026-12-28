using System;
using UnityEngine;

/// <summary>
/// Optional, collider-free hit regions for PlayerGun. Attach to the same
/// GameObject as the ITurretDamageable implementation. Regions describe
/// virtual hit volumes, not additional physical hitboxes.
/// </summary>
[DisallowMultipleComponent]
public sealed class WeakpointZones : MonoBehaviour
{
    // Keep InternalRay at zero so existing serialized zones retain v1.2 behavior.
    public enum DetectionMode { InternalRay = 0, SurfaceOnly = 1, FrontFacingRay = 2 }

    [Serializable]
    private sealed class Zone
    {
        public string label = "Head";
        public bool enabled = true;
        [Tooltip("Optional child transform for a moving or rotating weakpoint. Empty uses this component's transform.")]
        public Transform anchor;
        [Tooltip("Box center in anchor-local coordinates (or root-local if no anchor).")]
        public Vector3 localCenter = new Vector3(0f, 1.65f, 0f);
        [Tooltip("Full box dimensions in local units. The zone may sit inside the actual damage collider.")]
        public Vector3 localSize = new Vector3(.8f, .5f, .8f);
        [Min(1f)] public float damageMultiplier = 2f;
        [Tooltip("Internal Ray: allow hits inside the struck collider. Surface Only: require the actual impact point to be inside this box. Front Facing Ray: internal ray, but only from the anchor's positive local Z side.")]
        public DetectionMode detectionMode = DetectionMode.InternalRay;
        [Tooltip("Front Facing Ray only. Maximum incoming angle from the anchor's outward +Z axis. 0 is straight-on, 90 is grazing. Assign a rotating lens anchor for moving weakpoints.")]
        [Range(0f, 90f)] public float maximumFrontHitAngle = 80f;
    }

    [SerializeField] private Zone[] zones = { new Zone() };
    [Tooltip("Include other colliders hit on this target before an obstruction. Useful for raised optics above the main hull.")]
    public bool includeAdditionalHits;
    [SerializeField] private Color gizmoColor = new Color(1f, .65f, .12f, .85f);

    // Legacy point-only API: directional zones require a known shot direction.
    public float GetDamageMultiplier(Vector3 worldHitPoint)
    {
        return Evaluate(worldHitPoint, Vector3.zero, false, false, 0f, 0f);
    }

    /// <summary>
    /// Test the real muzzle trajectory from its first physical impact, bounded
    /// by the struck collider's world AABB and any intervening foreign hit.
    /// Direction is normalized in world space only: local ray parameters remain
    /// in world metres even when an anchor has nonuniform scale.
    /// </summary>
    public float GetDamageMultiplierAlongRay(Vector3 worldHitPoint,
        Vector3 worldDirection, float maximumDistance, Bounds hitBounds)
    {
        bool hasDirection = worldDirection.sqrMagnitude >= .000001f;
        Vector3 direction = hasDirection ? worldDirection.normalized : Vector3.zero;
        float enter = 0f, exit = Mathf.Max(0f, maximumDistance);
        bool canTrace = hasDirection && exit > 0f &&
            ClipBox(worldHitPoint - hitBounds.center, direction,
                hitBounds.extents, ref enter, ref exit);
        return Evaluate(worldHitPoint, direction, hasDirection, canTrace, enter, exit);
    }

    // No per-enemy updates, physics queries, allocations or per-life mutable state.
    private float Evaluate(Vector3 worldHitPoint, Vector3 direction,
        bool hasDirection, bool canTrace, float enter, float exit)
    {
        if (!isActiveAndEnabled || zones == null) return 1f;
        float best = 1f;
        for (int i = 0; i < zones.Length; i++)
        {
            Zone zone = zones[i];
            if (zone == null || !zone.enabled || !ValidSize(zone.localSize) ||
                float.IsNaN(zone.damageMultiplier) || float.IsInfinity(zone.damageMultiplier) ||
                zone.damageMultiplier <= best) continue;
            Transform frame = zone.anchor != null ? zone.anchor : transform;
            if (!frame.gameObject.activeInHierarchy) continue;

            // The shot travels IN toward the surface, so negate its direction
            // before comparing against the outward-facing anchor axis.
            if (zone.detectionMode == DetectionMode.FrontFacingRay)
            {
                if (!hasDirection) continue;
                float minimumDot = Mathf.Cos(Mathf.Clamp(zone.maximumFrontHitAngle, 0f, 90f) * Mathf.Deg2Rad);
                float facing = Vector3.Dot(-direction, frame.forward);
                if (facing <= 0f || facing + .000001f < minimumDot) continue;
            }

            Vector3 localOrigin = frame.InverseTransformPoint(worldHitPoint) - zone.localCenter;
            Vector3 half = zone.localSize * .5f;
            if (ContainsPoint(localOrigin, half))
            {
                best = zone.damageMultiplier;
                continue;
            }

            if (!canTrace || zone.detectionMode == DetectionMode.SurfaceOnly) continue;
            Vector3 localDirection = frame.InverseTransformVector(direction);
            float zoneEnter = enter, zoneExit = exit;
            if (ClipBox(localOrigin, localDirection, half, ref zoneEnter, ref zoneExit))
                best = zone.damageMultiplier;
        }
        // Overlapping zones never multiply one another.
        return best;
    }

    private static bool ContainsPoint(Vector3 p, Vector3 half)
    {
        const float tolerance = .0001f;
        return Mathf.Abs(p.x) <= half.x + tolerance &&
               Mathf.Abs(p.y) <= half.y + tolerance &&
               Mathf.Abs(p.z) <= half.z + tolerance;
    }

    private static bool ClipBox(Vector3 origin, Vector3 direction, Vector3 half,
        ref float enter, ref float exit)
    {
        return ClipAxis(origin.x, direction.x, half.x, ref enter, ref exit) &&
               ClipAxis(origin.y, direction.y, half.y, ref enter, ref exit) &&
               ClipAxis(origin.z, direction.z, half.z, ref enter, ref exit);
    }

    private static bool ClipAxis(float origin, float direction, float half,
        ref float enter, ref float exit)
    {
        const float tolerance = .0001f;
        half += tolerance;
        if (Mathf.Abs(direction) < .00000001f)
            return origin >= -half && origin <= half;
        float a = (-half - origin) / direction;
        float b = (half - origin) / direction;
        if (a > b) { float swap = a; a = b; b = swap; }
        enter = Mathf.Max(enter, a);
        exit = Mathf.Min(exit, b);
        return enter <= exit;
    }

    private static bool ValidSize(Vector3 size)
    {
        return size.x > 0f && size.y > 0f && size.z > 0f &&
            !float.IsInfinity(size.x) && !float.IsInfinity(size.y) && !float.IsInfinity(size.z);
    }

    private void OnDrawGizmosSelected()
    {
        if (zones == null) return;
        Matrix4x4 oldMatrix = Gizmos.matrix;
        Color oldColor = Gizmos.color;
        for (int i = 0; i < zones.Length; i++)
        {
            Zone zone = zones[i];
            if (zone == null || !zone.enabled || !ValidSize(zone.localSize)) continue;
            Transform frame = zone.anchor != null ? zone.anchor : transform;
            Gizmos.matrix = frame.localToWorldMatrix;
            Color fill = gizmoColor;
            fill.a *= .16f;
            Gizmos.color = fill;
            Gizmos.DrawCube(zone.localCenter, zone.localSize);
            Gizmos.color = gizmoColor;
            Gizmos.DrawWireCube(zone.localCenter, zone.localSize);
            if (zone.detectionMode == DetectionMode.FrontFacingRay)
            {
                // Show the exact world-space direction used by the angle test.
                Vector3 center = frame.TransformPoint(zone.localCenter);
                Vector3 forward = frame.forward;
                float length = Mathf.Max(.2f, frame.TransformVector(Vector3.forward * zone.localSize.z).magnitude);
                Vector3 tip = center + forward * length;
                Gizmos.matrix = Matrix4x4.identity;
                Gizmos.DrawLine(center, tip);
                Gizmos.DrawLine(tip, tip - forward * length * .25f + frame.right * length * .15f);
                Gizmos.DrawLine(tip, tip - forward * length * .25f - frame.right * length * .15f);
            }
#if UNITY_EDITOR
            UnityEditor.Handles.Label(frame.TransformPoint(zone.localCenter),
                zone.label + " x" + zone.damageMultiplier.ToString("0.##") + " (" + zone.detectionMode + ")");
#endif
        }
        Gizmos.matrix = oldMatrix;
        Gizmos.color = oldColor;
    }
}
