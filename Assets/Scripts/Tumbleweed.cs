using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
public sealed class Tumbleweed : MonoBehaviour
{
    [SerializeField] private GameObject burst;
    [SerializeField] private AudioClip rustle;
    [Header("Wind")]
    [SerializeField, Min(0f)] private float driftSpeed = 2.4f;
    [SerializeField, Range(0f, 1f)] private float gustStrength = .65f;
    [SerializeField, Min(0f)] private float hopHeight = .16f;
    [SerializeField] private LayerMask obstacleLayers = 1;

    private Rigidbody body;
    private TerrainGenerator map;
    private Terrain terrain;
    private Vector3 centreOffset, direction, groundPoint;
    private float radius, phase, nextProbe;
    private bool popped;

    private void Start()
    {
        body = GetComponent<Rigidbody>();
        var sphere = GetComponent<SphereCollider>();
        centreOffset = Vector3.Scale(sphere.center, transform.lossyScale);
        radius = Mathf.Max(.05f, sphere.radius * transform.lossyScale.x);
        map = GetComponentInParent<TerrainGenerator>();
        terrain = map != null ? map.terrain : Terrain.activeTerrain;

        // Use the seeded placement rotation so neighbouring weeds don't move in lockstep.
        direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        groundPoint = body.position;
        phase = groundPoint.x * .27f + groundPoint.z * .39f;
        nextProbe = Time.time + Mathf.Repeat(phase, .15f);
    }

    private float GroundY(Vector3 point) => terrain.transform.position.y + terrain.SampleHeight(point);

    private void FixedUpdate()
    {
        if (popped || terrain == null || driftSpeed <= 0f) return;
        float gust = Mathf.Sin(Time.time * 1.65f + phase);
        float speed = driftSpeed * (1f + gustStrength * gust);
        float step = speed * Time.fixedDeltaTime;

        // Deflect around solid scenery without giving a light weed a solid wheel collider.
        if (Time.time >= nextProbe)
        {
            nextProbe = Time.time + .15f;
            Vector3 ahead = groundPoint + direction * (radius + speed * .2f);
            ahead.y = GroundY(ahead) + radius;
            if ((map != null && !map.IsInsidePlayableArea(ahead, radius)) ||
                Physics.CheckSphere(ahead, radius * .72f, obstacleLayers, QueryTriggerInteraction.Ignore))
                direction = Quaternion.AngleAxis(135f, Vector3.up) * direction;
        }

        Vector3 point = groundPoint + direction * step;
        point.y = GroundY(point);
        Vector3 travel = point - groundPoint;
        groundPoint = point;
        Vector3 axis = Vector3.Cross(Vector3.up, direction);
        Quaternion rotation = Quaternion.AngleAxis(travel.magnitude / radius * Mathf.Rad2Deg, axis) * body.rotation;
        float hop = Mathf.Abs(Mathf.Sin(Time.time * 5.3f + phase)) * hopHeight * Mathf.Max(0f, gust);

        // The authored pivot is at ground level. Roll about the middle of the ball.
        body.MoveRotation(rotation);
        body.MovePosition(point + Vector3.up * (radius + hop) - rotation * centreOffset);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (popped || other.isTrigger) return;
        bool onFoot = other is CharacterController && other.TryGetComponent(out PlayerHealth player) && player.AliveOnFoot;
        if (!onFoot && !(other.attachedRigidbody != null && other.attachedRigidbody.TryGetComponent(out CarController _))) return;

        popped = true;
        Vector3 centre = body.position + body.rotation * centreOffset;
        if (rustle != null) AudioManager.Play3D(rustle, centre);
        if (burst != null) Destroy(Instantiate(burst, centre, Quaternion.identity), 5f);
        Destroy(gameObject);
    }
}
