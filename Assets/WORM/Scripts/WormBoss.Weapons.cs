using UnityEngine;

public sealed partial class WormBoss
{
    [Header("Seismic slam")]
    [Min(.25f)] public float slamWarning = 1.65f, fallSeconds = .67f, recovery = 2.45f;
    [Min(1)] public float slamHalfWidth = 5, waveRadius = 32, waveSeconds = 1f;
    [Min(.1f)] public float waveHeight = .85f;
    public Color waveColor = new Color(1, .53f, .09f, 1);
    [Tooltip("Dust particles per metre of shockwave travel. Uses the Earthworks particle material.")]
    [Range(0, 24)] public int waveDustDensity = 12;
    [Tooltip("Optional debris kicked up behind the shockwave. Uses the breach effect's Ejecta system.")]
    public ParticleSystem waveDebris;
    [Min(0)] public float slamDamage = 38, waveDamage = 15;
    public Vector2 slamLaunch = new Vector2(18, 12), waveLaunch = new Vector2(8, 6);
    public LineRenderer slamOutline;
    public AudioClip slamWindup, slamSound;
    [Header("Excavation beam")]
    [Min(.25f)] public float beamCharge = 2.1f, beamSeconds = 4;
    [Min(1)] public float beamRange = 210, trackingSpeed = 5.5f, carTrackingSpeed = 15;
    [Min(.1f)] public float beamRadius = 1.45f, damageInterval = .46f;
    [Tooltip("Damaging fraction of the beam radius. The outer glow is harmless.")]
    [Range(.1f, 1)] public float beamDamageFraction = .5f;
    [Min(0)] public float beamPulse = 14, beamHordeDamage = 120;
    [Tooltip("Direct head damage as a fraction of maximum boss health to trip the beam's cutout.")]
    [Range(.005f, 1)] public float interruptFraction = .065f;
    [Min(0)] public float interruptStun = 2.65f;
    public LayerMask beamCover = 1 | (1 << 7) | (1 << 10);
    public AudioClip chargeSound, dischargeSound;
    public AudioSource laserLoop;
    public Shader scorchShader;
    [Header("Artillery salvo")]
    public GameObject rocket, launchFX, interceptFX;
    public AudioClip launchSound, incoming, interceptSound, detonation, baySound;
    [Range(0, 1)] public float alarmVolume = 1;
    [Range(1, 8)] public int rocketsPerBay = 3;
    [Min(.1f)] public float salvoWindup = 1.2f, salvoInterval = .31f;
    [Min(1)] public float rocketFlight = 3.2f, rocketLoft = 34, rocketRadius = 6.5f, interceptHP = 8;
    [Min(0)] public float rocketDamage = 17, rocketCarDamage = 14, scatter = 5.5f;
    [Min(0)] public float steeringSpeed = 10, correction = 11, lockSeconds = 1.15f, maximumLead = 45;
    public Vector3 rocketLaunch = new Vector3(6, 3, .45f);

    private SolarLaserVisual laser;
    private AudioSource bayAlarm;
    private ParticleSystem waveDust, waveRocks;
    private int emittedDust;
    private SolarScorchMarks scorches;
    private MoonMortarField.GroundDisc wave;
    private Vector3 aim, waveOrigin;
    private float slamLength, waveStart, previousRadius, headDamage, nextPulse, nextRocket;
    private bool waveCrossed;
    private int bayCursor;
    private int[] fired;

    internal override float RocketLockTime => lockSeconds;
    internal override float RocketSteeringSpeed => steeringSpeed;
    internal override float RocketCorrectionLimit => correction;
    internal override Vector3 RocketAim(float remaining) => Target +
        Vector3.ClampMagnitude(Velocity * Mathf.Min(.9f * remaining, Occupied ? remaining : 1.5f), maximumLead);

    private void InitWeapons()
    {
        fired = new int[segments];
        laser = gameObject.AddComponent<SolarLaserVisual>();
        laser.Initialize(links[0].muzzle, links[0].reactor, 1.55f);
        if (laserLoop) laserLoop.gameObject.AddComponent<MoonMortarPauseAudio>().Bind(laserLoop);
        if (baySound)
        {
            bayAlarm = links[0].gameObject.AddComponent<AudioSource>();
            bayAlarm.playOnAwake = false;
            bayAlarm.clip = baySound;
            bayAlarm.spatialBlend = 1;
            bayAlarm.dopplerLevel = 0;
            bayAlarm.minDistance = 8;
            bayAlarm.maxDistance = 205;
            bayAlarm.rolloffMode = AudioRolloffMode.Linear;
            bayAlarm.gameObject.AddComponent<MoonMortarPauseAudio>().Bind(bayAlarm);
        }
    }

