using UnityEngine;
using Q3Movement;

/// <summary>A moving link. Armour can break away without cutting the drive shaft or the path.</summary>
[RequireComponent(typeof(MovingPlatform))]
public sealed class WormSegment : MonoBehaviour
{
    [Header("Damage")]
    public DestructibleEnemyStructure armour;
    [Tooltip("Body only. The exposed drive has its own damage multiplier and outlasts the boss.")]
    public DestructibleEnemyStructure drive;
    public ParticleSystem sparks, smoke;
    [Min(.1f)] public float radius = 3;
    [Header("Head")]
    public Transform cutter, innerCutter, muzzle, openCore;
    public Transform[] jaws;
    public Renderer reactor;
    [Min(0)] public float cutterSpeed = 110, jawAngle = 32;
    [Header("Missile battery")]
    public Transform[] ports;

    private MovingPlatform platform;
    private WormBoss owner;
    private Collider[] shells;
    private Collider inner;
    private bool exposed;
    private float jaw;
    private Quaternion attitude;
    private bool posed, drawn;
    private MeshRenderer[] meshes;
    private Quaternion[] rests;

    internal bool Broken { get; private set; }
    internal DestructibleEnemyStructure Target => exposed ? (Broken ? drive : armour) : null;
    internal bool CanLaunch => exposed && !Broken && ports != null && ports.Length > 0;
    internal bool Riding(Q3PlayerController walker) => walker && walker.RidingPlatform && walker.RidingPlatform.transform == platform.transform;

    internal void Bind(WormBoss boss, HordeManager manager, float scale, bool head)
    {
        owner = boss;
        platform = GetComponent<MovingPlatform>();
        meshes = GetComponentsInChildren<MeshRenderer>();
        foreach (var mesh in meshes) mesh.enabled = false;
        armour.InitializeBossPart(boss, manager, scale, head);
        shells = armour.GetComponents<Collider>();
        foreach (var shell in shells) shell.enabled = false;
        armour.enabled = false;
        if (head)
        {
            armour.DestroyedByDamage += boss.Killed;
            armour.HealthLost += boss.HeadHit;
            rests = new Quaternion[jaws.Length];
            for (int i = 0; i < jaws.Length; i++) rests[i] = jaws[i].localRotation;
            openCore.gameObject.SetActive(false);
            return;
        }
        armour.HealthLost += Transfer;
        armour.DestroyedByDamage += Break;
        // The drive survives until the shared pool empties, even with reduced transfer.
        float transfer = Mathf.Max(.0001f, boss.damageTransfer);
        drive.InitializeBossPart(boss, manager, boss.Head.MaxHealth / (drive.MaxHealth * transfer));
        drive.HealthLost += Transfer;
        inner = drive.GetComponent<Collider>();
        inner.enabled = false;
        drive.enabled = false;
    }

    private void Transfer(float lost) => owner.ShareDamage(lost, transform.position);

    private void Break(DestructibleEnemyStructure part)
    {
        Broken = true;
        if (owner.IsDefeated) return;
        inner.enabled = drive.enabled = exposed;
        if (exposed) owner.FilterContact(inner, transform.position, radius, false, drive);
        if (sparks) sparks.Play();
        if (smoke && exposed) smoke.Play();
        owner.PlayBreak(transform.position);
    }

    internal void Pose(Vector3 position, Vector3 axis, Vector3 heading, float ground, float dt)
    {
        // Use the attack's lateral axis through vertical breaches. LookRotation with
        // world up alone would flip the jaws and the missile bays at the apex.
        Vector3 side = Vector3.Cross(Vector3.up, heading);
        if (posed)
        {
            // Parallel transport prevents an abrupt half turn at the top of an arc.
            Vector3 old = attitude * Vector3.forward;
            side = Quaternion.FromToRotation(old, axis) * (attitude * Vector3.right);
        }
        else if (Mathf.Abs(axis.y) < .99f) side = Vector3.Cross(Vector3.up, axis);
        attitude = Quaternion.LookRotation(axis, Vector3.Cross(axis, side));
        if (Mathf.Abs(axis.y) < .85f)
            attitude = Quaternion.RotateTowards(attitude, Quaternion.LookRotation(axis), 105 * dt);
        posed = true;
        platform.SetKinematicPose(position, attitude, dt);
        bool show = position.y + radius * 2 > ground;
        if (show != drawn)
        {
            foreach (var mesh in meshes) if (mesh) mesh.enabled = show;
            drawn = show;
        }
        bool visible = position.y + radius * .85f > ground;
        if (Broken && !drive) return;
        if (visible != exposed)
        {
            exposed = visible;
            if (Broken)
            {
                inner.enabled = drive.enabled = visible;
                if (smoke) { if (visible) smoke.Play(); else smoke.Stop(); }
            }
            else
            {
                armour.enabled = visible;
                foreach (var shell in shells) shell.enabled = visible;
            }
        }
        if (visible)
        {
            if (Broken) owner.FilterContact(inner, position, radius, false, drive);
            else foreach (var shell in shells) owner.FilterContact(shell, position, radius, muzzle != null, armour);
        }
        // Keep the drop and compass above the soil if a tail hit kills a burrowing head.
        if (muzzle) armour.transform.position = visible ? position : new Vector3(position.x, ground, position.z);
    }

    internal void AnimateHead(float dt, float opening, float rpm)
    {
        cutter.Rotate(0, 0, cutterSpeed * rpm * dt, Space.Self);
        innerCutter.Rotate(0, 0, -cutterSpeed * rpm * 1.65f * dt, Space.Self);
        jaw = Mathf.MoveTowards(jaw, opening, dt * 2.4f);
        for (int i = 0; i < jaws.Length; i++)
            jaws[i].localRotation = rests[i] * Quaternion.Euler(-jawAngle * jaw, 0, 0);
        if (openCore.gameObject.activeSelf != (jaw > .55f)) openCore.gameObject.SetActive(jaw > .55f);
    }

    internal void Disarm()
    {
        if (shells != null) foreach (var shell in shells) if (shell) shell.enabled = false;
        if (inner) inner.enabled = false;
        if (armour) armour.enabled = false;
        if (drive) drive.enabled = false;
    }
}
