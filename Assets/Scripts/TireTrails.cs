using UnityEngine;

// World-space effects shared by vehicles. Wheel hits supply both position and surface.
public sealed class TireTrails : MonoBehaviour
{
    [System.Serializable]
    private sealed class Surface
    {
        public Color dust;
        [Range(0f, 1f)] public float trackStrength;
        [Range(0f, 2f)] public float plumeSize;
        [Range(0f, 4f)] public float particlesPerMetre;
    }

    [SerializeField] private ParticleSystem plume;
    [SerializeField] private MeshFilter tracks;
    [SerializeField] private Surface sand = new Surface
    {
        dust = new Color(.92f, .72f, .48f, .39f), trackStrength = .4f, plumeSize = 1f, particlesPerMetre = 2.3f
    };
    [SerializeField] private Surface forest = new Surface
    {
        dust = new Color(.66f, .53f, .36f, .44f), trackStrength = .52f, plumeSize = .76f, particlesPerMetre = 1.45f
    };
    [SerializeField, Min(.05f)] private float tireWidth = .32f;
    [SerializeField, Min(0f)] private float minimumAirTime = .22f;

    // Fixed ring of quads. Break the strip at takeoff, on hard surfaces and on teleport.
    private const int Capacity = 512;
    private readonly Vector3[] vertices = new Vector3[Capacity * 4];
    private readonly Vector4[] uv = new Vector4[Capacity * 4];
    private Mesh mesh;
    private int cursor;
    private bool dirty;
    private Surface surface;
    private readonly System.Random random = new System.Random(7891);

    private struct Wheel
    {
        public bool connected;
        public Vector3 last, halfWidth;
        public float distance, particles;
    }
    private Wheel left, right;

    private void Awake()
    {
        surface = RunLoadout.Desert != null ? sand : forest;
        mesh = new Mesh { name = "Tire impressions" };
        mesh.MarkDynamic();
        int[] indices = new int[Capacity * 6];
        for (int i = 0; i < Capacity; i++)
        {
            int v = i * 4, t = i * 6;
            indices[t] = v; indices[t + 1] = v + 2; indices[t + 2] = v + 1;
            indices[t + 3] = v + 1; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
        }
        mesh.vertices = vertices;
        mesh.triangles = indices;
        tracks.sharedMesh = mesh;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    public void BreakTracks() => left = right = default;

    public void Tick(CarController car, Vector3 velocity, float landingAirTime, MotorcycleBalance bike = null)
    {
        float speed = velocity.magnitude;
        if (landingAirTime > 0f && landingAirTime >= minimumAirTime)
        {
            float strength = Mathf.InverseLerp(minimumAirTime, 1.15f, landingAirTime);
            Landing(car.frontLeftCollider, strength);
            Landing(car.frontRightCollider, strength);
            Landing(car.rearLeftCollider, strength);
            Landing(car.rearRightCollider, strength);
        }
        if (speed < 1f)
        {
            BreakTracks();
            return;
        }

        if (bike != null)
        {
            // Both contacts belong to one rear tire. Keep a single strip through banked turns.
            var contact = car.rearLeftCollider.isGrounded ? car.rearLeftCollider : car.rearRightCollider;
            Roll(contact, ref left, velocity, speed, bike.RearTireWidth, true);
            return;
        }
        Roll(car.rearLeftCollider, ref left, velocity, speed, tireWidth);
        Roll(car.rearRightCollider, ref right, velocity, speed, tireWidth);
    }

    private void LateUpdate()
    {
        if (!dirty) return;
        dirty = false;
        mesh.vertices = vertices;
        mesh.SetUVs(0, uv);
        mesh.RecalculateBounds();
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

    private void Landing(WheelCollider wheel, float strength)
    {
        if (!wheel.GetGroundHit(out var hit) || !(hit.collider is TerrainCollider)) return;
        int count = Mathf.RoundToInt((6f + 10f * strength) * surface.plumeSize);
        for (int i = 0; i < count; i++)
        {
            var radial = Quaternion.AngleAxis(Range(0f, 360f), hit.normal) * hit.forwardDir;
            Puff(hit.point, radial * Range(1.4f, 5f) + hit.normal * Range(.45f, 1.6f),
                Range(.8f, 1.4f) * (1f + strength), 1f);
        }
    }

    private void Roll(WheelCollider wheel, ref Wheel state, Vector3 velocity, float speed, float width, bool center = false)
    {
        if (!wheel.GetGroundHit(out var hit) || !(hit.collider is TerrainCollider))
        {
            state = default;
            return;
        }
        Vector3 point = hit.point + .027f * hit.normal;
        if (center)
            point -= hit.sidewaysDir * wheel.transform.localPosition.x;
        float length = Vector3.Distance(state.last, point);
        if (state.connected && length < .34f) return;
        Vector3 half = hit.sidewaysDir * (width * .5f);
        if (state.connected && length < 2.8f)
        {
            float slip = Mathf.Clamp01(Mathf.Abs(hit.sidewaysSlip) + Mathf.Abs(hit.forwardSlip));
            float strength = Mathf.InverseLerp(2f, 23f, speed);
            float darkness = surface.trackStrength * (1f + slip * .5f);
            int i = cursor * 4;
            Pair(i, state.last, state.halfWidth, state.distance, darkness);
            state.distance += length;
            Pair(i + 2, point, half, state.distance, darkness);
            cursor = (cursor + 1) % Capacity;
            dirty = true;

            float rate = surface.particlesPerMetre * Mathf.Min(1.5f, .34f + strength * .66f + slip);
            state.particles += length * rate;
            while (state.particles >= 1f)
            {
                state.particles -= 1f;
                Vector3 drift = hit.normal * Range(.53f, 1.28f) + hit.sidewaysDir * Range(-.84f, .84f);
                drift -= Vector3.ProjectOnPlane(velocity, hit.normal) * .065f;
                float fraction = state.particles / (length * rate);
                Puff(Vector3.Lerp(point, state.last, fraction) + hit.normal * .09f, drift,
                    Range(.76f, 1.12f) * (.76f + strength), Mathf.Clamp01(strength + slip));
            }
        }
        state.connected = true;
        state.last = point;
        state.halfWidth = half;
    }

    private void Pair(int i, Vector3 centre, Vector3 half, float length, float strength)
    {
        vertices[i] = centre - half;
        vertices[i + 1] = centre + half;
        uv[i] = new Vector4(0f, length, Time.time, strength);
        uv[i + 1] = new Vector4(1f, length, Time.time, strength);
    }

    private void Puff(Vector3 point, Vector3 velocity, float size, float opacity)
    {
        Color color = surface.dust;
        color.a *= opacity;
        plume.Emit(new ParticleSystem.EmitParams
        {
            position = point, velocity = velocity, startColor = color,
            startLifetime = Range(.55f, 1.1f), startSize = size * surface.plumeSize, rotation = Range(-180f, 180f)
        }, 1);
    }
}