    private MoonMortarField.GroundDisc Disc(Vector3 p, float radius, string label) =>
        new MoonMortarField.GroundDisc(transform, terrain, p, radius, .19f, marker, label, true);

    private void Upright(float dt)
    {
        bool slam = !arrival && attack == Attack.SeismicSlam;
        bool beam = !arrival && attack == Attack.ExcavationBeam;
        float t = Mathf.Clamp01(clock / duration);
        float fall = 0;
        if (phase == Phase.Bend)
        {
            aim = Centre;
            heading = Direction(aim - site, heading);
            float maxTurn = slam ? -.28f : beam || arrival ? 2.19f : 1.62f;
            turn = Mathf.SmoothStep(0, maxTurn, t);
        }
        else if (slam)
        {
            if (phase == Phase.Fall) fall = t * t;
            warning.Update(phase == Phase.Fall ? 1 : t, danger, .36f, false);
        }
        else if (beam)
        {
            // Track in metres, not instant yaw. Crossing underneath beats the sweep.
            float speed = Occupied ? carTrackingSpeed : trackingSpeed;
            aim = Vector3.MoveTowards(aim, Centre, speed * dt);
            Vector3 desired = Direction(aim - site, heading);
            heading = Vector3.RotateTowards(heading, desired, dt * .64f, 0).normalized;
            Vector3 delta = aim - spine.Tip;
            float pitch = Mathf.Atan2(Vector3.Dot(delta, heading), delta.y);
            if (pitch < 0) pitch += Mathf.PI * 2;
            turn = Mathf.MoveTowards(turn, Mathf.Clamp(pitch, 1.15f, 2.75f), dt * .9f);
        }
        float retract = fall * (uprightLength - slamLength);
        spine.Pose(site, heading, uprightLength, turn, uprightLength * .46f, fall, retract, terrain);
        if (clock < duration) return;
        if (phase == Phase.Bend)
        {
            headDamage = 0;
            if (arrival)
            {
                Play(biteSound, spine.Tip);
                Set(Phase.Recover, arrivalHold);
            }
            else if (slam)
            {
                DrawSlam();
                Play(slamWindup, site);
                Set(Phase.Windup, slamWarning);
            }
            else
            {
                if (beam) Play(chargeSound, spine.Tip);
                else if (bayAlarm)
                {
                    bayAlarm.volume = volume * alarmVolume;
                    bayAlarm.Play();
                }
                Set(Phase.Windup, beam ? beamCharge : salvoWindup);
            }
        }
        else if (phase == Phase.Windup)
        {
            if (slam) Set(Phase.Fall, fallSeconds);
            else if (beam)
            {
                if (laserLoop) laserLoop.Play();
                Shake(spine.Tip, beamShake);
                nextPulse = age;
                Set(Phase.Fire, beamSeconds);
            }
            else
            {
                System.Array.Clear(fired, 0, fired.Length);
                nextRocket = age;
                Set(Phase.Fire, segments * rocketsPerBay * salvoInterval + 1);
            }
        }
        else if (phase == Phase.Fall) Slam();
        else EndVolley();
    }

    private void TickWeapons(float dt)
    {
        TickWave();
        if (defeated || aborted || arrival) return;
        if (attack == Attack.ExcavationBeam && (phase == Phase.Windup || phase == Phase.Fire))
            Beam(dt);
        if (attack == Attack.ArtillerySalvo && phase == Phase.Fire && age >= nextRocket)
        {
            if (!FireRocket()) EndVolley();
            nextRocket = age + salvoInterval;
        }
    }

    private void EndVolley()
    {
        StopAttack();
        Set(Phase.Recover, recovery * .55f);
    }

    private void StopAttack()
    {
        if (bayAlarm) bayAlarm.Stop();
        warning?.Dispose();
        warning = null;
        if (slamOutline) slamOutline.enabled = false;
        if (laser) laser.Idle();
        if (laserLoop && laserLoop.isPlaying)
        {
            laserLoop.Stop();
            if (!aborted) Play(dischargeSound, spine.Tip);
        }
    }

