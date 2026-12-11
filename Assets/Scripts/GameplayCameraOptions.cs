using UnityEngine;

/// <summary>Applies saved camera options to gameplay views without affecting menu cameras.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Camera))]
public sealed class GameplayCameraOptions : MonoBehaviour
{
    private Camera view;
    private bool vehicle;
    private StressReceiver shake;
    private Vector3 authoredAngularShake, authoredTranslationShake;

    public static void Attach(Camera camera, bool vehicleView)
    {
        if (camera == null) return;
        var options = camera.GetComponent<GameplayCameraOptions>();
        if (options == null) options = camera.gameObject.AddComponent<GameplayCameraOptions>();
        options.vehicle = vehicleView;
        options.Apply();
    }
    private void Awake()
    {
        view = GetComponent<Camera>();
        shake = GetComponent<StressReceiver>();
        if (shake != null)
        {
            authoredAngularShake = shake.MaximumAngularShake;
            authoredTranslationShake = shake.MaximumTranslationShake;
        }
    }
    private void OnEnable() { RunOptions.CameraChanged += Apply; Apply(); }
    private void OnDisable() { RunOptions.CameraChanged -= Apply; }
    private void Apply()
    {
        if (view == null) return;
        view.fieldOfView = vehicle ? RunOptions.VehicleFieldOfView : RunOptions.FootFieldOfView;
        if (shake != null)
        {
            shake.MaximumAngularShake = RunOptions.ReducedMotion ? Vector3.zero : authoredAngularShake;
            shake.MaximumTranslationShake = RunOptions.ReducedMotion ? Vector3.zero : authoredTranslationShake;
        }
        if (RunOptions.ReducedMotion && !vehicle)
        {
            var player = GetComponentInParent<Q3Movement.Q3PlayerController>();
            if (player != null) player.ResetMouseLookStrafeTilt(transform);
        }
    }
}
