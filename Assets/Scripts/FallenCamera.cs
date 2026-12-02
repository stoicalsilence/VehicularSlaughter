using UnityEngine;

/// <summary>The gameplay camera rides this small rigid body for the last moments of the run.</summary>
public sealed class FallenCamera : MonoBehaviour
{
    private AudioSource sound;
    private AudioClip landing;
    private float volume;

    internal static Rigidbody Drop(Camera camera, Vector3 momentum, Vector3 hitDirection, float throwSpeed,
        AudioSource sound, AudioClip landing, float volume)
    {
        Transform eye = camera.transform;
        // The collider now owns the eye position, including when a blast caused the death.
        var shake = camera.GetComponent<StressReceiver>();
        if (shake != null) shake.enabled = false;
        var rig = new GameObject("Fallen camera");
        rig.layer = LayerMask.NameToLayer("Ignore Raycast");
        rig.transform.SetPositionAndRotation(eye.position, eye.rotation);
        // Keep the original camera, listener, FOV and post-processing stack.
        eye.SetParent(rig.transform, true);
        var shell = rig.AddComponent<BoxCollider>();
        shell.size = new Vector3(.35f, .29f, .32f);
        var body = rig.AddComponent<Rigidbody>();
        body.mass = .85f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.angularDrag = 1.3f;
        Vector3 launch = Vector3.ProjectOnPlane(hitDirection, Vector3.up);
        if (launch.sqrMagnitude < .01f)
            launch = Vector3.ProjectOnPlane(-eye.forward + eye.right * .24f, Vector3.up);
        launch.Normalize();
        body.velocity = launch * throwSpeed + Vector3.up * (throwSpeed * .53f)
            + Vector3.ClampMagnitude(momentum, 4f) * .4f;
        float side = Vector3.Dot(launch, eye.right) < 0f ? -1f : 1f;
        body.angularVelocity = eye.TransformDirection(new Vector3(-1.5f, .55f * side, 3.4f * side));
        var contact = rig.AddComponent<FallenCamera>();
        contact.sound = sound;
        contact.landing = landing;
        contact.volume = volume;
        return body;
    }

    private void OnCollisionEnter(Collision hit)
    {
        if (landing == null || sound == null || hit.relativeVelocity.sqrMagnitude < .35f) return;
        sound.PlayOneShot(landing, volume);
        landing = null;
    }
}