    private void DrawSlam()
    {
        // Pull the excess links back into the tunnel on a short strike near a wall.
        // Lock the warning, actual strike and shockwave to the same endpoint.
        rounds.TryGround(site + heading * uprightLength, 3, out Vector3 end);
        heading = Direction(end - site, heading);
        slamLength = Flat(end - site).magnitude;
        warning = Disc(end, slamHalfWidth, "WORM hammer");
        if (!slamOutline) return;
        const int steps = 20;
        Vector3 side = Vector3.Cross(Vector3.up, heading) * slamHalfWidth;
        slamOutline.positionCount = (steps + 1) * 2;
        for (int i = 0; i <= steps; i++)
        {
            Vector3 p = site + heading * (slamLength * i / steps);
            slamOutline.SetPosition(i, Ground(p + side) + Vector3.up * .32f);
            slamOutline.SetPosition(steps * 2 + 1 - i, Ground(p - side) + Vector3.up * .32f);
        }
        slamOutline.enabled = true;
    }

    private void Slam()
    {
        StopAttack();
        Set(Phase.Recover, recovery);
        waveOrigin = Ground(site + heading * slamLength);
        Play(slamSound, waveOrigin);
        Shake(waveOrigin, slamShake);
        waveStart = age;
        emittedDust = 0;
        previousRadius = 0;
        waveHits.Clear();
        waveCrossed = false;
        wave?.Dispose();
        wave = new MoonMortarField.GroundDisc(transform, terrain, waveOrigin, waveRadius, .16f,
            marker, "WORM shockwave", detailed: true);
        for (float d = 0; d < slamLength; d += 8)
            Burst(impactFX, Ground(site + heading * d), 1.1f);
        Burst(breachFX, waveOrigin, 1);
        Vector3 closest = site + heading * Mathf.Clamp(Vector3.Dot(Target - site, heading), 0, slamLength);
        Blast(Ground(closest), slamHalfWidth, slamDamage, slamLaunch);
    }

    private void TickWave()
    {
        if (wave == null) return;
        float t = Mathf.Clamp01((age - waveStart) / waveSeconds);
        wave.Update(0, waveColor, 0, false, waveHeight, t);
        // Same easing as MoonMortarGround. Test the swept annulus just once,
        // so a successful jump doesn't get hit when the player lands again.
        float radius = waveRadius * Mathf.Lerp(.12f, 1, 1 - (1 - t) * (1 - t));
        KickUpDust(radius);
        SweepWave(radius);
        if (aborted || defeated) return;
        float distance = Flat(Target - waveOrigin).magnitude;
        if (!waveCrossed && distance <= radius + 1.1f && distance >= previousRadius - 2)
        {
            waveCrossed = true;
            Shake(Target, waveShake);
            float feet = Occupied ? Target.y - .6f : walker ? walker.bounds.min.y : Target.y;
            if (feet <= Ground(Target).y + waveHeight)
                Launch(Direction(Target - waveOrigin, heading), waveDamage, waveLaunch);
        }
        previousRadius = radius;
        if (t >= 1 && wave != null) { wave.Dispose(); wave = null; }
    }

    private ParticleSystem CreateWaveEmitter(ParticleSystem source)
    {
        var fx = Instantiate(source, transform);
        fx.name = "Seismic " + source.name;
        fx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = fx.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 320;
        main.loop = true;
        main.stopAction = ParticleSystemStopAction.None;
        var emission = fx.emission;
        emission.enabled = false;
        fx.Play();
        return fx;
    }

    // Sample by distance travelled so the dirt follows the rim even at low frame rates.
    private void KickUpDust(float radius)
    {
        if (!excavation || waveDustDensity <= 0) return;
        if (!waveDust) waveDust = CreateWaveEmitter(excavation);
        if (!waveRocks && waveDebris) waveRocks = CreateWaveEmitter(waveDebris);
        float start = waveRadius * .12f;
        int count = Mathf.FloorToInt((radius - start) * waveDustDensity);
        // Golden angle distributes successive puffs around the circumference.
        for (; emittedDust < count; emittedDust++)
        {
            float angle = emittedDust * 2.399963f;
            Vector3 outward = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            float r = start + (float)emittedDust / waveDustDensity;
            float size = 1.15f + .5f * Mathf.Sin(emittedDust * 1.7f);
            Vector3 soil = Ground(waveOrigin + outward * r);
            waveDust.Emit(new ParticleSystem.EmitParams {
                position = soil + Vector3.up * .32f,
                velocity = outward * 3 + Vector3.up * (2 + size),
                startSize = size * 1.65f, startLifetime = .35f + .16f * size
            }, 1);
            if (waveRocks && emittedDust % 2 == 0)
                waveRocks.Emit(new ParticleSystem.EmitParams {
                    position = soil + Vector3.up * .2f,
                    velocity = outward * (2 + size) + Vector3.up * (4 + 2 * size),
                    startSize = size * .29f, startLifetime = .83f
                }, 1);
        }
    }

