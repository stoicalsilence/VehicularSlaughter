using System;
using UnityEngine;

/// <summary>Stages the title shot relative to the car and camera poses saved in the scene.</summary>
[Serializable]
internal sealed class MainMenuStunt
{
    [SerializeField] private Transform car;
    [SerializeField] private Camera shotCamera;
    [SerializeField] private Terrain terrain;
    [SerializeField] private Transform[] wheels;
    [SerializeField] private Transform[] dirtClods;
    [SerializeField] private Transform drivingDust;
    [SerializeField] private AudioSource engine;
    [SerializeField, Min(.1f)] private float driveSeconds = 2.65f;
    [SerializeField, Min(.1f)] private float jumpSeconds = .72f;

    // Distances along the prepared bank on the title terrain, measured back from the hero pose.
    private const float StartDistance = 48f, LipDistance = 8.5f, WheelClearance = .39f;
    private Vector3 hero, cameraEnd, forward, cameraStart;
    private Quaternion heroRotation, cameraEndRotation, cameraStartRotation, takeoffRotation;
    private Quaternion[] wheelRest;
    private Vector3[] clodEnds;
    private ParticleSystem dust;
    private float lipY, engineLevel;
    internal float Duration => driveSeconds + jumpSeconds;

    internal void Prepare()
    {
        hero = car.position;
        heroRotation = car.rotation;
        cameraEnd = shotCamera.transform.position;
        cameraEndRotation = shotCamera.transform.rotation;
        forward = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
        var left = Vector3.Cross(forward, Vector3.up);
        var lip = hero - forward * LipDistance;
        lipY = Ground(lip) + WheelClearance;
        takeoffRotation = GroundRotation(lip);

        // A low three-quarter view shows the tires climbing the bank before we move under the jump.
        cameraStart = hero - forward * 16f + left * 13f;
        cameraStart.y = Ground(cameraStart) + 2.8f;
        var look = hero - forward * 19f;
        look.y = Ground(look) + 1.65f;
        cameraStartRotation = Quaternion.LookRotation(look - cameraStart);
        wheelRest = new Quaternion[wheels.Length];
        for (int i = 0; i < wheels.Length; ++i) wheelRest[i] = wheels[i].localRotation;
        clodEnds = new Vector3[dirtClods.Length];
        for (int i = 0; i < dirtClods.Length; ++i) clodEnds[i] = dirtClods[i].position;
        dust = drivingDust.GetComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.41f, .29f, .17f, .77f), new Color(.67f, .53f, .34f, .58f));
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

    private float Ground(Vector3 point) => terrain.transform.position.y + terrain.SampleHeight(point);

    private Quaternion GroundRotation(Vector3 point)
    {
        // Sample both axles so the chassis follows the ground over the rounded crest.
        Vector3 heading = forward * 2.25f;
        heading.y = Ground(point) - Ground(point - heading);
        return Quaternion.LookRotation(heading, Vector3.up);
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
        float back = Mathf.Lerp(StartDistance, LipDistance, run * (.55f + .45f * run)) * (1f - air);
        var p = hero - forward * back;
        Quaternion rotation;
        if (air <= 0f)
        {
            rotation = GroundRotation(p);
            p.y = Ground(p) + WheelClearance;
        }
        else
        {
            p.y = Mathf.Lerp(lipY, hero.y, air * (1.85f - .85f * air));
            rotation = Quaternion.Slerp(takeoffRotation, heroRotation, Mathf.SmoothStep(0f, 1f, air));
        }
        car.SetPositionAndRotation(p, rotation);
        // End on the authored spoke angles, even after a skip or replay.
        for (int i = 0; i < wheels.Length; ++i)
            wheels[i].localRotation = Quaternion.AngleAxis(-back * Mathf.Rad2Deg / .39f, Vector3.right) * wheelRest[i];
        if (air > 0) PoseClods(air);
        float dolly = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f * driveSeconds, Duration, seconds));
        var cameraPosition = Vector3.Lerp(cameraStart, cameraEnd, dolly);
        cameraPosition.y += 1.8f * Mathf.Sin(Mathf.PI * dolly);
        // Pan slightly ahead of the grille as the car enters the frame.
        var follow = Quaternion.LookRotation(p + forward + Vector3.up * .75f - cameraPosition);
        var pan = Quaternion.Slerp(cameraStartRotation, follow, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, .8f, run)));
        shotCamera.transform.SetPositionAndRotation(cameraPosition, Quaternion.Slerp(pan, cameraEndRotation, Mathf.SmoothStep(0f, 1f, air)));
        engine.volume = engineLevel * Mathf.Clamp01(seconds / .20f) * Mathf.Lerp(.65f, 1f, run);
        engine.pitch = .76f + .62f * run - .13f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.52f, .59f, run)) + .09f * air;
    }

    private void PoseClods(float air)
    {
        for (int i = 0; i < dirtClods.Length; ++i)
        {
            var clod = dirtClods[i];
            var end = clodEnds[i];
            Vector3 start = end - forward * (LipDistance - 2f + i * .16f);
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
        for (int i = 0; i < wheels.Length; ++i) wheels[i].localRotation = wheelRest[i];
        PoseClods(1f);
        dust.Pause(true);
    }

    internal void FadeEngine(float fraction)
    {
        engine.volume = engineLevel * (1f - fraction);
        if (fraction >= 1f && engine.isPlaying) engine.Stop();
    }
}
