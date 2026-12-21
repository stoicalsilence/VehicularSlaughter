using UnityEngine;

/// <summary>Rotates the on-foot crosshair's lower arc toward the closest rear threat.</summary>
[RequireComponent(typeof(HUDArc))]
public sealed class HUDRearThreat : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField, Min(0.1f)] private float range = 10f;
    [Tooltip("Total horizontal angle centered directly behind the player.")]
    [SerializeField, Range(1f, 180f)] private float rearAngle = 140f;
    [SerializeField, Range(0f, 1f)] private float edgeAlpha = 0.35f;
    [SerializeField, Range(0f, 1f)] private float closeAlpha = 0.9f;

    private CanvasRenderer arc;
    private float nextScan;
    private float targetAlpha;
    private float targetAngle;

    private void OnEnable()
    {
        arc = GetComponent<CanvasRenderer>();
        Hide();
    }

    private void OnDisable() => Hide();

    private void Hide()
    {
        arc.SetAlpha(0f);
        targetAlpha = 0f;
        nextScan = 0f;
    }

    private void LateUpdate()
    {
        HordeManager horde = HordeManager.Instance;
        if (player == null || horde == null || !horde.IsRunning || Time.timeScale <= 0f)
        {
            Hide();
            return;
        }

        // Match the horde's usual 20 Hz tick while keeping the fade and rotation smooth.
        if (Time.time >= nextScan)
        {
            nextScan = Time.time + 0.05f;
            Scan(horde);
        }

        float alpha = arc.GetAlpha();
        if (targetAlpha > 0f)
        {
            float angle = alpha == 0f ? targetAngle :
                Mathf.MoveTowardsAngle(transform.localEulerAngles.z, targetAngle, 720f * Time.deltaTime);
            transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
        arc.SetAlpha(Mathf.MoveTowards(alpha, targetAlpha, Time.deltaTime * 7f));
    }

    private void Scan(HordeManager horde)
    {
        targetAlpha = 0f;
        Vector3 origin = player.position;
        Vector3 back = -player.forward;
        float minDot = Mathf.Cos(rearAngle * 0.5f * Mathf.Deg2Rad);
        float nearestSqr = range * range;
        Vector3 nearest = Vector3.zero;
        var enemies = horde.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            HordeEnemy enemy = enemies[i];
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;

            Vector3 offset = enemy.transform.position - origin;
            float distanceSqr = offset.sqrMagnitude;
            if (distanceSqr > nearestSqr) continue;

            // Distance is 3D, but looking up or down shouldn't move the rear sector.
            offset.y = 0f;
            float behind = Vector3.Dot(back, offset);
            if (behind <= 0f || behind < minDot * offset.magnitude) continue;
            nearestSqr = distanceSqr;
            nearest = offset;
        }

        if (nearest == Vector3.zero) return;
        targetAngle = Mathf.Atan2(Vector3.Dot(player.right, nearest), Vector3.Dot(back, nearest)) * Mathf.Rad2Deg;
        targetAlpha = Mathf.Lerp(closeAlpha, edgeAlpha, Mathf.Sqrt(nearestSqr) / range);
    }
}
