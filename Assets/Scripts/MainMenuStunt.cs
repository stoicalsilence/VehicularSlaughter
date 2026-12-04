using System;
using UnityEngine;

/// <summary>Stages the title shot relative to the car and camera poses saved in the scene.</summary>
[Serializable]
internal sealed class MainMenuStunt
{
    [SerializeField] private Transform car;
    [SerializeField] private Camera shotCamera;
    [SerializeField] private Terrain terrain;
    [SerializeField] private Sprite tireContact;
    [Tooltip("Front right, front left, rear right, rear left.")]
    [SerializeField] private Transform[] wheels;
    [SerializeField] private Transform[] dirtClods;
    [SerializeField] private Transform drivingDust;
    [SerializeField] private AudioSource engine;
    [SerializeField, Min(.1f)] private float driveSeconds = 2.65f;
    [SerializeField, Min(.1f)] private float jumpSeconds = .72f;

    // Distances back from the final car pose, along its heading.
    private const float StartDistance = 48f, CrestDistance = 8.5f, LaunchDistance = 6.05f;
    private struct Tire
    {
        public Vector3 hub, restPosition;
        public Quaternion restRotation;
        public float radius;
        public SpriteRenderer contact;
    }
    private Tire[] tires;
    private readonly Vector3[] supports = new Vector3[4];
    private Vector3 hero, cameraEnd, forward, cameraStart;
    private Quaternion heroRotation, cameraEndRotation, cameraStartRotation, approachPan, takeoffRotation, crestCameraRotation;
    private Vector3[] clodEnds;
    private Vector3 crestCamera;
    private ParticleSystem dust;
    private TerrainCollider surface;
    private float lipY, jumpLift, endFov, engineLevel;
    internal float Duration => driveSeconds + jumpSeconds;
    internal float LaunchTime => driveSeconds;

