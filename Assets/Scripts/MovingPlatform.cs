using UnityEngine;

namespace Q3Movement
{
    /// <summary>Optional opt-in for rideable rigidbodies other than the player car.
    /// Attach to the Rigidbody root, not an individual collider. CarController
    /// bodies are recognized automatically by Q3PlayerController.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class MovingPlatform : MonoBehaviour
    {
        private Rigidbody body;
        private Vector3 previousPosition;
        private Quaternion previousRotation;
        private float inverseStep;

        private void Awake() => body = GetComponent<Rigidbody>();

        // A spline-driven platform moves in Update before the player probes the ground.
        // Set the physics pose immediately, even on frames without a physics step.
        public void SetKinematicPose(Vector3 position, Quaternion rotation, float dt)
        {
            previousPosition = body.position;
            previousRotation = body.rotation;
            inverseStep = dt > 0f ? 1f / dt : 0f;
            body.position = position;
            body.rotation = rotation;
            // Unity 2020 otherwise leaves the visual hierarchy at the last physics step.
            transform.SetPositionAndRotation(position, rotation);
        }

        public Vector3 GetPointVelocity(Vector3 point)
        {
            // A direct pose change does not populate Rigidbody.velocity. Include the
            // rotation of the rider's contact point when jumping off on a bend.
            if (inverseStep == 0f) return body.GetPointVelocity(point);
            Vector3 local = Quaternion.Inverse(body.rotation) * (point - body.position);
            return (point - (previousPosition + previousRotation * local)) * inverseStep;
        }
    }
}
