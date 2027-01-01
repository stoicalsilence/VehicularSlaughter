using UnityEngine;

/// <summary>Two tire contact patches, each sampled on both sides by the shared vehicle drivetrain.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CarController), typeof(Rigidbody))]
public sealed class MotorcycleBalance : MonoBehaviour
{
    [Header("Steering and balance")]
    [SerializeField, Range(0f, 35f)] private float bankDegrees = 24f;
    [SerializeField, Min(1f)] private float fullBankKmh = 45f;
    [Tooltip("Steering angle at high speed, relative to full lock at walking speed.")]
    [SerializeField, Range(.05f, 1f)] private float fastSteering = .24f;
    [Tooltip("Extra cornering acceleration at full speed and steering lock, in metres per second squared.")]
    [SerializeField, Min(0f)] private float corneringAssist = 12f;
    [SerializeField, Min(1f)] private float balanceStrength = 145f;
    [SerializeField, Min(1f)] private float balanceDamping = 20f;
    [Tooltip("Automatically recover from a side landing or inversion. Normal cornering balance stays active either way.")]
    [SerializeField] private bool selfRighting = true;
    [SerializeField, Min(1f)] private float recoveryAcceleration = 65f;
    [SerializeField, Min(.05f)] private float rearTireWidth = .23f;
    internal float RearTireWidth => rearTireWidth;
    internal float TargetCornering => 18f + corneringAssist;
    [Header("Steering pivot at front axle")]
    [SerializeField] private Transform fork;

    private CarController car;
    private Rigidbody body;

    private void Awake()
    {
        car = GetComponent<CarController>();
        body = GetComponent<Rigidbody>();
    }

    internal float SteeringScale(float speedKmh)
    {
        float speed = Mathf.Max(0f, speedKmh - 12f) / 30f;
        return Mathf.Lerp(fastSteering, 1f, 1f / (1f + speed * speed));
    }

    // Wheel slip used to cap cornering at high speed, even at full steer.
    // Turn the velocity along with the front wheel without adding forward thrust.
    internal void Corner(float steering, float speedBlend)
    {
        if (corneringAssist <= 0f || transform.up.y < .65f ||
            (!car.rearLeftCollider.isGrounded && !car.rearRightCollider.isGrounded)) return;

        Vector3 lateral = Vector3.Cross(Vector3.up, body.velocity).normalized;
        float acceleration = steering * speedBlend * corneringAssist;
        body.AddForce(lateral * acceleration, ForceMode.Acceleration);
    }

    // Keep pitch free to follow the road. Roll is measured around the bike's
    // own forward axis so neither steering nor balancing changes its heading.
    internal void Balance(float steering, bool airborne)
    {
        if (body.isKinematic || car.IsVehicleWrecked) return;
        Vector3 forward = transform.forward;
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, forward);
        Vector3 spin = body.angularVelocity;
        if (transform.up.y < .5f)
        {
            if (!selfRighting) return;
            // Recover from a side landing, a nose stand, or a full inversion.
            // FromToRotation alone has no preferred axis when exactly upside down.
            Vector3 axis = Vector3.Cross(transform.up, Vector3.up);
            if (axis.sqrMagnitude < .001f) axis = forward;
            Vector3 tiltSpin = Vector3.ProjectOnPlane(spin, Vector3.up);
            body.AddTorque(axis.normalized * recoveryAcceleration - tiltSpin * 10f, ForceMode.Acceleration);
            return;
        }

        float target = 0f;
        if (!airborne && car.PlayerDrivingEnabled && !car.IsParkingBrakeEngaged)
            target = -steering * bankDegrees * Mathf.Clamp01(car.ActualSpeedKmh / fullBankKmh);

        float roll = Vector3.SignedAngle(up, transform.up, forward);
        float correction = (target - roll) * Mathf.Deg2Rad * balanceStrength
                         - Vector3.Dot(spin, forward) * balanceDamping;
        body.AddTorque(forward * correction, ForceMode.Acceleration);
    }

    internal void AnimateWheels()
    {
        // Both halves of a tire must spin together even on uneven ground.
        Pose(car.frontLeftCollider, car.frontRightCollider, car.frontLeftMesh.transform);
        Pose(car.rearLeftCollider, car.rearRightCollider, car.rearLeftMesh.transform);
        if (fork != null)
        {
            fork.position = car.frontLeftMesh.transform.position;
            fork.localRotation = Quaternion.AngleAxis(car.frontLeftCollider.steerAngle, new Vector3(0f, 1f, -.45f));
        }
    }

    private static void Pose(WheelCollider left, WheelCollider right, Transform wheel)
    {
        left.GetWorldPose(out Vector3 a, out Quaternion rotation);
        right.GetWorldPose(out Vector3 b, out _);
        wheel.SetPositionAndRotation((a + b) * .5f, rotation);
    }
}
