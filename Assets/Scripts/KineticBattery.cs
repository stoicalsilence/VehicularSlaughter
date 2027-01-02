using UnityEngine;

// One instance per owner, regardless of stack count. A charged battery waits for a target.
public sealed class KineticBattery : MonoBehaviour
{
    [SerializeField, Min(1f)] private float metresPerCharge = 30f;
    [SerializeField] private LayerMask sightBlockers = Physics.DefaultRaycastLayers & ~((1 << 7) | (1 << 8));
    [SerializeField, Min(1f)] private float damagePerStack = 20f;
    [SerializeField, Range(1, 8)] private int targetCount = 3;
    [SerializeField] private AudioClip discharge;
    [SerializeField, Range(0, 1)] private float volume = .32f;

    private (HordeEnemy enemy, uint generation, float alignment, float distance)[] targets;
    private Vector3[] hits;
    private AudioSource sound;
    private float charge, retryAt;
    internal int Stacks { get; set; }

    private void Awake()
    {
        sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        sound.clip = discharge;
        sound.spatialBlend = 0f;
        sound.priority = 64; // Keep the player's cue ahead of horde footsteps and deaths.
    }

    internal void OnFootMove(CharacterController controller, Transform view, float dt)
    {
        var manager = HordeManager.Instance;
        if (manager == null || !manager.IsRunning || dt <= 0f) return;

        // Velocity from this Move excludes platform carry and external position changes.
        Vector3 velocity = controller.velocity;
        velocity.y = 0f;
        float threshold = Mathf.Max(1f, metresPerCharge);
        float total = charge + velocity.magnitude * dt;
        charge = Mathf.Min(total, threshold);
        if (charge < threshold || Time.time < retryAt) return;

        Vector3 origin = controller.bounds.center;
        int count = FindTargets(manager, origin, view != null ? view : controller.transform);
        if (count == 0)
        {
            retryAt = Time.time + .15f;
            return;
        }

        charge = Mathf.Min(total - threshold, threshold);
        int struck = 0;
        for (int i = 0; i < count; ++i)
        {
            // A kill can recycle another member of this volley.
            var target = targets[i];
            var enemy = target.enemy;
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled ||
                enemy.SpawnGeneration != target.generation) continue;

            hits[struck++] = enemy.BodyBounds.center - origin;
            enemy.TakeDamage(damagePerStack * Stacks, 0);
        }
        if (struck == 0) return;
        ItemImpactFX.Discharge(origin, hits, struck);
        PlayZap();
    }

    private int FindTargets(HordeManager manager, Vector3 origin, Transform view)
    {
        int limit = Mathf.Clamp(targetCount, 1, 8);
        if (targets == null || targets.Length != limit)
        {
            targets = new (HordeEnemy, uint, float, float)[limit];
            hits = new Vector3[limit];
        }

        int count = 0;
        Vector3 eye = view.position;
        Vector3 forward = view.forward;
        var enemies = manager.ActiveEnemies;
        for (int i = 0; i < enemies.Count; ++i)
        {
            var enemy = enemies[i];
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
            Vector3 center = enemy.BodyBounds.center;
            Vector3 delta = center - eye;
            // Rank by angle to the crosshair. Behind the camera, prefer the nearest threat.
            float alignment = Mathf.Max(0f, Vector3.Dot(forward, delta.normalized));
            float distance = delta.sqrMagnitude;
            int slot = count;
            while (slot > 0 && (alignment > targets[slot - 1].alignment ||
                   (alignment == targets[slot - 1].alignment && distance < targets[slot - 1].distance)))
                --slot;
            if (slot == limit || Physics.Linecast(origin, center, sightBlockers, QueryTriggerInteraction.Ignore))
                continue;
            for (int j = Mathf.Min(count, limit - 1); j > slot; --j)
                targets[j] = targets[j - 1];
            targets[slot] = (enemy, enemy.SpawnGeneration, alignment, distance);
            if (count < limit) ++count;
        }
        return count;
    }

    private void PlayZap()
    {
        if (discharge == null || volume <= 0f) return;
        // Restart the same voice once per volley so rapid discharges never layer.
        sound.pitch = Random.Range(1.12f, 1.2f);
        sound.volume = volume;
        sound.Play();
    }
}