    private void Beam(float dt)
    {
        Vector3 start = links[0].muzzle.position;
        // The beam and the sight both end at the first piece of solid cover.
        Vector3 direction = heading * Mathf.Sin(turn) + Vector3.up * Mathf.Cos(turn);
        Vector3 end = start + direction * beamRange;
        bool blocked = rounds.TraceCover(start, end, beamCover, this, out RaycastHit hit);
        if (blocked) end = hit.point;
        if (phase == Phase.Windup)
        {
            laser.Charge(start, end, clock / duration, dt);
            return;
        }
        if (laserLoop) laserLoop.transform.position = start;
        float projection = Vector3.Dot(Centre - start, direction);
        float damageRadius = beamRadius * beamDamageFraction;
        float radius = damageRadius + (Occupied ? 1.4f : .45f);
        bool touching = projection > 0 && projection <= Vector3.Distance(start, end) &&
            (Centre - (start + direction * projection)).sqrMagnitude <= radius * radius;
        laser.Fire(start, end, beamRadius, blocked, blocked ? hit.normal : Vector3.up, dt,
            touching && !Occupied ? .16f : 1, preserveWidth: true);
        if (blocked && hit.collider is TerrainCollider ground && scorchShader)
        {
            if (!scorches)
            {
                scorches = new GameObject("WORM excavation scars").AddComponent<SolarScorchMarks>();
                scorches.Initialize(horde, player, scorchShader, 100);
            }
            scorches.TryStamp(ground, end, damageRadius * 1.35f, .88f, 1.2f, 28, 6);
        }
        if (age < nextPulse) return;
        nextPulse = age + damageInterval;
        crushed.Clear();
        Sweep(start, end, damageRadius, beamHordeDamage);
        if (touching && !defeated && !aborted) DamageTarget(beamPulse);
    }

    private bool HasBatteries()
    {
        foreach (var link in links)
            if (!link.Broken && link.ports != null && link.ports.Length > 0) return true;
        return false;
    }

    private bool FireRocket()
    {
        for (int i = 0; i < links.Length; i++)
        {
            bayCursor = (bayCursor + 1) % links.Length;
            var bay = links[bayCursor];
            if (!bay.CanLaunch || fired[bayCursor] >= rocketsPerBay) continue;
            Vector3 start = bay.ports[fired[bayCursor]++ % bay.ports.Length].position;
            Vector2 jitter = Random.insideUnitCircle * scatter;
            Vector3 offset = new Vector3(jitter.x, 0, jitter.y);
            if (!rounds.TryGround(RocketAim(rocketFlight) + offset, 1, out Vector3 landing)) return false;
            return rounds.Launch(new MoonMortarShot
            {
                Pilot = this, Owner = bay.armour, Start = start, Landing = landing, SalvoOffset = offset,
                Flight = rocketFlight, Height = rocketLoft, Powered = true, VerticalStart = .14f,
                Warning = rocketFlight, WarningOffset = .14f, WarningFill = .17f, WarningColor = danger,
                Marker = marker, Radius = rocketRadius, VerticalReach = rocketRadius,
                PlayerDamage = rocketDamage, VehicleDamage = rocketCarDamage,
                PlayerLaunch = new Vector2(5, 3), VehicleLaunch = rocketLaunch,
                HordeDamage = crushDamage, Knockback = 12, Falloff = true, Edge = .4f, Layers = impactLayers,
                Structures = true, StructureDamage = crushDamage,
                Shell = rocket, ShellScale = 1, Launch = launchFX, LaunchScale = 1.5f, LaunchLifetime = 1,
                Impact = explosionFX, ImpactScale = 1.8f, ImpactLifetime = 6, Tail = 1,
                Scorch = true, ScorchRadius = rocketRadius * .7f, ScorchLifetime = 28, ScorchFade = 6, ScorchOpacity = .73f,
                LaunchAudio = launchSound, LaunchVolume = volume, LaunchRange = 185,
                IncomingAudio = incoming, IncomingLead = 1.8f, IncomingVolume = volume * .6f, IncomingRange = 120,
                ImpactAudio = detonation, ImpactVolume = volume, ImpactRange = 165,
                Interceptable = true, InterceptHealth = interceptHP, InterceptRadius = .55f, InterceptLayer = 7,
                InterceptFX = interceptFX, InterceptFXScale = .68f, InterceptAudio = interceptSound
            });
        }
        return false;
    }
}
