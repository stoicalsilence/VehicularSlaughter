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
    }
}