    internal void Prepare()
    {
        hero = car.position;
        heroRotation = car.rotation;
        cameraEnd = shotCamera.transform.position;
        cameraEndRotation = shotCamera.transform.rotation;
        endFov = shotCamera.fieldOfView;
        forward = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
        surface = terrain.GetComponent<TerrainCollider>();
        tires = new Tire[wheels.Length];
        for (int i = 0; i < tires.Length; ++i)
        {
            var wheel = wheels[i];
            var bounds = wheel.GetComponent<MeshFilter>().sharedMesh.bounds;
            tires[i] = new Tire {
                hub = car.InverseTransformPoint(wheel.TransformPoint(bounds.center)),
                radius = wheel.TransformVector(Vector3.up * bounds.extents.y).magnitude,
                restPosition = wheel.localPosition, restRotation = wheel.localRotation,
                contact = MakeContact(wheel.name, bounds.extents.x)
            };
        }
        var launch = hero - forward * LaunchDistance;
        FitChassis(ref launch, out takeoffRotation);
        lipY = launch.y;
        var tangent = takeoffRotation * Vector3.forward;
        jumpLift = Mathf.Max(0f, tangent.y / Vector3.Dot(tangent, forward) * LaunchDistance - (hero.y - lipY));

        // Hold a roadside angle, then cut on the climb to a low move into the saved hero frame.
        var left = Vector3.Cross(forward, Vector3.up);
        cameraStart = hero - forward * 23f + left * 13f;
        cameraStart.y = Ground(cameraStart) + 3.65f;
        var approach = hero - forward * 24f;
        approach.y = Ground(approach) + 1.6f;
        cameraStartRotation = Quaternion.LookRotation(approach - cameraStart);
        var climb = hero - forward * 12f;
        climb.y = Ground(climb) + 1.05f;
        approachPan = Quaternion.LookRotation(climb - cameraStart);
        crestCamera = cameraEnd + left * 4.2f - forward * 6f + Vector3.up * 1.0f;
        var crest = hero - forward * 11.0f;
        crest.y = Ground(crest) + .85f;
        crestCameraRotation = Quaternion.LookRotation(crest - crestCamera);
        clodEnds = new Vector3[dirtClods.Length];
        for (int i = 0; i < dirtClods.Length; ++i) clodEnds[i] = dirtClods[i].position;
        dust = drivingDust.GetComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.41f, .29f, .17f, .72f), new Color(.67f, .53f, .34f, .54f));
        main.startLifetime = new ParticleSystem.MinMaxCurve(.48f, 1.05f);
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        dust.useAutoRandomSeed = false;
        dust.randomSeed = 1265;
        engineLevel = engine.volume;
        engine.loop = true;
        engine.spatialBlend = .55f;
        engine.minDistance = 8f;
        engine.dopplerLevel = 0f;
    }

    private SpriteRenderer MakeContact(string name, float treadHalfWidth)
    {
        if (tireContact == null) return null;
        var patch = new GameObject(name + " contact").AddComponent<SpriteRenderer>();
        patch.transform.SetParent(car, false);
        patch.sprite = tireContact;
        patch.color = new Color(.10f, .075f, .055f, .58f);
        patch.transform.localScale = new Vector3(3.4f * treadHalfWidth, .82f, 1f);
        return patch;
    }

    private float Ground(Vector3 point) => terrain.transform.position.y + terrain.SampleHeight(point);

    private float RoadHeight(Vector3 point, float radius, out RaycastHit hit)
    {
        // Once the front axle clears the lip, let it follow the launch tangent until the rear axle leaves.
        float beyond = Mathf.Max(0, CrestDistance + Vector3.Dot(point - hero, forward));
        point -= forward * beyond;
        float top = terrain.transform.position.y + terrain.terrainData.size.y + 2f;
        if (!surface.Raycast(new Ray(new Vector3(point.x, top, point.z), Vector3.down), out hit, terrain.terrainData.size.y + 4f))
            return Ground(point) + radius;
        float y = hit.point.y + radius / Mathf.Max(.5f, hit.normal.y) - .012f;
        if (beyond > 0) y += beyond * (hit.point.y - Ground(point - forward * 2f)) * .5f;
        return y;
    }

    private void FitChassis(ref Vector3 position, out Quaternion rotation)
    {
        rotation = Quaternion.LookRotation(forward);
        // Reproject each hub after banking to sample the terrain directly beneath its tire.
        for (int pass = 0; pass < 2; ++pass)
        {
            for (int i = 0; i < tires.Length; ++i)
            {
                var point = position + rotation * tires[i].hub;
                point.y = RoadHeight(point, tires[i].radius, out _) - tires[i].hub.y;
                supports[i] = point;
            }
            Vector3 across = supports[0] + supports[2] - supports[1] - supports[3];
            Vector3 ahead = supports[0] + supports[1] - supports[2] - supports[3];
            var normal = Vector3.Cross(ahead, across).normalized;
            rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, normal), normal);
        }
        float y = 0;
        for (int i = 0; i < tires.Length; ++i)
            y += supports[i].y + tires[i].hub.y - (rotation * tires[i].hub).y;
        position.y = y / tires.Length;
    }

    internal void ResetShot()
    {
        engine.Stop();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        foreach (var clod in dirtClods) clod.gameObject.SetActive(false);
        Pose(0);
    }

    internal void StartEngine()
    {
        engine.volume = 0f;
        engine.pitch = .76f;
        engine.Play();
        dust.Play();
    }

    internal void Pose(float seconds)
    {
        float run = Mathf.Clamp01(seconds / driveSeconds);
        float air = Mathf.Clamp01((seconds - driveSeconds) / jumpSeconds);
        float launchSpeed = (StartDistance - LaunchDistance) * 1.45f / driveSeconds;
        float flight = 1f - Mathf.Pow(1f - air, Mathf.Max(1f, launchSpeed * jumpSeconds / LaunchDistance));
        float distance = Mathf.Lerp(StartDistance, LaunchDistance, run * (.55f + .45f * run)) * (1f - flight);
        var p = hero - forward * distance;
        Quaternion rotation;
        if (air <= 0f) FitChassis(ref p, out rotation);
        else
        {
            p.y = Mathf.Lerp(lipY, hero.y, flight) + jumpLift * flight * (1f - flight);
            rotation = Quaternion.Slerp(takeoffRotation, heroRotation, Mathf.SmoothStep(0f, 1f, flight));
        }
        car.SetPositionAndRotation(p, rotation);
        PoseWheels(distance, air <= 0f);
        if (air > 0f) PoseClods(flight);
        PoseCamera(seconds, run);
        engine.volume = engineLevel * Mathf.Clamp01(seconds / .20f) * Mathf.Lerp(.65f, 1f, run);
        engine.pitch = .76f + .62f * run - .13f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.52f, .59f, run)) + .09f * air;
    }

    private void PoseWheels(float distance, bool grounded)
    {
        for (int i = 0; i < wheels.Length; ++i)
        {
            var tire = tires[i];
            var wheel = wheels[i];
            wheel.localRotation = tire.restRotation * Quaternion.AngleAxis(-distance * Mathf.Rad2Deg / tire.radius, Vector3.right);
            wheel.localPosition = tire.restPosition;
            if (grounded)
            {
                var center = car.TransformPoint(tire.hub);
                float road = RoadHeight(center, tire.radius, out var hit);
                wheel.position += car.up * ((road - center.y) / car.up.y);
                if (tire.contact != null)
                {
                    bool loaded = hit.collider != null && Vector3.Dot(hero - center, forward) >= CrestDistance;
                    tire.contact.enabled = loaded;
                    if (loaded) tire.contact.transform.SetPositionAndRotation(hit.point + hit.normal * .012f,
                        Quaternion.LookRotation(-hit.normal, Vector3.ProjectOnPlane(forward, hit.normal)));
                }
            }
            else if (tire.contact != null) tire.contact.enabled = false;
        }
    }

    private void PoseCamera(float seconds, float run)
    {
        if (run < .91f)
        {
            shotCamera.fieldOfView = 44f;
            float pan = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.62f, .92f, run));
            shotCamera.transform.SetPositionAndRotation(cameraStart, Quaternion.Slerp(cameraStartRotation, approachPan, pan));
        }
        else
        {
            float tilt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.91f * driveSeconds, Duration, seconds));
            shotCamera.fieldOfView = Mathf.Lerp(52f, endFov, tilt);
            var cameraPosition = Vector3.Lerp(crestCamera, cameraEnd, tilt);
            float rise = Mathf.InverseLerp(.91f * driveSeconds, driveSeconds + jumpSeconds * .70f, seconds);
            var subject = Vector3.Lerp(hero - forward * 11f, hero, Mathf.SmoothStep(0f, 1f, rise));
            subject.y = car.position.y + .6f;
            var tiltRotation = Quaternion.LookRotation(subject - cameraPosition);
            var lead = Quaternion.Slerp(crestCameraRotation, tiltRotation, Mathf.Clamp01((run - .91f) / .09f));
            shotCamera.transform.SetPositionAndRotation(cameraPosition, Quaternion.Slerp(lead, cameraEndRotation, tilt));
        }
    }

    private void PoseClods(float air)
    {
        for (int i = 0; i < dirtClods.Length; ++i)
        {
            var clod = dirtClods[i];
            var end = clodEnds[i];
            Vector3 start = end - forward * (LaunchDistance + i * .16f);
            start.y = Ground(start) - .2f;
            clod.position = Vector3.Lerp(start, end, air) + Vector3.up * (2.3f * air * (1f - air));
            if (!clod.gameObject.activeSelf) clod.gameObject.SetActive(true);
        }
    }

    internal void Freeze(bool reconstructDust)
    {
        Pose(Duration);
        if (reconstructDust)
        {
            // Re-create the last half-second of tire travel when a skip has no particle history.
            const int steps = 18;
            for (int i = 0; i < steps; ++i)
            {
                float t = Duration - (steps - 1 - i) / 30f;
                Pose(t);
                dust.Simulate(1f / 30f, true, i == 0, false);
            }
        }
        car.SetPositionAndRotation(hero, heroRotation);
        shotCamera.transform.SetPositionAndRotation(cameraEnd, cameraEndRotation);
        for (int i = 0; i < wheels.Length; ++i)
        {
            wheels[i].localPosition = tires[i].restPosition;
            wheels[i].localRotation = tires[i].restRotation;
        }
        PoseClods(1f);
        dust.Pause(true);
    }

    internal void FadeEngine(float fraction)
    {
        engine.volume = engineLevel * (1f - fraction);
        if (fraction >= 1f && engine.isPlaying) engine.Stop();
    }
}
